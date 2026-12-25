using System.Windows;
using YerelDisk.Presentation;

namespace YerelDisk.Wpf;

public partial class App : Application
{
    // Written in the project file and nowhere else.
    internal static string Version { get; } = typeof(App).Assembly.GetName().Version!.ToString(3);

    protected override void OnStartup(StartupEventArgs e)
    {
        UnexpectedError.Attach(this);
        // Claude 1.31.0 (language pilot): the Windows display language picks Turkish or English; one culture
        // pair per language (tr-TR or en-US). The saved choice (language + theme only, nothing else) wins; without one the Windows
        // language decides. Start-up only reads; the file is written when the user changes language or theme.
        var preferences = AppearancePreferences.LoadDefault();
        L.Use(preferences.Language ?? L.Detect());
        base.OnStartup(e);
        // Developer fixtures live in a separate test runner, never in this EXE.
        if (e.Args.Length > 0) { Shutdown(2); return; }
        var window = new MainWindow(new WorkspaceViewModel(), preferences);
        MainWindow = window;
        window.Show();
    }
}
