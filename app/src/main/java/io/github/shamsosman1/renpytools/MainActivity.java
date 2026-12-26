package io.github.shamsosman1.renpytools;

import android.app.NotificationManager;
import android.content.Intent;
import android.content.pm.PackageInstaller;
import android.graphics.drawable.Drawable;
import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.Settings;
import android.text.Editable;
import android.text.InputType;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.widget.EditText;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.InputStream;
import java.text.Normalizer;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import java.util.stream.Collectors;

import rikka.shizuku.Shizuku;

/** What still has to be set up, and the games on this phone. */
public final class MainActivity extends Page {

    static final String INSTALL = "install";

    private final Shizuku.OnRequestPermissionResultListener answered = (code, result) -> handler.post(this::refresh);
    private final Shizuku.OnBinderReceivedListener started = () -> handler.post(this::refresh);
    private final Shizuku.OnBinderDeadListener stopped = () -> handler.post(this::refresh);

    /** It stays the same one when the page is drawn again, or what the user types would be lost. */
    private EditText find;
    private LinearLayout rows;
    private Runnable show;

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
        Updates.lookQuietly();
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
            if (editor.getString("package").isEmpty()) throw new Exception("The file does not say for which game it is. Tap the game in this list, then tap Import an editor from a file.");
            Game game = Game.of(this, editor.getString("package"));
            if (game == null) throw new Exception("This editor is for a game that is not on this phone: " + editor.getString("package"));
            handler.post(() -> startActivity(GameActivity.of(this, game).setData(file)));
            return null;
        });
    }

    @Override
    void build() {
        title("Renpy Tools", Ui.button(this, "⚙  Settings", Ui.KEY, () -> startActivity(new Intent(this, SettingsActivity.class))));
        Updates found = Updates.found;
        if (found != null) {
            card("Version " + found.version + " is available.");
            installButton(found);
            button("What is new", false, () -> startActivity(new Intent(this, SettingsActivity.class)));
        }
        setup();

        List<Game> games = Game.installed(this);
        if (games.isEmpty()) {
            card("No Ren'Py games found");
            text("Install a Ren'Py game on this phone, then open this app again.");
        }
        List<Game> old = new ArrayList<>();
        for (Game game : games) if (game.added() && !Editors.own(game) && Editors.outdated(game)) old.add(game);
        if (!old.isEmpty()) {
            card(null);
            text("Games that need an update: " + old.stream().map(i -> i.name).collect(Collectors.joining(", ")), Ui.WARN);
            if (GameFiles.state(this) != GameFiles.State.READY) text("Each game opens for a moment while it is updated.");
            button("Update all", true, () -> job("Updating…", () -> Editors.updateAll(old)));
        }
        boolean grid = Lang.kept().getBoolean("grid", false);
        if (!games.isEmpty()) ways(grid);
        rows = new LinearLayout(this);
        rows.setOrientation(LinearLayout.VERTICAL);
        list.addView(rows);
        show = () -> show(games, grid);
        show.run();

        if (Voices.here()) {
            card("Voices");
            text("The voices take 400 MB of storage, so that they need less memory. You can delete them and download them again later.");
            button("Delete the voices", false, () -> ask("Delete the voices?", "Games then play without voices.", "Delete", () -> job("Deleting…", () -> {
                Voices.delete();
                return "Deleted.";
            })));
        }

        card("Request a tool");
        text("Is there something you would like this app to do for all games? Describe it, and it is sent to the app's page on GitHub.");
        request("tool", null, "Request a tool", "What should the tool do?");
    }

    /** The games whose name has what the user typed. Spaces, signs and accents do not matter. */
    private void show(List<Game> all, boolean grid) {
        String text = find == null ? "" : plain(find.getText().toString());
        List<Game> games = new ArrayList<>();
        for (Game game : all) if (plain(game.name).contains(text)) games.add(game);
        rows.removeAllViews();
        // card() and the rows of tiles are put there for a moment, instead of on the page.
        LinearLayout page = list;
        list = rows;
        // As many next to each other as the screen has room for.
        int across = Math.max(2, getResources().getConfiguration().screenWidthDp / 165);
        LinearLayout row = null;
        for (int i = 0; i < games.size(); i++) {
            if (!grid) {
                game(games.get(i));
                continue;
            }
            if (i % across == 0) {
                row = new LinearLayout(this);
                row.setBaselineAligned(false);
                row.setPaddingRelative(0, 0, 0, Ui.dp(this, 12));
                list.addView(row);
            }
            put(tile(games.get(i)), row);
            // Empty places, so that a lonely tile is as wide as the others.
            if (i == games.size() - 1) while (row.getChildCount() < across) put(new View(this), row);
        }
        list = page;
        if (games.isEmpty() && !all.isEmpty()) {
            TextView none = Ui.text(this, "No game has this name.", 15, Ui.DIM);
            none.setPadding(0, 0, 0, Ui.dp(this, 12));
            rows.addView(none);
        }
    }

    private static String plain(String name) {
        return Normalizer.normalize(name, Normalizer.Form.NFD).replaceAll("[^\\p{L}\\p{N}]+", "").toLowerCase(Locale.ROOT);
    }

    @Override
    void refresh() {
        boolean finding = find != null && find.hasFocus();
        super.refresh();
        if (finding) find.requestFocus();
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

    @Override
    public void onConfigurationChanged(android.content.res.Configuration now) {
        super.onConfigurationChanged(now);
        refresh();
    }

    /** The search, and list or grid. */
    private void ways(boolean grid) {
        LinearLayout line = new LinearLayout(this);
        line.setGravity(Gravity.CENTER_VERTICAL);
        if (find == null) {
            find = new EditText(this);
            find.setHint(Lang.t("Search by name"));
            find.setSingleLine();
            find.setTextSize(16);
            find.setTextColor(Ui.TEXT);
            find.setHintTextColor(Ui.DIM);
            find.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
            find.setImeOptions(EditorInfo.IME_ACTION_DONE);
            find.addTextChangedListener(new TextWatcher() {
                @Override
                public void beforeTextChanged(CharSequence text, int start, int count, int after) {
                }

                @Override
                public void onTextChanged(CharSequence text, int start, int before, int count) {
                }

                @Override
                public void afterTextChanged(Editable text) {
                    if (show != null) show.run();
                }
            });
        }
        if (find.getParent() != null) ((LinearLayout) find.getParent()).removeView(find);
        line.addView(find, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1));
        line.setPadding(0, 0, 0, Ui.dp(this, 12));
        for (boolean tiles : new boolean[]{false, true}) {
            LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
            params.setMarginStart(Ui.dp(this, 8));
            line.addView(Ui.button(this, tiles ? "Grid" : "List", tiles == grid ? Ui.GREEN : Ui.KEY, () -> {
                Lang.kept().edit().putBoolean("grid", tiles).apply();
                refresh();
            }), params);
        }
        list.addView(line);
    }

    private TextView state(Game game) {
        boolean newer = game.added() && Editors.newer(game), old = newer || game.added() && Editors.outdated(game);
        return Ui.text(this, !game.added() ? "Not added yet" : newer ? "New official editor available" : old ? "Needs an update: tap here" : game.keptObject("editor").length() > 0 ? "Ready" : "Ready, with the basic editor", 14,
                !game.added() ? Ui.DIM : old ? Ui.WARN : Ui.LIGHT_GREEN);
    }

    private void put(View tile, LinearLayout row) {
        LinearLayout.LayoutParams place = new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1);
        if (row.getChildCount() > 0) place.setMarginStart(Ui.dp(this, 12));
        row.addView(tile, place);
    }

    private View tile(Game game) {
        LinearLayout tile = new LinearLayout(this);
        tile.setOrientation(LinearLayout.VERTICAL);
        tile.setGravity(Gravity.CENTER_HORIZONTAL);
        int pad = Ui.dp(this, 12), size = Ui.dp(this, 60);
        tile.setPadding(pad, pad, pad, pad);
        ImageView icon = new ImageView(this);
        icon.setImageDrawable(icon(game));
        tile.addView(icon, new LinearLayout.LayoutParams(size, size));
        TextView name = Ui.bold(Ui.text(this, game.name, 16, Ui.TEXT)), state = state(game);
        for (TextView one : new TextView[]{name, state}) one.setTextAlignment(View.TEXT_ALIGNMENT_CENTER);
        name.setPadding(0, Ui.dp(this, 8), 0, 0);
        tile.addView(name);
        tile.addView(state, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, 0, 1));
        if (game.added()) {
            LinearLayout.LayoutParams wide = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT);
            wide.topMargin = Ui.dp(this, 10);
            tile.addView(Ui.button(this, "Play", Ui.GREEN, () -> play(this, game)), wide);
        }
        Ui.press(tile, Ui.CARD, () -> startActivity(GameActivity.of(this, game)));
        tile.setContentDescription(game.name);
        return tile;
    }

    private void game(Game game) {
        LinearLayout card = card(null);
        LinearLayout line = new LinearLayout(this);
        line.setGravity(Gravity.CENTER_VERTICAL);
        ImageView icon = new ImageView(this);
        icon.setImageDrawable(icon(game));
        int size = Ui.dp(this, 52);
        line.addView(icon, new LinearLayout.LayoutParams(size, size));
        LinearLayout words = new LinearLayout(this);
        words.setOrientation(LinearLayout.VERTICAL);
        words.setPaddingRelative(Ui.dp(this, 14), 0, 0, 0);
        words.addView(Ui.bold(Ui.text(this, game.name, 18, Ui.TEXT)));
        words.addView(state(game));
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
}
