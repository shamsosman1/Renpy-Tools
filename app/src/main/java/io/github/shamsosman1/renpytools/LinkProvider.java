package io.github.shamsosman1.renpytools;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.database.Cursor;
import android.database.MatrixCursor;
import android.net.Uri;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.provider.OpenableColumns;

import org.json.JSONException;
import org.json.JSONObject;

import java.io.File;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.util.List;

/** Where a game's connector reports to. It works without the internet permission. */
public final class LinkProvider extends ContentProvider {

    /**
     * Lets the games the user added reach this provider and the voices, which also makes this app visible to them.
     * Lasts until the phone restarts or the game is force-closed, so it is done again each time
     * the app is opened.
     */
    static void allow(Context context) {
        for (Game game : Game.installed(context)) {
            if (!game.added()) continue;
            context.grantUriPermission(game.id, uri(), Intent.FLAG_GRANT_READ_URI_PERMISSION);
            // "Prefix" also covers the addresses below this one: each line of speech has its own.
            context.grantUriPermission(game.id, VoiceProvider.uri(), Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_GRANT_PREFIX_URI_PERMISSION);
        }
    }

    /** Takes the access of a game away again. */
    static void forbid(Context context, Game game) {
        for (Uri uri : new Uri[]{uri(), VoiceProvider.uri()}) context.revokeUriPermission(game.id, uri, Intent.FLAG_GRANT_READ_URI_PERMISSION);
    }

    private static Uri uri() {
        return Uri.parse("content://" + BuildConfig.APPLICATION_ID + ".link");
    }

    @Override
    public Bundle call(String method, String arg, Bundle extras) {
        // Android checks that this name really belongs to the caller.
        Game game = Game.of(getContext(), getCallingPackage());
        if (game == null || !game.added()) throw new SecurityException("Not a game this app knows");
        if (!"poll".equals(method)) throw new IllegalArgumentException(method);
        try {
            Bundle answer = new Bundle();
            answer.putString("json", game.exchange(new JSONObject(arg)));
            // Also when the game was opened without this app.
            BubbleService.wake(getContext());
            return answer;
        } catch (JSONException e) {
            throw new IllegalArgumentException(e.toString());
        }
    }

    @Override
    public boolean onCreate() {
        return true;
    }

    // Sharing an editor file with another app, which gets access to that one file only. ----------

    static File shared(Context context, String name) throws IOException {
        File folder = new File(context.getCacheDir(), "share");
        if (!folder.isDirectory() && !folder.mkdirs()) throw new IOException("Cannot create " + folder);
        return new File(folder, name);
    }

    static Uri uriOf(Context context, File file) {
        return Uri.parse("content://" + context.getPackageName() + ".link/share/" + Uri.encode(file.getName()));
    }

    private File file(Uri uri) throws FileNotFoundException {
        List<String> path = uri.getPathSegments();
        if (path.size() != 2 || !path.get(0).equals("share") || path.get(1).contains("/") || path.get(1).startsWith(".")) throw new FileNotFoundException();
        return new File(new File(getContext().getCacheDir(), "share"), path.get(1));
    }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        return ParcelFileDescriptor.open(file(uri), ParcelFileDescriptor.MODE_READ_ONLY);
    }

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
        try {
            File file = file(uri);
            MatrixCursor cursor = new MatrixCursor(new String[]{OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE});
            cursor.addRow(new Object[]{file.getName(), file.length()});
            return cursor;
        } catch (FileNotFoundException e) {
            return null;
        }
    }

    @Override
    public String getType(Uri uri) {
        return "application/json";
    }

    @Override
    public Uri insert(Uri uri, ContentValues values) {
        return null;
    }

    @Override
    public int delete(Uri uri, String selection, String[] args) {
        return 0;
    }

    @Override
    public int update(Uri uri, ContentValues values, String selection, String[] args) {
        return 0;
    }
}
