using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>
    /// Unity games: finding them, and having them load the connector. Newer games of the "Mono" kind have two
    /// small text lists: their code files, and what to start first. Our part is added at the end of both.
    /// Other games get a file that they load by themselves, see unity\Door.cs. Either way nothing of the game
    /// is replaced, no mod loader is needed, and taking it out leaves the game as it was.
    /// </summary>
    static class UnityGames
    {
        public const string Part = "RenpyToolsStart.dll";
        const string Dll = "RenpyToolsUnity.dll", Door = "winmm.dll", Source = "unity-source.txt";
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

        static string Beside(string exe, string name)
        {
            return Path.Combine(Path.GetDirectoryName(exe), name);
        }

        /// <summary>Whether the game has the two lists, and reads them.</summary>
        static bool Lists(string exe)
        {
            return !File.Exists(Beside(exe, "GameAssembly.dll")) && Directory.Exists(Path.Combine(Data(exe), "Managed")) && new[] { Names, Starts }.All(i => File.Exists(Path.Combine(Data(exe), i)));
        }

        /// <summary>Unity 2017 with the first Mono. Those before it have nothing that gives us a turn on the main thread.</summary>
        static bool Old(string exe)
        {
            return Directory.Exists(Path.Combine(Data(exe), "Mono")) && FileVersionInfo.GetVersionInfo(exe).FileMajorPart >= 2017;
        }

        /// <summary>Why this app cannot work with a Unity game, or null when it can.</summary>
        public static string Problem(string exe)
        {
            string folder = Path.GetDirectoryName(exe), code = Beside(exe, "GameAssembly.dll"), names = Path.Combine(Data(exe), Names);
            // Changed values would be unfair to others there, and can get the user banned.
            IEnumerable<string> parts = new[] { folder, Path.Combine(Data(exe), "Managed"), Path.Combine(Data(exe), "Plugins") }.Where(Directory.Exists).SelectMany(Directory.EnumerateFileSystemEntries).Select(Path.GetFileName);
            if (File.Exists(names)) parts = parts.Concat(Regex.Matches(File.ReadAllText(names), "\"([^\"]+\\.dll)\"").Cast<Match>().Select(i => i.Groups[1].Value));
            if (parts.Any(i => Regex.IsMatch(i, @"^(EasyAntiCheat|BattlEye|BEService|Photon|Fusion\.|Mirror\.|Mirror$|FishNet|Unity\.Netcode|com\.unity\.multiplayer)", RegexOptions.IgnoreCase)))
                return "This is an online game. Renpy Tools stays out of those: changed values are unfair to other players and can get you banned.";
            if (Lists(exe)) return null;
            if (File.Exists(code) ? !Offers(code, "il2cpp_domain_get") : !new[] { folder, Data(exe) }.Any(i => Directory.Exists(Path.Combine(i, "MonoBleedingEdge"))) && !Old(exe))
                return File.Exists(code) ? "The makers of this game have locked it against tools like this one. Renpy Tools does not break such locks." : "This Unity game is too old for this app.";
            return Taken(exe);
        }

        /// <summary>Where a program file has something: the start of its header.</summary>
        static int Head(BinaryReader file)
        {
            file.BaseStream.Position = 60;
            int head = file.ReadInt32();
            file.BaseStream.Position = head + 4;
            return head;
        }

        /// <summary>Whether a program file is for 64 bits.</summary>
        static bool Wide(string path)
        {
            using (var file = new BinaryReader(File.OpenRead(path)))
            {
                Head(file);
                return file.ReadUInt16() == 0x8664;
            }
        }

        /// <summary>Whether a library lets others call a function of this name. Only reads the list of names, because the file can be huge.</summary>
        static bool Offers(string path, string name)
        {
            try
            {
                using (var file = new BinaryReader(File.OpenRead(path)))
                {
                    int head = Head(file), sections = file.ReadInt32() >> 16;
                    file.BaseStream.Position = head + 20;
                    int more = file.ReadUInt16();
                    file.BaseStream.Position = head + 24;
                    file.BaseStream.Position = head + 24 + (file.ReadUInt16() == 0x20B ? 112 : 96);
                    uint at = file.ReadUInt32(), size = file.ReadUInt32();
                    for (int i = 0; i < sections; i++)
                    {
                        file.BaseStream.Position = head + 24 + more + 40 * i + 8;
                        uint length = file.ReadUInt32(), start = file.ReadUInt32();
                        file.ReadUInt32();
                        uint there = file.ReadUInt32();
                        if (at < start || at >= start + length) continue;
                        file.BaseStream.Position = at - start + there;
                        return Encoding.ASCII.GetString(file.ReadBytes((int)Math.Min(size, 4 << 20))).Contains("\0" + name + "\0");
                    }
                }
            }
            catch (Exception e)
            {
                App.Log(path + ": " + e.Message);
            }
            return false;
        }

        /// <summary>Whether the file that the game loads by itself is the one from this app.</summary>
        static bool Ours(string exe)
        {
            string door = Beside(exe, Door);
            return File.Exists(door) && new FileInfo(door).Length < 1 << 20 && Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(door)).Contains(string.Join("\0", Part.ToCharArray()));
        }

        /// <summary>Why there is no place for our door, or null.</summary>
        public static string Taken(string exe)
        {
            return File.Exists(Beside(exe, Door)) && !Ours(exe) ? "This game already has a file named winmm.dll from another tool. Take that tool out first." : null;
        }

        /// <summary>Puts the file that the game loads by itself next to its program, and what that one starts. Unreal games get it too.</summary>
        public static void PutDoor(string exe, params string[] parts)
        {
            Directory.CreateDirectory(Beside(exe, Editors.Folder));
            foreach (string part in parts) App.Write(Beside(exe, Editors.Folder + part), App.Asset(part));
            App.Write(Beside(exe, Door), App.Asset(Wide(exe) ? "winmm64.dll" : "winmm32.dll"));
        }

        public static void TakeDoor(string exe)
        {
            string folder = Beside(exe, Editors.Folder);
            if (Ours(exe)) File.Delete(Beside(exe, Door));
            foreach (string part in new[] { Dll, Part, "log.txt" }) if (File.Exists(folder + part)) File.Delete(folder + part);
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }

        /// <summary>Changes with everything that goes into a game through the door.</summary>
        public static string Stamp { get { return App.Sha256(App.Asset(Source)); } }

        public static bool Added(string exe)
        {
            return File.Exists(Path.Combine(Data(exe), "Managed", Dll)) || Ours(exe);
        }

        /// <summary>A mod that was made with our connector brings its own, see MoreEditors in unity\Rules.cs. It works with this app as it is, and stays.</summary>
        static bool Modded(Game game)
        {
            return Ours(game.Exe) && new[] { "mod.json", Part }.All(i => File.Exists(Beside(game.Exe, Editors.Folder + i)));
        }

        /// <summary>Also true after an update of the game, which brings lists without our part.</summary>
        public static bool Outdated(Game game)
        {
            return !Modded(game) && (game.KeptText("unity") != Stamp
                || (Lists(game.Exe) ? !new[] { Names, Starts }.All(i => Text(game, i).Contains("RenpyToolsUnity")) : !new[] { Dll, Part }.All(i => File.Exists(Beside(game.Exe, Editors.Folder + i)))));
        }

        public static void AddTo(Game game)
        {
            string problem = Problem(game.Exe);
            if (problem != null) throw new Exception(problem);
            if (Modded(game)) return;
            Change(game, () =>
            {
                TakeOut(game);  // so that it is never in there twice
                if (!Lists(game.Exe))
                {
                    PutDoor(game.Exe, Dll, Part);
                    return;
                }
                string names = Text(game, Names), starts = Text(game, Starts);
                Match name = List(names), start = Regex.Match(starts, @"^(\uFEFF?\s*\{\s*""root""\s*:\s*\[)(.*?)(\s*\]\s*\}\s*)$", RegexOptions.Singleline);
                if (!name.Success || !start.Success) throw new Exception("The lists of this Unity game look different from what this app knows.");
                App.Write(Path.Combine(Data(game.Exe), "Managed", Dll), App.Asset(Dll));
                Write(game, Names, name.Groups[1].Value + name.Groups[2].Value + ",\"" + Dll + "\"" + name.Groups[3].Value + name.Groups[4].Value + ",16" + name.Groups[5].Value);
                Write(game, Starts, start.Groups[1].Value + start.Groups[2].Value + (start.Groups[2].Value.Trim() == "" ? "" : ",") + Start + start.Groups[3].Value);
            });
            game.Keep("unity", Stamp);
        }

        public static void RemoveFrom(Game game)
        {
            if (Modded(game)) throw new Exception("A mod brought this along and needs it. The mod says how to take it out.");
            Change(game, () =>
            {
                // What the connector has written down for itself, see Repair in unity\Connector.cs. An update leaves it alone.
                foreach (string folder in new[] { Beside(game.Exe, Editors.Folder), Path.Combine(Data(game.Exe), "Managed") }) if (Directory.Exists(folder)) File.Delete(Path.Combine(folder, "repairs.json"));
                TakeOut(game);
            });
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
            TakeDoor(game.Exe);
            if (!Lists(game.Exe)) return;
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
