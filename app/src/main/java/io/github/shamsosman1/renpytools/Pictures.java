package io.github.shamsosman1.renpytools;

import android.content.ContentResolver;
import android.content.ContentValues;
import android.net.Uri;
import android.os.Build;
import android.os.Environment;
import android.provider.MediaStore;
import android.util.Base64;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.OutputStream;

/** Puts the pictures that a game takes of itself with the user's other pictures. */
final class Pictures {

    private static final int CHUNK = 256 * 1024;

    /** Not for the UI thread. When it fails, the picture stays in the game's folder. */
    static void fetch(Game game, String path) {
        String name = path.substring(path.lastIndexOf('/') + 1);
        try {
            if (Build.VERSION.SDK_INT >= 29) {
                ContentResolver store = App.context.getContentResolver();
                ContentValues about = new ContentValues();
                about.put(MediaStore.MediaColumns.DISPLAY_NAME, name);
                about.put(MediaStore.MediaColumns.MIME_TYPE, "image/png");
                about.put(MediaStore.MediaColumns.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/Renpy Tools");
                about.put(MediaStore.MediaColumns.IS_PENDING, 1);
                Uri picture = store.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, about);
                if (picture == null) throw new IOException("no place for pictures");
                try (OutputStream out = store.openOutputStream(picture)) {
                    copy(game, path, out);
                } catch (Exception e) {
                    store.delete(picture, null, null);
                    throw e;
                }
                about.clear();
                about.put(MediaStore.MediaColumns.IS_PENDING, 0);
                store.update(picture, about, null, null);
            } else {
                // Older phones want a permission for the shared folder, but not for this one.
                try (OutputStream out = new FileOutputStream(new File(App.context.getExternalFilesDir(Environment.DIRECTORY_PICTURES), name))) {
                    copy(game, path, out);
                }
            }
            game.ask("picture_taken", path);
            game.ask("file_delete", path);
        } catch (Exception e) {
            App.log("picture stays in the game's folder: " + e);
        }
    }

    private static void copy(Game game, String path, OutputStream out) throws Exception {
        byte[] part;
        int at = 0;
        do {
            part = Base64.decode((String) game.ask("file_read", path, at, CHUNK), Base64.DEFAULT);
            out.write(part);
            at += part.length;
        } while (part.length == CHUNK);
        if (at == 0) throw new IOException("an empty picture");
    }
}
