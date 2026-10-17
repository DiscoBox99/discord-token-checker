namespace DiscoBox.Core.Discord;

public class RoleInfo
{
    public string Id { get; init; } = "";

    public long Permissions { get; init; }
}

public class GuildDetail
{
    public string Id { get; init; } = "";

    public string OwnerId { get; init; } = "";

    public IReadOnlyList<RoleInfo> Roles { get; init; } = new List<RoleInfo>();
}

public class MemberInfo
{
    public string UserId { get; init; } = "";

    public IReadOnlyList<string> RoleIds { get; init; } = new List<string>();
}

public class OverwriteInfo
{
    public string Id { get; init; } = "";

    public int Type { get; init; }

    public long Allow { get; init; }

    public long Deny { get; init; }
}

public static class DiscordPermissions
{
    public const long Administrator = 1L << 3;

    public const long ViewChannel = 1L << 10;

    public const long SendMessages = 1L << 11;

    private const long All = -1L;

    public static long Compute(GuildDetail guild, MemberInfo member, ChannelInfo channel,
        IReadOnlyList<OverwriteInfo>? parentOverwrites = null)
    {
        if (member.UserId == guild.OwnerId)
        {
            return All;
        }

        var basePermissions = guild.Roles.FirstOrDefault(r => r.Id == guild.Id)?.Permissions ?? 0;
        foreach (var role in guild.Roles.Where(r => member.RoleIds.Contains(r.Id)))
        {
            basePermissions |= role.Permissions;
        }

        if ((basePermissions & Administrator) != 0)
        {
            return All;
        }

        var overwrites = MergeOverwrites(channel.Overwrites, parentOverwrites);

        var everyone = overwrites.FirstOrDefault(o => o.Type == 0 && o.Id == guild.Id);
        if (everyone is not null)
        {
            basePermissions &= ~everyone.Deny;
            basePermissions |= everyone.Allow;
        }

        long roleAllow = 0;
        long roleDeny = 0;
        foreach (var overwrite in overwrites.Where(o => o.Type == 0 && member.RoleIds.Contains(o.Id)))
        {
            roleAllow |= overwrite.Allow;
            roleDeny |= overwrite.Deny;
        }

        basePermissions &= ~roleDeny;
        basePermissions |= roleAllow;

        var memberOverwrite = overwrites.FirstOrDefault(o => o.Type == 1 && o.Id == member.UserId);
        if (memberOverwrite is not null)
        {
            basePermissions &= ~memberOverwrite.Deny;
            basePermissions |= memberOverwrite.Allow;
        }

        return basePermissions;
    }

    // channel-level overwrites win over the parent category per channel
    private static IReadOnlyList<OverwriteInfo> MergeOverwrites(
        IReadOnlyList<OverwriteInfo> channel, IReadOnlyList<OverwriteInfo>? parent)
    {
        if (parent is null || parent.Count == 0)
        {
            return channel;
        }

        var merged = parent.ToList();
        foreach (var overwrite in channel)
        {
            merged.RemoveAll(o => o.Type == overwrite.Type && o.Id == overwrite.Id);
            merged.Add(overwrite);
        }

        return merged;
    }
}
