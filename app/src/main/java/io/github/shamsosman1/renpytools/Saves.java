package io.github.shamsosman1.renpytools;

import android.content.Context;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.file.attribute.FileTime;
import java.text.SimpleDateFormat;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collection;
import java.util.Collections;
import java.util.Date;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

import org.json.JSONArray;

/** Copies of a game's saves, one zip file each. They stay on the phone. Not for the UI thread. */
final class Saves {

    private static final String SHARED = "renpytools_saves/";

    static File folder(Game game) {
        return new File(App.context.getExternalFilesDir("backups"), game.id);
    }

    /** Newest first. */
    static List<File> backups(Game game) {
        File[] files = folder(game).listFiles((dir, name) -> name.endsWith(".zip"));
        if (files == null) return new ArrayList<>();
        Arrays.sort(files, Collections.reverseOrder());
        return new ArrayList<>(Arrays.asList(files));
    }

    /** Some games lock their saves so that only they can read them. Those have to make the copy themselves. */
    private static boolean locked(Game game) throws Exception {
        Map<String, long[]> saves = GameFiles.list(game, "saves");
        if (saves == null || saves.isEmpty()) return false;
        for (long[] file : saves.values()) if (file[0] < 0) return true;
        return false;
    }

    /** There is nothing to back up. */
    static final class None extends Exception {
        None(Game game) {
            super(game.name + " has no saves yet.");
        }
    }

    /** A backup before something that could harm the saves. Without saves, there is nothing to lose. */
    static void keep(Context context, Game game, String why) throws Exception {
        try {
            backUp(context, game, why);
        } catch (None nothing) {
            App.log(nothing.getMessage());
        }
    }

    /** Returns the new backup. `why` becomes part of its name. */
    static File backUp(Context context, Game game, String why) throws Exception {
        String from = "saves";
        boolean locked = locked(game);
        if (locked) {
            game.open(context);
            game.ask("copy_saves");
            from = SHARED + "out";
        }
        Map<String, long[]> files = GameFiles.list(game, from);
        if (files == null || files.isEmpty()) throw new None(game);
        File folder = folder(game);
        if (!folder.isDirectory() && !folder.mkdirs()) throw new IOException("Cannot create " + folder);
        String name = new SimpleDateFormat("yyyy-MM-dd HH.mm.ss", Locale.ROOT).format(new Date()) + why + ".zip";
        File part = new File(folder, name + ".part");
        try {
            try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(part))) {
                for (Map.Entry<String, long[]> file : files.entrySet()) {
                    byte[] data = GameFiles.get(game, from + "/" + file.getKey());
                    if (data.length != file.getValue()[0]) throw new IOException("Could not read all of " + file.getKey());
                    ZipEntry entry = new ZipEntry(file.getKey());
                    entry.setLastModifiedTime(FileTime.fromMillis(file.getValue()[1]));
                    zip.putNextEntry(entry);
                    zip.write(data);
                }
            }
            File done = new File(folder, name);
            if (!part.renameTo(done)) throw new IOException("Cannot name the backup " + done);
            App.log(game.name + ": " + files.size() + " files backed up to " + done);
            return done;
        } finally {
            part.delete();
            if (locked) game.ask("clear_shared");
        }
    }

    /** The saves in a backup. The game's settings are in the backup too, but are not offered. */
    static List<String> saves(File backup) throws IOException {
        List<String> names = new ArrayList<>();
        try (ZipFile zip = new ZipFile(backup)) {
            for (ZipEntry entry : Collections.list(zip.entries())) {
                if (entry.getName().matches("[^/\\\\]+\\.save")) names.add(entry.getName());
            }
        }
        Collections.sort(names);
        return names;
    }

    /** "1-6-LT1.save" is page 1, slot 6. */
    static String title(String save) {
        String slot = save.replaceFirst("-LT\\d+\\.save$", "").replaceFirst("\\.save$", "");
        if (slot.matches("\\d+-\\d+")) return "Page " + slot.replace("-", ", slot ");
        if (slot.startsWith("auto-")) return "Autosave " + slot.substring(5);
        if (slot.startsWith("quick-")) return "Quick save " + slot.substring(6);
        if (slot.startsWith("renpytools-")) return "Time machine " + slot.substring(11);
        if (slot.startsWith("_reload-")) return "Where the game was closed (" + slot.substring(8) + ")";
        return slot;
    }

    /** Puts saves from a backup back over those the game has now. Saves that are not in it stay. */
    static String restore(Context context, Game game, File backup, Collection<String> names) throws Exception {
        boolean locked = locked(game);
        if (GameFiles.list(game, "saves") == null) throw new Exception("Open " + game.name + " once first, so that it makes its save folder.");
        keep(context, game, " (before a restore)");
        if (locked) game.open(context);
        String to = locked ? SHARED + "in/" : "saves/";
        try (ZipFile zip = new ZipFile(backup)) {
            for (String name : names) {
                ZipEntry entry = zip.getEntry(name);
                GameFiles.put(game, to + name, App.all(zip.getInputStream(entry), 256 << 20));
                GameFiles.setTime(game, to + name, entry.getLastModifiedTime().toMillis());
            }
        }
        if (locked) game.ask("put_saves", new JSONArray(names));
        else if (game.connected()) game.ask("put_saves", new JSONArray());
        App.log(game.name + ": restored " + names + " from " + backup.getName());
        return names.size() == 1 ? title(names.iterator().next()) + " is restored." : names.size() + " saves are restored.";
    }

    /** Takes in a backup file from somewhere else on the phone, after a look inside. */
    static void add(Game game, java.io.InputStream in) throws Exception {
        File part = File.createTempFile("backup", ".part", App.context.getCacheDir());
        try {
            java.nio.file.Files.copy(in, part.toPath(), java.nio.file.StandardCopyOption.REPLACE_EXISTING);
            add(game, part, " (added from a file)");
        } finally {
            part.delete();
        }
    }

    /** Copies a file with saves into the list. `why` becomes part of its name. Returns how many saves are in it. */
    static int add(Game game, File from, String why) throws Exception {
        int saves = 0;
        try {
            saves = saves(from).size();
        } catch (java.util.zip.ZipException e) {
            // Not a zip file at all.
        }
        if (saves == 0) throw new Exception("There are no saves in this file.");
        File folder = folder(game);
        if (!folder.isDirectory() && !folder.mkdirs()) throw new IOException("Cannot create " + folder);
        String name = new SimpleDateFormat("yyyy-MM-dd HH.mm.ss", Locale.ROOT).format(new Date()) + why + ".zip";
        java.nio.file.Files.copy(from.toPath(), new File(folder, name).toPath());
        return saves;
    }
}
