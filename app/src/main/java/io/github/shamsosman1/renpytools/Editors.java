package io.github.shamsosman1.renpytools;

import android.content.Context;
import android.content.SharedPreferences;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.List;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** The connector and the editors, and putting them into games. Mostly not for the UI thread. */
final class Editors {

    private static final String FOLDER = "game/renpytools/";
    private static final String LINK = "zz_renpytools_link.rpy";
    private static final String TOOLS = "zz_renpytools_tools.rpy";
    private static final String EDITOR = "zz_renpytools_editor.rpy";
    /** The highest version of the file format that this app understands. */
    private static final int FORMAT = 1;

    // The connector ----------------------------------------------------------------

    /** Adds the connector, and the official editor when there is one. Also updates both. */
    static void addTo(Game game) throws Exception {
        put(game, LINK, App.asset(LINK));
        put(game, TOOLS, App.asset(TOOLS));
        game.keep("link", brought());
        // From now on the game can do this itself.
        game.keep("files", "yes");
        JSONObject official = official(game);
        JSONObject now = game.keptObject("editor");
        if (official != null && (now.length() == 0 || now.optBoolean("official"))) useOfficial(game, official);
        if (Voices.on(game)) Voices.turnOn(game);
        LinkProvider.allow(App.context);
    }

    private static String brought() throws Exception {
        return App.sha256(App.asset(LINK)) + App.sha256(App.asset(TOOLS));
    }

    /** True when this app brings a newer connector or official editor than the game has. */
    static boolean outdated(Game game) {
        try {
            if (!brought().equals(game.kept("link")) || Voices.outdated(game)) return true;
            JSONObject official = official(game), now = game.keptObject("editor");
            return official != null && now.optBoolean("official") && now.optInt("version") < official.getInt("version");
        } catch (Exception e) {
            return true;
        }
    }

    /** True when the game runs an editor of somebody else instead of the official one. Only the user replaces it. */
    static boolean own(Game game) {
        JSONObject now = game.keptObject("editor");
        return now.length() > 0 && !now.optBoolean("official");
    }

    /** True when an official editor came out after the user chose one of somebody else. */
    static boolean newer(Game game) {
        JSONObject official = official(game);
        return official != null && own(game) && game.keptObject("editor").optInt("over") < official.optInt("version");
    }

    /** Updates these games and says what became of each. One that cannot be updated now does not stop the others. */
    static String updateAll(List<Game> games) throws Exception {
        List<String> done = new ArrayList<>(), said = new ArrayList<>();
        for (Game game : games) {
            try {
                addTo(game);
                done.add(game.name);
            } catch (Exception e) {
                App.log("update of " + game.name + ": " + e);
                said.add(Lang.t("Not updated: " + game.name + ": " + (e.getMessage() == null ? e.toString() : e.getMessage())));
            }
        }
        boolean wrong = !said.isEmpty();
        if (!done.isEmpty()) said.add(0, Lang.t("Updated: " + String.join(", ", done) + ". If one of them is open, close it fully and open it again."));
        if (wrong) throw new Exception(String.join("\n", said));
        return String.join("\n", said);
    }

    static void removeFrom(Game game) throws Exception {
        for (String name : new String[]{LINK, TOOLS, EDITOR}) remove(game, name);
        Voices.turnOff(game);
        LinkProvider.forbid(App.context, game);
        game.forget();
    }

    static void put(Game game, String name, byte[] data) throws Exception {
        // Without the compiled copy, no game can run an old version by mistake.
        GameFiles.delete(game, FOLDER + name + "c");
        GameFiles.put(game, FOLDER + name, data);
    }

    static void remove(Game game, String name) throws Exception {
        GameFiles.delete(game, FOLDER + name);
        GameFiles.delete(game, FOLDER + name + "c");
    }

    // Official editors ---------------------------------------------------------------

    private static SharedPreferences downloaded() {
        return App.context.getSharedPreferences("editors", Context.MODE_PRIVATE);
    }

    /** The newest official editor for a game that is on this phone, or null. */
    static JSONObject official(Game game) {
        JSONObject best = null;
        try {
            JSONObject inside = new JSONObject(new String(App.asset("index.json"), StandardCharsets.UTF_8));
            best = find(inside, game);
            JSONObject newer = new JSONObject(downloaded().getString(game.id, "{}"));
            if (newer.length() > 0 && (best == null || newer.getInt("version") > best.getInt("version"))) best = newer;
        } catch (Exception e) {
            App.log("official editors: " + e);
        }
        return best;
    }

