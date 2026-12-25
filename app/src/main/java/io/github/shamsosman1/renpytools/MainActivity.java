package io.github.shamsosman1.renpytools;

import android.app.NotificationManager;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.graphics.drawable.Drawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.widget.ImageView;
import android.widget.LinearLayout;

import org.json.JSONObject;

import java.io.InputStream;
import java.util.List;

import rikka.shizuku.Shizuku;

/** What still has to be set up, the games on this phone, and updates. */
public final class MainActivity extends Page {

    static final String INSTALL = "install";
    private static Updates update;

    private final Shizuku.OnRequestPermissionResultListener answered = (code, result) -> handler.post(this::refresh);
    private final Shizuku.OnBinderReceivedListener started = () -> handler.post(this::refresh);
    private final Shizuku.OnBinderDeadListener stopped = () -> handler.post(this::refresh);

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        Shizuku.addRequestPermissionResultListener(answered);
        Shizuku.addBinderReceivedListener(started);
        Shizuku.addBinderDeadListener(stopped);
        if (Build.VERSION.SDK_INT >= 33) requestPermissions(new String[]{"android.permission.POST_NOTIFICATIONS"}, 1);
        if (saved == null) take(getIntent());
    }

    @Override
    protected void onResume() {
        super.onResume();
        // A game that was force-closed has lost its access.
        LinkProvider.allow(this);
        if (PairReceiver.paired) {
            PairReceiver.paired = false;
            PairReceiver.hide(this);
            job("Trying it out. If Android asks something, tap Allow…", () -> {
                GameFiles.check();
                return "It works. You can add your games now.";
            });
        }
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        Shizuku.removeRequestPermissionResultListener(answered);
        Shizuku.removeBinderReceivedListener(started);
        Shizuku.removeBinderDeadListener(stopped);
    }

    @Override
    protected void onNewIntent(Intent intent) {
        super.onNewIntent(intent);
        take(intent);
    }

    private void take(Intent intent) {
        if (INSTALL.equals(intent.getAction())) {
            int code = intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE);
            if (code == PackageInstaller.STATUS_PENDING_USER_ACTION) go(intent.getParcelableExtra(Intent.EXTRA_INTENT));
            else if (code != PackageInstaller.STATUS_SUCCESS) say("The update was not installed: " + intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE));
        } else if (Intent.ACTION_VIEW.equals(intent.getAction()) && intent.getData() != null) {
            open(intent.getData());
        }
    }

    /** An editor file that was opened from another app, such as a chat. */
    private void open(Uri file) {
        job("Reading the file…", () -> {
            JSONObject editor;
            try (InputStream in = getContentResolver().openInputStream(file)) {
                editor = Editors.parse(App.all(in, 4 << 20));
            }
            Game game = Game.of(this, editor.getString("package"));
            if (game == null) throw new Exception("This editor is for a game that is not on this phone: " + editor.getString("package"));
            handler.post(() -> startActivity(GameActivity.of(this, game).setData(file)));
            return null;
        });
    }

    @Override
    void build() {
        title("Renpy Tools", Ui.button(this, "⚙  Settings", Ui.KEY, () -> startActivity(new Intent(this, SettingsActivity.class))));
        setup();

        List<Game> games = Game.installed(this);
        if (games.isEmpty()) {
            card("No Ren'Py games found");
            text("Install a Ren'Py game on this phone, then open this app again.");
        }
        for (Game game : games) game(game);

        if (Voices.here()) {
            card("Voices");
            text("The voices take 400 MB of storage, so that they need less memory. You can delete them and download them again later.");
            button("Delete the voices", false, () -> ask("Delete the voices?", "Games then play without voices.", "Delete", () -> job("Deleting…", () -> {
                Voices.delete();
                return "Deleted.";
            })));
        }

        card("Updates");
        text("This is version " + BuildConfig.VERSION_NAME + ". Looking for updates asks GitHub, and sends nothing about you or your games.");
        if (update != null) {
            text("Version " + update.version + " is available.\n" + update.notes, Ui.TEXT);
            button("Install version " + update.version, true, this::install);
        }
        button("Look for updates", false, () -> job("Looking for updates…", () -> {
            String editors = Editors.refresh();
            Updates found = Updates.look();
            update = found;
            String said = editors.isEmpty() ? "" : "New editors for: " + editors + ". Open the game's page to use them. ";
            return said + (found == null ? "The app is up to date." : "There is a new version of the app.");
        }));

        card("Make your own tool");
        text("The code of this app is free for everyone. The guide shows how to make an editor for your game, or an app of your own.");
        button("Open the guide", false, () -> go(new Intent(Intent.ACTION_VIEW, Uri.parse(Web.GUIDE))));
    }

    /** One step at a time, and nothing once all is done. */
    private void setup() {
        if (!Settings.canDrawOverlays(this)) {
            card("Set up: the editor button");
            text("The button that floats over your game needs a permission. In the list that opens, find Renpy Tools and turn it on.");
            button("Allow the button", true, () -> go(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName()))));
        }
        GameFiles.State state = GameFiles.state(this);
        if (state == GameFiles.State.READY) return;
        card(state == GameFiles.State.NOT_PAIRED || state == GameFiles.State.OFF ? "Set up: the folders of games" : "Set up: Shizuku");
        switch (state) {
            case NOT_PAIRED -> pairing();
            case OFF -> {
                text("Android's Wireless debugging is off. Turn it on, then come back.\nYou only need it to add games, not while you play.");
                button("Open Developer options", true, this::developerOptions);
            }
            case MISSING -> {
                text("Android keeps the folders of games closed. A free app called Shizuku opens them, without a computer. It is only needed to add games and for backups, not while you play.");
                button("Get Shizuku", true, () -> go(new Intent(Intent.ACTION_VIEW, Uri.parse("https://shizuku.rikka.app/download/"))));
            }
            case STOPPED -> {
                text("Shizuku is not running. It stops each time the phone restarts. Open it, tap Start under Wireless debugging, then come back.\nYou only need it to add games and for backups, not while you play.");
                button("Open Shizuku", true, () -> go(getPackageManager().getLaunchIntentForPackage("moe.shizuku.privileged.api")));
            }
            default -> {
                text("Shizuku is running. Allow Renpy Tools to use it.");
                button("Allow", true, () -> Shizuku.requestPermission(1));
            }
        }
    }

    /** What Android asks for before it lets an app open the folders of games. */
    private void pairing() {
        text("Android keeps the folders of games closed. To open them, pair Renpy Tools with this phone. It takes a minute, needs Wi-Fi, and no other app.\nYou only need it to add games, not while you play.");
        if (Settings.Global.getInt(getContentResolver(), Settings.Global.DEVELOPMENT_SETTINGS_ENABLED, 0) == 0) {
            text("First turn on Android's Developer options:\n1. Tap the button below.\n2. Find \"Build number\". On Samsung phones it is under \"Software information\".\n3. Tap it 7 times, then come back here.", Ui.TEXT);
            button("Open About phone", true, () -> go(new Intent(Settings.ACTION_DEVICE_INFO_SETTINGS)));
        } else if (!getSystemService(NotificationManager.class).areNotificationsEnabled()) {
            text("You type a code into a notification of Renpy Tools, so allow its notifications first.", Ui.TEXT);
            button("Allow notifications", true, () -> go(new Intent(Settings.ACTION_APP_NOTIFICATION_SETTINGS).putExtra(Settings.EXTRA_APP_PACKAGE, getPackageName())));
        } else {
            text("1. Tap the button below. Android's Developer options open.\n"
                    + "2. Turn on \"Wireless debugging\". If Android asks about your network, tick \"Always allow\" and tap Allow.\n"
                    + "3. Tap the words \"Wireless debugging\", then \"Pair device with pairing code\". Android shows 6 digits. Leave them open.\n"
                    + "4. Swipe down from the top of the screen. In the notification of Renpy Tools, tap \"Type the code\" and type the 6 digits.\n"
                    + "5. Tap the notification to come back.", Ui.TEXT);
            text("Android forgets this after 7 days. Games you have added keep working, and you only pair again to add another one.");
            button("Start", true, () -> {
                Adb.borrow();
                PairReceiver.ask(this, "Tap Pair device with pairing code, then type the 6 digits here.");
                developerOptions();
            });
        }
    }

    private void developerOptions() {
        // The extra makes Android scroll to Wireless debugging.
        go(new Intent(Settings.ACTION_APPLICATION_DEVELOPMENT_SETTINGS).putExtra(":settings:fragment_args_key", "toggle_adb_wireless"));
    }

    private void game(Game game) {
        LinearLayout card = card(null);
        LinearLayout line = new LinearLayout(this);
        line.setGravity(android.view.Gravity.CENTER_VERTICAL);
        ImageView icon = new ImageView(this);
        icon.setImageDrawable(icon(game));
        int size = Ui.dp(this, 52);
        line.addView(icon, new LinearLayout.LayoutParams(size, size));
        LinearLayout words = new LinearLayout(this);
        words.setOrientation(LinearLayout.VERTICAL);
        words.setPaddingRelative(Ui.dp(this, 14), 0, 0, 0);
        words.addView(Ui.bold(Ui.text(this, game.name, 18, Ui.TEXT)));
        words.addView(Ui.text(this, !game.added() ? "Not added yet" : Editors.outdated(game) ? "Needs an update: tap here" : "Ready", 14,
                !game.added() ? Ui.DIM : Editors.outdated(game) ? Ui.WARN : Ui.LIGHT_GREEN));
        line.addView(words, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
        if (game.added()) {
            line.addView(Ui.button(this, "Play", Ui.GREEN, () -> play(this, game)));
        }
        card.addView(line);
        Ui.press(card, Ui.CARD, () -> startActivity(GameActivity.of(this, game)));
        card.setContentDescription(game.name);
    }

    private Drawable icon(Game game) {
        try {
            return getPackageManager().getApplicationIcon(game.id);
        } catch (android.content.pm.PackageManager.NameNotFoundException e) {
            return null;
        }
    }

    static void play(Page page, Game game) {
        LinkProvider.allow(page);
        BubbleService.start(page);
        Intent intent = page.getPackageManager().getLaunchIntentForPackage(game.id);
        if (intent == null) say(game.name + " is not installed any more.");
        else page.startActivity(intent);
    }

    private void install() {
        if (!getPackageManager().canRequestPackageInstalls()) {
            say("Allow Renpy Tools to install apps, go back, and tap Install again.");
            go(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getPackageName())));
            return;
        }
        Updates found = update;
        job("Downloading version " + found.version + "…", () -> {
            found.install(this);
            return "Downloaded. Android now asks whether to install it.";
        });
    }
}
