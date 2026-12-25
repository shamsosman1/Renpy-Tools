// Renpy Tools connector for Unity games of the "Mono" kind.
// Lets the Renpy Tools app on the same computer read and change values while the game runs.
// It sends nothing anywhere else. The Ren'Py one is zz_renpytools_link.rpy; both speak the same way.
//
// Only mscorlib is used, and Unity itself is only reached by name. So one file fits all versions of
// Unity, and also games whose other libraries were cut down. C# 5, like the app.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RenpyTools
{
    /// <summary>What the panel shows and does. Everything here runs on the game's main thread.</summary>
    public static class UnityLink
    {
        const int Version = 3;

        // Talking to the app. The lock is for what both threads touch.
        static readonly object Lock = new object();
        static readonly string session = DateTime.UtcNow.Ticks.ToString();
        static Dictionary<string, object> report;
        static object mine;  // "My values" as they have to be kept by the app, until it has them
        static List<object> commands = new List<object>(), results = new List<object>();
        static readonly Dictionary<string, object> about = new Dictionary<string, object>();
        static DateTime ticked;
        static int ticks, errors, pause = 250;
        static bool dirty, quitting;
        static SynchronizationContext main;
        static Type sound;

        // The panel
        static string tab = "", note = "", query = "";
        static readonly List<KeyValuePair<Action, string>> undo = new List<KeyValuePair<Action, string>>();
        static readonly Dictionary<string, KeyValuePair<List<object>, object>> locks = new Dictionary<string, KeyValuePair<List<object>, object>>();
        static List<List<object>> found = new List<List<object>>();
        static List<object> editors = new List<object>(), values = new List<object>(), presets = new List<object>();

        /// <summary>Unity calls this by name, because it is in the game's list of things to start.</summary>
        public static void Start()
        {
            if (main != null) return;
            try
            {
                main = SynchronizationContext.Current;
                if (main == null) throw new Exception("no main thread");
                // Tests are silent.
                if (Environment.GetEnvironmentVariable("RENPYTOOLS_TEST") != null) sound = Unity.Find("UnityEngine.AudioListener");
                Type app = Unity.Find("UnityEngine.Application");
                string data = (string)Unity.Read(app, "dataPath");
                about["folder"] = data.Substring(0, data.LastIndexOf('/')).Replace('/', '\\');
                about["name"] = Unity.Read(app, "productName");
                about["saves"] = ((string)Unity.Read(app, "persistentDataPath")).Replace('/', '\\');
                about["renpy"] = "Unity " + Unity.Read(app, "unityVersion");
                about["game"] = Unity.Read(app, "version");
                about["pid"] = GetCurrentProcessId();
                // Otherwise the game stands still while the user is in the panel, and cannot answer.
                Unity.Write(app, "runInBackground", true);
                AppDomain.CurrentDomain.ProcessExit += (s, e) => quitting = true;
                new Thread(Talk) { IsBackground = true, Name = "renpytools" }.Start();
                main.Post(Tick, null);
                Unity.Log("started");
            }
            catch (Exception e)
            {
                // A broken connector must never stop the game from starting.
                Unity.Log(e.ToString());
            }
        }

        [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();

        // The main thread ----------------------------------------------------------------

        /// <summary>Runs once in every picture of the game, so it stays cheap.</summary>
        static void Tick(object nothing)
        {
            if (quitting) return;
            main.Post(Tick, null);
            try
            {
                ticks++;
                ticked = DateTime.UtcNow;
                if (sound != null) Unity.Write(sound, "volume", 0f);
                if (locks.Count > 0) Hold();
                List<object> now;
                lock (Lock)
                {
                    if (commands.Count == 0 && ticks % 4 != 0) return;
                    now = commands;
                    commands = new List<object>();
                }
                var done = new List<object>();
                foreach (object command in now) done.Add(Run((Dictionary<string, object>)command));
                lock (Lock)
                {
                    report = new Dictionary<string, object>(about);
                    report["session"] = session;
                    report["connector"] = Version;
                    report["running"] = true;
                    report["ticks"] = ticks;
                    report["editor"] = null;
                    // A copy, because the other thread writes it down while the panel may change it.
                    if (dirty) mine = Json.Parse(Json.Write(Json.Map("values", values, "presets", presets)));
                    dirty = false;
                    if (mine != null) report["mine"] = mine;
                    results.AddRange(done);
                }
            }
            catch (Exception e)
            {
                // Not in every picture, or the game's log fills the disk.
                if (errors++ < 20) Unity.Log(e.ToString());
            }
        }

        static object Run(Dictionary<string, object> command)
        {
            List<object> args = Json.List(command, "args");
            try
            {
                object value = true;
                switch (Json.Text(command, "op"))
                {
                    case "panel": value = Panel(args.Count == 0 ? null : args[0] as List<object>); break;
                    case "setup":
                        editors = (List<object>)args[0];
                        var kept = (Dictionary<string, object>)args[1];
                        values = Json.List(kept, "values");
                        presets = Json.List(kept, "presets");
                        break;
                    case "closed": case "about": case "put_saves": break;
                    default: throw new Exception("Unknown: " + Json.Text(command, "op"));
                }
                return Json.Map("id", command["id"], "ok", true, "value", value);
            }
            catch (Exception e)
            {
                Unity.Log(e.ToString());
                return Json.Map("id", command["id"], "ok", false, "value", e.Message);
            }
        }

        // Values -------------------------------------------------------------------------

        static object Read(List<object> path)
        {
            try
            {
                object value = Values.Get(path);
                return Values.Simple(value) ? value : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        static string Shown(object value)
        {
            if (value == null) return "-";
            if (value is bool) return (bool)value ? "On" : "Off";
            if (value is float || value is double) return Convert.ToDouble(value).ToString("0.######", CultureInfo.InvariantCulture);
            if (Values.Number(value)) return Convert.ToDecimal(value).ToString("#,0.######", CultureInfo.InvariantCulture);
            string text = value.ToString();
            return text.Length <= 60 ? text : text.Substring(0, 58) + "...";
        }

        /// <summary>What was typed, as the same kind of value as the old one.</summary>
        static object Like(object old, object typed)
        {
            if (old is string) return Convert.ToString(typed, CultureInfo.InvariantCulture);
            if (old is bool) return typed is bool ? typed : (object)(Convert.ToDouble(typed, CultureInfo.InvariantCulture) != 0);
            string text = Convert.ToString(typed, CultureInfo.InvariantCulture).Replace(",", "").Replace(" ", "");
            double number;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) throw new Exception("Type a number.");
            try
            {
                if (old is float || old is double) return Convert.ChangeType(number, old.GetType(), CultureInfo.InvariantCulture);
                return Convert.ChangeType(decimal.Truncate(decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)), old.GetType(), CultureInfo.InvariantCulture);
            }
            catch (OverflowException)
            {
                throw new Exception("The game cannot hold a number of this size.");
            }
        }

        /// <summary>Writes a value and moves its lock, if it has one, along with it.</summary>
        static void Put(List<object> path, object value)
        {
            Values.Set(path, value);
            string key = Json.Write(path);
            if (locks.ContainsKey(key)) locks[key] = new KeyValuePair<List<object>, object>(path, value);
        }

        static void Remember(Action back, string text)
        {
            undo.Add(new KeyValuePair<Action, string>(back, text));
            if (undo.Count > 50) undo.RemoveAt(0);
        }

        static void Change(List<object> path, object value, Dictionary<string, object> limits)
        {
            string label = Json.Text(limits, "label");
            object old = Read(path);
            if (old == null) throw new Exception(label + " is not there right now.");
            foreach (string end in new[] { "low", "high" })
            {
                object limit = Json.Get(limits, end);
                if (!Values.Number(value) || limit == null) continue;
                double now = Convert.ToDouble(value), edge = Convert.ToDouble(limit);
                if (end == "low" ? now < edge : now > edge) value = Like(old, limit);
            }
            if (!value.Equals(old))
            {
                Put(path, value);
                Remember(() => Put(path, old), label + " is back to " + Shown(old));
            }
            note = label + " is now " + Shown(value);
        }

        static void Hold()
        {
            foreach (KeyValuePair<List<object>, object> one in new List<KeyValuePair<List<object>, object>>(locks.Values))
            {
                object now = Read(one.Key);
                if (now != null && !now.Equals(one.Value)) Values.Set(one.Key, one.Value);
            }
        }

        // Searching ------------------------------------------------------------------------

        static void Search(string text, bool within)
        {
            query = text = text.Trim();
            List<List<object>> before = found;
            found = new List<List<object>>();
            if (text == "") return;
            string[] words = text.ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            double number;
            bool isNumber = double.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out number);
            var rows = new List<KeyValuePair<long, List<object>>>();
            foreach (KeyValuePair<List<object>, object> one in within ? Again(before) : Values.Everything())
            {
                int score;
                if (isNumber)
                {
                    if (!Values.Number(one.Value)) continue;
                    double value = Convert.ToDouble(one.Value);
                    if (value == number) score = 0;
                    // A game often shows 12.3 as 12.
                    else if (number == Math.Floor(number) && (Math.Round(value) == number || Math.Floor(value) == number)) score = 1;
                    else continue;
                }
                else
                {
                    string name = Values.Name(one.Key).ToLowerInvariant(), last = Values.Last(one.Key).ToLowerInvariant(), word = words[words.Length - 1];
                    bool all = true;
                    foreach (string i in words) all &= name.Contains(i);
                    if (all) score = last == word ? 0 : last.StartsWith(word, StringComparison.Ordinal) ? 1 : last.Contains(word) ? 2 : 3;
                    else if (one.Value is string && ((string)one.Value).ToLowerInvariant().Contains(text.ToLowerInvariant())) score = 4;
                    else continue;
                }
                rows.Add(new KeyValuePair<long, List<object>>((score * 100L + one.Key.Count) * 100000000L + rows.Count, one.Key));
            }
            rows.Sort((a, b) => a.Key.CompareTo(b.Key));
            // All of them are kept for searching within, but only some are shown.
            foreach (KeyValuePair<long, List<object>> row in rows) if (found.Count < 2000) found.Add(row.Value);
        }

        static IEnumerable<KeyValuePair<List<object>, object>> Again(List<List<object>> paths)
        {
            foreach (List<object> path in paths)
            {
                object value = Read(path);
                if (value != null) yield return new KeyValuePair<List<object>, object>(path, value);
            }
        }

        // What the panel shows ---------------------------------------------------------------
        //
        // The app draws rows and buttons without knowing what they mean. A button carries the name
        // of an action and what to pass to it, and sends that back.

        static object Button(string label, object[] does, bool on = false, string ask = null)
        {
            return Json.Map("label", label, "do", does, "on", on, "off", false, "ask", ask);
        }

        static object Row(string label, string sub = "", string value = "", object[] buttons = null, object[] entry = null, string kind = "")
        {
            return Json.Map("label", label, "sub", sub, "value", value, "buttons", buttons ?? new object[0], "cells", new object[0], "entry", entry, "kind", kind);
        }

        /// <summary>One value that can be typed, stepped, locked and undone.</summary>
        static object ValueRow(string label, List<object> path, string sub, object low, object high, List<object> add, params object[] extra)
        {
            object now = Read(path);
            if (now == null) return Row(label, sub == "" ? "Not there right now" : sub, "-", extra);
            object limits = Json.Map("label", label, "low", low, "high", high);
            bool locked = locks.ContainsKey(Json.Write(path));
            var buttons = new List<object>();
            if (now is bool) buttons.Add(Button(Shown(now), new object[] { "flip", path, limits }, (bool)now));
            else if (Values.Number(now) && add != null) foreach (object i in add) buttons.Add(Button("+" + Shown(i), new object[] { "add", path, i, limits }));
            buttons.Add(Button(locked ? "Locked" : "Lock", new object[] { "lock", path, label }, locked));
            buttons.AddRange(extra);
            if (now is bool) return Row(label, sub, "", buttons.ToArray());
            return Row(label, sub, Shown(now), buttons.ToArray(), new object[] { new object[] { "set", path, limits }, Convert.ToString(now, CultureInfo.InvariantCulture), now is string ? "text" : "number" });
        }

        static bool Pinned(List<object> path)
        {
            string key = Json.Write(path);
            foreach (object one in values) if (Json.Write(((Dictionary<string, object>)one)["path"]) == key) return true;
            return false;
        }

        static List<object> ViewSearch()
        {
            var rows = new List<object>();
            if (editors.Count == 0) rows.Add(Row("This is the automatic basic editor", "Nobody has made a special editor with buttons for this game yet. You can ask for one in Renpy Tools, on this game's page.", kind: "dim"));
            rows.Add(Row("Search", "A name such as money, or the number you see in the game", query, entry: new object[] { new object[] { "search" }, query, "text" }));
            if (found.Count > 0)
                rows.Add(Row(found.Count + " found", "Too many? Change the value in the game, then search these for its new number.", "Search these", entry: new object[] { new object[] { "within" }, "", "text" }));
            else if (query != "") rows.Add(Row("Nothing found", "The game may use another word for it. Try the number itself.", kind: "dim"));
            for (int i = 0; i < found.Count && i < 60; i++)
            {
                bool have = Pinned(found[i]);
                rows.Add(ValueRow(Values.Last(found[i]), found[i], Values.Where(found[i]), null, null, null, Button(have ? "Saved" : "Save", new object[] { have ? "unpin" : "pin", found[i] }, have)));
            }
            if (found.Count > 60) rows.Add(Row((found.Count - 60) + " more. Type more letters to see them.", kind: "dim"));
            return rows;
        }

        static List<object> ViewMine()
        {
            var rows = new List<object>();
            foreach (object one in values)
            {
                var item = (Dictionary<string, object>)one;
                var path = (List<object>)item["path"];
                rows.Add(ValueRow(Json.Text(item, "label"), path, Values.Where(path), null, null, null, Button("Remove", new object[] { "unpin", path })));
            }
            if (rows.Count == 0)
            {
                rows.Add(Row("Nothing saved yet", "Search for a value and tap Save to keep it here.", kind: "dim"));
                return rows;
            }
            rows.Add(Row("Presets", "A preset is all the values above, as they are now. Tap one later to set them again.", kind: "head"));
            for (int i = 0; i < presets.Count; i++)
            {
                var preset = (Dictionary<string, object>)presets[i];
                string name = Json.Text(preset, "name");
                rows.Add(Row(name, Preview(preset), "", new[] { Button("Use", new object[] { "preset", preset }), Button("Delete", new object[] { "drop_preset", i }, false, "Delete the preset " + name + "?") }));
            }
            rows.Add(Row("New preset", "Give it a name", "Add", entry: new object[] { new object[] { "add_preset" }, "", "text" }));
            return rows;
        }

        static string Preview(Dictionary<string, object> preset)
        {
            var parts = new List<string>();
            foreach (object pair in Json.List(preset, "set")) if (parts.Count < 6) parts.Add(Shown(((List<object>)pair)[1]));
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>A page of an editor that is only a list of values. Page -1 has its presets.</summary>
        static List<object> ViewImported(Dictionary<string, object> editor, int page)
        {
            var rows = new List<object>();
            if (page < 0)
            {
                foreach (object one in Json.List(editor, "presets"))
                {
                    var preset = (Dictionary<string, object>)one;
                    rows.Add(Row(Json.Text(preset, "name"), Preview(preset), "", new[] { Button("Use", new object[] { "preset", preset }) }));
                }
                return rows;
            }
            foreach (object one in Json.List((Dictionary<string, object>)Json.List(editor, "pages")[page], "values"))
            {
                var item = (Dictionary<string, object>)one;
                rows.Add(ValueRow(Json.Text(item, "label"), (List<object>)item["path"], Json.Text(item, "about"), Json.Get(item, "low"), Json.Get(item, "high"), Json.List(item, "add")));
            }
            return rows;
        }

        /// <summary>Does what a button says, then describes what the panel has to show.</summary>
        static object Panel(List<object> does)
        {
            if (does != null && does.Count > 0)
            {
                note = "";
                try
                {
                    Act((string)does[0], does);
                }
                catch (Exception e)
                {
                    Unity.Log(e.ToString());
                    note = e.Message;
                }
            }
            var names = new List<string[]>();
            for (int n = 0; n < editors.Count; n++)
            {
                var editor = (Dictionary<string, object>)editors[n];
                List<object> pages = Json.List(editor, "pages");
                for (int m = 0; m < pages.Count; m++) names.Add(new[] { "i:" + n + ":" + m, Json.Text((Dictionary<string, object>)pages[m], "title") });
                if (Json.List(editor, "presets").Count > 0) names.Add(new[] { "i:" + n + ":-1", Json.Text(editor, "name") + ": presets" });
            }
            names.Add(new[] { "search", "Search" });
            names.Add(new[] { "mine", "My values" });
            if (!names.Exists(i => i[0] == tab)) tab = names[0][0];
            List<object> rows;
            try
            {
                string[] parts = tab.Split(':');
                rows = tab == "search" ? ViewSearch() : tab == "mine" ? ViewMine() : ViewImported((Dictionary<string, object>)editors[int.Parse(parts[1])], int.Parse(parts[2]));
            }
            catch (Exception e)
            {
                Unity.Log(e.ToString());
                rows = new List<object> { Row("This page does not work in this version of the game", e.Message, kind: "dim") };
            }
            var tabs = new List<object>();
            foreach (string[] name in names) tabs.Add(new object[] { name[0], name[1], name[0] == tab });
            return Json.Map("tabs", tabs, "rows", rows, "note", note, "undo", undo.Count > 0, "close", false);
        }

        static void Act(string name, List<object> does)
        {
            var path = does.Count > 1 ? does[1] as List<object> : null;
            switch (name)
            {
                case "tab": tab = (string)does[1]; break;
                case "search": Search((string)does[1], false); break;
                case "within": Search((string)does[1], true); break;
                case "set": Change(path, Like(Read(path), does[3]), (Dictionary<string, object>)does[2]); break;
                case "add":
                    object now = Read(path);
                    Change(path, Like(now, Convert.ToDecimal(now) + Convert.ToDecimal(does[2])), (Dictionary<string, object>)does[3]);
                    break;
                case "flip": Change(path, !(bool)Read(path), (Dictionary<string, object>)does[2]); break;
                case "lock":
                    string key = Json.Write(path);
                    if (locks.Remove(key)) note = does[2] + " is unlocked";
                    else
                    {
                        locks[key] = new KeyValuePair<List<object>, object>(path, Read(path));
                        note = does[2] + " stays at " + Shown(Read(path)) + " until you unlock it or close the game";
                    }
                    break;
                case "undo":
                    if (undo.Count == 0) break;
                    KeyValuePair<Action, string> last = undo[undo.Count - 1];
                    undo.RemoveAt(undo.Count - 1);
                    last.Key();
                    note = last.Value;
                    break;
                case "pin":
                    values.Add(Json.Map("label", Values.Last(path), "path", path));
                    dirty = true;
                    note = "Saved. You find it under My values.";
                    break;
                case "unpin":
                    string gone = Json.Write(path);
                    values.RemoveAll(i => Json.Write(((Dictionary<string, object>)i)["path"]) == gone);
                    dirty = true;
                    note = "Removed from My values";
                    break;
                case "add_preset":
                    var set = new List<object>();
                    foreach (object one in values)
                    {
                        var there = (List<object>)((Dictionary<string, object>)one)["path"];
                        if (Read(there) != null) set.Add(new List<object> { there, Read(there) });
                    }
                    string title = ((string)does[1]).Trim();
                    if (title == "") title = "Preset";
                    presets.Add(Json.Map("name", title, "set", set));
                    dirty = true;
                    note = "Added: " + title;
                    break;
                case "drop_preset":
                    presets.RemoveAt(Convert.ToInt32(does[1]));
                    dirty = true;
                    break;
                case "preset": UsePreset((Dictionary<string, object>)does[1]); break;
                default: throw new Exception("Unknown: " + name);
            }
        }

        static void UsePreset(Dictionary<string, object> preset)
        {
            var old = new List<KeyValuePair<List<object>, object>>();
            List<object> set = Json.List(preset, "set");
            foreach (object pair in set)
            {
                var path = (List<object>)((List<object>)pair)[0];
                object now = Read(path);
                if (now == null) continue;
                old.Add(new KeyValuePair<List<object>, object>(path, now));
                Put(path, Like(now, ((List<object>)pair)[1]));
            }
            if (old.Count == 0) throw new Exception("None of these values are there right now.");
            string name = Json.Text(preset, "name");
            Remember(() => { foreach (KeyValuePair<List<object>, object> one in old) Put(one.Key, one.Value); }, name + " is undone");
            note = name + ": set " + old.Count + " of " + set.Count + " values";
        }

        // Talking to the app, on a thread of its own. ------------------------------------------

        static void Talk()
        {
            string said = "";
            while (!quitting)
            {
                int rest = pause;
                // Stay quiet until the first tick, and while the game stands still.
                if (report != null && (DateTime.UtcNow - ticked).TotalSeconds < 2)
                {
                    string now = "connected";
                    try
                    {
                        Exchange();
                    }
                    catch (Exception e)
                    {
                        // The app is not there, or has not been opened yet.
                        Pipe.Close();
                        now = "waiting: " + e.Message;
                        rest = 3000;
                    }
                    if (now != said) Unity.Log(said = now);
                }
                Thread.Sleep(rest);
            }
        }

        static void Exchange()
        {
            string text;
            int sent;
            object told;
            lock (Lock)
            {
                var all = new Dictionary<string, object>(report);
                all["results"] = results;
                sent = results.Count;
                told = Json.Get(report, "mine");
                text = Json.Write(all);
            }
            var answer = (Dictionary<string, object>)Json.Parse(Pipe.Ask(text));
            lock (Lock)
            {
                results.RemoveRange(0, sent);
                if (told != null && told == mine) mine = null;
                commands.AddRange(Json.List(answer, "commands"));
                pause = (int)(Convert.ToDouble(answer["pause"]) * 1000);
            }
        }
    }

    /// <summary>
    /// Finds, reads and writes the game's values. A path is a list. It begins with "static" and a class,
    /// or with "object", a class, the name of the thing and which one of that name. Then come the names,
    /// keys or positions that lead to the value.
    /// </summary>
    static class Values
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        const int Deep = 6, Long = 2000;

        static readonly Dictionary<string, object> things = new Dictionary<string, object>();
        static readonly Dictionary<Assembly, bool> own = new Dictionary<Assembly, bool>();
        static List<FieldInfo> statics;

        public static bool Number(object value)
        {
            return value is int || value is float || value is double || value is long || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte || value is decimal;
        }

        public static bool Simple(object value)
        {
            return value is bool || value is string || Number(value);
        }

        /// <summary>Whether a class was made for the game, and not for Unity, .NET or this app.</summary>
        static bool Own(Type type)
        {
            bool good;
            if (own.TryGetValue(type.Assembly, out good)) return good;
            string name = type.Assembly.GetName().Name;
            good = type.Assembly != typeof(Values).Assembly;
            foreach (string other in new[] { "UnityEngine", "Unity.", "UnityEditor", "System", "mscorlib", "netstandard", "Mono.", "Microsoft.", "Newtonsoft.", "DOTween", "DemiLib", "Sirenix.", "com.rlabrecque", "Google.", "Yarn." })
                if (name.StartsWith(other, StringComparison.Ordinal)) good = false;
            return own[type.Assembly] = good;
        }

        // Paths ----------------------------------------------------------------------------

        static int Start(List<object> path)
        {
            return (string)path[0] == "static" ? 2 : 4;
        }

        public static string Last(List<object> path)
        {
            return Convert.ToString(path[path.Count - 1], CultureInfo.InvariantCulture);
        }

        public static string Name(List<object> path)
        {
            var text = new StringBuilder((string)path[1]);
            for (int i = Start(path); i < path.Count; i++) text.Append('.').Append(path[i]);
            return text.ToString();
        }

        /// <summary>The name, and on which thing in the game it is.</summary>
        public static string Where(List<object> path)
        {
            return Name(path) + ((string)path[0] == "static" ? "" : "  (" + path[2] + (Convert.ToInt32(path[3]) == 0 ? "" : " " + (Convert.ToInt32(path[3]) + 1)) + ")");
        }

        static object Root(List<object> path)
        {
            string name = (string)path[1];
            if ((string)path[0] == "static")
            {
                // Libraries can bring a class with the same name as one of .NET, so not just the first one.
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type type = assembly.GetType(name, false);
                    if (type != null && Own(type)) return type;
                }
                throw new Exception("not there: " + name);
            }
            string key = name + "\n" + path[2] + "\n" + path[3];
            object thing;
            if (things.TryGetValue(key, out thing) && Unity.Alive(thing)) return thing;
            Look(null);
            if (things.TryGetValue(key, out thing) && Unity.Alive(thing)) return thing;
            throw new Exception("not there: " + name);
        }

        static DateTime looked;

        /// <summary>Finds the live things of the game: its scripts in the open scenes, and its data files.</summary>
        static void Look(List<KeyValuePair<List<object>, object>> into)
        {
            // A locked value whose thing is gone must not start a big search in every picture.
            if (into == null && (DateTime.UtcNow - looked).TotalSeconds < 2) return;
            looked = DateTime.UtcNow;
            things.Clear();
            var count = new Dictionary<string, int>();
            foreach (object thing in Unity.Things())
            {
                if (!Own(thing.GetType())) continue;
                string name = thing.GetType().FullName, called = Unity.NameOf(thing), key = name + "\n" + called;
                int n;
                count.TryGetValue(key, out n);
                count[key] = n + 1;
                things[key + "\n" + n] = thing;
                if (into != null) into.Add(new KeyValuePair<List<object>, object>(new List<object> { "object", name, called, n }, thing));
            }
        }

        public static object Get(List<object> path)
        {
            object now = Root(path);
            for (int i = Start(path); i < path.Count; i++) now = Inner(now, path[i]);
            return now;
        }

        public static void Set(List<object> path, object value)
        {
            Set(Root(path), path, Start(path), value);
        }

        static void Set(object owner, List<object> path, int at, object value)
        {
            if (at == path.Count - 1)
            {
                Place(owner, path[at], value);
                return;
            }
            object inner = Inner(owner, path[at]);
            Set(inner, path, at + 1, value);
            // A struct is only a copy, so it has to go back to where it came from.
            if (inner.GetType().IsValueType) Place(owner, path[at], inner);
        }

        static object Inner(object owner, object key)
        {
            var map = owner as IDictionary;
            if (map != null) return map[KeyIn(map, key)];
            var list = owner as IList;
            if (list != null) return list[Convert.ToInt32(key)];
            return Field(owner, (string)key).GetValue(owner is Type ? null : owner);
        }

        static void Place(object owner, object key, object value)
        {
            var map = owner as IDictionary;
            var list = owner as IList;
            if (map != null) map[KeyIn(map, key)] = value;
            else if (list != null) list[Convert.ToInt32(key)] = value;
            else
            {
                FieldInfo field = Field(owner, (string)key);
                object target = owner is Type ? null : owner;
                // Many games keep "_gold" and let "Gold" tell the screen about a change. Ask that one first.
                PropertyInfo way = Way(field);
                if (way != null)
                    try
                    {
                        way.GetSetMethod(true).Invoke(target, new[] { value });
                        if (value.Equals(field.GetValue(target))) return;
                    }
                    catch (Exception e)
                    {
                        Unity.Log(e.Message);
                    }
                field.SetValue(target, value);
            }
        }

        static object KeyIn(IDictionary map, object key)
        {
            string text = Convert.ToString(key, CultureInfo.InvariantCulture);
            foreach (object one in map.Keys) if (Convert.ToString(one, CultureInfo.InvariantCulture) == text) return one;
            throw new Exception("not there: " + text);
        }

        // Fields ----------------------------------------------------------------------------

        const string Behind = ">k__BackingField";

        /// <summary>The compiler hides the value of "Gold { get; set; }" in "&lt;Gold&gt;k__BackingField".</summary>
        static string Plain(string name)
        {
            return name.StartsWith("<", StringComparison.Ordinal) && name.EndsWith(Behind, StringComparison.Ordinal) ? name.Substring(1, name.Length - 1 - Behind.Length) : name;
        }

        static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

        static FieldInfo Field(object owner, string name)
        {
            Type start = owner as Type ?? owner.GetType();
            string key = start.AssemblyQualifiedName + "\n" + name;
            FieldInfo field;
            if (fields.TryGetValue(key, out field)) return field;
            for (Type type = start; type != null; type = type.BaseType)
            {
                field = type.GetField(name, All) ?? type.GetField("<" + name + Behind, All);
                if (field != null) return fields[key] = field;
            }
            throw new Exception("not there: " + name);
        }

        static string Bare(string name)
        {
            name = Plain(name);
            return (name.StartsWith("m_", StringComparison.Ordinal) ? name.Substring(2) : name.TrimStart('_')).ToLowerInvariant();
        }

        static readonly Dictionary<FieldInfo, PropertyInfo> ways = new Dictionary<FieldInfo, PropertyInfo>();

        /// <summary>The property that looks after a field, or null.</summary>
        static PropertyInfo Way(FieldInfo field)
        {
            PropertyInfo good;
            if (ways.TryGetValue(field, out good)) return good;
            if (Plain(field.Name) == field.Name)
                foreach (PropertyInfo one in field.DeclaringType.GetProperties(All))
                    if (one.PropertyType == field.FieldType && one.GetSetMethod(true) != null && one.GetSetMethod(true).IsStatic == field.IsStatic && one.GetIndexParameters().Length == 0 && Bare(one.Name) == Bare(field.Name)) good = one;
            return ways[field] = good;
        }

        /// <summary>Whether it is worth looking at, before its value is asked for.</summary>
        static bool Worth(FieldInfo field)
        {
            Type type = field.FieldType;
            if (field.IsLiteral || type.IsPointer || typeof(Delegate).IsAssignableFrom(type) || type.IsEnum || typeof(MemberInfo).IsAssignableFrom(type)) return false;
            if (Unity.Object.IsAssignableFrom(type)) return false;  // it is found by itself
            if (Shared(type)) return false;
            return !(field.IsInitOnly && (type.IsPrimitive || type == typeof(string)));
        }

        static readonly Dictionary<Type, bool> shared = new Dictionary<Type, bool>();

        /// <summary>
        /// Work that Unity gives to several processor cores, and memory outside of .NET. A changed number
        /// in there does not fit the others any more, and Unity then ends the game at once.
        /// </summary>
        static bool Shared(Type type)
        {
            bool yes;
            if (!type.IsValueType || type.IsPrimitive) return false;
            if (shared.TryGetValue(type, out yes)) return yes;
            foreach (Type one in type.GetInterfaces()) yes |= one.Namespace == "Unity.Jobs" || one.Namespace == "UnityEngine.Jobs";
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                yes |= field.FieldType.IsPointer || (field.FieldType.Namespace ?? "").StartsWith("Unity.Collections", StringComparison.Ordinal);
            return shared[type] = yes;
        }

        /// <summary>What a value holds, when it is worth looking inside.</summary>
        static IEnumerable<KeyValuePair<object, object>> Children(object thing)
        {
            var map = thing as IDictionary;
            var list = thing as IList;
            var found = new List<KeyValuePair<object, object>>();
            if (map != null)
            {
                if (map.Count <= Long)
                    foreach (DictionaryEntry one in map)
                        if (one.Key is string || one.Key is int || one.Key is Enum) found.Add(new KeyValuePair<object, object>(one.Key is int ? one.Key : one.Key.ToString(), one.Value));
            }
            else if (list != null)
            {
                if (list.Count <= Long && !(thing is Array && ((Array)thing).Rank > 1)) for (int i = 0; i < list.Count; i++) found.Add(new KeyValuePair<object, object>(i, list[i]));
            }
            else
            {
                for (Type type = thing.GetType(); type != null && Own(type); type = type.BaseType)
                    foreach (FieldInfo field in type.GetFields(All))
                        if (!field.IsStatic && Worth(field)) found.Add(new KeyValuePair<object, object>(Plain(field.Name), field.GetValue(thing)));
            }
            return found;
        }

        static List<FieldInfo> Statics()
        {
            if (statics != null) return statics;
            statics = new List<FieldInfo>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types;
                }
                foreach (Type type in types)
                {
                    if (type == null) continue;
                    if (!Own(type)) break;
                    // Asking for a value starts a class that was not used yet. One with start-up code of its own is left alone.
                    if (type.IsEnum || type.ContainsGenericParameters || type.Name.StartsWith("<", StringComparison.Ordinal) || type.TypeInitializer != null && (type.Attributes & TypeAttributes.BeforeFieldInit) == 0) continue;
                    foreach (FieldInfo field in type.GetFields(All)) if (field.IsStatic && Worth(field)) statics.Add(field);
                }
            }
            return statics;
        }

        /// <summary>Compares by being the same thing, and never asks the game's own code.</summary>
        sealed class Same : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object a) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a); }
        }

        /// <summary>Every simple value of the game with its path, those closest to the surface first.</summary>
        public static IEnumerable<KeyValuePair<List<object>, object>> Everything()
        {
            DateTime end = DateTime.UtcNow.AddSeconds(1.5);
            var level = new List<KeyValuePair<List<object>, object>>();
            var roots = new List<KeyValuePair<List<object>, object>>();
            Look(roots);
            foreach (KeyValuePair<List<object>, object> root in roots) Inside(root.Key, root.Value, level);
            foreach (FieldInfo field in Statics())
            {
                object value = null;
                try
                {
                    value = field.GetValue(null);
                }
                catch (Exception)
                {
                    // A class that cannot start here.
                }
                if (value != null) level.Add(new KeyValuePair<List<object>, object>(new List<object> { "static", field.DeclaringType.FullName, Plain(field.Name) }, value));
            }
            var seen = new Dictionary<object, bool>(new Same());
            int steps = 0;
            while (level.Count > 0)
            {
                var deeper = new List<KeyValuePair<List<object>, object>>();
                foreach (KeyValuePair<List<object>, object> one in level)
                {
                    if (++steps % 500 == 0 && DateTime.UtcNow > end) yield break;
                    if (Simple(one.Value)) yield return one;
                    else if (one.Key.Count - Start(one.Key) < Deep && !Unity.Object.IsInstanceOfType(one.Value) && !seen.ContainsKey(one.Value))
                    {
                        seen[one.Value] = true;
                        Inside(one.Key, one.Value, deeper);
                    }
                }
                level = deeper;
            }
        }

        static void Inside(List<object> path, object thing, List<KeyValuePair<List<object>, object>> into)
        {
            try
            {
                foreach (KeyValuePair<object, object> inner in Children(thing))
                    if (inner.Value != null) into.Add(new KeyValuePair<List<object>, object>(new List<object>(path) { inner.Key }, inner.Value));
            }
            catch (Exception e)
            {
                // A list of the game's own making may refuse.
                Unity.Log(Name(path) + ": " + e.Message);
            }
        }
    }

    /// <summary>The few things of Unity that are needed, reached by name.</summary>
    static class Unity
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();

        public static readonly Type Object = Find("UnityEngine.Object");
        static readonly MethodInfo alive = Object.GetMethod("op_Implicit", new[] { Object }), log = Find("UnityEngine.Debug").GetMethod("Log", new[] { typeof(object) }),
            all = Find("UnityEngine.Resources").GetMethod("FindObjectsOfTypeAll", new[] { typeof(Type) });
        static readonly PropertyInfo name = Object.GetProperty("name"), body = Find("UnityEngine.Component").GetProperty("gameObject"), scene = Find("UnityEngine.GameObject").GetProperty("scene");
        static readonly MethodInfo valid = scene.PropertyType.GetMethod("IsValid", Type.EmptyTypes);

        public static Type Find(string called)
        {
            Type type;
            if (types.TryGetValue(called, out type)) return type;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(called, false);
                if (type != null) return types[called] = type;
            }
            return null;
        }

        public static object Read(Type type, string property)
        {
            return type.GetProperty(property, Any).GetValue(null, null);
        }

        public static void Write(Type type, string property, object value)
        {
            type.GetProperty(property, Any).SetValue(null, value, null);
        }

        public static void Log(string text)
        {
            try
            {
                log.Invoke(null, new object[] { "renpytools: " + text });
            }
            catch (Exception)
            {
                // Only the log.
            }
        }

        /// <summary>False once Unity has thrown it away, for example with its scene.</summary>
        public static bool Alive(object thing)
        {
            return (bool)alive.Invoke(null, new[] { thing });
        }

        public static string NameOf(object thing)
        {
            return (string)name.GetValue(thing, null);
        }

        /// <summary>The scripts in the open scenes, without the patterns that new things are made from, and data files.</summary>
        public static IEnumerable<object> Things()
        {
            foreach (object thing in (IEnumerable)all.Invoke(null, new object[] { Find("UnityEngine.MonoBehaviour") }))
                if ((bool)valid.Invoke(scene.GetValue(body.GetValue(thing, null), null), null)) yield return thing;
            foreach (object thing in (IEnumerable)all.Invoke(null, new object[] { Find("UnityEngine.ScriptableObject") })) yield return thing;
        }
    }

    /// <summary>The app's pipe, opened through Windows itself, because Unity's own way does not work in all versions.</summary>
    static class Pipe
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool ReadFile(IntPtr file, byte[] data, int size, out int done, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool WriteFile(IntPtr file, byte[] data, int size, out int done, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr file);

        static readonly IntPtr none = new IntPtr(-1);
        static IntPtr pipe = none;

        /// <summary>Each message has its length in front.</summary>
        public static string Ask(string text)
        {
            if (pipe == none) pipe = CreateFileW(@"\\.\pipe\renpytools", 0xC0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (pipe == none) throw new Exception("the app is not there");
            byte[] data = Encoding.UTF8.GetBytes(text), all = new byte[data.Length + 4];
            BitConverter.GetBytes(data.Length).CopyTo(all, 0);
            data.CopyTo(all, 4);
            int done;
            if (!WriteFile(pipe, all, all.Length, out done, IntPtr.Zero) || done != all.Length) throw new Exception("the app was closed");
            return Encoding.UTF8.GetString(Read(BitConverter.ToInt32(Read(4), 0)));
        }

        static byte[] Read(int size)
        {
            if (size < 0 || size > 64 << 20) throw new Exception("a message of " + size + " bytes");
            var data = new byte[size];
            for (int at = 0; at < size;)
            {
                var part = new byte[size - at];
                int done;
                if (!ReadFile(pipe, part, part.Length, out done, IntPtr.Zero) || done == 0) throw new Exception("the app was closed");
                Array.Copy(part, 0, data, at, done);
                at += done;
            }
            return data;
        }

        public static void Close()
        {
            if (pipe != none) CloseHandle(pipe);
            pipe = none;
        }
    }

    /// <summary>JSON, as small as it gets: maps, lists, text, numbers, true, false and null.</summary>
    static class Json
    {
        public static Dictionary<string, object> Map(params object[] pairs)
        {
            var map = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) map[(string)pairs[i]] = pairs[i + 1];
            return map;
        }

        public static object Get(Dictionary<string, object> from, string key)
        {
            object value;
            return from.TryGetValue(key, out value) ? value : null;
        }

        public static string Text(Dictionary<string, object> from, string key)
        {
            return Get(from, key) as string ?? "";
        }

        public static List<object> List(Dictionary<string, object> from, string key)
        {
            return Get(from, key) as List<object> ?? new List<object>();
        }

        public static string Write(object value)
        {
            var to = new StringBuilder();
            Write(value, to);
            return to.ToString();
        }

        static void Write(object value, StringBuilder to)
        {
            if (value == null) to.Append("null");
            else if (value is bool) to.Append((bool)value ? "true" : "false");
            else if (value is string)
            {
                to.Append('"');
                foreach (char c in (string)value)
                {
                    if (c == '"' || c == '\\') to.Append('\\').Append(c);
                    else if (c < ' ' || c >= 0xD800 && c < 0xE000 || c == '\u2028' || c == '\u2029') to.Append("\\u").Append(((int)c).ToString("x4"));
                    else to.Append(c);
                }
                to.Append('"');
            }
            else if (value is float || value is double)
            {
                double number = Convert.ToDouble(value);
                to.Append(double.IsNaN(number) || double.IsInfinity(number) ? "0" : ((IFormattable)value).ToString("R", CultureInfo.InvariantCulture));
            }
            else if (value is IDictionary)
            {
                to.Append('{');
                bool first = true;
                foreach (DictionaryEntry one in (IDictionary)value)
                {
                    if (!first) to.Append(',');
                    first = false;
                    Write(one.Key.ToString(), to);
                    to.Append(':');
                    Write(one.Value, to);
                }
                to.Append('}');
            }
            else if (value is IEnumerable)
            {
                to.Append('[');
                bool first = true;
                foreach (object one in (IEnumerable)value)
                {
                    if (!first) to.Append(',');
                    first = false;
                    Write(one, to);
                }
                to.Append(']');
            }
            else to.Append(((IFormattable)value).ToString(null, CultureInfo.InvariantCulture));
        }

        public static object Parse(string text)
        {
            int at = 0;
            return Parse(text, ref at);
        }

        static char Next(string text, ref int at)
        {
            while (char.IsWhiteSpace(text[at])) at++;
            return text[at];
        }

        static object Parse(string text, ref int at)
        {
            char c = Next(text, ref at);
            if (c == '{')
            {
                var map = new Dictionary<string, object>();
                at++;
                while (Next(text, ref at) != '}')
                {
                    if (text[at] == ',') { at++; continue; }
                    var key = (string)Parse(text, ref at);
                    if (Next(text, ref at) != ':') throw new Exception("not JSON");
                    at++;
                    map[key] = Parse(text, ref at);
                }
                at++;
                return map;
            }
            if (c == '[')
            {
                var list = new List<object>();
                at++;
                while (Next(text, ref at) != ']')
                {
                    if (text[at] == ',') { at++; continue; }
                    list.Add(Parse(text, ref at));
                }
                at++;
                return list;
            }
            if (c == '"')
            {
                var to = new StringBuilder();
                for (at++; text[at] != '"'; at++)
                {
                    if (text[at] != '\\') { to.Append(text[at]); continue; }
                    char e = text[++at];
                    if (e == 'u')
                    {
                        to.Append((char)int.Parse(text.Substring(at + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        at += 4;
                    }
                    else to.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e == 'r' ? '\r' : e == 'b' ? '\b' : e == 'f' ? '\f' : e);
                }
                at++;
                return to.ToString();
            }
            int start = at;
            while (at < text.Length && ",]} \r\n\t".IndexOf(text[at]) < 0) at++;
            string word = text.Substring(start, at - start);
            if (word == "null") return null;
            if (word == "true" || word == "false") return word == "true";
            int whole;
            long big;
            if (int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out whole)) return whole;
            if (long.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out big)) return big;
            return double.Parse(word, NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
