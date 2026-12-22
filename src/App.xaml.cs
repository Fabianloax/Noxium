using System.Windows;

namespace Noxium;

public partial class App : Application
{
    public static Store Store = null!;
    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        string? dataDir = null;
        bool demo = false;
        string? url = null;
        for (int i = 0; i < e.Args.Length; i++)
        {
            var a = e.Args[i];
            switch (a)
            {
                case "--data":
                    if (i + 1 < e.Args.Length) dataDir = e.Args[++i];
                    break;
                case "--demo":
                    demo = true;
                    break;
                case "--url":
                    if (i + 1 < e.Args.Length) url = e.Args[++i];
                    break;
                default:
                    if (!a.StartsWith("--")) url = a;
                    break;
            }
        }
        dataDir ??= Environment.GetEnvironmentVariable("NOXIUM_DATA");

        Store = new Store(dataDir);
        Blocklist.LoadUserList(Store.DataDir);
        Store.EnsureDefaultSpace();

        // A demo profile should never overwrite real session data.
        if (demo && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NOXIUM_DATA")) && dataDir == null)
        {
            // demo continues on the normal profile but won't be persisted unless the user interacts.
        }

        ThemeManager.Apply(Store.Settings);

        var mw = new MainWindow(Store, demo, url);
        MainWindow = mw;
        mw.Show();
    }
}
