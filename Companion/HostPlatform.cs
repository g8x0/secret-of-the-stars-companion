using Companion.Launcher.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// What differs between the systems the one adapter serves: Windows (WinForms shell), Linux (desktop/) and Android
/// (android/, both on the kit's Avalonia shell). Settings a system cannot use are not shown there, and their values stay
/// untouched in the game's own files.
/// </summary>
public static class HostPlatform
{
    public static bool Mobile { get; } = OperatingSystem.IsAndroid();
    /// <summary>The launch route the Android host accepts instead of a program path.</summary>
    public const string PackageRoute = "game";
    public const string RunGameFlag = "--run-game";

    static readonly HashSet<string> DesktopOnly = new(StringComparer.Ordinal)
    {
        GameOptions.Fullscreen, GameOptions.WindowSize, GameOptions.WindowScale, GameOptions.VSync, GameOptions.Renderer,
        GameOptions.RetroAchievements,
    };
    static readonly HashSet<string> KeyboardSections = new(StringComparer.Ordinal) { GameOptions.KeyboardSection, GameOptions.HotkeySection, GameOptions.SlotSection };

    public static bool Offers(OptionDefinition option) => Offers(option, OperatingSystem.IsWindows(), Mobile);
    public static bool Offers(OptionDefinition option, bool windows, bool mobile) =>
        // RetroAchievements uses Windows' own web client in the native game (CMakeLists.txt), so other builds have none.
        (windows || option.Id != GameOptions.RetroAchievements) &&
        !(mobile && (DesktopOnly.Contains(option.Id) || KeyboardSections.Contains(option.Section)));

    /// <summary>
    /// The folder that holds local/ (profiles, builds, logs). On Windows it is the extracted package, as it always was. A Linux
    /// package is read-only, so there it is the data folder RecompLauncher gives, or the player's own data folder.
    /// </summary>
    public static string FindRoot(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested)) return Path.GetFullPath(requested);
        if (!OperatingSystem.IsWindows()) return Path.Combine(CompanionDataPaths.DesktopRoot(), GameAdapter.GameId);
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "tools", "Start-Foundation.ps1"))) return directory.FullName;
        throw new DirectoryNotFoundException("Start the Companion from its extracted folder, or pass --root followed by the project folder.");
    }
}
