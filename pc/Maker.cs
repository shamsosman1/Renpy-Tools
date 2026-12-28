using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>
    /// Games made with RPG Maker MV and MZ: finding them, and having them load the connector. Such a game is a
    /// web page in a small browser, and it has a list of its plugins. Ours comes last in that list, so nothing
    /// of the game is replaced, and taking it out leaves the game as it was.
    /// </summary>
    static class MakerGames
    {
        const string Plugin = "RenpyTools.js";
        const string Entry = "{\"name\":\"RenpyTools\",\"status\":true,\"description\":\"Lets the Renpy Tools app read and change values.\",\"parameters\":{}}";
        static readonly Dictionary<string, string> titles = new Dictionary<string, string>();

        /// <summary>The folder with the page of the game: next to its program, or in "www" or "package.nw" there. Null when it is no such game.</summary>
        static string Page(string folder)
        {
            return new[] { "", "www", "package.nw", @"package.nw\www" }.Select(i => Path.Combine(folder, i)).FirstOrDefault(i => File.Exists(Path.Combine(i, @"js\plugins.js")) && new[] { "rmmz_core.js", "rpg_core.js" }.Any(k => File.Exists(Path.Combine(i, "js", k))));
        }

        /// <summary>The browser brings a few more programs along.</summary>
        public static bool Is(string exe)
        {
            return !Regex.IsMatch(Path.GetFileName(exe), @"^(chromedriver|notification_helper|nwjc|payload|crashpad_handler|unins\d*)\.exe$", RegexOptions.IgnoreCase) && Page(Path.GetDirectoryName(exe)) != null;
        }

        /// <summary>What the game calls itself. Its program is always named Game.exe.</summary>
        public static string Title(string folder)
        {
            lock (titles)
            {
                string title;
                if (titles.TryGetValue(folder, out title)) return title;
                try
                {
                    Match found = Regex.Match(File.ReadAllText(Path.Combine(Page(folder), @"data\System.json")), "\"gameTitle\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")");
                    title = Json.Parse("{\"title\":" + found.Groups[1].Value + "}").Text("title").Trim();
                }
                catch (Exception e)
                {
                    App.Log("no title in " + folder + ": " + e.Message);
                }
                return titles[folder] = string.IsNullOrEmpty(title) ? Path.GetFileName(folder) : title;
            }
        }

        /// <summary>The title without spaces, signs and the version. It stays the same in new versions.</summary>
        public static string Id(string folder)
        {
            return Regex.Replace(Regex.Replace(Title(folder), @"[(\[【（][^)\]】）]*[)\]】）]|\b(v|ver|version)?[\s.]*\d+(\.\d+)+\w*", "", RegexOptions.IgnoreCase).ToLowerInvariant(), @"[^\p{L}\p{N}]+", "");
        }

        static string List(Game game)
        {
            return Path.Combine(Page(game.Folder), @"js\plugins.js");
        }

        static string Ours(Game game)
        {
            return Path.Combine(Page(game.Folder), @"js\plugins", Plugin);
        }

        public static bool Added(Game game)
        {
            return File.Exists(Ours(game));
        }

        /// <summary>Also true after an update of the game, which brings a list without our line.</summary>
        public static bool Outdated(Game game)
        {
            return !File.ReadAllBytes(Ours(game)).SequenceEqual(App.Asset(Plugin)) || !File.ReadAllText(List(game)).Contains(Entry);
        }

        public static void AddTo(Game game)
        {
            Change(game, () =>
            {
                string list = Without(File.ReadAllText(List(game)));
                Match parts = Regex.Match(list, @"^(.*\$plugins\s*=\s*\[)(.*?)(\s*\]\s*;?\s*)$", RegexOptions.Singleline);
                if (!parts.Success) throw new Exception("The list of plugins of this game looks different from what this app knows.");
                Directory.CreateDirectory(Path.GetDirectoryName(Ours(game)));
                App.Write(Ours(game), App.Asset(Plugin));
                App.Write(List(game), Encoding.UTF8.GetBytes(parts.Groups[1].Value + parts.Groups[2].Value.TrimEnd(',') + (parts.Groups[2].Value.Trim() == "" ? "\n" : ",\n") + Entry + parts.Groups[3].Value));
            });
            game.List();
        }

        public static void RemoveFrom(Game game)
        {
            Change(game, () =>
            {
                // The list first: a game stops when a file from its list is missing.
                string list = File.ReadAllText(List(game));
                if (list.Contains(Entry)) App.Write(List(game), Encoding.UTF8.GetBytes(Without(list)));
                File.Delete(Ours(game));
            });
        }

        static string Without(string list)
        {
            return list.Replace(",\n" + Entry, "").Replace("\n" + Entry, "").Replace(Entry, "");
        }

        static void Change(Game game, Action action)
        {
            if (game.Open() != 0) throw new Exception("Close the game first.");
            try
            {
                action();
            }
            catch (UnauthorizedAccessException)
            {
                throw new Exception(Editors.NoAccess);
            }
        }
    }
}
