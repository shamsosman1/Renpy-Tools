package io.github.shamsosman1.renpytools;

import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageInstaller;
import android.os.Handler;
import android.os.Looper;
import android.os.SystemClock;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.Files;

/** Newer versions of this app, from its page on GitHub. Not for the UI thread. */
final class Updates {

    private static final long HOUR = 3_600_000;
    /** What look() found, or null. */
    static volatile Updates found;
    private static long looked = -HOUR;

    final String version;
    final String notes;
    private final String url;

    private Updates(String version, String notes, String url) {
        this.version = version;
        this.notes = notes;
        this.url = url;
    }

    /** Looks for a new version and new editors. Returns the games with a new editor. */
    static String look() throws Exception {
        found = newest();
        return Editors.refresh();
    }

    /** When the app opens, and once an hour at most. Without internet it says nothing. */
    static void lookQuietly() {
        long now = SystemClock.elapsedRealtime();
        if (now - looked < HOUR) return;
        looked = now;
        new Thread(() -> {
            try {
                String editors = look();
                if (!editors.isEmpty() || found != null) new Handler(Looper.getMainLooper()).post(() -> Page.news(editors));
            } catch (Exception e) {
                App.log("updates: " + e.getMessage());
            }
        }, "updates").start();
    }

    /** The newest version, or null when this is it. */
    private static Updates newest() throws Exception {
        JSONObject release = new JSONObject(new String(Web.get(Web.LATEST, 1 << 20), StandardCharsets.UTF_8));
        String version = release.getString("tag_name").replaceFirst("^v", "");
        if (compare(version, BuildConfig.VERSION_NAME) <= 0) return null;
        JSONArray files = release.getJSONArray("assets");
        for (int i = 0; i < files.length(); i++) {
            JSONObject file = files.getJSONObject(i);
            if (file.getString("name").endsWith(".apk")) {
                return new Updates(version, release.optString("body"), file.getString("browser_download_url"));
            }
        }
        return null;
    }

    /** Compares "0.10" and "0.9" as numbers. */
    static int compare(String a, String b) {
        String[] x = a.split("\\."), y = b.split("\\.");
        for (int i = 0; i < Math.max(x.length, y.length); i++) {
            int m = i < x.length ? number(x[i]) : 0, n = i < y.length ? number(y[i]) : 0;
            if (m != n) return Integer.compare(m, n);
        }
        return 0;
    }

    private static int number(String part) {
        String digits = part.replaceAll("\\D.*", "");
        return digits.isEmpty() ? 0 : Integer.parseInt(digits);
    }

    /** Downloads it and hands it to Android, which asks the user and refuses an app signed with another key. */
    void install(Context context) throws Exception {
        File file = new File(context.getCacheDir(), "update.apk");
        try (FileOutputStream out = new FileOutputStream(file)) {
            out.write(Web.get(url, 200 << 20));
        }
        PackageInfo info = context.getPackageManager().getPackageArchiveInfo(file.getPath(), 0);
        if (info == null || !info.packageName.equals(context.getPackageName())) throw new Exception("The download is damaged. Try again.");
        PackageInstaller installer = context.getPackageManager().getPackageInstaller();
        PackageInstaller.SessionParams params = new PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL);
        params.setAppPackageName(context.getPackageName());
        try (PackageInstaller.Session session = installer.openSession(installer.createSession(params))) {
            try (OutputStream out = session.openWrite("app", 0, file.length())) {
                Files.copy(file.toPath(), out);
                session.fsync(out);
            }
            Intent back = new Intent(context, MainActivity.class).setAction(MainActivity.INSTALL);
            session.commit(PendingIntent.getActivity(context, 1, back, PendingIntent.FLAG_UPDATE_CURRENT | PendingIntent.FLAG_MUTABLE).getIntentSender());
        } finally {
            file.delete();
        }
    }
}
