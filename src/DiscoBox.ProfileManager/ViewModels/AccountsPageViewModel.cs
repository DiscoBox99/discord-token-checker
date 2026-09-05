using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DiscoBox.ProfileManager.ViewModels;

public partial class AccountRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string username = "";

    [ObservableProperty]
    private string userId = "";

    [ObservableProperty]
    private string tokenMasked = "";

    [ObservableProperty]
    private string proxyLabel = "";

    [ObservableProperty]
    private string status = "unchecked";

    [ObservableProperty]
    private string statusText = "Unchecked";

    [ObservableProperty]
    private string lastChecked = "never";

    [ObservableProperty]
    private string group = "default";

    [ObservableProperty]
    private string tags = "";

    [ObservableProperty]
    private string notes = "";

    public string Initials => string.IsNullOrEmpty(Username)
        ? "?"
        : Username[..1].ToUpperInvariant();

    public ObservableCollection<HistoryItemViewModel> History { get; } = new();

    partial void OnUsernameChanged(string value) => OnPropertyChanged(nameof(Initials));
}

public partial class HistoryItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private string result = "success";

    [ObservableProperty]
    private string resultText = "Success";

    [ObservableProperty]
    private string time = "";
}

public partial class AccountsPageViewModel : ObservableObject
{
    private readonly List<AccountRowViewModel> allAccounts = new();

    public ObservableCollection<AccountRowViewModel> Accounts { get; } = new();

    public List<AccountRowViewModel> SelectedRows { get; } = new();

    public IReadOnlyList<string> GroupFilters { get; } =
        new[] { "All groups", "default", "farm", "premium" };

    public IReadOnlyList<string> TagFilters { get; } =
        new[] { "All tags", "import:2026-10-27", "batch-1" };

    public IReadOnlyList<string> StatusFilters { get; } =
        new[] { "Any status", "Valid", "Invalid", "Locked", "Unchecked" };

    [ObservableProperty]
    private AccountRowViewModel? selectedAccount;

    [ObservableProperty]
    private string searchText = "";

    [ObservableProperty]
    private string groupFilter = "All groups";

    [ObservableProperty]
    private string tagFilter = "All tags";

    [ObservableProperty]
    private string statusFilter = "Any status";

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string footerMessage = "Ready";

    public bool HasSelection => SelectedAccount is not null;

    public bool IsEmpty => !IsLoading && Accounts.Count == 0;

    public string SummaryText => SelectedRows.Count > 0
        ? $"{SelectedRows.Count} selected of {Accounts.Count}"
        : $"{Accounts.Count} accounts shown";

    public AccountsPageViewModel()
    {
        Seed();
        ApplyFilters();
    }

    partial void OnSelectedAccountChanged(AccountRowViewModel? value) =>
        OnPropertyChanged(nameof(HasSelection));

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    partial void OnGroupFilterChanged(string value) => ApplyFilters();

    partial void OnTagFilterChanged(string value) => ApplyFilters();

    partial void OnStatusFilterChanged(string value) => ApplyFilters();

    public void SyncSelection(System.Collections.IList selected)
    {
        SelectedRows.Clear();
        foreach (var item in selected)
        {
            if (item is AccountRowViewModel row)
            {
                SelectedRows.Add(row);
            }
        }

        OnPropertyChanged(nameof(SummaryText));
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        IsLoading = true;
        FooterMessage = "Loading accounts...";
        await Task.Delay(700);
        ApplyFilters();
        IsLoading = false;
        FooterMessage = "Ready";
    }

    [RelayCommand]
    private async Task CheckSelectedAsync()
    {
        if (SelectedRows.Count == 0)
        {
            FooterMessage = "Select accounts to check";
            return;
        }

        var targets = SelectedRows.ToList();
        FooterMessage = $"Checking {targets.Count} accounts...";
        foreach (var row in targets)
        {
            row.Status = "running";
            row.StatusText = "Running";
        }

        await Task.Delay(800);
        foreach (var row in targets)
        {
            var ok = row.Status != "invalid" && row.Status != "locked";
            row.Status = ok ? "valid" : row.Status;
            row.StatusText = ok ? "Valid" : row.StatusText;
            row.LastChecked = "just now";
            row.History.Insert(0, new HistoryItemViewModel
            {
                Name = "check_status",
                Result = ok ? "success" : "failed",
                ResultText = ok ? "Success" : "Failed",
                Time = "just now",
            });
        }

        FooterMessage = $"Checked {targets.Count} accounts";
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedRows.Count == 0)
        {
            FooterMessage = "Select accounts to delete";
            return;
        }

