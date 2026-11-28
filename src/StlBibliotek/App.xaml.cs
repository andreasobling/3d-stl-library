using System.IO;
using System.Windows;

namespace StlBibliotek;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        string dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StlBibliotek");
        MainWindow = new MainWindow(new LocalLibrary(Path.Combine(dataDirectory, "catalog.db")),
            new AppearanceSettingsStore(Path.Combine(dataDirectory, "appearance.json")));
        MainWindow.Show();
    }
}