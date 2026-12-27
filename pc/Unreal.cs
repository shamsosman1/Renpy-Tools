using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>
    /// Games made with Unreal Engine 4 and 5: finding them, and having them load the connector. That needs UE4SS, a free
    /// tool that runs small Lua scripts in such games. The door that Unity games get (see unity\Door.cs and Start.cs) starts it
    /// and holds it back while the engine is not ready, because with its own way in it gives up on slow disks. Our script is one
    /// of its mods, so nothing of the game is replaced.
    /// </summary>
    static class UnrealGames
    {
        const string Url = "https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v4.0.0/UE4SS_v4.0.0.zip";
        const string Sum = "251ad0d1381a241750e036f5918cbf2b5d7ec58ebc608cb2dd09d459d0c81e45";
        const string Theirs = "dwmapi.dll", Script = "main.lua", Mark = "from-renpy-tools.txt", End = "-Win64-Shipping.exe";
        public const string Mb = "9";
        static readonly string Kept = Path.Combine(App.Home, "UE4SS_v4.0.0.zip");

        /// <summary>The real program of the game that lies in this folder, or null. What people start is only a small program that starts this one.</summary>
        public static string Program(string folder)
        {
            return Directory.GetDirectories(folder).Where(i => !Path.GetFileName(i).Equals("Engine", StringComparison.OrdinalIgnoreCase)).Select(i => Path.Combine(i, @"Binaries\Win64"))
                .Where(Directory.Exists).SelectMany(i => Directory.GetFiles(i, "*" + End)).FirstOrDefault();
        }

        public static bool Is(string exe)
        {
            return !Regex.IsMatch(Path.GetFileName(exe), @"^(unins\d*|.*(redist|prereq|setup|crash).*)\.exe$", RegexOptions.IgnoreCase) && Program(Path.GetDirectoryName(exe)) != null;
        }

        /// <summary>The folder of the game, also when the user chose the real program, which lies three folders deeper.</summary>
        public static string Folder(string exe)
        {
            string folder = Path.GetDirectoryName(exe);
            if (!exe.EndsWith(End, StringComparison.OrdinalIgnoreCase)) return folder;
            string above = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(folder) ?? "") ?? "");
            return !string.IsNullOrEmpty(above) && Program(above) != null ? above : folder;
        }

        /// <summary>The name of the real program without spaces and signs. The other one is renamed more often.</summary>
        public static string Id(string folder)
        {
            string name = Path.GetFileName(Program(folder));
            return Regex.Replace(name.Substring(0, name.Length - End.Length).ToLowerInvariant(), "[^a-z0-9]+", "");
        }

        static string Beside(string folder, string name)
        {
            return Path.Combine(Path.GetDirectoryName(Program(folder)), name);
        }

        /// <summary>Where UE4SS is in this game: in a folder of its own, or in older versions next to the program. Null when it is not there.</summary>
        static string Home(string folder)
        {
            return new[] { Beside(folder, "ue4ss"), Beside(folder, "") }.FirstOrDefault(i => File.Exists(Path.Combine(i, "UE4SS.dll")));
        }

        static string Ours(string folder)
        {
            return Path.Combine(Home(folder) ?? Beside(folder, "ue4ss"), @"Mods\RenpyTools");
        }

        /// <summary>Whether UE4SS came from this app. The user may have their own, with other mods.</summary>
        static bool Brought(string folder)
        {
            return File.Exists(Beside(folder, @"ue4ss\" + Mark));
        }

        /// <summary>Why this app cannot work with an Unreal game, or null when it can.</summary>
        public static string Problem(string folder)
        {
            // Changed values would be unfair to others there, and can get the user banned.
            if (new[] { folder, Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Program(folder)))), Beside(folder, "") }.SelectMany(Directory.EnumerateFileSystemEntries).Any(i => Regex.IsMatch(Path.GetFileName(i), "^(EasyAntiCheat|BattlEye|BEService|start_protected_game)", RegexOptions.IgnoreCase)))
                return "This is an online game. Renpy Tools stays out of those: changed values are unfair to other players and can get you banned.";
            return Home(folder) == null ? UnityGames.Taken(Program(folder)) : null;
        }

        public static bool Added(string folder)
        {
            return Home(folder) != null && File.Exists(Path.Combine(Ours(folder), "Scripts", Script));
        }

        public static bool Outdated(Game game)
        {
            return !File.ReadAllBytes(Path.Combine(Ours(game.Folder), "Scripts", Script)).SequenceEqual(App.Asset(Script)) || Brought(game.Folder) && game.KeptText("unity") != UnityGames.Stamp;
        }

        /// <summary>True when the user has to agree to a download first.</summary>
        public static bool Needs(Game game)
        {
            return game.IsUnreal && Home(game.Folder) == null && !File.Exists(Kept);
        }

        static void Fetch()
        {
            if (File.Exists(Kept)) return;
            string part = Kept + ".part";
            Directory.CreateDirectory(App.Home);
            try
            {
                Web.Download(Url, part, Sum, null);
                File.Move(part, Kept);
            }
            finally
            {
                File.Delete(part);
            }
        }

        public static void AddTo(Game game)
        {
            string problem = Problem(game.Folder);
            if (problem != null) throw new Exception(problem);
            Change(game, () =>
            {
                if (Home(game.Folder) == null)
                {
                    Fetch();
                    using (ZipArchive zip = ZipFile.OpenRead(Kept))
                        foreach (ZipArchiveEntry file in zip.Entries.Where(i => i.Name != "" && i.Name != Theirs && !i.FullName.Replace('\\', '/').StartsWith("ue4ss/Mods/")))
                        {
                            string to = Beside(game.Folder, file.FullName.Replace('/', '\\'));
                            Directory.CreateDirectory(Path.GetDirectoryName(to));
                            file.ExtractToFile(to, true);
                        }
                    App.Write(Beside(game.Folder, @"ue4ss\" + Mark), Encoding.UTF8.GetBytes("Renpy Tools put UE4SS here, and takes it out again. " + Url + "\r\n"));
                }
                if (Brought(game.Folder)) UnityGames.PutDoor(Program(game.Folder), UnityGames.Part);
                Directory.CreateDirectory(Path.Combine(Ours(game.Folder), "Scripts"));
                App.Write(Path.Combine(Ours(game.Folder), "Scripts", Script), App.Asset(Script));
                // This file switches a mod on, and leaves the list of the user's own mods alone.
                App.Write(Path.Combine(Ours(game.Folder), "enabled.txt"), new byte[0]);
            });
            game.Keep("unity", UnityGames.Stamp);
            game.List();
        }

        /// <summary>UE4SS itself only goes when it came from this app and no other mod needs it.</summary>
        public static void RemoveFrom(Game game)
        {
            Change(game, () =>
            {
                string home = Home(game.Folder);
                if (home == null) return;
                if (Directory.Exists(Ours(game.Folder))) Directory.Delete(Ours(game.Folder), true);
                if (!Brought(game.Folder) || Directory.Exists(Path.Combine(home, "Mods")) && Directory.EnumerateFileSystemEntries(Path.Combine(home, "Mods")).Any()) return;
                // The door first, so that the game never looks for something that is gone.
                UnityGames.TakeDoor(Program(game.Folder));
                Directory.Delete(home, true);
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
    }
}
