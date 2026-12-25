using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Companion.Launcher.Core;
using Companion.Launcher.Input;
using Companion.Launcher.RetroAchievements;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// Secret of the Stars on the Companion launcher kit, for Windows, Linux and Android. The game's settings, saves and builds
/// stay where earlier Companions kept them (local/companion-public and its profiles); this class only puts the kit's window
/// on top of <see cref="ProfileService"/>, <see cref="PublicSetupService"/> and <see cref="ProfileUpdateService"/>.
/// The launcher's own three choices (ROM, what Play starts, which checkpoint to resume) are in its settings.json.
/// </summary>
public sealed class GameAdapter : JsonGameAdapterBase, IRetroAchievementsGame, IControllerAwareGame, IGameSaves, IGameTools,
    IGamePresets, IGameDiagnostics, IGameVersion, IRecompLauncherGame
{
    public const string GameId = "secret-of-the-stars";
    public static readonly ProfileDescriptor Original = new("original", "USA", "original");
    const int KeptSettingsBackups = 50;

    readonly string root;
    readonly string? fixedProfile;
    readonly IReadOnlyList<GameOptions.Row> rows;
    readonly object gate = new();
    (string Stamp, ProfileSnapshot? Snapshot, string? Problem) loaded = ("", null, null);
    (string Stamp, IReadOnlyList<SourceBuild> Builds) builds = ("", []);

    /// <param name="root">The folder that holds local/.</param>
    /// <param name="profile">A profile folder to use instead of the selected one (--profile).</param>
    /// <param name="launcherData">Where the launcher keeps its own choices; checks pass a disposable folder.</param>
    public GameAdapter(string root, string? profile = null, string? launcherData = null) : this(Start(root, profile), launcherData) { }

    GameAdapter((string Root, string? Profile, IReadOnlyList<GameOptions.Row> Rows, GameDefinition Definition) start, string? launcherData)
        : base(start.Definition, [Original], launcherData ?? Path.Combine(start.Root, "local", "companion-public", "launcher"))
    {
        (root, fixedProfile, rows, _) = start;
        AdoptRuntimeControls();
    }

    static (string, string?, IReadOnlyList<GameOptions.Row>, GameDefinition) Start(string root, string? profile)
    {
        root = Path.GetFullPath(root);
        profile = string.IsNullOrWhiteSpace(profile) ? null : Path.IsPathRooted(profile) ? Path.GetFullPath(profile) : Path.GetFullPath(Path.Combine(root, profile));
        ProfileSnapshot? snapshot = null;
        try { snapshot = ProfileService.Load(root, profile); }
        catch (Exception error) when (IsExpected(error)) { }
        var rows = GameOptions.Create(snapshot?.Settings ?? new GameSettings { Renderer = ProfileService.DefaultRenderer });
        // The two prepared previews exist only in the development checkout, next to their launch scripts.
        var previews = OperatingSystem.IsWindows() && snapshot is not null && !PublicSetupService.IsSourceProfile(snapshot.ProfileDirectory) &&
            File.Exists(Path.Combine(root, "tools", "Start-LikadoPreview.ps1")) && Directory.Exists(snapshot.ProfileDirectory);
        var launcherRows = GameOptions.LauncherRows(DefaultRom(root, snapshot), previews);
        if (HostPlatform.Mobile) launcherRows = launcherRows.Where(option => option.Id != GameOptions.View).ToArray();
        var scene = Path.Combine(root, "local", "evidence", "companion-play-scene.png");
        var theme = new LauncherTheme("#111B30", "#14243D", "#F2DB7E", "#EBEEF7", "#A6B4CA")
        {
            Kicker = "Super Nintendo · Recompiled",
            RuleColor = "#7FA6E8",
            HeroImage = File.Exists(scene) ? scene : null,
        };
        return (root, profile, rows, new(GameId, "Secret of the Stars", "Your original adventure, with PC controls and presentation settings.",
            [.. launcherRows, .. rows.Select(row => row.Option)], HasSetup: true, CanResume: true, Branding: theme)
        {
            SectionIntros = new Dictionary<string, string>
            {
                [GameOptions.HotkeySection] = "Keyboard shortcuts for the next launch. Controller shortcuts are on the Controller page. Escape always closes an open overlay.",
                [GameOptions.SlotSection] = "Keys for each of the twenty checkpoints. Loading one replaces the game you are playing.",
                ["RetroAchievements"] = "Casual mode only: RetroAchievements does not accept Hardcore from PC ports with save states and rewind.\n"
                    + "Loading a save or rewinding restarts any achievement that was partway through.",
            },
        });
    }

    static bool IsExpected(Exception error) => error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException
        or JsonException or KeyNotFoundException or System.Text.DecoderFallbackException;

    public string DisplayVersion { get; } =
        (typeof(GameAdapter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "").Split('+')[0];

    // ---------------------------------------------------------------- the selected profile

    /// <summary>The selected profile, re-read only when one of its files changed: reading it hashes the game and the ROM.</summary>
    ProfileSnapshot? Current(out string? problem)
    {
        lock (gate)
        {
            var selected = fixedProfile ?? PublicSetupService.GetSelectedProfile(root);
            var stamp = Stamp(selected);
            if (loaded.Stamp != stamp || stamp.Length == 0)
            {
                try { loaded = (stamp, ProfileService.Load(root, selected), null); }
                catch (Exception error) when (IsExpected(error)) { loaded = (stamp, null, error.Message); }
            }
            problem = loaded.Problem;
            return loaded.Snapshot;
        }
    }

    ProfileSnapshot? Current() => Current(out _);

    string Stamp(string? selected)
    {
        var profile = selected ?? Path.Combine(root, "local", "player-foundation");
        var text = new System.Text.StringBuilder(profile);
        void Add(string path)
        {
            var file = new FileInfo(path);
            text.Append('|').Append(file.Exists ? file.Length + ":" + file.LastWriteTimeUtc.Ticks : "-");
        }
        foreach (var name in new[] { "config.ini", "foundation.ini", "keybinds.ini", "controls-v2.done", "presentation-vsync-v1.done", PublicSetupService.GameExe, PublicSetupService.ManifestName })
            Add(Path.Combine(profile, name));
        if (PhoneGame.Host is { } phone) { text.Append('|').Append(phone.Stamp); Add(phone.RomPath); }
        Add(Path.Combine(root, "local", "evidence", "build-receipt.json"));
        Add(Path.Combine(root, "local", "native-proof", PublicSetupService.GameName, "build", PublicSetupService.GameExe));
        Add(Path.Combine(root, "local", "inputs", "clean-usa.sfc"));
        try
        {
            if (PublicSetupService.IsSourceProfile(profile))
            {
                var source = PublicSetupService.ReadProfile(profile);
                Add(source.RomPath); Add(source.ReceiptPath);
                Add(Path.Combine(Path.GetDirectoryName(source.ReceiptPath)!, "build", PublicSetupService.GameExe));
            }
            var saves = Path.Combine(profile, "saves");
            if (Directory.Exists(saves)) foreach (var save in Directory.EnumerateFiles(saves, "*.sav").Order(StringComparer.Ordinal)) { text.Append('|').Append(save); Add(save); }
        }
        catch (Exception error) when (IsExpected(error)) { return ""; }   // never cached
        return text.ToString();
    }

    static bool HoldsProfile(ProfileSnapshot? snapshot) => snapshot is not null && Directory.Exists(snapshot.ProfileDirectory);
    static bool IsSource(ProfileSnapshot snapshot) => PublicSetupService.IsSourceProfile(snapshot.ProfileDirectory);

    static string DefaultRom(string root, ProfileSnapshot? snapshot)
    {
        if (PhoneGame.Host is { } phone) return File.Exists(phone.RomPath) ? phone.RomPath : "";
        try
        {
            if (snapshot is not null && IsSource(snapshot)) return PublicSetupService.ReadProfile(snapshot.ProfileDirectory).RomPath;
            var own = Path.Combine(root, "local", "inputs", "clean-usa.sfc");
            return snapshot is not null && Directory.Exists(snapshot.ProfileDirectory) && File.Exists(own) ? own : "";
        }
        catch (Exception error) when (IsExpected(error)) { return ""; }
    }

    // ---------------------------------------------------------------- settings

    public override SettingsSnapshot ReadSettings(ProfileDescriptor profile)
    {
        var stored = base.ReadSettings(profile);
        var snapshot = Current();
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        var settings = snapshot?.Settings ?? new GameSettings { Renderer = ProfileService.DefaultRenderer };
        foreach (var row in rows) values[row.Option.Id] = row.Read(settings);
        foreach (var option in Definition.Options.Where(option => GameOptions.LauncherIds.Contains(option.Id)))
            values[option.Id] = stored.Values.TryGetValue(option.Id, out var saved) && OptionValidation.ValidateValue(option, saved) is null ? saved.Clone() : option.DefaultValue.Clone();
        // The ROM the selected game was built from is the one in use; a saved path matters before the first build, or once that ROM moved.
        if (snapshot is not null && DefaultRom(root, snapshot) is { Length: > 0 } used && (File.Exists(used) || !File.Exists(values[GameOptions.RomPath].GetString())))
            values[GameOptions.RomPath] = OptionValue.From(used);
        return new(values, stored.Revision + "|" + Revision(snapshot));
    }

    static string Revision(ProfileSnapshot? snapshot) => snapshot is null ? "none" : snapshot.ProfileDirectory + "|" +
        string.Join('|', new[] { "config.ini", "foundation.ini", "keybinds.ini", PublicSetupService.ManifestName }.Select(name => snapshot.Files[Path.Combine(snapshot.ProfileDirectory, name)].Sha256));

    public override IReadOnlyList<string> ValidateCustom(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values) =>
        Definition.Options.Where(option => option.Kind == OptionKind.Key && values.ContainsKey(option.Id))
            .Select(option => GameOptions.KeyProblem(option, values[option.Id].GetString())).OfType<string>().ToArray();

    public override void ApplySettings(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values, string expectedRevision)
    {
        var current = ReadSettings(profile);
        if (current.Revision != expectedRevision) throw new SettingsConflictException();
        bool Changed(string id) => values.TryGetValue(id, out var value) && value.GetRawText() != current.Values[id].GetRawText();
        // Judge only what the player changed: a key already in the files that the launcher would not offer is not an error.
        var errors = OptionValidation.Validate(Definition, values).Concat(ValidateCustom(profile, values.Where(pair => current.Values.ContainsKey(pair.Key) && Changed(pair.Key)).ToDictionary())).ToArray();
        if (errors.Length > 0) throw new SettingsValidationException(errors);

        var snapshot = Current();
        var changed = rows.Where(row => Changed(row.Option.Id)).ToArray();
        if (changed.Length > 0)
        {
            var settings = RequireProfile(snapshot).Settings.DeepCopy();
            foreach (var row in changed) row.Write(settings, values[row.Option.Id]);
            Write(snapshot!, settings);
        }
        if (Changed(GameOptions.RomPath) && values[GameOptions.RomPath].GetString() is { Length: > 0 } rom)
        {
            // Wrong ROMs are refused here, before anything is saved.
            rom = PublicSetupService.ValidateRom(rom);
            if (PhoneGame.Host is { } phone) { if (rom != phone.RomPath) phone.ImportRom(rom); }
            else if (HoldsProfile(snapshot) && IsSource(snapshot!)) PublicSetupService.RelocateRom(root, snapshot!.ProfileDirectory, rom);
        }
        if (GameOptions.LauncherIds.Any(id => values.ContainsKey(id) && Changed(id)))
        {
            var stored = base.ReadSettings(profile);
            var next = stored.Values.ToDictionary(pair => pair.Key, pair => pair.Value.Clone(), StringComparer.Ordinal);
            foreach (var id in GameOptions.LauncherIds) if (values.ContainsKey(id) && Changed(id)) next[id] = values[id].Clone();
            Store(profile).Write(next, stored.Revision);
        }
    }

    static ProfileSnapshot RequireProfile(ProfileSnapshot? snapshot) => HoldsProfile(snapshot) ? snapshot!
        : throw new InvalidOperationException("Run Game setup first. The game's settings can be changed once it is built.");

    static void Write(ProfileSnapshot snapshot, GameSettings settings)
    {
        var result = ProfileService.Apply(snapshot, settings);
        if (!result.Success) throw new InvalidOperationException(result.Message);
        if (result.BackupDirectory is not null) TrimBackups(Path.GetDirectoryName(result.BackupDirectory)!);
    }

    /// <summary>Every change is saved at once and leaves a small backup, so only the newest ones are kept.</summary>
    static void TrimBackups(string folder)
    {
        try
        {
            foreach (var old in new DirectoryInfo(folder).GetDirectories("settings-*").OrderByDescending(entry => entry.Name, StringComparer.Ordinal).Skip(KeptSettingsBackups)) old.Delete(true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public IReadOnlyList<OptionPreset> Presets { get; } =
    [
        Presentation("original-pixels", "Original pixels", "The original artwork at your window size, in the original view.", false, false),
        Presentation("enhanced-pixels", "Enhanced pixels", "Smoother pixel edges in the original view.", true, false),
        Presentation("widescreen", "Widescreen", "Enhanced pixels, and wider scenes where they are supported.", true, true),
    ];

    static OptionPreset Presentation(string id, string title, string description, bool enhanced, bool wide) =>
        new(id, title, description, new Dictionary<string, JsonElement> { [GameOptions.EnhancedPixels] = OptionValue.From(enhanced), [GameOptions.Widescreen] = OptionValue.From(wide) });

    // ---------------------------------------------------------------- playing

    public override Readiness CheckReady(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values)
    {
        var snapshot = Current(out var problem);
        if (snapshot is { Readiness.Ready: true })
        {
            var count = snapshot.Saves.Count;
            return new(true, count == 0 ? "Ready to play." : $"Ready to play. {count} checkpoint{(count == 1 ? "" : "s")} saved.");
        }
        var rom = values.TryGetValue(GameOptions.RomPath, out var chosen) ? chosen.GetString() ?? "" : "";
        if (!File.Exists(rom)) return new(false, rom.Length == 0 ? "Choose your Secret of the Stars (USA) ROM to begin." : "Your ROM is no longer at " + rom + ". Choose it again.") { Choose = [GameOptions.RomPath] };
        if (HoldsProfile(snapshot)) return new(false, snapshot!.Readiness.Message);
        return new(false, problem ?? PublicSetupService.GetSelectionProblem(root) ?? "Your ROM is chosen. Open Game setup and press Run setup to build the game from it.");
    }

    public override LaunchPlan BuildLaunchPlan(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values, bool resume)
    {
        var ready = CheckReady(profile, values);
        if (!ready.Ready) throw new InvalidOperationException(ready.Summary);
        var snapshot = Current()!;
        if (ProfileService.IsGameRunning(snapshot)) throw new InvalidOperationException("The game is already running.");
        var mode = resume ? LaunchMode.Resume : (values.TryGetValue(GameOptions.View, out var view) ? view.GetString() : null) switch
        {
            "original" => LaunchMode.OriginalView,
            "widescreen-preview" => LaunchMode.WidescreenPreview,
            "menu-preview" => LaunchMode.HdMenuPreview,
            _ => LaunchMode.Play,
        };
        var save = resume ? ResumeSave(snapshot, values).Path : null;
        if (!OperatingSystem.IsWindows() || PhoneGame.Host is not null)
        {
            // The game starts by itself there: it has no console window to hide, and an AppImage may close under a program
            // that still runs from inside it. The kit can add variables for the game but not remove them.
            foreach (var name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(name => name.StartsWith("SNESRECOMP_", StringComparison.OrdinalIgnoreCase)).ToArray())
                Environment.SetEnvironmentVariable(name, null);
            var start = ProfileService.BuildLaunch(snapshot, new(mode, save));
            return new(PhoneGame.Host is null ? start.FileName : HostPlatform.PackageRoute, start.WorkingDirectory, [.. start.ArgumentList],
                start.Environment.Where(pair => pair.Value is not null && Environment.GetEnvironmentVariable(pair.Key) != pair.Value).ToDictionary(pair => pair.Key, pair => pair.Value!));
        }
        var arguments = new List<string> { HostPlatform.RunGameFlag, mode.ToString(), "--root", root, "--profile", snapshot.ProfileDirectory };
        if (save is not null) { arguments.Add("--save"); arguments.Add(save); }
        // The game is a console program. This program starts it for the kit so that no console window opens and its messages
        // are kept in the log folder (GameRun).
        return new(Environment.ProcessPath ?? throw new InvalidOperationException("The Companion's own location is unknown."), root, arguments);
    }

    static SaveEntry ResumeSave(ProfileSnapshot snapshot, IReadOnlyDictionary<string, JsonElement> values)
    {
        var choice = values.TryGetValue(GameOptions.ResumeFrom, out var value) ? value.GetString() : null;
        if (snapshot.Saves.Count == 0) throw new InvalidOperationException("There are no checkpoints yet. Play, then press Shift+F1 to save one.");
        if (choice is null or "newest") return snapshot.Saves[0];
        return snapshot.Saves.FirstOrDefault(save => save.Label.Equals(choice, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException("That checkpoint slot is empty. Choose another one under Game, or use the newest.");
    }

    public string? LogDirectory(ProfileDescriptor profile) => Path.Combine(root, "local", "companion-public", "logs");

    // ---------------------------------------------------------------- setup

    static readonly string[] BuildTools = ["git", "python", "cargo", "cmake", "ninja", "clang"];

    public override Task SetupAsync(ProfileDescriptor profile, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (PhoneGame.Host is { } phone) return BuildOnPhoneAsync(phone, progress, cancellationToken);
        // The development install is built and replaced by hand; setup would leave it, and its saves, for a fresh profile.
        if (Current() is { Readiness.Ready: true } installed && !IsSource(installed))
        {
            progress?.Report(new("The game is ready. This folder uses the development install, which setup does not replace.", 1));
            return Task.CompletedTask;
        }
        var rom = ReadSettings(profile).Values[GameOptions.RomPath].GetString();
        if (string.IsNullOrWhiteSpace(rom)) throw new InvalidOperationException("Choose your ROM on the Play page first.");
        return Task.Run(() => BuildAsync(rom, progress ?? new Progress<OperationProgress>(), cancellationToken), cancellationToken);
    }

    static async Task BuildOnPhoneAsync(IPhoneGame phone, IProgress<OperationProgress>? progress, CancellationToken cancellationToken)
    {
        if (!File.Exists(phone.RomPath)) throw new InvalidOperationException("Choose your ROM on the Play page first.");
        progress?.Report(new("Building the game on your phone. Keep this app open; the first time can take a while.", 0.01));
        await phone.BuildAsync(new StepProgress(progress), cancellationToken).ConfigureAwait(false);
        progress?.Report(new("The game is ready.", 1));
    }

    sealed class StepProgress(IProgress<OperationProgress>? progress) : IProgress<(string Step, int Done, int Total)>
    {
        public void Report((string Step, int Done, int Total) value) =>
            progress?.Report(new(value.Step, value.Total > 0 ? 0.58 + 0.4 * value.Done / value.Total : null));
    }

    /// <summary>The selected profile when it is ready and was built from this release's game source.</summary>
    ProfileSnapshot? UpToDate() => Current() is { Readiness.Ready: true } snapshot && IsSource(snapshot) &&
        PublicSetupService.MatchesCurrentSource(root, PublicSetupService.ReadProfile(snapshot.ProfileDirectory).ReceiptPath) ? snapshot : null;

    public bool IsPrepared() => UpToDate() is not null;

    public void ValidateInput(string inputId, string path)
    {
        if (inputId != "game") throw new InvalidDataException("Unknown input: " + inputId);
        try { PublicSetupService.ValidateRom(path); }
        catch (InvalidOperationException error) { throw new InvalidDataException(error.Message); }
    }

    public Task PrepareAsync(IReadOnlyDictionary<string, string> inputs, IProgress<OperationProgress> progress, CancellationToken cancellationToken) =>
        BuildAsync(inputs["game"], progress, cancellationToken);

    async Task BuildAsync(string rom, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        progress.Report(new("Checking your ROM", 0));
        rom = PublicSetupService.ValidateRom(rom);
        // The same ROM in a new place keeps the build and every save.
        if (Current() is { } selected && HoldsProfile(selected) && IsSource(selected)) PublicSetupService.RelocateRom(root, selected.ProfileDirectory, rom);
        if (IsPrepared()) { progress.Report(new("The game is already built from this release.", 1)); return; }

        var existing = PublicSetupService.DiscoverBuilds(root).FirstOrDefault(build => PublicSetupService.MatchesCurrentSource(root, build.ReceiptPath));
        var receipt = existing?.ReceiptPath;
        if (receipt is not null) progress.Report(new("Using the build already in this folder", 0.95));
        else
        {
            if (PublicSetupService.BundledBuild is null)
            {
                var missing = BuildTools.Where(tool => FindOnPath(tool) is null).ToArray();
                if (missing.Length > 0)
                    throw new InvalidOperationException("Missing build tools: " + string.Join(", ", missing) + ". Install Git, Python 3.11+, Rust (rustup), CMake, Ninja and LLVM Clang, add them to PATH, then run setup again. See BUILDING.md.");
            }
            progress.Report(new("Building the game from your ROM. The first time takes " + (PublicSetupService.BundledBuild is null ? "15 to 30" : "10 to 40") + " minutes.", 0.01));
            receipt = await PublicSetupService.CompileAsync(root, rom, new BuildProgress(progress), cancellationToken).ConfigureAwait(false);
        }
        progress.Report(new("Selecting the new build", 0.97));
        Select(receipt, rom, progress);
        progress.Report(new("The game is ready.", 1));
    }

    /// <summary>Carries settings and saves forward when the two builds declare compatible checkpoints; otherwise starts a
    /// fresh profile and leaves the previous one in place.</summary>
    void Select(string receipt, string rom, IProgress<OperationProgress>? progress)
    {
        if (Current() is { Readiness.Ready: true } previous && IsSource(previous))
        {
            try { ProfileUpdateService.Update(previous, receipt); return; }
            catch (Exception error) when (error is IOException or InvalidOperationException)
            { progress?.Report(new("Saves were not carried over (" + error.Message + "). The previous profile stays in local/companion-public/profiles.")); }
        }
        PublicSetupService.AdoptBuild(root, receipt, rom);
        // A fresh profile has the default buttons; give it the player's own.
        var saved = new ControllerConfigurationStore(ControllerConfigurationPath(Original)).Read().Configuration;
        if (saved is not null) ExportToRuntime(Original, saved);
    }

    /// <summary>Turns the build's output lines into the kit's progress. Without counts the bar follows the usual build time.</summary>
    sealed class BuildProgress(IProgress<OperationProgress> progress) : IProgress<string>
    {
        static readonly TimeSpan Usual = TimeSpan.FromMinutes(30);
        static readonly Dictionary<string, (string Text, double At)> Steps = new(StringComparer.Ordinal)
        {
            ["verify"] = ("Checking the build files", 0.01), ["runtime"] = ("Checking the build files", 0.02), ["preflight"] = ("Reading your ROM", 0.03),
            ["generate"] = ("Generating the game's code from your ROM. This is the longest step", 0.04), ["headers"] = ("Generating the game's code", 0.5),
            ["validate"] = ("Checking the generated code", 0.52), ["cpu"] = ("Generating the processor code", 0.55), ["compile"] = ("Compiling the game", 0.58),
        };
        readonly Stopwatch clock = Stopwatch.StartNew();
        double reached;

        public void Report(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (line.StartsWith("SOTS_SETUP:", StringComparison.Ordinal))
            {
                if (Steps.TryGetValue(line[11..].Trim(), out var step)) { reached = step.At; progress.Report(new(step.Text, step.At)); }
                return;
            }
            if (line.StartsWith("SOTS_UNITS:", StringComparison.Ordinal))
            {
                var parts = line[11..].Split('/');
                if (parts.Length == 2 && int.TryParse(parts[0], out var done) && int.TryParse(parts[1], out var total) && total > 0)
                    progress.Report(new($"Compiling the game: {done} of {total}", 0.58 + 0.38 * done / total));
                return;
            }
            if (PublicSetupService.BundledBuild is not null) { if (line.StartsWith("SOTS_ERROR:", StringComparison.Ordinal)) progress.Report(new(line[11..], reached)); return; }
            progress.Report(new(line.Length > 110 ? line[..110] + "..." : line, 0.02 + 0.93 * Math.Min(1, clock.Elapsed / Usual)));
        }
    }

    static string? FindOnPath(string tool)
    {
        foreach (var folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var extension in OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : [""])
            {
                try { var candidate = Path.Combine(folder.Trim('"'), tool + extension); if (File.Exists(candidate)) return candidate; }
                catch (ArgumentException) { }
            }
        return null;
    }

    // ---------------------------------------------------------------- tools

    public IReadOnlyList<LauncherTool> Tools
    {
        get
        {
            var tools = new List<LauncherTool>();
            if (HostPlatform.Mobile) return tools;
            var snapshot = Current();
            var source = snapshot is not null && HoldsProfile(snapshot) && IsSource(snapshot);
            var inUse = source ? PublicSetupService.ReadProfile(snapshot!.ProfileDirectory).ReceiptPath : null;
            if (source && ProfileUpdateService.GetRollback(root, snapshot!.ProfileDirectory) is not null)
                tools.Add(new("rollback", "Go back to the previous build", "Selects the profile you used before the last update. Both keep their own saves; newer progress is not merged into the older one.",
                    context => Task.Run(() =>
                    {
                        ProfileUpdateService.Rollback(Current() ?? throw new InvalidOperationException("No profile is selected."));
                        AdoptRuntimeControls();
                        return LauncherToolResult.Success("The previous build and its saves are selected.");
                    })));
            var number = 0;
            foreach (var build in Builds().Where(build => !string.Equals(build.ReceiptPath, inUse, StringComparison.OrdinalIgnoreCase)))
            {
                var receipt = build.ReceiptPath;
                var name = $"{build.Version} from {build.CreatedUtc.ToLocalTime():g}";
                tools.Add(new("use-build-" + ++number, "Use build " + name, source
                        ? "Copies your settings and saves into a new profile with this build. The current profile stays as it is."
                        : "Makes a new profile with this finished build, so setup does not have to build again.",
                    context => Task.Run(() =>
                    {
                        var rom = PublicSetupService.ValidateRom(context.Values[GameOptions.RomPath].GetString() ?? "");
                        string? note = null;
                        Select(receipt, rom, new Relay(value => note = value));
                        return LauncherToolResult.Success("Build " + name + " is selected." + (note is null ? "" : " " + note));
                    })));
                if (source)
                    tools.Add(new("fresh-build-" + number, "Start fresh with build " + name, "Makes a new profile with default settings and no saves. The current profile stays as it is.",
                        context => Task.Run(() =>
                        {
                            PublicSetupService.AdoptBuild(root, receipt, PublicSetupService.ValidateRom(context.Values[GameOptions.RomPath].GetString() ?? ""));
                            AdoptRuntimeControls();
                            return LauncherToolResult.Success("A fresh profile with build " + name + " is selected.");
                        })));
            }
            if (HoldsProfile(snapshot)) tools.Add(Folder("open-profile", "Open the game's folder", "The selected profile: the game, its settings files and saves.", snapshot!.ProfileDirectory));
            tools.Add(Folder("open-logs", "Open the log folder", "What setup and the game reported. Attach the newest file when you report a problem.", LogDirectory(Original)!));
            return tools;
        }
    }

    sealed class Relay(Action<string> report) : IProgress<OperationProgress> { public void Report(OperationProgress value) => report(value.Detail); }

    static LauncherTool Folder(string id, string title, string description, string folder) => new(id, title, description, context =>
    {
        Directory.CreateDirectory(folder);
        using var opened = Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true });
        return Task.FromResult(LauncherToolResult.Success("Opened " + folder));
    }, RequiresCleanDraft: false);

    IReadOnlyList<SourceBuild> Builds()
    {
        lock (gate)
        {
            var folder = Path.Combine(root, "local", "source-builds");
            var stamp = Directory.Exists(folder)
                ? string.Join('|', Directory.EnumerateDirectories(folder).Order(StringComparer.Ordinal).Select(build => new FileInfo(Path.Combine(build, "source-build-receipt.json"))).Where(file => file.Exists).Select(file => file.FullName + ":" + file.LastWriteTimeUtc.Ticks))
                : "";
            if (stamp != builds.Stamp) builds = (stamp, stamp.Length == 0 ? [] : PublicSetupService.DiscoverBuilds(root));
            return builds.Builds;
        }
    }

    // ---------------------------------------------------------------- RetroAchievements

    public string RaClientName => "SecretOfTheStarsCompanion";
    string? IRetroAchievementsGame.EnabledOptionId => HostPlatform.Offers(Definition.Options[0] with { Id = GameOptions.RetroAchievements }) ? GameOptions.RetroAchievements : null;

    /// <summary>retroachievements.token beside the game, where the game reads it.</summary>
    public IRaCredentialStore CredentialStore(ProfileDescriptor profile) =>
        new TokenFileStore(Path.Combine(Current()?.ProfileDirectory ?? Path.Combine(root, "local", "companion-public"), "retroachievements.token"));

    public RaGameReference? GameFor(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values) =>
        HostPlatform.Offers(Definition.Options[0] with { Id = GameOptions.RetroAchievements }) ? new("Tecmo Secret of the Stars", 1250, "d26babb046182e3a564fb1bdddce7e42") : null;

    public string? BlockedReason(ProfileDescriptor profile, IReadOnlyDictionary<string, JsonElement> values)
    {
        int Percent(string id) => values.TryGetValue(id, out var value) && value.TryGetInt32(out var number) ? number : 100;
        var reasons = new List<string>();
        if (Percent("enhance.xp") != 100) reasons.Add("the experience rate");
        if (Percent("enhance.gold") != 100) reasons.Add("the gold rate");
        if (Percent("enhance.encounters") != 100) reasons.Add("the random encounter rate");
        // The game itself refuses achievements while the discount is on, and it is on unless the player turns it off.
        if (values.TryGetValue(GameOptions.ShopDiscount, out var discount) && discount.ValueKind == JsonValueKind.True)
            return "Achievements are off while the starting shop discount is on" + (reasons.Count == 0 ? "" : ", or while " + string.Join(" and ", reasons) + (reasons.Count == 1 ? " is" : " are") + " not 100%")
                + ". Change it under Enhancements to earn them.";
        return reasons.Count == 0 ? null : "Achievements are off while " + string.Join(" and ", reasons) + (reasons.Count == 1 ? " is" : " are") + " not 100%. Set it back under Enhancements to earn them.";
    }

    // ---------------------------------------------------------------- controllers

    static readonly HotkeyAction[] PadHotkeys = HotkeyCatalog.Actions.Where(action => !action.Id.StartsWith("Controls", StringComparison.Ordinal)).ToArray();

    static readonly IReadOnlyList<InputActionDefinition> Actions =
    [
        .. SnesRecompGamepadMap.SnesActions(),
        .. PadHotkeys.Where(action => action.Slots == 1).Select(action => PadAction(action, null)),
        .. PadHotkeys.Where(action => action.Slots > 1).SelectMany(action => Enumerable.Range(0, action.Slots).Select(slot => PadAction(action, slot))),
    ];

    static InputActionDefinition PadAction(HotkeyAction action, int? slot) =>
        new(GameOptions.HotkeyId(action.Id, slot), slot is { } value ? $"{action.Label} {value + 1}" : action.Label, slot is null ? "Shortcuts" : action.Label,
            ParsePad(HotkeyCatalog.GetSlot(action.Controller, slot ?? 0)) is { } binding ? [binding] : [], AllowChord: true, MaximumBindings: 1);

    static PadBinding? ParsePad(string text)
    {
        if (HotkeyCatalog.IsUnbound(text)) return null;
        try { return SnesRecompGamepadMap.ParseBinding(text); }
        catch (FormatException) { return null; }   // three buttons or a name this launcher does not know: left as it is in the file
    }

    public IReadOnlyList<InputActionDefinition> InputActions => Actions;
    public string ControllerConfigurationPath(ProfileDescriptor profile) => Path.Combine(DataRoot, GameId, "controllers.json");
    public ControllerRuntimeFeatures RuntimeFeatures => new(Vibration: false, StickShaping: true, PerDeviceProfiles: false);
    public IEnumerable<string> Sdl3SearchDirectories => [AppContext.BaseDirectory];

    /// <summary>What the game's own files say now: the twelve pad buttons, every controller shortcut and the stick deadzone.</summary>
    static Dictionary<string, PadBinding?> RuntimeBindings(GameSettings settings)
    {
        var bindings = new Dictionary<string, PadBinding?>(StringComparer.Ordinal);
        var ids = SnesRecompGamepadMap.SnesActionIds();
        for (var i = 0; i < ids.Count; i++) bindings[ids[i]] = ParsePad(HotkeyCatalog.GetSlot(settings.HotkeyBindings["Controls"].Controller, i));
        foreach (var action in PadHotkeys)
            for (var slot = 0; slot < action.Slots; slot++)
                bindings[GameOptions.HotkeyId(action.Id, action.Slots > 1 ? slot : null)] = ParsePad(HotkeyCatalog.GetSlot(settings.HotkeyBindings[action.Id].Controller, slot));
        return bindings;
    }

    static ControllerConfiguration WithRuntime(ControllerConfiguration configuration, GameSettings settings)
    {
        var profile = configuration.DefaultProfile;
        var bindings = profile.Bindings.ToDictionary(pair => pair.Key, pair => pair.Value.ToList(), StringComparer.Ordinal);
        foreach (var (id, binding) in RuntimeBindings(settings)) bindings[id] = binding is null ? [] : [binding.ToString()];
        var deadzone = Math.Clamp(settings.Deadzone / 32767.0, 0, 0.9);
        var updated = profile with
        {
            Bindings = bindings,
            LeftStick = SnesRecompGamepadMap.Deadzone(profile) == settings.Deadzone ? profile.LeftStick : profile.LeftStick with { InnerDeadzone = deadzone },
        };
        return configuration with { Profiles = configuration.Profiles.Select(entry => ReferenceEquals(entry, profile) ? updated : entry).ToList() };
    }

    public ControllerConfiguration? ImportExisting(ProfileDescriptor profile) =>
        Current() is { } snapshot && HoldsProfile(snapshot) ? WithRuntime(ControllerConfiguration.CreateDefault(Actions), snapshot.Settings) : null;

    /// <summary>The game's files win over the launcher's saved document: another build, a rollback or a hand edit may have changed them.</summary>
    void AdoptRuntimeControls()
    {
        try
        {
            var store = new ControllerConfigurationStore(ControllerConfigurationPath(Original));
            var (configuration, revision) = store.Read();
            if (configuration is null || Current() is not { } snapshot || !HoldsProfile(snapshot)) return;
            var updated = WithRuntime(configuration, snapshot.Settings);
            if (ControllerConfigurationJson.Serialize(updated) != ControllerConfigurationJson.Serialize(configuration)) store.Write(updated, revision);
        }
        catch (Exception error) when (IsExpected(error)) { }
    }

    public void ExportToRuntime(ProfileDescriptor profile, ControllerConfiguration configuration)
    {
        var snapshot = RequireProfile(Current());
        var settings = snapshot.Settings.DeepCopy();
        var wanted = configuration.DefaultProfile;
        var ids = SnesRecompGamepadMap.SnesActionIds();
        foreach (var (id, now) in RuntimeBindings(snapshot.Settings))
        {
            var next = wanted.BindingsFor(id).Cast<PadBinding?>().FirstOrDefault();
            if (Equals(next, now)) continue;
            var text = "None";
            if (next is { } binding)
            {
                try { text = SnesRecompGamepadMap.Format(binding); }
                catch (NotSupportedException error) { throw new InvalidOperationException(error.Message + " Choose a button, trigger or stick click."); }
            }
            var position = ids.ToList().IndexOf(id);
            var (action, slot) = position >= 0 ? ("Controls", position) : Hotkey(id);
            var count = position >= 0 ? 12 : PadHotkeys.First(entry => entry.Id == action).Slots;
            settings.HotkeyBindings[action] = settings.HotkeyBindings[action] with { Controller = HotkeyCatalog.SetSlot(settings.HotkeyBindings[action].Controller, slot, count, text) };
        }
        var deadzone = SnesRecompGamepadMap.Deadzone(wanted);
        // A percentage cannot name every raw value, so an untouched one stays exactly as it was.
        if (Math.Abs(deadzone - Math.Clamp(settings.Deadzone, 0, 29490)) > 1) settings.Deadzone = deadzone;
        Write(snapshot, settings);
    }

    static (string Action, int Slot) Hotkey(string id)
    {
        foreach (var action in PadHotkeys)
            for (var slot = 0; slot < action.Slots; slot++)
                if (GameOptions.HotkeyId(action.Id, action.Slots > 1 ? slot : null) == id) return (action.Id, slot);
        throw new ArgumentException("Unknown controller action: " + id);
    }

    // ---------------------------------------------------------------- saves

    public IReadOnlyList<string> SaveSources(ProfileDescriptor profile) => Current() is { } snapshot ? [Path.Combine(snapshot.ProfileDirectory, "saves")] : [];
    public string BackupDirectory(ProfileDescriptor profile) => Path.Combine(DataRoot, GameId, "save-backups");
}
