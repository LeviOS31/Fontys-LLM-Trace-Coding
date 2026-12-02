namespace Shared.Llm;

/// <summary>
/// Caps how many LLM requests run on the Ollama server at once (<see cref="OllamaSettings.MaxConcurrentRequests"/>).
/// Registered as a singleton so the limit holds across all users and features.
/// </summary>
public sealed class OllamaRequestLimiter : IDisposable
{
    private readonly SemaphoreSlim _slots;

    public OllamaRequestLimiter(OllamaSettings settings)
    {
        _slots = new SemaphoreSlim(settings.MaxConcurrentRequests, settings.MaxConcurrentRequests);
    }

    /// <summary>True when every slot is taken, so the next request will have to wait.</summary>
    public bool IsBusy => _slots.CurrentCount == 0;

    /// <summary>Waits for a free slot; dispose the result to give it back.</summary>
    public async Task<IDisposable> WaitAsync(CancellationToken cancellationToken)
    {
        await _slots.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Slot(_slots);
    }

    public void Dispose() => _slots.Dispose();

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                slots.Release();
            }
        }
    }
}
