package io.github.shamsosman1.renpytools;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.Settings;
import android.text.InputFilter;
import android.text.InputType;
import android.util.Log;
import android.view.Gravity;
import android.view.View;
import android.view.WindowInsets;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.LinearLayout;
import android.widget.LinearLayout.LayoutParams;
import android.widget.ScrollView;
import android.widget.TextView;

import java.util.HashMap;
import java.util.Map;

/** A screen of the app: a list of cards, and a line at the bottom that says what is going on. */
abstract class Page extends Activity {

    static final int DIALOG = android.R.style.Theme_DeviceDefault_Dialog_Alert;
    /** Kept when sending fails, so that it does not have to be typed again. */
    private static final Map<String, String> NOTES = new HashMap<>();

    interface Job {
        /** Returns what to tell the user, or null. */
        String run() throws Exception;
    }

    interface FileJob {
        void run(Uri file);
    }

    final Handler handler = new Handler(Looper.getMainLooper());
    private LinearLayout list;
    private LinearLayout card;
    private TextView status;
    private FileJob waiting;
    /** Shared by all screens, because a job goes on when its screen is closed. */
    private static String said = "";
    private static boolean working;
    private static boolean failed;
    private static Page shown;

    private String language;

    /** Fills the screen with title(), card(), text() and button(). */
    abstract void build();

