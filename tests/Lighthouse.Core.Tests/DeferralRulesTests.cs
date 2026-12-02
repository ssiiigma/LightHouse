using Lighthouse.Core.AI;
using Xunit;

namespace Lighthouse.Core.Tests;

/// <summary>Правила пропозиції перенести завдання на наступну добу та визначення нового користувача.</summary>
public class DeferralRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 10, 9, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Tonight = new(2026, 11, 10, 23, 0, 0, DateTimeKind.Utc);

    private const int Low = 0, Medium = 1, High = 2, Critical = 3;

    private static ConstraintTask Make(int priority, double score, DateTime? deadline, bool layer1 = false) =>
        new(Guid.NewGuid(), score, layer1, deadline, null, priority);

    private static IReadOnlyList<Guid> Defer(IReadOnlyList<ConstraintTask> tasks, int limit) =>
        ConstraintChecker.Evaluate(tasks, limit, Now, TimeZoneInfo.Utc).DeferralSuggestions;

    [Fact]
    public void ControlExample_SevenLowTasksToday_MovesOnlyTheExcessLowOnes()
    {
        var lows = Enumerable.Range(0, 7).Select(i => Make(Low, 0.10 + i * 0.01, Tonight)).ToList();
        var undated = Make(Medium, 0.15, null);
        var farHigh = Make(High, 0.41, Now.AddDays(3));
        var tasks = lows.Append(undated).Append(farHigh).ToList();

        var result = Defer(tasks, limit: 5); // сьогодні: 7 + 1 без дедлайну = 8, надлишок 3

        var lowIds = lows.Select(t => t.Id).ToHashSet();
        Assert.Equal(3, result.Count);
        Assert.All(result, id => Assert.Contains(id, lowIds));
        Assert.DoesNotContain(farHigh.Id, result);
    }

    [Fact]
    public void HighAndCritical_AreNeverSuggested_EvenWhenDueToday()
    {
        var high = Make(High, 0.05, Tonight);
        var critical = Make(Critical, 0.01, Tonight);
        var low = Make(Low, 0.90, Tonight);

        var result = Defer(new[] { high, critical, low }, limit: 1); // надлишок 2, але придатне лише одне

        Assert.Equal(new[] { low.Id }, result);
    }

    [Fact]
    public void LowComesBeforeMedium_ThenLowerScoreFirst()
    {
        var medium = Make(Medium, 0.05, Tonight);
        var lowA = Make(Low, 0.30, Tonight);
        var lowB = Make(Low, 0.20, Tonight);

        var result = Defer(new[] { medium, lowA, lowB }, limit: 1); // надлишок 2

        Assert.Equal(new[] { lowB.Id, lowA.Id }, result);
    }

    [Fact]
    public void FarDeadlines_DoNotCountTowardsTodaysLoad()
    {
        var today = new[] { Make(Low, 0.1, Tonight), Make(Low, 0.2, Tonight), Make(Medium, 0.3, Tonight) };
        var far = Enumerable.Range(0, 5).Select(_ => Make(Low, 0.1, Now.AddDays(3)));

        Assert.Empty(Defer(today.Concat(far).ToList(), limit: 3));
    }

    [Fact]
    public void OverdueAndUndatedTasks_CountTowardsLoad_ButAreNotSuggested()
    {
        var undated = Make(Medium, 0.10, null);
        var overdue = Make(Low, 0.10, Now.AddHours(-1));
        var dueToday = Make(Low, 0.20, Tonight);

        var result = Defer(new[] { undated, overdue, dueToday }, limit: 1);

        Assert.Equal(new[] { dueToday.Id }, result);
    }

    [Fact]
    public void Layer1Tasks_AreNeverSuggested()
    {
        var urgent = Make(Low, 0.01, Tonight, layer1: true);
        var normal = Make(Low, 0.50, Tonight);

        var result = Defer(new[] { urgent, normal }, limit: 1);

        Assert.Equal(new[] { normal.Id }, result);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(40, true)]
    public void PersonalLimit_NeedsAtLeastTenCompletedTasks(int completed, bool enough) =>
        Assert.Equal(enough, ConstraintChecker.HasEnoughHistory(completed));

    [Fact]
    public void WithoutPersonalHistory_LimitIsFive() =>
        Assert.Equal(5, ConstraintChecker.DailyLimit(null));
}