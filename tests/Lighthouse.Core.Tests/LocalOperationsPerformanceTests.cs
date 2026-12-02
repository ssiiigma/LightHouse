using System.Diagnostics;
using Lighthouse.Shared.Analytics;
using Lighthouse.Shared.Enums;
using Lighthouse.Shared.Ranking;
using Xunit;

namespace Lighthouse.Core.Tests;

/// <summary>Локальні операції застосунку (аналітика, ранжування на пристрої) мають виконуватись швидше за 300 мс.</summary>
public class LocalOperationsPerformanceTests
{
    private const int LimitMs = 300;

    [Fact]
    public void Analytics_For230TasksAnd10Habits_AllPeriods_TakeUnder300Ms()
    {
        var now = new DateTime(2026, 11, 10, 12, 0, 0);
        var random = new Random(7);
        var categories = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();

        var tasks = Enumerable.Range(0, 230).Select(i =>
        {
            var completed = now.AddDays(-random.Next(0, 120)).AddHours(-random.Next(0, 24));
            return new AnalyticsTask(categories[i % 5], completed.AddDays(1), i % 4 == 0 ? null : completed);
        }).ToList();

        var habits = Enumerable.Range(0, 10).Select(h => new AnalyticsHabit(
            HabitFrequencyType.Daily, 0, null,
            Enumerable.Range(0, 120).Select(d => DateOnly.FromDateTime(now).AddDays(-d)).ToList())).ToList();

        var stopwatch = Stopwatch.StartNew();
        foreach (var period in Enum.GetValues<AnalyticsPeriod>())
        {
            AnalyticsCalculator.Calculate(period, now, tasks, habits);
        }

        stopwatch.Stop();
        Assert.True(stopwatch.ElapsedMilliseconds < LimitMs, $"Аналітика: {stopwatch.ElapsedMilliseconds} мс");
    }

    [Fact]
    public void OfflineRanking_For200Tasks_TakesUnder300Ms()
    {
        var now = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc);
        var tasks = Enumerable.Range(0, 200).Select(i => new OfflineTask(
            Guid.NewGuid(), (TaskPriority)(i % 4), i % 3 == 0 ? null : now.AddHours(i - 50))).ToList();

        var stopwatch = Stopwatch.StartNew();
        var ranked = OfflineRanker.Rank(tasks, now);
        stopwatch.Stop();

        Assert.Equal(200, ranked.Count);
        Assert.True(stopwatch.ElapsedMilliseconds < LimitMs, $"Ранжування: {stopwatch.ElapsedMilliseconds} мс");
    }
}
