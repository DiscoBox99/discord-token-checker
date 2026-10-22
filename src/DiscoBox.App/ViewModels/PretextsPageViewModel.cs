using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DiscoBox.Core.Models;
using DiscoBox.App.Services;
using DiscoBox.App.Views.Dialogs;

namespace DiscoBox.App.ViewModels;

public partial class TemplateRowViewModel : ObservableObject
{
    public TemplatePool Model { get; }

    [ObservableProperty]
    private string title = "";

    public TemplateRowViewModel(TemplatePool model)
    {
        Model = model;
        Sync();
    }

    public void Sync() => Title = $"{Model.Name} ({Model.Texts.Count})";
}

public partial class TemplatesPageViewModel : ObservableObject
{
    public ObservableCollection<TemplateRowViewModel> Pools { get; } = new();

    [ObservableProperty]
    private TemplateRowViewModel? selectedPool;

    [ObservableProperty]
    private string poolName = "";

    [ObservableProperty]
    private string poolTexts = "";

    [ObservableProperty]
    private bool hasPools;

    [ObservableProperty]
    private string footerMessage = "Ready";

    public TemplatesPageViewModel()
    {
        Refresh();
    }

    partial void OnSelectedPoolChanged(TemplateRowViewModel? value)
    {
        PoolName = value?.Model.Name ?? "";
        PoolTexts = value is null ? "" : string.Join("\n", value.Model.Texts);
    }

    public void Refresh()
    {
        Pools.Clear();
        foreach (var pool in AppServices.Templates)
        {
            Pools.Add(new TemplateRowViewModel(pool));
        }

        HasPools = Pools.Count > 0;
        if (SelectedPool is not null)
        {
            SelectedPool = Pools.FirstOrDefault(r => r.Model.Id == SelectedPool.Model.Id);
        }
    }

    [RelayCommand]
    private void NewPool()
    {
        var pool = new TemplatePool { Name = $"pool {AppServices.Templates.Count + 1}" };
        AppServices.Templates.Add(pool);
        AppServices.PersistTemplates();
        Refresh();
        SelectedPool = Pools.FirstOrDefault(r => r.Model.Id == pool.Id);
        FooterMessage = $"Pool {pool.Name} created, fill the texts and save";
    }

    [RelayCommand]
    private void SavePool()
    {
        if (SelectedPool is null)
        {
            FooterMessage = "Select a pool first";
            return;
        }

        var name = PoolName.Trim();
        if (name.Length == 0)
        {
            FooterMessage = "Pool name is empty";
            return;
        }

        if (AppServices.Templates.Any(p => p.Name == name && p.Id != SelectedPool.Model.Id))
        {
            FooterMessage = $"Pool named {name} already exists";
            return;
        }

        var texts = PoolTexts.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (texts.Count == 0)
        {
            FooterMessage = "Pool has no texts: one per line";
            return;
        }

        SelectedPool.Model.Name = name;
        SelectedPool.Model.Texts = texts;
        SelectedPool.Sync();
        AppServices.PersistTemplates();
        FooterMessage = $"Pool {name} saved with {texts.Count} texts";
    }

    [RelayCommand]
    private void DeletePool()
    {
        if (SelectedPool is null)
        {
            FooterMessage = "Select a pool first";
            return;
        }

        if (!ConfirmDialog.Ask("Delete pool", $"Delete template pool {SelectedPool.Model.Name}?", "Delete"))
        {
            return;
        }

        AppServices.Templates.Remove(SelectedPool.Model);
        AppServices.PersistTemplates();
        var gone = SelectedPool;
        Refresh();
        SelectedPool = null;
        FooterMessage = $"Pool {gone.Model.Name} deleted";
    }
}
