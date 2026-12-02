namespace Lighthouse.Shared.Scheduling;

/// <summary>Перетворення «години + хвилини» в загальну кількість хвилин і назад (орієнтовна тривалість завдання).</summary>
public static class DurationMath
{
    public const int MaxMinutes = 1440;

    /// <returns>Хвилини від 1 до 1440 або null, якщо нічого не введено чи результат нульовий.</returns>
    public static int? Combine(int? hours, int? minutes)
    {
        if (hours is null && minutes is null)
        {
            return null;
        }

        var total = Math.Max(0, hours ?? 0) * 60L + Math.Max(0, minutes ?? 0);
        return total <= 0 ? null : (int)Math.Min(total, MaxMinutes);
    }

    public static (int Hours, int Minutes) Split(int totalMinutes)
    {
        var total = Math.Clamp(totalMinutes, 0, MaxMinutes);
        return (total / 60, total % 60);
    }
}