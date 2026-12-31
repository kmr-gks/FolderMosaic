using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace FolderMosaic;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;

            // A folder given on the command line is scanned at once.
            if (desktop.Args is [var folder, ..])
            {
                window.Opened += (_, _) => window.StartScan(folder);
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
