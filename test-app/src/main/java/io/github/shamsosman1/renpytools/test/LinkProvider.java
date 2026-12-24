package io.github.shamsosman1.renpytools.test;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;

import org.json.JSONException;

/** Where a game's connector reports to. It works without the internet permission. */
public final class LinkProvider extends ContentProvider {

    /**
     * Lets a game reach this provider, which also makes this app visible to it. Lasts until the
     * phone restarts, so it is done again each time the app or the bubble starts.
     */
    static void allow(Context context) {
        Uri uri = Uri.parse("content://" + context.getPackageName() + ".link");
        for (Game game : Game.ALL) {
            if (context.getPackageManager().getLaunchIntentForPackage(game.id) != null) {
                context.grantUriPermission(game.id, uri, Intent.FLAG_GRANT_READ_URI_PERMISSION);
            }
        }
    }

    @Override
    public Bundle call(String method, String arg, Bundle extras) {
        // Android checks that this name really belongs to the caller.
        Game game = Game.of(getCallingPackage());
        if (game == null) throw new SecurityException("Not a game this app knows");
        if (!"poll".equals(method)) throw new IllegalArgumentException(method);
        try {
            Bundle answer = new Bundle();
            answer.putString("json", game.exchange(arg));
            return answer;
        } catch (JSONException e) {
            throw new IllegalArgumentException(e.toString());
        }
    }

    @Override
    public boolean onCreate() {
        return true;
    }

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] args, String order) {
        return null;
    }

    @Override
    public String getType(Uri uri) {
        return null;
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
