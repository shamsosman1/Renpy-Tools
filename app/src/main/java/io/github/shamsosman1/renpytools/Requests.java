package io.github.shamsosman1.renpytools;

import android.annotation.SuppressLint;
import android.content.Context;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.provider.Settings;

import org.json.JSONObject;

import java.nio.charset.StandardCharsets;
import java.time.LocalDate;

/**
 * Asks for an editor for a game that has none. The app has no key for GitHub, because anyone could
 * take it out. So the request goes to a public topic of ntfy.sh, and tools/requests.py in the repo
 * makes an issue of it.
 */
final class Requests {

    private static final String TOPIC = "https://ntfy.sh/renpy-tools-editor-requests";
    static final int NOTES = 500;

    private static SharedPreferences sent() {
        return App.context.getSharedPreferences("requests", Context.MODE_PRIVATE);
    }

    /** The day this phone asked for an editor for this game, or null. */
    static String sent(Game game) {
        return sent().getString(game.id, null);
    }

    @SuppressLint("HardwareIds")
    static void send(Game game, String notes) throws Exception {
        String version = "";
        try {
            version = App.context.getPackageManager().getPackageInfo(game.id, 0).versionName;
        } catch (PackageManager.NameNotFoundException e) {
            App.log(game.id + " is gone");
        }
        // The same for this phone and this game, also after installing the app again. It says
        // nothing about the phone, and is another one for each game.
        String phone = Settings.Secure.getString(App.context.getContentResolver(), Settings.Secure.ANDROID_ID);
        String id = App.sha256((phone + "/" + game.id).getBytes(StandardCharsets.UTF_8)).substring(0, 16);
        JSONObject request = new JSONObject().put("id", id).put("package", game.id).put("game", game.name).put("version", version)
                .put("renpy", game.said("renpy")).put("app", BuildConfig.VERSION_NAME).put("notes", notes);
        Web.post(TOPIC, request.toString().getBytes(StandardCharsets.UTF_8));
        sent().edit().putString(game.id, LocalDate.now().toString()).apply();
    }
}
