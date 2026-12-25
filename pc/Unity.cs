using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>
    /// Unity games: finding them, and having them load the connector. A Unity game has two small text
    /// lists: its code files, and what to start first. Our part is added at the end of both, so nothing
    /// of the game is replaced and no mod loader is needed. Taking it out leaves the lists as they were.
    /// </summary>
    static class UnityGames
    {
        const string Dll = "RenpyToolsUnity.dll", Source = "Connector.cs";
        const string Names = "ScriptingAssemblies.json", Starts = "RuntimeInitializeOnLoads.json";
        const string Start = "{\"assemblyName\":\"RenpyToolsUnity\",\"nameSpace\":\"RenpyTools\",\"className\":\"UnityLink\",\"methodName\":\"Start\",\"loadTypes\":1,\"isUnityClass\":false}";

        /// <summary>The folder with the data of a program, whether it is there or not.</summary>
        static string Data(string exe)
        {
            return Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe) + "_Data");
        }

        public static bool Is(string exe)
        {
            return File.Exists(Path.Combine(Data(exe), "globalgamemanagers")) || File.Exists(Path.Combine(Data(exe), "data.unity3d"));
        }

        /// <summary>Why this app cannot work with a Unity game, or null when it can.</summary>
        public static string Problem(string exe)
        {
            string managed = Path.Combine(Data(exe), "Managed"), folder = Path.GetDirectoryName(exe);
            // Changed values would be unfair to others there, and can get the user banned.
            if (new[] { folder, managed, Path.Combine(Data(exe), "Plugins") }.Where(Directory.Exists).SelectMany(Directory.EnumerateFileSystemEntries).Select(Path.GetFileName)
                .Any(i => Regex.IsMatch(i, @"^(EasyAntiCheat|BattlEye|BEService|Photon|Fusion\.|Mirror\.|Mirror$|FishNet|Unity\.Netcode|com\.unity\.multiplayer)", RegexOptions.IgnoreCase)))
                return "This is an online game. Renpy Tools stays out of those: changed values are unfair to other players and can get you banned.";
            if (File.Exists(Path.Combine(folder, "GameAssembly.dll")) || !Directory.Exists(managed))
                return "This Unity game was built in a way (IL2CPP) that this app cannot open yet.";
            return File.Exists(Path.Combine(Data(exe), Names)) && File.Exists(Path.Combine(Data(exe), Starts)) ? null : "This Unity game is too old for this app.";
        }

        public static bool Added(string exe)
        {
            return File.Exists(Path.Combine(Data(exe), "Managed", Dll));
        }

        /// <summary>Also true after an update of the game, which brings lists without our part.</summary>
        public static bool Outdated(Game game)
        {
            return game.KeptText("unity") != App.Sha256(App.Asset(Source)) || !new[] { Names, Starts }.All(i => Text(game, i).Contains("RenpyToolsUnity"));
        }

        public static void AddTo(Game game)
        {
            string problem = Problem(game.Exe);
            if (problem != null) throw new Exception(problem);
            Change(game, () =>
            {
                TakeOut(game);  // so that it is never in there twice
                string names = Text(game, Names), starts = Text(game, Starts);
                Match name = List(names), start = Regex.Match(starts, @"^(\uFEFF?\s*\{\s*""root""\s*:\s*\[)(.*?)(\s*\]\s*\}\s*)$", RegexOptions.Singleline);
                if (!name.Success || !start.Success) throw new Exception("The lists of this Unity game look different from what this app knows.");
                App.Write(Path.Combine(Data(game.Exe), "Managed", Dll), App.Asset(Dll));
                Write(game, Names, name.Groups[1].Value + name.Groups[2].Value + ",\"" + Dll + "\"" + name.Groups[3].Value + name.Groups[4].Value + ",16" + name.Groups[5].Value);
                Write(game, Starts, start.Groups[1].Value + start.Groups[2].Value + (start.Groups[2].Value.Trim() == "" ? "" : ",") + Start + start.Groups[3].Value);
            });
            game.Keep("unity", App.Sha256(App.Asset(Source)));
        }

        public static void RemoveFrom(Game game)
        {
            Change(game, () => TakeOut(game));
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

        /// <summary>The lists first: a game that lists a file it does not have could fail to start.</summary>
        static void TakeOut(Game game)
        {
            string names = Text(game, Names), starts = Text(game, Starts);
            if (starts.Contains(Start)) Write(game, Starts, starts.Replace("," + Start, "").Replace(Start + ",", "").Replace(Start, ""));
            Match name = List(names);
            List<string> all = name.Groups[2].Value.Split(',').ToList(), types = name.Groups[4].Value.Split(',').ToList();
            int at = all.FindIndex(i => i.Trim() == "\"" + Dll + "\"");
            if (at >= 0 && at < types.Count)
            {
                all.RemoveAt(at);
                types.RemoveAt(at);
                Write(game, Names, name.Groups[1].Value + string.Join(",", all) + name.Groups[3].Value + string.Join(",", types) + name.Groups[5].Value);
            }
            File.Delete(Path.Combine(Data(game.Exe), "Managed", Dll));
        }

        /// <summary>The names are the second group, their kinds the fourth.</summary>
        static Match List(string names)
        {
            return Regex.Match(names, @"^(\uFEFF?\s*\{\s*""names""\s*:\s*\[)([^\]]+?)(\s*\]\s*,\s*""types""\s*:\s*\[)([^\]]+?)(\s*\]\s*\}\s*)$");
        }

        static string Text(Game game, string name)
        {
            return Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Data(game.Exe), name)));
        }

        static void Write(Game game, string name, string text)
        {
            App.Write(Path.Combine(Data(game.Exe), name), Encoding.UTF8.GetBytes(text));
        }
    }
}
