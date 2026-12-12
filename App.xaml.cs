using System.IO;
using System.Windows;

namespace Cleaner;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 2 && e.Args[0] is "--self-test" or "--read-only-audit" or "--cleanup-diagnostics")
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                string result = e.Args[0] == "--self-test"
                    ? await SelfTest.Run()
                    : await Task.Run(() => SelfTest.ReadOnlyAudit(e.Args[0] == "--cleanup-diagnostics"));
                File.WriteAllText(e.Args[1], result);
                Shutdown(0);
            }
            catch (Exception error)
            {
                File.WriteAllText(e.Args[1], error.ToString());
                Shutdown(1);
            }
            return;
        }
        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
