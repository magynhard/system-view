using SystemView.Core.I18n;

namespace SystemView;

public sealed class App
{
    public Adw.Application Application { get; }
    public MainWindow? MainWindow { get; private set; }
    public Func<Adw.Application, MainWindow>? WindowFactory { get; set; }

    public App(Func<Adw.Application, MainWindow>? windowFactory = null)
    {
        I18n.Setup();
        WindowFactory = windowFactory;
        Application = Adw.Application.New(Metadata.AppId, Gio.ApplicationFlags.NonUnique);
        Metadata.RegisterResources();
        Application.OnActivate += (_, _) => ActivateWindow();
    }

    public int Run(string[] args) => Application.RunWithSynchronizationContext(args);

    private void ActivateWindow()
    {
        I18n.BindToolkitDomains();
        var display = Gdk.Display.GetDefault();
        if (display is not null)
        {
            Gtk.IconTheme.GetForDisplay(display).AddResourcePath("/de/magynhard/SystemView/icons");
        }

        Gtk.Window.SetDefaultIconName(Metadata.AppId);

        if (Application.GetActiveWindow() is { } active)
        {
            active.Present();
            return;
        }

        MainWindow = WindowFactory is not null
            ? WindowFactory(Application)
            : new MainWindow(Application);
        MainWindow.Window.Present();
    }
}
