using Avalonia;
using Companion.Launcher.Avalonia;
using Companion.Launcher.Core;

namespace SecretOfTheStars.Companion;

/// <summary>The Companion on Linux: the same adapter as Windows, on the kit's Avalonia window.</summary>
internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            LinuxPackage.Use();
            var root = HostPlatform.FindRoot(Commands.Value(args, "--root"));
            var profile = Commands.Value(args, "--profile");
            if (Commands.Run(root, args) is { } code) return code;
            if (RecompLauncherPrepare.IsRequested(args)) return RecompLauncherPrepare.Run(new GameAdapter(root, profile), args);
            if (DirectPlay.IsRequested(args) && DirectPlay.Run(new LauncherController(new GameAdapter(root, profile)), Console.Error) is { } exitCode) return exitCode;
            CompanionApp.AdapterFactory = () => new GameAdapter(root, profile);
            return AppBuilder.Configure<CompanionApp>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception error)
        {
            (args.Contains(RecompLauncherPrepare.Flag) ? Console.Out : Console.Error).WriteLine(error.Message);
            return 1;
        }
    }
}
