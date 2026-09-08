using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace DiscoBox.ProfileManager.ViewModels;

public partial class AccountCardViewModel : ObservableObject
{
    private readonly AccountsPageViewModel page;

    public AccountRowViewModel Row { get; }

    public ObservableCollection<string> Groups => page.Groups;

    public ObservableCollection<HistoryItemViewModel> Log => Row.History;

    public IReadOnlyList<string> ProxyModes { get; } = new[] { "Random from pool", "Manual" };

    [ObservableProperty]
    private int selectedTab;

    [ObservableProperty]
    private string token;

    [ObservableProperty]
    private string email = "";

    [ObservableProperty]
    private string password = "";

    [ObservableProperty]
    private string group;

    [ObservableProperty]
    private string tags;

    [ObservableProperty]
    private string notes;

    [ObservableProperty]
    private string proxyMode;

    [ObservableProperty]
    private string proxyUrl = "";

    public bool IsManual => ProxyMode == "Manual";

    public Action? Close { get; set; }

    public AccountCardViewModel(AccountRowViewModel row, AccountsPageViewModel page, int startTab = 0)
    {
        Row = row;
        this.page = page;
        token = row.TokenMasked;
        group = row.Group;
        tags = row.Tags;
        notes = row.Notes;
        proxyMode = row.ProxyMode == "manual" ? "Manual" : "Random from pool";
        proxyUrl = row.ProxyMode == "manual" ? row.ProxyLabel : "";
        selectedTab = startTab;
    }

    partial void OnProxyModeChanged(string value) => OnPropertyChanged(nameof(IsManual));

    [RelayCommand]
    private Task CheckAsync() => page.CheckAccountsAsync(new[] { Row });

    [RelayCommand]
    private void OpenInChrome() => page.OpenAccountFor(Row);

    [RelayCommand]
    private void UseRandom() => page.UseRandomPool(new[] { Row });

    [RelayCommand]
    private void SetProxy() => page.SetProxyFor(new[] { Row });

    [RelayCommand]
    private void Delete()
    {
        if (page.DeleteAccounts(new[] { Row }))
        {
            Close?.Invoke();
        }
    }

    [RelayCommand]
    private void Save()
    {
        Row.Group = Group;
        Row.Tags = Tags;
        Row.Notes = Notes;
        if (Token.Trim().Length >= 20)
        {
            Row.TokenMasked = AccountsPageViewModel.MaskToken(Token.Trim());
        }

        if (IsManual && ProxyUrl.Trim().Length > 0)
        {
            Row.ProxyMode = "manual";
            Row.ProxyLabel = ProxyUrl.Trim();
        }
        else
        {
            Row.ProxyMode = "random";
            Row.ProxyLabel = "random from pool";
        }

        page.FooterMessage = $"Account {Row.Username} updated";
        page.RefreshView();
        Close?.Invoke();
    }
}
