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

    public SendChannelsAction(Func<FileLogger, DiscordClient>? clientFactory = null)
    {
        this.clientFactory = clientFactory ?? (logger => new DiscordClient(logger));
    }

    public string Name => "send_channels";

    public bool NeedsProxy => true;

    public async Task<RunOutcome> RunAsync(JobContext context, CancellationToken token)
    {
        var text = Param(context, "text", "");
        if (string.IsNullOrWhiteSpace(text))
        {
            return new RunOutcome(false, "no message text given");
        }

        var delayMin = Math.Max(0, ParamInt(context, "delayMinMs", 5000));
        var delayMax = Math.Max(delayMin, ParamInt(context, "delayMaxMs", 15000));
        var maxChannels = Math.Max(0, ParamInt(context, "maxChannels", 0));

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

        var targets = new List<(string Guild, ChannelInfo Channel)>();
        var guildFilter = Param(context, "guildFilter", "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var scoped = guildFilter.Length > 0
            ? guilds.Guilds.Where(g => guildFilter.Any(f =>
                g.Name.Contains(f, StringComparison.OrdinalIgnoreCase))).ToList()
            : guilds.Guilds;
        if (guildFilter.Length > 0)
        {
            context.Emit("info", $"guild filter matched {scoped.Count} of {guilds.Guilds.Count} guilds");
        }

        foreach (var guild in scoped)
        {
            var channels = await client.GetGuildChannelsAsync(context.Account.Token, proxy, guild.Id, ct: token);
            var missing = channels.Channels.Any(c => c.IsText && !c.HasPermissions);
            GuildDetail? detail = null;
            MemberInfo? member = null;
            if (missing)
            {
                detail = (await client.GetGuildAsync(context.Account.Token, proxy, guild.Id, ct: token)).Detail;
                member = (await client.GetCurrentMemberAsync(context.Account.Token, proxy, guild.Id, ct: token)).Member;
                if (detail is null || member is null)
                {
                    context.Emit("warn",
                        $"permissions unavailable for {guild.Name}, falling back to every text channel");
                }
            }

            var categories = channels.Channels
                .Where(c => c.Type == 4)
                .GroupBy(c => c.Id)
                .ToDictionary(g => g.Key, g => g.First().Overwrites);
            foreach (var channel in channels.Channels)
            {
                if (!channel.HasPermissions && detail is not null && member is not null)
                {
                    categories.TryGetValue(channel.ParentId, out var parentOverwrites);
                    channel.Permissions = DiscordPermissions.Compute(detail, member, channel, parentOverwrites);
                    channel.HasPermissions = true;
                }
            }

            targets.AddRange(channels.Channels
                .Where(c => c.HasPermissions ? c.IsSendable : c.IsText)
                .Select(c => (guild.Name, c)));
        }

        if (sendable.Count == 0)
        {
            CheckStatusAction.Record(context.Account, true);
            context.Account.LastTaskName = Name;
            return new RunOutcome(true, $"no sendable channels in {guilds.Guilds.Count} guilds");
        }

        var shuffled = sendable.OrderBy(_ => Random.Shared.Next()).ToList();
        if (maxChannels > 0 && shuffled.Count > maxChannels)
        {
            shuffled = shuffled.Take(maxChannels).ToList();
        }

        context.Emit("info", $"{shuffled.Count} sendable channels, sending");
        var sent = 0;
        var failed = 0;
        string? firstError = null;
        for (var i = 0; i < shuffled.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var (guildName, channel) = shuffled[i];
            var outcome = await SendWithRetryAsync(client, context, channel.Id, text, token);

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

        CheckStatusAction.Record(context.Account, failed == 0);
        context.Account.LastTaskName = Name;
        var note = $"sent {sent}/{shuffled.Count}" + (failed > 0 ? $", {failed} failed ({firstError})" : "");
        return new RunOutcome(failed == 0, note);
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
}
