using Companion.Launcher.Core;
using Companion.Launcher.Windows;

namespace SecretOfTheStars.Companion;

/// <summary>The Companion on Windows: the shared adapter on the kit's window. --root FOLDER and --profile FOLDER open another copy.</summary>
internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            string root = HostPlatform.FindRoot(Commands.Value(args, "--root"));
            return Commands.Run(root, args) ?? CompanionApplication.Run(new GameAdapter(root, Commands.Value(args, "--profile")), args);
        }
        catch (Exception error) when (!args.Contains(RecompLauncherPrepare.Flag))
        {
            Console.Error.WriteLine(error.Message);
            if (!args.Contains("--smoke-test") && !args.Contains(HostPlatform.RunGameFlag)) MessageBox.Show(error.Message, "Secret of the Stars Companion", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
        catch (Exception error) { Console.WriteLine(error.Message); return 1; }
    }
}
