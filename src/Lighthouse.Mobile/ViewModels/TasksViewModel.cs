using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Lighthouse.Mobile.Localization;
using Lighthouse.Mobile.Models;
using Lighthouse.Mobile.Services.Auth;
using Lighthouse.Mobile.Services.Notifications;
using Lighthouse.Mobile.Services.Sync;
using Lighthouse.Mobile.Services.Tasks;
using Lighthouse.Shared.Enums;

namespace Lighthouse.Mobile.ViewModels;

/// <summary>Група завдань за пріоритетом (заголовок із кольоровою точкою й лічильником).</summary>
public sealed class TaskGroup(string title, Color dotColor, IEnumerable<TaskModel> items) : List<TaskModel>(items)
{
    public string Title { get; } = title;
    public Color DotColor { get; } = dotColor;
}

public sealed partial class TasksViewModel(
    ITaskSvc tasks, ISyncSvc sync, IAuth auth, LocalizationService loc, AdviceBannerViewModel banner, INotif notif)
    : ObservableObject
{
    /// <summary>
    /// Серіалізує перезавантаження списку: події Changed/DataChanged можуть надходити майже одночасно,
    /// і без черги старіший запуск, що завершився пізніше, перезаписав би результат новішого.
    /// </summary>
    private readonly SemaphoreSlim _loadGate = new(1, 1);

    public AdviceBannerViewModel Banner => banner;

    [ObservableProperty]
    private bool _isRefreshing;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _dateText = string.Empty;

    [ObservableProperty]
    private string _progressText = "0 / 0";

    [ObservableProperty]
    private double _progress;

    /// <summary>
    /// Текст порожнього стану: відрізняє «завдань немає взагалі» від «усі завдання виконані раніше
    /// й тому приховані зі списку на сьогодні».
    /// </summary>
    [ObservableProperty]
    private string _emptyText = string.Empty;

    public ObservableCollection<TaskGroup> Groups { get; } = [];

    public async Task AttachAsync()
    {
        Detach(); // без подвійної підписки
        tasks.Changed += OnDataChanged;
        sync.DataChanged += OnDataChanged;
        sync.StatusChanged += OnStatusChanged;
        auth.SessionExpired += OnSessionExpired;
        loc.PropertyChanged += OnLanguageChanged;

        await tasks.MergeDuplicateCategoriesAsync();
        await tasks.RecoverAsync();
        sync.Start();
        await LoadAsync();
        if (!Preferences.Default.Get("notif.asked", false))
        {
            Preferences.Default.Set("notif.asked", true);
            _ = notif.RequestPermissionAsync(); // дозвіл на сповіщення запитується один раз при першому відкритті
        }
        _ = Banner.RefreshAsync(force: true);
        UpdateStatus(sync.Status);
    }

    public void Detach()
    {
        tasks.Changed -= OnDataChanged;
        sync.DataChanged -= OnDataChanged;
        sync.StatusChanged -= OnStatusChanged;
        auth.SessionExpired -= OnSessionExpired;
        loc.PropertyChanged -= OnLanguageChanged;
    }

    public Task ToggleAsync(TaskModel task) => tasks.SetCompletedAsync(task.Id, !task.IsCompleted);

    public Task OpenAsync(TaskModel task) =>
        Shell.Current.GoToAsync($"{nameof(Views.TaskEditPage)}?id={task.Id}");

    [RelayCommand]
    private Task NewTaskAsync() => Shell.Current.GoToAsync(nameof(Views.TaskEditPage));

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsRefreshing = true;
        try
        {
            await sync.SyncNowAsync();
            await LoadAsync();
            await Banner.RefreshAsync(force: true);
        }
        finally
        {
            IsRefreshing = false;
        }
    }

    /// <summary>Перечитує завдання з локальної БД. Виклики виконуються по черзі.</summary>
    private async Task LoadAsync()
    {
        await _loadGate.WaitAsync();
        try
        {
            await LoadCoreAsync();
        }
        finally
        {
            _loadGate.Release();
        }
    }

    private async Task LoadCoreAsync()
    {
        var culture = CultureInfo.CurrentCulture;
        var now = DateTime.Now;
        var today = now.Date;
        var endOfToday = today.AddDays(1);

        var all = await tasks.GetTasksAsync();
        Banner.Prune(all.Where(t => !t.IsCompleted).Select(t => t.Id).ToHashSet());
        _ = Banner.RefreshAsync();
        var categories = (await tasks.GetCategoriesAsync()).ToDictionary(c => c.Id);

        // Денний прогрес: завдання з дедлайном до кінця сьогодні (разом із простроченими) + виконані сьогодні.
        var visible = new List<TaskModel>();
        int done = 0, planned = 0, hiddenCompleted = 0;
        foreach (var task in all)
        {
            DateTime? completed = task.CompletedAtUtc is { } c ? ToLocal(c) : null;
            DateTime? deadline = task.DeadlineUtc is { } d ? ToLocal(d) : null;

            if (completed is { } completedLocal)
            {
                if (completedLocal.Date != today)
                {
                    hiddenCompleted++; // старі виконані не показуємо (лишаються в аналітиці)
                    continue;
                }

                done++;
                planned++;
            }
            else if (deadline is null || deadline.Value < endOfToday)
            {
                planned++;
            }

            Decorate(task, deadline, categories, now, today, culture);
            visible.Add(task);
        }

        var ordered = visible
            .OrderBy(t => t.IsCompleted)
            .ThenBy(t => t.DeadlineUtc ?? DateTime.MaxValue)
            .ThenBy(t => t.Title)
            .ToList();

        Groups.Clear();
        AddGroup("Group_Critical", "#E05C5C", ordered.Where(t => t.Priority == TaskPriority.Critical));
        AddGroup("Group_High", "#E8A23A", ordered.Where(t => t.Priority == TaskPriority.High));
        AddGroup("Group_Medium", "#5B9BD5", ordered.Where(t => t.Priority == TaskPriority.Medium));
        AddGroup("Group_Low", "#4CAF7D", ordered.Where(t => t.Priority == TaskPriority.Low));

        EmptyText = hiddenCompleted > 0
            ? loc.Get("Tasks_NoActive", hiddenCompleted)
            : loc["Tasks_Empty"];

        Progress = planned == 0 ? 0 : (double)done / planned;
        ProgressText = $"{done} / {planned}";

        var date = now.ToString("dddd, d MMMM", culture);
        DateText = char.ToUpper(date[0], culture) + date[1..];
    }

    private void AddGroup(string titleKey, string colorHex, IEnumerable<TaskModel> items)
    {
        var list = items.ToList();
        if (list.Count > 0)
        {
            Groups.Add(new TaskGroup(loc[titleKey], Color.FromArgb(colorHex), list));
        }
    }

    private void Decorate(
        TaskModel task, DateTime? deadline, Dictionary<Guid, CategoryModel> categories,
        DateTime now, DateTime today, CultureInfo culture)
    {
        if (task.CategoryId is { } categoryId && categories.TryGetValue(categoryId, out var category))
        {
            task.CategoryName = category.Name;
        }

        if (task.IsCompleted)
        {
            task.DueText = loc["Due_Completed"];
            return;
        }

        if (deadline is not { } due)
        {
            return;
        }

        var time = due.ToString("t", culture);
        task.DueText = due.Date == today ? loc.Get("Due_Today", time)
            : due.Date == today.AddDays(1) ? loc.Get("Due_Tomorrow", time)
            : due.ToString("d MMM, t", culture);

        if (due < now)
        {
            task.IsOverdue = true;
            task.DueText = loc["Due_Overdue"] + " · " + task.DueText;
        }
    }

    private static DateTime ToLocal(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();

    private void OnDataChanged() => MainThread.BeginInvokeOnMainThread(async () => await LoadAsync());

    private void OnStatusChanged(SyncStatus status) => MainThread.BeginInvokeOnMainThread(() => UpdateStatus(status));

    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            UpdateStatus(sync.Status);
            await LoadAsync();
            await Banner.RefreshAsync(force: true);
        });

    private void OnSessionExpired() => MainThread.BeginInvokeOnMainThread(async () =>
    {
        Detach();
        await Shell.Current.GoToAsync("//welcome");
    });

    private void UpdateStatus(SyncStatus status)
    {
        StatusText = status switch
        {
            SyncStatus.Syncing => loc["Sync_Syncing"],
            SyncStatus.Offline => loc["Sync_Offline"],
            SyncStatus.Error => loc["Sync_Error"],
            _ => string.Empty
        };

        if (status == SyncStatus.Error)
        {
            _ = ShowErrorDetailAsync();
        }
        
        if (status == SyncStatus.Idle)
        {
            // Синхронізація завершилась: сервер уже знає про зміни, тож оновлюємо поради (ліміт доби, нестача часу, відгуки).
            MainThread.BeginInvokeOnMainThread(() => _ = Banner.RefreshAsync(force: true));
        }
    }

    private async Task ShowErrorDetailAsync()
    {
        var diagnostics = await sync.GetDiagnosticsAsync();
        if (diagnostics.LastError is { } error)
        {
            MainThread.BeginInvokeOnMainThread(() => StatusText = $"{loc["Sync_Error"]}: {error}");
        }
    }
}