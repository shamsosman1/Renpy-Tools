using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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

        /// <summary>The PC's side of moving saves. tests/share/run.sh runs the phone's side next to it.</summary>
        static int Moving(string code, string folder)
        {
            string phone = Path.Combine(folder, "phone.zip"), came = Path.Combine(folder, "came.zip"), got = Path.Combine(folder, "got.zip"), small = Path.Combine(folder, "small.zip");
            Tuple<string, long> there = Share.Look(code);
            Check("the phone says what it has", there.Item1 == "Test game" && there.Item2 == 3500000);
            Share.Get(code, got);
            Check("its file arrives", App.Sha256(File.ReadAllBytes(got)) == App.Sha256(File.ReadAllBytes(phone)));
            var data = new byte[(5 << 20) + 1];
            new Random(2).NextBytes(data);
            File.WriteAllBytes(got, data);
            Check("a file goes to the phone", Share.Put(code.ToLowerInvariant().Replace(" ", "-"), got) == 7 && App.Sha256(File.ReadAllBytes(came)) == App.Sha256(data));
            File.WriteAllText(small, "x");
            Check("the phone says why not", Fails(() => Share.Put(code, small)).EndsWith("There are no saves in this file."));
            Check("half a code", Fails(() => Share.Look("ABCD")).StartsWith("This code is not complete"));
            string wrong = code.Substring(0, code.Length - 1) + (code.EndsWith("0") ? "1" : "0");
            for (int i = 0; i < 5; i++) Check("a wrong code " + (i + 1), Fails(() => Share.Look(wrong)) != "");
            Thread.Sleep(300);
            Check("then the phone closes", Fails(() => Share.Look(code)).StartsWith("The phone does not answer"));
            Console.WriteLine(bad == 0 ? "All good." : bad + " failed.");
            return bad;
        }

        static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "share") return Moving(args[1], args[2]);
            // With a real phone: fetches its saves into a file and sends them back.
            if (args.Length == 3 && args[0] == "phone")
            {
                Tuple<string, long> there = Share.Look(args[1]);
                Console.WriteLine(there.Item1 + ": " + there.Item2 + " bytes");
                Share.Get(args[1], args[2]);
                Console.WriteLine("got " + new FileInfo(args[2]).Length + " bytes, sent " + Share.Put(args[1], args[2]) + " saves");
                return 0;
            }
            string home = Environment.GetEnvironmentVariable("APPDATA"), folder = Path.Combine(home, "My Game");
            Directory.CreateDirectory(App.Home);
            foreach (string name in new[] { "game\\saves", "renpy", "own" }) Directory.CreateDirectory(Path.Combine(folder, name));
            foreach (string name in new[] { "My_Game.exe", "My_Game.py", "My_Game-32.exe", "other.exe" }) File.WriteAllText(Path.Combine(folder, name), "");

            // Mods
            Game modded = Game.At(folder);
            Func<string> mods = () => string.Join(" ", Mods.All(modded).Select(i => i.Name + (i.On ? "+" : "-") + (i.Blamed ? "!" : "")));
            File.SetCreationTimeUtc(modded.Exe, DateTime.UtcNow.AddHours(-3));
            Directory.CreateDirectory(modded.InGame("mods\\big"));
            foreach (string name in new[] { "script.rpa", "cheat.rpy", "cheat.rpyc", "zz_voices.rpy", "notes.txt" }) File.WriteAllText(modded.InGame(name), name);
            File.SetCreationTimeUtc(modded.InGame("script.rpa"), DateTime.UtcNow.AddHours(-3));
            Check("mods are what came later", mods() == @"cheat+ mods\big+");
            File.WriteAllText(Path.Combine(folder, "traceback.txt"), "  File \"game/cheat.rpy\", line 3, in script\nKeyError: 'x'");
            Check("a mod named in the last error", mods() == @"cheat+! mods\big+");
            foreach (Mods.Mod one in Mods.All(modded)) Mods.Turn(modded, one);
            Check("mods turned off", mods() == @"cheat- mods\big-" && !File.Exists(modded.InGame("cheat.rpyc")) && !Directory.Exists(modded.InGame("mods\\big")));
            foreach (Mods.Mod one in Mods.All(modded)) Mods.Turn(modded, one);
            Check("and on again", mods() == @"cheat+! mods\big+" && File.ReadAllText(modded.InGame("cheat.rpyc")) == "cheat.rpyc");
            Mods.Choose(modded, modded.InGame("script.rpa"));
            Check("one that was chosen", mods() == @"cheat+! mods\big+ script+");
            Check("only from the game's folder", Fails(() => Mods.Choose(modded, modded.Exe)) != "");
            foreach (string name in new[] { "script.rpa", "cheat.rpy", "cheat.rpyc", "zz_voices.rpy", "notes.txt" }) File.Delete(modded.InGame(name));
            modded.Forget();

            // Languages
            string held = Path.Combine(App.Home, "held.txt");
            App.Write(held, new byte[] { 1 });
            FileStream holder = new FileStream(held, FileMode.Open, FileAccess.Read, FileShare.None);
            ThreadPool.QueueUserWorkItem(o => { Thread.Sleep(100); holder.Dispose(); });
            App.Write(held, new byte[] { 2 });
            Check("a file that is held for a moment is still written", File.ReadAllBytes(held)[0] == 2);
            Lang.Choose("de");
            Check("a sentence with a gap", Lang.T("Remove My Game?") == "My Game entfernen?");
            Check("a translated part in a gap", Lang.T("Page 1, slot 2 is restored.") != "Page 1, slot 2 is restored.");
            Check("unknown texts stay", Lang.T("Zebra 7") == "Zebra 7");
            Lang.Choose("en");
            Check("tap is click", Lang.T("Tap it, tapping") == "Click it, tapping");
            Check("versions as numbers", Web.Compare("0.10", "0.9") > 0 && Web.Compare("0.6", "0.6.0") == 0 && Web.Compare("0.5", "0.6") < 0);

            // An update takes the place of the program, and a failed one changes nothing
            string program = Path.Combine(home, "app.exe"), fresh = program + ".new";
            File.WriteAllText(program, "1");
            File.WriteAllText(fresh, "2");
            using (File.Open(program, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) Updates.Swap(program, fresh);
            Check("the new program is in place", File.ReadAllText(program) == "2" && File.ReadAllText(program + ".old") == "1" && !File.Exists(fresh));
            Check("without a new program the old one stays", Fails(() => Updates.Swap(program, fresh)) != "" && File.ReadAllText(program) == "2");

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
            Action spoil = () => File.AppendAllText(game.InGame(Editors.Folder + Editors.Link), "#");
            spoil();
            string all = Editors.UpdateAll(new List<Game> { game });
            Check("all updated at once", !Editors.Outdated(game) && all == "Updated: " + game.Name + ". If one of them is open, close it fully and open it again.");
            spoil();
            Game gone = Game.At(folder + " gone");
            all = Fails(() => Editors.UpdateAll(new List<Game> { gone, game }));
            Check("one that fails does not stop the others", !Editors.Outdated(game) && all.StartsWith("Updated: " + game.Name + ".") && all.Contains("\nNot updated: " + gone.Name + ": The folder of this game is gone"));
            File.WriteAllText(game.InGame("zz_voices.rpy"), "mine");
            Voices.TurnOn(game);
            Check("an older voices file is put aside", Voices.On(game) && !Voices.Older(game) && File.ReadAllText(game.InGame("zz_voices.rpy.old")) == "mine");

            // Editors from files
            string good = "{'renpytools':1,'name':'E','package':'a.b','pages':[{'title':'P','values':[{'label':'Gold','path':['store','gold'],'low':0,'add':[10]}]}],'presets':[{'name':'Rich','set':[[['store','gold'],5]]}]}";
            Editors.Use(game, Editors.Parse(Bytes(good)));
            Editors.Use(game, Editors.Parse(Bytes(good)));
            Check("an editor is used once", game.KeptList("editors").Length == 1);
            foreach (string wrong in new[] { "hello", "{}", good.Replace("'renpytools':1", "'renpytools':2"), good.Replace("['store','gold'],'low'", "['store','__class__'],'low'"), good.Replace("['store','gold'],'low'", "['store','gold()'],'low'"), good.Replace("['store','gold'],'low'", "['store'],'low'"),
                good.Replace("[10]", "['x']"), good.Replace("'name':'E'", "'name':' '"), good.Replace(",5]", ",[1]]"), "{'renpytools':1,'name':'E','package':'a.b'}" })
                Check("refused: " + wrong.Substring(0, Math.Min(40, wrong.Length)), Fails(() => Editors.Parse(Bytes(wrong))) != "");

            // An editor of somebody else, which is a script
            string script = "\uFEFFinit 1000 python in renpytools_editor:\n    from store import renpytools_link as link\n    link.register(\n        \"Frenni's\", 1)\n";
            Action<int> official = version => Settings.Set("editors", new Dictionary<string, object> { { "mygame", new Dictionary<string, object> { { "name", "O" }, { "version", version }, { "code", "official" } } } });
            Func<string> inGame = () => File.ReadAllText(game.InGame(Editors.Folder + "zz_renpytools_editor.rpy"));
            official(1);
            Editors.AddTo(game);
            Check("the official editor is used first", inGame() == "official" && !Editors.Own(game));
            Check("a script becomes an editor", Editors.Use(game, Editors.Parse(Encoding.UTF8.GetBytes(script))).StartsWith("Frenni's is added") && inGame() == script.Substring(1) && Editors.Own(game) && !Editors.Newer(game));
            official(2);
            Editors.AddTo(game);
            Check("a newer official one is offered, and does not replace it", Editors.Newer(game) && !Editors.Outdated(game) && inGame() == script.Substring(1));
            Editors.UseOfficial(game, Editors.Official(game));
            Check("until the user wants it", inGame() == "official" && !Editors.Own(game) && !Editors.Newer(game));
            Check("another script is no editor", Fails(() => Editors.Parse(Bytes("label start:\n    return"))) != "");
            Settings.Set("editors", new Dictionary<string, object> { { "mygame", new Dictionary<string, object> { { "name", "O" }, { "version", 3 }, { "code", "official" }, { "only_lists", true } } } });
            Check("a game with pupils takes no code", Fails(() => Editors.Use(game, Editors.Parse(Encoding.UTF8.GetBytes(script)))).Contains("pupils") && inGame() == "official");
            Editors.Use(game, Editors.Parse(Bytes(good)));
            Settings.Set("editors", null);
            Editors.StopEditor(game);

            // The pipe
            Link.Start();
            using (var pipe = new NamedPipeClientStream(".", "renpytools" + Environment.GetEnvironmentVariable("RENPYTOOLS_PIPE"), PipeDirection.InOut))
            {
                pipe.Connect(3000);
                object[] commands = Poll(pipe, folder, "").List("commands");
                Check("the first answer sets the game up", string.Join(" ", commands.Select(i => (i as Dictionary<string, object>).Text("op"))) == "setup about");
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
            Check("a backup holds the saves", string.Join(" ", Saves.In(game, backup)) == "1-1-LT1.save 1-2-LT1.save");
            using (ZipArchive zip = ZipFile.OpenRead(backup))
            using (var read = new StreamReader(zip.GetEntry("1-2-LT1.save").Open())) Check("and the newer of two", read.ReadToEnd() == "newer");
            File.WriteAllText(Path.Combine(own, "1-1-LT1.save"), "later");
            File.WriteAllText(Path.Combine(own, "1-3-LT1.save"), "stays");
            Thread.Sleep(1100);  // the names of backups count seconds
            Saves.Restore(game, backup, new List<string> { "1-1-LT1.save" });
            Check("restored in both places, with its time", new[] { near, own }.All(i => File.ReadAllText(Path.Combine(i, "1-1-LT1.save")) == "first" && File.GetLastWriteTime(Path.Combine(i, "1-1-LT1.save")) == then));
            Check("other saves stay, and nothing half-done is left", File.ReadAllText(Path.Combine(own, "1-3-LT1.save")) == "stays" && !Directory.GetFiles(folder, "*.tmp", SearchOption.AllDirectories).Any());
            Check("the replaced saves were backed up", Saves.Backups(game).Count == 2 && Saves.In(game, Saves.Backups(game)[0]).Contains("1-3-LT1.save"));
            File.WriteAllText(Path.Combine(home, "no.zip"), "x");
            Check("a wrong backup file is refused", Fails(() => Saves.Add(game, Path.Combine(home, "no.zip"))) == "There are no saves in this file.");
            Check("names of saves", Saves.Title("1-6-LT1.save") == "Page 1, slot 6" && Saves.Title("_reload-1-LT1.save") == "Where the game was closed (1)");

            Editors.RemoveFrom(game);
            Check("removed without a trace", !Directory.Exists(game.InGame("renpytools")) && !game.Listed && File.Exists(Path.Combine(own, "1-1-LT1.save")));

            // An RPG Maker game
            string tale = Path.Combine(home, "english"), list = Path.Combine(tale, "js\\plugins.js"), plugins = "// Made by the engine\nvar $plugins =\n[\n{\"name\":\"A\",\"status\":true,\"parameters\":{\"b\":\"[1]\"}}\n];\n";
            foreach (string name in new[] { "js", "data" }) Directory.CreateDirectory(Path.Combine(tale, name));
            foreach (string name in new[] { "Game.exe", "chromedriver.exe", "js\\rmmz_core.js" }) File.WriteAllText(Path.Combine(tale, name), "");
            File.WriteAllText(Path.Combine(tale, "data\\System.json"), "{\"a\":1,\"gameTitle\":\"NTR Hunter: Hisako's Secret (v.1.4.0) (Steam Version)\",\"b\":2}");
            File.WriteAllText(list, plugins);
            Game maker = Game.At(tale);
            Check("an RPG Maker game is found", Game.IsGame(tale) && maker.IsMaker && !maker.IsRenpy && !maker.Added && Path.GetFileName(maker.Exe) == "Game.exe" && maker.Name.StartsWith("NTR Hunter"));
            Check("by its title, in every version", maker.Id == "ntrhunterhisakossecret" && Editors.Official(maker).Text("name") == "NTR Hunter" && Editors.ToSend(maker).List("pages").Length > 2);
            for (int i = 0; i < 2; i++) Editors.AddTo(maker);
            Check("our plugin comes once, as the last one", maker.Added && !Editors.Outdated(maker) && Regex.Matches(File.ReadAllText(list), "RenpyTools\"").Count == 1 && File.ReadAllText(list).Contains("}},\n{\"name\":\"RenpyTools\"") && File.ReadAllText(list).EndsWith("}}\n];\n"));
            Check("voices without an editor of its own", Voices.Talk(maker, null).List("lines").Length == 1);
            File.WriteAllText(list, plugins);
            Check("an update of that game is noticed", Editors.Outdated(maker));
            Editors.AddTo(maker);
            Editors.RemoveFrom(maker);
            Check("taken out without a trace", File.ReadAllText(list) == plugins && !maker.Added);
            File.WriteAllText(list, "var $plugins = [];");
            Editors.AddTo(maker);
            Check("the only plugin", File.ReadAllText(list).StartsWith("var $plugins = [\n{\"name\":\"RenpyTools\"") && File.ReadAllText(list).EndsWith("}];"));

            // An RPG Maker MV game (with www folder and rpg_core.js)
            string mv = Path.Combine(home, "mvgame"), mvList = Path.Combine(mv, @"www\js\plugins.js");
            foreach (string name in new[] { @"www\js", @"www\data" }) Directory.CreateDirectory(Path.Combine(mv, name));
            foreach (string name in new[] { "game.exe", @"www\js\rpg_core.js", @"www\index.html", "package.json" }) File.WriteAllText(Path.Combine(mv, name), name);
            File.WriteAllText(Path.Combine(mv, @"www\data\System.json"), "{\"gameTitle\":\"Old MV Tale\"}");
            File.WriteAllText(mvList, plugins);
            Game mvGame = Game.At(mv);
            Check("an MV game with www is found", Game.IsGame(mv) && mvGame.IsMaker && mvGame.Name == "Old MV Tale");
            Editors.AddTo(mvGame);
            Check("MV plugin added under www", mvGame.Added && File.Exists(Path.Combine(mv, @"www\js\plugins\RenpyTools.js")));
            Editors.RemoveFrom(mvGame);
            Check("MV plugin removed without a trace", !mvGame.Added && File.ReadAllText(mvList) == plugins && File.ReadAllText(Path.Combine(mv, @"www\index.html")) == @"www\index.html" && File.ReadAllText(Path.Combine(mv, "package.json")) == "package.json");

            // The same game with its files in other places
            foreach (string place in new[] { "", "www", "package.nw", @"package.nw\www" })
            {
                string starter = Path.Combine(home, "started" + place.Replace("\\", "")), inner = Path.Combine(starter, "bin"), page = Path.Combine(inner, place), rows = Path.Combine(page, @"js\plugins.js");
                foreach (string name in new[] { "js", "data" }) Directory.CreateDirectory(Path.Combine(page, name));
                File.WriteAllText(Path.Combine(starter, "Game.exe"), "");
                File.WriteAllText(Path.Combine(inner, "nw.exe"), "");
                File.WriteAllText(Path.Combine(page, @"js\rmmz_core.js"), "");
                File.WriteAllText(Path.Combine(page, @"data\System.json"), "{\"gameTitle\":\"Started Tale\"}");
                File.WriteAllText(rows, plugins);
                Game below = Game.At(Game.Real(starter));
                Check("a game below its starter, files in \"" + place + "\"", !Game.IsGame(starter) && below == Game.At(inner) && Game.Real(inner) == inner && below.Name == "Started Tale" && Path.GetFileName(below.Exe) == "nw.exe");
                Editors.AddTo(below);
                bool added = below.Added && File.ReadAllText(rows).Contains("RenpyTools");
                Editors.RemoveFrom(below);
                Check("our plugin there, and out again", added && !below.Added && File.ReadAllText(rows) == plugins);
            }
            Directory.CreateDirectory(Path.Combine(home, @"nothing\bin"));
            File.WriteAllText(Path.Combine(home, @"nothing\bin\nw.exe"), "");
            Check("another program is no game", Game.Real(Path.Combine(home, "nothing")) == null);

            // An Unreal game. UE4SS is a small stand-in here, as if it had been downloaded before.
            string safari = Path.Combine(home, "Safari"), shipping = Path.Combine(safari, @"SapphireSafari\Binaries\Win64\SapphireSafari-Win64-Shipping.exe"), beside = Path.GetDirectoryName(shipping), lua = Path.Combine(beside, @"ue4ss\Mods\RenpyTools\Scripts\main.lua");
            Directory.CreateDirectory(beside);
            Directory.CreateDirectory(Path.Combine(safari, @"Engine\Binaries\Win64"));
            foreach (string name in new[] { "Sapphire.exe", "unins000.exe", @"Engine\Binaries\Win64\Other-Win64-Shipping.exe" }) File.WriteAllText(Path.Combine(safari, name), "");
            Check("no Unreal game without its real program", !Game.IsGame(safari));
            File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), shipping);  // any program for 64 bits
            string[] before = Directory.GetFiles(safari, "*", SearchOption.AllDirectories);
            Game unreal = Game.At(safari);
            Check("an Unreal game is found", Game.IsGame(safari) && unreal.IsUnreal && !unreal.IsRenpy && !unreal.Added && Path.GetFileName(unreal.Exe) == "Sapphire.exe" && unreal.Id == "sapphiresafari");
            Check("also from its real program", UnrealGames.Folder(shipping) == safari && UnrealGames.Folder(Path.Combine(safari, "Sapphire.exe")) == safari);
            Check("it needs a download, once", UnrealGames.Needs(unreal));
            Directory.CreateDirectory(App.Home);
            using (ZipArchive zip = ZipFile.Open(Path.Combine(App.Home, "UE4SS_v4.0.0.zip"), ZipArchiveMode.Create)) foreach (string name in new[] { "dwmapi.dll", "ue4ss/UE4SS.dll", "ue4ss/LICENSE", "ue4ss/Mods/mods.txt", "ue4ss/Mods/Keybinds/Scripts/main.lua" }) zip.CreateEntry(name);
            Check("and not again", !UnrealGames.Needs(unreal));
            for (int i = 0; i < 2; i++) Editors.AddTo(unreal);
            Check("our script is there, without the mods that come along", unreal.Added && !Editors.Outdated(unreal) && File.Exists(Path.Combine(beside, "winmm.dll")) && !File.Exists(Path.Combine(beside, "dwmapi.dll")) && File.Exists(Path.Combine(beside, @"renpytools\RenpyToolsStart.dll")) && File.Exists(Path.Combine(beside, @"ue4ss\LICENSE")) && Directory.GetFileSystemEntries(Path.Combine(beside, @"ue4ss\Mods")).Length == 1);
            File.WriteAllText(lua, "old");
            Check("an older script is noticed", Editors.Outdated(unreal));
            Editors.RemoveFrom(unreal);
            Check("taken out, nothing is left", !unreal.Added && Directory.GetFiles(safari, "*", SearchOption.AllDirectories).SequenceEqual(before));
            Editors.AddTo(unreal);
            Directory.CreateDirectory(Path.Combine(beside, @"ue4ss\Mods\Theirs"));
            Editors.RemoveFrom(unreal);
            Check("UE4SS stays for the mods of others", !unreal.Added && File.Exists(Path.Combine(beside, @"ue4ss\UE4SS.dll")) && File.Exists(Path.Combine(beside, "winmm.dll")));
            Directory.Delete(Path.Combine(beside, "ue4ss"), true);
            File.WriteAllText(Path.Combine(beside, "winmm.dll"), "from another tool");
            Check("somebody else's winmm.dll is left alone", !Game.IsGame(safari) && Fails(() => Editors.AddTo(unreal)).Contains("winmm.dll"));
            File.Delete(Path.Combine(beside, "winmm.dll"));
            Directory.CreateDirectory(Path.Combine(beside, "ue4ss"));
            File.WriteAllText(Path.Combine(beside, @"ue4ss\UE4SS.dll"), "the user's own");
            Editors.AddTo(unreal);
            Check("the user's own UE4SS needs no door", unreal.Added && !Editors.Outdated(unreal) && !File.Exists(Path.Combine(beside, "winmm.dll")));
            Editors.RemoveFrom(unreal);
            Check("and stays", !unreal.Added && File.Exists(Path.Combine(beside, @"ue4ss\UE4SS.dll")));
            Directory.CreateDirectory(Path.Combine(safari, "EasyAntiCheat"));
            Check("no online games", !Game.IsGame(safari) && Fails(() => Editors.AddTo(unreal)).Contains("online"));

            // A Unity game
            string unity = Path.Combine(home, "Dragons"), data = Path.Combine(unity, "Dragon_Data"), kept = Path.Combine(unity, "own");
            foreach (string name in new[] { "Managed", "Plugins" }) Directory.CreateDirectory(Path.Combine(data, name));
            foreach (string name in new[] { "Dragon.exe", "UnityCrashHandler64.exe", "Dragon_Data\\globalgamemanagers", "Dragon_Data\\Managed\\Assembly-CSharp.dll" }) File.WriteAllText(Path.Combine(unity, name), "");
            string names = Path.Combine(data, "ScriptingAssemblies.json"), starts = Path.Combine(data, "RuntimeInitializeOnLoads.json");
            string named = "{\"names\":[\"A.dll\",\"B.dll\"],\"types\":[2,16]}", started = "{\"root\":[{\"assemblyName\":\"A\",\"loadTypes\":[1]}]}\r\n";
            Check("a Unity game that is too old", !Game.IsGame(unity) && UnityGames.Problem(Path.Combine(unity, "Dragon.exe")).Contains("too old"));
            File.WriteAllText(names, named);
            File.WriteAllText(starts, started);
            Game dragon = Game.At(unity);
            Check("a Unity game is found", Game.IsGame(unity) && dragon.IsUnity && !game.IsUnity && dragon.Id == "dragon" && !dragon.Added && dragon.Exe32 == null);
            foreach (string online in new[] { "EasyAntiCheat", "Dragon_Data\\Managed\\Photon3Unity3D.dll", "GameAssembly.dll" })
            {
                File.WriteAllText(Path.Combine(unity, online), "");
                Check("left alone with " + Path.GetFileName(online), !Game.IsGame(unity) && Fails(() => Editors.AddTo(dragon)).Contains(online == "GameAssembly.dll" ? "locked" : "online"));
                File.Delete(Path.Combine(unity, online));
            }
            for (int i = 0; i < 2; i++) Editors.AddTo(dragon);
            Dictionary<string, object> listed = Json.Parse(File.ReadAllText(names));
            Check("it loads our part once, as the last one", dragon.Added && !Editors.Outdated(dragon) && string.Join(" ", listed.List("names")) == "A.dll B.dll RenpyToolsUnity.dll" && string.Join(" ", listed.List("types")) == "2 16 16");
            Check("and starts it", string.Join(" ", Json.Parse(File.ReadAllText(starts)).List("root").Select(i => (i as Dictionary<string, object>).Text("assemblyName"))) == "A RenpyToolsUnity");
            File.WriteAllText(names, named);
            Check("an update of the game is noticed", dragon.Added && Editors.Outdated(dragon));
            Editors.AddTo(dragon);
            Check("no editor with Ren'Py code", Fails(() => Editors.Use(dragon, Editors.Parse(Bytes("{'renpytools':1,'name':'E','package':'a.b','code':'x'}")))).Contains("not made with Ren'Py"));
            Directory.CreateDirectory(Path.Combine(kept, "slot 1"));
            foreach (string name in new[] { "slot 1\\save.dat", "options", "Player.log" }) File.WriteAllText(Path.Combine(kept, name), "first");
            dragon.Keep("saves", kept);
            backup = Saves.BackUp(dragon, "");
            Check("a backup with folders, without logs", string.Join("|", Saves.In(dragon, backup)) == "options|slot 1/save.dat");
            Directory.Delete(Path.Combine(kept, "slot 1"), true);
            Thread.Sleep(1100);
            Saves.Restore(dragon, backup, Saves.In(dragon, backup));
            Check("and restored", File.ReadAllText(Path.Combine(kept, "slot 1\\save.dat")) == "first");
            string bad1 = Path.Combine(home, "bad.zip");
            using (ZipArchive zip = ZipFile.Open(bad1, ZipArchiveMode.Create)) foreach (string name in new[] { "../out.txt", "a/../../out.txt", "/out.txt", "C:/out.txt", "a\\out.txt" }) zip.CreateEntry(name);
            Check("a backup cannot lead out of the folder", Saves.In(dragon, bad1).Count == 0 && Fails(() => Saves.Add(dragon, bad1)) != "");
            File.WriteAllText(Path.Combine(data, "Managed", "repairs.json"), "{}");
            Editors.RemoveFrom(dragon);
            Check("taken out, the lists are as before", !dragon.Added && File.ReadAllText(names) == named && File.ReadAllText(starts) == started && Directory.GetFiles(Path.Combine(data, "Managed")).Length == 1);

            // One without the lists, for which the app brings the file that the game loads by itself
            string exe = Path.Combine(unity, "Dragon.exe"), door = Path.Combine(unity, "winmm.dll");
            foreach (string name in new[] { names, starts }) File.Delete(name);
            Directory.CreateDirectory(Path.Combine(unity, "MonoBleedingEdge"));
            foreach (string width in new[] { "winmm64.dll", "winmm32.dll" })
            {
                File.WriteAllBytes(exe, App.Asset(width));
                Editors.AddTo(dragon);
                Check("the way in for " + width.Substring(5, 2) + " bits", dragon.Added && !Editors.Outdated(dragon) && File.ReadAllBytes(door).SequenceEqual(App.Asset(width)) && Directory.GetFiles(Path.Combine(unity, "renpytools")).Length == 2);
                File.WriteAllText(Path.Combine(unity, "renpytools", "log.txt"), "");
                File.WriteAllText(Path.Combine(unity, "renpytools", "repairs.json"), "{}");
                Editors.AddTo(dragon);
                Check("an update keeps what the connector wrote down", File.Exists(Path.Combine(unity, "renpytools", "repairs.json")));
                Editors.RemoveFrom(dragon);
                Check("and out again", !dragon.Added && !File.Exists(door) && !Directory.Exists(Path.Combine(unity, "renpytools")));
            }
            Editors.AddTo(dragon);
            string its = Path.Combine(unity, "renpytools", "RenpyToolsStart.dll");
            File.WriteAllText(its, "mod");
            File.WriteAllText(Path.Combine(unity, "renpytools", "mod.json"), "{}");
            dragon.Keep("unity", "older");
            Editors.AddTo(dragon);
            Check("a mod with a connector of its own stays", dragon.Added && !Editors.Outdated(dragon) && File.ReadAllText(its) == "mod" && Fails(() => Editors.RemoveFrom(dragon)).Contains("mod") && File.Exists(door));
            File.Delete(Path.Combine(unity, "renpytools", "mod.json"));
            Check("and is ours again without its file", Editors.Outdated(dragon));
            Editors.RemoveFrom(dragon);
            File.WriteAllText(names, "{\"names\":[\"A.dll\",\"FishNet.Runtime.dll\"],\"types\":[2,16]}");
            Check("an online game is known by its list alone", UnityGames.Problem(exe).Contains("online"));
            File.Delete(names);
            File.WriteAllText(door, "another tool");
            Check("the file of another tool stays", !dragon.Added && Fails(() => Editors.AddTo(dragon)).Contains("another tool") && File.ReadAllText(door) == "another tool");
            File.Delete(door);
            string code = Path.Combine(unity, "GameAssembly.dll");
            File.WriteAllBytes(code, App.Asset("winmm64.dll"));  // it has functions, but not those of a Unity game
            Check("a locked game is left alone", UnityGames.Problem(exe).Contains("locked"));
            File.Delete(code);

            // Its official editor and its voices, which this app speaks
            string wash = Path.Combine(home, "Wash");
            Directory.CreateDirectory(Path.Combine(wash, "DragnWash_Data\\Managed"));
            foreach (string name in new[] { "DragnWash.exe", "DragnWash_Data\\globalgamemanagers", "DragnWash_Data\\Managed\\Assembly-CSharp.dll", "DragnWash_Data\\ScriptingAssemblies.json" }) File.WriteAllText(Path.Combine(wash, name), "{}");
            Game talks = Game.At(wash);
            Check("voices in every game, also without lines in an editor", Voices.Talk(talks, Editors.ToSend(talks)).List("lines").Length == 1 && Voices.Talk(dragon, null).List("lines").Length == 1 && !Voices.On(talks) && !Voices.Here(talks));
            Func<string, object[]> hello = session => (Json.Parse(talks.Exchange(Json.Parse(("{'session':'" + session + "','results':[],'speech':[{'who':'Ryan','text':'Hello?'}]}").Replace('\'', '"')))).List("commands")[0] as Dictionary<string, object>).List("args");
            object[] off = hello("1");
            Check("the game gets its editor", (off[0] as object[]).Length == 1 && (off[2] as object[]).Length == 0 && Speech.Problem == null);
            Voices.TurnOn(talks);
            Check("and says its lines when they are on", (hello("2")[2] as object[]).Length == 1 && Voices.On(talks));
            for (int i = 0; i < 50 && Speech.Problem == null; i++) Thread.Sleep(100);
            Check("without the download it says so", Speech.Problem == "The voices did not start. Download them again.");
            Voices.TurnOff(talks);
            Check("and off again", !Voices.On(talks));
            Voices.TurnOn(dragon);
            object[] plain = (Json.Parse(dragon.Exchange(Json.Parse("{\"session\":\"1\",\"results\":[],\"speech\":[]}"))).List("commands")[0] as Dictionary<string, object>).List("args");
            Check("a game without an editor looks for the talk itself", (plain[0] as object[]).Length == 0 && (plain[2] as object[]).Length == 1 && !dragon.Knows("back"));
            Voices.TurnOff(dragon);

            // The buttons while someone talks
            Func<string, List<object>> tell = speech => Json.Parse(talks.Exchange(Json.Parse("{\"session\":\"2\",\"results\":[],\"speech\":[" + speech + "]}"))).List("commands").Select(i => (object)((Dictionary<string, object>)i).Text("op")).ToList();
            tell("{\"who\":\"Ryan\",\"name\":\"Ryan\",\"text\":\"Hi.\"}");
            Check("the line that is being said", talks.Line.Text("text") == "Hi." && talks.Knows("back") && talks.Knows("next"));
            talks.Keep("auto", "on", false);
            Check("AUTO leaves time to read it", !tell("").Contains("next"));
            Thread.Sleep(1800);
            Check("and then goes on", tell("").Contains("next") && !tell("").Contains("next"));
            tell("{\"who\":\"\",\"text\":\"\"}");
            Thread.Sleep(1600);
            Check("not when nobody speaks", talks.Line == null && !tell("").Contains("next"));
            talks.Keep("auto", null, false);
            double[] cast = talks.VoiceOf("Ryan"), other = Speech.Adjust(cast, "man", 0);
            Check("a woman's voice, and back to the editor's", Speech.About(cast[0])[0] == 1 && Speech.About(other[0])[0] == 0);
            talks.Choose("Ryan", other);
            Check("what the user chose comes first", talks.VoiceOf("Ryan").SequenceEqual(other));
            talks.Choose("Ryan", null);
            Check("until it is reset", talks.VoiceOf("Ryan").SequenceEqual(cast));
            talks.Read("Ryan", false);
            talks.Read("Ryan", false);
            Check("one character without a voice, the others keep theirs", !talks.Reads("Ryan") && talks.Reads("Anna") && talks.Reads("") && talks.KeptList("silent").Length == 1);
            talks.Read("", false);
            talks.Read("Ryan", true);
            Check("the narrator has a switch of its own", talks.Reads("Ryan") && !talks.Reads(""));
            talks.Read("", true);
            double[] high = Speech.Adjust(cast, "younger", 1);
            for (int i = 0; i < 30; i++) high = Speech.Adjust(Speech.Adjust(high, "pitch", 1), "speed", 1);
            Check("a younger voice stays an adult's", Speech.About(high[0])[1] == 1 && high[1] == 1.05 && high[2] == 1.3);
            double[] round = cast;
            for (int i = 0; i < Speech.About(cast[0])[3]; i++) round = Speech.Adjust(round, "voice", 1);
            Check("all voices of a kind, one after the other", round.SequenceEqual(cast) && Speech.Adjust(cast, "voice", 1)[0] != cast[0]);
            foreach (string[] said in new[] { new[] { "<b>W-what?!</b> I can't... *sighs* do <color=#ff0>that</color>\u2026", "W, what?! I can't... <sigh> do that..." }, new[] { "GO AWAY, he said *really* loud", "go away, he said really loud" },
                new[] { "*door opens*", "" }, new[] { "...", "" }, new[] { "NO", "no" }, new[] { "FBI? No!!!", "FBI? No!" }, new[] { "{shake}Hey{/shake} \u2014 you", "Hey, you" }, new[] { "<noparse></noparse>You're real lucky.", "You're real lucky." } })
                Check("read aloud: " + said[0], Speech.Speakable(said[0]) == said[1]);
            Check("a long line in parts", string.Join("|", Speech.Pieces("One is short. Two is a bit longer than the first one was. " + new string('a', 150) + ". End.")) == "One is short. Two is a bit longer than the first one was.|" + new string('a', 150) + ". End.");
            Console.WriteLine(bad == 0 ? "all good" : bad + " FAILED");
            return bad;
        }
    }
}
