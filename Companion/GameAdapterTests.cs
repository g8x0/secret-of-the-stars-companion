using System.Security.Cryptography;
using System.Text.Json;
using Companion.Launcher.Core;
using Companion.Launcher.Input;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>The launcher side of the self-test, on a disposable copy of a profile.</summary>
internal static class GameAdapterTests
{
    public static void Run(string root, string profile, Action<bool, string> check)
    {
        Dictionary<string, string> Files() => new[] { "config.ini", "foundation.ini", "keybinds.ini" }.Where(name => File.Exists(Path.Combine(profile, name)))
            .ToDictionary(name => name, name => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(profile, name)))));
        bool Same(Dictionary<string, string> before) => before.OrderBy(pair => pair.Key).SequenceEqual(Files().OrderBy(pair => pair.Key));
        GameSettings Settings() => ProfileService.Load(root, profile).Settings;

        var data = Path.Combine(Path.GetDirectoryName(profile)!, "launcher");
        var controllers = Path.Combine(data, GameAdapter.GameId, "controllers.json");
        check(!File.Exists(controllers), "Launcher tests start without saved controller choices.");
        var untouched = Files();
        var adapter = new GameAdapter(root, profile, data);
        var controller = new LauncherController(adapter);
        check(controller.GetReadiness().Ready, "The launcher is ready with an existing profile.");
        check(Same(untouched), "Opening the launcher changes no settings file.");
        check(adapter.Definition.Options.All(option => OptionValidation.ValidateValue(option, controller.Snapshot.Values[option.Id]) is null), "Every shown value is valid.");

        // Every row in turn: change it, read it back, undo it. Each must reach the files, change nothing else shown, and come back.
        var rows = adapter.Definition.Options.Where(option => !GameOptions.LauncherIds.Contains(option.Id)).ToArray();
        var original = controller.Snapshot.Values.ToDictionary(pair => pair.Key, pair => pair.Value.GetRawText());
        string[] free = ["F13", "F14"];
        foreach (var option in rows)
        {
            var now = controller.Snapshot.Values[option.Id];
            var next = option.Kind switch
            {
                OptionKind.Boolean => OptionValue.From(!now.GetBoolean()),
                OptionKind.Integer => OptionValue.From(now.GetInt32() == option.Maximum ? option.Minimum!.Value : now.GetInt32() + 1),
                OptionKind.Choice => OptionValue.From(option.Choices!.First(choice => choice.Value != now.GetString()).Value),
                _ => OptionValue.From(free.First(key => key != now.GetString())),
            };
            controller.Commit(option.Id, next);
            var read = new LauncherController(new GameAdapter(root, profile, data)).Snapshot.Values;
            if (read[option.Id].GetRawText() != next.GetRawText() || original.Any(pair => pair.Key != option.Id && read[pair.Key].GetRawText() != pair.Value))
                throw new InvalidOperationException("Setting did not save on its own: " + option.Id);
            controller.Undo();
            if (original.Any(pair => controller.Snapshot.Values[pair.Key].GetRawText() != pair.Value)) throw new InvalidOperationException("Setting did not undo: " + option.Id);
        }
        check(true, $"All {rows.Length} settings save alone, reload and undo.");

        foreach (var preset in adapter.Presets) { controller.CommitPreset(preset.Id); check(controller.MatchingPreset()?.Id == preset.Id, "Presentation choice saves: " + preset.Title); }
        check(Settings() is { ExperimentalFieldWide: true, ExperimentalFieldActors: true }, "Widescreen turns terrain and actors on together.");

        // Values made by hand that the launcher cannot show survive another change.
        var config = Path.Combine(profile, "config.ini");
        var document = new Core.IniDocument(File.ReadAllBytes(config));
        document.Set("KeyMap", "Turbo", "Tab,F15"); document.Set("Graphics", "WindowSize", "1000x700"); document.Set("GamepadMap", "Turbo", "Back+L1+R1");
        File.WriteAllBytes(config, document.ToBytes());
        adapter = new GameAdapter(root, profile, data); controller = new LauncherController(adapter);
        check(controller.Snapshot.Values[GameOptions.WindowSize].GetString() == "1000x700", "A custom window size is offered as it is.");
        controller.Commit("sound.volume", OptionValue.From(33));
        controller.Commit(GameOptions.HotkeyId("Turbo", null), OptionValue.From("F16"));
        var kept = Settings();
        check(kept is { Volume: 33, WindowSize: "1000x700" } && kept.HotkeyBindings["Turbo"] is { Keyboard: "F16,F15", Controller: "Back+L1+R1" }, "Hand-made values survive unrelated changes.");
        bool Refused(Action action) { var before = Files(); try { action(); } catch (Exception error) when (error is InvalidOperationException or IOException) { return Same(before); } return false; }
        check(Refused(() => controller.Commit("key.a", OptionValue.From(";"))), "A key the settings file cannot hold is refused.");
        check(Refused(() => controller.Commit("key.a", controller.Snapshot.Values["key.b"])), "One key for two buttons is refused.");
        var wrong = Path.Combine(Path.GetDirectoryName(profile)!, "wrong.sfc"); File.WriteAllBytes(wrong, [1, 2, 3]);
        check(Refused(() => controller.Commit(GameOptions.RomPath, OptionValue.From(wrong))) && controller.Snapshot.Values[GameOptions.RomPath].GetString() != wrong, "A wrong ROM is refused.");

        // Controller page: imports what the game does now, and writes only what changed.
        using (var session = new ControllerSession(adapter, GameAdapter.Original, null))
        {
            var pads = Settings().HotkeyBindings;
            check(SnesRecompGamepadMap.Write(session.Draft.DefaultProfile, SnesRecompGamepadMap.SnesActionIds()).Replace(" ", "") == pads["Controls"].Controller.Replace(" ", "").Replace("Lb", "L1").Replace("Rb", "R1"), "The Controller page starts from the game's own buttons.");
            var before = Files();
            session.Mode = ControllerMode.Remap;
            session.Assign("snes.a", new(PhysicalControl.RightTrigger), 0, ConflictPolicy.Swap);
            session.Assign(GameOptions.HotkeyId("Save", 0), new(PhysicalControl.DpadUp, PhysicalControl.Back), 0, ConflictPolicy.Swap);
            session.Apply();
            var after = Settings();
            check(HotkeyCatalog.GetSlot(after.HotkeyBindings["Controls"].Controller, 6) == "R2" && HotkeyCatalog.GetSlot(after.HotkeyBindings["Save"].Controller, 0) == "Back+DpadUp", "Controller changes reach the game's files.");
            check(after.HotkeyBindings["Turbo"].Controller == "Back+L1+R1" && after.Volume == 33 && after.Deadzone == kept.Deadzone, "Controller changes leave everything else alone.");
            check(before["foundation.ini"] == Files()["foundation.ini"] && before["keybinds.ini"] == Files()["keybinds.ini"], "Controller changes touch only config.ini.");
        }
        document = new Core.IniDocument(File.ReadAllBytes(config));
        document.Set("GamepadMap", "Controls", "DpadUp,DpadDown,DpadLeft,DpadRight,Back,Start,B,A,Y,X,L1,R1"); document.Set("GamepadMap", "Turbo", "R2");
        File.WriteAllBytes(config, document.ToBytes());
        using (var session = new ControllerSession(new GameAdapter(root, profile, data), GameAdapter.Original, null))
            check(session.Draft.DefaultProfile.BindingsFor("snes.a").Single().Control == PhysicalControl.East, "The launcher follows buttons changed outside it.");

        // Every game update makes a new profile folder: a save backup from the one before must still restore.
        var earlier = Path.Combine(data, "earlier-profile", "saves"); Directory.CreateDirectory(earlier); File.WriteAllBytes(Path.Combine(earlier, "before-update.srm"), [1, 2, 3]);
        var backup = SaveBackups.Create([earlier], Path.Combine(data, "update-backups"), automatic: false)!;
        var restored = Path.Combine(adapter.SaveSources(GameAdapter.Original).Single(), "before-update.srm");
        try { SaveBackups.Restore(backup, adapter.SaveSources(GameAdapter.Original), Path.Combine(data, "update-backups")); } catch (InvalidDataException) { }
        check(File.Exists(restored) && File.ReadAllBytes(restored).SequenceEqual(new byte[] { 1, 2, 3 }), "A save backup from before a game update restores into the current profile.");
        File.Delete(restored);

        // Launch plans run this program's own game runner, never a shell.
        var values = new Dictionary<string, JsonElement>(controller.Snapshot.Values);
        var plan = adapter.BuildLaunchPlan(GameAdapter.Original, values, false);
        check(plan.Executable == Environment.ProcessPath && plan.Arguments.SequenceEqual([HostPlatform.RunGameFlag, "Play", "--root", root, "--profile", profile]), "Play uses the selected profile.");
        values[GameOptions.View] = OptionValue.From("original");
        check(adapter.BuildLaunchPlan(GameAdapter.Original, values, false).Arguments[1] == "OriginalView", "Original View can be chosen.");
        var newest = ProfileService.Load(root, profile).Saves[0];
        check(adapter.BuildLaunchPlan(GameAdapter.Original, values, true).Arguments is [_, "Resume", .., "--save", var save] && save == newest.Path, "Resume uses the newest checkpoint.");
        values[GameOptions.ResumeFrom] = OptionValue.From("save19.sav");
        check(Refused(() => adapter.BuildLaunchPlan(GameAdapter.Original, values, true)), "An empty checkpoint slot is refused.");
        check(adapter.BlockedReason(GameAdapter.Original, new Dictionary<string, JsonElement> { ["enhance.xp"] = OptionValue.From(200) }) is not null &&
            adapter.BlockedReason(GameAdapter.Original, new Dictionary<string, JsonElement> { ["enhance.xp"] = OptionValue.From(100) }) is null, "Achievements say when a reward rate turns them off.");

        PhoneApp(Path.Combine(Path.GetDirectoryName(profile)!, "phone"), File.Exists(Path.Combine(root, "local", "inputs", "clean-usa.sfc")) ? Path.Combine(root, "local", "inputs", "clean-usa.sfc") : null, check);

        // A fresh installation: nothing to show but the ROM choice, and no files made.
        var fresh = Path.Combine(Path.GetDirectoryName(profile)!, "fresh"); Directory.CreateDirectory(fresh);
        var first = new LauncherController(new GameAdapter(fresh));
        check(first.GetReadiness() is { Ready: false, Choose: [GameOptions.RomPath] } && !((IRecompLauncherGame)first.Adapter).IsPrepared(), "A fresh installation asks for the ROM.");
        try { first.Commit("sound.volume", OptionValue.From(10)); check(false, "Settings before setup are refused."); }
        catch (InvalidOperationException error) when (error.Message.Contains("Game setup")) { check(!Directory.EnumerateFiles(fresh, "*", SearchOption.AllDirectories).Any(), "Settings before setup are refused, with no files made."); }
    }

    /// <summary>The Android side of the adapter, with a stand-in for the module the phone builds.</summary>
    static void PhoneApp(string folder, string? rom, Action<bool, string> check)
    {
        if (rom is null) return;
        var game = Path.Combine(folder, "external"); var app = Path.Combine(folder, "internal");
        Directory.CreateDirectory(Path.Combine(game, "saves")); Directory.CreateDirectory(app);
        // The files the first Android previews wrote, with a setting made there and a checkpoint.
        File.WriteAllText(Path.Combine(game, "config.ini"), "[Graphics]\nRenderer=opengles2\nFullscreen=0\nVSync=1\nNewRenderer=1\nWidescreen=0\n[Sound]\nEnableAudio=1\nAudioFreq=32040\n[General]\nAutosave=0\nSkipLauncher=1\n");
        File.WriteAllText(Path.Combine(game, "foundation.ini"), "EnhancedPixels=1\nExperimentalFieldWide=1\nExperimentalFieldActors=1\nJournal=1\nNavigationMap=1\nMovementSpeedPercent=200\nXpMultiplierPercent=300\n");
        File.WriteAllBytes(Path.Combine(game, "saves", "save0.sav"), [1, 2, 3]);
        var phone = new FakePhone(Path.Combine(app, "game.sfc"));
        PhoneGame.Host = phone;
        try
        {
            LauncherController Open() => new(new GameAdapter(app, game));
            var controller = Open();
            check(controller.GetReadiness() is { Ready: false, Choose: [GameOptions.RomPath] }, "Phone: the ROM is asked for first.");
            check(controller.Snapshot.Values["enhance.xp"].GetInt32() == 300, "Phone: settings from the earlier app are kept.");
            controller.Commit(GameOptions.RomPath, OptionValue.From(rom));
            check(File.Exists(phone.RomPath) && Open().Snapshot.Values[GameOptions.RomPath].GetString() == phone.RomPath, "Phone: the ROM is copied into the app.");
            check(Open().GetReadiness() is { Ready: false } waiting && waiting.Summary == phone.Problem(), "Phone: setup is asked for next.");
            controller = Open();
            controller.Adapter.SetupAsync(GameAdapter.Original, null, CancellationToken.None).GetAwaiter().GetResult();
            check(controller.GetReadiness().Ready, "Phone: ready after setup.");
            controller.Commit("enhance.gold", OptionValue.From(250)); controller.Commit("sound.volume", OptionValue.From(40));
            var config = File.ReadAllText(Path.Combine(game, "config.ini")); var foundation = File.ReadAllText(Path.Combine(game, "foundation.ini"));
            check(foundation.Contains("GoldMultiplierPercent=250") && foundation.Contains("XpMultiplierPercent=300") && config.Contains("Volume=40") && config.Contains("Renderer=opengles2"), "Phone: settings reach the game's files and keep its renderer.");
            var plan = controller.BuildLaunchPlan(false);
            check(plan.Executable == HostPlatform.PackageRoute && plan.WorkingDirectory == game && plan.Arguments.SequenceEqual(["--no-launcher", "--rom", phone.RomPath]), "Phone: Play starts the app's own game screen.");
            var resume = controller.BuildLaunchPlan(true).Arguments;
            check(resume is [.., "--resume-state", var state] && File.ReadAllBytes(state).SequenceEqual(new byte[] { 1, 2, 3 }), "Phone: Resume hands over a copy of the checkpoint.");
        }
        finally { PhoneGame.Host = null; }
    }

    sealed class FakePhone(string rom) : IPhoneGame
    {
        bool built;
        public string Version => "0.5.14";
        public string RomPath => rom;
        public bool Running => false;
        public string Stamp => built ? "1" : "0";
        public string? Problem() => built ? null : "Run setup.";
        public void ImportRom(string path) => File.Copy(path, rom, true);
        public Task BuildAsync(IProgress<(string Step, int Done, int Total)> progress, CancellationToken cancellationToken) { built = true; progress.Report(("Compiling", 1, 2)); return Task.CompletedTask; }
    }
}
