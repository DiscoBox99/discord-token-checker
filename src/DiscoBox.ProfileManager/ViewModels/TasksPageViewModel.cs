using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DiscoBox.ProfileManager.ViewModels;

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

    public CancellationTokenSource? Cancellation { get; set; }

    public void Recount()
    {
        var success = Runs.Count(r => r.Status == "success");
        var failed = Runs.Count(r => r.Status == "failed");
        var skipped = Runs.Count(r => r.Status == "skipped");
        var pending = Runs.Count(r => r.Status is "pending" or "running");
        CountersText = $"{success} ok / {failed} failed / {skipped} skipped / {pending} left";
    }
}

public partial class TasksPageViewModel : ObservableObject
{
    private static readonly string[] SampleAccounts =
    {
        "nightowl_88", "k.marlow", "pixiedust", "ravenclaw22",
        "moonpie_x", "silentbob", "quartz77", "velvet_fox",
    };

    public ObservableCollection<JobViewModel> Jobs { get; } = new();

    public IReadOnlyList<string> Selections { get; } =
        new[] { "All accounts", "Group: default", "Group: farm", "Group: premium", "Tag: batch-1" };

    public IReadOnlyList<string> Actions { get; } =
        new[] { "check_status", "verify_proxy", "assign_proxy", "release_proxy" };

    [ObservableProperty]
    private string selection = "All accounts";

    [ObservableProperty]
    private string action = "check_status";

    [ObservableProperty]
    private string concurrency = "3";

    [ObservableProperty]
    private JobViewModel? selectedJob;

    [ObservableProperty]
    private string footerMessage = "Ready";

    public bool HasSelectedJob => SelectedJob is not null;

    public string SummaryText =>
        $"{Jobs.Count} jobs • {Jobs.Count(j => j.Status == "running")} running";

    partial void OnSelectedJobChanged(JobViewModel? value) =>
        OnPropertyChanged(nameof(HasSelectedJob));

    [RelayCommand]
    private async Task CreateJobAsync()
    {
        var job = new JobViewModel
        {
            Name = $"{Action} • {Selection}",
            Status = "running",
            StatusText = "Running",
            CreatedAt = DateTime.Now.ToString("HH:mm:ss"),
            Cancellation = new CancellationTokenSource(),
        };

        var pool = Selection switch
        {
            "Group: farm" => SampleAccounts.Where(a => a is "quartz77" or "velvet_fox").ToArray(),
            "Group: premium" => SampleAccounts.Where(a => a == "silentbob").ToArray(),
            "Tag: batch-1" => SampleAccounts.Where(a => a is "pixiedust" or "silentbob" or "quartz77" or "velvet_fox").ToArray(),
            "Group: default" => SampleAccounts.Where(a => !("quartz77,velvet_fox,silentbob").Contains(a)).ToArray(),
            _ => SampleAccounts,
        };

        foreach (var account in pool)
        {
            job.Runs.Add(new JobRunViewModel { Account = account });
        }

        job.Recount();
        Jobs.Insert(0, job);
        SelectedJob = job;
        OnPropertyChanged(nameof(SummaryText));
        FooterMessage = $"Job created: {job.Name} ({job.Runs.Count} runs)";
        await RunJobAsync(job);
    }

    [RelayCommand]
    private async Task RetryFailedAsync()
    {
        if (SelectedJob is null)
        {
            FooterMessage = "Select a job first";
            return;
        }

        var job = SelectedJob;
        var retry = job.Runs.Where(r => r.Status is "failed" or "skipped").ToList();
        if (retry.Count == 0)
        {
            FooterMessage = "Nothing to retry in this job";
            return;
        }

        foreach (var run in retry)
        {
            run.Status = "pending";
            run.StatusText = "Pending";
            run.Note = "";
        }

        job.Status = "running";
        job.StatusText = "Running";
        job.Cancellation = new CancellationTokenSource();
        job.Recount();
        FooterMessage = $"Retrying {retry.Count} runs";
        await RunJobAsync(job);
    }

    [RelayCommand]
    private void CancelJob()
    {
        if (SelectedJob is null || SelectedJob.Status != "running")
        {
            FooterMessage = "Select a running job to cancel";
            return;
        }

        SelectedJob.Cancellation?.Cancel();
        FooterMessage = "Cancellation requested (between runs)";
    }

    private async Task RunJobAsync(JobViewModel job)
    {
        var token = job.Cancellation?.Token ?? CancellationToken.None;
        job.Trace.Add(Now($"job started: {job.Name}"));

        var limit = int.TryParse(Concurrency, out var parsed) && parsed > 0 ? parsed : 3;
        var queue = new Queue<JobRunViewModel>(job.Runs.Where(r => r.Status == "pending"));
        var workers = Enumerable.Range(0, Math.Min(limit, queue.Count))
            .Select(_ => WorkerAsync(queue, job, token))
            .ToList();
        await Task.WhenAll(workers);

        if (token.IsCancellationRequested)
        {
            foreach (var run in job.Runs.Where(r => r.Status is "pending" or "running"))
            {
                run.Status = "skipped";
                run.StatusText = "Skipped";
                run.Note = "cancelled";
            }

            job.Status = "cancelled";
            job.StatusText = "Cancelled";
            job.Trace.Add(Now("job cancelled between runs"));
        }
        else
        {
            job.Status = "done";
            job.StatusText = "Done";
            job.Trace.Add(Now("job finished"));
        }

        job.Recount();
        OnPropertyChanged(nameof(SummaryText));
        FooterMessage = $"Job {job.Status}: {job.CountersText}";
    }

    private async Task WorkerAsync(Queue<JobRunViewModel> queue, JobViewModel job, CancellationToken token)
    {
        var random = new Random();
        while (queue.Count > 0 && !token.IsCancellationRequested)
        {
            var run = queue.Dequeue();
            run.Status = "running";
            run.StatusText = "Running";
            job.Trace.Add(Now($"{job.Name.Split(' ')[0]} → {run.Account}: started"));

            await Task.Delay(400 + random.Next(0, 500));
            if (token.IsCancellationRequested)
            {
                run.Status = "pending";
                run.StatusText = "Pending";
                continue;
            }

            var ok = random.Next(0, 100) < 80;
            run.Status = ok ? "success" : "failed";
            run.StatusText = ok ? "Success" : "Failed";
            run.Note = ok ? "" : "transport error: proxy timeout";
            job.Trace.Add(Now($"{run.Account}: {(ok ? "success" : "failed (proxy timeout)")}"));
            job.Recount();
        }
    }

    private static TraceItemViewModel Now(string message) => new()
    {
        Time = DateTime.Now.ToString("HH:mm:ss"),
        Message = message,
    };
}
