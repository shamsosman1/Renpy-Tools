using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>The connector and the editors, and putting them into games. The same rules as in Editors.java.</summary>
    static class Editors
    {
        public const string Folder = @"renpytools\";
        public const string Link = "zz_renpytools_link.rpy";
        const string Tools = "zz_renpytools_tools.rpy";
        const string Editor = "zz_renpytools_editor.rpy";
        /// <summary>The highest version of the file format that this app understands.</summary>
        const int Format = 1;
        /// <summary>The same for the list of official editors. 2 is an editor for a Unity game: a list of values and buttons.</summary>
        const int Newest = 6;
        public const string NoAccess = "Windows does not let this app write into the game's folder. Move the game to a folder of your own, such as Documents.";

        // The connector ------------------------------------------------------------------

        /// <summary>Adds the connector, and the official editor when there is one. Also updates both.</summary>
        public static void AddTo(Game game)
        {
            if (game.IsUnity)
            {
                UnityGames.AddTo(game);
                return;
            }
            if (game.IsMaker)
            {
                MakerGames.AddTo(game);
                return;
            }
            if (game.IsUnreal)
            {
                UnrealGames.AddTo(game);
                return;
            }
            Put(game, Link, App.Asset(Link));
            Put(game, Tools, App.Asset(Tools));
            Dictionary<string, object> official = Official(game), now = Now(game);
            if (official != null && (now.Count == 0 || now.Yes("official"))) UseOfficial(game, official);
            if (Voices.On(game)) Voices.TurnOn(game);
            game.List();
        }

        /// <summary>True when this app brings a newer connector or official editor than the game has.</summary>
        public static bool Outdated(Game game)
        {
            if (game.IsUnity) return UnityGames.Outdated(game);
            if (game.IsMaker) return MakerGames.Outdated(game);
            if (game.IsUnreal) return UnrealGames.Outdated(game);
            if (!Same(game, Link) || !Same(game, Tools) || Voices.Outdated(game)) return true;
            Dictionary<string, object> official = Official(game), now = Now(game);
            return official != null && now.Yes("official") && now.Number("version") < official.Number("version");
        }

        /// <summary>True when the game runs an editor of somebody else instead of the official one. Only the user replaces it.</summary>
        public static bool Own(Game game)
        {
            Dictionary<string, object> now = Now(game);
            return now.Count > 0 && !now.Yes("official");
        }

        /// <summary>True when an official editor came out after the user chose one of somebody else.</summary>
        public static bool Newer(Game game)
        {
            Dictionary<string, object> official = Official(game);
            return official != null && Own(game) && Now(game).Number("over") < official.Number("version");
        }

        /// <summary>Updates these games and says what became of each. One that cannot be updated now does not stop the others.</summary>
        public static string UpdateAll(List<Game> games)
        {
            var done = new List<string>();
            var said = new List<string>();
            foreach (Game game in games)
            {
                try
                {
                    AddTo(game);
                    done.Add(game.Name);
                }
                catch (Exception e)
                {
                    App.Log(e.ToString());
                    said.Add(Lang.T("Not updated: " + game.Name + ": " + e.Message));
                }
            }
            bool wrong = said.Count > 0;
            if (done.Count > 0) said.Insert(0, Lang.T("Updated: " + string.Join(", ", done) + ". If one of them is open, close it fully and open it again."));
            if (wrong) throw new Exception(string.Join("\n", said));
            return string.Join("\n", said);
        }

        public static void RemoveFrom(Game game)
        {
            if (!game.IsRenpy)
            {
                if (game.IsMaker) MakerGames.RemoveFrom(game);
                else if (game.IsUnreal) UnrealGames.RemoveFrom(game);
                else UnityGames.RemoveFrom(game);
                game.Forget();
                return;
            }
            foreach (string name in new[] { Link, Tools, Editor }) Remove(game, name);
            Voices.TurnOff(game);
            string folder = game.InGame(Folder);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
            game.Forget();
        }

        /// <summary>Whether the game has the file as this app brings it.</summary>
        public static bool Same(Game game, string name)
        {
            string path = game.InGame(Folder + name);
            return File.Exists(path) && File.ReadAllBytes(path).SequenceEqual(App.Asset(name));
        }

        public static void Put(Game game, string name, byte[] data)
        {
            if (!Directory.Exists(game.InGame(""))) throw new Exception("The folder of this game is gone: " + game.Folder);
            try
            {
                Directory.CreateDirectory(game.InGame(Folder));
                // Without the compiled copy, no game can run an old version by mistake.
                File.Delete(game.InGame(Folder + name + "c"));
                App.Write(game.InGame(Folder + name), data);
            }
            catch (UnauthorizedAccessException)
            {
                throw new Exception(NoAccess);
            }
        }

        public static void Remove(Game game, string name)
        {
            if (!Directory.Exists(game.InGame(Folder))) return;
            File.Delete(game.InGame(Folder + name));
            File.Delete(game.InGame(Folder + name + "c"));
        }

        // Official editors -----------------------------------------------------------------

        /// <summary>The editor with code that the game has now: name, version, official.</summary>
        public static Dictionary<string, object> Now(Game game)
        {
            return File.Exists(game.InGame(Folder + Editor)) ? game.KeptObject("editor") : new Dictionary<string, object>();
        }

        /// <summary>The newest official editor for a game, or null.</summary>
        public static Dictionary<string, object> Official(Game game)
        {
            Dictionary<string, object> inside = Find(Json.Parse(Encoding.UTF8.GetString(App.Asset("index.json"))), game);
            Dictionary<string, object> newer = Settings.Copy("editors").Get(game.Id) as Dictionary<string, object>;
            return newer != null && (inside == null || newer.Number("version") > inside.Number("version")) ? newer : inside;
        }

        static Dictionary<string, object> Find(Dictionary<string, object> index, Game game)
        {
            string id = game.Id;
            return index.List("editors").OfType<Dictionary<string, object>>().FirstOrDefault(i =>
                i.List("pc").Contains(id) && (i.Get("format") == null || i.Number("format") <= Newest));
        }

        /// <summary>The official editor for a game that is not made with Ren'Py, or null. It stays in this app, and the game gets it over the connection.</summary>
        public static Dictionary<string, object> ToSend(Game game)
        {
            Dictionary<string, object> official = game.IsRenpy ? null : Official(game);
            return official == null ? null : Json.Parse(official.Text("code") != "" ? official.Text("code") : Encoding.UTF8.GetString(App.Asset(official.Text("file"))));
        }

        public static void UseOfficial(Game game, Dictionary<string, object> editor)
        {
            Put(game, Editor, editor.Get("code") == null ? App.Asset(editor.Text("file")) : Encoding.UTF8.GetBytes(editor.Text("code")));
            game.Keep("editor", new Dictionary<string, object> { { "name", editor.Text("name") }, { "version", editor.Number("version") }, { "official", true } });
        }

        public static void StopEditor(Game game)
        {
            Remove(game, Editor);
            game.Keep("editor", null);
        }

        /// <summary>Looks for newer official editors on GitHub. Returns what it found.</summary>
        public static string Refresh()
        {
            Dictionary<string, object> index = Json.Parse(Encoding.UTF8.GetString(Web.Get(Web.Files + "editors/index.json", 1 << 20)));
            var found = new List<string>();
            foreach (Game game in Game.All())
            {
                Dictionary<string, object> there = Find(index, game), here = Official(game);
                if (there == null || here != null && here.Number("version") >= there.Number("version")) continue;
                byte[] code = Web.Get(Web.Files + "editors/" + there.Text("file"), 4 << 20);
                if (App.Sha256(code) != there.Text("sha256")) throw new Exception("The download of the editor for " + game.Name + " is damaged.");
                there["code"] = Encoding.UTF8.GetString(code);
                Dictionary<string, object> all = Settings.Copy("editors");
                all[game.Id] = there;
                Settings.Set("editors", all);
                found.Add(game.Name);
            }
            return string.Join(", ", found);
        }

        // Editors from files -----------------------------------------------------------------

        /// <summary>An editor that is a Ren'Py script. It does not say for which game it is.</summary>
        static Dictionary<string, object> Script(string code)
        {
            Match name = Regex.Match(code, @"\.register\(\s*u?(?:""([^""\n]+)""|'([^'\n]+)')");
            return new Dictionary<string, object> {
                { "renpytools", Format }, { "name", name.Success ? name.Groups[1].Value + name.Groups[2].Value : "Editor" }, { "package", "" }, { "code", code },
            };
        }

        /// <summary>Reads an editor file and refuses anything that is not exactly what it should be.</summary>
        public static Dictionary<string, object> Parse(byte[] file)
        {
            Dictionary<string, object> from;
            string text = Encoding.UTF8.GetString(file).TrimStart('\uFEFF');
            if (!text.TrimStart().StartsWith("{") && text.Contains("renpytools_link")) return Script(text);
            try
            {
                from = Json.Parse(text);
                if (!from.ContainsKey("renpytools")) throw new Exception("");
            }
            catch (Exception)
            {
                throw new Exception("This is not an editor file for Renpy Tools.");
            }
            if (from.Number("renpytools") > Format) throw new Exception("This editor needs a newer version of Renpy Tools.");
            var pages = new List<object>();
            foreach (object page in from.List("pages"))
            {
                var values = new List<object>();
                foreach (object value in (page as Dictionary<string, object>).List("values"))
                {
                    var one = value as Dictionary<string, object>;
                    var clean = new Dictionary<string, object> { { "label", Need(one, "label") }, { "path", GoodPath(one.Get("path")) }, { "about", one.Text("about") } };
                    foreach (string limit in new[] { "low", "high" }) if (one.Get(limit) != null) clean[limit] = Number(one.Get(limit), limit);
                    clean["add"] = one.List("add").Select(i => Number(i, "add")).ToArray();
                    values.Add(clean);
                }
                pages.Add(new Dictionary<string, object> { { "title", Need(page as Dictionary<string, object>, "title") }, { "values", values.ToArray() } });
            }
            var presets = new List<object>();
            foreach (object preset in from.List("presets"))
            {
                var set = new List<object>();
                foreach (object pair in (preset as Dictionary<string, object>).List("set"))
                {
                    var both = pair as object[];
                    if (both == null || both.Length != 2 || both[1] == null || both[1] is object[] || both[1] is Dictionary<string, object>) throw Mistake("a value in a preset");
                    set.Add(new[] { GoodPath(both[0]), both[1] });
                }
                presets.Add(new Dictionary<string, object> { { "name", Need(preset as Dictionary<string, object>, "name") }, { "set", set.ToArray() } });
            }
            var good = new Dictionary<string, object> {
                { "renpytools", Format }, { "name", Need(from, "name") }, { "author", from.Text("author") }, { "package", Need(from, "package") },
                { "game", from.Text("game") }, { "made_for", from.Text("made_for") }, { "pages", pages.ToArray() }, { "presets", presets.ToArray() },
            };
            if (from.Get("code") != null) good["code"] = Need(from, "code");
            if (pages.Count + presets.Count == 0 && !good.ContainsKey("code")) throw Mistake("it is empty");
            return good;
        }

        static Exception Mistake(string what)
        {
            return new Exception("There is a mistake in this editor file: " + what);
        }

        static string Need(Dictionary<string, object> from, string key)
        {
            if (from == null || !(from.Get(key) is string) || from.Text(key).Trim() == "") throw Mistake(key + " is empty");
            return from.Text(key);
        }

        static object Number(object value, string key)
        {
            if (value is int || value is long || value is decimal || value is double) return value;
            throw Mistake(key);
        }

        static object GoodPath(object value)
        {
            var path = value as object[];
            if (path == null || path.Length < 2) throw Mistake("a path is too short");
            for (int i = 0; i < path.Length; i++)
            {
                if (!(path[i] is string || i > 0 && path[i] is int)) throw Mistake("a path has a wrong part");
                // Names such as __class__ lead out of the game's values, and names() would run something of the game.
                if (path[i] is string && (((string)path[i]).StartsWith("__") || ((string)path[i]).EndsWith("()"))) throw Mistake("a path has a hidden name");
            }
            return path;
        }

        /// <summary>Program code can be anything, so it is not for every game.</summary>
        public static void Allow(Game game, Dictionary<string, object> editor)
        {
            if (!editor.ContainsKey("code")) return;
            if (!game.IsRenpy) throw new Exception("This editor contains program code for a Ren'Py game, and this game is not made with Ren'Py.");
            Dictionary<string, object> official = Official(game);
            if (official != null && official.Yes("only_lists")) throw new Exception("There are pupils of a school in this game. So the app takes only its official editor and lists of values for it, and no editors with program code.");
        }

        /// <summary>Uses an editor file. One with code goes into the game's folder; the others only stay in this app.</summary>
        public static string Use(Game game, Dictionary<string, object> editor)
        {
            string name = editor.Text("name");
            if (editor.ContainsKey("code"))
            {
                Allow(game, editor);
                Dictionary<string, object> official = Official(game);
                if (Saves.Files(game).Count > 0) Saves.BackUp(game, " (before " + string.Concat(name.Where(i => char.IsLetterOrDigit(i) || " .-_".Contains(i))) + ")");
                Put(game, Editor, Encoding.UTF8.GetBytes(editor.Text("code")));
                game.Keep("editor", new Dictionary<string, object> { { "name", name }, { "version", 0 }, { "official", false }, { "over", official == null ? 0 : official.Number("version") } });
                return name + " is added. It starts the next time you open the game.";
            }
            DropImported(game, name);
            game.Keep("editors", game.KeptList("editors").Concat(new object[] { editor }).ToArray());
            return name + " is added.";
        }

        public static void DropImported(Game game, string name)
        {
            game.Keep("editors", game.KeptList("editors").Where(i => (i as Dictionary<string, object>).Text("name") != name).ToArray());
        }

        /// <summary>The user's own values and presets as an editor file.</summary>
        public static byte[] Export(Game game)
        {
            Dictionary<string, object> mine = game.KeptObject("mine"), official = Official(game);
            if (mine.List("values").Length == 0) throw new Exception("Save some values in the game first: open the editor there, search, and tap Save.");
            string name = "My values for " + game.Name;
            return Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> {
                { "renpytools", Format }, { "name", name }, { "package", official == null ? "pc." + game.Id : official.Text("package") }, { "game", game.Name }, { "made_for", game.KeptText("game") },
                { "pages", new[] { new Dictionary<string, object> { { "title", name }, { "values", mine.List("values") } } } },
                { "presets", mine.List("presets") },
            }));
        }
    }
}
