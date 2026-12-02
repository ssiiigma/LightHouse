using Lighthouse.Api.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lighthouse.Api.Tests;

public class PeriodicWorkerTests
{
    private sealed class TestWorker(IServiceScopeFactory scopes, Func<int, Task> action)
        : PeriodicWorker(scopes, NullLogger.Instance)
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        protected override string Name => "Test worker";
        protected override TimeSpan Period => TimeSpan.FromMilliseconds(20);
        protected override TimeSpan InitialDelay => TimeSpan.Zero;

        protected override Task RunOnceAsync(IServiceProvider services, CancellationToken ct) =>
            action(Interlocked.Increment(ref _calls));
    }

    private static IServiceScopeFactory Scopes() =>
        new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(20);
        }

        Assert.True(condition(), "Умову не виконано вчасно.");
    }

    [Fact]
    public async Task Worker_KeepsRunning_AfterAFailedRun_AndStopsOnRequest()
    {
        var worker = new TestWorker(Scopes(), call => call == 1
            ? throw new InvalidOperationException("simulated failure")
            : Task.CompletedTask);

        await worker.StartAsync(CancellationToken.None);
        await WaitForAsync(() => worker.Calls >= 3);
        await worker.StopAsync(CancellationToken.None);

        var calls = worker.Calls;
        await Task.Delay(120);
        Assert.Equal(calls, worker.Calls); // після зупинки нових запусків немає
    }

    [Fact]
    public async Task Worker_StopsPromptly_EvenWhenARunIsInProgress()
    {
        var started = new TaskCompletionSource();
        var worker = new TestWorker(Scopes(), async _ =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, CancellationToken.None).WaitAsync(TimeSpan.FromMilliseconds(200));
        });

        await worker.StartAsync(CancellationToken.None);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var stop = worker.StopAsync(CancellationToken.None);

        Assert.True(await Task.WhenAny(stop, Task.Delay(TimeSpan.FromSeconds(3))) == stop);
    }
}