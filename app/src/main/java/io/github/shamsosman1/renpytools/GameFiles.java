package io.github.shamsosman1.renpytools;

import android.content.ComponentName;
import android.content.Context;
import android.content.ServiceConnection;
import android.content.pm.PackageManager;
import android.os.IBinder;
import android.os.SystemClock;
import android.util.Base64;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.util.Arrays;
import java.util.LinkedHashMap;
import java.util.Map;

import rikka.shizuku.Shizuku;

/**
 * Reads and writes the files of games, which Android keeps closed. There are three ways in: this
 * phone's own adb, Shizuku for those who have it, and the game itself once it was added. Not for the UI thread.
 */
final class GameFiles {

    /** NOT_PAIRED and OFF are about {@link Adb}, and the next three about Shizuku. */
    enum State { NOT_PAIRED, OFF, MISSING, STOPPED, NOT_ALLOWED, READY }

    /** Less than the 1 MB that fits in one call between apps, also as text. */
    private static final int CHUNK = 256 * 1024;

    private static final Object LOCK = new Object();
    /** Through Shizuku. */
    private static IFiles files;
    /** Through adb or the game, for one job. */
    private static IFiles own;
    private static Adb adb;

    static State state(Context context) {
        if (Adb.ready() || shizuku()) return State.READY;
        if (Shizuku.pingBinder()) return State.NOT_ALLOWED;
        if (Adb.POSSIBLE) return Adb.paired() ? State.OFF : State.NOT_PAIRED;
        return context.getPackageManager().getLaunchIntentForPackage("moe.shizuku.privileged.api") == null
                ? State.MISSING : State.STOPPED;
    }

    private static boolean shizuku() {
        return Shizuku.pingBinder() && Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED;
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

    /** Connects when needed, until {@link #close}. */
    private static IFiles files(Game game) throws Exception {
        synchronized (LOCK) {
            // A game only reaches its own folder, so the next one in the same job needs its own way in.
            if (own instanceof ThroughGame other && !other.game.id.equals(game.id)) own = null;
            if (own != null) return own;
            Exception why = null;
            if (Adb.ready()) {
                try {
                    adb = Adb.open();
                    return own = adb.files();
                } catch (Exception e) {
                    App.log("adb: " + e);
                    close();
                    why = e;
                }
            }
            if (shizuku()) return throughShizuku();
            if (!game.kept("files").isEmpty()) return own = new ThroughGame(game);
            throw why != null ? why : new Exception("Renpy Tools cannot open the folders of games yet. Follow the setup steps on its first screen.");
        }
    }

    /** Makes the first connection after pairing, so that anything that is wrong shows up at once. */
    static void check() throws Exception {
        synchronized (LOCK) {
            adb = Adb.open();
            own = adb.files();
        }
    }

    /** For the end of each job. Returns true when a game was opened for it. */
    static boolean close() {
        synchronized (LOCK) {
            boolean opened = own instanceof ThroughGame;
            own = null;
            if (adb != null) adb.close();
            adb = null;
            return opened;
        }
    }

    /** The connector in a game does the work, while the game is open. */
    private static final class ThroughGame extends IFiles.Stub {
        private final Game game;

        ThroughGame(Game game) throws Exception {
            this.game = game;
            game.open(App.context);
            if (game.said("connector").equals("1")) throw new Exception("Close " + game.name + " fully, open it again and retry.");
        }

        private Object ask(String op, Object... args) {
            try {
                return game.ask(op, args);
            } catch (Exception e) {
                throw new IllegalStateException(e.getMessage());
            }
        }

        @Override
        public void destroy() {
        }

        @Override
        public String list(String id, String path) {
            Object lines = ask("file_list", path);
            return lines == null || lines == JSONObject.NULL ? null : (String) lines;
        }

        @Override
        public byte[] read(String id, String path, long offset, int max) {
            return Base64.decode((String) ask("file_read", path, offset, max), Base64.DEFAULT);
        }

        @Override
        public void write(String id, String path, long offset, byte[] data) {
            ask("file_write", path, offset, Base64.encodeToString(data, Base64.NO_WRAP));
        }

        @Override
        public void setTime(String id, String path, long time) {
            ask("file_time", path, time);
        }

        @Override
        public void move(String id, String from, String to) {
            ask("file_move", from, to);
        }

        @Override
        public void delete(String id, String path) {
            ask("file_delete", path);
        }
    }

    /** This connection belongs to the app, because screens come and go. */
    private static IFiles throughShizuku() throws Exception {
        Context context = App.context;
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
        String lines = files(game).list(game.id, path);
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
            part = files(game).read(game.id, path, out.size(), CHUNK);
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
        files(game).delete(game.id, part);
        int at = 0;
        do {
            int end = Math.min(data.length, at + CHUNK);
            files(game).write(game.id, part, at, Arrays.copyOfRange(data, at, end));
            at = end;
        } while (at < data.length);
        if (!Arrays.equals(data, get(game, part))) {
            files(game).delete(game.id, part);
            throw new Exception(path + " was not written correctly. Is the phone full?");
        }
        files(game).move(game.id, part, path);
    }

    static void setTime(Game game, String path, long time) throws Exception {
        files(game).setTime(game.id, path, time);
    }

    /** Takes the place of a file that is already there. */
    static void move(Game game, String from, String to) throws Exception {
        files(game).move(game.id, from, to);
    }

    static void delete(Game game, String path) throws Exception {
        files(game).delete(game.id, path);
    }
}
