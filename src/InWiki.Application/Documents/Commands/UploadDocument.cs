using InWiki.Application.Messaging;
using InWiki.Core;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace InWiki.Application.Documents.Commands;

/// <summary>
/// Saves one uploaded file and queues it for processing. Processing (reading, chunking, embedding)
/// happens later in the background, so this returns right away with the new document's id.
/// </summary>
public sealed record UploadDocumentCommand(string FileName, long SizeBytes, Stream Content, DocumentAccess Access) : ICommand<Result<Guid>>;

internal sealed class UploadDocumentValidator(IOptions<InWikiOptions> options) : IValidator<UploadDocumentCommand>
{
    public Error? Validate(UploadDocumentCommand command)
    {
        var maxBytes = options.Value.MaxUploadBytes;
        if (!DocumentStorage.IsSupported(command.FileName))
            return Error.Validation($"{command.FileName}: only PDF, TXT and MD files are supported.");
        if (command.SizeBytes > maxBytes)
            return Error.Validation($"{command.FileName} is larger than {maxBytes / 1024 / 1024} MB.");
        return DocumentAccessRules.Validate(command.Access);
    }
}

internal sealed class UploadDocumentHandler(
    IDbContextFactory<InWikiDbContext> dbFactory,
    DocumentStorage storage,
    IngestionQueue queue) : ICommandHandler<UploadDocumentCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(UploadDocumentCommand command, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        if (await DocumentAccessRules.CheckPersonAsync(db, command.Access, ct) is { } error) return error;

        var document = new Document
        {
            Visibility = command.Access.Visibility,
            PersonId = command.Access.PersonId,
            FileName = Path.GetFileName(command.FileName),
            StoredFileName = "",
            ContentType = DocumentStorage.SupportedTypes[Path.GetExtension(command.FileName)],
            SizeBytes = command.SizeBytes,
        };
        document.StoredFileName = await storage.SaveAsync(document.Id, command.FileName, command.Content, ct);

        db.Documents.Add(document);
        await db.SaveChangesAsync(ct);

        queue.Enqueue(document.Id);
        return document.Id;
    }
}
