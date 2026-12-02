using System.Windows;

namespace RobocopyGui;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        (string? Source, string? Destination) paths = e.Args switch
        {
            [] => (null, null),
            ["copy", "--source", var source, "--destination", var destination] => (source, destination),
            ["copy", "--destination", var destination, "--source", var source] => (source, destination),
            _ => (null, null),
        };

        if (e.Args.Length != 0 && paths.Source is null)
        {
            MessageBox.Show(
                "用法：RobocopyGui.exe copy --source <源目录> --destination <目标目录>",
                "Robocopy GUI",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown(2);
            return;
        }

        MainWindow = new MainWindow(paths.Source, paths.Destination);
        MainWindow.Show();
    }
}
