using System.Text.Json;
using Companion.Launcher.Core;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// The launcher's option rows and how each maps onto <see cref="GameSettings"/>. Only rows whose value differs from what
/// the files say are written, so hand-made values the launcher cannot show survive every other change.
/// </summary>
internal static class GameOptions
{
    public const string RomPath = "rom.path", View = "play.view", ResumeFrom = "play.resume";
    public const string Fullscreen = "display.fullscreen", WindowSize = "display.window_size", WindowScale = "display.window_scale",
        VSync = "display.vsync", Renderer = "display.renderer", Aspect = "display.aspect", EnhancedPixels = "display.enhanced_pixels", Widescreen = "display.widescreen";
    public const string RetroAchievements = "retroachievements.enabled", ShopDiscount = "enhance.shop_discount";
    public const string GameSection = "Game", KeyboardSection = "Keyboard", HotkeySection = "Hotkeys", SlotSection = "Save slots";
    public static readonly string[] LauncherIds = [RomPath, View, ResumeFrom];

    internal sealed record Row(OptionDefinition Option, Func<GameSettings, JsonElement> Read, Action<GameSettings, JsonElement> Write);

    static readonly string[] Sizes = ["Auto", "1280x720", "1600x900", "1920x1080", "2560x1440", "3840x2160"];
    static readonly string[] ButtonLabels = ["Up", "Down", "Left", "Right", "Select", "Start", "A", "B", "X", "Y", "L", "R"];

