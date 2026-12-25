package io.github.shamsosman1.renpytools;

import android.content.Intent;
import android.net.Uri;

/** What the user can set for the whole app. */
public final class SettingsActivity extends Page {

    @Override
    void build() {
        title("Settings");
        card("Language");
        text("The app and the panel over the game use this language. Names that come from a game stay as they are, and the voices speak English.");
        language("", "Same as the phone");
        for (int i = 0; i < Lang.CODES.length; i++) language(Lang.CODES[i], Lang.NAMES[i]);

        card("Updates");
        text("This is version " + BuildConfig.VERSION_NAME + ". The app looks for updates by itself when you open it. That asks GitHub, and sends nothing about you or your games.");
        Updates found = Updates.found;
        if (found != null) {
            text("Version " + found.version + " is available.\n" + found.notes, Ui.TEXT);
            installButton(found);
        }
        button("Look for updates", false, () -> job("Looking for updates…", () -> newEditors(Updates.look())
                + (Updates.found == null ? "The app is up to date." : "There is a new version of the app.")));

        card("Make your own tool");
        text("The code of this app is free for everyone. The guide shows how to make an editor for your game, or an app of your own.");
        button("Open the guide", false, () -> go(new Intent(Intent.ACTION_VIEW, Uri.parse(Web.GUIDE))));
    }

    private void language(String code, String name) {
        boolean on = Lang.chosen().equals(code);
        button(name, on, () -> {
            Lang.choose(code);
            recreate();
        }).setSelected(on);
    }
}
