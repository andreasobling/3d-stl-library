using System.IO;
using System.Windows;

namespace StlBibliotek;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string database = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "StlBibliotek", "catalog.db");
        MainWindow = new MainWindow(new LocalLibrary(database));
        MainWindow.Show();
    }
}