    /// <summary>Rows for the game's own files. <paramref name="current"/> supplies custom choices already in use.</summary>
    public static IReadOnlyList<Row> Create(GameSettings current)
    {
        var rows = new List<Row>();
        void Switch(string id, string section, string label, bool initial, string help, Func<GameSettings, bool> read, Action<GameSettings, bool> write) =>
            rows.Add(new(new(id, section, label, OptionKind.Boolean, OptionValue.From(initial), help), s => OptionValue.From(read(s)), (s, v) => write(s, v.GetBoolean())));
        void Number(string id, string section, string label, int initial, int minimum, int maximum, string help, Func<GameSettings, int> read, Action<GameSettings, int> write) =>
            rows.Add(new(new(id, section, label, OptionKind.Integer, OptionValue.From(initial), help, minimum, maximum),
                s => OptionValue.From(Math.Clamp(read(s), minimum, maximum)), (s, v) => write(s, v.GetInt32())));
        void Pick(string id, string label, string initial, IReadOnlyList<ChoiceItem> choices, string help, Func<GameSettings, string> read, Action<GameSettings, string> write) =>
            rows.Add(new(new(id, "Display", label, OptionKind.Choice, OptionValue.From(initial), help, Choices: choices),
                s => { var value = read(s); return OptionValue.From(choices.Any(c => c.Value == value) ? value : initial); }, (s, v) => write(s, v.GetString()!)));

        Switch(EnhancedPixels, "Display", "Enhance pixel edges", true, "Smooths pixel edges. Off keeps the original pixels.", s => s.EnhancedPixels, (s, v) => s.EnhancedPixels = v);
        Switch(Widescreen, "Display", "Widescreen (experimental)", false,
            "Expands terrain and actors together in supported scenes. Other scenes keep the centered original view with side bars.",
            s => s.ExperimentalFieldWide, (s, v) => s.ExperimentalFieldWide = s.ExperimentalFieldActors = v);
        Switch(Fullscreen, "Display", "Start in fullscreen", false, "F11, F12 or Alt+Enter also switch it while you play.", s => s.Fullscreen, (s, v) => s.Fullscreen = v);
        var sizes = Sizes.Contains(current.WindowSize) ? Sizes : [.. Sizes, current.WindowSize];
        Pick(WindowSize, "Window size", "Auto", sizes.Select(size => new ChoiceItem(size, size == "Auto" ? "Auto (use Window scale)" : size.Replace("x", " × "))).ToArray(),
            "Fullscreen always uses your display. The picture keeps its pixel shape, with bars where needed.", s => s.WindowSize, (s, v) => s.WindowSize = v);
        Number(WindowScale, "Display", "Window scale", 4, 1, 8, "Used when Window size is Auto.", s => s.WindowScale, (s, v) => s.WindowScale = v);
        ChoiceItem[] shapes = [new("4:3", "Original CRT shape"), new("8:7", "Square pixels"), new("1:1", "Square frame")];
        if (shapes.All(shape => shape.Value != Shape(current.DisplayAspect))) shapes = [.. shapes, new(current.DisplayAspect, "Existing: " + current.DisplayAspect)];
        Pick(Aspect, "Pixel shape", "4:3", shapes,
            "Original CRT shape keeps the game's traditional proportions. Square pixels fits a wide canvas closer to 16:9. Neither adds scenery.", s => Shape(s.DisplayAspect), (s, v) => s.DisplayAspect = v);
        Switch(VSync, "Display", "Synchronize with the display", true, "Prevents tearing.", s => s.VSync, (s, v) => s.VSync = v);
        ChoiceItem[] renderers = [new("opengl", "OpenGL"), new("software", "Software")];
        if (OperatingSystem.IsWindows()) renderers = [new("direct3d11", "Direct3D 11"), .. renderers];
        Pick(Renderer, "Renderer", ProfileService.DefaultRenderer, renderers,
            OperatingSystem.IsWindows() ? "Direct3D 11 with synchronization is the tested Windows default." : "OpenGL is the default. Software works without a graphics driver, but is slower.",
            s => s.Renderer.ToLowerInvariant(), (s, v) => s.Renderer = v);

        Switch("sound.enabled", "Audio", "Sound", true, "The original game's music and effects.", s => s.EnableAudio, (s, v) => s.EnableAudio = v);
        Number("sound.volume", "Audio", "Volume (%)", 70, 0, 100, "", s => s.Volume, (s, v) => s.Volume = v);

        const string more = "Enhancements";
        Number("enhance.xp", more, "Experience rate (%)", 100, 100, 1000, "100% is the original reward; 200% gives twice the experience earned in battle.", s => s.XpMultiplierPercent, (s, v) => s.XpMultiplierPercent = v);
        Number("enhance.gold", more, "Gold rate (%)", 100, 100, 1000, "Changes gold earned in battle. Shop prices and gold you already have stay the same.", s => s.GoldMultiplierPercent, (s, v) => s.GoldMultiplierPercent = v);
        Switch(ShopDiscount, more, "Starting shop discount", true, "Halves the price of seven items in the first two shops. RetroAchievements stays off while this is on.", s => s.StartingShopDiscount, (s, v) => s.StartingShopDiscount = v);
        Number("enhance.encounters", more, "Random encounter rate (%)", 100, 0, 100, "Lower values mean fewer random battles; 0% turns them off. Story battles stay.", s => s.RandomEncounterPercent, (s, v) => s.RandomEncounterPercent = v);
        Number("enhance.movement", more, "Movement boost (%)", 200, 100, 300, "How fast you travel while holding the movement boost button. 200% is twice the normal speed.", s => s.MovementSpeedPercent, (s, v) => s.MovementSpeedPercent = v);
        Switch("enhance.fast_menus", more, "Faster field menus", true, "Shortens menu slides while keeping gameplay timing intact.", s => s.FastMenus, (s, v) => s.FastMenus = v);
        Switch("enhance.battle_info", more, "Battle information", true, "Shows enemy HP bars. In widescreen, a side panel keeps the battle clear.", s => s.BattleInfo, (s, v) => s.BattleInfo = v);
        Switch("enhance.journal", more, "Quest journal", true, "A full-story guide, plus advice for where you are now. Browsing it does not mark quests complete.", s => s.Journal, (s, v) => s.Journal = v);
        Switch("enhance.journal_items", more, "Journal item summary", true, "Shows STARCREST in the journal while someone in the party carries it.", s => s.JournalPossession, (s, v) => s.JournalPossession = v);
        Switch("enhance.map", more, "Current-area map", true, "Shows your position, towns and verified objectives in the current area while you play.", s => s.NavigationMap, (s, v) => s.NavigationMap = v);
        Switch("enhance.map_objective", more, "Show current objective on map", true, "Blinks the marker when its location is verified.", s => s.NavigationMapObjective, (s, v) => s.NavigationMapObjective = v);
        Switch("enhance.sprite_limits", more, "Remove scanline sprite limits", false, "Allows more sprites per scanline, which reduces flicker.", s => s.NoSpriteLimits, (s, v) => s.NoSpriteLimits = v);
        Switch("enhance.menu_frames", more, "Finer menu frames (preview)", false, "Replaces eight menu-border tiles with finer artwork.", s => s.HdMenuFrames, (s, v) => s.HdMenuFrames = v);

        Switch("input.pad", KeyboardSection, "Use a controller too", true, "Off plays with the keyboard only. Buttons and stick deadzone are on the Controller page.", s => s.EnableGamepad, (s, v) => s.EnableGamepad = v);
        var defaults = HotkeyCatalog.CreateGameplayKeys();
        for (var i = 0; i < HotkeyCatalog.GameplayOrder.Length; i++)
        {
            var name = "player1:" + HotkeyCatalog.GameplayOrder[i];
            Key("key." + HotkeyCatalog.GameplayOrder[i], KeyboardSection, ButtonLabels[i], defaults[name], "", false, s => s.GameplayKeys[name], (s, v) => s.GameplayKeys[name] = v);
        }

        Switch("hotkey.turbo_toggle", HotkeySection, "Fast-forward is a toggle", false, "Off: hold the button. On: press once to start and again to stop.", s => s.FastForwardToggle, (s, v) => s.FastForwardToggle = v);
        Switch("hotkey.legacy_gestures", HotkeySection, "Controller menu gestures", true,
            "Select + R opens the checkpoint menu and Select + right-stick click opens rewind. Turn off to use those combinations yourself.", s => s.LegacyControllerGestures, (s, v) => s.LegacyControllerGestures = v);
        foreach (var action in HotkeyCatalog.Actions.Where(a => !a.Id.StartsWith("Controls", StringComparison.Ordinal)))
        {
            var count = action.Slots > 1 ? action.Slots : action.Keyboard.Split(',').Length;
            for (var slot = 0; slot < count; slot++)
            {
                int index = slot;
                var label = action.Slots > 1 ? $"{action.Label} {slot + 1}" : slot == 0 ? action.Label : $"{action.Label} ({slot + 1})";
                Key(HotkeyId(action.Id, count > 1 ? slot : null), action.Slots > 1 ? SlotSection : HotkeySection, label, HotkeyCatalog.GetSlot(action.Keyboard, slot), "", true,
                    s => HotkeyCatalog.GetSlot(s.HotkeyBindings[action.Id].Keyboard, index),
                    (s, v) => s.HotkeyBindings[action.Id] = s.HotkeyBindings[action.Id] with { Keyboard = HotkeyCatalog.SetSlot(s.HotkeyBindings[action.Id].Keyboard, index, count, v) });
            }
        }
        Switch(RetroAchievements, "RetroAchievements", "Use RetroAchievements", true, "On once you are signed in. Turn it off to play without contacting RetroAchievements.", s => s.RetroAchievements, (s, v) => s.RetroAchievements = v);
        return rows.Where(row => HostPlatform.Offers(row.Option)).ToArray();

        void Key(string id, string section, string label, string initial, string help, bool chords, Func<GameSettings, string> read, Action<GameSettings, string> write) =>
            rows.Add(new(OptionDefinition.KeyBinding(id, section, label, initial, help, chords),
                s => OptionValue.From(KeyNames.Normalize(read(s), chords) ?? KeyNames.None), (s, v) => write(s, KeyNames.Normalize(v.GetString(), chords) ?? KeyNames.None)));
    }

