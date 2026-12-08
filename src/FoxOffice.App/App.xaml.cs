namespace FoxOffice.App;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        base.OnStartup(e); if (MainWindow is not MainWindow window) return; foreach (string path in e.Args) if (System.IO.File.Exists(path)) window.OpenPath(path);
    }
}
