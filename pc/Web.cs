using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RenpyTools
{
    /// <summary>Downloads from this app's page on GitHub, which sends nothing about the computer or the games. Only Requests sends something.</summary>
    static class Web
    {
        public const string Repo = "shamsosman1/Renpy-Tools";
        public const string Files = "https://raw.githubusercontent.com/" + Repo + "/main/";
        public const string Releases = "https://github.com/" + Repo + "/releases/";
        public const string Guide = "https://github.com/" + Repo + "/blob/main/MAKE-YOUR-OWN-TOOL.md";
        const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";

        static HttpWebRequest Connect(string url)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "RenpyTools";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 30000;
            return request;
        }

        static WebResponse Answer(HttpWebRequest request)
        {
            try
            {
                return request.GetResponse();
            }
            catch (WebException e)
            {
                var answer = e.Response as HttpWebResponse;
                if (answer == null) throw new Exception("There is no internet connection.");
                int code = (int)answer.StatusCode;
                if (request.Method == "POST") throw new Exception("It was not sent (error " + code + "). Try again later.");
                throw new Exception(code == 404 ? "Nothing is published there yet." : "GitHub answered with error " + code + ". Try again later.");
            }
        }

        /// <summary>Reads everything, but never more than `most` bytes. `got` hears how many there are so far.</summary>
        static void Read(string url, Stream to, long most, Action<long> got)
        {
            using (WebResponse answer = Answer(Connect(url)))
            using (Stream from = answer.GetResponseStream())
            {
                var part = new byte[1 << 16];
                long all = 0;
                for (int n; (n = from.Read(part, 0, part.Length)) > 0;)
                {
                    to.Write(part, 0, n);
                    all += n;
                    if (all > most) throw new Exception("The file is too big.");
                    if (got != null) got(all);
                }
            }
        }

        public static byte[] Get(string url, int most)
        {
            using (var to = new MemoryStream())
            {
                Read(url, to, most, null);
                return to.ToArray();
            }
        }

        /// <summary>For big files, which are checked before anything else happens with them.</summary>
        public static void Download(string url, string path, string sha256, Action<long> got)
        {
            using (FileStream to = File.Create(path)) Read(url, to, 400 << 20, got);
            using (FileStream file = File.OpenRead(path))
            using (var sum = SHA256.Create())
                if (App.Hex(sum.ComputeHash(file)) != sha256) throw new Exception("The download is damaged. Try again.");
        }

        public static void Post(string url, byte[] data)
        {
            HttpWebRequest request = Connect(url);
            request.Method = "POST";
            request.ContentType = "text/plain; charset=utf-8";
            try
            {
                using (Stream to = request.GetRequestStream()) to.Write(data, 0, data.Length);
            }
            catch (WebException)
            {
                throw new Exception("There is no internet connection.");
            }
            Answer(request).Close();
        }

        /// <summary>The newest release with a program for Windows, when it is newer than this one, or null. "file" is that program.</summary>
        public static Dictionary<string, object> Update()
        {
            Dictionary<string, object> release = Json.Parse(Encoding.UTF8.GetString(Get(Latest, 1 << 20)));
            string version = release.Text("tag_name").TrimStart('v');
            release["version"] = version;
            PortableExecutableKinds kind;
            ImageFileMachine machine;
            typeof(Web).Module.GetPEKind(out kind, out machine);
            bool only32 = (kind & PortableExecutableKinds.Required32Bit) != 0;
            // The 32-bit version stays one.
            release["file"] = release.List("assets").OfType<Dictionary<string, object>>().Where(i => i.Text("name").EndsWith(".exe"))
                .OrderBy(i => i.Text("name").Contains("32bit") != only32).FirstOrDefault();
            return release["file"] != null && Compare(version, App.Version) > 0 ? release : null;
        }

        /// <summary>Compares "0.10" and "0.9" as numbers.</summary>
        public static int Compare(string a, string b)
        {
            int[] x = Numbers(a), y = Numbers(b);
            for (int i = 0; i < Math.Max(x.Length, y.Length); i++)
            {
                int m = i < x.Length ? x[i] : 0, n = i < y.Length ? y[i] : 0;
                if (m != n) return m.CompareTo(n);
            }
            return 0;
        }

        static int[] Numbers(string version)
        {
            return Regex.Matches(version, @"\d+").Cast<Match>().Select(i => int.Parse(i.Value)).ToArray();
        }
    }

    /// <summary>Newer versions of this app, which it puts in its own place.</summary>
    static class Updates
    {
        /// <summary>What Web.Update found, or null.</summary>
        public static Dictionary<string, object> Found;
        public static bool Installed;

        /// <summary>Looks for a new version and new editors. Returns the games with a new editor.</summary>
        public static string Look()
        {
            Found = Web.Update();
            return Editors.Refresh();
        }

        public static void Install()
        {
            var file = (Dictionary<string, object>)Found.Get("file");
            string fresh = App.Exe + ".new";
            try
            {
                Web.Download(file.Text("browser_download_url"), fresh, file.Text("digest").Replace("sha256:", ""), null);
                Swap(App.Exe, fresh);
                Installed = true;
            }
            catch (UnauthorizedAccessException)
            {
                throw new Exception("Windows does not let the app change its own folder. Move the app to another folder, such as your desktop, and try again.");
            }
            finally
            {
                File.Delete(fresh);
            }
        }

        /// <summary>Windows lets a program that is running be renamed, but not overwritten.</summary>
        public static void Swap(string here, string fresh)
        {
            string old = here + ".old";
            File.Delete(old);
            File.Move(here, old);
            try
            {
                File.Move(fresh, here);
            }
            catch (Exception)
            {
                File.Move(old, here);
                throw;
            }
        }

        /// <summary>Removes the version before this one, which may need a moment to end.</summary>
        public static void Clean()
        {
            ThreadPool.QueueUserWorkItem(s =>
            {
                for (int i = 0; i < 20 && File.Exists(App.Exe + ".old"); i++)
                {
                    try
                    {
                        File.Delete(App.Exe + ".old");
                    }
                    catch (Exception)
                    {
                        Thread.Sleep(500);
                    }
                }
            });
        }
    }

    /// <summary>Asks for an editor, for something new in one, or for a tool, the same way as Requests.java.</summary>
    static class Requests
    {
        const string Topic = "https://ntfy.sh/renpy-tools-editor-requests";
        public const int Notes = 500;

        /// <summary>How many of the others may be sent a day, so that nobody floods the page by mistake.</summary>
        const int Most = 3;

        static string Key(string kind, Game game)
        {
            return kind == "editor" ? game.Id : kind;
        }

        /// <summary>The day this computer asked for this, or null. After the day stands how often.</summary>
        public static string Sent(string kind, Game game)
        {
            return Settings.Copy("requests").Get(Key(kind, game)) as string;
        }

        public static void Send(string kind, Game game, string notes)
        {
            string key = Key(kind, game), today = DateTime.Now.ToString("yyyy-MM-dd"), sent = Sent(kind, game) ?? "";
            int count = sent.StartsWith(today + " ") ? int.Parse(sent.Substring(11)) : 0;
            if (kind != "editor")
            {
                if (notes.Length < 5) throw new Exception("Describe first what you would like.");
                if (count >= Most) throw new Exception("You can send three of these a day. Try again tomorrow.");
            }
            string about = game == null ? "renpytools.tool" : "pc." + game.Id;
            // The same for this computer and this game, also after installing the app again. It says
            // nothing about the computer, and is another one for each game.
            object computer = Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid", null);
            string id = App.Sha256(Encoding.UTF8.GetBytes((computer ?? Environment.MachineName) + "/" + (kind == "editor" ? game.Id : about + "/" + notes))).Substring(0, 16);
            Web.Post(Topic, Encoding.UTF8.GetBytes(Json.Write(new Dictionary<string, object> {
                { "id", id }, { "kind", kind }, { "package", about }, { "game", game == null ? "" : game.Name }, { "version", game == null ? "" : game.KeptText("game") },
                { "renpy", game == null ? "" : game.KeptText("renpy") }, { "app", App.Version + " (Windows)" }, { "notes", notes },
            })));
            Dictionary<string, object> all = Settings.Copy("requests");
            all[key] = kind == "editor" ? today : today + " " + (count + 1);
            Settings.Set("requests", all);
        }
    }

    /// <summary>The voices that games can speak with. They are downloaded once, for all games, to where zz_voices.rpy looks for them.</summary>
    static class Voices
    {
        const string Script = "zz_voices.rpy";
        const string Model = Web.Releases + "download/voices-1/voices-1.zip";
        const string ModelSum = "c8d188b6262312a2c5609e3d7e0a8cabbb3a06064dfa0e18ec1a5afe0d2dffa8";
        const string Engine = Web.Releases + "download/voices-1/engine-windows-2.0.4.zip";
        const string EngineSum = "917abb35b2dd6f344b8a49d1738195bc45bdcade5c38de48b6040087d0a78fc4";
        const int ModelSize = 137488207;
        public const int Mb = 153;

        public static readonly string Home = Path.Combine(Environment.GetEnvironmentVariable("APPDATA"), "RenPy", "live_voices");

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CreateHardLink(string name, string existing, IntPtr nothing);

        /// <summary>True when a game of this kind finds an engine it can load.</summary>
        public static bool Here(Game game)
        {
            if (!game.IsRenpy) return File.Exists(Path.Combine(Speech.Folder, "ready-1"));
            string lib = Path.Combine(game.Folder, "lib");
            bool wide = Directory.Exists(lib) && Directory.GetDirectories(lib, "*windows-x86_64").Length > 0;
            return File.Exists(Path.Combine(Home, wide ? "windows-x64" : "windows-x86", "ready-1")) || File.Exists(Path.Combine(Home, "live_voices_pc.dat"));
        }

        public static bool Any
        {
            get { return Directory.Exists(Path.Combine(Home, "windows-x64")); }
        }

        public static void Download(Action<int> percent)
        {
            Directory.CreateDirectory(Home);
            string model = Path.Combine(Home, "voices.part"), engine = Path.Combine(Home, "engine.part");
            try
            {
                Web.Download(Engine, engine, EngineSum, null);
                Web.Download(Model, model, ModelSum, n => percent((int)(n * 100 / ModelSize)));
                Delete();
                string x64 = Path.Combine(Home, "windows-x64"), x86 = Path.Combine(Home, "windows-x86");
                ZipFile.ExtractToDirectory(engine, Home);
                ZipFile.ExtractToDirectory(model, x64);
                // Older games need another engine, but the same voices.
                foreach (string file in Directory.GetFiles(x64).Where(i => !i.EndsWith(".dll")))
                {
                    string other = Path.Combine(x86, Path.GetFileName(file));
                    if (!CreateHardLink(other, file, IntPtr.Zero)) File.Copy(file, other);
                }
                foreach (string folder in new[] { x64, x86 }) File.WriteAllText(Path.Combine(folder, "ready-1"), "1");
            }
            finally
            {
                File.Delete(model);
                File.Delete(engine);
            }
        }

        public static void Delete()
        {
            try
            {
                foreach (string name in new[] { "windows-x64", "windows-x86" })
                    if (Directory.Exists(Path.Combine(Home, name))) Directory.Delete(Path.Combine(Home, name), true);
                foreach (string name in new[] { "live_voices_pc.dat", "engine-licences.txt" }) File.Delete(Path.Combine(Home, name));
            }
            catch (UnauthorizedAccessException)
            {
                throw new Exception("The voices are still in use. Close the game, open this app again and try once more.");
            }
        }

        // In a game ----------------------------------------------------------------------------

        /// <summary>
        /// Where the lines are in a game that is not made with Ren'Py, and who has which voice. This app does the speaking there.
        /// Without an editor that says so, our part in the game looks for the talk among the texts on the screen.
        /// </summary>
        public static Dictionary<string, object> Talk(Game game, Dictionary<string, object> editor)
        {
            // A copy: the game gets the editor as it is.
            var talk = new Dictionary<string, object>(editor.Object("voices"));
            if (!talk.ContainsKey("lines")) talk["lines"] = new object[] { new Dictionary<string, object>() };
            // RPG Maker always does it in the same way, and our plugin there knows it.
            if (game.IsMaker) talk["lines"] = new object[] { new Dictionary<string, object> { { "back", true }, { "next", true } } };
            return talk;
        }

        public static bool On(Game game)
        {
            return !game.IsRenpy ? game.KeptText("voices") != "" : File.Exists(game.InGame(Editors.Folder + Script));
        }

        public static bool Outdated(Game game)
        {
            return On(game) && !Editors.Same(game, Script);
        }

        /// <summary>The same script, put into the game by hand before this app was there.</summary>
        public static bool Older(Game game)
        {
            return game.IsRenpy && (File.Exists(game.InGame(Script)) || File.Exists(game.InGame(Script + "c")));
        }

        /// <summary>Also brings an older script up to date.</summary>
        public static void TurnOn(Game game)
        {
            if (!game.IsRenpy)
            {
                game.Keep("voices", "on");
                return;
            }
            if (File.Exists(game.InGame(Script)))
            {
                // Ren'Py only reads .rpy files, so this one rests now, and nothing is lost.
                File.Delete(game.InGame(Script + ".old"));
                File.Move(game.InGame(Script), game.InGame(Script + ".old"));
            }
            File.Delete(game.InGame(Script + "c"));
            Editors.Put(game, Script, App.Asset(Script));
        }

        public static void TurnOff(Game game)
        {
            if (!game.IsRenpy) game.Keep("voices", null);
            else Editors.Remove(game, Script);
        }
    }
}
