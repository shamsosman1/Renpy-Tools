package io.github.shamsosman1.renpytools;

import android.content.ContentProviderClient;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.Context;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.text.InputFilter;
import android.text.InputType;
import android.view.Gravity;
import android.widget.EditText;
import android.widget.FrameLayout;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.File;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.List;

/** Everything about one game: adding it, its editors, and its saves. */
public final class GameActivity extends Page {

    private static final int DIALOG = android.R.style.Theme_DeviceDefault_Dialog_Alert;
    private Game game;
    /** Kept when sending fails, so that it does not have to be typed again. */
    private String notes = "";

    static Intent of(Context context, Game game) {
        return new Intent(context, GameActivity.class).putExtra("game", game.id);
    }

    @Override
    protected void onCreate(Bundle saved) {
        super.onCreate(saved);
        game = Game.of(this, getIntent().getStringExtra("game"));
        if (game == null) finish();
        else if (saved == null && getIntent().getData() != null) importEditor(getIntent().getData());
    }

    @Override
    void build() {
        if (game == null) return;
        title(game.name);
        if (!game.added()) {
            card("Add Renpy Tools to this game");
            text("This puts one small file into the game's folder. The game itself and your saves are not changed, and you can take it out again.");
            button("Add", true, () -> job("Adding…", () -> {
                Editors.addTo(game);
                return "Added. Close the game fully if it is open, then tap Play.";
            }));
            request();
            saves();
            return;
        }

        card(null);
        button("Play", true, () -> MainActivity.play(this, game));
        text("Load a save, then tap the green EDIT button that floats over the game.");
        if (Editors.outdated(game)) {
            text("This app brings a newer version of what is in the game.", Ui.WARN);
            button("Update the game's files", true, () -> job("Updating…", () -> {
                Editors.addTo(game);
                return "Updated. Close the game fully if it is open, then tap Play.";
            }));
        }

        editors();
        request();
        voices();
        saves();

        card("Remove");
        text("Takes our files out of the game. Backups of your saves stay in this app.");
        button("Remove Renpy Tools from this game", false, () -> ask("Remove it from " + game.name + "?", "Your saved values and imported editors for this game are deleted from this app too.",
                "Remove", () -> job("Removing…", () -> {
                    Editors.removeFrom(game);
                    return "Removed. Close the game fully if it is open.";
                })));
    }

    // Editors ------------------------------------------------------------------------

    private void editors() {
        card("Editors");
        JSONObject now = game.keptObject("editor"), official = Editors.official(game);
        if (now.length() > 0) {
            text((now.optBoolean("official") ? "Official editor: " : "Editor with code: ") + now.optString("name"), Ui.TEXT);
            button("Turn off " + now.optString("name"), false, () -> job("Turning off…", () -> {
                Editors.stopEditor(game);
                return "Turned off. The game notices the next time it starts.";
            }));
        }
        if (official != null && !now.optBoolean("official")) {
            text("There is an official editor for this game, made for version " + official.optString("made_for") + ".");
            button("Use the official editor", true, () -> job("Adding the editor…", () -> {
                Editors.useOfficial(game, official);
                return "Added. It starts the next time you open the game.";
            }));
        }
        if (official == null && now.length() == 0) text("There is no editor made for this game yet. You can still search for any value, change it, lock it and undo it.");
        JSONArray more = game.keptArray("editors");
        for (int i = 0; i < more.length(); i++) {
            String name = more.optJSONObject(i).optString("name");
            button("Remove " + name, false, () -> ask("Remove " + name + "?", "The editor is deleted from this app.", "Remove", () -> job("Removing…", () -> {
                Editors.dropImported(game, name);
                return name + " is removed.";
            })));
        }
        button("Import an editor from a file", false, () -> pick("*/*", this::importEditor));
        button("Share my values and presets", false, this::share);
    }

