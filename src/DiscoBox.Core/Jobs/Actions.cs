using DiscoBox.Core.Discord;
using DiscoBox.Core.Logging;
using DiscoBox.Core.Models;
using DiscoBox.Core.Net;
using DiscoBox.Core.Proxy;

namespace DiscoBox.Core.Jobs;

public class CheckStatusAction : IJobAction
{
    public string Name => "check_status";

    public bool NeedsProxy => true;

    public async Task<RunOutcome> RunAsync(JobContext context, CancellationToken token)
    {
        var client = new DiscordClient(context.Logger);
        var result = await client.CheckAccountAsync(context.Account.Token, context.Proxy?.Endpoint,
            token2: token);

        context.Account.Status = result.Status;
        context.Account.LastChecked = DateTime.UtcNow;
        if (result.Profile is not null)
        {
            context.Account.Username = result.Profile.Username;
            context.Account.UserId = result.Profile.Id;
            context.Account.Email = result.Profile.Email;
        }

        var note = result.Status.ToString().ToLowerInvariant();
        Record(context.Account, result.Status is not AccountStatus.Error);
        context.Emit("info", $"discord answered {(int?)result.StatusCode ?? 0}");

        return result.Status switch
        {
            AccountStatus.Error => new RunOutcome(false, $"transport: {result.Error}", ProxyDead: true),
            AccountStatus.RateLimited => new RunOutcome(false, "rate limited, retry later"),
            _ => new RunOutcome(true, note),
        };
    }

    internal static void Record(Account account, bool ok)
    {
        account.LastTaskName = "check_status";
        account.LastTaskResult = ok ? RunStatus.Success : RunStatus.Failed;
        account.LastTaskTime = DateTime.UtcNow;
    }
}

public class VerifyProxyAction : IJobAction
{
    private readonly ProxyPool pool;

    public VerifyProxyAction(ProxyPool pool)
    {
        this.pool = pool;
    }

    public string Name => "verify_proxy";

    public bool NeedsProxy => true;

    public async Task<RunOutcome> RunAsync(JobContext context, CancellationToken token)
    {
        var check = await EchoChecker.CheckAsync(context.Proxy!.Endpoint);

        if (check.Ok)
        {
            if (context.Proxy.PoolLineId is not null)
            {
                pool.RecordCheck(context.Proxy.PoolLineId, check.ExitIp);
            }

            CheckStatusAction.Record(context.Account, true);
            context.Account.LastTaskName = "verify_proxy";
            return new RunOutcome(true, $"exit {check.ExitIp} via {check.Service}");
        }

        CheckStatusAction.Record(context.Account, false);
        context.Account.LastTaskName = "verify_proxy";
        return check.Transient
            ? new RunOutcome(false, check.Error ?? "transient provider failure")
            : new RunOutcome(false, check.Error ?? "proxy unreachable", ProxyDead: true);
    }
}

public class SendChannelsAction : IJobAction
{
    private readonly Func<FileLogger, DiscordClient> clientFactory;
    private readonly Func<string, IReadOnlyList<string>?>? poolProvider;

    public SendChannelsAction(Func<FileLogger, DiscordClient>? clientFactory = null,
        Func<string, IReadOnlyList<string>?>? poolProvider = null)
    {
        this.clientFactory = clientFactory ?? (logger => new DiscordClient(logger));
        this.poolProvider = poolProvider;
    }

    public string Name => "send_channels";

    public bool NeedsProxy => true;

