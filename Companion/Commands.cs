using System.Diagnostics;
using System.Text.Json;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>What the Companion does without its window, the same on Windows and Linux: starting the game, and the checks.</summary>
internal static class Commands
{
    static readonly string[] Checks = ["--self-test", "--public-self-test", "--profile-update-test", "--launch-test"];

    /// <summary>The value after an argument, or null when it is not given.</summary>
    public static string? Value(string[] args, string key)
    {
        int i = Array.IndexOf(args, key);
        if (i < 0) return null;
        if (i + 1 == args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)) throw new ArgumentException("Missing value for " + key);
        return args[i + 1];
    }

    /// <summary>The exit code, or null when none of these commands was asked for.</summary>
    public static int? Run(string root, string[] args)
    {
        if (Value(args, HostPlatform.RunGameFlag) is { } game)
            return GameRun.Run(root, Value(args, "--profile") ?? throw new ArgumentException("Missing value for --profile"), game, Value(args, "--save"));
        if (!Checks.Any(args.Contains)) return null;
        try { return Check(root, args); }
        catch (Exception error)
        {
            File.WriteAllText(Value(args, "--report") ?? Path.Combine(AppContext.BaseDirectory, "companion-error.json"),
                JsonSerializer.Serialize(new { passed = false, error = error.ToString() }, new JsonSerializerOptions { WriteIndented = true }));
            return 1;
        }
    }

    static int Check(string root, string[] args)
    {
        string? Value(string key) => Commands.Value(args, key);
        string? profile = Value("--profile");
        if (Value("--profile-update-test") is string updateTests)
            return ProfileUpdateTests.Run(root, Path.GetFullPath(updateTests), Value("--rom") ?? throw new ArgumentException("Update tests require an owned ROM path."), Value("--checkpoint"));
        if (Value("--public-self-test") is string publicTests) return PublicSetupTests.Run(root, Path.GetFullPath(publicTests), Value("--rom"));
        if (Value("--self-test") is string tests) return CoreTests.Run(root, Path.GetFullPath(tests));
        if (Value("--launch-test") is string mode)
        {
            var snapshot = ProfileService.Load(root, profile);
            var launchMode = Enum.Parse<LaunchMode>(mode, true);
            var frames = Value("--verify-frames") ?? "180";
            if (!int.TryParse(frames, out var finiteFrames) || finiteFrames is < 1 or > 1000000) throw new ArgumentException("Verify frames must be 1 to 1000000.");
            ProcessStartInfo start;
            if (PublicSetupService.IsSourceProfile(snapshot.ProfileDirectory))
            {
                var copy = PrepareSourceLaunchTest(snapshot, launchMode, Value("--save"));
                snapshot = ProfileService.Load(root, copy.Profile);
                start = ProfileService.BuildLaunch(snapshot, new(launchMode, copy.Save));
                start.Environment["SNESRECOMP_RUN_FRAMES"] = finiteFrames.ToString(System.Globalization.CultureInfo.InvariantCulture);
                start.Environment["SDL_VIDEODRIVER"] = "dummy"; start.Environment["SDL_AUDIODRIVER"] = "dummy";
            }
            else
            {
                start = ProfileService.BuildLaunch(snapshot, new(launchMode, Value("--save")));
                start.ArgumentList.Add("-VerifyFrames"); start.ArgumentList.Add(frames);
            }
            start.RedirectStandardOutput = start.RedirectStandardError = true;
            using var process = Process.Start(start) ?? throw new IOException("Launch helper did not start.");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(60000)) { process.Kill(entireProcessTree: true); throw new TimeoutException("Launch verification exceeded 60 seconds; the diagnostic child was stopped."); }
            var report = new { mode, exit_code = process.ExitCode, stdout = stdout.GetAwaiter().GetResult(), stderr = stderr.GetAwaiter().GetResult() };
            File.WriteAllText(Value("--report") ?? Path.Combine(snapshot.ProfileDirectory, "companion-launch-test.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            return process.ExitCode;
        }
        return 1;
    }

    static (string Profile, string? Save) PrepareSourceLaunchTest(ProfileSnapshot snapshot, LaunchMode mode, string? savePath)
    {
        if (mode != LaunchMode.Resume && savePath is not null) throw new ArgumentException("Checkpoint input is accepted only for explicit Resume.");
        var parent = Path.Combine(snapshot.RootDirectory, "local", "runs"); PublicSetupService.RejectLinkedPath(parent); Directory.CreateDirectory(parent);
        var copy = Path.Combine(parent, "companion-launch-test-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(copy);
        foreach (var name in new[] { "config.ini", "foundation.ini", "keybinds.ini", PublicSetupService.ManifestName, PublicSetupService.GameExe })
        {
            var source = Path.Combine(snapshot.ProfileDirectory, name); PublicSetupService.RejectLinkedPath(source);
            if (File.Exists(source)) File.Copy(source, Path.Combine(copy, name), false);
        }
        var configPath = Path.Combine(copy, "config.ini"); var config = new Core.IniDocument(File.ReadAllBytes(configPath));
        config.Set("Graphics", "Renderer", "software"); config.Set("Graphics", "Fullscreen", "0"); config.Set("Graphics", "VSync", "0");
        config.Set("Sound", "EnableAudio", "0"); config.Set("General", "Autosave", "0"); config.Set("General", "DisableFrameDelay", "1");
        File.WriteAllBytes(configPath, config.ToBytes());
        var saves = Path.Combine(copy, "saves"); Directory.CreateDirectory(saves);
        string? copiedSave = null;
        if (mode == LaunchMode.Resume)
        {
            var chosen = snapshot.Saves.SingleOrDefault(s => string.Equals(s.Path, Path.GetFullPath(savePath ?? ""), StringComparison.OrdinalIgnoreCase)) ??
                throw new InvalidOperationException("Choose a listed source-profile checkpoint for Resume test.");
            PublicSetupService.RejectLinkedPath(chosen.Path);
            if (PublicSetupService.HashFile(chosen.Path) != chosen.Sha256) throw new InvalidOperationException("Checkpoint changed since it was listed.");
            copiedSave = Path.Combine(saves, Path.GetFileName(chosen.Path)); File.Copy(chosen.Path, copiedSave, false);
            if (PublicSetupService.HashFile(copiedSave) != chosen.Sha256) throw new IOException("Diagnostic checkpoint copy verification failed.");
        }
        return (copy, copiedSave);
    }
}
