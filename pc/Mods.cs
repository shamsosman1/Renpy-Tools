using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>Finds what was added to a game later, and turns it off by moving it out of the game's folder. Nothing is deleted.</summary>
    static class Mods
    {
        public sealed class Mod
        {
            /// <summary>Below the "game" folder and without the ending, because a script and its compiled copy belong together.</summary>
            public string Name;
            public bool On, Blamed;
            public List<string> Files = new List<string>();
        }

        const string Off = "renpytools_off";
        static readonly string[] Kinds = { ".rpy", ".rpyc", ".rpym", ".rpymc", ".rpa" };
        static readonly string[] Ours = { "renpytools", "zz_voices", "saves", "cache" };

        static string Key(string name)
        {
            return Regex.Replace(name, @"\.(rpymc?|rpyc?|rpa)$", "", RegexOptions.IgnoreCase);
        }

        static IEnumerable<FileSystemInfo> Inside(string folder)
        {
            if (!Directory.Exists(folder)) return new FileSystemInfo[0];
            return new DirectoryInfo(folder).GetFileSystemInfos().Where(i => (i is DirectoryInfo || Kinds.Contains(i.Extension.ToLowerInvariant())) && !Ours.Contains(Key(i.Name).ToLowerInvariant()));
        }

        /// <summary>What was turned off, and everything that came into the folder at least an hour after the game did.</summary>
        public static List<Mod> All(Game game)
        {
            DateTime since = File.GetCreationTimeUtc(game.Exe).AddHours(1);
            object[] chosen = game.KeptList("mods");
            var all = new SortedDictionary<string, Mod>(StringComparer.OrdinalIgnoreCase);
            string blamed = Crash(game);
            foreach (bool on in new[] { true, false })
                // Some games have a folder of their own for mods.
                foreach (string part in new[] { "", "mods\\" })
                    foreach (FileSystemInfo one in Inside(Path.Combine(on ? game.InGame("") : Path.Combine(game.Folder, Off), part)))
                    {
                        string name = part + Key(one.Name);
                        if (part == "" && one.Name.ToLowerInvariant() == "mods") continue;
                        if (on && one.CreationTimeUtc < since && !chosen.Contains(name)) continue;
                        Mod mod;
                        if (!all.TryGetValue(name, out mod)) all[name] = mod = new Mod { Name = name, On = on };
                        mod.Files.Add(part + one.Name);
                        mod.Blamed |= on && Regex.IsMatch(blamed, "[\"/]game/" + Regex.Escape((part + (one is DirectoryInfo ? one.Name + "/" : Key(one.Name) + ".")).Replace('\\', '/')), RegexOptions.IgnoreCase);
                    }
            return all.Values.ToList();
        }

        /// <summary>What Ren'Py wrote when the game last stopped with an error. It names scripts, but not the archive one came from.</summary>
        static string Crash(Game game)
        {
            string file = new[] { "traceback.txt", "errors.txt" }.Select(i => Path.Combine(game.Folder, i)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            return file == null ? "" : File.ReadAllText(file);
        }

        public static void Turn(Game game, Mod mod)
        {
            string inside = game.InGame(""), outside = Path.Combine(game.Folder, Off);
            foreach (string file in mod.Files)
            {
                string from = Path.Combine(mod.On ? inside : outside, file), to = Path.Combine(mod.On ? outside : inside, file);
                if (File.Exists(to) || Directory.Exists(to)) throw new Exception("There is already something with this name: " + to);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                Directory.Move(from, to);
            }
        }

        /// <summary>For a mod that came together with the game, or before it.</summary>
        public static void Choose(Game game, string file)
        {
            string inside = game.InGame("").TrimEnd('\\') + "\\", name = file.StartsWith(inside, StringComparison.OrdinalIgnoreCase) ? file.Substring(inside.Length) : "";
            if (name == "" || !Regex.IsMatch(name, @"^(mods\\)?[^\\]+$", RegexOptions.IgnoreCase)) throw new Exception("Choose a file that lies in the \"game\" folder of this game.");
            game.Keep("mods", game.KeptList("mods").Concat(new object[] { Key(name) }).Distinct().ToArray());
        }
    }
}
