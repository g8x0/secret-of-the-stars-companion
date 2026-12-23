using System.Diagnostics;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// "--run-game MODE --root FOLDER --profile FOLDER [--save FILE]": starts the game without a console window, keeps what it
/// prints in the log folder and returns its exit code. The launcher uses this instead of starting the game itself.
/// </summary>
internal static class GameRun
{
    const int KeptLogs = 20;

    public static int Run(string root, string profile, string mode, string? save)
    {
        var logs = Path.Combine(Path.GetFullPath(root), "local", "companion-public", "logs");
        Directory.CreateDirectory(logs);
        using var log = TextWriter.Synchronized(new StreamWriter(Path.Combine(logs, "game-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + "-" + Environment.ProcessId + ".log")) { AutoFlush = true });
        try
        {
            var start = ProfileService.BuildLaunch(ProfileService.Load(root, profile), new(Enum.Parse<LaunchMode>(mode), save));
            using var game = Process.Start(start) ?? throw new IOException("The game did not start.");
            game.OutputDataReceived += (_, line) => { if (line.Data is not null) log.WriteLine(line.Data); };
            game.ErrorDataReceived += (_, line) => { if (line.Data is not null) log.WriteLine(line.Data); };
            game.BeginOutputReadLine(); game.BeginErrorReadLine();
            game.WaitForExit();
            log.WriteLine("Exit code: " + game.ExitCode);
            return game.ExitCode;
        }
        catch (Exception error) { log.WriteLine(error); return 1; }
        finally
        {
            try { foreach (var old in new DirectoryInfo(logs).GetFiles("game-*.log").OrderByDescending(file => file.Name, StringComparer.Ordinal).Skip(KeptLogs)) old.Delete(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }
}
