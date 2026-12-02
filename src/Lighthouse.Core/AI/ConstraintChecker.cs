namespace Lighthouse.Core.AI;

/// <summary>
/// Завдання у вигляді, потрібному для перевірки обмежень (вже відсортоване за рангом).
/// Priority: 0 низький, 1 середній, 2 високий, 3 критичний.
/// </summary>
public sealed record ConstraintTask(
    Guid Id, double Score, bool IsLayer1, DateTime? DeadlineUtc, int? EstimatedMinutes, int Priority = 1);

public sealed record ConstraintResult(
    int DailyLimit,
    IReadOnlyList<Guid> DeferralSuggestions,
    IReadOnlyList<Guid> DoNotFit);

/// <summary>
/// Обмеження: денний ліміт L = max(3, ceil(1.5·M)) (M — медіана виконаних за добу; користувачу з історією менше
/// десяти виконаних завдань L = 5), пропозиції перенести зайві завдання на наступну добу та виявлення завдань,
/// що не вкладаються в час до дедлайну.
/// </summary>
public static class ConstraintChecker
{
    public const int NewUserLimit = 5;
    public const int MinimumLimit = 3;
    public const double LimitFactor = 1.5;

    /// <summary>Скільки виконаних завдань потрібно в історії, щоб ліміт рахувався за медіаною, а не дорівнював 5.</summary>
    public const int MinCompletedForPersonalLimit = 10;

    /// <summary>Найвищий пріоритет, який дозволено пропонувати для перенесення (1 — середній).</summary>
    private const int MaxDeferrablePriority = 1;

    public static bool HasEnoughHistory(int completedTotal) => completedTotal >= MinCompletedForPersonalLimit;

    public static int DailyLimit(double? medianCompletedPerDay) =>
        medianCompletedPerDay is { } median
            ? Math.Max(MinimumLimit, (int)Math.Ceiling(LimitFactor * median))
            : NewUserLimit;

    public static ConstraintResult Evaluate(
        IReadOnlyList<ConstraintTask> openTasks, int dailyLimit, DateTime nowUtc, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(openTasks);
        ArgumentNullException.ThrowIfNull(zone);

        var now = ZoneTime.ToUtc(nowUtc);
        return new ConstraintResult(
            dailyLimit,
            SuggestDeferrals(openTasks, dailyLimit, now, zone),
            FindTasksThatDoNotFit(openTasks, now));
    }

    /// <summary>
    /// Навантаження дня — відкриті завдання, що стосуються сьогодні: прострочені, з дедлайном до кінця сьогодні
    /// та без дедлайну. Якщо воно перевищує ліміт, пропонується перенести надлишок на наступну добу. Переносяться
    /// лише завдання з дедлайном сьогодні (не прострочені, не з шару 1) низького чи середнього пріоритету:
    /// спершу низькі, у межах рівня — з меншою оцінкою. Високі й критичні, а також завдання без дедлайну
    /// та з далеким дедлайном не пропонуються.
    /// </summary>
    private static List<Guid> SuggestDeferrals(
        IReadOnlyList<ConstraintTask> tasks, int dailyLimit, DateTime now, TimeZoneInfo zone)
    {
        var localToday = TimeZoneInfo.ConvertTimeFromUtc(now, zone).Date;
        var endOfToday = ZoneTime.LocalMidnightToUtc(localToday.AddDays(1), zone);

        var load = tasks.Count(t => t.DeadlineUtc is not { } d || ZoneTime.ToUtc(d) < endOfToday);
        var excess = load - dailyLimit;
        if (excess <= 0)
        {
            return [];
        }

        return tasks
            .Where(t => !t.IsLayer1
                        && t.Priority <= MaxDeferrablePriority
                        && t.DeadlineUtc is { } d
                        && ZoneTime.ToUtc(d) >= now
                        && ZoneTime.ToUtc(d) < endOfToday)
            .OrderBy(t => t.Priority)
            .ThenBy(t => t.Score)
            .ThenBy(t => t.Id)
            .Take(excess)
            .Select(t => t.Id)
            .ToList();
    }

    /// <summary>
    /// Завдання з дедлайном і оцінкою розглядаються в порядку дедлайнів; воно «не вкладається», якщо сумарна
    /// оцінка його та всіх попередніх перевищує час, що лишився до його дедлайну. Прострочені пропускаються.
    /// </summary>
    private static List<Guid> FindTasksThatDoNotFit(IReadOnlyList<ConstraintTask> tasks, DateTime now)
    {
        var result = new List<Guid>();
        var cumulativeMinutes = 0.0;

        var candidates = tasks
            .Where(t => t.DeadlineUtc is not null && t.EstimatedMinutes is > 0)
            .Select(t => (Task: t, Deadline: ZoneTime.ToUtc(t.DeadlineUtc!.Value)))
            .Where(item => item.Deadline > now)
            .OrderBy(item => item.Deadline)
            .ThenBy(item => item.Task.Id);

        foreach (var (task, deadline) in candidates)
        {
            cumulativeMinutes += task.EstimatedMinutes!.Value;
            if (cumulativeMinutes > (deadline - now).TotalMinutes)
            {
                result.Add(task.Id);
            }
        }

        return result;
    }
}