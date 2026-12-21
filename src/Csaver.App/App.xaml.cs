using System.Globalization;
using System.Reflection;
using System.Windows;
using Csaver.App.Localization;
using Csaver.App.Services;
using Csaver.App.Views;
using Csaver.App.Views.History;
using Csaver.App.Views.Logs;
using Csaver.App.Views.Quarantine;
using Csaver.App.Views.Configuration;
using Csaver.App.Views.Migrate;
using Csaver.App.Views.Repair;
using Csaver.Application;
using Csaver.Presentation;
using Csaver.Windows;

namespace Csaver.App;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (WorkerHost.IsWorker(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = 3;
            try
            {
                code = await WorkerHost.RunAsync(e.Args);
            }
            catch (Exception ex)
            {
                WorkerLog.Write(AppContext.BaseDirectory, WorkerHost.OperationIdFromArgs(e.Args), "Unhandled worker exception: " + ex.Message);
                code = 3;
            }
            finally
            {
                Shutdown(code);
            }
            return;
        }

        try
        {
            var window = CreateShell();
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            // Startup can fail before the saved language is read; the Windows display language decides then.
            if (!LocalizationHost.IsConfigured)
                LocalizationHost.Localizer.SetCulture(LocalizationService.ResolveInitialCulture(null, CultureInfo.CurrentUICulture));
            var localizer = LocalizationHost.Localizer;
            var message = ex is WorkspaceNotWritableException notWritable
                ? localizer.Format("Startup.NotWritable", notWritable.InnerException?.Message)
                : ex.Message;
            MessageBox.Show(message, localizer["Dialog.StartupError"], MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    // Window mode only. Services are wired by hand; the elevated worker never reaches this code.
    private static MainWindow CreateShell()
    {
        var workspace = new PortableWorkspace(AppContext.BaseDirectory);
        workspace.Initialize();
        var settingsStore = new UiSettingsStore(workspace.UiSettingsPath);
        var settings = settingsStore.Load();

        var localization = new LocalizationService();
        localization.SetCulture(LocalizationService.ResolveInitialCulture(settings.Language, CultureInfo.CurrentUICulture));
        var localizer = new Localizer(localization);
        LocalizationHost.Localizer = localizer;

        var theme = new ThemeService();
        theme.Apply(settings.Theme);
        var dialogs = new DialogService(localizer);

        // These engine services are shared by the pages that run operations.
        var junctions = new WindowsJunctionService();
        var trees = new WindowsTreeService();
        var configurations = new ConfigurationService();
        var resolver = new TaskResolver();
        var runner = new OperationRunner(new OperationExecutor(workspace, trees, junctions, configurations, resolver), localizer);
        var migrate = new MigrateViewModel(localizer, new StatusPresenter(localizer),
            new MigrationCatalog(workspace, configurations, resolver, junctions),
            new OperationRequestFactory(workspace, configurations, resolver), runner, dialogs);

        var configuration = new ConfigurationViewModel(localizer, configurations, workspace.ConfigurationPath, resolver.RootMap,
            new FolderPicker(localizer), dialogs,
            (task, destinationRoot) => TaskMigrationStatus.IsMigrated(task, destinationRoot, resolver, junctions),
            new SystemProcessCatalog());

        // The Repair page shares the Migrate page's runner, so a repair never overlaps a migration.
        var repair = new RepairViewModel(localizer, new StatusPresenter(localizer),
            new MigrationCatalog(workspace, configurations, resolver, junctions, () => []),
            new OperationRequestFactory(workspace, configurations, resolver), runner, dialogs);

        var shellService = new ShellService();
        var history = new HistoryViewModel(localizer, new StatusPresenter(localizer), new HistoryService(workspace),
            new OperationRequestFactory(workspace, configurations, resolver), runner, dialogs);
        var quarantine = new QuarantineViewModel(localizer, new QuarantineService(trees),
            () => QuarantineService.RootsFor(workspace, configurations, resolver), shellService);
        var logs = new LogsViewModel(localizer, workspace.LogsDirectory, shellService);
        var settingsPage = new SettingsViewModel(localizer, settingsStore, settings, theme, shellService, dialogs, workspace.BaseDirectory, Version());
        var shell = new ShellViewModel(localizer,
            [
                new NavigationItem(localizer, "Nav.Migrate", Glyphs.Migrate, migrate),
                new NavigationItem(localizer, "Nav.Configuration", Glyphs.Configuration, configuration),
                new NavigationItem(localizer, "Nav.Repair", Glyphs.Repair, repair),
                new NavigationItem(localizer, "Nav.History", Glyphs.History, history),
                new NavigationItem(localizer, "Nav.Quarantine", Glyphs.Quarantine, quarantine),
                new NavigationItem(localizer, "Nav.Logs", Glyphs.Logs, logs)
            ],
            [new NavigationItem(localizer, "Nav.Settings", Glyphs.Settings, settingsPage)]);

        return new MainWindow(shell, localizer, page => page switch
        {
            MigrateViewModel model => new MigratePage { DataContext = model },
            ConfigurationViewModel model => new ConfigurationPage { DataContext = model },
            RepairViewModel model => new RepairPage { DataContext = model },
            HistoryViewModel model => new HistoryPage { DataContext = model },
            QuarantineViewModel model => new QuarantinePage { DataContext = model },
            LogsViewModel model => new LogsPage { DataContext = model },
            SettingsViewModel model => new SettingsPage { DataContext = model },
            _ => throw new InvalidOperationException($"No view is registered for {page.GetType().Name}.")
        });
    }

    private static string Version() =>
        typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? typeof(App).Assembly.GetName().Version?.ToString(3)
        ?? "1.0.0";
}
