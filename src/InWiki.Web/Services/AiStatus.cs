namespace InWiki.Web.Services;

/// <summary>Whether the AI models are downloaded and ready, shown as a banner in the UI.</summary>
public sealed class AiStatus
{
    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool IsReady => _ready.Task.IsCompleted;
    public string Message { get; private set; } = "Connecting to the AI models…";

    public event Action? Changed;

    public Task WaitUntilReadyAsync(CancellationToken ct) => _ready.Task.WaitAsync(ct);

    public void Report(string message)
    {
        Message = message;
        Changed?.Invoke();
    }

    public void MarkReady()
    {
        Message = "Ready";
        _ready.TrySetResult();
        Changed?.Invoke();
    }
}
