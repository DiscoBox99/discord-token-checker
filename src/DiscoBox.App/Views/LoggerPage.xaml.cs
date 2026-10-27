using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using DiscoBox.App.ViewModels;

namespace DiscoBox.App.Views;

public partial class LoggerPage : UserControl
{
    public LoggerPage()
    {
        InitializeComponent();
        if (DataContext is LoggerPageViewModel vm)
        {
            vm.Lines.CollectionChanged += OnLinesChanged;
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e) =>
        (DataContext as LoggerPageViewModel)?.Start();

    private void OnUnloaded(object sender, RoutedEventArgs e) =>
        (DataContext as LoggerPageViewModel)?.Stop();

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (DataContext is LoggerPageViewModel { AutoScroll: true } vm && vm.Lines.Count > 0)
        {
            LogList.ScrollIntoView(vm.Lines[vm.Lines.Count - 1]);
        }
    }
}
