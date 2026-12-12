using System.Threading.Channels;

namespace InWiki.Application.Documents;

/// <summary>Documents waiting to be processed. Uploads add to it; IngestionWorker reads from it.</summary>
public sealed class IngestionQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();

    public void Enqueue(Guid documentId) => _channel.Writer.TryWrite(documentId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
}
