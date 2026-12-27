// Renpy Tools connector for Unity games.
// Lets the Renpy Tools app on the same computer read and change values while the game runs.
// It sends nothing anywhere else. The Ren'Py one is zz_renpytools_link.rpy; both speak the same way.
//
// This file is for all Unity games. What differs between the two kinds is in Mono.cs and Il2Cpp.cs,
// and each of them is built together with this file. C# 5, like the app.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RenpyTools
{
    /// <summary>The oldest .NET that a Unity game can have keeps its own one of these outside mscorlib.</summary>
    delegate void Act();

    /// <summary>What the panel shows and does. Everything here runs on the game's main thread.</summary>
    public static partial class UnityLink
    {
        const int Version = 9;

        // Talking to the app. The lock is for what both threads touch.
        static readonly object Lock = new object();
        static readonly string session = DateTime.UtcNow.Ticks.ToString();
        static Dictionary<string, object> report;
        static object mine;  // "My values" as they have to be kept by the app, until it has them
        static List<object> commands = new List<object>(), results = new List<object>();
        static readonly Dictionary<string, object> about = new Dictionary<string, object>();
        static DateTime ticked, answered;
        static int ticks, errors, pause = 250;
        static bool started, dirty, quitting, touched;
        static readonly bool silent = Environment.GetEnvironmentVariable("RENPYTOOLS_TEST") != null;

        // The panel
        static string tab = "", note = "", query = "";
        static readonly List<KeyValuePair<Act, string>> undo = new List<KeyValuePair<Act, string>>();
        static readonly Dictionary<string, KeyValuePair<List<object>, object>> locks = new Dictionary<string, KeyValuePair<List<object>, object>>();
        static List<List<object>> found = new List<List<object>>();
        static List<object> editors = new List<object>(), values = new List<object>(), presets = new List<object>();

        /// <summary>Unity calls this by name, because it is in the game's list of things to start.</summary>
        public static void Start()
        {
            if (started) return;
            try
            {
                Unity.About(about);
                about["pid"] = GetCurrentProcessId();
                AppDomain.CurrentDomain.ProcessExit += (s, e) => quitting = true;
                new Thread(Talk) { IsBackground = true, Name = "renpytools" }.Start();
                Unity.Each(Tick);
                Repair();
                started = true;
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

        // What each part costs, for tests only: how often it ran, and the milliseconds in all and at most.
        static readonly Dictionary<string, double[]> costs = new Dictionary<string, double[]>();

        [DllImport("kernel32.dll")] static extern bool QueryPerformanceCounter(out long time);
        /// <summary>In ten-millionths of a second, which is what Windows 10 and 11 count in.</summary>
        static long Clock()
        {
            long time;
            QueryPerformanceCounter(out time);
            return time;
        }

        static void Cost(string what, long from)
        {
            if (!silent) return;
            double took = (Clock() - from) / 10000.0;
            double[] sum;
            if (!costs.TryGetValue(what, out sum)) costs[what] = sum = new double[3];
            sum[0]++;
            sum[1] += took;
            sum[2] = Math.Max(sum[2], took);
        }

        /// <summary>Runs once in every picture of the game, so it stays cheap.</summary>
        static void Tick()
        {
            long from = Clock();
            Work();
            Cost("all together", from);
        }

        static void Work()
        {
            if (quitting) return;
            try
            {
                ticks++;
                ticked = DateTime.UtcNow;
                if (silent) Unity.Silence();
                if (locks.Count > 0) Hold();
                if (ticks % 6 == 0) Listen();
                foreach (Dictionary<string, object> item in new List<Dictionary<string, object>>(running.Values)) if (item.ContainsKey("keep")) Repeat(item);
                World();
                if (watch || hear) Watch();
                // Nothing can be shown over a game that has the whole screen for itself.
                if (ticks % 60 == 0 && (DateTime.UtcNow - answered).TotalSeconds < 5) Unity.Share();
                if (touched || ticks % 60 == 0) Settle();
                List<object> now;
                lock (Lock)
                {
                    if (commands.Count == 0 && ticks % 4 != 0) return;
                    now = commands;
                    commands = new List<object>();
                }
                var done = new List<object>();
                foreach (object command in now) done.Add(Run((Dictionary<string, object>)command));
                if (touched) Settle();
                lock (Lock)
                {
                    report = new Dictionary<string, object>(about);
                    report["session"] = session;
                    report["connector"] = Version;
                    report["running"] = true;
                    report["ticks"] = ticks;
                    report["editor"] = null;
                    // A copy, because the other thread writes it down while the panel may change it.
                    if (dirty) mine = Json.Parse(Json.Write(Json.Map("values", values, "presets", presets, "watch", watch, "read", read)));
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
                        MoreEditors(editors);
                        var kept = (Dictionary<string, object>)args[1];
                        values = Json.List(kept, "values");
                        presets = Json.List(kept, "presets");
                        watch = true.Equals(Json.Get(kept, "watch"));
                        read = Json.Get(kept, "read") as Dictionary<string, object> ?? new Dictionary<string, object>();
                        bool heard = hear;
                        hear = args.Count > 2 && ((List<object>)args[2]).Count > 0;
                        if (hear && !heard) foreach (Shows one in seen.Values) one.Stays = false;
                        sources = new List<object>();
                        foreach (object editor in editors)
                        {
                            var talk = Json.Get((Dictionary<string, object>)editor, "voices") as Dictionary<string, object>;
                            if (talk != null) sources.AddRange(Json.List(talk, "lines"));
                        }
                        Begin(editors, true);
                        if (lines.Count != sources.Count) lines = sources.ConvertAll(i => "");
                        break;
                    case "back": Back(Convert.ToInt32(args[0])); break;
                    case "next": value = Next(); break;
                    case "again": for (int i = 0; i < lines.Count; i++) lines[i] = ""; foreach (Shows one in seen.Values) one.Stays = false; break;
                    case "cost": value = Json.Write(costs); costs.Clear(); break;
                    case "closed": case "about": case "put_saves": break;
                    default:
                        bool known = false;
                        MoreOp(Json.Text(command, "op"), args, ref known);
                        if (!known) throw new Exception("Unknown: " + Json.Text(command, "op"));
                        break;
                }
                return Json.Map("id", command["id"], "ok", true, "value", value);
            }
            catch (Exception e)
            {
                Unity.Log(e.ToString());
                return Json.Map("id", command["id"], "ok", false, "value", e.Message);
            }
        }

        // Talk ---------------------------------------------------------------------------

        sealed class Said
        {
            public string Text, Who, Name;
            public Dictionary<string, object> Source;  // null when it was only seen on the screen
            public string Place;  // where on the screen that was, and whether it was read aloud
            public bool Aloud;
            public object Same;
            public object[] Spot;
            public bool Over;  // that talk has ended
        }

        // Where the game keeps the line on the screen and who speaks. The app reads it aloud.
        static List<object> sources = new List<object>(), speech = new List<object>();
        static List<string> lines = new List<string>();
        static readonly List<Said> history = new List<Said>();
        static bool hear, watch;
        static int going;  // how many lines are still to go back, in a game that goes one by one
        static DateTime rest, talked;

        static void Listen()
        {
            if (going > 0 && DateTime.UtcNow > rest)
            {
                going--;
                rest = DateTime.UtcNow.AddSeconds(0.4);
                try
                {
                    Steps(Json.List((Dictionary<string, object>)((Dictionary<string, object>)sources[0])["back"], "do"), null, null);
                }
                catch (Exception e)
                {
                    Unity.Log(e.ToString());
                    going = 0;
                }
            }
            for (int i = 0; i < sources.Count; i++)
            {
                var source = (Dictionary<string, object>)sources[i];
                string text = "", who = "", name = "";
                try
                {
                    if (Yes(source, "shown", true))
                    {
                        object now = Values.Get(Json.List(source, "text"));
                        text = (source.ContainsKey("with") ? With(source, now) : now) as string ?? "";
                        // Several places can tell who speaks. The first that is not empty does.
                        foreach (List<object> path in Json.List(source, "who")) if (who == "") who = Convert.ToString(Read(path, true), CultureInfo.InvariantCulture);
                        // The name the game shows, or the one the editor knows this person by.
                        name = source.ContainsKey("name") ? Read(Json.List(source, "name")) as string ?? "" : Json.Get(Json.Get(source, "names") as Dictionary<string, object> ?? source, who) as string ?? who;
                    }
                }
                catch (Exception)
                {
                    // Nobody is speaking.
                }
                var back = Json.Get(source, "back") as Dictionary<string, object>;
                if (back != null && Yes(back, "if", true)) talked = DateTime.UtcNow;
                // Text that writes itself letter by letter can get such marks in front once it is there.
                text = text.Replace("<noparse></noparse>", "");
                if (text == lines[i]) continue;
                lines[i] = text;
                // What a game speaks itself is only for the list.
                lock (Lock) speech.Add(Json.Map("text", text, "who", who, "name", name, "spoken", text != "" && Yes(source, "spoken", false)));
                if (text == "" || going > 0) continue;
                var line = new Said { Text = text, Who = who, Name = name, Source = source, Spot = new object[0] };
                if (back != null)
                {
                    line.Same = Json.Get(back, "same") == null ? null : Unity.Hold(Read(Json.List(back, "same"), true));
                    line.Spot = Json.List(back, "spot").ConvertAll(i2 => Unity.Hold(Read((List<object>)i2, true))).ToArray();
                }
                Remember(line);
            }
            // Going back into a talk that is over would run that part of the game again.
            if (DateTime.UtcNow > talked.AddSeconds(2)) foreach (Said line in history) line.Over = true;
        }

        static void Remember(Said line)
        {
            history.Add(line);
            if (history.Count > 200) history.RemoveAt(0);
        }

        /// <summary>Whether what stands at this path is on, or more than nothing.</summary>
        static bool Yes(Dictionary<string, object> how, string key, bool other)
        {
            if (!how.ContainsKey(key)) return other;
            try
            {
                List<object> path = Json.List(how, key);
                // Several places: one of them is enough.
                if (path[0] is List<object>) return path.Exists(i => Yes(Json.Map(key, i), key, false));
                object value = Values.Get(path);
                return value is bool ? (bool)value : value is string ? (string)value != "" : Values.Number(value) ? Convert.ToDouble(value) > 0 : value != null;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// What an editor lets the game do, one after the other: [path, what to pass...] calls something, ["set", path, value] writes it,
        /// and ["if", what, steps, other steps] or ["unless", what, steps] does more only when that is so.
        /// </summary>
        static void Steps(List<object> steps, object[] own, object[] before)
        {
            foreach (object one in steps)
            {
                var step = (List<object>)Fill(one, own, before);
                if ("if".Equals(step[0]) || "unless".Equals(step[0]))
                {
                    if (True(step[1]) == "if".Equals(step[0])) Steps((List<object>)step[2], own, before);
                    else if (step.Count > 3) Steps((List<object>)step[3], own, before);
                    continue;
                }
                bool known = false;
                MoreStep(step, own, before, ref known);
                if (known) continue;
                if ("each".Equals(step[0]))
                {
                    foreach (KeyValuePair<object, object> thing in Reach.Children(Values.Get((List<object>)step[1])))
                        if (thing.Value != null) Steps((List<object>)step[2], new List<object>(own) { thing.Value }.ToArray(), before);
                    continue;
                }
                if (!"set".Equals(step[0]))
                {
                    Values.Call((List<object>)step[0], step.GetRange(1, step.Count - 1));
                    continue;
                }
                object now = Values.Get((List<object>)step[1]), to = step[2] is List<object> ? Values.Get((List<object>)step[2]) : step[2];
                if (noting != null) noting.Values.Add(new KeyValuePair<List<object>, object>((List<object>)step[1], Unity.Hold(now)));
                Values.Set((List<object>)step[1], now is string || now is bool || Values.Number(now) ? Like(now, to) : to);
            }
        }

        /// <summary>"$0" stands for the first thing that was remembered, and "&lt;0" for the same of the line before, or nothing. It can be a path, which others then go on from.</summary>
        static object Fill(object part, object[] own, object[] before)
        {
            var map = part as Dictionary<string, object>;
            if (map != null)
            {
                var filled = new Dictionary<string, object>();
                foreach (KeyValuePair<string, object> one in map) filled[one.Key] = Fill(one.Value, own, before);
                return filled;
            }
            var list = part as List<object>;
            if (list != null)
            {
                List<object> all = list.ConvertAll(i => Fill(i, own, before)), start = all.Count > 0 && list[0] is string && ((string)list[0]).StartsWith("$", StringComparison.Ordinal) ? all[0] as List<object> : null;
                if (start == null) return all;
                all.RemoveAt(0);
                all.InsertRange(0, start);
                return all;
            }
            var text = part as string;
            if (text == null || text.Length != 2 || !char.IsDigit(text[1]) || text[0] != '$' && text[0] != '<') return part;
            // The next one, "$1", is only known inside of an "each".
            if (text[0] == '$' && text[1] - '0' >= own.Length) return part;
            return text[0] == '$' ? own[text[1] - '0'] : before == null ? 0 : before[text[1] - '0'];
        }

        /// <summary>Whether the game can still go back to a line: the talk that it belongs to has to be there.</summary>
        static bool Reachable(Said line)
        {
            var back = line.Source == null ? null : Json.Get(line.Source, "back") as Dictionary<string, object>;
            if (back == null || !Yes(back, "if", true)) return false;
            if (Json.Get(back, "same") == null) return !line.Over;
            object now = Read(Json.List(back, "same"), true);
            return now != null && line.Same != null && Reach.Same.Equals(now, line.Same);
        }

        /// <summary>Goes back that many lines, or as many as the game can.</summary>
        static void Back(int count)
        {
            // Between two lines, for example at a choice, one line back is the last one.
            int here = lines.Exists(i => i != "") ? history.Count - 1 : history.Count, to = Math.Max(0, here - count);
            while (to < here && !Reachable(history[to])) to++;
            if (to >= here) throw new Exception("The game cannot go back from here.");
            Said line = history[to], before = to > 0 && Reachable(history[to - 1]) ? history[to - 1] : null;
            var back = (Dictionary<string, object>)line.Source["back"];
            history.RemoveRange(to, history.Count - to);
            for (int i = 0; i < lines.Count; i++) lines[i] = "";
            if (true.Equals(Json.Get(back, "one by one"))) going = here - to;
            // Only a line from the same part of the story tells where that part had come to.
            else Steps(Json.List(back, "do"), line.Spot, before != null && before.Spot.Length == line.Spot.Length && line.Spot.Length > 0 && Equals(before.Spot[0], line.Spot[0]) ? before.Spot : null);
        }

        /// <summary>Goes on to the next line, but never past a choice. False when that is not possible now.</summary>
        static bool Next()
        {
            for (int i = 0; i < sources.Count; i++)
            {
                var next = Json.Get((Dictionary<string, object>)sources[i], "next") as Dictionary<string, object>;
                if (lines[i] == "" || next == null || !Yes(next, "if", true) || Yes(next, "unless", false)) continue;
                Steps(Json.List(next, "do"), null, null);
                return true;
            }
            return false;
        }

        // Texts on the screen, for games whose talk nobody has looked at yet. They go to the "Back" page, and those that
        // look like a talk are read aloud. The user can say so where that is wrong.
        static List<object> texts = new List<object>();
        static Dictionary<object, Shows> seen = new Dictionary<object, Shows>(Reach.Same);
        static Dictionary<string, object> read = new Dictionary<string, object>();  // the user's word: a place, and whether it is read aloud
        static object speaking;
        static DateTime gather;  // when to look for all of them again
        static DateTime gathered;
        static bool gone;
        static int turn;

        sealed class Shows
        {
            public string Text = "", Place;
            public readonly List<string> Lines = new List<string>();
            public bool Typed, Stays;
            public DateTime At;
        }

        static readonly string[] talking = "dialog subtitle subtitul speech bubble talk conversation narrat caption sentence monolog диалог 对话 對話 セリフ 台詞 대사 thought says saytext storytext textbox messagetext linetext".Split(' ');
        static readonly string[] other = "menu option setting button btn tooltip hint tutorial help credit version shop store inventor item quest objective mission stats score hud control debug loading title header warning disclaimer toggle slider dropdown save slot notif achiev input description email letter phone console".Split(' ');
        static readonly string[] naming = "name nombre nom speaker actor whois character".Split(' ');

        static bool Has(string name, string[] words)
        {
            name = Plain(name.ToLowerInvariant());
            return Array.Exists(words, i => name.Contains(i));
        }

        /// <summary>Some systems write "\u00e1" as an "a" with a sign after it.</summary>
        static string Plain(string text)
        {
            var to = new StringBuilder();
            foreach (char c in text) if (c < '\u0300' || c > '\u036f') to.Append(c == '\u00e1' ? 'a' : c == '\u00f3' ? 'o' : c);
            return to.ToString();
        }

        static void Watch()
        {
            if (sources.Count > 0) return;
            long from = Clock();
            DateTime now = DateTime.UtcNow;
            // One that is gone tells of a new scene, where the talk has a window of its own.
            if (now > gather || gone && now > gathered.AddSeconds(3))
            {
                texts = new List<object>(Unity.Texts());
                var left = new Dictionary<object, Shows>(Reach.Same);
                foreach (object one in texts) if (seen.ContainsKey(one)) left[one] = seen[one];
                seen = left;
                // The more there is in a game, the longer it takes, so it is done less often there.
                gathered = DateTime.UtcNow;
                gather = gathered.AddSeconds(Math.Max(3, 500 * (gathered - now).TotalSeconds));
                gone = false;
                turn = 0;
                Cost("gather", from);
                return;
            }
            // Not all of them in one picture.
            for (int n = texts.Count / 12 + 1; n > 0 && texts.Count > 0; n--) Look(texts[turn++ % texts.Count]);
            Cost("look", from);
            if (speaking == null || seen.ContainsKey(speaking) && seen[speaking].Text != "") return;
            // The talk is gone from the screen, so its voice stops.
            speaking = null;
            lock (Lock) speech.Add(Json.Map("text", "", "who", "", "name", "", "spoken", false));
        }

        static void Look(object one)
        {
            Shows now;
            string text = Text(one);
            if (text == null && !Unity.Alive(one)) gone = true;
            if (!seen.TryGetValue(one, out now)) seen[one] = now = new Shows();
            // Shorter ones are mostly names of buttons. One that is still being typed changes until it is all there.
            if (text == null || text.Split(' ').Length < 4 && !(now.Place != null && Aloud(now) && text.Length > 1))
            {
                now.Text = "";
                return;
            }
            if (now.Text != text)
            {
                if (now.Text != "" && text.Length > now.Text.Length && text.StartsWith(now.Text, StringComparison.Ordinal)) now.Typed = true;
                now.Text = text;
                now.Stays = false;
                now.At = DateTime.UtcNow;
                if (now.Place == null) now.Place = Place(one);
                return;
            }
            // Typing often rests at a comma.
            if (now.Stays || now.Typed && DateTime.UtcNow < now.At.AddSeconds(0.7)) return;
            now.Stays = true;
            if (now.Lines.Count < 3 && !now.Lines.Contains(Letters(text))) now.Lines.Add(Letters(text));
            bool aloud = hear && Aloud(now);
            string who = "";
            if (aloud)
            {
                who = Speaker(one, now.Place, ref text);
                speaking = one;
                lock (Lock) speech.Add(Json.Map("text", text, "who", who, "name", who, "spoken", false));
            }
            if (aloud ? history.Count > 0 && history[history.Count - 1].Text == text : history.Exists(i => Letters(i.Text) == Letters(text))) return;
            Remember(new Said { Text = text, Who = who, Name = who, Place = now.Place, Aloud = aloud });
        }

        /// <summary>What a text shows right now, or null when it is not on the screen.</summary>
        static string Text(object one)
        {
            try
            {
                string text = Unity.Shown(one);
                return text == null ? null : text.Replace("<noparse></noparse>", "");
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Whether this is what somebody says. Its name tells it, or the way it behaves: it is typed, or one sentence follows the other in the same place.</summary>
        static bool Aloud(Shows now)
        {
            object word;
            if (read.TryGetValue(now.Place, out word)) return true.Equals(word);
            if (Has(Last(now.Place), other) || Naming(now.Place)) return false;
            return Has(now.Place, talking) || !Has(now.Place, other) && (now.Typed || now.Lines.Count > 2);
        }

        /// <summary>Whether a text, or what it is in, is called a name.</summary>
        static bool Naming(string place)
        {
            string last = Last(place), up = Last(place.Substring(0, Math.Max(0, place.Length - last.Length - 1)));
            return !Has(last, talking) && (Has(last, naming) || Has(up, naming) && !Has(up, talking));
        }

        static string Last(string place)
        {
            return place.Substring(place.LastIndexOf('/') + 1);
        }

        /// <summary>The names of a thing and of what it is in, without the numbers that copies get.</summary>
        static string Place(object one)
        {
            string place = "";
            try
            {
                object at = Reach.Call(one, "get_transform", new List<object>());
                for (int i = 0; i < 5 && at != null; i++)
                {
                    place = Letters(Reach.Call(at, "get_name", new List<object>()) as string ?? "").Replace("/", "").Replace("(Clone)", "").Trim() + (place == "" ? "" : "/" + place);
                    at = Reach.Call(at, "get_parent", new List<object>());
                }
            }
            catch (Exception)
            {
                // It is new or on its way out.
            }
            return place;
        }

        /// <summary>Who says it: "Name: text", or the short text that stands nearest to it and is called a name.</summary>
        static string Speaker(object one, string place, ref string text)
        {
            int colon = text.IndexOf(": ", StringComparison.Ordinal);
            string start = colon > 0 ? Bare(text.Substring(0, colon)) : "";
            if (start.Length > 1 && start.Length < 24 && char.IsUpper(start[0]) && !Array.Exists(start.ToCharArray(), i => !char.IsLetterOrDigit(i) && " .'-".IndexOf(i) < 0))
            {
                text = text.Substring(colon + 2);
                return start;
            }
            string who = "";
            int most = -1;
            foreach (object near in texts)
            {
                if (Reach.Same.Equals(near, one)) continue;
                string name = Bare(Text(near) ?? "").TrimEnd(':');
                if (name == "" || name.Length > 28 || name.Split(' ').Length > 3 || !char.IsLetter(name[0])) continue;
                string[] mine = place.Split('/'), its = Place(near).Split('/');
                if (!Naming(Place(near))) continue;
                int same = 100 * Array.FindAll(mine, i => Array.IndexOf(its, i) >= 0).Length;
                // Of two beside each other it is the one with the more similar name.
                string a = Last(place), b = its[its.Length - 1];
                for (int i = 0; i < a.Length && i < b.Length && a[i] == b[i]; i++) same++;
                if (same <= most) continue;
                most = same;
                who = name;
            }
            return who;
        }

        /// <summary>Without marks such as the ones for bold.</summary>
        static string Bare(string text)
        {
            for (int from = text.IndexOf('<'), to; from >= 0 && (to = text.IndexOf('>', from)) > 0; from = text.IndexOf('<')) text = text.Remove(from, to - from + 1);
            return text.Trim();
        }

        /// <summary>Without its numbers, so that a clock is not a new text every second.</summary>
        static string Letters(string text)
        {
            var to = new StringBuilder();
            foreach (char c in text) if (!char.IsDigit(c)) to.Append(c);
            return to.ToString();
        }

        // Things that are done again and again ---------------------------------------------

        static readonly Dictionary<string, Dictionary<string, object>> running = new Dictionary<string, Dictionary<string, object>>();
        static readonly Dictionary<string, DateTime> due = new Dictionary<string, DateTime>();
        static readonly Dictionary<string, List<object>> everyone = new Dictionary<string, List<object>>();

        // Some are on from the start, such as repairs of mistakes in a game. They are written down next to this
        // file, so that they also work when the app is not open, together with the names of those that the user turned off.
        // Those with "on": false are off until the user turns them on, and stay on from then.
        static List<object> repairs = new List<object>(), refused = new List<object>(), agreed = new List<object>();
        static readonly string notes = Path.Combine(Path.GetDirectoryName(typeof(UnityLink).Assembly.Location) ?? "", "repairs.json");

        static void Repair()
        {
            try
            {
                Dictionary<string, object> kept = File.Exists(notes) ? (Dictionary<string, object>)Json.Parse(File.ReadAllText(notes)) : new Dictionary<string, object>();
                refused = Json.List(kept, "off");
                agreed = Json.List(kept, "yes");
                var more = new List<object>();
                MoreEditors(more);
                if (more.Count > 0) Begin(more, false);
                else if (kept.Count > 0) Begin(Json.List(kept, "on"), Json.Get(kept, "world") as Dictionary<string, object> ?? world, false);
            }
            catch (Exception e)
            {
                Unity.Log(e.ToString());
            }
        }

        static bool Wanted(object item)
        {
            return true.Equals(((Dictionary<string, object>)item)["on"]) ? !refused.Contains(Label(item)) : agreed.Contains(Label(item));
        }

        /// <summary>What these editors keep up all the time. When two have a repair of the same name, the last one counts.</summary>
        static void Begin(List<object> all, bool write)
        {
            var fixes = new List<object>();
            var better = new Dictionary<string, object>();
            foreach (Dictionary<string, object> editor in all)
            {
                better = Json.Get(editor, "world") as Dictionary<string, object> ?? better;
                foreach (object page in Json.List(editor, "pages"))
                    foreach (Dictionary<string, object> item in Json.List((Dictionary<string, object>)page, "values"))
                    {
                        if (!item.ContainsKey("on")) continue;
                        fixes.RemoveAll(i => Label(i) == Label(item));
                        fixes.Add(item);
                    }
            }
            Begin(fixes, better, write);
        }

        static void Begin(List<object> now, Dictionary<string, object> better, bool write)
        {
            foreach (object old in repairs) if (!now.Exists(i => Label(i) == Label(old))) Stop(Label(old));
            bool news = Json.Write(now) != Json.Write(repairs), changed = Json.Write(better) != Json.Write(world);
            repairs = now;
            if (changed) world = better;
            foreach (object one in now)
                if (Wanted(one) && (news || !running.ContainsKey(Label(one)))) running[Label(one)] = (Dictionary<string, object>)one;
            if ((news || changed) && write) Note();
        }

        static string Label(object item)
        {
            return Json.Text((Dictionary<string, object>)item, "label");
        }

        static void Note()
        {
            try
            {
                if (repairs.Count == 0) File.Delete(notes);
                else File.WriteAllText(notes, Json.Write(Json.Map("on", repairs, "off", refused, "yes", agreed, "world", world)));
                MoreNotes();
            }
            catch (Exception e)
            {
                // A folder that may not be written to. Then they only work while the app is open.
                Unity.Log(e.Message);
            }
        }

        /// <summary>What "undo" has to put back: the things that were already looked at, and their values from before.</summary>
        sealed class Before
        {
            public readonly Dictionary<object, bool> Known = new Dictionary<object, bool>(Reach.Same);
            public readonly List<KeyValuePair<List<object>, object>> Values = new List<KeyValuePair<List<object>, object>>();
        }

        static readonly Dictionary<string, Before> befores = new Dictionary<string, Before>();
        static Before noting;

        static void Stop(string label)
        {
            running.Remove(label);
            Before before;
            if (!befores.TryGetValue(label, out before)) return;
            befores.Remove(label);
            for (int i = before.Values.Count - 1; i >= 0; i--)
                try
                {
                    Values.Set(before.Values[i].Key, before.Values[i].Value);
                }
                catch (Exception)
                {
                    // It is gone, and its value with it.
                }
        }

        /// <summary>What "$0" stands for. Without anyone, it is the first thing that the steps find themselves.</summary>
        static object[] Only(object one)
        {
            return one == null ? new object[0] : new[] { one };
        }

        /// <summary>"each" is a list in the game and "all" a class of things in it; then it is done with every one of them, "$0".</summary>
        static List<object> Everyone(Dictionary<string, object> item)
        {
            string all = Json.Text(item, "all");
            if (all == "" && Json.Get(item, "each") == null) return new List<object> { null };
            if (all == "")
            {
                var each = new List<object>();
                foreach (KeyValuePair<object, object> one in Reach.Children(Values.Get(Json.List(item, "each")))) if (one.Value != null) each.Add(one.Value);
                return each;
            }
            // Looking for them takes longer than doing something with them.
            DateTime last;
            due.TryGetValue("all " + all, out last);
            if (DateTime.UtcNow >= last)
            {
                everyone[all] = new List<object>(Unity.Every(all));
                due["all " + all] = DateTime.UtcNow.AddSeconds(0.5);
            }
            return everyone[all];
        }

        static void Repeat(Dictionary<string, object> item)
        {
            string label = Json.Text(item, "label");
            DateTime last;
            due.TryGetValue(label, out last);
            if (DateTime.UtcNow < last) return;
            due[label] = DateTime.UtcNow.AddSeconds(Convert.ToDouble(Json.Get(item, "every") ?? 0.2, CultureInfo.InvariantCulture));
            long from = Clock();
            Before before = null;
            if (true.Equals(Json.Get(item, "undo")) && !befores.TryGetValue(label, out before)) befores[label] = before = new Before();
            try
            {
                foreach (object one in Everyone(item))
                {
                    // Only the first time does a thing still have its own values.
                    noting = before != null && (one == null ? before.Values.Count == 0 : !before.Known.ContainsKey(one)) ? before : null;
                    int count = noting == null ? 0 : before.Values.Count;
                    try
                    {
                        Steps(Json.List(item, "keep"), Only(one), null);
                    }
                    catch (Exception e)
                    {
                        // This one has no such part.
                        if (silent && errors++ < 20) Unity.Log(label + ": " + e.Message);
                    }
                    if (noting != null && one != null && before.Values.Count > count) before.Known[Unity.Hold(one)] = true;
                }
            }
            catch (Exception)
            {
                // Not in the menu of the game.
            }
            finally
            {
                noting = null;
                Cost(label, from);
            }
        }

        // Values -------------------------------------------------------------------------

        static object Read(List<object> path, bool any = false)
        {
            try
            {
                object value = Values.Get(path);
                return any || Values.Simple(value) ? value : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>The same, but "empty" when only the last step is missing: the player has none of this yet.</summary>
        static object Read(List<object> path, object empty)
        {
            object now = Read(path);
            if (now != null || empty == null) return now;
            try
            {
                return Values.Get(path.GetRange(0, path.Count - 1)) == null ? null : empty;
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
            if (Read(path) == null) Values.Add(path, value);
            else Values.Set(path, value);
            touched = true;
            string key = Json.Write(path);
            if (locks.ContainsKey(key)) locks[key] = new KeyValuePair<List<object>, object>(path, value);
        }

        static void Remember(Act back, string text)
        {
            undo.Add(new KeyValuePair<Act, string>(back, text));
            if (undo.Count > 50) undo.RemoveAt(0);
        }

        static void Change(List<object> path, object value, Dictionary<string, object> limits)
        {
            string label = Json.Text(limits, "label");
            object old = Read(path, Json.Get(limits, "empty"));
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
                Bring(path, value, limits);
                Remember(() => Bring(path, old, limits), label + " is back to " + Shown(old));
            }
            note = label + " is now " + Shown(Read(path) ?? value);
        }

        /// <summary>Calls the method that an editor names, with a value in the place of "$".</summary>
        static object With(Dictionary<string, object> how, object value)
        {
            List<object> with = Json.List(how, "with");
            return Values.Call((List<object>)with[0], with.GetRange(1, with.Count - 1).ConvertAll(i => "$".Equals(i) ? value : i));
        }

        /// <summary>Writes a value the way its editor says: through a method of the game, or together with the copies that the game has of it.</summary>
        static void Bring(List<object> path, object value, Dictionary<string, object> how)
        {
            if (Json.List(how, "with").Count == 0) Put(path, value);
            else
            {
                With(how, value);
                touched = true;
                string key = Json.Write(path);
                if (locks.ContainsKey(key)) locks[key] = new KeyValuePair<List<object>, object>(path, Read(path));
            }
            foreach (object other in Json.List(how, "also"))
            {
                object now = Read((List<object>)other);
                if (now != null) Put((List<object>)other, Like(now, value));
            }
        }

        static void Hold()
        {
            foreach (KeyValuePair<List<object>, object> one in new List<KeyValuePair<List<object>, object>>(locks.Values))
            {
                object now = Read(one.Key);
                if (now == null || now.Equals(one.Value)) continue;
                Values.Set(one.Key, one.Value);
                touched = true;
            }
        }

        /// <summary>What an editor says has to happen after a change, so that the game itself does not stumble over it.</summary>
        static void Settle()
        {
            foreach (object one in editors)
            {
                var editor = (Dictionary<string, object>)one;
                var steps = new List<Act>();
                if (Json.Get(editor, "statement") != null) steps.Add(() => Balance((Dictionary<string, object>)editor["statement"]));
                if (touched) foreach (object call in Json.List(editor, "after"))
                {
                    var path = (List<object>)call;
                    steps.Add(() => Values.Call(path, new List<object>()));
                }
                foreach (Act step in steps)
                    try
                    {
                        step();
                    }
                    catch (Exception)
                    {
                        // It is not there in the game's menu.
                    }
            }
            touched = false;
        }

        /// <summary>
        /// Some games keep a statement of all payments and look whether it still adds up to the money the
        /// player has. This enters what is missing, the way the game itself would.
        /// </summary>
        static void Balance(Dictionary<string, object> rule)
        {
            decimal sum = Convert.ToDecimal(rule["start"]);
            foreach (KeyValuePair<object, object> line in Reach.Children(Values.Get((List<object>)rule["lines"])))
            {
                decimal amount = Convert.ToDecimal(Reach.Inner(line.Value, rule["amount"]));
                sum += (bool)Reach.Inner(line.Value, rule["income"]) ? amount : -amount;
            }
            decimal more = Convert.ToDecimal(Values.Get((List<object>)rule["total"])) - sum;
            if (more != 0) Values.Call((List<object>)rule["add"], new List<object> { rule["text"], Math.Abs(more), more > 0 });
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
        static object ValueRow(string label, List<object> path, string sub, Dictionary<string, object> item, params object[] extra)
        {
            object now = Read(path, Json.Get(item, "empty"));
            if (now == null) return Row(label, sub == "" ? "Not there right now" : sub, "-", extra);
            Dictionary<string, object> limits = Json.Map("label", label);
            foreach (string key in new[] { "low", "high", "empty", "with", "also" }) if (Json.Get(item, key) != null) limits[key] = item[key];
            bool locked = locks.ContainsKey(Json.Write(path));
            var buttons = new List<object>();
            if (now is bool) buttons.Add(Button(Shown(now), new object[] { "flip", path, limits }, (bool)now));
            else if (Values.Number(now)) foreach (object i in Json.List(item, "add")) buttons.Add(Button("+" + Shown(i), new object[] { "add", path, i, limits }));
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
                rows.Add(ValueRow(Values.Last(found[i]), found[i], Values.Where(found[i]), Json.Map(), Button(have ? "Saved" : "Save", new object[] { have ? "unpin" : "pin", found[i] }, have)));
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
                rows.Add(ValueRow(Json.Text(item, "label"), path, Values.Where(path), Json.Map(), Button("Remove", new object[] { "unpin", path })));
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

        static List<object> ViewBack()
        {
            var rows = new List<object>();
            bool can = sources.Exists(i => ((Dictionary<string, object>)i).ContainsKey("back")), on = lines.Exists(i => i != "");
            if (can) rows.Add(Row("Go back", "The game shows the lines again. What they have already changed can stay changed.", "", new[] { Button("1 line", new object[] { "back", 1 }), Button("5 lines", new object[] { "back", 5 }), Button("20 lines", new object[] { "back", 20 }) }));
            else if (sources.Count > 0 || hear) rows.Add(Row("You can read the lines again here. This game cannot go back to them.", kind: "dim"));
            else rows.Add(Row("Remember the texts on the screen", "This game cannot go back, but you can read here what you have missed. Turn it off if the game gets slow.", "", new[] { Button(watch ? "On" : "Off", new object[] { "watch" }, watch) }));
            int here = on ? history.Count - 1 : history.Count;
            for (int i = history.Count - 1; i >= 0 && i > history.Count - 60; i--)
            {
                Said line = history[i];
                var buttons = new List<object>();
                if (i < here && Reachable(line)) buttons.Add(Button("Go back here", new object[] { "back", here - i }));
                if (hear && line.Place != null)
                {
                    bool aloud = read.ContainsKey(line.Place) ? true.Equals(read[line.Place]) : line.Aloud;
                    buttons.Add(Button(aloud ? "Never read this" : "Read this aloud", new object[] { "read", line.Place, !aloud }));
                }
                if (hear) buttons.Add(Button("Hear", new object[] { "hear", line.Text, line.Who }));
                rows.Add(Row(line.Name == "" ? line.Text : line.Name, line.Name == "" ? "" : line.Text, "", buttons.ToArray()));
            }
            if (history.Count == 0) rows.Add(Row("Nothing has been said yet", kind: "dim"));
            return rows;
        }

        static string Preview(Dictionary<string, object> preset)
        {
            var parts = new List<string>();
            foreach (object pair in Json.List(preset, "set")) if (parts.Count < 6) parts.Add(Shown(((List<object>)pair)[1]));
            return string.Join(", ", parts.ToArray());
        }

        /// <summary>A page of an editor made for this game. Page -1 has its presets.</summary>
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
            var shown = (Dictionary<string, object>)Json.List(editor, "pages")[page];
            int room = most;
            if (true.Equals(Json.Get(shown, "find"))) rows.Add(Row("Find", "Type a part of the name", "", entry: new object[] { new object[] { "find" }, filter, "text" }));
            foreach (object one in Json.List(shown, "values"))
            {
                var item = (Dictionary<string, object>)one;
                if (filter != "" && Json.Get(item, "rows") == null) continue;
                if (Json.Get(item, "keep") != null || Json.Get(item, "world") != null)
                {
                    string label = Json.Text(item, "label");
                    bool on = running.ContainsKey(label);
                    rows.Add(Row(label, Json.Text(item, "about"), "", new[] { Button(on ? "On" : "Off", new object[] { "keep", item }, on) }));
                    continue;
                }
                if (Json.Get(item, "rows") != null)
                {
                    foreach (Dictionary<string, object> made in Made(item, ref room)) rows.Add(Imported(made));
                    continue;
                }
                rows.Add(Imported(item));
            }
            if (filter != "" && rows.Count == 1) rows.Add(Row("Nothing found", kind: "dim"));
            return rows;
        }

        static object Imported(Dictionary<string, object> item)
        {
            if (Json.Get(item, "path") != null) return ValueRow(Json.Text(item, "label"), (List<object>)item["path"], Json.Text(item, "about"), item);
            string label = Words(Json.Get(item, "label"), null);
            var buttons = new List<object>();
            if (true.Equals(Json.Get(item, "more"))) buttons.Add(Button("Show more", new object[] { "more" }));
            foreach (object button in Json.List(item, "buttons"))
                buttons.Add(Button(Json.Text((Dictionary<string, object>)button, "label"), new object[] { "do", button, label }, false, Json.Get((Dictionary<string, object>)button, "ask") as string));
            return Row(label, Json.Text(item, "about"), Words(Json.Get(item, "value"), null), buttons.ToArray(), kind: Json.Text(item, "kind"));
        }

        static string filter = "";
        static int most = 100;

        /// <summary>
        /// "rows" is a list in the game, and each thing in it gets a row like "row" says, where "$0" is that thing. So an editor
        /// does not have to name them all, and they have the names that the game gives them in the user's language.
        /// </summary>
        static List<Dictionary<string, object>> Made(Dictionary<string, object> item, ref int room)
        {
            var made = new List<Dictionary<string, object>>();
            var from = (List<object>)item["rows"];
            var how = (Dictionary<string, object>)item["row"];
            List<object> skip = Json.List(item, "skip"), only = Json.List(item, "only");
            object list = Read(from, true);
            int more = 0;
            if (list != null) foreach (KeyValuePair<object, object> one in Reach.Children(list))
            {
                if (one.Value == null) continue;
                object[] own = { one.Value };
                string id = Words(Json.Get(item, "id"), own), label = Words(Json.Get(how, "label"), own);
                if (skip.Contains(id) || only.Count > 0 && !only.Contains(id) || label == "" || label == "-") continue;
                if (filter != "" && label.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (room == 0)
                {
                    more++;
                    continue;
                }
                room--;
                // The buttons come back later, when only the way to a thing is still good, not the thing itself.
                // The steps know nobody at first: what is "$1" in the row, the first thing they find, is "$0" to them.
                var row = (Dictionary<string, object>)Fill(how, new object[] { new List<object>(from) { one.Key }, "$0", "$1" }, null);
                row["label"] = label;
                row["about"] = Words(Json.Get(how, "about"), own);
                made.Add(row);
            }
            if (made.Count == 0 && more == 0 && filter == "") made.Add(Json.Map("label", list == null ? "Not there right now" : "Nothing here right now", "kind", "dim"));
            if (more > 0) made.Add(Json.Map("label", more + " more", "about", "Or type a part of the name above", "more", true));
            return made;
        }

        /// <summary>A text as it is, what a path leads to, or ["text", ...] with such parts one after the other. ["each", path, text] in there is the text for each thing of a list, "$1".</summary>
        public static string Words(object part, object[] own)
        {
            var list = part as List<object>;
            if (list == null) return part as string ?? "";
            if (!"text".Equals(list[0])) return Shown(Read((List<object>)Fill(list, own, null)));
            var to = new StringBuilder();
            foreach (object one in list.GetRange(1, list.Count - 1))
            {
                var inner = one as List<object>;
                if (inner == null || !"each".Equals(inner[0]))
                {
                    to.Append(Words(one, own));
                    continue;
                }
                object things = Read((List<object>)Fill(inner[1], own, null), true);
                bool first = true;
                if (things != null) foreach (KeyValuePair<object, object> thing in Reach.Children(things))
                {
                    if (!first) to.Append(", ");
                    first = false;
                    to.Append(Words(inner[2], new[] { own == null || own.Length == 0 ? null : own[0], thing.Value }));
                }
            }
            return to.ToString();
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
            names.Add(new[] { "back", "Back" });
            if (!names.Exists(i => i[0] == tab)) tab = names[0][0];
            List<object> rows;
            try
            {
                string[] parts = tab.Split(':');
                rows = tab == "search" ? ViewSearch() : tab == "mine" ? ViewMine() : tab == "back" ? ViewBack() : ViewImported((Dictionary<string, object>)editors[int.Parse(parts[1])], int.Parse(parts[2]));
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
                case "tab":
                    tab = (string)does[1];
                    filter = "";
                    most = 100;
                    Values.Retry();
                    break;
                case "find":
                    filter = ((string)does[1]).Trim();
                    most = 100;
                    break;
                case "more": most += 120; break;
                case "back": Back(Convert.ToInt32(does[1])); break;
                case "hear": lock (Lock) speech.Add(Json.Map("text", does[1], "who", does[2], "name", "", "again", true)); break;
                case "read":
                    read[(string)does[1]] = does[2];
                    dirty = true;
                    break;
                case "watch":
                    watch = !watch;
                    dirty = true;
                    break;
                case "keep":
                    var item = (Dictionary<string, object>)does[1];
                    string named = Json.Text(item, "label");
                    bool lasting = item.ContainsKey("on");
                    if (running.ContainsKey(named))
                    {
                        Stop(named);
                        note = named + ": off";
                    }
                    else
                    {
                        running[named] = item;
                        note = lasting ? named + ": on" : named + ": on, until you turn it off or close the game";
                    }
                    if (!lasting) break;
                    refused.Remove(named);
                    agreed.Remove(named);
                    (running.ContainsKey(named) ? agreed : refused).Add(named);
                    Note();
                    break;
                case "search": Search((string)does[1], false); break;
                case "within": Search((string)does[1], true); break;
                case "set": Change(path, Like(Read(path, Json.Get((Dictionary<string, object>)does[2], "empty")), does[3]), (Dictionary<string, object>)does[2]); break;
                case "add":
                    object now = Read(path, Json.Get((Dictionary<string, object>)does[3], "empty"));
                    Change(path, Like(now, Convert.ToDecimal(now) + Convert.ToDecimal(does[2])), (Dictionary<string, object>)does[3]);
                    break;
                case "flip": Change(path, !(bool)Read(path, Json.Get((Dictionary<string, object>)does[2], "empty")), (Dictionary<string, object>)does[2]); break;
                case "lock":
                    string key = Json.Write(path);
                    if (locks.Remove(key)) note = does[2] + " is unlocked";
                    else
                    {
                        if (Read(path) == null) throw new Exception(does[2] + " is not there right now.");
                        locks[key] = new KeyValuePair<List<object>, object>(path, Read(path));
                        note = does[2] + " stays at " + Shown(Read(path)) + " until you unlock it or close the game";
                    }
                    break;
                case "undo":
                    if (undo.Count == 0) break;
                    KeyValuePair<Act, string> last = undo[undo.Count - 1];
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
                case "do":
                    var button = (Dictionary<string, object>)does[1];
                    if (Json.List(button, "set").Count > 0) UsePreset(Json.Map("name", does[2] + ": " + button["label"], "set", button["set"]));
                    foreach (object call in Json.List(button, "call"))
                    {
                        var parts = (List<object>)call;
                        Values.Call((List<object>)parts[0], parts.GetRange(1, parts.Count - 1));
                        touched = true;
                        note = does[2] + ": " + button["label"];
                    }
                    if (Json.List(button, "do").Count > 0) Do(button, does[2] + ": " + button["label"]);
                    break;
                default: throw new Exception("Unknown: " + name);
            }
        }

        /// <summary>The steps of a button, once or with each thing of a list or a class. Fine when it worked with one of them.</summary>
        static void Do(Dictionary<string, object> button, string done)
        {
            Exception wrong = null;
            int good = 0;
            foreach (object one in Everyone(button))
                try
                {
                    Steps(Json.List(button, "do"), Only(one), null);
                    good++;
                }
                catch (Exception e)
                {
                    wrong = e;
                }
            touched = true;
            if (good == 0) throw wrong ?? new Exception("Nothing here right now");
            note = done;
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
                        lock (Lock) speech.Clear();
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
            int sent, spoken;
            object told;
            lock (Lock)
            {
                var all = new Dictionary<string, object>(report);
                all["results"] = results;
                sent = results.Count;
                all["speech"] = speech;
                spoken = speech.Count;
                told = Json.Get(report, "mine");
                text = Json.Write(all);
            }
            var answer = (Dictionary<string, object>)Json.Parse(Pipe.Ask(text));
            answered = DateTime.UtcNow;
            lock (Lock)
            {
                results.RemoveRange(0, sent);
                speech.RemoveRange(0, spoken);
                if (told != null && told == mine) mine = null;
                commands.AddRange(Json.List(answer, "commands"));
                pause = (int)(Convert.ToDouble(answer["pause"]) * 1000);
            }
        }
    }

    /// <summary>
    /// Finds, reads and writes the game's values. A path is a list. It begins with "static" and a class,
    /// or with "object", a class, the name of the thing ("*" for any) and which one of that name. Then come
    /// the names, keys or positions that lead to the value; "#" and a class is the one of that class in a list.
    /// "new", a class and a list of what to pass is a new thing of that class.
    /// "type" and a class is that class itself, to pass on.
    /// "sum" and two numbers or paths adds them, and "last" finds a thing of some class in a list, see LastOf.
    /// "prefs", a kind and a name is one of Unity's settings. ["()", a method, what to pass...] in a path is what it gives back.
    /// How a game holds its things depends on its kind: see Reach in Mono.cs and Il2Cpp.cs.
    /// </summary>
    static class Values
    {
        const int Deep = 6;
        public const int Long = 2000;

        static readonly Dictionary<string, object> things = new Dictionary<string, object>();

        public static bool Number(object value)
        {
            return value is int || value is float || value is double || value is long || value is short || value is byte || value is uint || value is ulong || value is ushort || value is sbyte || value is decimal;
        }

        public static bool Simple(object value)
        {
            return value is bool || value is string || Number(value);
        }

        /// <summary>Whether a library was made for the game, and not for Unity, .NET or this app.</summary>
        public static bool Own(string library)
        {
            foreach (string other in new[] { "RenpyTools", "UnityEngine", "Unity.", "UnityEditor", "System", "mscorlib", "netstandard", "Mono.", "Microsoft.", "Newtonsoft.", "DOTween", "DemiLib", "Sirenix.", "com.rlabrecque", "Google.", "Yarn.", "__Generated" })
                if (library.StartsWith(other, StringComparison.Ordinal)) return false;
            return true;
        }

        // Names ----------------------------------------------------------------------------

        const string Behind = ">k__BackingField";

        /// <summary>The compiler hides the value of "Gold { get; set; }" in "&lt;Gold&gt;k__BackingField".</summary>
        public static string Plain(string name)
        {
            return name.StartsWith("<", StringComparison.Ordinal) && name.EndsWith(Behind, StringComparison.Ordinal) ? name.Substring(1, name.Length - 1 - Behind.Length) : name;
        }

        public static string Hidden(string name)
        {
            return "<" + name + Behind;
        }

        public static string Bare(string name)
        {
            name = Plain(name);
            return (name.StartsWith("m_", StringComparison.Ordinal) ? name.Substring(2) : name.TrimStart('_')).ToLowerInvariant();
        }

        // Paths ----------------------------------------------------------------------------

        static int Start(List<object> path)
        {
            return !(path[0] is string) ? 1 : (string)path[0] == "object" ? 4 : (string)path[0] == "new" ? 3 : 2;  // "static" and "type"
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
            return Name(path) + ((string)path[0] != "object" ? "" : "  (" + path[2] + (Convert.ToInt32(path[3]) == 0 ? "" : " " + (Convert.ToInt32(path[3]) + 1)) + ")");
        }

        static object Root(List<object> path)
        {
            if (!(path[0] is string)) return path[0];
            string name = (string)path[1];
            if ((string)path[0] == "new") return Reach.New(name, ((List<object>)path[2]).ConvertAll(i => i is List<object> ? Get((List<object>)i) : i));
            if ((string)path[0] == "type") return Reach.TypeOf(name);
            if ((string)path[0] == "static")
            {
                object type = Reach.Class(name);
                if (type != null) return type;
                throw new Exception("not there: " + name);
            }
            string key = name + "\n" + path[2] + "\n" + path[3];
            object thing;
            if (things.TryGetValue(key, out thing) && Unity.Alive(thing)) return thing;
            // Unity goes through everything it has for this, which can be seen in a big game. So a kind of which something stays away is looked for less and less often.
            KeyValuePair<DateTime, int> miss;
            missed.TryGetValue(name, out miss);
            if (DateTime.UtcNow < miss.Key) throw new Exception("not there: " + name);
            foreach (string old in new List<string>(things.Keys)) if (old.StartsWith(name + "\n", StringComparison.Ordinal)) things.Remove(old);
            Keep(Unity.Things(name), null);
            if (things.TryGetValue(key, out thing))
            {
                missed.Remove(name);
                return thing;
            }
            missed[name] = new KeyValuePair<DateTime, int>(DateTime.UtcNow.AddSeconds(Math.Min(20, 2 << Math.Min(miss.Value, 4))), miss.Value + 1);
            throw new Exception("not there: " + name);
        }

        static readonly Dictionary<string, KeyValuePair<DateTime, int>> missed = new Dictionary<string, KeyValuePair<DateTime, int>>();

        /// <summary>The user is looking: what was not there a moment ago may be there now.</summary>
        public static void Retry()
        {
            missed.Clear();
        }

        /// <summary>Finds the live things of the game: its scripts in the open scenes, and its data files.</summary>
        static void Look(List<KeyValuePair<List<object>, object>> into)
        {
            things.Clear();
            Keep(Unity.Things(), into);
        }

        static void Keep(IEnumerable<object> found, List<KeyValuePair<List<object>, object>> into)
        {
            var count = new Dictionary<string, int>();
            foreach (object thing in found)
            {
                string name = Reach.Kind(thing);
                if (name == null) continue;
                string called = Unity.NameOf(thing);
                foreach (string by in new[] { called, "*" })
                {
                    int n;
                    count.TryGetValue(name + "\n" + by, out n);
                    count[name + "\n" + by] = n + 1;
                    things[name + "\n" + by + "\n" + n] = thing;
                    if (into != null && by != "*") into.Add(new KeyValuePair<List<object>, object>(new List<object> { "object", name, called, n }, thing));
                }
            }
        }

        public static object Get(List<object> path)
        {
            if ("prefs".Equals(path[0])) return Setting(path, "Get", null);
            if ("sum".Equals(path[0])) return Convert.ToDecimal(Worth(path[1])) + Convert.ToDecimal(Worth(path[2]));
            if ("last".Equals(path[0])) return LastOf(path);
            object more;
            if (UnityLink.More(path, out more)) return more;
            object now = Root(path);
            for (int i = Start(path); i < path.Count; i++) now = path[i] is List<object> ? Step(now, (List<object>)path[i]) : Inner(now, path[i]);
            return now;
        }

        static object Worth(object part)
        {
            return part is List<object> ? Get((List<object>)part) : part;
        }

        /// <summary>["last", a list, a position, classes...]: where the closest thing of such a class is, from that position upwards.</summary>
        static object LastOf(List<object> path)
        {
            object list = Get((List<object>)path[1]);
            for (int i = Convert.ToInt32(Worth(path[2])); i >= 0; i--) if (path.IndexOf(Reach.Kind(Reach.Inner(list, i)), 3) > 0) return i;
            throw new Exception("not there: " + path[3]);
        }

        /// <summary>["()", method, ...] has the thing do something and goes on with what comes back. Any other list is a path to the name or position.</summary>
        static object Step(object owner, List<object> how)
        {
            return "()".Equals(how[0]) ? Call(There(owner), (string)how[1], how.GetRange(2, how.Count - 2)) : Inner(owner, Get(how));
        }

        static object Call(object owner, string name, List<object> args)
        {
            return Reach.Call(owner, name, args.ConvertAll(i => i is List<object> ? Get((List<object>)i) : i));
        }

        static object There(object thing)
        {
            if (thing == null) throw new Exception("This is not there right now. Load a save first.");
            return thing;
        }

        static object Inner(object owner, object key)
        {
            There(owner);
            var kind = key as string;
            if (kind != null && kind.EndsWith("()", StringComparison.Ordinal)) return Reach.Call(owner, kind.Substring(0, kind.Length - 2), new List<object>());
            if (kind == null || !kind.StartsWith("#", StringComparison.Ordinal)) return Reach.Inner(owner, key);
            foreach (KeyValuePair<object, object> one in Reach.Children(owner)) if (one.Value != null && Reach.Kind(one.Value) == kind.Substring(1)) return one.Value;
            throw new Exception("not there: " + kind);
        }

        public static void Set(List<object> path, object value)
        {
            if ("prefs".Equals(path[0])) Setting(path, "Set", value);
            else Set(Root(path), path, Start(path), value);
        }

        static void Set(object owner, List<object> path, int at, object value)
        {
            if (at == path.Count - 1)
            {
                Reach.Place(owner, path[at], value);
                return;
            }
            object inner = Inner(owner, path[at]);
            Set(inner, path, at + 1, value);
            // It has to go back to where it came from.
            if (Reach.Copy(inner)) Reach.Place(owner, path[at], inner);
        }

        /// <summary>Unity's own store for settings, where small games also keep their money.</summary>
        static object Setting(List<object> path, string what, object value)
        {
            var kind = (string)path[1];
            return Reach.Call(Reach.Class("UnityEngine.PlayerPrefs"), what + kind.Substring(0, 1).ToUpperInvariant() + kind.Substring(1), new List<object> { path[2], value ?? (kind == "string" ? "" : (object)0) });
        }

        /// <summary>Adds what a list by names does not have yet, such as the first of a kind of thing the player owns.</summary>
        public static void Add(List<object> path, object value)
        {
            Reach.Add(Get(path.GetRange(0, path.Count - 1)), path[path.Count - 1], value);
        }

        /// <summary>Has the game do something of its own. The last part of the path is the name of it. What is passed may be a path too.</summary>
        public static object Call(List<object> path, List<object> args)
        {
            return Call(There(Get(path.GetRange(0, path.Count - 1))), (string)path[path.Count - 1], args);
        }

        /// <summary>Every simple value of the game with its path, those closest to the surface first.</summary>
        public static IEnumerable<KeyValuePair<List<object>, object>> Everything()
        {
            DateTime end = DateTime.UtcNow.AddSeconds(1.5);
            var level = new List<KeyValuePair<List<object>, object>>();
            var roots = new List<KeyValuePair<List<object>, object>>();
            Look(roots);
            foreach (KeyValuePair<List<object>, object> root in roots) Inside(root.Key, root.Value, level);
            level.AddRange(Reach.Statics());
            var seen = new Dictionary<object, bool>(Reach.Same);
            int steps = 0;
            while (level.Count > 0)
            {
                var deeper = new List<KeyValuePair<List<object>, object>>();
                foreach (KeyValuePair<List<object>, object> one in level)
                {
                    if (++steps % 500 == 0 && DateTime.UtcNow > end) yield break;
                    if (Simple(one.Value)) yield return one;
                    else if (one.Key.Count - Start(one.Key) < Deep && !Reach.OfUnity(one.Value) && !seen.ContainsKey(one.Value))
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
                foreach (KeyValuePair<object, object> inner in Reach.Children(thing))
                    if (inner.Value != null) into.Add(new KeyValuePair<List<object>, object>(new List<object>(path) { inner.Key }, inner.Value));
            }
            catch (Exception e)
            {
                // A list of the game's own making may refuse.
                Unity.Log(Name(path) + ": " + e.Message);
            }
        }
    }

    /// <summary>The app's pipe, opened through Windows itself, because Unity's own way does not work in all versions.</summary>
    static class Pipe
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll")] static extern bool ReadFile(IntPtr file, byte[] data, int size, out int done, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool WriteFile(IntPtr file, byte[] data, int size, out int done, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr file);

        // The end of the name is for tests, so that they and a game that is being played do not get mixed up.
        static readonly string name = @"\\.\pipe\renpytools" + Environment.GetEnvironmentVariable("RENPYTOOLS_PIPE");
        static readonly IntPtr none = new IntPtr(-1);
        static IntPtr pipe = none;

        /// <summary>Each message has its length in front.</summary>
        public static string Ask(string text)
        {
            if (pipe == none) pipe = CreateFileW(name, 0xC0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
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
