package io.github.shamsosman1.renpytools;

import android.content.Intent;
import android.net.Uri;
import android.provider.Settings;

/** What the user can set for the whole app. */
public final class SettingsActivity extends Page {

    private static Updates update;

    @Override
    void build() {
        title("Settings");
        card("Language");
        text("The app and the panel over the game use this language. Names that come from a game stay as they are, and the voices speak English.");
        language("", "Same as the phone");
        for (int i = 0; i < Lang.CODES.length; i++) language(Lang.CODES[i], Lang.NAMES[i]);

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

    private void language(String code, String name) {
        boolean on = Lang.chosen().equals(code);
        button(name, on, () -> {
            Lang.choose(code);
            recreate();
        }).setSelected(on);
    }
}
