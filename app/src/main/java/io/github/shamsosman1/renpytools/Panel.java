package io.github.shamsosman1.renpytools;

import android.content.Context;
import android.graphics.BitmapFactory;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.util.Base64;
import android.view.Gravity;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.EditText;
import android.widget.HorizontalScrollView;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.LinearLayout.LayoutParams;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Draws what the connector in the game describes, and tells it which button was pressed. It does
 * not know what the rows mean, so every editor uses the same panel.
 */
final class Panel extends LinearLayout {

    private static final ExecutorService ASK = Executors.newSingleThreadExecutor();

    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable close;
    private final LinearLayout tabs;
    private final TextView undo;
    private final ScrollView scroll;
    private final LinearLayout rows;
    private final LinearLayout form;
    private final TextView note;
    private String drawn = "";
    private String tab = "";
    private boolean asking;

    Panel(Context context, Runnable close) {
        super(context);
        this.close = close;
        setOrientation(VERTICAL);
        setLayoutDirection(Lang.direction());
        setBackground(Ui.box(context, 0xF2141820, 14));
        int pad = Ui.dp(context, 10);
        setPadding(pad, pad, pad, pad);

        LinearLayout top = new LinearLayout(context);
        top.setBaselineAligned(false);
        HorizontalScrollView strip = new HorizontalScrollView(context);
        strip.setHorizontalScrollBarEnabled(false);
        tabs = new LinearLayout(context);
        strip.addView(tabs);
        top.addView(strip, new LayoutParams(0, LayoutParams.WRAP_CONTENT, 1));
        undo = Ui.button(context, "Undo", Ui.KEY, () -> press(new JSONArray().put("undo")));
        top.addView(undo, spaced());
        TextView shut = Ui.button(context, "✕", Ui.KEY, close);
        shut.setContentDescription(Lang.t("Close the editor"));
        top.addView(shut, spaced());
        addView(top);

        scroll = new ScrollView(context);
        rows = column();
        scroll.addView(rows);
        LayoutParams fill = new LayoutParams(LayoutParams.MATCH_PARENT, 0, 1);
        fill.topMargin = fill.bottomMargin = Ui.dp(context, 8);
        addView(scroll, fill);

        form = column();
        form.setVisibility(GONE);
        addView(form, new LayoutParams(LayoutParams.MATCH_PARENT, 0, 1));

        note = Ui.text(context, "", 14, Ui.LIGHT_GREEN);
        note.setMaxLines(2);
        note.setAccessibilityLiveRegion(ACCESSIBILITY_LIVE_REGION_POLITE);
        addView(note);
    }

    private LinearLayout column() {
        LinearLayout column = new LinearLayout(getContext());
        column.setOrientation(VERTICAL);
        return column;
    }