    /// <summary>The launcher's own choices, kept in its settings.json.</summary>
    public static IReadOnlyList<OptionDefinition> LauncherRows(string rom, bool previews)
    {
        List<ChoiceItem> views = [new("settings", "With my settings"), new("original", "Original View")];
        if (previews) views.AddRange([new("widescreen-preview", "Likado widescreen preview"), new("menu-preview", "Menu-frame preview")]);
        List<OptionDefinition> rows =
        [
            OptionDefinition.FilePath(RomPath, GameSection, "Your ROM", rom, PathPicker.File("SNES ROMs", "sfc", "smc"),
                "Your own clean, unheadered Secret of the Stars (USA) ROM, 1,572,864 bytes. It is checked and read, never changed."),
            new(View, GameSection, "Play starts", OptionKind.Choice, OptionValue.From("settings"),
                "Original View turns every enhancement off for the launch, and leaves your settings as they are.", Choices: views),
            new(ResumeFrom, GameSection, "Resume quick save uses", OptionKind.Choice, OptionValue.From("newest"),
                "The checkpoint the Resume button continues from. It plays a copy; the checkpoint itself stays as it is.",
                Choices: [new("newest", "The newest checkpoint"), .. Enumerable.Range(0, 20).Select(slot => new ChoiceItem($"save{slot}.sav", "Slot " + (slot + 1)))]),
        ];
        return rows;
    }

    public static string HotkeyId(string action, int? slot) => "hotkey." + action.ToLowerInvariant() + (slot is { } value ? "." + (value + 1) : "");

    /// <summary>A comma, semicolon, hash or equals sign would end the value in the game's settings file.</summary>
    public static string? KeyProblem(OptionDefinition option, string? value) =>
        option.Kind == OptionKind.Key && KeyNames.Normalize(value) is { } key && (key[^1] is ',' or ';' or '#' or '=')
            ? $"{option.Label}: the game cannot use that key. Choose another one." : null;

    static string Shape(string value) => value.ToLowerInvariant() switch
    {
        "4:3" or "crt" or "0" => "4:3",
        "8:7" or "squarepixels" or "1" => "8:7",
        "1:1" or "squareframe" or "2" => "1:1",
        _ => value
    };
}
