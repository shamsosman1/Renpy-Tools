package io.github.shamsosman1.renpytools;

import android.content.ComponentName;
import android.content.Context;
import android.content.ServiceConnection;
import android.content.pm.PackageManager;
import android.os.IBinder;
import android.os.SystemClock;

import java.io.ByteArrayOutputStream;
import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.Map;

import rikka.shizuku.Shizuku;

/** Reads and writes the files of games through Shizuku. Not for the UI thread. */
final class GameFiles {

    enum State { MISSING, STOPPED, NOT_ALLOWED, READY }

    /** Less than the 1 MB that fits in one call between apps. */
    private static final int CHUNK = 512 * 1024;

    private static final Object LOCK = new Object();
    private static IFiles files;

    static State state(Context context) {
        if (Shizuku.pingBinder()) {
            return Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED ? State.READY : State.NOT_ALLOWED;
        }
        return context.getPackageManager().getLaunchIntentForPackage("moe.shizuku.privileged.api") == null
                ? State.MISSING : State.STOPPED;
    }

    private static final ServiceConnection CONNECTION = new ServiceConnection() {
        @Override
        public void onServiceConnected(ComponentName name, IBinder binder) {
            synchronized (LOCK) {
                files = IFiles.Stub.asInterface(binder);
                LOCK.notifyAll();
            }
        }

        @Override
        public void onServiceDisconnected(ComponentName name) {
            synchronized (LOCK) {
                files = null;
            }
        }
    };

    /** Connects when needed. The connection belongs to the app, because screens come and go. */
    private static IFiles files() throws Exception {
        Context context = App.context;
        if (state(context) != State.READY) throw new Exception("Shizuku is not ready. Open Renpy Tools and follow the setup steps.");
        synchronized (LOCK) {
            if (files != null && files.asBinder().pingBinder()) return files;
            files = null;
            Shizuku.bindUserService(new Shizuku.UserServiceArgs(new ComponentName(context, FilesService.class))
                    .daemon(false).processNameSuffix("files").version(BuildConfig.VERSION_CODE), CONNECTION);
            long end = SystemClock.elapsedRealtime() + 20000;
            while (files == null) {
                long left = end - SystemClock.elapsedRealtime();
                if (left <= 0) throw new Exception("Shizuku did not answer. Restart it and try again.");
                LOCK.wait(left);
            }
            return files;
        }
    }

    /** {name: {size, time}}, or null when the folder is not there. The size is -1 for files only the game can read. */
    static Map<String, long[]> list(Game game, String path) throws Exception {
        String lines = files().list(game.id, path);
        if (lines == null) return null;
        Map<String, long[]> found = new LinkedHashMap<>();
        for (String line : lines.split("\n")) {
            String[] parts = line.split(" ", 3);
            if (parts.length == 3) found.put(parts[2], new long[]{Long.parseLong(parts[0]), Long.parseLong(parts[1])});
        }
        return found;
    }

    static byte[] get(Game game, String path) throws Exception {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] part;
        do {
            part = files().read(game.id, path, out.size(), CHUNK);
            out.write(part);
        } while (part.length == CHUNK);
        return out.toByteArray();
    }

    /**
     * Writes a file next to its place, reads it back, and only then moves it there. What was
     * there before stays whole if anything goes wrong. It may also be a file of the game's own,
     * which can be replaced but not written to.
     */
    static void put(Game game, String path, byte[] data) throws Exception {
        String part = path + ".part";
        files().delete(game.id, part);
        int at = 0;
        do {
            int end = Math.min(data.length, at + CHUNK);
            files().write(game.id, part, at, Arrays.copyOfRange(data, at, end));
            at = end;
        } while (at < data.length);
        if (!Arrays.equals(data, get(game, part))) {
            files().delete(game.id, part);
            throw new Exception(path + " was not written correctly. Is the phone full?");
        }
        files().move(game.id, part, path);
    }

    static void setTime(Game game, String path, long time) throws Exception {
        files().setTime(game.id, path, time);
    }

    static void delete(Game game, String path) throws Exception {
        files().delete(game.id, path);
    }
}
