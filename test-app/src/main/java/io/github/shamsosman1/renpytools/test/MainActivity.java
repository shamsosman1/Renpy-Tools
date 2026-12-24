package io.github.shamsosman1.renpytools.test;

import android.app.Activity;
import android.content.ComponentName;
import android.content.Intent;
import android.content.ServiceConnection;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.provider.Settings;
import android.util.Log;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

import rikka.shizuku.Shizuku;

public final class MainActivity extends Activity {

    private static final String SCRIPT = "zz_renpytools_link.rpy";
    private static final String FOLDER = "game/renpytools/";
    /** A slot no game shows, so the restore test never touches a real save. */
    private static final String TEST_SLOT = "renpytools-1";
    /** Less than the 1 MB that fits in one call between apps. */
    private static final int CHUNK = 512 * 1024;

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final ExecutorService worker = Executors.newSingleThreadExecutor();
    private LinearLayout page;
    private TextView status;
    private TextView log;
    /** Shared by every copy of this screen: Android can reopen it while Shizuku is still connecting. */
    private static volatile IFiles files;
    private Shizuku.UserServiceArgs service;

    private interface Job {
        String run() throws Exception;
    }

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        page = new LinearLayout(this);
        page.setOrientation(LinearLayout.VERTICAL);
        int gap = Math.round(16 * getResources().getDisplayMetrics().density);
        page.setPadding(gap, gap, gap, gap);
        ScrollView scroll = new ScrollView(this);
        scroll.setFitsSystemWindows(true);
        scroll.addView(page);
        setContentView(scroll);

        status = text();
        button("1. Allow the editor button", this::allowBubble);
        button("2. Connect to Shizuku", this::connectShizuku);
        for (Game game : Game.ALL) {
            button(game.name + ": add connector", () -> job(() -> install(game)));
            button(game.name + ": play", () -> play(game));
            button(game.name + ": test changing a value", () -> job(() -> change(game)));
            button(game.name + ": back up saves", () -> job(() -> backUp(game)));
            button(game.name + ": test restoring a save", () -> job(() -> restore(game)));
        }
        log = text();

