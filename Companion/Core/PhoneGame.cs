namespace SecretOfTheStars.Companion.Core;

/// <summary>
/// The game on Android: a module the app builds on the phone and runs as an activity, not a program with a build receipt.
/// Its settings and saves are in one folder (the app's own external folder), which the launcher treats as the profile.
/// </summary>
public interface IPhoneGame
{
    /// <summary>Version of the game source inside the app, which is what the module is built from.</summary>
    string Version { get; }
    /// <summary>The app's own checked copy of the ROM. The document the player picked cannot be opened again later.</summary>
    string RomPath { get; }
    bool Running { get; }
    /// <summary>Changes when the module does.</summary>
    string Stamp { get; }
    /// <summary>Why the module cannot start, or null when it is built and belongs to this version of the app.</summary>
    string? Problem();
    void ImportRom(string path);
    /// <summary>Reports the step, with the compiled and total source files during compilation (otherwise 0 and 0).</summary>
    Task BuildAsync(IProgress<(string Step, int Done, int Total)> progress, CancellationToken cancellationToken);
}

public static class PhoneGame
{
    /// <summary>Set by the Android host; null everywhere else.</summary>
    public static IPhoneGame? Host { get; set; }
}
