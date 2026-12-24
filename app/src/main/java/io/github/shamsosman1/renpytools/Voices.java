package io.github.shamsosman1.renpytools;

import java.io.BufferedInputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Files;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.util.Map;
import java.util.function.IntConsumer;
import java.util.zip.ZipEntry;
import java.util.zip.ZipInputStream;

/** The voices that games can speak with. The model is downloaded once, for all games. Not for the UI thread. */
final class Voices {

    static final int MB = 137;
    private static final String PACK = "https://github.com/" + Web.REPO + "/releases/download/voices-1/voices-1.zip";
    private static final String SHA256 = "c8d188b6262312a2c5609e3d7e0a8cabbb3a06064dfa0e18ec1a5afe0d2dffa8";
    private static final String SCRIPT = "zz_voices.rpy";

    /** The model as it was downloaded, until {@link VoiceProvider} has prepared it. */
    static File folder() {
        return new File(App.context.getFilesDir(), "voices-1");
    }

    /**
     * The model prepared for this phone's processor by this version of the engine. Never moves to
     * another phone with a backup, because it may not work there.
     */
    static File prepared() {
        return new File(App.context.getNoBackupFilesDir(), "voices-1-engine-2.0.4");
    }

    static boolean here() {
        return prepared().isDirectory() || folder().isDirectory();
    }

    /** Downloads and unpacks in one go, so the phone never needs room for both. */
    static void download(IntConsumer percent) throws Exception {
        File part = new File(App.context.getFilesDir(), "voices.part");
        delete(part);
        if (!part.mkdir()) throw new IOException("Cannot create " + part);
        MessageDigest sum = MessageDigest.getInstance("SHA-256");
        long[] got = {0};
        try (InputStream in = new DigestInputStream(new BufferedInputStream(Web.open(PACK), 1 << 16), sum) {
            @Override
            public int read(byte[] data, int from, int length) throws IOException {
                int n = super.read(data, from, length);
                if (n > 0 && (got[0] + n) >> 20 != got[0] >> 20) percent.accept((int) Math.min(100, ((got[0] + n) >> 20) * 100 / MB));
                got[0] += Math.max(0, n);
                return n;
            }
        }) {
            ZipInputStream zip = new ZipInputStream(in);
            for (ZipEntry entry; (entry = zip.getNextEntry()) != null; ) {
                if (!entry.getName().matches("[A-Za-z0-9_-]+\\.[a-z]+")) throw new IOException("The download is damaged.");
                Files.copy(zip, new File(part, entry.getName()).toPath());
            }
            byte[] rest = new byte[1 << 16];
            while (in.read(rest) > 0) ;
            if (!App.hex(sum.digest()).equals(SHA256)) throw new IOException("The download is damaged. Try again.");
            if (!part.renameTo(folder())) throw new IOException("Cannot name " + folder());
        } finally {
            delete(part);
        }
    }

    static void delete() {
        delete(folder());
        for (File old : App.context.getNoBackupFilesDir().listFiles()) if (old.getName().startsWith("voices")) delete(old);
    }

    static void delete(File folder) {
        File[] files = folder.listFiles();
        if (files != null) for (File file : files) file.delete();
        folder.delete();
    }

    // In a game ------------------------------------------------------------------------

    static boolean on(Game game) {
        return !game.kept("voices").isEmpty();
    }

    /** True when this app brings a newer script than the game has. */
    static boolean outdated(Game game) throws Exception {
        return on(game) && !App.sha256(App.asset(SCRIPT)).equals(game.kept("voices"));
    }

    /** Also brings an older script up to date. */
    static void turnOn(Game game) throws Exception {
        Map<String, long[]> files = GameFiles.list(game, "game");
        if (files != null && (files.containsKey(SCRIPT) || files.containsKey(SCRIPT + "c"))) {
            throw new Exception(game.name + " already has the voices as a mod of its own. Delete " + SCRIPT + " and " + SCRIPT + "c from its game folder first.");
        }
        byte[] script = App.asset(SCRIPT);
        Editors.put(game, SCRIPT, script);
        game.keep("voices", App.sha256(script));
    }

    static void turnOff(Game game) throws Exception {
        Editors.remove(game, SCRIPT);
        game.keep("voices", null);
    }
}