    public async Task<RunOutcome> RunAsync(JobContext context, CancellationToken token)
    {
        var text = Param(context, "text", "");
        var poolName = Param(context, "pool", "");
        IReadOnlyList<string>? poolTexts = null;
        if (poolName.Length > 0)
        {
            poolTexts = poolProvider?.Invoke(poolName);
            if (poolTexts is null || poolTexts.Count == 0)
            {
                return new RunOutcome(false, $"template pool '{poolName}' not found or empty");
            }
        }
        else if (string.IsNullOrWhiteSpace(text))
        {
            return new RunOutcome(false, "no message text given");
        }

        var delayMin = Math.Max(0, ParamInt(context, "delayMinMs", 5000));
        var delayMax = Math.Max(delayMin, ParamInt(context, "delayMaxMs", 15000));
        var maxChannels = Math.Max(0, ParamInt(context, "maxChannels", 0));
        var dailyCap = Math.Max(0, ParamInt(context, "dailyCap", 0));
        var cooldownHours = Math.Max(0, ParamInt(context, "cooldownHours", 0));
        var naturalMode = ParamBool(context, "naturalMode", true);
        var typing = ParamBool(context, "typing", true);

        var today = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var sentToday = context.Account.DailySentDate == today ? context.Account.DailySent : 0;
        if (dailyCap > 0 && sentToday >= dailyCap)
        {
            return new RunOutcome(false, $"daily cap reached ({sentToday}/{dailyCap} sends today)");
        }

        if (cooldownHours > 0 && context.Account.LastSendRunAt is DateTime lastRun)
        {
            var readyAt = lastRun.AddHours(cooldownHours);
            if (DateTime.UtcNow < readyAt)
            {
                return new RunOutcome(false, $"cooling down until {readyAt:yyyy-MM-dd HH:mm} UTC");
            }
        }

        var client = clientFactory(context.Logger);
        var proxy = context.Proxy?.Endpoint;

        context.Emit("info", "discovering guilds and channels");
        var guilds = await client.GetGuildsAsync(context.Account.Token, proxy, ct: token);
        if (guilds.Guilds.Count == 0)
        {
            if (guilds.StatusCode == 401)
            {
                context.Account.Status = AccountStatus.Invalid;
                CheckStatusAction.Record(context.Account, false);
                context.Account.LastTaskName = Name;
                return new RunOutcome(false, "dead token (401 on guilds)");
            }

            if (guilds.Error is not null && guilds.StatusCode is null)
            {
                return new RunOutcome(false, $"guild discovery transport failure: {guilds.Error}", ProxyDead: true);
            }

            CheckStatusAction.Record(context.Account, true);
            context.Account.LastTaskName = Name;
            return new RunOutcome(true, "account is in no guilds, nothing to send");
        }

        var discovered = await GuildDiscovery.CollectAsync(client, context.Account.Token, proxy,
            guilds.Guilds, Param(context, "guildFilter", ""), context.Emit, token);
        var sendable = discovered.Select(t => (t.Guild, t.Channel)).ToList();

        if (sendable.Count == 0)
        {
            CheckStatusAction.Record(context.Account, true);
            context.Account.LastTaskName = Name;
            return new RunOutcome(true, $"no sendable channels in {guilds.Guilds.Count} guilds");
        }

        var shuffled = sendable.OrderBy(_ => Random.Shared.Next()).ToList();
        // TODO jitter the worker start too, accounts currently kick off together
        if (maxChannels > 0 && shuffled.Count > maxChannels)
        {
            shuffled = shuffled.Take(maxChannels).ToList();
        }

        context.Emit("info", $"{shuffled.Count} sendable channels, sending");
        var bag = new List<string>();
        string NextText()
        {
            if (poolTexts is null)
            {
                return text;
            }

            if (bag.Count == 0)
            {
                bag.AddRange(poolTexts.OrderBy(_ => Random.Shared.Next()));
            }

            var pick = bag[^1];
            bag.RemoveAt(bag.Count - 1);
            return pick;
        }

        var sent = 0;
        var failed = 0;
        var capStopped = false;
        string? firstError = null;
        for (var i = 0; i < shuffled.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (dailyCap > 0 && sentToday + sent >= dailyCap)
            {
                capStopped = true;
                context.Emit("warn", $"daily cap {dailyCap} reached, stopping after {sent} sends");
                break;
            }

            var (guildName, channel) = shuffled[i];
            if (naturalMode)
            {
                var read = await client.ReadChannelAsync(context.Account.Token, proxy, channel.Id, ct: token);
                if (!read.Ok)
                {
                    context.Emit("warn", $"read #{channel.Name} before send failed: http {read.StatusCode}");
                }
            }

            if (typing)
            {
                await client.StartTypingAsync(context.Account.Token, proxy, channel.Id, ct: token);
            }

            var body = NextText();
            var outcome = await SendWithRetryAsync(client, context, channel.Id, body, token);

            if (outcome.DeadToken)
            {
                context.Account.Status = AccountStatus.Invalid;
                CheckStatusAction.Record(context.Account, false);
                context.Account.LastTaskName = Name;
                return new RunOutcome(false, $"token died mid-run (401), sent {sent}/{shuffled.Count}");
            }

            if (outcome.Captcha)
            {
                CheckStatusAction.Record(context.Account, false);
                context.Account.LastTaskName = Name;
                return new RunOutcome(false,
                    $"captcha on send — account flagged, aborted after {sent}/{shuffled.Count}");
            }

            if (outcome.Ok)
            {
                sent++;
                context.Emit("info", $"sent to #{channel.Name} ({guildName})");
            }
            else
            {
                failed++;
                firstError ??= outcome.Error;
                context.Emit("warn", $"failed #{channel.Name} ({guildName}): {outcome.Error}");
            }

            if (i < shuffled.Count - 1)
            {
                await Task.Delay(Random.Shared.Next(delayMin, delayMax + 1), token);
            }
        }

        if (sent > 0)
        {
            context.Account.DailySent = sentToday + sent;
            context.Account.DailySentDate = today;
            context.Account.LastSendRunAt = DateTime.UtcNow;
        }

        CheckStatusAction.Record(context.Account, failed == 0 && !capStopped);
        context.Account.LastTaskName = Name;
        var note = $"sent {sent}/{shuffled.Count}" + (failed > 0 ? $", {failed} failed ({firstError})" : "");
        if (capStopped)
        {
            note += $", daily cap {dailyCap} reached";
        }

        return new RunOutcome(failed == 0 && !capStopped, note);
    }

