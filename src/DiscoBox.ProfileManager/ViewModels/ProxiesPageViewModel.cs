using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DiscoBox.ProfileManager.ViewModels;

public partial class ProxyRowViewModel : ObservableObject
{
    [ObservableProperty]
    private string endpoint = "";

    [ObservableProperty]
    private string country = "";

    [ObservableProperty]
    private string status = "free";

    [ObservableProperty]
    private string statusText = "Free";

    [ObservableProperty]
    private string exitIp = "";

    [ObservableProperty]
    private string source = "pool";

    [ObservableProperty]
    private string lastCheck = "never";
}

public partial class ProxySectionViewModel : ObservableObject
{
    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private bool isExpanded = true;

    public ObservableCollection<ProxyRowViewModel> Proxies { get; } = new();

    public string CountText => Proxies.Count.ToString();

    public ProxySectionViewModel()
    {
        Proxies.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CountText));
    }
}

public partial class ProxiesPageViewModel : ObservableObject
{
    public ObservableCollection<ProxySectionViewModel> Sections { get; } = new();

    public List<ProxyRowViewModel> SelectedRows { get; } = new();

    public IReadOnlyList<string> StatusFilters { get; } =
        new[] { "Any status", "Free", "Dead" };

    [ObservableProperty]
    private string statusFilter = "Any status";

    [ObservableProperty]
    private string searchText = "";

    [ObservableProperty]
    private bool isLoading;

    [ObservableProperty]
    private string loadingText = "Checking proxies via echo services...";

    [ObservableProperty]
    private string footerMessage = "Ready";

    public bool HasSelection => SelectedRows.Count > 0;

    public bool IsEmpty => !IsLoading && Sections.Sum(s => s.Proxies.Count) == 0;

    public string SummaryText => HasSelection
        ? $"{SelectedRows.Count} selected of {MockPool.Lines.Count}"
        : $"{MockPool.Lines.Count} lines • {Count("free")} free • {Count("bound")} bound • {Count("dead")} dead";

    public ProxiesPageViewModel()
    {
        ApplyFilters();
    }

    private static int Count(string status) => MockPool.Lines.Count(p => p.Status == status);

    partial void OnStatusFilterChanged(string value) => ApplyFilters();

    partial void OnSearchTextChanged(string value) => ApplyFilters();

    public void SetSelection(IEnumerable<ProxyRowViewModel> rows)
    {
        SelectedRows.Clear();
        SelectedRows.AddRange(rows);
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasSelection));
    }

    [RelayCommand]
    private void ToggleSection(ProxySectionViewModel section) =>
        section.IsExpanded = !section.IsExpanded;

    [RelayCommand]
    private void AddProxy()
    {
        var dialog = new Views.Dialogs.AddProxyDialog
        {
            Owner = System.Windows.Application.Current?.MainWindow,
        };
        if (dialog.ShowDialog() != true || dialog.ProxyUrl.Trim().Length == 0)
        {
            return;
        }

        MockPool.Lines.Add(new ProxyRowViewModel
        {
            Endpoint = dialog.ProxyUrl.Trim(),
            Country = "manual",
            Source = "manual",
        });
        ApplyFilters();
        FooterMessage = "Proxy added to pool";
    }

    [RelayCommand]
    private async Task CheckSelectedAsync()
    {
        if (SelectedRows.Count == 0)
        {
            FooterMessage = "Select proxies to check";
            return;
        }

        var targets = SelectedRows.ToList();
        IsLoading = true;
        FooterMessage = $"Checking {targets.Count} proxies via echo services...";
        foreach (var row in targets)
        {
            row.Status = "running";
            row.StatusText = "Running";
        }

        await Task.Delay(700);
        foreach (var row in targets)
        {
            row.Status = "free";
            row.StatusText = "Free";
            row.ExitIp = "203.0.113." + new Random().Next(2, 254);
            row.LastCheck = "just now";
        }

        IsLoading = false;
        ApplyFilters();
        FooterMessage = $"Checked {targets.Count} proxies";
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        if (SelectedRows.Count == 0)
        {
            FooterMessage = "Select proxies to delete";
            return;
        }

        var bound = SelectedRows.Count(p => p.Status == "bound");
        var message = bound > 0
            ? $"Delete {SelectedRows.Count} proxy line(s)? {bound} of them are bound to accounts and will be released."
            : $"Delete {SelectedRows.Count} proxy line(s)?";
        if (!Views.Dialogs.ConfirmDialog.Ask("Delete proxies", message, "Delete"))
        {
            return;
        }

        var count = SelectedRows.Count;
        foreach (var row in SelectedRows.ToList())
        {
            MockPool.Lines.Remove(row);
        }

        SelectedRows.Clear();
        ApplyFilters();
        FooterMessage = $"Deleted {count} proxies";
    }

    private void ApplyFilters()
    {
        var query = MockPool.Lines.AsEnumerable();
        if (StatusFilter != "Any status")
        {
            query = query.Where(p => p.StatusText == StatusFilter);
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(p =>
                p.Endpoint.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Country.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var filtered = query.ToList();
        var order = filtered.Select(p => p.Country).Distinct().ToList();

        Sections.Clear();
        foreach (var country in order)
        {
            var section = new ProxySectionViewModel { Name = country };
            foreach (var row in filtered.Where(p => p.Country == country))
            {
                section.Proxies.Add(row);
            }

            Sections.Add(section);
        }

        SetSelection(SelectedRows.Where(filtered.Contains).ToList());
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(SummaryText));
    }
}