    private LayoutParams spaced() {
        LayoutParams params = new LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT);
        params.setMarginStart(Ui.dp(getContext(), 6));
        return params;
    }

    // Asking the game ----------------------------------------------------------------

    private final Runnable refresh = () -> ask(null);

    @Override
    protected void onAttachedToWindow() {
        super.onAttachedToWindow();
        ask(null);
    }

    @Override
    protected void onDetachedFromWindow() {
        super.onDetachedFromWindow();
        handler.removeCallbacks(refresh);
        Game game = Game.active();
        if (game != null) ASK.execute(() -> {
            try {
                game.ask("closed");
            } catch (Exception e) {
                App.log("closed: " + e.getMessage());
            }
        });
    }

    private void press(JSONArray action) {
        ask(action);
    }

    private void ask(JSONArray action) {
        handler.removeCallbacks(refresh);
        if (!isAttachedToWindow()) return;
        Game game = Game.active();
        if (game == null) {
            handler.postDelayed(refresh, 500);
            return;
        }
        if (asking && action == null) return;
        asking = true;
        ASK.execute(() -> {
            JSONObject answer = null;
            String problem = null;
            try {
                answer = (JSONObject) (action == null ? game.ask("panel") : game.ask("panel", action));
            } catch (Exception e) {
                problem = e.getMessage();
            }
            JSONObject view = answer;
            String said = problem;
            handler.post(() -> {
                asking = false;
                try {
                    if (view != null) draw(view);
                } catch (JSONException e) {
                    note.setText(e.toString());
                }
                if (said != null) note.setText(Lang.t(said));
                if (view != null && view.optBoolean("close")) {
                    close.run();
                    return;
                }
                handler.removeCallbacks(refresh);
                handler.postDelayed(refresh, 1500);
            });
        });
    }

    // Drawing --------------------------------------------------------------------------

    private void draw(JSONObject view) throws JSONException {
        String text = view.toString();
        if (text.equals(drawn)) return;
        drawn = text;
        Context context = getContext();
        note.setText(Lang.t(view.getString("note")));
        Ui.enable(undo, view.getBoolean("undo"));

        String now = "";
        tabs.removeAllViews();
        JSONArray names = view.getJSONArray("tabs");
        for (int i = 0; i < names.length(); i++) {
            JSONArray one = names.getJSONArray(i);
            String key = one.getString(0);
            boolean on = one.getBoolean(2);
            if (on) now = key;
            TextView button = Ui.button(context, one.getString(1), on ? Ui.GREEN : Ui.KEY, () -> press(new JSONArray().put("tab").put(key)));
            button.setSelected(on);
            LayoutParams params = spaced();
            if (i == 0) params.setMarginStart(0);
            tabs.addView(button, params);
        }

        int y = now.equals(tab) ? scroll.getScrollY() : 0;
        tab = now;
        rows.removeAllViews();
        JSONArray list = view.getJSONArray("rows");
        for (int i = 0; i < list.length(); i++) {
            LayoutParams params = new LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT);
            params.bottomMargin = Ui.dp(context, 6);
            rows.addView(row(list.getJSONObject(i)), params);
        }
        scroll.post(() -> scroll.scrollTo(0, y));
    }

    private View row(JSONObject row) throws JSONException {
        Context context = getContext();
        String kind = row.getString("kind"), label = row.getString("label"), sub = row.getString("sub"), value = row.getString("value");
        JSONArray buttons = row.getJSONArray("buttons"), cells = row.getJSONArray("cells"), entry = row.optJSONArray("entry");
        LinearLayout whole = column();
        int pad = Ui.dp(context, 10);
        if (kind.isEmpty()) whole.setBackground(Ui.box(context, Ui.CARD, 8));

        LinearLayout line = new LinearLayout(context);
        line.setGravity(Gravity.CENTER_VERTICAL);
        whole.addView(line);
        LinearLayout words = new LinearLayout(context);
        words.setGravity(Gravity.CENTER_VERTICAL);
        words.setPadding(pad, Ui.dp(context, 6), pad, Ui.dp(context, 6));
        if (kind.isEmpty()) words.setMinimumHeight(Ui.dp(context, 48));
        String picture = row.optString("picture");
        if (!picture.isEmpty() && !row.isNull("picture")) {
            byte[] data = Base64.decode(picture, Base64.DEFAULT);
            ImageView image = new ImageView(context);
            image.setImageBitmap(BitmapFactory.decodeByteArray(data, 0, data.length));
            image.setAdjustViewBounds(true);
            LayoutParams params = new LayoutParams(Ui.dp(context, 120), LayoutParams.WRAP_CONTENT);
            params.setMarginEnd(pad);
            words.addView(image, params);
        }
        LinearLayout left = column();
        TextView title = Ui.text(context, label, kind.equals("dim") ? 14 : 16, kind.equals("dim") ? Ui.DIM : Ui.TEXT);
        if (kind.equals("head")) Ui.bold(title);
        boolean table = cells.length() > 0;
        if (!label.isEmpty() && !table) left.addView(title);
        if (!sub.isEmpty()) left.addView(Ui.text(context, sub, 13, Ui.DIM));
        words.addView(left, new LayoutParams(0, LayoutParams.WRAP_CONTENT, 1));
        if (!value.isEmpty()) {
            TextView shown = Ui.bold(Ui.text(context, value, 16, entry == null ? Ui.TEXT : Ui.LIGHT_GREEN));
            shown.setTextAlignment(TEXT_ALIGNMENT_VIEW_END);
            shown.setMaxWidth(Ui.dp(context, 220));
            words.addView(shown, spaced());
        }
        if (entry != null) {
            Ui.press(words, Ui.KEY, () -> type(label, sub, entry));
            words.setContentDescription(Lang.t(label) + ", " + Lang.t(value) + ", " + Lang.t("tap to change"));
        }
        boolean named = !table && (!label.isEmpty() || !value.isEmpty());
        if (named) line.addView(words, new LayoutParams(0, LayoutParams.WRAP_CONTENT, 1));

        if (buttons.length() > 0) {
            Ui.Flow flow = new Ui.Flow(context);
            for (int i = 0; i < buttons.length(); i++) flow.addView(button(label, buttons.getJSONObject(i)));
            // Many buttons get a line of their own.
            boolean below = !named || buttons.length() > 4 || buttons.length() > 2 && getResources().getConfiguration().screenWidthDp < 500;
            flow.setPaddingRelative(below ? pad : Ui.dp(context, 6), below && named ? 0 : Ui.dp(context, named ? 4 : 8), Ui.dp(context, 6), Ui.dp(context, below ? 8 : 4));
            (below ? whole : line).addView(flow, new LayoutParams(below ? LayoutParams.MATCH_PARENT : LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT));
        }
        if (table) {
            LinearLayout across = new LinearLayout(context);
            // The name stands before the cells, so that the cells of all rows line up.
            across.setPadding(pad, Ui.dp(context, 4), pad, Ui.dp(context, 4));
            across.setBaselineAligned(false);
            title.setGravity(Gravity.CENTER_VERTICAL);
            across.addView(title, new LayoutParams(Ui.dp(context, 84), LayoutParams.MATCH_PARENT));
            for (int i = 0; i < cells.length(); i++) {
                JSONArray cell = cells.getJSONArray(i);
                TextView one = Ui.text(context, cell.getString(0), 12, Ui.TEXT);
                one.setPadding(Ui.dp(context, 6), Ui.dp(context, 4), Ui.dp(context, 6), Ui.dp(context, 4));
                if (!cell.getString(0).isEmpty()) one.setBackground(Ui.box(context, cell.getBoolean(1) ? Ui.GREEN : Ui.KEY, 6));
                LayoutParams params = new LayoutParams(0, LayoutParams.MATCH_PARENT, 1);
                params.setMarginStart(Ui.dp(context, 4));
                across.addView(one, params);
            }
            whole.addView(across);
        }
        return whole;
    }

    private View button(String row, JSONObject button) throws JSONException {
        String label = button.getString("label");
        JSONArray action = button.getJSONArray("do");
        String question = button.isNull("ask") ? null : button.getString("ask");
        TextView view = Ui.button(getContext(), label, button.getBoolean("on") ? Ui.GREEN : Ui.KEY,
                () -> {
                    if (question == null) press(action);
                    else confirm(question, label, action);
                });
        view.setSelected(button.getBoolean("on"));
        view.setContentDescription(row.isEmpty() ? Lang.t(label) : Lang.t(row) + ": " + Lang.t(label));
        Ui.enable(view, !button.getBoolean("off"));
        return view;
    }

    // Typing and questions, in place of the rows -------------------------------------------

    private void type(String label, String sub, JSONArray entry) {
        Context context = getContext();
        EditText field = new EditText(context);
        boolean number = "number".equals(entry.optString(2));
        field.setText(entry.optString(1));
        field.setHint(Lang.t(number ? "New value" : "Type here"));
        field.setTextColor(Ui.TEXT);
        field.setHintTextColor(Ui.DIM);
        field.setTextSize(18);
        field.setSingleLine();
        field.setSelectAllOnFocus(true);
        field.setInputType(number ? InputType.TYPE_CLASS_NUMBER | InputType.TYPE_NUMBER_FLAG_SIGNED | InputType.TYPE_NUMBER_FLAG_DECIMAL
                : InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        // Without this the keyboard hides the whole game when the phone is sideways.
        field.setImeOptions(EditorInfo.IME_FLAG_NO_EXTRACT_UI | EditorInfo.IME_FLAG_NO_FULLSCREEN | EditorInfo.IME_ACTION_DONE);
        Runnable done = () -> {
            hideForm(field);
            try {
                JSONArray action = new JSONArray(entry.getJSONArray(0).toString());
                press(action.put(field.getText().toString()));
            } catch (JSONException e) {
                note.setText(e.toString());
            }
        };
        field.setOnEditorActionListener((v, id, event) -> {
            done.run();
            return true;
        });
        form.removeAllViews();
        form.addView(Ui.bold(Ui.text(context, label, 16, Ui.TEXT)));
        if (!sub.isEmpty()) form.addView(Ui.text(context, sub, 13, Ui.DIM));
        LinearLayout line = new LinearLayout(context);
        line.setGravity(Gravity.CENTER_VERTICAL);
        line.addView(field, new LayoutParams(0, LayoutParams.WRAP_CONTENT, 1));
        line.addView(Ui.button(context, "OK", Ui.GREEN, done), spaced());
        line.addView(Ui.button(context, "Cancel", Ui.KEY, () -> hideForm(field)), spaced());
        form.addView(line);
        showForm();
        field.requestFocus();
        field.postDelayed(() -> context.getSystemService(InputMethodManager.class).showSoftInput(field, 0), 100);
    }

    private void confirm(String question, String label, JSONArray action) {
        Context context = getContext();
        form.removeAllViews();
        form.addView(Ui.text(context, question, 16, Ui.TEXT));
        Ui.Flow line = new Ui.Flow(context);
        line.setPadding(0, Ui.dp(context, 12), 0, 0);
        line.addView(Ui.button(context, label, Ui.GREEN, () -> {
            hideForm(null);
            press(action);
        }));
        line.addView(Ui.button(context, "Cancel", Ui.KEY, () -> hideForm(null)));
        form.addView(line);
        showForm();
    }

    private void showForm() {
        note.setText("");
        scroll.setVisibility(GONE);
        form.setVisibility(VISIBLE);
    }

    private void hideForm(View field) {
        if (field != null) getContext().getSystemService(InputMethodManager.class).hideSoftInputFromWindow(field.getWindowToken(), 0);
        form.setVisibility(GONE);
        scroll.setVisibility(VISIBLE);
    }

    /** The back key closes what is open: first the form, then the panel. */
    @Override
    public boolean dispatchKeyEvent(android.view.KeyEvent event) {
        if (event.getKeyCode() != android.view.KeyEvent.KEYCODE_BACK) return super.dispatchKeyEvent(event);
        if (event.getAction() == android.view.KeyEvent.ACTION_UP) {
            if (form.getVisibility() == VISIBLE) hideForm(form);
            else close.run();
        }
        return true;
    }
}