    private static JSONObject find(JSONObject index, Game game) throws JSONException {
        JSONArray all = index.getJSONArray("editors");
        for (int i = 0; i < all.length(); i++) {
            JSONObject editor = all.getJSONObject(i);
            if (editor.optInt("format", 1) > FORMAT) continue;
            String id = editor.getString("package");
            // "pc." means it was made with the Windows version, and the Android id is not known.
            if (id.equals(game.id) || id.startsWith("pc.") && editor.toString().contains("\"" + plain(game.name) + "\"")) return editor;
        }
        return null;
    }

    /** The name a program for Windows would have: without spaces and signs. */
    private static String plain(String name) {
        return name.toLowerCase(java.util.Locale.ROOT).replaceAll("[^a-z0-9]+", "");
    }

    static void useOfficial(Game game, JSONObject editor) throws Exception {
        byte[] code = editor.has("code") ? editor.getString("code").getBytes(StandardCharsets.UTF_8) : App.asset(editor.getString("file"));
        put(game, EDITOR, code);
        game.keep("editor", new JSONObject().put("name", editor.getString("name")).put("version", editor.getInt("version")).put("official", true));
    }

    static void stopEditor(Game game) throws Exception {
        remove(game, EDITOR);
        game.keep("editor", null);
    }

    /** Looks for newer official editors on GitHub. Returns what it found. */
    static String refresh() throws Exception {
        JSONObject index = new JSONObject(new String(Web.get(Web.FILES + "editors/index.json", 1 << 20), StandardCharsets.UTF_8));
        StringBuilder found = new StringBuilder();
        for (Game game : Game.installed(App.context)) {
            JSONObject there = find(index, game), here = official(game);
            if (there == null || here != null && here.getInt("version") >= there.getInt("version")) continue;
            byte[] code = Web.get(Web.FILES + "editors/" + there.getString("file"), 4 << 20);
            if (!App.sha256(code).equals(there.getString("sha256"))) throw new Exception("The download of the editor for " + game.name + " is damaged.");
            there.put("code", new String(code, StandardCharsets.UTF_8));
            downloaded().edit().putString(game.id, there.toString()).apply();
            found.append(found.length() > 0 ? ", " : "").append(game.name);
        }
        return found.toString();
    }

    // Editors from files ---------------------------------------------------------------

    /** An editor that is a Ren'Py script. It does not say for which game it is. */
    private static JSONObject script(String code) throws JSONException {
        Matcher name = Pattern.compile("\\.register\\(\\s*u?(?:\"([^\"\\n]+)\"|'([^'\\n]+)')").matcher(code);
        return new JSONObject().put("renpytools", FORMAT).put("name", !name.find() ? "Editor" : name.group(1) != null ? name.group(1) : name.group(2))
                .put("package", "").put("code", code);
    }

    /** Reads an editor file and refuses anything that is not exactly what it should be. */
    static JSONObject parse(byte[] file) throws Exception {
        JSONObject in;
        String text = new String(file, StandardCharsets.UTF_8).replaceFirst("^\uFEFF", "");
        if (!text.trim().startsWith("{") && text.contains("renpytools_link")) return script(text);
        try {
            in = new JSONObject(text);
            if (!in.has("renpytools")) throw new JSONException("");
        } catch (JSONException e) {
            throw new Exception("This is not an editor file for Renpy Tools.");
        }
        if (in.getInt("renpytools") > FORMAT) throw new Exception("This editor needs a newer version of Renpy Tools.");
        try {
            JSONObject out = new JSONObject().put("renpytools", FORMAT)
                    .put("name", text(in, "name")).put("author", in.optString("author"))
                    .put("package", text(in, "package")).put("made_for", in.optString("made_for"));
            JSONArray pages = new JSONArray(), presets = new JSONArray();
            JSONArray from = in.optJSONArray("pages");
            for (int i = 0; from != null && i < from.length(); i++) {
                JSONObject page = from.getJSONObject(i);
                JSONArray values = new JSONArray();
                for (int j = 0; j < page.getJSONArray("values").length(); j++) {
                    JSONObject value = page.getJSONArray("values").getJSONObject(j);
                    JSONObject clean = new JSONObject().put("label", text(value, "label")).put("path", path(value.getJSONArray("path"))).put("about", value.optString("about"));
                    for (String limit : new String[]{"low", "high"}) if (value.has(limit)) clean.put(limit, value.getDouble(limit) % 1 == 0 ? (Object) value.getLong(limit) : (Object) value.getDouble(limit));
                    JSONArray add = new JSONArray();
                    for (int k = 0; value.has("add") && k < value.getJSONArray("add").length(); k++) add.put(value.getJSONArray("add").getLong(k));
                    values.put(clean.put("add", add));
                }
                pages.put(new JSONObject().put("title", text(page, "title")).put("values", values));
            }
            from = in.optJSONArray("presets");
            for (int i = 0; from != null && i < from.length(); i++) {
                JSONArray set = new JSONArray();
                for (int j = 0; j < from.getJSONObject(i).getJSONArray("set").length(); j++) {
                    JSONArray pair = from.getJSONObject(i).getJSONArray("set").getJSONArray(j);
                    if (!(pair.get(1) instanceof Number || pair.get(1) instanceof Boolean || pair.get(1) instanceof String)) throw new JSONException("a value in a preset");
                    set.put(new JSONArray().put(path(pair.getJSONArray(0))).put(pair.get(1)));
                }
                presets.put(new JSONObject().put("name", text(from.getJSONObject(i), "name")).put("set", set));
            }
            out.put("pages", pages).put("presets", presets);
            if (in.has("code")) out.put("code", text(in, "code"));
            if (pages.length() + presets.length() == 0 && !out.has("code")) throw new JSONException("it is empty");
            return out;
        } catch (JSONException e) {
            throw new Exception("There is a mistake in this editor file: " + e.getMessage());
        }
    }

