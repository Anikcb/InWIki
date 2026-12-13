using InWiki.Application.Messaging;
using InWiki.Core.Documents;
using Microsoft.EntityFrameworkCore;

namespace InWiki.Application.Documents;

internal static class DocumentAccessRules
{
    public static Error? Validate(DocumentAccess access) => access switch
    {
        { Visibility: DocumentVisibility.Person, PersonId: null } => Error.Validation("Choose the person this document is for."),
        { Visibility: not DocumentVisibility.Person, PersonId: not null } => Error.Validation("Only a document for one person names a person."),
        _ when !Enum.IsDefined(access.Visibility) => Error.Validation("Choose who can use this document."),
        _ => null,
    };

    /// <summary>The person a personal document is for must have an account.</summary>
    public static async Task<Error?> CheckPersonAsync(InWikiDbContext db, DocumentAccess access, CancellationToken ct) =>
        access.PersonId is Guid id && !await db.Users.AnyAsync(u => u.Id == id, ct)
            ? Error.Validation("That person doesn't have an InWiki account.")
            : null;
}
