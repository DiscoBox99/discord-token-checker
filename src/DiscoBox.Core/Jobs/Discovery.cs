using DiscoBox.Core.Discord;
using DiscoBox.Core.Net;

namespace DiscoBox.Core.Jobs;

public static class GuildDiscovery
{
    public record GuildChannel(string Guild, ChannelInfo Channel);

    public static async Task<List<GuildChannel>> CollectAsync(DiscordClient client, string token, ProxyEndpoint? proxy,
        IReadOnlyList<GuildInfo> guilds, string guildFilter, Action<string, string> emit, CancellationToken ct)
    {
        var filter = guildFilter.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var scoped = filter.Length > 0
            ? guilds.Where(g => filter.Any(f => g.Name.Contains(f, StringComparison.OrdinalIgnoreCase))).ToList()
            : guilds;
        if (filter.Length > 0)
        {
            emit("info", $"guild filter matched {scoped.Count} of {guilds.Count} guilds");
        }

        var collected = new List<GuildChannel>();
        using var semaphore = new SemaphoreSlim(4);
        var tasks = scoped.Select(guild => Task.Run(async () =>
        {
            await semaphore.WaitAsync(ct);
            try
            {
                var found = await CollectGuildAsync(client, token, proxy, guild, emit, ct);
                lock (collected)
                {
                    collected.AddRange(found);
                }
            }
            finally
            {
                semaphore.Release();
            }
        }, ct));
        await Task.WhenAll(tasks);
        return collected;
    }

    private static async Task<List<GuildChannel>> CollectGuildAsync(DiscordClient client, string token,
        ProxyEndpoint? proxy, GuildInfo guild, Action<string, string> emit, CancellationToken ct)
    {
        var channels = await client.GetGuildChannelsAsync(token, proxy, guild.Id, ct: ct);
        var missing = channels.Channels.Any(c => c.IsText && !c.HasPermissions);
        GuildDetail? detail = null;
        MemberInfo? member = null;
        if (missing)
        {
            var detailTask = client.GetGuildAsync(token, proxy, guild.Id, ct: ct);
            var memberTask = client.GetCurrentMemberAsync(token, proxy, guild.Id, ct: ct);
            detail = (await detailTask).Detail;
            member = (await memberTask).Member;
            if (detail is null || member is null)
            {
                emit("warn", $"permissions unavailable for {guild.Name}, falling back to every text channel");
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

        return channels.Channels
            .Where(c => c.HasPermissions ? c.IsSendable : c.IsText)
            .Select(c => new GuildChannel(guild.Name, c))
            .ToList();
    }
}
