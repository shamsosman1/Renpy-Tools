package io.github.shamsosman1.renpytools;

import android.content.Context;
import android.content.Intent;
import android.content.SharedPreferences;
import android.content.pm.PackageManager;
import android.content.pm.ResolveInfo;
import android.os.SystemClock;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ConcurrentHashMap;

/** An installed Ren'Py game, what the user keeps for it, and what its connector last said. Used from several threads. */
final class Game {

    private static final Map<String, Game> KNOWN = new ConcurrentHashMap<>();

    final String id;
    final String name;

    /** Imported editors, the user's own values, and which of our files are in the game. Empty for a game that was not added. */
    private JSONObject kept;

    private final JSONArray commands = new JSONArray();
    private final JSONObject results = new JSONObject();
    private JSONObject last = new JSONObject();
    private final Set<String> pictures = new HashSet<>();
    private String session = "";
    private long seen;
    private long asked;
    private int nextId;

    private Game(String id, String name, JSONObject kept) {
        this.id = id;
        this.name = name;
        this.kept = kept;
    }

    private static SharedPreferences store() {
        return App.context.getSharedPreferences("games", Context.MODE_PRIVATE);
    }

    /** Every Ren'Py game on the phone. They all start with the same screen from Ren'Py itself. */
    static List<Game> installed(Context context) {
        PackageManager packages = context.getPackageManager();
        List<Game> found = new ArrayList<>();
        for (ResolveInfo app : packages.queryIntentActivities(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)) {
            if (!app.activityInfo.name.startsWith("org.renpy.android.")) continue;
            String id = app.activityInfo.packageName;
            Game game = KNOWN.computeIfAbsent(id, i -> new Game(i, app.loadLabel(packages).toString(), load(i)));
            if (!found.contains(game)) found.add(game);
        }
        found.sort((a, b) -> a.name.compareToIgnoreCase(b.name));
        return found;
    }

    private static JSONObject load(String id) {
        try {
            return new JSONObject(store().getString(id, "{}"));
        } catch (JSONException e) {
            return new JSONObject();
        }
    }

    static Game of(Context context, String id) {
        if (id == null) return null;
        if (!KNOWN.containsKey(id)) installed(context);
        return KNOWN.get(id);
    }

    /** The game that is connected right now, or null. */
    static Game active() {
        for (Game game : KNOWN.values()) if (game.connected()) return game;
        return null;
    }

    // What is kept -----------------------------------------------------------------

    synchronized boolean added() {
        return kept.length() > 0;
    }

    synchronized JSONObject keptObject(String key) {
        JSONObject value = kept.optJSONObject(key);
        return value == null ? new JSONObject() : value;
    }

    synchronized JSONArray keptArray(String key) {
        JSONArray value = kept.optJSONArray(key);
        return value == null ? new JSONArray() : value;
    }

    synchronized String kept(String key) {
        return kept.optString(key);
    }

    /** Null removes it. The game hears about it at once when it is open. */
    synchronized void keep(String key, Object value) {
        try {
            kept.put(key, value);
            commands.put(setup());
        } catch (JSONException e) {
            throw new IllegalArgumentException(e);
        }
        store().edit().putString(id, kept.toString()).apply();
    }

    synchronized void forget() {
        kept = new JSONObject();
        store().edit().remove(id).apply();
    }

    // The connection ---------------------------------------------------------------

    synchronized boolean connected() {
        return seen != 0 && SystemClock.elapsedRealtime() - seen < 2000;
    }

    /** True when a save is loaded, not in the main menu. */
    synchronized boolean running() {
        return last.optBoolean("running");
    }

    /** What the connector last said about the game: its Ren'Py version, and so on. */
    synchronized String said(String key) {
        return last.optString(key);
    }

    private JSONObject command(String op, Object... args) throws JSONException {
        JSONArray list = new JSONArray();
        for (Object arg : args) list.put(arg);
        return new JSONObject().put("id", String.valueOf(++nextId)).put("op", op).put("args", list);
    }

    private JSONObject setup() throws JSONException {
        return command("setup", keptArray("editors"), keptObject("mine"));
    }

    /** Takes in a report from the game and returns what the game has to do. */
    synchronized String exchange(JSONObject report) throws JSONException {
        last = report;
        seen = SystemClock.elapsedRealtime();
        if (!session.equals(report.getString("session"))) {
            // The game was started again. What was meant for the last run is void.
            session = report.getString("session");
            while (commands.length() > 0) commands.remove(0);
            commands.put(setup());
            pictures.clear();
            App.log(name + " connected: Ren'Py " + report.optString("renpy") + ", game " + report.optString("game"));
        }
        JSONArray taken = report.optJSONArray("pictures");
        for (int i = 0; taken != null && i < taken.length(); i++) {
            String path = taken.getString(i);
            // The game says it again until it hears that the app has the picture.
            if (pictures.add(path)) App.WORK.execute(() -> Pictures.fetch(this, path));
        }
        if (report.has("mine")) {
            kept.put("mine", report.getJSONObject("mine"));
            store().edit().putString(id, kept.toString()).apply();
        }
        JSONArray done = report.getJSONArray("results");
        for (int i = 0; i < done.length(); i++) {
            JSONObject result = done.getJSONObject(i);
            results.put(result.getString("id"), result);
        }
        notifyAll();
        String answer = new JSONObject()
                .put("commands", commands)
                .put("pause", SystemClock.elapsedRealtime() - asked < 2000 ? 0.02 : BubbleService.panelOpen ? 0.08 : 0.25)
                .toString();
        while (commands.length() > 0) commands.remove(0);
        return answer;
    }

    /** Has the game do something and waits for its answer. Not for the UI thread. */
    synchronized Object ask(String op, Object... args) throws Exception {
        JSONObject command = command(op, args);
        String id = command.getString("id");
        commands.put(command);
        asked = SystemClock.elapsedRealtime();
        long end = SystemClock.elapsedRealtime() + 15000;
        while (!results.has(id)) {
            long left = end - SystemClock.elapsedRealtime();
            if (left <= 0) throw new Exception(name + " did not answer. Is it open?");
            wait(left);
        }
        JSONObject result = (JSONObject) results.remove(id);
        // Answers nobody waits for, such as those to "setup".
        for (JSONArray names = results.names(); names != null && names.length() > 50; names = results.names()) results.remove(names.getString(0));
        if (!result.getBoolean("ok")) throw new Exception(name + ": " + result.get("value"));
        return result.opt("value");
    }

    /** Brings the game to the front, because a game in the background is paused and cannot answer. */
    void open(Context context) throws Exception {
        Intent intent = context.getPackageManager().getLaunchIntentForPackage(id);
        if (intent == null) throw new Exception(name + " is not installed any more.");
        LinkProvider.allow(context);
        // It can have gone to the background just now, so only a new report counts.
        synchronized (this) {
            seen = 0;
        }
        context.startActivity(intent.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        for (int i = 0; i < 450 && !connected(); i++) Thread.sleep(200);
        if (!connected()) throw new Exception(name + " did not connect. Close it fully, open it again and retry.");
    }
}
