package io.github.shamsosman1.renpytools;

/** What the user can set for the whole app. */
public final class SettingsActivity extends Page {

    @Override
    void build() {
        title("Settings");
        card("Language");
        text("The app and the panel over the game use this language. Names that come from a game stay as they are, and the voices speak English.");
        language("", "Same as the phone");
        for (int i = 0; i < Lang.CODES.length; i++) language(Lang.CODES[i], Lang.NAMES[i]);
    }

    private void language(String code, String name) {
        boolean on = Lang.chosen().equals(code);
        button(name, on, () -> {
            Lang.choose(code);
            recreate();
        }).setSelected(on);
    }
}
