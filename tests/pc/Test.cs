using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;

namespace RenpyTools
{
    /// <summary>Checks the Windows app without its windows. See run.cmd.</summary>
    static class Test
    {
        static int bad;

        static void Check(string what, bool good)
        {
            Console.WriteLine((good ? "ok    " : "FAIL  ") + what);
            if (!good) bad++;
        }

        static string Fails(Action action)
        {
            try
            {
                action();
                return "";
            }
            catch (Exception e)
            {
                return e.Message;
            }
        }

        static byte[] Bytes(string text)
        {
            return Encoding.UTF8.GetBytes(text.Replace('\'', '"'));
        }

        /// <summary>Speaks to the app like the connector in a game does.</summary>
        static Dictionary<string, object> Poll(Stream pipe, string folder, string more)
        {
            byte[] text = Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> { { "folder", folder }, { "session", "1" }, { "name", "Ünï" }, { "pid", 7 }, { "saves", Path.Combine(folder, "own") }, { "results", new object[0] } }).TrimEnd('}') + more + "}");
            pipe.Write(BitConverter.GetBytes(text.Length), 0, 4);
            pipe.Write(text, 0, text.Length);
            var size = new byte[4];
            pipe.Read(size, 0, 4);
            var answer = new byte[BitConverter.ToInt32(size, 0)];
            for (int at = 0; at < answer.Length;) at += pipe.Read(answer, at, answer.Length - at);
            return Json.Parse(Encoding.UTF8.GetString(answer));
        }

        static int Main()
        {
            string home = Environment.GetEnvironmentVariable("APPDATA"), folder = Path.Combine(home, "My Game");
            Directory.CreateDirectory(App.Home);
            foreach (string name in new[] { "game\\saves", "renpy", "own" }) Directory.CreateDirectory(Path.Combine(folder, name));
            foreach (string name in new[] { "My_Game.exe", "My_Game.py", "My_Game-32.exe", "other.exe" }) File.WriteAllText(Path.Combine(folder, name), "");

            // Languages
            Lang.Choose("de");
            Check("a sentence with a gap", Lang.T("Remove My Game?") == "My Game entfernen?");
            Check("a translated part in a gap", Lang.T("Page 1, slot 2 is restored.") != "Page 1, slot 2 is restored.");
            Check("unknown texts stay", Lang.T("Zebra 7") == "Zebra 7");
            Lang.Choose("en");
            Check("tap is click", Lang.T("Tap it, tapping") == "Click it, tapping");
            Check("versions as numbers", Web.Compare("0.10", "0.9") > 0 && Web.Compare("0.6", "0.6.0") == 0 && Web.Compare("0.5", "0.6") < 0);

            // Finding a game
            Check("a game is found", Game.IsGame(folder) && !Game.IsGame(home));
            Game game = Game.At(folder.ToUpperInvariant() + "\\");
            Check("the same game in other letters", game == Game.At(folder));
            Check("its program and id", game.Exe.EndsWith("My_Game.exe") && game.Id == "mygame");
            Check("not added yet", !game.Added);

            // The files in a game
            Editors.AddTo(game);
            Check("added", game.Added && !Editors.Outdated(game) && Game.All().Contains(game));
            File.WriteAllText(game.InGame(Editors.Folder + Editors.Link + "c"), "old");
            File.AppendAllText(game.InGame(Editors.Folder + Editors.Link), "#");
            Check("an old connector is noticed", Editors.Outdated(game));
            Editors.AddTo(game);
            Check("and updated, without its compiled copy", !Editors.Outdated(game) && !File.Exists(game.InGame(Editors.Folder + Editors.Link + "c")));
            File.WriteAllText(game.InGame("zz_voices.rpy"), "mine");
            Voices.TurnOn(game);
            Check("an older voices file is put aside", Voices.On(game) && !Voices.Older(game) && File.ReadAllText(game.InGame("zz_voices.rpy.old")) == "mine");

            // Editors from files
            string good = "{'renpytools':1,'name':'E','package':'a.b','pages':[{'title':'P','values':[{'label':'Gold','path':['store','gold'],'low':0,'add':[10]}]}],'presets':[{'name':'Rich','set':[[['store','gold'],5]]}]}";
            Editors.Use(game, Editors.Parse(Bytes(good)));
            Editors.Use(game, Editors.Parse(Bytes(good)));
            Check("an editor is used once", game.KeptList("editors").Length == 1);
            foreach (string wrong in new[] { "hello", "{}", good.Replace("'renpytools':1", "'renpytools':2"), good.Replace("['store','gold'],'low'", "['store','__class__'],'low'"), good.Replace("['store','gold'],'low'", "['store'],'low'"),
                good.Replace("[10]", "['x']"), good.Replace("'name':'E'", "'name':' '"), good.Replace(",5]", ",[1]]"), "{'renpytools':1,'name':'E','package':'a.b'}" })
                Check("refused: " + wrong.Substring(0, Math.Min(40, wrong.Length)), Fails(() => Editors.Parse(Bytes(wrong))) != "");

            // The pipe
            Link.Start();
            using (var pipe = new NamedPipeClientStream(".", "renpytools", PipeDirection.InOut))
            {
                pipe.Connect(3000);
                object[] commands = Poll(pipe, folder, "").List("commands");
                Check("the first answer sets the game up", commands.Length == 1 && (commands[0] as Dictionary<string, object>).Text("op") == "setup");
                Check("the game is known by its own name", game.Connected && game.Name == "Ünï" && Game.Active() == game);
                object said = null;
                var asking = new Thread(() => said = game.Ask("panel", 1, "x"));
                asking.Start();
                Dictionary<string, object> command = null;
                for (int i = 0; i < 50 && command == null; i++) command = Poll(pipe, folder, "").List("commands").OfType<Dictionary<string, object>>().FirstOrDefault();
                Check("a command arrives with what it needs", command.Text("op") == "panel" && command.List("args").Length == 2);
                Poll(pipe, folder.ToLowerInvariant().Replace('\\', '/'), ",\"results\":[{\"id\":\"" + command.Text("id") + "\",\"ok\":true,\"value\":\"é\"}],\"mine\":{\"values\":[{\"label\":\"Gold\",\"path\":[\"store\",\"gold\"]}]}");
                asking.Join(3000);
                Check("and its answer comes back", (string)said == "é");
                Check("the user's own values are kept", game.KeptObject("mine").List("values").Length == 1 && File.ReadAllText(Path.Combine(App.Home, "settings.json")).Contains("Gold"));
                Check("and can be shared", Editors.Parse(Editors.Export(game)).Text("package") == "pc.mygame");
            }
            // The saves. The game must be seen as closed first.
            Thread.Sleep(2200);
            Check("not connected any more", !game.Connected);
            string near = game.InGame("saves"), own = Path.Combine(folder, "own");
            DateTime then = new DateTime(2026, 1, 2, 3, 4, 6);
            foreach (string place in new[] { near, own })
            {
                File.WriteAllText(Path.Combine(place, "1-1-LT1.save"), "first");
                File.SetLastWriteTime(Path.Combine(place, "1-1-LT1.save"), then);
            }
            File.WriteAllText(Path.Combine(own, "1-2-LT1.save"), "newer");
            File.WriteAllText(Path.Combine(near, "1-2-LT1.save"), "older");
            File.SetLastWriteTime(Path.Combine(near, "1-2-LT1.save"), then);
            File.WriteAllText(Path.Combine(near, "persistent"), "p");
            string backup = Saves.BackUp(game, "");
            Check("a backup holds the saves", string.Join(" ", Saves.In(backup)) == "1-1-LT1.save 1-2-LT1.save");
            using (ZipArchive zip = ZipFile.OpenRead(backup))
            using (var read = new StreamReader(zip.GetEntry("1-2-LT1.save").Open())) Check("and the newer of two", read.ReadToEnd() == "newer");
            File.WriteAllText(Path.Combine(own, "1-1-LT1.save"), "later");
            File.WriteAllText(Path.Combine(own, "1-3-LT1.save"), "stays");
            Thread.Sleep(1100);  // the names of backups count seconds
            Saves.Restore(game, backup, new List<string> { "1-1-LT1.save" });
            Check("restored in both places, with its time", new[] { near, own }.All(i => File.ReadAllText(Path.Combine(i, "1-1-LT1.save")) == "first" && File.GetLastWriteTime(Path.Combine(i, "1-1-LT1.save")) == then));
            Check("other saves stay, and nothing half-done is left", File.ReadAllText(Path.Combine(own, "1-3-LT1.save")) == "stays" && !Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories).Any());
            Check("the replaced saves were backed up", Saves.Backups(game).Count == 2 && Saves.In(Saves.Backups(game)[0]).Contains("1-3-LT1.save"));
            File.WriteAllText(Path.Combine(home, "no.zip"), "x");
            Check("a wrong backup file is refused", Fails(() => Saves.Add(game, Path.Combine(home, "no.zip"))) == "There are no saves in this file.");
            Check("names of saves", Saves.Title("1-6-LT1.save") == "Page 1, slot 6" && Saves.Title("_reload-1-LT1.save") == "Where the game was closed (1)");

            Editors.RemoveFrom(game);
            Check("removed without a trace", !Directory.Exists(game.InGame("renpytools")) && !game.Listed && File.Exists(Path.Combine(own, "1-1-LT1.save")));
            Console.WriteLine(bad == 0 ? "all good" : bad + " FAILED");
            return bad;
        }
    }
}
