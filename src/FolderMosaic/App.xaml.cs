using System.Windows;

namespace FolderMosaic;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        var window = new MainWindow();
        window.Show();

        // A folder given on the command line is scanned at once.
        if (e.Args.Length > 0)
        {
            window.StartScan(e.Args[0]);
        }
    }
}
