using System.Diagnostics;
using SecretOfTheStars.Companion.Core;

namespace SecretOfTheStars.Companion;

/// <summary>
/// RetroAchievements sign-in and progress. A game built from this source
/// earns the official set itself with rcheevos; this page only signs in,
/// writes retroachievements.token beside the game in the selected profile,
/// carries the on/off option and shows progress. The password is sent once
/// over HTTPS and never stored.
/// </summary>
public sealed partial class MainForm
{
    const int RaGameId = 1250;
    const string RaClientName = "SecretOfTheStarsCompanion";
    static readonly Uri RaGamePage = new("https://retroachievements.org/game/1250");

    readonly Label raAccount = Theme.Text("Not signed in", 12, Theme.Accent, FontStyle.Bold);
    readonly Label raProgress = Theme.Text("", 11, Theme.Ink);
    readonly TextBox raUser = new() { Width = 300, AccessibleName = "RetroAchievements user name", BackColor = Theme.Rail, ForeColor = Theme.Ink, Font = Theme.Body(11), BorderStyle = BorderStyle.FixedSingle };
    readonly TextBox raPassword = new() { Width = 300, UseSystemPasswordChar = true, AccessibleName = "RetroAchievements password", BackColor = Theme.Rail, ForeColor = Theme.Ink, Font = Theme.Body(11), BorderStyle = BorderStyle.FixedSingle };
    readonly CompanionButton raSignIn = Theme.Button("Sign in", true, 150);
    readonly CompanionButton raSignOut = Theme.Button("Sign out", false, 150);
    readonly CompanionButton raRefresh = Theme.Button("Refresh progress", false, 190);
    readonly TextBox raList = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 230, Dock = DockStyle.Top,
        BackColor = Theme.Rail, ForeColor = Theme.Muted, Font = Theme.Body(10), AccessibleName = "RetroAchievements progress" };
    bool raBusy;
    string raShownFor = "";

    TokenFileStore RaStore() => new(Path.Combine(snapshot?.ProfileDirectory ?? profile, "retroachievements.token"));
    static RetroAchievementsClient RaClient() => new(RaClientName, Application.ProductVersion.Split('+')[0]);

    void BuildRetroAchievements()
    {
        var page = Page("achievements", "RetroAchievements", "Earn the official Tecmo Secret of the Stars achievements on RetroAchievements while you play.");
        page.Add(raAccount, 6); page.Add(raProgress, 14);
        Section(page, "Account", "Sign in with your retroachievements.org user name and password. Only a sign-in token is kept, beside the game in this profile; your password is never stored.");
        page.Add(Theme.Text("User name", 10, Theme.Muted), 3); page.Add(raUser, 8);
        page.Add(Theme.Text("Password", 10, Theme.Muted), 3); page.Add(raPassword, 10);
        var create = Theme.Button("Create an account", false, 190);
        page.Add(Theme.Row(raSignIn, raSignOut, create), 18);
        AddFeature(page, "Use RetroAchievements", "On by default once you are signed in. Turn it off to play without contacting RetroAchievements.", s => s.RetroAchievements, (s, v) => s.RetroAchievements = v);
        Section(page, "What to expect",
            "Casual mode only: RetroAchievements does not accept Hardcore from PC ports with save states, rewind and enhancements. " +
            "Unlocks are earned in the game and appear on screen. It turns itself off for the session, and says why, when the XP or gold multiplier is not 1x, " +
            "the random encounter rate is not 100% or the starting shop discount is on. Widescreen, enhanced pixels, faster menus, the journal, the map and fast-forward keep it on. " +
            "Loading a save or rewinding restarts any achievement that was partway through. An internet connection is needed while you play.");
        page.Add(raRefresh, 10); page.Add(raList, 12);
        var open = Theme.Button("Open the set on retroachievements.org", false, 330); page.Add(open, 18);

        raPassword.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; raSignIn.PerformClick(); } };
        raSignIn.Click += async (_, _) => await RaSignInAsync();
        raSignOut.Click += (_, _) =>
        {
            try { RaStore().Clear(); raPassword.Clear(); raShownFor = ""; RefreshRetroAchievements(); SetStatus("Signed out", "The sign-in token was deleted from this profile."); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("Sign out failed", ex.Message, true); }
        };
        raRefresh.Click += async (_, _) => { raShownFor = ""; await RaShowProgressAsync(); };
        create.Click += (_, _) => OpenLink(RetroAchievementsClient.SignUpPage);
        open.Click += (_, _) => OpenLink(RaGamePage);
    }

    static void OpenLink(Uri uri)
    {
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>Called when the page is shown and once a second while it is visible: cheap, file only.</summary>
    void RefreshRetroAchievements()
    {
        RaCredentials? account = null;
        try { account = RaStore().Load(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { raAccount.Text = "Sign-in file unreadable"; raProgress.Text = ex.Message; }
        raAccount.Text = account is null ? "Not signed in" : "Signed in as " + account.User;
        if (account is null) { raProgress.Text = "Sign in below to earn achievements while you play."; raList.Clear(); raShownFor = ""; }
        raSignOut.Enabled = account is not null && !raBusy;
        raSignIn.Enabled = !raBusy;
        raRefresh.Enabled = account is not null && !raBusy;
        if (account is not null && raShownFor != account.User + "|" + RaStore().FilePath) _ = RaShowProgressAsync();
    }

    async Task RaSignInAsync()
    {
        if (raBusy) return;
        var user = raUser.Text.Trim(); var password = raPassword.Text;
        raPassword.Clear();
        raBusy = true; RefreshRetroAchievements(); SetStatus("Signing in", "Contacting retroachievements.org.");
        try
        {
            using var client = RaClient();
            var account = await client.LoginAsync(user, password);
            RaStore().Save(new RaCredentials(account.User, account.Token));
            raShownFor = "";
            SetStatus("Signed in", $"Signed in as {account.User}. The game uses this the next time it starts.");
        }
        catch (RetroAchievementsException ex) { SetStatus("Sign in failed", ex.Message, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { SetStatus("Sign in could not be saved", ex.Message, true); }
        finally { raBusy = false; if (!IsDisposed) RefreshRetroAchievements(); }
    }

    async Task RaShowProgressAsync()
    {
        RaCredentials? account;
        try { account = RaStore().Load(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { return; }
        if (account is null || raBusy) return;
        var key = account.User + "|" + RaStore().FilePath;
        raShownFor = key; raBusy = true; raProgress.Text = "Loading your progress...";
        try
        {
            using var client = RaClient();
            var progress = await client.FetchProgressAsync(account, RaGameId);
            if (IsDisposed || raShownFor != key) return;
            var official = progress.Official.ToList();
            raProgress.Text = $"{progress.Earned} of {official.Count} unlocked · {progress.PointsEarned} of {progress.PointsTotal} points";
            raList.Text = string.Join(Environment.NewLine, official.OrderBy(a => !(a.Unlocked || a.UnlockedHardcore)).ThenBy(a => a.Id)
                .Select(a => $"{(a.Unlocked || a.UnlockedHardcore ? "[x]" : "[ ]")} {a.Title} ({a.Points}) - {a.Description}"));
        }
        catch (RetroAchievementsException ex)
        {
            if (!IsDisposed) raProgress.Text = ex.IsCredentialError ? "Your sign-in has expired. Sign in again." : ex.Message;
            raShownFor = key;   /* no automatic retry loop: Refresh progress asks again */
        }
        finally { raBusy = false; if (!IsDisposed) { raSignOut.Enabled = true; raRefresh.Enabled = true; raSignIn.Enabled = true; } }
    }
}