        service = new Shizuku.UserServiceArgs(new ComponentName(this, FilesService.class))
                .daemon(false).processNameSuffix("files").version(1);
        Shizuku.addRequestPermissionResultListener(answered);
        if (Build.VERSION.SDK_INT >= 33) {
            requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 1);
        }
        LinkProvider.allow(this);
    }

    @Override
    protected void onStart() {
        super.onStart();
        handler.post(refresh);
    }

    @Override
    protected void onStop() {
        super.onStop();
        handler.removeCallbacks(refresh);
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        Shizuku.removeRequestPermissionResultListener(answered);
        worker.shutdown();
    }

    private final Runnable refresh = new Runnable() {
        @Override
        public void run() {
            handler.postDelayed(this, 1000);
            Game game = Game.active();
            status.setText("Editor button: " + (Settings.canDrawOverlays(MainActivity.this) ? "allowed" : "not allowed yet")
                    + "\nShizuku: " + (files != null ? "connected" : Shizuku.pingBinder() ? "running, not connected" : "not running")
                    + "\nGame: " + (game == null ? "none connected" : game.name + ", " + game.label + " " + game.value()));
        }
    };

    // Setup ------------------------------------------------------------------------

    private void allowBubble() {
        if (!Settings.canDrawOverlays(this)) {
            startActivity(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName())));
        } else {
            say("The editor button is already allowed.");
        }
    }

    private void connectShizuku() {
        if (!Shizuku.pingBinder()) {
            say("Shizuku is not running. Open the Shizuku app and start it first.");
        } else if (Shizuku.checkSelfPermission() == PackageManager.PERMISSION_GRANTED) {
            Shizuku.bindUserService(service, connection);
        } else {
            Shizuku.requestPermission(1);
        }
    }

    private final Shizuku.OnRequestPermissionResultListener answered = (code, result) -> {
        if (result == PackageManager.PERMISSION_GRANTED) connectShizuku();
        else say("Shizuku was not allowed.");
    };

    private final ServiceConnection connection = new ServiceConnection() {
        @Override
        public void onServiceConnected(ComponentName name, IBinder binder) {
            files = IFiles.Stub.asInterface(binder);
            say("Connected to Shizuku, which runs as user " + Shizuku.getUid() + ".");
        }

        @Override
        public void onServiceDisconnected(ComponentName name) {
            files = null;
            say("Shizuku disconnected.");
        }
    };

    private void play(Game game) {
        LinkProvider.allow(this);
        startForegroundService(new Intent(this, BubbleService.class));
        Intent intent = getPackageManager().getLaunchIntentForPackage(game.id);
        if (intent == null) say(game.name + " is not installed.");
        else startActivity(intent);
    }

    /** Brings the game to the front, because a game in the background is paused and cannot answer. */
    private void open(Game game) throws Exception {
        if (game.connected()) return;
        handler.post(() -> play(game));
        for (int i = 0; i < 300 && !game.connected(); i++) Thread.sleep(200);
        if (!game.connected()) throw new Exception(game.name + " did not connect. Is the connector added?");
    }

    /** Changes the value by one and puts it back. */
    private String change(Game game) throws Exception {
        open(game);
        say(game.name + " is connected. Waiting for a loaded game.");
        for (int i = 0; i < 1500 && game.value() == null; i++) Thread.sleep(200);
        if (game.value() == null) throw new Exception("No game was loaded.");
        int old = ((Number) game.value()).intValue();
        Object now = game.ask("set", game.path, old + 1);
        // Read again through the game's own report, not only from its answer.
        Thread.sleep(2000);
        Object seen = game.value();
        Object back = game.ask("set", game.path, old);
        return game.name + ": " + game.label + " was " + old + ", set to " + now + ", then read as " + seen + ", put back to " + back;
    }

    // Files ------------------------------------------------------------------------

    private IFiles files() throws Exception {
        IFiles now = files;
        if (now == null) throw new Exception("Connect to Shizuku first.");
        return now;
    }

    private String install(Game game) throws Exception {
        byte[] script;
        try (InputStream in = getAssets().open(SCRIPT)) {
            ByteArrayOutputStream out = new ByteArrayOutputStream();
            byte[] part = new byte[8192];
            for (int n; (n = in.read(part)) > 0; ) out.write(part, 0, n);
            script = out.toByteArray();
        }
        put(game, FOLDER + SCRIPT, script);
        if (!Arrays.equals(script, get(game, FOLDER + SCRIPT))) throw new IOException("The connector was not written correctly.");
        return game.name + ": connector added. It starts the next time the game starts.";
    }

    /** Where this game's saves can be read. Has the game copy them when only the game can. */
    private String readableSaves(Game game) throws Exception {
        for (String line : files().list(game.id, "saves").split("\n")) {
            if (line.startsWith("-1 ")) {
                say(game.name + " locks its saves, so the game makes the copy.");
                open(game);
                game.ask("copy_saves");
                return "renpytools_saves/out";
            }
        }
        return "saves";
    }

    private String backUp(Game game) throws Exception {
        String from = readableSaves(game);
        File folder = new File(getExternalFilesDir("backups"), game.id + "/" + System.currentTimeMillis());
        if (!folder.mkdirs()) throw new IOException("Cannot create " + folder);
        int count = 0;
        for (String line : files().list(game.id, from).split("\n")) {
            if (line.isEmpty()) continue;
            int space = line.indexOf(' ');
            long size = Long.parseLong(line.substring(0, space));
            String name = line.substring(space + 1);
            byte[] data = get(game, from + "/" + name);
            if (size < 0 || data.length != size) throw new IOException("Could not read all of " + name);
            try (OutputStream out = new FileOutputStream(new File(folder, name))) {
                out.write(data);
            }
            count++;
        }
        if (count == 0) throw new IOException("There are no saves.");
        return game.name + ": " + count + " files backed up to " + folder;
    }

    /** Puts a copy of a backed-up save back under a name of its own, and has the game open it. */
    private String restore(Game game) throws Exception {
        File[] backups = new File(getExternalFilesDir("backups"), game.id).listFiles();
        if (backups == null || backups.length == 0) throw new Exception("Back up the saves first.");
        Arrays.sort(backups);
        File save = new File(backups[backups.length - 1], "1-1-LT1.save");
        byte[] data = Files.readAllBytes(save.toPath());
        String name = TEST_SLOT + "-LT1.save";
        boolean locked = !readableSaves(game).equals("saves");
        open(game);
        Object opened;
        if (locked) {
            put(game, "renpytools_saves/in/" + name, data);
            opened = game.ask("put_save", TEST_SLOT);
        } else {
            put(game, "saves/" + name, data);
            opened = game.ask("check_save", TEST_SLOT);
        }
        Object removed = game.ask("drop_save", TEST_SLOT);
        return game.name + ": the game can open the restored save: " + opened + ". Test save removed: " + removed
                + ". Way: " + (locked ? "through the game" : "straight into the save folder");
    }

    private byte[] get(Game game, String path) throws Exception {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] part;
        do {
            part = files().read(game.id, path, out.size(), CHUNK);
            out.write(part);
        } while (part.length == CHUNK);
        return out.toByteArray();
    }

    private void put(Game game, String path, byte[] data) throws Exception {
        int at = 0;
        do {
            int end = Math.min(data.length, at + CHUNK);
            files().write(game.id, path, at, Arrays.copyOfRange(data, at, end));
            at = end;
        } while (at < data.length);
    }

    // Screen -----------------------------------------------------------------------

    private void job(Job job) {
        worker.execute(() -> {
            try {
                say(job.run());
            } catch (Exception e) {
                Log.w("RenpyTools", e);
                say("Failed: " + e.getMessage());
            }
        });
    }

    private void say(String line) {
        Log.i("RenpyTools", line);
        handler.post(() -> log.setText(line + "\n\n" + log.getText()));
    }

    private TextView text() {
        TextView view = new TextView(this);
        view.setTextSize(16);
        page.addView(view);
        return view;
    }

    private void button(String label, Runnable action) {
        Button view = new Button(this);
        view.setText(label);
        view.setAllCaps(false);
        view.setOnClickListener(v -> action.run());
        page.addView(view);
    }
}
