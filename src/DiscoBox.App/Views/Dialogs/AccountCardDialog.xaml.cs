using System.Windows;
using DiscoBox.App.ViewModels;

namespace DiscoBox.App.Views.Dialogs;

public partial class AccountCardDialog : Window
{
    private readonly AccountCardViewModel vm;

    public AccountCardDialog(AccountCardViewModel viewModel)
    {
        InitializeComponent();
        vm = viewModel;
        DataContext = vm;
        vm.Close = () => DialogResult = true;
        EditPasswordBox.Password = vm.Password;
        Closed += (_, _) => vm.StopLive();
    }

    private void EditPasswordBox_PasswordChanged(object sender, RoutedEventArgs e) =>
        vm.Password = EditPasswordBox.Password;

    private void CopyToken_Click(object sender, RoutedEventArgs e) =>
        Clipboard.SetText(vm.Row.Model.Token);

    private void CopyProxy_Click(object sender, RoutedEventArgs e) =>
        Clipboard.SetText(vm.Row.ProxyFull);

    private void Close_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
