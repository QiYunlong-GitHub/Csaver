using System.Windows;
using System.Windows.Markup;
using Csaver.Presentation;

namespace Csaver.App;

// The shell: left navigation and one page at a time. Each page view is created once and kept, so a
// page keeps its state, including a running operation, while another page is shown.
public partial class MainWindow : Window
{
    private readonly ShellViewModel shell;
    private readonly Func<IPageViewModel, FrameworkElement> viewFactory;
    private readonly Dictionary<IPageViewModel, FrameworkElement> views = [];

    public MainWindow(ShellViewModel shell, Localizer localizer, Func<IPageViewModel, FrameworkElement> viewFactory)
    {
        InitializeComponent();
        this.shell = shell;
        this.viewFactory = viewFactory;
        DataContext = shell;
        // Han characters render with Chinese fonts only when the window language is Chinese.
        Language = XmlLanguage.GetLanguage(localizer.CultureName);
        localizer.CultureChanged += (_, _) => Language = XmlLanguage.GetLanguage(localizer.CultureName);
        shell.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(ShellViewModel.CurrentPage)) ShowCurrentPage(); };
        ShowCurrentPage();
        Closing += (_, e) => { if (!shell.ConfirmClose()) e.Cancel = true; };
    }

    private void ShowCurrentPage()
    {
        if (shell.CurrentPage is not { } page)
        {
            PageHost.Content = null;
            return;
        }
        if (!views.TryGetValue(page, out var view)) views[page] = view = viewFactory(page);
        PageHost.Content = view;
    }
}
