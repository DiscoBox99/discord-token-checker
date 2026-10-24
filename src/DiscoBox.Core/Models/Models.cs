using System.Text.Json.Serialization;
using DiscoBox.Core.Storage;

namespace DiscoBox.Core.Models;

[JsonConverter(typeof(LenientEnumConverter<AccountStatus>))]
public enum AccountStatus
{
    Unchecked,
    Valid,
    Invalid,
    Locked,
    Limited,
    RateLimited,
    Error,
}

[JsonConverter(typeof(LenientEnumConverter<ProxyMode>))]
public enum ProxyMode
{
    Random,
    Manual,
}

[JsonConverter(typeof(LenientEnumConverter<ProxyStatus>))]
public enum ProxyStatus
{
    Valid,
    InUse,
    Dead,
}

[JsonConverter(typeof(LenientEnumConverter<RunStatus>))]
public enum RunStatus
{
    Pending,
    Running,
    Success,
    Failed,
    Skipped,
}

[JsonConverter(typeof(LenientEnumConverter<JobStatus>))]
public enum JobStatus
{
    Queued,
    Running,
    Done,
    Cancelled,
}

public class Account
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Username { get; set; } = "";

    public string UserId { get; set; } = "";

    public string Token { get; set; } = "";

    public string? Email { get; set; }

    public string? Password { get; set; }

    public ProxyMode ProxyMode { get; set; } = ProxyMode.Random;

    public string? ProxyUrl { get; set; }

    public string Group { get; set; } = "default";

    public List<string> Tags { get; set; } = new();

    public string Notes { get; set; } = "";

    public AccountStatus Status { get; set; } = AccountStatus.Unchecked;

    public DateTime? LastChecked { get; set; }

    public string LastTaskName { get; set; } = "";

    public RunStatus? LastTaskResult { get; set; }

    public DateTime? LastTaskTime { get; set; }

    public int? StatsServers { get; set; }

    public int? StatsChats { get; set; }

    public int? StatsFriends { get; set; }

    public DateTime? StatsAt { get; set; }

    public int DailySent { get; set; }

    public string DailySentDate { get; set; } = "";

    public DateTime? LastSendRunAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class TemplatePool
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    public List<string> Texts { get; set; } = new();
}

public class ProxyLine
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Url { get; set; } = "";

    public string? Country { get; set; }

    public ProxyStatus Status { get; set; } = ProxyStatus.Valid;

    public string? SessionId { get; set; }

    public int InUseCount { get; set; }

    public int FailStreak { get; set; }

    public DateTime? LastCheck { get; set; }

    public string? ExitIp { get; set; }
}

public class JobRun
{
    public string AccountId { get; set; } = "";

    public RunStatus Status { get; set; } = RunStatus.Pending;

    public string Note { get; set; } = "";

    public DateTime? StartedAt { get; set; }

    public DateTime? FinishedAt { get; set; }
}

public class Job
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "";

    public string Selection { get; set; } = "";

    public string Action { get; set; } = "";

    public Dictionary<string, string> Params { get; set; } = new();

    public JobStatus Status { get; set; } = JobStatus.Queued;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<JobRun> Runs { get; set; } = new();
}

public class JobEvent
{
    public DateTime Time { get; set; } = DateTime.UtcNow;

    public string Level { get; set; } = "info";

    public string Message { get; set; } = "";
}

public class AppSettings
{
    public string? DataDir { get; set; }

    public string ChromePath { get; set; } = "";

    public string GostPath { get; set; } = "";

    public int Concurrency { get; set; } = 3;

    public string LogLevel { get; set; } = "Info";

    public int SendDailyCap { get; set; }

    public int SendCooldownHours { get; set; }

    public bool NaturalMode { get; set; } = true;

    public bool TypingIndicator { get; set; } = true;
}
