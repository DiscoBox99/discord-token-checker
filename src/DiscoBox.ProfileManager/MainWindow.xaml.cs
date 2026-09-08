using System.Windows;
using DiscoBox.ProfileManager.ViewModels;

namespace DiscoBox.ProfileManager;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(App.StartupPage);
        StateChanged += OnStateChanged;

        if (App.StartupPage == "card")
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var vm = (MainViewModel)DataContext;
                var row = vm.Accounts.Sections.FirstOrDefault()?.Accounts.FirstOrDefault();
                vm.Accounts.OpenCardCommand.Execute(row);
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        MaximizeButton.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        MaximizeButton.ToolTip = WindowState == WindowState.Maximized ? "Restore" : "Maximize";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
