using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscoBox.Core.Models;
using DiscoBox.App.Services;

namespace DiscoBox.App.ViewModels;

public partial class ActionsPageViewModel : ObservableObject
{
    [ObservableProperty]
    private string selection = "All accounts";

    [ObservableProperty]
    private string action = "check_status";

    [ObservableProperty]
    private string concurrency = "3";

    [ObservableProperty]
    private string messageText = "";

    [ObservableProperty]
    private string delayMinSec = "10";

    [ObservableProperty]
    private string delayMaxSec = "30";

    [ObservableProperty]
    private string maxChannels = "0";

    [ObservableProperty]
    private string guildFilter = "";

    public ObservableCollection<string> TextSources { get; } = new() { "Own text" };

    [ObservableProperty]
    private string textSource = "Own text";

    [ObservableProperty]
    private string footerMessage = "Ready";

    public IReadOnlyList<string> Actions { get; } =
        new[] { "check_status", "verify_proxy", "send_channels", "fetch_stats" };

    public IReadOnlyList<string> Selections { get; private set; } = BuildSelections();

    public bool IsSendAction => Action == "send_channels";

    public bool IsOwnText => TextSource == "Own text";

    partial void OnTextSourceChanged(string value) => OnPropertyChanged(nameof(IsOwnText));

    partial void OnActionChanged(string value)
    {
        OnPropertyChanged(nameof(IsSendAction));
        RefreshTextSources();
    }

    public ActionsPageViewModel()
    {
        concurrency = AppServices.Settings.Concurrency.ToString();
        RefreshTextSources();
    }

    public void RefreshTextSources()
    {
        var current = TextSource;
        TextSources.Clear();
        TextSources.Add("Own text");
        foreach (var pool in AppServices.Templates)
        {
            TextSources.Add(pool.Name);
        }

        TextSource = TextSources.Contains(current) ? current : "Own text";
    }

    private static List<string> BuildSelections()
    {
        var list = new List<string> { "All accounts" };
        list.AddRange(AppServices.Groups.Groups.Select(g => $"Group: {g}"));
        list.AddRange(AppServices.Groups.Tags.Select(t => $"Tag: {t}"));
        return list;
    }

    [RelayCommand]
    private void CreateJob()
    {
        Selections = BuildSelections();
        OnPropertyChanged(nameof(Selections));
        RefreshTextSources();

        var models = ResolveSelection();
        if (models.Count == 0)
        {
            FooterMessage = "Selection is empty: nothing to run";
            return;
        }

        Dictionary<string, string>? parameters = null;
        if (Action == "send_channels")
        {
            if (IsOwnText && string.IsNullOrWhiteSpace(MessageText))
            {
                FooterMessage = "Message text is empty: nothing to send";
                return;
            }

            var minSec = ParsePositive(DelayMinSec, 10);
            var maxSec = ParsePositive(DelayMaxSec, 30);
            if (maxSec < minSec)
            {
                (minSec, maxSec) = (maxSec, minSec);
            }

            parameters = new Dictionary<string, string>
            {
                ["text"] = IsOwnText ? MessageText : "",
                ["pool"] = IsOwnText ? "" : TextSource,
                ["delayMinMs"] = (minSec * 1000).ToString(),
                ["delayMaxMs"] = (maxSec * 1000).ToString(),
                ["maxChannels"] = ParseNonNegative(MaxChannels, 0).ToString(),
                ["guildFilter"] = GuildFilter.Trim(),
                ["dailyCap"] = AppServices.Settings.SendDailyCap.ToString(),
                ["cooldownHours"] = AppServices.Settings.SendCooldownHours.ToString(),
                ["naturalMode"] = AppServices.Settings.NaturalMode.ToString(),
                ["typing"] = AppServices.Settings.TypingIndicator.ToString(),
            };
        }

        var workers = int.TryParse(Concurrency, out var parsed) && parsed > 0 ? parsed : 3;
        var job = AppServices.Engine.CreateJob($"{Action} • {models.Count} acc", Action, Selection, models, parameters);
        FooterMessage = $"Job created: {job.Name} ({models.Count} runs) — running, watch the Tasks tab";
        _ = Task.Run(async () =>
        {
            await AppServices.Engine.RunAsync(job, models, workers, CancellationToken.None);
            if (job.Action == "check_status")
            {
                AppServices.MergeDuplicateAccounts();
            }

            AppServices.PersistAccounts();
            AppServices.Pool.Persist();
        });
    }

    private List<Account> ResolveSelection()
    {
        if (Selection.StartsWith("Group: ", StringComparison.Ordinal))
        {
            var group = Selection["Group: ".Length..];
            return AppServices.Accounts.Where(a => a.Group == group).ToList();
        }

        if (Selection.StartsWith("Tag: ", StringComparison.Ordinal))
        {
            var tag = Selection["Tag: ".Length..];
            return AppServices.Accounts.Where(a => a.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList();
        }

        return AppServices.Accounts.ToList();
    }

    private static int ParsePositive(string text, int fallback) =>
        int.TryParse(text, out var value) && value > 0 ? value : fallback;

    private static int ParseNonNegative(string text, int fallback) =>
        int.TryParse(text, out var value) && value >= 0 ? value : fallback;
}
