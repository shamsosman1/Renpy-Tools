package io.github.shamsosman1.renpytools.test;

import android.os.SystemClock;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.util.ArrayList;
import java.util.List;

/** A game, and what its connector last said. Used from several threads. */
final class Game {

    static final Game[] ALL = {
            new Game("com.kompasproductions.summertimesaga", "Summertime Saga", "Cash", "saga.cast.anon.cash"),
            new Game("org.silverstudiogames.wts", "Witch Trainer Silver", "Gold", "store.states.env.gold"),
    };

    final String id;
    final String name;
    final String label;
    final String path;

    private final List<JSONObject> commands = new ArrayList<>();
    private final JSONObject results = new JSONObject();
    private JSONObject last = new JSONObject();
    private long seen;
    private int nextId;

    private Game(String id, String name, String label, String path) {
        this.id = id;
        this.name = name;
        this.label = label;
        this.path = path;
    }

    static Game of(String id) {
        for (Game game : ALL) if (game.id.equals(id)) return game;
        return null;
    }

    /** The game that is connected right now, or null. */
    static Game active() {
        for (Game game : ALL) if (game.connected()) return game;
        return null;
    }

    synchronized boolean connected() {
        return seen != 0 && SystemClock.elapsedRealtime() - seen < 2000;
    }

    /** The watched value, or null when no game is loaded. */
    synchronized Object value() {
        JSONObject values = last.optJSONObject("values");
        return values == null || values.isNull(path) ? null : values.opt(path);
    }

    /** Goes up while the game's main loop runs. */
    synchronized long ticks() {
        return last.optLong("ticks");
    }

    /** Takes in a report from the game and returns what the game has to do. */
    synchronized String exchange(String report) throws JSONException {
        last = new JSONObject(report);
        seen = SystemClock.elapsedRealtime();
        JSONArray done = last.getJSONArray("results");
        for (int i = 0; i < done.length(); i++) {
            JSONObject result = done.getJSONObject(i);
            results.put(result.getString("id"), result);
        }
        notifyAll();
        String answer = new JSONObject()
                .put("watch", new JSONArray().put(path))
                .put("commands", new JSONArray(commands))
                .toString();
        commands.clear();
        return answer;
    }

    /** Has the game do something and waits for its answer. Not for the UI thread. */
    synchronized Object ask(String op, Object... args) throws Exception {
        String id = String.valueOf(++nextId);
        commands.add(new JSONObject().put("id", id).put("op", op).put("args", new JSONArray(args)));
        long end = SystemClock.elapsedRealtime() + 15000;
        while (!results.has(id)) {
            long left = end - SystemClock.elapsedRealtime();
            if (left <= 0) throw new Exception(name + " did not answer. Is it open?");
            wait(left);
        }
        JSONObject result = (JSONObject) results.remove(id);
        if (!result.getBoolean("ok")) throw new Exception(name + ": " + result.get("value"));
        return result.opt("value");
    }
}
