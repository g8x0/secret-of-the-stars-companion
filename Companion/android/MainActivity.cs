using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Runtime;
using Android.Views;
using Avalonia;
using Avalonia.Android;
using Companion.Launcher.Android;
using Companion.Launcher.Avalonia;
using Companion.Launcher.Core;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// The Companion on Android. The game's settings and saves stay in the app's external folder, where the first previews put
/// them; the ROM copy and the built game are in its private folder.
/// </summary>
[Activity(Label = "Secret of the Stars", MainLauncher = true, Exported = true, Theme = "@style/CompanionTheme", LaunchMode = Android.Content.PM.LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.UiMode | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.Density)]
public sealed class MainActivity : AvaloniaMainActivity
{
    GameLauncher? launches;
    AndroidControllers? controllers;

    protected override void OnCreate(Android.OS.Bundle? state)
    {
        var game = GetExternalFilesDir(null)?.AbsolutePath;
        launches = new GameLauncher(this);
        controllers ??= new AndroidControllers(this);
        PhoneGame.Host = new PhoneBuild(this, () => launches.Playing);
        CompanionApp.AdapterFactory = () =>
        {
            if (game is null) throw new IOException("Android's storage for this app is not available.");
            WriteFirstSettings(game);
            return new GameAdapter(Path.Combine(FilesDir!.AbsolutePath, "companion"), game);
        };
        CompanionApp.LaunchServiceFactory = () => launches;
        CompanionApp.ControllerBackendFactory = () => controllers.Backend;
        CompanionApp.SoundOutputFactory = () => new AndroidUiSoundOutput();
        base.OnCreate(state);
    }

    static void WriteFirstSettings(string folder)
    {
        void Default(string name, string text) { var path = Path.Combine(folder, name); if (!File.Exists(path)) File.WriteAllText(path, text); }
        Default("config.ini", "[Graphics]\nRenderer=opengles2\nFullscreen=0\nVSync=1\nNewRenderer=1\nWidescreen=0\n[Sound]\nEnableAudio=1\nAudioFreq=32040\n[General]\nAutosave=0\nSkipLauncher=1\n");
        Default("foundation.ini", "EnhancedPixels=1\nExperimentalFieldWide=1\nExperimentalFieldActors=1\nJournal=1\nNavigationMap=1\nMovementSpeedPercent=200\n");
    }

    public override bool DispatchKeyEvent(KeyEvent? e) => controllers?.Handle(e) == true || base.DispatchKeyEvent(e);
    public override bool DispatchGenericMotionEvent(MotionEvent? e) => controllers?.Handle(e) == true || base.DispatchGenericMotionEvent(e);
    protected override void OnDestroy() { if (IsFinishing) { controllers?.Dispose(); controllers = null; } base.OnDestroy(); }
    protected override void OnActivityResult(int code, Result result, Intent? data)
    {
        if (launches?.Returned(code) != true) base.OnActivityResult(code, result, data);
    }
}

/// <summary>Builds and checks the game through java/PhoneSetup.java.</summary>
sealed class PhoneBuild(Activity owner, Func<bool> playing) : IPhoneGame
{
    const string Bridge = "org/secretstars/companion/PhoneSetup";
    readonly string folder = owner.NoBackupFilesDir!.AbsolutePath;

    public string Version { get; } = ReadVersion(owner);
    public string RomPath => Path.Combine(folder, "game.sfc");
    public bool Running => playing();
    public string Stamp
    {
        get
        {
            var seal = new FileInfo(Path.Combine(folder, "native-game", "module.ready"));
            return seal.Exists ? seal.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
        }
    }

    static string ReadVersion(Activity owner)
    {
        using var reader = new StreamReader(owner.Assets!.Open("game-version.txt"));
        return reader.ReadToEnd().Trim();
    }

    public string? Problem() => Call("problem", "(Landroid/content/Context;)Ljava/lang/String;", new JValue(owner.ApplicationContext!));

    public void ImportRom(string path)
    {
        using var source = new Java.Lang.String(path);
        using var target = new Java.Lang.String(RomPath);
        if (Call("importRom", "(Ljava/lang/String;Ljava/lang/String;)Ljava/lang/String;", new JValue(source), new JValue(target)) is { } problem)
            throw new InvalidOperationException(problem);
    }

    public async Task BuildAsync(IProgress<(string Step, int Done, int Total)> progress, CancellationToken cancellationToken)
    {
        owner.RunOnUiThread(() => owner.Window?.AddFlags(WindowManagerFlags.KeepScreenOn));
        try
        {
            var build = Task.Run(() =>
            {
                using var rom = new Java.Lang.String(RomPath);
                return Call("build", "(Landroid/content/Context;Ljava/lang/String;)Ljava/lang/String;", new JValue(owner.ApplicationContext!), new JValue(rom));
            }, CancellationToken.None);
            var shown = "";
            using var stop = cancellationToken.Register(() => Call("cancel", "()V"));
            while (await Task.WhenAny(build, Task.Delay(500, CancellationToken.None)).ConfigureAwait(false) != build)
            {
                var step = Call("progress", "()Ljava/lang/String;") ?? "";
                if (step == shown) continue;
                shown = step;
                var parts = step.Split('/', 3);
                if (parts.Length == 3 && int.TryParse(parts[0], out var done) && int.TryParse(parts[1], out var total)) progress.Report((parts[2], done, total));
            }
            var problem = await build.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (problem is not null) throw new InvalidOperationException(problem);
        }
        finally { owner.RunOnUiThread(() => owner.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn)); }
    }

    static string? Call(string method, string signature, params JValue[] arguments)
    {
        var type = JNIEnv.FindClass(Bridge);
        try
        {
            var id = JNIEnv.GetStaticMethodID(type, method, signature);
            if (signature.EndsWith('V')) { JNIEnv.CallStaticVoidMethod(type, id, arguments); return null; }
            return JNIEnv.GetString(JNIEnv.CallStaticObjectMethod(type, id, arguments), JniHandleOwnership.TransferLocalRef);
        }
        finally { JNIEnv.DeleteGlobalRef(type); }
    }
}

/// <summary>Starts java/GameActivity.java, which is not a .NET type, with the adapter's command line.</summary>
sealed class GameLauncher(Activity owner) : IGameLaunchService
{
    const int RequestCode = 17495;
    TaskCompletionSource? pending;
    public bool Playing => pending is not null;

    public Task RunAsync(LaunchPlan plan, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (pending is not null) throw new InvalidOperationException("The game is already running.");
        if (plan.Executable != HostPlatform.PackageRoute) throw new InvalidOperationException("This launch plan is not for the game in this app.");
        var intent = new Intent();
        intent.SetClassName(owner, "org.secretstars.companion.GameActivity");
        intent.PutExtra("companion.arguments", plan.Arguments.ToArray());
        var run = pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try { owner.StartActivityForResult(intent, RequestCode); }
        catch { pending = null; throw; }
        return run.Task;
    }

    public bool Returned(int code)
    {
        if (code != RequestCode) return false;
        var run = pending; pending = null;
        run?.TrySetResult();
        return true;
    }
}

[Application]
public sealed class CompanionAndroidApp(nint reference, JniHandleOwnership ownership) : AvaloniaAndroidApplication<CompanionApp>(reference, ownership)
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) => base.CustomizeAppBuilder(builder).WithInterFont();
}
