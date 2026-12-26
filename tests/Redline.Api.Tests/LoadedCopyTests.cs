using Redline.Api.Data;

namespace Redline.Api.Tests;

/// <summary>The in-memory copy of the squad's data must never outlive a change (e.g. a withdrawn consent).</summary>
public sealed class LoadedCopyTests
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 9, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task What_was_being_read_while_something_was_saved_is_not_kept()
    {
        string stored = "consent given";
        var reading = new TaskCompletionSource();
        var carryOn = new TaskCompletionSource();
        var copy = new LoadedCopy<string>(async (_, _) =>
        {
            string read = stored;       // the database is read…
            reading.TrySetResult();
            await carryOn.Task;         // …and the answer takes a moment to arrive
            return read;
        }, Lifetime, Lifetime, new Clock());

        var before = copy.GetAsync(default);
        await reading.Task;
        stored = "consent withdrawn";   // the player withdraws while that is on its way
        copy.Invalidate();
        carryOn.SetResult();

        Assert.Equal("consent given", await before); // asked before the withdrawal
        Assert.Equal("consent withdrawn", await copy.GetAsync(default)); // everyone after it
    }

    [Fact]
    public async Task Many_at_once_share_one_load()
    {
        int loads = 0;
        var copy = new LoadedCopy<string>(async (_, _) => { Interlocked.Increment(ref loads); await Task.Delay(20); return "squad"; }, Lifetime, Lifetime, new Clock());
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => copy.GetAsync(default)));
        Assert.Equal(1, loads);
    }

    [Fact]
    public async Task An_old_copy_is_replaced_in_the_background_and_a_very_old_one_is_waited_for()
    {
        int loads = 0;
        bool lastWasInBackground = false;
        var clock = new Clock();
        var copy = new LoadedCopy<string>((inBackground, _) => { lastWasInBackground = inBackground; return Task.FromResult($"copy {Interlocked.Increment(ref loads)}"); }, Lifetime, Lifetime, clock);
        Assert.Equal("copy 1", await copy.GetAsync(default));

        clock.Now += TimeSpan.FromMinutes(6);
        Assert.Equal("copy 1", await copy.GetAsync(default)); // answered at once
        for (int i = 0; i < 200 && await copy.GetAsync(default) != "copy 2"; i++)
        {
            await Task.Delay(10);
        }
        Assert.Equal("copy 2", await copy.GetAsync(default));
        Assert.True(lastWasInBackground);

        clock.Now += TimeSpan.FromMinutes(11);
        Assert.Equal("copy 3", await copy.GetAsync(default));
        Assert.False(lastWasInBackground);
    }
}
