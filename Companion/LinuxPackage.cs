using System.Diagnostics;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// The setup folder of the Linux package (tools/package_linux.py): pinned sources, Python, compiler and analyzer. With it,
/// Game setup needs nothing installed on the player's computer. The package itself may be read-only.
/// </summary>
internal static class LinuxPackage
{
    public static void Use(string? folder = null)
    {
        folder ??= Path.Combine(AppContext.BaseDirectory, "setup");
        var manifest = Path.Combine(folder, "repository", "native", "foundation", "authored-files.json");
        if (!OperatingSystem.IsLinux() || !File.Exists(Path.Combine(folder, "bundle.json")) || !File.Exists(manifest)) return;
        PublicSetupService.AuthoredManifest = manifest;
        PublicSetupService.BundledBuild = (root, rom) => Start(folder, root, rom);
    }

    internal static ProcessStartInfo Start(string folder, string root, string rom)
    {
        var work = Path.Combine(root, "local", "companion-public", "work");
        // Only one build runs at a time (build.lock), so anything here is left from one that was interrupted.
        if (Directory.Exists(work)) Directory.Delete(work, true);
        var name = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        var start = new ProcessStartInfo(Path.Combine(folder, "bin", "python")) { WorkingDirectory = root };
        foreach (var argument in new[] { "-I", Path.Combine(folder, "build_game.py"), "--rom", rom,
            "--output", Path.Combine(root, "local", "source-builds", name), "--work", Path.Combine(work, name) }) start.ArgumentList.Add(argument);
        start.Environment["SOTS_PYTHON_HOME"] = Path.Combine(folder, "pyhome");
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("SNESRECOMP_", StringComparison.OrdinalIgnoreCase)).ToArray()) start.Environment.Remove(key);
        return start;
    }
}