    /** For a game without an official editor: asks for one, once per phone and game. */
    private void request() {
        if (Editors.official(game) != null) return;
        card("Request an editor");
        String day = Requests.sent(game);
        if (day != null) {
            text("You asked for an editor for this game on " + day + ". When there is one, \"Look for updates\" on the first screen finds it.", Ui.LIGHT_GREEN);
            return;
        }
        text("Would you like an editor with buttons made for this game? You can ask for one, once for each game.");
        button("Request an editor", false, () -> {
            EditText field = new EditText(this);
            field.setText(notes);
            field.setHint(Lang.t("Your notes, if you like. For example: more money, skip a day, open all places"));
            field.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_MULTI_LINE | InputType.TYPE_TEXT_FLAG_CAP_SENTENCES);
            field.setMinLines(3);
            field.setMaxLines(8);
            field.setGravity(Gravity.TOP | Gravity.START);
            field.setFilters(new InputFilter[]{new InputFilter.LengthFilter(Requests.NOTES)});
            FrameLayout around = new FrameLayout(this);
            int gap = Ui.dp(this, 20);
            around.setPadding(gap, 0, gap, 0);
            around.addView(field);
            new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t("Request an editor"))
                    .setMessage(Lang.t("The name and version of the game and your notes are sent through ntfy.sh to this app's page on GitHub. Everyone can read them there, so write nothing personal."))
                    .setView(around).setNegativeButton(Lang.t("Cancel"), null).setPositiveButton(Lang.t("Send"), (d, w) -> {
                        notes = field.getText().toString().trim();
                        job("Sending…", () -> {
                            Requests.send(game, notes);
                            return "Sent. It shows up on the app's page within a few hours.";
                        });
                    }).show();
        });
    }

    private void importEditor(Uri file) {
        job("Reading the file…", () -> {
            JSONObject editor;
            try (InputStream in = getContentResolver().openInputStream(file)) {
                editor = Editors.parse(App.all(in, 4 << 20));
            }
            if (!editor.getString("package").equals(game.id)) throw new Exception("This editor is for another game: " + editor.getString("package"));
            handler.post(() -> confirm(editor));
            return null;
        });
    }

    private void confirm(JSONObject editor) {
        String name = editor.optString("name"), author = editor.optString("author");
        String about = (author.isEmpty() ? "" : "By " + author + ".\n\n") + (editor.has("code")
                ? "Careful: this editor contains program code. It runs inside the game, can do anything the game can, and can damage your saves. Only use it if you trust the person who made it.\n\nYour saves are backed up first. For some games, the game opens for that."
                : "This editor is a list of values, without program code.");
        ask("Add " + name + "?", about, editor.has("code") ? "I trust it, add it" : "Add", () -> job("Adding " + name + "…", () -> {
            if (!game.added()) Editors.addTo(game);
            String said = Editors.use(this, game, editor);
            if (editor.has("code")) comeBack();
            return said;
        }));
    }

    private void share() {
        job("Making the file…", () -> {
            byte[] data = Editors.export(game, "My values for " + game.name);
            File file = LinkProvider.shared(this, game.id + ".renpytools.json");
            Files.write(file.toPath(), data);
            Uri uri = LinkProvider.uriOf(this, file);
            Intent send = new Intent(Intent.ACTION_SEND).setType("application/json").putExtra(Intent.EXTRA_STREAM, uri).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            send.setClipData(ClipData.newRawUri(null, uri));
            handler.post(() -> go(Intent.createChooser(send, Lang.t("Share your values"))));
            return "The file has the names of your values and your presets, but no saves.";
        });
    }

    // Voices ---------------------------------------------------------------------------

    private void voices() {
        card("Voices");
        text("Reads the story aloud, with a voice for each character. The speech is made by a computer, on this phone: nothing is sent anywhere.");
        if (Voices.on(game)) {
            text("On. While someone talks, the game shows the buttons AUTO, VOICE and MORE. Under MORE you can choose another voice.", Ui.TEXT);
            button("Turn off voices", false, () -> job("Turning off the voices…", () -> {
                Voices.turnOff(game);
                return "Turned off. The game notices the next time it starts.";
            }));
        } else if (Voices.here()) {
            button("Turn on voices", false, () -> job("Turning on the voices…", () -> {
                Voices.turnOn(game);
                return "Turned on. It starts the next time you open the game.";
            }));
        } else {
            text("They need a download of " + Voices.MB + " MB, once for all games.");
            button("Download the voices", false, () -> ask("Download the voices?", Voices.MB + " MB from this app's page on GitHub. Use Wi-Fi if you can, and keep this screen open until it is done.", "Download",
                    () -> job("Downloading the voices…", () -> {
                        Voices.download(percent -> handler.post(() -> say("Downloading the voices: " + percent + "%")));
                        handler.post(() -> say("Preparing the voices for this phone…"));
                        // "Unstable", or an error in the voice engine would close the app as well.
                        try (ContentProviderClient voices = getContentResolver().acquireUnstableContentProviderClient(VoiceProvider.uri())) {
                            voices.call("prepare", null, null);
                        }
                        return "The voices are here. Now turn them on.";
                    })));
        }
    }

    // Saves ----------------------------------------------------------------------------

    private void saves() {
        card("Saves");
        text("Backups stay on this phone, inside this app.");
        button("Back up now", false, () -> job("Backing up. The game may open for this…", () -> {
            File made = Saves.backUp(this, game, "");
            comeBack();
            return "Backed up: " + Saves.saves(made).size() + " saves.";
        }));
        List<File> backups = Saves.backups(game);
        for (File backup : backups.subList(0, Math.min(10, backups.size()))) {
            button(Lang.t(name(backup)) + "  ·  " + String.format("%.1f MB", backup.length() / 1048576.0), false, () -> choose(backup));
        }
        if (backups.size() > 10) button("Older backups (" + (backups.size() - 10) + ")", false, () -> {
            String[] names = backups.stream().skip(10).map(GameActivity::name).map(Lang::t).toArray(String[]::new);
            new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t("Older backups")).setItems(names, (d, i) -> choose(backups.get(10 + i))).show();
        });
        button("Add a backup from a file", false, () -> pick("application/zip", file -> job("Reading the file…", () -> {
            try (InputStream in = getContentResolver().openInputStream(file)) {
                Saves.add(game, in);
            }
            return "The backup is in the list now.";
        })));
    }

    private static String name(File backup) {
        return backup.getName().replaceFirst("\\.zip$", "").replaceFirst("(\\d\\d)\\.(\\d\\d)\\.\\d\\d", "$1:$2");
    }

    private void choose(File backup) {
        String[] choices = {"Restore one save", "Restore all saves", "Copy this backup to another place", "Delete this backup"};
        new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t(name(backup))).setItems(Arrays.stream(choices).map(Lang::t).toArray(String[]::new), (d, which) -> {
            switch (which) {
                case 0 -> one(backup);
                case 1 -> job("Reading the backup…", () -> {
                    List<String> names = Saves.saves(backup);
                    handler.post(() -> restore(backup, names, "all " + names.size() + " saves"));
                    return null;
                });
                case 2 -> place("application/zip", game.name + " " + backup.getName(), to -> job("Copying…", () -> {
                    try (OutputStream out = getContentResolver().openOutputStream(to)) {
                        Files.copy(backup.toPath(), out);
                    }
                    return "Copied.";
                }));
                default -> ask("Delete this backup?", Lang.t(name(backup)) + "\n\n" + Lang.t("This cannot be undone."), "Delete", () -> job("Deleting…", () -> {
                    Files.delete(backup.toPath());
                    return "Deleted.";
                }));
            }
        }).show();
    }

    private void one(File backup) {
        job("Reading the backup…", () -> {
            List<String> names = Saves.saves(backup);
            handler.post(() -> new AlertDialog.Builder(this, DIALOG).setTitle(Lang.t("Which save?"))
                    .setItems(names.stream().map(Saves::title).map(Lang::t).toArray(String[]::new), (d, i) -> restore(backup, names.subList(i, i + 1), Saves.title(names.get(i)))).show());
            return null;
        });
    }

    private void restore(File backup, List<String> names, String what) {
        ask("Restore " + what + "?", "The saves in the game with the same place are replaced. The saves you have now are backed up first.", "Restore",
                () -> job("Restoring. The game may open for this…", () -> {
                    String said = Saves.restore(this, game, backup, names);
                    comeBack();
                    return said;
                }));
    }
}
