using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace DiscoBox.ProfileManager.ViewModels;

public partial class SettingsPageViewModel : ObservableObject
{
    [ObservableProperty]
    private string dataDir = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DiscoBox");

    [ObservableProperty]
    private string chromePath = "";

    [ObservableProperty]
    private string gostPath = "";

    [ObservableProperty]
    private string concurrency = "3";

    [ObservableProperty]
    private string logLevel = "Info";

    [ObservableProperty]
    private string footerMessage = "Settings are applied when real storage lands (step 17)";

    public IReadOnlyList<string> LogLevels { get; } =
        new[] { "Debug", "Info", "Warning", "Error" };

    [RelayCommand]
    private void BrowseDataDir()
    {
        var dialog = new OpenFolderDialog { InitialDirectory = DataDir };
        if (dialog.ShowDialog() == true)
        {
            DataDir = dialog.FolderName;
            FooterMessage = "Data directory updated";
        }
    }

    [RelayCommand]
    private void BrowseChrome()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Chrome executable (chrome.exe)|chrome.exe",
        };
        if (dialog.ShowDialog() == true)
        {
            ChromePath = dialog.FileName;
            FooterMessage = "Chrome path updated";
        }
    }

    [RelayCommand]
    private void DetectChrome()
    {
        var candidates = new[]
        {
            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Google\Chrome\Application\chrome.exe"),
        };
        var found = candidates.FirstOrDefault(System.IO.File.Exists);
        ChromePath = found ?? "";
        FooterMessage = found is null
            ? "Chrome not found in default locations, pick the exe manually"
            : "Chrome detected";
    }

    [RelayCommand]
    private void BrowseGost()
    {
        var dialog = new OpenFileDialog
        {
            Filter = "gost executable (gost.exe)|gost.exe",
        };
        if (dialog.ShowDialog() == true)
        {
            GostPath = dialog.FileName;
            FooterMessage = "gost path updated";
        }
    }
}
