namespace MinecraftClient;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length > 0 && args[0] == "--update-helper")
        {
            LauncherUpdater.RunHelper(args);
            return;
        }

        if (!args.Contains("--skip-update-once", StringComparer.Ordinal) &&
            LauncherUpdater.TryStartPendingUpdate())
            return;

        Application.Run(new LauncherForm());
    }
}
