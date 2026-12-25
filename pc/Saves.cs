using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace RenpyTools
{
    /// <summary>Copies of a game's saves, one zip file each, in the same form as on the phone. They stay on this computer.</summary>
    static class Saves
    {
        /// <summary>
        /// On a computer, Ren'Py keeps every save twice: next to the game, and in the user's own
        /// folder. It loads the newer one, so a restored save has to go into both.
        /// </summary>
        static List<string> Places(Game game)
        {
            return new[] { game.InGame("saves"), game.KeptText("saves") }.Where(i => i != "" && Directory.Exists(i)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The newest copy of each file.</summary>
        public static Dictionary<string, FileInfo> Files(Game game)
        {
            var found = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (FileInfo file in Places(game).SelectMany(i => new DirectoryInfo(i).GetFiles()))
            {
                if (file.Extension == ".tmp" || file.Extension == ".new") continue;
                FileInfo other;
                if (!found.TryGetValue(file.Name, out other) || file.LastWriteTimeUtc > other.LastWriteTimeUtc) found[file.Name] = file;
            }
            return found;
        }

        public static string Folder(Game game)
        {
            // Two versions of one game share their name, so a part of the folder's sum tells them apart.
            string name = string.Concat(Path.GetFileName(game.Folder).Where(i => !Path.GetInvalidFileNameChars().Contains(i)));
            return Path.Combine(App.Home, "backups", name + " " + App.Sha256(System.Text.Encoding.UTF8.GetBytes(game.Folder.ToLowerInvariant())).Substring(0, 6));
        }

        /// <summary>Newest first.</summary>
        public static List<string> Backups(Game game)
        {
            return Directory.Exists(Folder(game)) ? Directory.GetFiles(Folder(game), "*.zip").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList() : new List<string>();
        }

        static string NewName(Game game, string why)
        {
            Directory.CreateDirectory(Folder(game));
            return Path.Combine(Folder(game), DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") + why + ".zip");
        }

        /// <summary>Returns the new backup. `why` becomes part of its name.</summary>
        public static string BackUp(Game game, string why)
        {
            Dictionary<string, FileInfo> files = Files(game);
            if (files.Count == 0)
                throw new Exception(game.KeptText("saves") == "" ? "Start the game once with Renpy Tools, so that this app learns where its saves are." : game.Name + " has no saves yet.");
            string done = NewName(game, why), part = done + ".part";
            try
            {
                using (ZipArchive zip = ZipFile.Open(part, ZipArchiveMode.Create))
                    foreach (FileInfo file in files.Values) zip.CreateEntryFromFile(file.FullName, file.Name);
                File.Move(part, done);
            }
            finally
            {
                File.Delete(part);
            }
            App.Log(game.Name + ": " + files.Count + " files backed up to " + done);
            return done;
        }

        /// <summary>The saves in a backup. The game's settings are in the backup too, but are not offered.</summary>
        public static List<string> In(string backup)
        {
            using (ZipArchive zip = ZipFile.OpenRead(backup))
                return zip.Entries.Select(i => i.FullName).Where(i => Regex.IsMatch(i, @"^[^/\\:]+\.save$")).OrderBy(i => i, StringComparer.Ordinal).ToList();
        }

        /// <summary>"1-6-LT1.save" is page 1, slot 6.</summary>
        public static string Title(string save)
        {
            string slot = Regex.Replace(save, @"(-LT\d+)?\.save$", "");
            if (Regex.IsMatch(slot, @"^\d+-\d+$")) return "Page " + slot.Replace("-", ", slot ");
            if (slot.StartsWith("auto-")) return "Autosave " + slot.Substring(5);
            if (slot.StartsWith("quick-")) return "Quick save " + slot.Substring(6);
            if (slot.StartsWith("renpytools-")) return "Time machine " + slot.Substring(11);
            if (slot.StartsWith("_reload-")) return "Where the game was closed (" + slot.Substring(8) + ")";
            return slot;
        }

        /// <summary>Puts saves from a backup back over those the game has now. Saves that are not in it stay.</summary>
        public static string Restore(Game game, string backup, List<string> names)
        {
            List<string> places = Places(game);
            if (places.Count == 0) throw new Exception("Start the game once with Renpy Tools, so that this app learns where its saves are.");
            if (Files(game).Count > 0) BackUp(game, " (before a restore)");
            using (ZipArchive zip = ZipFile.OpenRead(backup))
            {
                foreach (string name in names)
                {
                    ZipArchiveEntry entry = zip.GetEntry(name);
                    foreach (string place in places)
                    {
                        string target = Path.Combine(place, name), part = target + ".tmp";
                        entry.ExtractToFile(part, true);  // keeps the time, by which games find the newest save
                        if (File.Exists(target)) File.Replace(part, target, null);
                        else File.Move(part, target);
                        File.SetLastWriteTime(target, entry.LastWriteTime.DateTime);
                    }
                }
            }
            // A game that is open looks at its saves again.
            if (game.Connected) game.Ask("put_saves", new object[] { new object[0] });
            App.Log(game.Name + ": restored " + string.Join(", ", names) + " from " + Path.GetFileName(backup));
            return names.Count == 1 ? Title(names[0]) + " is restored." : names.Count + " saves are restored.";
        }

        /// <summary>Takes in a backup file from somewhere else, for example from the phone, after a look inside.</summary>
        public static void Add(Game game, string file, string why = " (added from a file)")
        {
            bool good;
            try
            {
                good = In(file).Count > 0;
            }
            catch (InvalidDataException)
            {
                good = false;
            }
            if (!good) throw new Exception("There are no saves in this file.");
            File.Copy(file, NewName(game, why));
        }
    }
}
