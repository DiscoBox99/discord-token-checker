using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscoBox.Core.Models;
using DiscoBox.App.Services;

namespace DiscoBox.App.ViewModels;

public partial class AccountCardViewModel : ObservableObject
{
    private readonly AccountsPageViewModel page;

    public AccountRowViewModel Row { get; }

    public Account Model => Row.Model;

    public List<string> Groups => AppServices.Groups.Groups;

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
        token = row.Model.Token;
        email = row.Model.Email ?? "";
        password = row.Model.Password ?? "";
        group = row.Model.Group;
        tags = string.Join(", ", row.Model.Tags);
        notes = row.Model.Notes;
        proxyMode = row.Model.ProxyMode == Core.Models.ProxyMode.Manual ? "Manual" : "Random from pool";
        proxyUrl = row.Model.ProxyUrl ?? "";
        selectedTab = startTab;
        liveTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        liveTimer.Tick += (_, _) => RefreshLive();
        RefreshLive();
        liveTimer.Start();
    }

    partial void OnProxyModeChanged(string value) => OnPropertyChanged(nameof(IsManual));

    [RelayCommand]
    private Task CheckAsync() => page.RunJobAsync("check_status", new[] { Row });

    [RelayCommand]
    private Task FetchStatsAsync() => page.RunJobAsync("fetch_stats", new[] { Row });

    public System.Collections.ObjectModel.ObservableCollection<string> LiveTrace { get; } =
        new();

    private readonly System.Windows.Threading.DispatcherTimer liveTimer;

    public void StartLive()
    {
        liveTimer.Start();
    }

    public void StopLive()
    {
        liveTimer.Stop();
    }

    private void RefreshLive()
    {
        Row.Sync();
        var prefix = Row.Username + ": ";
        var lines = AppServices.Engine.Jobs.Take(5).Reverse()
            .Where(job => job.Runs.Any(r => r.AccountId == Row.Model.Id))
            .SelectMany(job => AppServices.JobStore.LoadEvents(job.Id))
            .Where(evt => evt.Message.StartsWith(prefix, StringComparison.Ordinal))
            .Select(evt => $"[{evt.Level}] {evt.Message.Substring(prefix.Length)}")
            .TakeLast(100)
            .ToList();

        LiveTrace.Clear();
        foreach (var line in lines)
        {
            LiveTrace.Add(line);
        }
    }

    [RelayCommand]
    private Task OpenInChromeAsync() => page.OpenAccountFor(Row);

    [RelayCommand]
    private void SetProxy() => page.SetProxyFor(new[] { Row });

    [RelayCommand]
    private void UseRandom() => page.UseRandomPool(new[] { Row });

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
        if (Token.Trim().Length >= 20)
        {
            Model.Token = Token.Trim();
        }

        Model.Email = string.IsNullOrWhiteSpace(Email) ? null : Email.Trim();
        Model.Password = string.IsNullOrWhiteSpace(Password) ? null : Password;
        Model.Group = Group;
        Model.Tags = AccountsPageViewModel.ParseTags(Tags);
        Model.Notes = Notes;

        if (ProxyUrl.Trim().Length > 0)
        {
            Model.ProxyMode = Core.Models.ProxyMode.Manual;
            Model.ProxyUrl = ProxyUrl.Trim();
        }
        else if (IsManual)
        {
            Model.ProxyMode = Core.Models.ProxyMode.Manual;
            Model.ProxyUrl = null;
        }
        else
        {
            Model.ProxyMode = Core.Models.ProxyMode.Random;
            Model.ProxyUrl = null;
        }

        AppServices.Masker.Register(Model.Token, Model.Password);
        AppServices.PersistAccounts();
        Row.Sync();
        page.RefreshView();
        page.FooterMessage = $"Account {Model.Username} updated";
        Close?.Invoke();
    }
}
