package org.secretstars.companion;

import android.content.Context;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.Paths;

/** What the launcher (MainActivity.cs) calls. Each method returns null for success or the reason to show the player. */
public final class PhoneSetup {
    private static volatile String progress = "";

    private PhoneSetup() {}

    /** Why the built game cannot start. */
    public static String problem(Context app) {
        try {
            LocalGameModule.verify(app.getNoBackupFilesDir().toPath());
            return null;
        } catch (IOException | RuntimeException e) {
            return reason(e);
        }
    }

    public static String importRom(String source, String destination) {
        try {
            Path target = Paths.get(destination);
            Files.createDirectories(target.getParent());
            try (InputStream in = Files.newInputStream(Paths.get(source))) {
                RomImport.save(in, target);
            }
            return null;
        } catch (IOException | RuntimeException e) {
            return reason(e);
        }
    }

    /** Builds the game unless it is already built. Blocks until it is done; progress() can be read meanwhile. */
    public static String build(Context app, String rom) {
        progress = "";
        try {
            Path file = Paths.get(rom);
            RomImport.verify(file);
            DeviceSetup.prepare(app, file, (text, completed, total) -> progress = completed + "/" + total + "/" + text);
            return null;
        } catch (IOException | RuntimeException e) {
            return reason(e);
        }
    }

    /** The current step as done/total/text, or empty. */
    public static String progress() {
        return progress;
    }

    public static void cancel() {
        DeviceSetup.cancel();
    }

    private static String reason(Exception e) {
        return e.getMessage() != null ? e.getMessage() : "Setup stopped. Try again.";
    }
}
