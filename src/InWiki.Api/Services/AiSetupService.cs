using InWiki.Application.Status;
using InWiki.Core;
using Microsoft.Extensions.Options;
using OllamaSharp;

namespace InWiki.Api.Services;

/// <summary>On startup, waits for Ollama and downloads the chat and embedding models if they are missing.</summary>
public sealed class AiSetupService(
    OllamaApiClient ollama,
    AiStatus status,
    IOptions<InWikiOptions> options,
    ILogger<AiSetupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var models = new[] { options.Value.EmbeddingModel, options.Value.ChatModel };
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var installed = (await ollama.ListLocalModelsAsync(stoppingToken)).Select(m => m.Name).ToList();
                foreach (var model in models.Where(m => !IsInstalled(installed, m)))
                {
                    await PullAsync(model, stoppingToken);
                }

                status.MarkReady();
                logger.LogInformation("AI models ready: {Models}", string.Join(", ", models));
                return;
            }
            catch (HttpRequestException ex)
            {
                status.Report($"Waiting for Ollama at {options.Value.OllamaUrl}…");
                logger.LogWarning("Ollama not reachable yet: {Message}", ex.Message);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task PullAsync(string model, CancellationToken ct)
    {
        logger.LogInformation("Downloading model {Model}", model);
        var lastPercent = -1;
        await foreach (var progress in ollama.PullModelAsync(model, ct))
        {
            if (progress is { Total: > 0 })
            {
                var percent = (int)(progress.Completed * 100 / progress.Total);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    status.Report($"Downloading {model}: {percent}% (first start only)");
                }
            }
        }
    }

    // Ollama lists "llama3.2" as "llama3.2:latest".
    private static bool IsInstalled(List<string> installed, string model) =>
        installed.Any(name => name == model || name == model + ":latest");
}
