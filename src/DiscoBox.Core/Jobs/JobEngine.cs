using DiscoBox.Core.Logging;
using DiscoBox.Core.Models;
using DiscoBox.Core.Proxy;
using DiscoBox.Core.Storage;

namespace DiscoBox.Core.Jobs;

public record RunOutcome(bool Ok, string Note = "", bool ProxyDead = false);

public class JobContext
{
    public required Account Account { get; init; }

    public ResolvedProxy? Proxy { get; init; }

    public IReadOnlyDictionary<string, string> Params { get; init; } =
        new Dictionary<string, string>();

    public required FileLogger Logger { get; init; }

    public required Action<string, string> Emit { get; init; }
}

public interface IJobAction
{
    string Name { get; }

    bool NeedsProxy { get; }

    Task<RunOutcome> RunAsync(JobContext context, CancellationToken token);
}

public class JobEngine
{
    private readonly object gate = new();
    private readonly Dictionary<string, IJobAction> actions = new();
    private readonly HashSet<string> busyAccounts = new();
    private readonly List<Job> jobs = new();
    private readonly IJobStore store;
    private readonly ProxyResolver resolver;
    private readonly FileLogger logger;

    public JobEngine(IJobStore store, ProxyResolver resolver, FileLogger logger)
    {
        this.store = store;
        this.resolver = resolver;
        this.logger = logger;
    }

    public IReadOnlyList<Job> Jobs
    {
        get
        {
            lock (gate)
            {
                return jobs.ToList();
            }
        }
    }

    public void Register(IJobAction action) => actions[action.Name] = action;

    public void LoadExisting()
    {
        // TODO resume queued jobs after restart instead of marking them cancelled
        var existing = store.Load();
        lock (gate)
        {
            jobs.Clear();
            jobs.AddRange(existing);
            foreach (var job in jobs.Where(j => j.Status is JobStatus.Queued or JobStatus.Running))
            {
                job.Status = JobStatus.Cancelled;
                foreach (var run in job.Runs.Where(r => r.Status is RunStatus.Pending or RunStatus.Running))
                {
                    run.Status = RunStatus.Skipped;
                    run.Note = "app restarted";
                }
            }
        }
    }

    public Job CreateJob(string name, string actionName, string selection, IReadOnlyList<Account> accounts,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        if (!actions.ContainsKey(actionName))
        {
            throw new ArgumentException($"unknown action: {actionName}");
        }

        var job = new Job
        {
            Name = name,
            Action = actionName,
            Selection = selection,
            Status = JobStatus.Queued,
        };
        if (parameters is not null)
        {
            foreach (var pair in parameters)
            {
                job.Params[pair.Key] = pair.Value;
            }
        }
        foreach (var account in accounts)
        {
            job.Runs.Add(new JobRun { AccountId = account.Id });
        }

        lock (gate)
        {
            jobs.Insert(0, job);
        }

        store.Save(Jobs);
        return job;
    }

    public async Task RunAsync(Job job, IReadOnlyList<Account> accounts, int concurrency,
        CancellationToken token)
    {
        if (!actions.TryGetValue(job.Action, out var action))
        {
            job.Status = JobStatus.Done;
            return;
        }

        var byId = accounts.ToDictionary(a => a.Id);
        job.Status = JobStatus.Running;
        Emit(job, "info", $"job started: {job.Name} ({job.Runs.Count(r => r.Status == RunStatus.Pending)} runs)");

        var queue = new Queue<JobRun>(job.Runs.Where(r => r.Status == RunStatus.Pending));
        var workers = Enumerable.Range(0, Math.Min(Math.Max(1, concurrency), queue.Count))
            .Select(_ => WorkerAsync(job, action, queue, byId, token))
            .ToArray();
        await Task.WhenAll(workers);

        job.Status = token.IsCancellationRequested ? JobStatus.Cancelled : JobStatus.Done;
        foreach (var run in job.Runs.Where(r => r.Status is RunStatus.Pending or RunStatus.Running))
        {
            run.Status = RunStatus.Skipped;
            run.Note = "cancelled";
        }

        Emit(job, "info", $"job finished: {job.Status}");
        store.Save(Jobs);
    }

    public Task RetryFailedAsync(Job job, IReadOnlyList<Account> accounts, int concurrency,
        CancellationToken token)
    {
        foreach (var run in job.Runs.Where(r => r.Status is RunStatus.Failed or RunStatus.Skipped))
        {
            run.Status = RunStatus.Pending;
            run.Note = "";
        }

        return RunAsync(job, accounts, concurrency, token);
    }

    private async Task WorkerAsync(Job job, IJobAction action, Queue<JobRun> queue,
        IReadOnlyDictionary<string, Account> byId, CancellationToken token)
    {
        while (true)
        {
            JobRun run;
            lock (gate)
            {
                if (queue.Count == 0 || token.IsCancellationRequested)
                {
                    return;
                }

                run = queue.Dequeue();
            }

            if (!byId.TryGetValue(run.AccountId, out var account))
            {
                run.Status = RunStatus.Skipped;
                run.Note = "account not found";
                continue;
            }

            lock (gate)
            {
                if (busyAccounts.Contains(account.Id))
                {
                    run.Status = RunStatus.Skipped;
                    run.Note = "account busy in another task";
                    Emit(job, "warn", $"{account.Username}: skipped, account busy");
                    continue;
                }

                busyAccounts.Add(account.Id);
            }

            run.Status = RunStatus.Running;
            run.StartedAt = DateTime.UtcNow;
            ResolvedProxy? proxy = null;
            try
            {
                if (action.NeedsProxy)
                {
                    proxy = resolver.Resolve(account);
                    if (proxy is null)
                    {
                        run.Status = RunStatus.Failed;
                        run.Note = "no proxy available";
                        run.FinishedAt = DateTime.UtcNow;
                        Emit(job, "error", $"{account.Username}: no proxy available");
                        continue;
                    }
                }

                var context = new JobContext
                {
                    Account = account,
                    Proxy = proxy,
                    Params = job.Params,
                    Logger = logger,
                    Emit = (level, message) => Emit(job, level, $"{account.Username}: {message}"),
                };
                var outcome = await action.RunAsync(context, token);
                run.Status = outcome.Ok ? RunStatus.Success : RunStatus.Failed;
                run.Note = outcome.Note;
                if (outcome.ProxyDead && proxy is not null)
                {
                    resolver.ReportFailure(proxy);
                }
                else if (proxy is not null)
                {
                    resolver.Release(proxy);
                }

                Emit(job, outcome.Ok ? "info" : "error",
                    $"{account.Username}: {action.Name} {(outcome.Ok ? "ok" : outcome.Note)}");
            }
            catch (OperationCanceledException)
            {
                run.Status = RunStatus.Skipped;
                run.Note = "cancelled";
                if (proxy is not null)
                {
                    resolver.Release(proxy);
                }
            }
            catch (Exception exception)
            {
                run.Status = RunStatus.Failed;
                run.Note = exception.Message;
                if (proxy is not null)
                {
                    resolver.Release(proxy);
                }

                logger.Error("jobs", $"{job.Name}/{account.Username} infra failure", exception);
            }
            finally
            {
                run.FinishedAt = DateTime.UtcNow;
                lock (gate)
                {
                    busyAccounts.Remove(account.Id);
                }
            }
        }
    }

    private void Emit(Job job, string level, string message)
    {
        var evt = new JobEvent { Level = level, Message = message };
        store.AppendEvents(job.Id, new[] { evt });
        logger.Info("jobs", message);
    }
}
