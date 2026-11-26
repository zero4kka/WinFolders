using System.Windows;

namespace WinFoldersSetup;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            var confirm = System.Windows.MessageBox.Show(
                "Удалить WinFolders с этого компьютера?\n\n(Ваши настройки папок в AppData сохранятся, если захотите установить снова.)",
                "Удаление WinFolders",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm == MessageBoxResult.Yes)
            {
                InstallEngine.Uninstall();
                System.Windows.MessageBox.Show(
                    "WinFolders успешно удалён.",
                    "Удаление WinFolders",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            Shutdown();
            return;
        }

        var win = new MainWindow();
        MainWindow = win;
        win.Show();
    }
}
