using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscoBox.Core.Models;
using DiscoBox.App.Services;

namespace DiscoBox.App.ViewModels;

public partial class JobRunViewModel : ObservableObject
{
    [ObservableProperty]
    private string account = "";

    [ObservableProperty]
    private string status = "pending";

    [ObservableProperty]
    private string statusText = "Pending";

    [ObservableProperty]
    private string note = "";
}

public partial class TraceItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string time = "";

    [ObservableProperty]
    private string message = "";
}

public partial class JobViewModel : ObservableObject
{
    public Job Model { get; }

    public CancellationTokenSource Cancellation { get; } = new();

    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private string status = "queued";

    [ObservableProperty]
    private string statusText = "Queued";

    [ObservableProperty]
    private string createdAt = "";

    [ObservableProperty]
    private string countersText = "";

    public ObservableCollection<JobRunViewModel> Runs { get; } = new();

    public ObservableCollection<TraceItemViewModel> Trace { get; } = new();

    public JobViewModel(Job model)
    {
        Model = model;
        SyncHeader();
    }

    public void SyncHeader()
    {
        Name = Model.Name;
        Status = Model.Status.ToString().ToLowerInvariant();
        StatusText = Model.Status.ToString();
        CreatedAt = Model.CreatedAt.ToLocalTime().ToString("HH:mm:ss");
        Recount();
    }

    public void Recount()
    {
        var success = Model.Runs.Count(r => r.Status == RunStatus.Success);
        var failed = Model.Runs.Count(r => r.Status == RunStatus.Failed);
        var skipped = Model.Runs.Count(r => r.Status == RunStatus.Skipped);
        var left = Model.Runs.Count(r => r.Status is RunStatus.Pending or RunStatus.Running);
        CountersText = $"{success} ok / {failed} failed / {skipped} skipped / {left} left";
    }

    public void SyncRuns(IReadOnlyDictionary<string, string> accountNames)
    {
        Runs.Clear();
        foreach (var run in Model.Runs)
        {
            Runs.Add(new JobRunViewModel
            {
                Account = accountNames.GetValueOrDefault(run.AccountId, run.AccountId[..8]),
                Status = run.Status.ToString().ToLowerInvariant(),
                StatusText = run.Status.ToString(),
                Note = run.Note,
            });
        }
    }

    public void SyncTrace(IEnumerable<JobEvent> events)
    {
        Trace.Clear();
        foreach (var evt in events.Reverse())
        {
            Trace.Add(new TraceItemViewModel
            {
                Time = evt.Time.ToLocalTime().ToString("HH:mm:ss"),
                Message = evt.Message,
            });
        }
    }
}

public partial class TasksPageViewModel : ObservableObject
{
    private readonly DispatcherTimer refreshTimer;

    public ObservableCollection<JobViewModel> Jobs { get; } = new();

    [ObservableProperty]
    private JobViewModel? selectedJob;

    [ObservableProperty]
    private string footerMessage = "Ready";

    public string SummaryText =>
        $"{Jobs.Count} jobs • {Jobs.Count(j => j.Model.Status == JobStatus.Running)} running";

    public TasksPageViewModel()
    {
        // HACK: polling timer because engine workers write events from background threads
        SyncJobList();
        refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        refreshTimer.Tick += (_, _) =>
        {
            SyncJobList();
            RefreshSelected();
        };
        refreshTimer.Start();
    }

    partial void OnSelectedJobChanged(JobViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelectedJob));
        RefreshSelected();
    }

    public bool HasSelectedJob => SelectedJob is not null;

    private void SyncJobList()
    {
        // TODO virtualize the job list if people keep hundreds of jobs around
        var known = Jobs.Select(j => j.Model.Id).ToHashSet();
        var engineJobs = AppServices.Engine.Jobs;
        for (var i = engineJobs.Count - 1; i >= 0; i--)
        {
            var job = engineJobs[i];
            if (known.Add(job.Id))
            {
                Jobs.Insert(0, new JobViewModel(job));
            }
        }

        OnPropertyChanged(nameof(SummaryText));
    }

    public void RefreshSelected()
    {
        if (SelectedJob is null)
        {
            return;
        }

        var names = AppServices.Accounts.ToDictionary(a => a.Id, a => a.Username);
        SelectedJob.SyncHeader();
        SelectedJob.SyncRuns(names);
        SelectedJob.SyncTrace(AppServices.JobStore.LoadEvents(SelectedJob.Model.Id));
        OnPropertyChanged(nameof(SummaryText));
    }

    [RelayCommand]
    private async Task RetryFailedAsync()
    {
        if (SelectedJob is null)
        {
            FooterMessage = "Select a job first";
            return;
        }

        var vm = SelectedJob;
        var retry = vm.Model.Runs.Count(r => r.Status is RunStatus.Failed or RunStatus.Skipped);
        if (retry == 0)
        {
            FooterMessage = "Nothing to retry in this job";
            return;
        }

        var models = AppServices.Accounts
            .Where(a => vm.Model.Runs.Any(r => r.AccountId == a.Id))
            .ToList();
        FooterMessage = $"Retrying {retry} runs";
        await Task.Run(() =>
            AppServices.Engine.RetryFailedAsync(vm.Model, models, AppServices.Settings.Concurrency, vm.Cancellation.Token));
        if (vm.Model.Action == "check_status")
        {
            AppServices.MergeDuplicateAccounts();
        }

        AppServices.PersistAccounts();
        AppServices.Pool.Persist();
        RefreshSelected();
        FooterMessage = $"Job {vm.Model.Status}: {vm.CountersText}";
    }

    [RelayCommand]
    private void CancelJob()
    {
        if (SelectedJob is null || SelectedJob.Model.Status != JobStatus.Running)
        {
            FooterMessage = "Select a running job to cancel";
            return;
        }

        SelectedJob.Cancellation.Cancel();
        FooterMessage = "Cancellation requested (applies between runs)";
    }
}
