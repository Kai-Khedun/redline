namespace Redline.Api.Data;

/// <summary>
/// Keeps one loaded copy of something in memory. It makes three promises:
/// 1. After <see cref="Invalidate"/>, nobody who asks gets a copy that was read before it, not even when a load was
///    already on its way. (A withdrawn consent must count at once.)
/// 2. One load at a time, however many ask.
/// 3. A copy past its lifetime is still handed out for a short while, and replaced in the background, so nobody waits.
/// </summary>
/// <param name="load">Reads a new copy. It is told whether this happens in the background, where nobody waits and it can take its time.</param>
/// <param name="lifetime">How long a copy counts as fresh.</param>
/// <param name="grace">How much longer it may be used while a new one is being read.</param>
/// <param name="clock">The time.</param>
/// <param name="onRefreshFailed">Told when a background load fails. The old copy stays until its grace ends.</param>
public sealed class LoadedCopy<T>(Func<bool, CancellationToken, Task<T>> load, TimeSpan lifetime, TimeSpan grace, TimeProvider clock, Action<Exception>? onRefreshFailed = null)
    where T : class
{
    private sealed record Copy(T Value, DateTimeOffset LoadedAt);

    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private readonly Lock _swap = new();
    private volatile Copy? _copy;
    /// <summary>Counts the invalidations. A load only keeps its result if this hasn't changed since it began.</summary>
    private int _version;
    private int _refreshing;

    public async Task<T> GetAsync(CancellationToken ct)
    {
        if (_copy is { } copy)
        {
            var age = clock.GetUtcNow() - copy.LoadedAt;
            if (age < lifetime)
            {
                return copy.Value;
            }
            if (age < lifetime + grace)
            {
                RefreshInBackground();
                return copy.Value;
            }
        }
        return await LoadAsync(inBackground: false, ct);
    }

    /// <summary>Forget the copy: something was saved.</summary>
    public void Invalidate()
    {
        lock (_swap)
        {
            _version++;
            _copy = null;
        }
    }

    private void RefreshInBackground()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1)
        {
            return; // already on its way
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await LoadAsync(inBackground: true, CancellationToken.None);
            }
            catch (Exception ex)
            {
                onRefreshFailed?.Invoke(ex);
            }
            finally
            {
                Volatile.Write(ref _refreshing, 0);
            }
        });
    }

    private async Task<T> LoadAsync(bool inBackground, CancellationToken ct)
    {
        await _oneAtATime.WaitAsync(ct);
        try
        {
            if (_copy is { } copy && clock.GetUtcNow() - copy.LoadedAt < lifetime)
            {
                return copy.Value; // someone else loaded it while we waited
            }
            int versionBefore = Volatile.Read(ref _version);
            var value = await load(inBackground, ct);
            lock (_swap)
            {
                if (_version == versionBefore)
                {
                    _copy = new Copy(value, clock.GetUtcNow());
                }
                // Otherwise something was saved while we were reading, and this may be from before it. The one who asked
                // before the save may have it, but it isn't kept: the next one loads again.
            }
            return value;
        }
        finally
        {
            _oneAtATime.Release();
        }
    }
}
