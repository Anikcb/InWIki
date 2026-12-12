namespace InWiki.Application.Status;

/// <summary>Whether the AI models are downloaded and ready. The UI shows the message as a banner.</summary>
public sealed class AiStatus
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsReady => _ready.Task.IsCompleted;
    public string Message { get; private set; } = "Connecting to the AI models…";

    public Task WaitUntilReadyAsync(CancellationToken ct) => _ready.Task.WaitAsync(ct);

    public void Report(string message)
    {
        Message = message;
    }

    public void MarkReady()
    {
        Message = "Ready";
        _ready.TrySetResult();
    }
}