        var count = SelectedRows.Count;
        foreach (var row in SelectedRows.ToList())
        {
            allAccounts.Remove(row);
        }

        SelectedRows.Clear();
        ApplyFilters();
        FooterMessage = $"Deleted {count} accounts";
    }

    [RelayCommand]
    private void AssignProxy()
    {
        if (SelectedRows.Count == 0)
        {
            FooterMessage = "Select accounts to assign a proxy";
            return;
        }

        var port = 10000 + new Random().Next(0, 999);
        foreach (var row in SelectedRows)
        {
            row.ProxyLabel = $"US • pool-us:{port}";
        }

        FooterMessage = $"Proxy assigned to {SelectedRows.Count} accounts";
    }

    [RelayCommand]
    private void OpenAccount()
    {
        if (SelectedAccount is null)
        {
            FooterMessage = "Select an account to open";
            return;
        }

        FooterMessage = $"Opening Chrome profile for {SelectedAccount.Username} (implemented in step 19)";
    }

    [RelayCommand]
    private void CopyToken(AccountRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }

        System.Windows.Clipboard.SetText(row.TokenMasked);
        FooterMessage = "Token copied to clipboard";
    }

    [RelayCommand]
    private void Add() => FooterMessage = "Add dialog arrives in step 3";

    [RelayCommand]
    private void Import() => FooterMessage = "Import wizard arrives in step 3";

    [RelayCommand]
    private void Export() => FooterMessage = "Export arrives in step 3";

    private void ApplyFilters()
    {
        var query = allAccounts.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(a =>
                a.Username.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.TokenMasked.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (GroupFilter != "All groups")
        {
            query = query.Where(a => a.Group == GroupFilter);
        }

        if (TagFilter != "All tags")
        {
            query = query.Where(a => a.Tags.Contains(TagFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (StatusFilter != "Any status")
        {
            query = query.Where(a => a.StatusText == StatusFilter);
        }

        Accounts.Clear();
        foreach (var row in query)
        {
            Accounts.Add(row);
        }

        if (SelectedAccount is not null && !Accounts.Contains(SelectedAccount))
        {
            SelectedAccount = null;
        }

        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SummaryText));
    }

    private void Seed()
    {
        allAccounts.AddRange(new[]
        {
            Row("nightowl_88", "198612043311778816", "MTk4Nj…ZmJh", "US • pool-us:10023", "valid", "Valid", "2h ago", "default", "import:2026-10-27"),
            Row("k.marlow", "204118776554332672", "MjA0M…RkYw", "GB • pool-gb:10107", "valid", "Valid", "2h ago", "default", "import:2026-10-27"),
            Row("pixiedust", "211903445221900288", "MjExO…MjA4", "DE • pool-de:10311", "locked", "Locked", "1d ago", "default", "import:2026-10-27, batch-1"),
            Row("ravenclaw22", "219887120334556160", "MjE5O…xNjAw", "US • pool-us:10044", "invalid", "Invalid", "3h ago", "default", "import:2026-10-27"),
            Row("moonpie_x", "226554908112334848", "MjI2N…4ODQ4", "no proxy", "unchecked", "Unchecked", "never", "default", "import:2026-10-27"),
            Row("silentbob", "233221667890113536", "MjMzM…zNTM2", "FR • pool-fr:10219", "valid", "Valid", "5h ago", "premium", "batch-1"),
            Row("quartz77", "240998445667892224", "MjQwO…yMjI0", "NL • pool-nl:10402", "limited", "Limited", "20m ago", "farm", "batch-1"),
            Row("velvet_fox", "247665223445670912", "MjQ3N…wOTEy", "US • pool-us:10071", "valid", "Valid", "1h ago", "farm", "import:2026-10-27, batch-1"),
        });

        foreach (var row in allAccounts)
        {
            row.History.Add(new HistoryItemViewModel
            {
                Name = "check_status",
                Result = row.Status is "valid" or "unchecked" ? "success" : "failed",
                ResultText = row.Status is "valid" or "unchecked" ? "Success" : "Failed",
                Time = row.LastChecked,
            });
        }
    }

    private static AccountRowViewModel Row(string username, string userId, string token, string proxy,
        string status, string statusText, string lastChecked, string group, string tags) => new()
        {
            Username = username,
            UserId = userId,
            TokenMasked = token,
            ProxyLabel = proxy,
            Status = status,
            StatusText = statusText,
            LastChecked = lastChecked,
            Group = group,
            Tags = tags,
        };
}
