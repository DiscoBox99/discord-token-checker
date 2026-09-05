using System.Windows.Controls;
using DiscoBox.ProfileManager.ViewModels;

namespace DiscoBox.ProfileManager.Views;

public partial class AccountsPage : UserControl
{
    public AccountsPage()
    {
        InitializeComponent();
    }

    private void AccountsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is AccountsPageViewModel vm)
        {
            vm.SyncSelection(AccountsGrid.SelectedItems);
        }
    }
}
