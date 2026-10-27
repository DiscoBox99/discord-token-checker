using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using DiscoBox.App.Services;

namespace DiscoBox.App.ViewModels;

public partial class LoggerPageViewModel : ObservableObject
{
    private const int MaxLines = 2000;

    public ObservableCollection<string> Lines { get; } = new();

    [ObservableProperty]
    private string levelFilter = "All";

    [ObservableProperty]
    private bool autoScroll = true;

    [ObservableProperty]
    private string footerMessage = "";

    public IReadOnlyList<string> LevelFilters { get; } = new[] { "All", "Info", "Warning", "Error" };

    private readonly System.Windows.Threading.DispatcherTimer timer;
    private string currentFile = "";
    private long offset;

    public LoggerPageViewModel()
    {
        timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        timer.Tick += (_, _) => Refresh();
        Refresh();
    }

    public void Start() => timer.Start();

    public void Stop() => timer.Stop();

    partial void OnLevelFilterChanged(string value)
    {
        offset = 0;
        Lines.Clear();
        Refresh();
    }

    private void Refresh()
    {
        var path = Path.Combine(AppServices.DataDir, "logs", $"app-{DateTime.Now:yyyyMMdd}.log");
        if (path != currentFile)
        {
            currentFile = path;
            offset = 0;
            Lines.Clear();
        }

        var info = new FileInfo(path);
        if (!info.Exists)
        {
            FooterMessage = $"no log file yet at {path}";
            return;
        }

        if (info.Length < offset)
        {
            offset = 0;
            Lines.Clear();
        }

        string text;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            stream.Seek(offset, SeekOrigin.Begin);
            using var reader = new StreamReader(stream);
            text = reader.ReadToEnd();
            offset = stream.Position;
        }
        catch (IOException)
        {
            return;
        }

        if (text.Length == 0)
        {
            return;
        }

        var added = 0;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length == 0 || !Matches(line))
            {
                continue;
            }

            Lines.Add(line);
            added++;
        }

        while (Lines.Count > MaxLines)
        {
            Lines.RemoveAt(0);
        }

        if (added > 0)
        {
            FooterMessage = $"{Lines.Count} lines shown (filter {LevelFilter}), source {Path.GetFileName(path)}";
        }
    }

    private bool Matches(string line) =>
        LevelFilter == "All" ||
        string.Equals(LevelOf(line), LevelFilter, StringComparison.OrdinalIgnoreCase);

    private static string LevelOf(string line)
    {
        var first = line.IndexOf(']');
        if (first < 0)
        {
            return "";
        }

        var open = line.IndexOf('[', first);
        var close = open >= 0 ? line.IndexOf(']', open) : -1;
        return close > open ? line.Substring(open + 1, close - open - 1).Trim() : "";
    }
}