    private static async Task<(bool Ok, bool DeadToken, bool Captcha, string Error)> SendWithRetryAsync(
        DiscordClient client, JobContext context, string channelId, string text, CancellationToken token)
    {
        var lastError = "send failed";
        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var send = await client.SendMessageAsync(
                context.Account.Token, context.Proxy?.Endpoint, channelId, text, ct: token);

            if (send.Ok)
            {
                return (true, false, false, "");
            }

            if (send.CaptchaRequired)
            {
                return (false, false, true, "captcha required");
            }

            if (send.StatusCode == 401)
            {
                return (false, true, false, "invalid token");
            }

            lastError = send.Error ?? $"http {send.StatusCode}";
            if (send.StatusCode == 429)
            {
                var wait = TimeSpan.FromSeconds(Math.Min(send.RetryAfterSeconds ?? 5, 60));
                context.Emit("warn", $"rate limited, waiting {wait.TotalSeconds:0.#}s (attempt {attempt}/3)");
                await Task.Delay(wait, token);
                continue;
            }

            if (send.StatusCode is null)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt * 2), token);
                continue;
            }

            break;
        }

        return (false, false, false, lastError);
    }

    private static string Param(JobContext context, string key, string fallback) =>
        context.Params.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : fallback;

    private static int ParamInt(JobContext context, string key, int fallback) =>
        int.TryParse(Param(context, key, ""), out var parsed) ? parsed : fallback;

    private static bool ParamBool(JobContext context, string key, bool fallback) =>
        context.Params.TryGetValue(key, out var value) && bool.TryParse(value, out var parsed)
            ? parsed
            : fallback;
}

public class FetchStatsAction : IJobAction
{
    private readonly Func<FileLogger, DiscordClient> clientFactory;

    public FetchStatsAction(Func<FileLogger, DiscordClient>? clientFactory = null)
    {
        this.clientFactory = clientFactory ?? (logger => new DiscordClient(logger));
    }

    public string Name => "fetch_stats";

    public bool NeedsProxy => true;

    public async Task<RunOutcome> RunAsync(JobContext context, CancellationToken token)
    {
        var client = clientFactory(context.Logger);
        var proxy = context.Proxy?.Endpoint;

        var guilds = await client.GetGuildsAsync(context.Account.Token, proxy, ct: token);
        if (guilds.StatusCode == 401)
        {
            context.Account.Status = AccountStatus.Invalid;
            CheckStatusAction.Record(context.Account, false);
            context.Account.LastTaskName = Name;
            return new RunOutcome(false, "dead token (401 on guilds)");
        }

        if (guilds.Error is not null && guilds.StatusCode is null)
        {
            return new RunOutcome(false, $"guild discovery transport failure: {guilds.Error}", ProxyDead: true);
        }

        var relationships = await client.GetRelationshipsAsync(context.Account.Token, proxy, ct: token);
        var found = await GuildDiscovery.CollectAsync(client, context.Account.Token, proxy,
            guilds.Guilds, "", context.Emit, token);

        context.Account.StatsServers = guilds.Guilds.Count;
        context.Account.StatsChats = found.Count;
        context.Account.StatsFriends = relationships.StatusCode == 200 ? relationships.Friends : null;
        context.Account.StatsAt = DateTime.UtcNow;
        CheckStatusAction.Record(context.Account, true);
        context.Account.LastTaskName = Name;

        var friends = context.Account.StatsFriends?.ToString() ?? "-";
        context.Emit("info", $"servers {guilds.Guilds.Count}, sendable chats {found.Count}, friends {friends}");
        return new RunOutcome(true, $"{guilds.Guilds.Count} servers / {found.Count} chats / {friends} friends");
    }
}