    private static String text(JSONObject in, String key) throws JSONException {
        String value = in.getString(key);
        if (value.trim().isEmpty()) throw new JSONException(key + " is empty");
        return value;
    }

    private static JSONArray path(JSONArray in) throws JSONException {
        if (in.length() < 2) throw new JSONException("a path is too short");
        for (int i = 0; i < in.length(); i++) {
            if (!(in.get(i) instanceof String || i > 0 && in.get(i) instanceof Integer)) throw new JSONException("a path has a wrong part");
            // Names such as __class__ lead out of the game's values.
            if (in.get(i) instanceof String && in.getString(i).startsWith("__")) throw new JSONException("a path has a hidden name");
        }
        return in;
    }

    /** Program code can be anything, so it is not for every game. */
    static void allow(Game game, JSONObject editor) throws Exception {
        JSONObject official = official(game);
        if (editor.has("code") && official != null && official.optBoolean("only_lists")) throw new Exception("There are pupils of a school in this game. So the app takes only its official editor and lists of values for it, and no editors with program code.");
    }

    /** Uses an editor file. One with code goes into the game's folder; the others only stay in this app. */
    static String use(Context context, Game game, JSONObject editor) throws Exception {
        String name = editor.getString("name");
        if (editor.has("code")) {
            allow(game, editor);
            JSONObject official = official(game);
            if (GameFiles.list(game, "saves") != null) Saves.backUp(context, game, " (before " + name.replaceAll("[^\\w .-]", "") + ")");
            put(game, EDITOR, editor.getString("code").getBytes(StandardCharsets.UTF_8));
            game.keep("editor", new JSONObject().put("name", name).put("version", 0).put("official", false).put("over", official == null ? 0 : official.getInt("version")));
            return name + " is added. It starts the next time you open the game.";
        }
        dropImported(game, name);
        game.keep("editors", game.keptArray("editors").put(editor));
        return name + " is added.";
    }

    static void dropImported(Game game, String name) throws JSONException {
        JSONArray left = new JSONArray(), all = game.keptArray("editors");
        for (int i = 0; i < all.length(); i++) if (!all.getJSONObject(i).getString("name").equals(name)) left.put(all.get(i));
        game.keep("editors", left);
    }

    /** The user's own values and presets as an editor file. */
    static byte[] export(Game game, String name) throws Exception {
        JSONObject mine = game.keptObject("mine");
        JSONArray values = mine.optJSONArray("values");
        if (values == null || values.length() == 0) throw new Exception("Save some values in the game first: open the editor there, search, and tap Save.");
        JSONObject file = new JSONObject().put("renpytools", FORMAT).put("name", name).put("package", game.id).put("game", game.name)
                .put("made_for", game.said("game"))
                .put("pages", new JSONArray(Arrays.asList(new JSONObject().put("title", name).put("values", values))))
                .put("presets", mine.optJSONArray("presets"));
        return file.toString(2).getBytes(StandardCharsets.UTF_8);
    }
}
