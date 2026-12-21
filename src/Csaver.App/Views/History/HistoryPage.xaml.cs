using System.Windows;
using System.Windows.Controls;
using Csaver.App.Localization;
using Csaver.Presentation;
using Microsoft.Win32;

namespace Csaver.App.Views.History;

// The History page. Its state lives in HistoryViewModel. The view only asks where to save the CSV file.
public partial class HistoryPage : UserControl
{
    public HistoryPage() => InitializeComponent();

    private void ExportButton_OnClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is not HistoryViewModel model) return;
        var dialog = new SaveFileDialog { Filter = LocalizationHost.Localizer["History.CsvFilter"], FileName = "csaver-history.csv" };
        var owner = Window.GetWindow(this);
        if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true) model.ExportCsv(dialog.FileName);
    }
}
