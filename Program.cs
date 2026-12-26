using System.Runtime.InteropServices;

namespace Epic2Steam;

static class Program
{
    [DllImport("kernel32.dll")]
    private static extern bool AllocConsole();

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "--import", StringComparison.OrdinalIgnoreCase)))
        {
            AllocConsole();
            return ImportService.RunHeadless();
        }

        if (args.Any(a => string.Equals(a, "--watch", StringComparison.OrdinalIgnoreCase)))
        {
            return SteamWatchService.Run();
        }

        var config = AppConfig.LoadOrDetect();
        SteamWatchService.ApplyEnabled(config.MarkUninstalledDim);
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
        return 0;
    }
}
