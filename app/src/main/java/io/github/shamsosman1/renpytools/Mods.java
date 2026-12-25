package io.github.shamsosman1.renpytools;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.regex.Pattern;

/**
 * Files that were added to a game. Turning one off moves it out of the folder that the game
 * reads, so nothing is lost. What belongs to the game itself is inside its app, and never here.
 * Not for the UI thread.
 */
final class Mods {

    static final class Mod {
        /** Without the ending, because a script and its compiled copy belong together. */
        final String name;
        final boolean on;
        boolean blamed;
        final List<String> files = new ArrayList<>();

        Mod(String name, boolean on) {
            this.name = name;
            this.on = on;
        }
    }

    private static final String ON = "game/", OFF = "renpytools_off/";

    private static String key(String file) {
        return file.replaceFirst("(?i)\\.(rpymc?|rpyc?|rpa)$", "");
    }

    static List<Mod> all(Game game) throws Exception {
        Map<String, Mod> all = new TreeMap<>(String.CASE_INSENSITIVE_ORDER);
        // What Ren'Py wrote when the game last stopped with an error. It names scripts, but not the archive one came from.
        String blamed = text(game, "traceback.txt") + text(game, "errors.txt");
        for (String folder : new String[]{ON, OFF}) {
            Map<String, long[]> files = GameFiles.list(game, folder.substring(0, folder.length() - 1));
            if (files == null) continue;
            for (String file : files.keySet()) {
                String name = key(file);
                if (name.equals(file) || name.equals("zz_voices")) continue;
                Mod mod = all.computeIfAbsent(name, i -> new Mod(i, folder.equals(ON)));
                mod.files.add(file);
                mod.blamed |= mod.on && Pattern.compile("[\"/]game/" + Pattern.quote(name) + "\\.", Pattern.CASE_INSENSITIVE).matcher(blamed).find();
            }
        }
        return new ArrayList<>(all.values());
    }

    private static String text(Game game, String file) throws Exception {
        try {
            return new String(GameFiles.get(game, file), StandardCharsets.UTF_8);
        } catch (IllegalStateException e) {
            // It is not there, which is good.
            return "";
        }
    }

    static void turn(Game game, Mod mod) throws Exception {
        if (mod.on) GameFiles.put(game, OFF + "about.txt", "Mods that Renpy Tools turned off. The game does not read this folder.\n".getBytes(StandardCharsets.UTF_8));
        for (String file : mod.files) GameFiles.move(game, (mod.on ? ON : OFF) + file, (mod.on ? OFF : ON) + file);
    }
}
