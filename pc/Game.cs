using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RenpyTools
{
    /// <summary>A Ren'Py game on this computer, what the app keeps for it, and what its connector last said. Used from several threads.</summary>
    sealed class Game
    {
        static readonly Dictionary<string, Game> known = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Runs when a game says something new about itself.</summary>
        public static Action Changed = () => { };

        /// <summary>The folder that holds the game's program. It is also what the app knows the game by.</summary>
        public readonly string Folder;

        readonly Dictionary<string, object> kept;
        readonly List<object> commands = new List<object>();
        readonly Dictionary<string, Dictionary<string, object>> results = new Dictionary<string, Dictionary<string, object>>();
        Dictionary<string, object> last = new Dictionary<string, object>();
        string session = "";
        DateTime seen, asked;
        int nextId;

        Game(string folder, Dictionary<string, object> kept)
        {
            Folder = folder;
            this.kept = kept;
        }

        // The list ---------------------------------------------------------------------

        /// <summary>Always a copy, because several threads change what is stored.</summary>
        static Dictionary<string, object> Stored()
        {
            return Settings.Copy("games");
        }

        static string Clean(string folder)
        {
            return Path.GetFullPath(folder).TrimEnd('\\', '/');
        }

        public static bool IsGame(string folder)
        {
            return Directory.Exists(Path.Combine(folder, "game")) && Directory.Exists(Path.Combine(folder, "renpy")) && ExeOf(folder) != null;
        }

        /// <summary>Ren'Py puts a script with the same name next to each game's program.</summary>
        static string ExeOf(string folder)
        {
            string[] all = Directory.GetFiles(folder, "*.exe");
            return all.OrderBy(i => i.EndsWith("-32.exe", StringComparison.OrdinalIgnoreCase)).FirstOrDefault(i =>
                File.Exists(Regex.Replace(i, @"(-32)?\.exe$", ".py", RegexOptions.IgnoreCase)));
        }

        public static Game At(string folder)
        {
            folder = Clean(folder);
            lock (known)
            {
                Game game;
                if (known.TryGetValue(folder, out game)) return game;
                Dictionary<string, object> all = Stored();
                // Windows does not mind capitals, so the same folder can come written in another way.
                folder = all.Keys.FirstOrDefault(i => i.Equals(folder, StringComparison.OrdinalIgnoreCase)) ?? folder;
                return known[folder] = new Game(folder, new Dictionary<string, object>(all.Object(folder)));
            }
        }

        /// <summary>The games the user has added, and those that lie next to them.</summary>
        public static List<Game> All()
        {
            var found = new List<string>();
            foreach (string folder in Stored().Keys) if (!found.Contains(folder, StringComparer.OrdinalIgnoreCase)) found.Add(folder);
            foreach (string around in found.Select(Path.GetDirectoryName).Where(i => i != null).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                try
                {
                    foreach (string folder in Directory.GetDirectories(around)) if (!found.Contains(folder, StringComparer.OrdinalIgnoreCase) && IsGame(folder)) found.Add(folder);
                }
                catch (Exception e)
                {
                    App.Log("looking in " + around + ": " + e.Message);
                }
            }
            return found.Select(At).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>The game that is connected right now, or null.</summary>
        public static Game Active()
        {
            lock (known) return known.Values.FirstOrDefault(i => i.Connected);
        }

        // About it ---------------------------------------------------------------------

        public string Exe
        {
            get { return Directory.Exists(Folder) ? ExeOf(Folder) : null; }
        }

        /// <summary>What the game calls itself once it was open, and before that the name of its folder.</summary>
        public string Name
        {
            get
            {
                string name = KeptText("name");
                return name == "" ? Path.GetFileName(Folder) : name;
            }
        }

        /// <summary>The name of its program without spaces and signs. It stays the same in new versions.</summary>
        public string Id
        {
            get
            {
                string exe = Exe;
                return exe == null ? "" : Regex.Replace(Regex.Replace(Path.GetFileNameWithoutExtension(exe), "-32$", "").ToLowerInvariant(), "[^a-z0-9]+", "");
            }
        }

        public string InGame(string name)
        {
            return Path.Combine(Folder, "game", name);
        }

        public bool Added
        {
            get { return File.Exists(InGame(Editors.Folder + Editors.Link)); }
        }

        /// <summary>Whether the user or a connector told us about it, not just because it lies next to another game.</summary>
        public bool Listed
        {
            get { return Stored().ContainsKey(Folder); }
        }

        // What is kept -----------------------------------------------------------------

        public string KeptText(string key)
        {
            lock (this) return kept.Text(key);
        }

        public Dictionary<string, object> KeptObject(string key)
        {
            lock (this) return kept.Object(key);
        }

        public object[] KeptList(string key)
        {
            lock (this) return kept.List(key);
        }

        void Store()
        {
            lock (known)
            {
                Dictionary<string, object> all = Stored();
                all[Folder] = new Dictionary<string, object>(kept);
                Settings.Set("games", all);
            }
        }

        /// <summary>Null removes it. The game hears about it at once when it is open.</summary>
        public void Keep(string key, object value)
        {
            lock (this)
            {
                if (value == null) kept.Remove(key);
                else kept[key] = value;
                commands.Add(SetUp());
                Store();
            }
        }

        /// <summary>Adds it to the list.</summary>
        public void List()
        {
            lock (this) Store();
        }

        public void Forget()
        {
            lock (this)
            {
                kept.Clear();
                lock (known)
                {
                    Dictionary<string, object> all = Stored();
                    all.Remove(Folder);
                    Settings.Set("games", all);
                }
            }
        }

        // The connection ---------------------------------------------------------------

        public bool Connected
        {
            get { return (DateTime.UtcNow - seen).TotalSeconds < 2; }
        }

        public string Said(string key)
        {
            lock (this) return last.Text(key);
        }

        public int Process
        {
            get { lock (this) return last.Number("pid"); }
        }

        Dictionary<string, object> Command(string op, params object[] args)
        {
            return new Dictionary<string, object> { { "id", (++nextId).ToString() }, { "op", op }, { "args", args } };
        }

        Dictionary<string, object> SetUp()
        {
            return Command("setup", kept.List("editors"), kept.Object("mine"));
        }

        /// <summary>Takes in a report from the game and returns what the game has to do.</summary>
        public string Exchange(Dictionary<string, object> report)
        {
            lock (this)
            {
                last = report;
                seen = DateTime.UtcNow;
                bool changed = false;
                if (session != report.Text("session"))
                {
                    // The game was started again. What was meant for the last run is void.
                    session = report.Text("session");
                    commands.Clear();
                    commands.Add(SetUp());
                    foreach (string key in new[] { "name", "saves", "renpy", "game" })
                    {
                        if (report.Text(key) == "" || report.Text(key) == kept.Text(key)) continue;
                        kept[key] = report.Text(key);
                        changed = true;
                    }
                    App.Log(Name + " connected: Ren'Py " + report.Text("renpy") + ", game " + report.Text("game"));
                }
                if (report.Get("mine") is Dictionary<string, object>)
                {
                    kept["mine"] = report.Get("mine");
                    changed = true;
                }
                if (changed || !Listed)
                {
                    Store();
                    Changed();
                }
                foreach (Dictionary<string, object> result in report.List("results").OfType<Dictionary<string, object>>()) results[result.Text("id")] = result;
                Monitor.PulseAll(this);
                string answer = Json.Write(new Dictionary<string, object> {
                    { "commands", commands.ToArray() },
                    { "pause", (DateTime.UtcNow - asked).TotalSeconds < 2 ? 0.02 : Overlay.PanelOpen ? 0.08 : 0.25 },
                });
                commands.Clear();
                return answer;
            }
        }

        /// <summary>Has the game do something and waits for its answer. Not for the UI thread.</summary>
        public object Ask(string op, params object[] args)
        {
            lock (this)
            {
                Dictionary<string, object> command = Command(op, args);
                string id = command.Text("id");
                commands.Add(command);
                asked = DateTime.UtcNow;
                DateTime end = DateTime.UtcNow.AddSeconds(15);
                while (!results.ContainsKey(id))
                {
                    TimeSpan left = end - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) throw new Exception(Name + " did not answer. Is it open?");
                    Monitor.Wait(this, left);
                }
                Dictionary<string, object> result = results[id];
                // Also the answers nobody waits for, such as those to "setup".
                results.Clear();
                if (!result.Yes("ok")) throw new Exception(Name + ": " + result.Text("value"));
                return result.Get("value");
            }
        }

        public void Play()
        {
            string exe = Exe;
            if (exe == null) throw new Exception("The folder of this game is gone: " + Folder);
            System.Diagnostics.Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Folder });
            Overlay.Expected = DateTime.UtcNow.AddMinutes(2);
        }
    }

    /// <summary>
    /// The door that games knock on for work: a pipe that only programs of the same user on this
    /// computer can open. Nothing goes over the network.
    /// </summary>
    static class Link
    {
        const string Pipe = "renpytools";
        const int Most = 64 << 20;

        public static void Start()
        {
            new Thread(Listen) { IsBackground = true, Name = "pipe" }.Start();
        }

        static void Listen()
        {
            var only = new PipeSecurity();
            only.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User, PipeAccessRights.FullControl, AccessControlType.Allow));
            while (true)
            {
                try
                {
                    var pipe = new NamedPipeServerStream(Pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.None, 1 << 16, 1 << 16, only);
                    pipe.WaitForConnection();
                    new Thread(() => Talk(pipe)) { IsBackground = true, Name = "game" }.Start();
                }
                catch (Exception e)
                {
                    App.Log("pipe: " + e.Message);
                    Thread.Sleep(1000);
                }
            }
        }

        static void Talk(Stream pipe)
        {
            using (pipe)
            {
                try
                {
                    while (true)
                    {
                        byte[] size = Read(pipe, 4);
                        if (size == null) return;
                        int length = BitConverter.ToInt32(size, 0);
                        if (length < 2 || length > Most) throw new IOException("a message of " + length + " bytes");
                        byte[] text = Read(pipe, length);
                        if (text == null) return;
                        Dictionary<string, object> report = Json.Parse(Encoding.UTF8.GetString(text));
                        byte[] answer = Encoding.UTF8.GetBytes(Game.At(report.Text("folder")).Exchange(report));
                        pipe.Write(BitConverter.GetBytes(answer.Length).Concat(answer).ToArray(), 0, answer.Length + 4);
                    }
                }
                catch (Exception e)
                {
                    App.Log("a game: " + e.Message);
                }
            }
        }

        /// <summary>Null when the game is gone.</summary>
        static byte[] Read(Stream from, int size)
        {
            var data = new byte[size];
            for (int at = 0; at < size;)
            {
                int n = from.Read(data, at, size - at);
                if (n == 0) return null;
                at += n;
            }
            return data;
        }
    }
}
