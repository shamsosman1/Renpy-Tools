using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RenpyTools
{
    /// <summary>A Ren'Py, Unity, Unreal or RPG Maker game on this computer, what the app keeps for it, and what its connector last said. Used from several threads.</summary>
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
        int process;
        DateTime seen, asked;
        int nextId;
        Dictionary<string, object> talk = new Dictionary<string, object>();  // how a game that is not made with Ren'Py talks, from its editor
        Dictionary<string, object> line;  // what someone is saying there now
        DateTime since, tried;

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
            string exe = ExeOf(folder);
            return exe != null && (UnityGames.Is(exe) ? UnityGames.Problem(exe) == null : UnrealGames.Is(exe) ? UnrealGames.Problem(folder) == null : MakerGames.Is(exe) || Directory.Exists(Path.Combine(folder, "game")) && Directory.Exists(Path.Combine(folder, "renpy")));
        }

        /// <summary>The folder of the game when this one is chosen, or null. Some RPG Maker games lie in a folder below, such as "bin", next to a small program that only starts them.</summary>
        public static string Real(string folder)
        {
            if (IsGame(folder)) return folder;
            try
            {
                return Directory.GetDirectories(folder).FirstOrDefault(i => Directory.GetFiles(i, "*.exe").Any(MakerGames.Is));
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>Ren'Py puts a script with the same name next to each game's program, and Unity a folder.</summary>
        static string ExeOf(string folder)
        {
            return ExesOf(folder).OrderBy(i => Narrow(i) == Environment.Is64BitOperatingSystem).FirstOrDefault();
        }

        static IEnumerable<string> ExesOf(string folder)
        {
            return Directory.GetFiles(folder, "*.exe").Where(i => File.Exists(Regex.Replace(i, @"(-32)?\.exe$", ".py", RegexOptions.IgnoreCase)) || UnityGames.Is(i) || MakerGames.Is(i) || UnrealGames.Is(i));
        }

        /// <summary>The programs that can be open while the game runs.</summary>
        static IEnumerable<string> Programs(string folder)
        {
            List<string> all = ExesOf(folder).ToList();
            if (all.Any(UnrealGames.Is)) all.Add(UnrealGames.Program(folder));
            return all;
        }

        /// <summary>Some games bring a second program, for Windows with 32 bits.</summary>
        static bool Narrow(string exe)
        {
            return exe.EndsWith("-32.exe", StringComparison.OrdinalIgnoreCase);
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
                    foreach (string folder in Directory.GetDirectories(around).Select(Real).Where(i => i != null)) if (!found.Contains(folder, StringComparer.OrdinalIgnoreCase)) found.Add(folder);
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

        public bool IsUnity
        {
            get { return Exe != null && UnityGames.Is(Exe); }
        }

        public bool IsMaker
        {
            get { return Exe != null && MakerGames.Is(Exe); }
        }

        public bool IsUnreal
        {
            get { return Exe != null && UnrealGames.Is(Exe); }
        }

        /// <summary>The others get their editor and their voices over the connection, not as files.</summary>
        public bool IsRenpy
        {
            get { return !IsUnity && !IsMaker && !IsUnreal; }
        }

        /// <summary>The 32-bit program of a game that has both, or null.</summary>
        public string Exe32
        {
            get { return Exe == null || Narrow(Exe) ? null : ExesOf(Folder).FirstOrDefault(Narrow); }
        }

        /// <summary>What the game calls itself once it was open, and before that the name of its folder.</summary>
        public string Name
        {
            get
            {
                string name = KeptText("name");
                return name != "" ? name : IsMaker ? MakerGames.Title(Folder) : Path.GetFileName(Folder);
            }
        }

        /// <summary>The name of its program without spaces and signs. It stays the same in new versions.</summary>
        public string Id
        {
            get
            {
                string exe = Exe;
                return exe == null ? "" : MakerGames.Is(exe) ? MakerGames.Id(Folder) : UnrealGames.Is(exe) ? UnrealGames.Id(Folder) : Regex.Replace(Regex.Replace(Path.GetFileNameWithoutExtension(exe), "-32$", "").ToLowerInvariant(), "[^a-z0-9]+", "");
            }
        }

        public string InGame(string name)
        {
            return Path.Combine(Folder, "game", name);
        }

        public bool Added
        {
            get { return IsUnity ? UnityGames.Added(Exe) : IsMaker ? MakerGames.Added(this) : IsUnreal ? UnrealGames.Added(Folder) : File.Exists(InGame(Editors.Folder + Editors.Link)); }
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

        /// <summary>Null removes it. The game hears about it at once when it is open, unless only the app has to know.</summary>
        public void Keep(string key, object value, bool tell = true)
        {
            lock (this)
            {
                if (value == null) kept.Remove(key);
                else kept[key] = value;
                if (tell) commands.Add(SetUp());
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
            get { lock (this) return process; }
        }

        Dictionary<string, object> Command(string op, params object[] args)
        {
            return new Dictionary<string, object> { { "id", (++nextId).ToString() }, { "op", op }, { "args", args } };
        }

        Dictionary<string, object> SetUp()
        {
            if (IsRenpy) return Command("setup", kept.List("editors"), kept.Object("mine"));
            Dictionary<string, object> official = Editors.ToSend(this);
            talk = Voices.Talk(this, official);
            return Command("setup", official == null ? kept.List("editors") : new object[] { official }.Concat(kept.List("editors")).ToArray(), kept.Object("mine"), Voices.On(this) ? talk.List("lines") : new object[0]);
        }

        Dictionary<string, object> About()
        {
            return Command("about", new Dictionary<string, object> { { "pictures", Pictures } });
        }

        /// <summary>Where the pictures go that a game takes of itself.</summary>
        public static readonly string Pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Renpy Tools");

        /// <summary>Takes in a report from the game and returns what the game has to do.</summary>
        public string Exchange(Dictionary<string, object> report)
        {
            lock (this)
            {
                bool changed = false;
                int pid = report.Number("pid") == 0 ? Shown() : report.Number("pid");
                // The game is open twice. Only one of them can have the editor: the one the user looked at last.
                if (session != report.Text("session") && Connected && pid != process && pid != Overlay.Front())
                    return Json.Write(new Dictionary<string, object> { { "commands", new object[0] }, { "pause", 1 } });
                last = report;
                seen = DateTime.UtcNow;
                if (session != report.Text("session"))
                {
                    // The game was started again. What was meant for the last run is void.
                    session = report.Text("session");
                    process = pid;
                    changed = true;
                    line = null;
                    commands.Clear();
                    commands.Add(SetUp());
                    commands.Add(About());
                    foreach (string key in new[] { "name", "saves", "renpy", "game" })
                    {
                        if (report.Text(key) == "" || report.Text(key) == kept.Text(key)) continue;
                        kept[key] = report.Text(key);
                    }
                    App.Log(Name + " connected: " + (IsRenpy ? "Ren'Py " : "") + report.Text("renpy") + ", game " + report.Text("game"));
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
                if (Speaks) Speech.Need();
                foreach (Dictionary<string, object> said in report.List("speech").OfType<Dictionary<string, object>>()) Hear(said);
                if (Auto && line != null && Told() && DateTime.UtcNow > tried)
                {
                    // Again, because the first time can only finish the writing of the line.
                    tried = DateTime.UtcNow.AddSeconds(1.5);
                    commands.Add(Command("next"));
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

        // The talk in a Unity or RPG Maker game. A Ren'Py game sees to its own, with zz_voices.rpy. ---------------------

        /// <summary>What someone is saying now, or null. "name" is who, "spoken" whether the game has a recording of it.</summary>
        public Dictionary<string, object> Line
        {
            get { lock (this) return Connected ? line : null; }
        }

        /// <summary>Whether the editor of this game knows how to do that with a line: "back" or "next".</summary>
        public bool Knows(string what)
        {
            lock (this) return talk.List("lines").OfType<Dictionary<string, object>>().Any(i => i.Get(what) != null);
        }

        public bool Speaks
        {
            get { return talk.Count > 0 && Voices.On(this) && KeptText("quiet") == ""; }
        }

        public bool Auto
        {
            get { return KeptText("auto") != ""; }
        }

        void Hear(Dictionary<string, object> said)
        {
            if (!said.Yes("again"))
            {
                line = said.Text("text") == "" ? null : said;
                since = DateTime.UtcNow;
            }
            if (Voices.On(this) && (Speaks || said.Yes("again"))) Say(said);
        }

        void Say(Dictionary<string, object> said)
        {
            bool silent = said.Yes("spoken") || !Reads(said.Text("who"));
            Speech.Say(VoiceOf(said.Text("who")), silent ? "" : said.Text("text"));
        }

        /// <summary>Whether there was time enough for this line: until it was said, or else to read it.</summary>
        bool Told()
        {
            double seconds = (DateTime.UtcNow - since).TotalSeconds;
            bool aloud = Speaks && Speech.Problem == null && !line.Yes("spoken") && Speech.Speakable(line.Text("text")) != "" && Reads(line.Text("who"));
            return aloud ? seconds > 0.6 && Speech.Done : seconds > 1.5 + 0.055 * line.Text("text").Length;
        }

        /// <summary>Whether this one is read aloud. "" is the narrator.</summary>
        public bool Reads(string who)
        {
            return who == "" ? KeptText("narrator") == "" : !KeptList("silent").Contains(who);
        }

        public void Read(string who, bool aloud)
        {
            if (who == "") Keep("narrator", aloud ? null : "off", false);
            else
            {
                object[] others = KeptList("silent").Where(i => !who.Equals(i)).ToArray();
                Keep("silent", aloud ? others : others.Concat(new object[] { who }).ToArray(), false);
            }
            SayAgain();
        }

        public double[] VoiceOf(string who)
        {
            lock (this) return Speech.VoiceOf(talk, kept.Object("people"), who);
        }

        /// <summary>Says the line on the screen once more, with the voice as it is now.</summary>
        public void SayAgain()
        {
            lock (this) if (line != null) Say(line);
        }

        /// <summary>Null is the voice from the game's editor again.</summary>
        public void Choose(string who, double[] how)
        {
            Dictionary<string, object> people = KeptObject("people");
            if (how == null) people.Remove(who);
            else people[who] = how.Cast<object>().ToArray();
            Keep("people", people, false);
            SayAgain();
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

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int rights, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, int kind, StringBuilder name, ref int size);

        /// <summary>The process with the window of this game, or 0. An old RPG Maker game does not know it, because its page has a process of its own.</summary>
        int Shown()
        {
            Process[] all = Programs(Folder).SelectMany(i => System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(i))).ToArray();
            int found = all.Where(i => i.MainWindowHandle != IntPtr.Zero).Select(i => i.Id).FirstOrDefault();
            foreach (Process one in all) one.Dispose();
            return found;
        }

        /// <summary>The program of this game that is open now, no matter who started it, or 0.</summary>
        public int Open()
        {
            string start = Folder + "\\";
            foreach (string exe in Programs(Folder))
                foreach (Process one in System.Diagnostics.Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                    using (one)
                    {
                        // Not one.MainModule, which cannot look from a 32-bit program into a 64-bit one.
                        IntPtr handle = OpenProcess(0x1000, false, one.Id);
                        if (handle == IntPtr.Zero) continue;
                        var path = new StringBuilder(1024);
                        int size = path.Capacity;
                        bool good = QueryFullProcessImageName(handle, 0, path, ref size);
                        CloseHandle(handle);
                        if (good && path.ToString().StartsWith(start, StringComparison.OrdinalIgnoreCase)) return one.Id;
                    }
            return 0;
        }

        /// <summary>Starts the game, but never a second time while it is open. Returns what to tell the user.</summary>
        public string Play(bool narrow = false)
        {
            string exe = narrow ? Exe32 : Exe;
            if (exe == null) throw new Exception("The folder of this game is gone: " + Folder);
            int open = Open();
            if (open == 0) System.Diagnostics.Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Folder }).Dispose();
            if (!Connected) Overlay.Expected = DateTime.UtcNow.AddMinutes(2);
            return open == 0 ? Starting : Overlay.ToFront(open) ? "The game is open already." : Starting;
        }

        public const string Starting = "The game is starting. A big game can take a minute.";
    }

    /// <summary>
    /// The door that games knock on for work: a pipe that only programs of the same user on this
    /// computer can open. Nothing goes over the network.
    /// </summary>
    static class Link
    {
        /// <summary>The end of the name is for tests, so that they and a game that is being played do not get mixed up.</summary>
        static readonly string Pipe = "renpytools" + Environment.GetEnvironmentVariable("RENPYTOOLS_PIPE");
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
