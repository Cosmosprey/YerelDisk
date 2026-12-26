using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace YerelDisk.Wpf;

// An error that nobody expected can stop a scan or a list halfway, and half a result looks like a whole one. The application does
// not go on after it: the windows disappear, a message says what happened, and the process ends. The error is not written anywhere,
// because its text can contain paths. Left alone, it would also end the process, but Windows would keep the text in its event log.
internal static class UnexpectedError
{
    internal static Action<ErrorWindow> Show = window => window.ShowDialog(); // Tests keep the window off the screen.
    static bool ending;

    internal static void Attach(Application application)
    {
        application.DispatcherUnhandledException += (_, e) => { e.Handled = true; End(application, e.Exception); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => application.Dispatcher.Invoke(() => End(application, e.ExceptionObject));
    }

    static void End(Application application, object error)
    {
        if (ending) return; // The message is open already; what fails behind it changes nothing.
        ending = true; string text = $"YerelDisk {App.Version} · {RuntimeInformation.OSDescription} · {RuntimeInformation.FrameworkDescription}\n\n{error}";
        try
        {
            foreach (Window window in application.Windows)
            {
                if (window is MainWindow main) main.Model.CancelScan();
                window.Hide();
            }
            Show(new ErrorWindow(text));
        }
        catch (Exception) { MessageBox.Show(ErrorWindow.Explanation + "\n\n" + text, ErrorWindow.Heading, MessageBoxButton.OK, MessageBoxImage.Error); } // Even the window failed.
        Environment.Exit(1); // Not Shutdown: that would let everything that still waits go on.
    }
}

internal sealed class ErrorWindow : Window
{
    internal static string Heading => L.T("Beklenmeyen bir hata oluştu");
    internal static string Explanation => L.T("YerelDisk kapanacak. Devam etseydi, yarım kalan bir işlem yüzünden yanlış sonuç gösterebilirdi. Taradığınız dosyalara dokunulmadı; programı yeniden açıp tarayabilirsiniz.");
    internal readonly TextBox ErrorText = new() { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalContentAlignment = VerticalAlignment.Top };
    internal readonly Button CopyButton = new() { Content = L.T("Hata metnini kopyala") };
    internal readonly Button CloseButton = new() { Content = L.T("Kapat"), IsCancel = true, Margin = new Thickness(10, 0, 0, 0) };
    internal readonly TextBlock CopyState = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    internal Action<string> Copy = Clipboard.SetText;

    internal ErrorWindow(string text)
    {
        Title = "YerelDisk · " + Heading; Width = 640; Height = 460; MinWidth = 460; MinHeight = 340; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        SetResourceReference(BackgroundProperty, "Canvas"); SetResourceReference(ForegroundProperty, "Ink"); FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        AutomationProperties.SetName(this, Heading + ". " + Explanation); AutomationProperties.SetName(ErrorText, L.T("Hata metni"));
        var panel = new DockPanel { Margin = new Thickness(24) }; Content = panel;
        var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = Heading, FontSize = 23, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        top.Children.Add(new TextBlock { Text = Explanation, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 10) });
        var privacy = new TextBlock { Text = L.T("Hata metni kaydedilmez ve hiçbir yere gönderilmez. İçinde klasör yolları olabilir; paylaşmadan önce okuyun."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
        privacy.SetResourceReference(TextBlock.ForegroundProperty, "Muted"); top.Children.Add(privacy);
        var bottom = new DockPanel { Margin = new Thickness(0, 14, 0, 0) }; DockPanel.SetDock(bottom, Dock.Bottom); panel.Children.Add(bottom);
        DockPanel.SetDock(CopyButton, Dock.Left); DockPanel.SetDock(CloseButton, Dock.Right); bottom.Children.Add(CopyButton); bottom.Children.Add(CloseButton); bottom.Children.Add(CopyState);
        CloseButton.SetResourceReference(StyleProperty, "Primary");
        ErrorText.Text = text; panel.Children.Add(ErrorText);
        CopyButton.Click += (_, _) =>
        {
            try { Copy(text); CopyState.Text = L.T("Hata metni kopyalandı."); }
            catch (Exception) { CopyState.Text = L.T("Kopyalanamadı. Metni seçip Ctrl+C ile yeniden deneyin."); }
        };
        CloseButton.Click += (_, _) => Close();
        // On the text and not on a button, so that a key still held down cannot close the message unread.
        Loaded += (_, _) => ErrorText.Focus();
        WindowPlacement.Attach(this);
    }
}