    @Override
    protected void attachBaseContext(Context base) {
        Lang.load();
        language = Lang.now();
        super.attachBaseContext(Lang.wrap(base));
    }

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        LinearLayout all = new LinearLayout(this);
        all.setLayoutDirection(Lang.direction());
        all.setOrientation(LinearLayout.VERTICAL);
        ScrollView scroll = new ScrollView(this);
        list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        int gap = Ui.dp(this, 16);
        list.setPadding(gap, gap, gap, gap);
        scroll.addView(list);
        all.addView(scroll, new LayoutParams(LayoutParams.MATCH_PARENT, 0, 1));
        status = Ui.text(this, "", 15, Ui.LIGHT_GREEN);
        status.setPadding(gap, Ui.dp(this, 10), gap, Ui.dp(this, 10));
        status.setBackgroundColor(Ui.CARD);
        status.setAccessibilityLiveRegion(View.ACCESSIBILITY_LIVE_REGION_POLITE);
        all.addView(status);
        // Newer versions of Android draw apps below the bars at the top and bottom.
        all.setOnApplyWindowInsetsListener((v, insets) -> {
            if (android.os.Build.VERSION.SDK_INT >= 30) {
                android.graphics.Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
                v.setPadding(bars.left, bars.top, bars.right, bars.bottom);
            } else {
                v.setPadding(insets.getSystemWindowInsetLeft(), insets.getSystemWindowInsetTop(), insets.getSystemWindowInsetRight(), insets.getSystemWindowInsetBottom());
            }
            return insets;
        });
        setContentView(all);
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (!language.equals(Lang.now())) {
            recreate();
            return;
        }
        shown = this;
        refresh();
    }

    @Override
    protected void onPause() {
        super.onPause();
        if (shown == this) shown = null;
    }

    void refresh() {
        list.removeAllViews();
        card = list;
        build();
        showStatus();
    }

    private void showStatus() {
        status.setText(Lang.t(said));
        status.setTextColor(working || failed ? Ui.WARN : Ui.LIGHT_GREEN);
        status.setVisibility(said.isEmpty() ? View.GONE : View.VISIBLE);
    }

    // Pieces -----------------------------------------------------------------------

    void title(String text, View... beside) {
        TextView view = Ui.bold(Ui.text(this, text, 26, Ui.TEXT));
        if (android.os.Build.VERSION.SDK_INT >= 28) view.setAccessibilityHeading(true);
        LinearLayout line = new LinearLayout(this);
        line.setGravity(Gravity.CENTER_VERTICAL);
        line.setBaselineAligned(false);
        line.addView(view, new LayoutParams(0, LayoutParams.WRAP_CONTENT, 1));
        for (View one : beside) line.addView(one);
        line.setPadding(0, 0, 0, Ui.dp(this, 8));
        list.addView(line);
    }

    /** What follows goes into a new card. */
    LinearLayout card(String title) {
        card = new LinearLayout(this);
        card.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.dp(this, 14);
        card.setPadding(pad, pad, pad, pad);
        card.setBackground(Ui.box(this, Ui.CARD, 12));
        LayoutParams params = new LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT);
        params.bottomMargin = Ui.dp(this, 12);
        list.addView(card, params);
        if (title != null) card.addView(Ui.bold(Ui.text(this, title, 18, Ui.TEXT)));
        return card;
    }

    TextView text(String text) {
        return text(text, Ui.DIM);
    }

    TextView text(String text, int color) {
        TextView view = Ui.text(this, text, 15, color);
        view.setPadding(0, Ui.dp(this, 4), 0, Ui.dp(this, 4));
        card.addView(view);
        return view;
    }

    TextView button(String label, boolean main, Runnable action) {
        TextView view = Ui.button(this, label, main ? Ui.GREEN : Ui.KEY, action);
        LayoutParams params = new LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT);
        params.topMargin = Ui.dp(this, 8);
        card.addView(view, params);
        return view;
    }

    // Doing things -------------------------------------------------------------------

    /** Runs something that takes a while, one thing at a time. */
    void job(String doing, Job job) {
        if (working) {
            say("Wait until this is done: " + said);
            return;
        }
        working = true;
        say(doing);
        // A phone that goes to sleep would stop a download.
        list.setKeepScreenOn(true);
        App.WORK.execute(() -> {
            String result;
            boolean wrong = false;
            try {
                result = job.run();
            } catch (Exception e) {
                Log.w("RenpyTools", e);
                wrong = true;
                result = e.getMessage() == null ? e.toString() : e.getMessage();
            }
            boolean opened = GameFiles.close();
            String line = result == null ? "" : result;
            boolean bad = wrong;
            new Handler(Looper.getMainLooper()).post(() -> {
                working = false;
                list.setKeepScreenOn(false);
                say(line);
                failed = bad;
                if (shown != null) shown.refresh();
                else if (opened) comeBack();
            });
        });
    }

    static void say(String line) {
        if (!line.isEmpty()) App.log(line);
        said = line;
        failed = false;
        if (shown != null) shown.showStatus();
    }

    /** Something happened that no job was waiting for. */
    static void tell(String line) {
        say(line);
        if (shown != null) shown.refresh();
    }

    static String newEditors(String games) {
        return games.isEmpty() ? "" : "New editors for: " + games + ". Open the game's page to use them. ";
    }

    /** What the app found by itself. A job that is running shows it when it is done. */
    static void news(String editors) {
        if (working) return;
        if (!editors.isEmpty()) say(newEditors(editors).trim());
        if (shown != null) shown.refresh();
    }

    void installButton(Updates found) {
        button("Install version " + found.version, true, () -> {
            if (!getPackageManager().canRequestPackageInstalls()) {
                say("Allow Renpy Tools to install apps, go back, and tap Install again.");
                go(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + getPackageName())));
                return;
            }
            job("Downloading version " + found.version + "…", () -> {
                found.install(this);
                return "Downloaded. Android now asks whether to install it.";
            });
        });
    }

    /** Comes back to this app after a job had to open a game. */
    void comeBack() {
        startActivity(new Intent(this, getClass()).putExtras(getIntent()).addFlags(Intent.FLAG_ACTIVITY_REORDER_TO_FRONT | Intent.FLAG_ACTIVITY_NEW_TASK));
    }

    void ask(String title, String message, String yes, Runnable action) {
        new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t(title)).setMessage(Lang.t(message))
                .setPositiveButton(Lang.t(yes), (d, w) -> action.run()).setNegativeButton(Lang.t("Cancel"), null).show();
    }

    /** A button that asks for a text and sends it: see {@link Requests}. */
    void request(String kind, Game game, String title, String hint) {
        String key = kind + (game == null ? "" : game.id);
        button(title, false, () -> {
            EditText field = new EditText(this);
            field.setText(NOTES.getOrDefault(key, ""));
            field.setHint(Lang.t(hint));
            field.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
            field.setMinLines(3);
            field.setMaxLines(8);
            field.setGravity(Gravity.TOP | Gravity.START);
            field.setFilters(new InputFilter[]{new InputFilter.LengthFilter(Requests.NOTES)});
            FrameLayout around = new FrameLayout(this);
            int gap = Ui.dp(this, 20);
            around.setPadding(gap, 0, gap, 0);
            around.addView(field);
            new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t(title))
                    .setMessage(Lang.t(game == null ? "Your text is sent through ntfy.sh to this app's page on GitHub. Everyone can read it there, so write nothing personal."
                            : "The name and version of the game and your notes are sent through ntfy.sh to this app's page on GitHub. Everyone can read them there, so write nothing personal."))
                    .setView(around).setNegativeButton(Lang.t("Cancel"), null).setPositiveButton(Lang.t("Send"), (d, w) -> {
                        String notes = field.getText().toString().trim();
                        NOTES.put(key, notes);
                        job("Sending…", () -> {
                            Requests.send(kind, game, notes);
                            NOTES.remove(key);
                            return "Sent. It shows up on the app's page within a few hours.";
                        });
                    }).show();
        });
    }

    void go(Intent intent) {
        try {
            startActivity(intent);
        } catch (android.content.ActivityNotFoundException e) {
            say("This phone has no app for that.");
        }
    }

    /** Lets the user pick a file to read. */
    void pick(String type, FileJob then) {
        waiting = then;
        request(new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(type));
    }

    /** Lets the user pick a place for a new file. */
    void place(String type, String name, FileJob then) {
        waiting = then;
        request(new Intent(Intent.ACTION_CREATE_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE).setType(type).putExtra(Intent.EXTRA_TITLE, name));
    }

    private void request(Intent intent) {
        try {
            startActivityForResult(intent, 1);
        } catch (android.content.ActivityNotFoundException e) {
            say("This phone has no app for picking files.");
        }
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        FileJob then = waiting;
        waiting = null;
        if (result == RESULT_OK && data != null && data.getData() != null && then != null) then.run(data.getData());
    }
}
