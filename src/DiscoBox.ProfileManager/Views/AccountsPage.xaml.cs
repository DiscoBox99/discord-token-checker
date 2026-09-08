using System.Windows.Controls;
using DiscoBox.ProfileManager.ViewModels;

namespace DiscoBox.ProfileManager.Views;

public partial class AccountsPage : UserControl
{
    private readonly Dictionary<object, List<AccountRowViewModel>> selections = new();

    public AccountsPage()
    {
        InitializeComponent();
    }

    private void SectionList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not AccountsPageViewModel vm)
        {
            return;
        }

        var list = (ListBox)sender;
        if (list.Tag is null)
        {
            return;
        }

        selections[list.Tag] = list.SelectedItems.OfType<AccountRowViewModel>().ToList();

        var alive = new HashSet<object>(vm.Sections.Select(s => s.Name));
        foreach (var key in selections.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            selections.Remove(key);
        }

        vm.SetSelection(selections.Values.SelectMany(rows => rows));
        if (list.SelectedItem is AccountRowViewModel row)
        {
            vm.SelectedAccount = row;
        }
    }
}
