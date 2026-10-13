using System.Windows;
using DiscoBox.App.ViewModels;

namespace DiscoBox.App.Views.Dialogs;

public partial class ImportDialog : Window
{
    public ImportDialog(ImportViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void Import_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
