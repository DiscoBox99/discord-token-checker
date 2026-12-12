namespace DiscoBox.Core.Models;

public static class AccountMerge
{
    public static List<Account> MergeByUserId(IList<Account> accounts)
    {
        var removed = new List<Account>();
        var groups = accounts
            .Where(account => !string.IsNullOrWhiteSpace(account.UserId))
            .GroupBy(account => account.UserId, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToList();

        foreach (var group in groups)
        {
            var ordered = group.OrderBy(account => account.CreatedAt).ToList();
            var survivor = ordered[0];
            var tokenSource = ordered
                .OrderByDescending(account => !string.IsNullOrWhiteSpace(account.Token))
                .ThenByDescending(account => account.Status != AccountStatus.Invalid)
                .ThenByDescending(account => account.LastChecked ?? account.CreatedAt)
                .ThenByDescending(account => account.CreatedAt)
                .First();

            foreach (var duplicate in ordered.Skip(1))
            {
                MergeDetails(survivor, duplicate);
                accounts.Remove(duplicate);
                removed.Add(duplicate);
            }

            if (!string.IsNullOrWhiteSpace(tokenSource.Token))
            {
                survivor.Token = tokenSource.Token;
            }

            survivor.UserId = tokenSource.UserId;
            survivor.Status = tokenSource.Status;
            survivor.LastChecked = tokenSource.LastChecked;

            if (tokenSource.LastChecked is not null)
            {
                if (!string.IsNullOrWhiteSpace(tokenSource.Username))
                {
                    survivor.Username = tokenSource.Username;
                }

                if (tokenSource.Email is not null)
                {
                    survivor.Email = tokenSource.Email;
                }
            }
            else if (string.IsNullOrWhiteSpace(survivor.Username) &&
                     !string.IsNullOrWhiteSpace(tokenSource.Username))
            {
                survivor.Username = tokenSource.Username;
            }
        }

        return removed;
    }

    private static void MergeDetails(Account survivor, Account duplicate)
    {
        survivor.Email ??= duplicate.Email;
        survivor.Password ??= duplicate.Password;

        if (survivor.ProxyMode == ProxyMode.Random &&
            duplicate.ProxyMode == ProxyMode.Manual &&
            !string.IsNullOrWhiteSpace(duplicate.ProxyUrl))
        {
            survivor.ProxyMode = ProxyMode.Manual;
            survivor.ProxyUrl = duplicate.ProxyUrl;
        }

        if (string.IsNullOrWhiteSpace(survivor.Notes) && !string.IsNullOrWhiteSpace(duplicate.Notes))
        {
            survivor.Notes = duplicate.Notes;
        }

        foreach (var tag in duplicate.Tags)
        {
            if (!survivor.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                survivor.Tags.Add(tag);
            }
        }

        if (duplicate.StatsAt is not null &&
            (survivor.StatsAt is null || duplicate.StatsAt > survivor.StatsAt))
        {
            survivor.StatsServers = duplicate.StatsServers;
            survivor.StatsChats = duplicate.StatsChats;
            survivor.StatsFriends = duplicate.StatsFriends;
            survivor.StatsAt = duplicate.StatsAt;
        }

        if (duplicate.LastTaskTime is not null &&
            (survivor.LastTaskTime is null || duplicate.LastTaskTime > survivor.LastTaskTime))
        {
            survivor.LastTaskName = duplicate.LastTaskName;
            survivor.LastTaskResult = duplicate.LastTaskResult;
            survivor.LastTaskTime = duplicate.LastTaskTime;
        }

        MergeDailyCounters(survivor, duplicate);

        if (duplicate.CreatedAt < survivor.CreatedAt)
        {
            survivor.CreatedAt = duplicate.CreatedAt;
        }
    }

    private static void MergeDailyCounters(Account survivor, Account duplicate)
    {
        var order = string.CompareOrdinal(duplicate.DailySentDate, survivor.DailySentDate);
        if (order > 0)
        {
            survivor.DailySent = duplicate.DailySent;
            survivor.DailySentDate = duplicate.DailySentDate;
        }
        else if (order == 0)
        {
            survivor.DailySent = Math.Max(survivor.DailySent, duplicate.DailySent);
        }

        if (duplicate.LastSendRunAt is not null &&
            (survivor.LastSendRunAt is null || duplicate.LastSendRunAt > survivor.LastSendRunAt))
        {
            survivor.LastSendRunAt = duplicate.LastSendRunAt;
        }
    }
}
