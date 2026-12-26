using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RenpyTools
{
    /// <summary>
    /// Reads the lines of Unity games aloud. Ren'Py games do this themselves, with zz_voices.rpy. The engine
    /// and the voices are the same, and so is their folder. The engine is only in memory while a game needs it.
    /// </summary>
    static class Speech
    {
        sealed class Piece
        {
            public int Line, Voice;
            public float Pitch, Speed;
            public string Text;
        }

        static readonly object gate = new object();
        static readonly Queue<Piece> wanted = new Queue<Piece>();
        static Thread worker;
        static int line;
        static bool making;
        static DateTime needed, free;
        static IntPtr playing;

        /// <summary>Why there is no speech, or null.</summary>
        public static string Problem { get; private set; }

        /// <summary>Tests look at the sound instead of playing it.</summary>
        public static Action<byte[]> Instead = null;

        public static readonly string Folder = Path.Combine(Voices.Home, IntPtr.Size == 8 ? "windows-x64" : "windows-x86");

        /// <summary>A game with voices is open. Said again and again, so that the engine can go when this stops.</summary>
        public static void Need()
        {
            lock (gate)
            {
                needed = DateTime.UtcNow;
                if (worker != null || Problem != null) return;
                worker = new Thread(Work) { IsBackground = true, Name = "speech" };
                worker.Start();
            }
        }

        /// <summary>Whether everything has been said.</summary>
        public static bool Done
        {
            get { lock (gate) return wanted.Count == 0 && !making && DateTime.UtcNow >= free; }
        }

        /// <summary>Another line is on the screen. An empty one only ends the last.</summary>
        public static void Say(double[] how, string text)
        {
            Piece[] all = Pieces(Speakable(text)).Select(i => new Piece { Voice = (int)how[0], Pitch = (float)how[1], Speed = (float)how[2], Text = i }).ToArray();
            lock (gate)
            {
                line++;
                wanted.Clear();
                foreach (Piece piece in all)
                {
                    piece.Line = line;
                    wanted.Enqueue(piece);
                }
                Play(null);
                free = DateTime.UtcNow;
                Monitor.PulseAll(gate);
            }
        }

        static void Work()
        {
            IntPtr engine = IntPtr.Zero;
            try
            {
                Prepare();
                engine = Engine(models, Math.Max(1, Math.Min(4, Environment.ProcessorCount / 2)), "SessionConfig.session.intra_op.allow_spinning=0\n");
                App.Log("Voices ready for a Unity game");
                while (true)
                {
                    Piece piece;
                    lock (gate)
                    {
                        if (wanted.Count == 0)
                        {
                            if ((DateTime.UtcNow - needed).TotalSeconds > 30) break;
                            Monitor.Wait(gate, 1000);
                            continue;
                        }
                        piece = wanted.Dequeue();
                        making = true;
                    }
                    byte[] wave = Make(engine, piece);
                    lock (gate)
                    {
                        for (TimeSpan left; piece.Line == line && (left = free - DateTime.UtcNow) > TimeSpan.Zero;) Monitor.Wait(gate, left);
                        making = false;
                        if (piece.Line != line || wave == null) continue;
                        if (Instead != null) Instead(wave);
                        else Play(wave);
                        free = DateTime.UtcNow.AddSeconds((wave.Length - 44) / 2.0 / BitConverter.ToInt32(wave, 24));
                    }
                }
            }
            catch (Exception e)
            {
                App.Log("Voices: " + e);
                Problem = e.Message;
            }
            finally
            {
                if (engine != IntPtr.Zero) SherpaOnnxDestroyOfflineTts(engine);
                lock (gate)
                {
                    Play(null);
                    making = false;
                    worker = null;
                }
            }
        }

        [DllImport("winmm.dll")] static extern bool PlaySoundW(IntPtr sound, IntPtr module, int flags);

        /// <summary>Null stops the last one. Windows reads from this memory while it plays.</summary>
        static void Play(byte[] wave)
        {
            if (playing != IntPtr.Zero)
            {
                PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0);
                Marshal.FreeHGlobal(playing);
                playing = IntPtr.Zero;
            }
            if (wave == null) return;
            playing = Marshal.AllocHGlobal(wave.Length);
            Marshal.Copy(wave, 0, playing, wave.Length);
            PlaySoundW(playing, IntPtr.Zero, 1 | 2 | 4);  // at once, without a beep when it fails, from memory
        }

        // Who speaks -------------------------------------------------------------------------------

        // The groups of zz_voices.rpy: older women and men, then the younger women and men of its table.
        static readonly int[][] groups = { Enumerable.Range(0, 14).ToArray(), Enumerable.Range(14, 14).ToArray(),
            Enumerable.Range(28, 8).Concat(Enumerable.Range(44, 10)).ToArray(), Enumerable.Range(36, 8).Concat(Enumerable.Range(54, 10)).ToArray() };

        /// <summary>Voice, pitch and speed. The user chooses first, then the editor of the game. Everyone else always gets the same one of the others.</summary>
        public static double[] VoiceOf(Dictionary<string, object> voices, Dictionary<string, object> chosen, string who)
        {
            object how = chosen.Get(who) ?? voices.Object("cast").Where(i => who.IndexOf(i.Key, StringComparison.OrdinalIgnoreCase) >= 0).Select(i => i.Value).FirstOrDefault();
            if (how is object[]) return ((object[])how).Select(i => Convert.ToDouble(i, CultureInfo.InvariantCulture)).ToArray();
            int[] others = groups[voices.Text("others") == "men" ? 3 : 2];
            return new double[] { others[who.Sum(i => i) % others.Length], 1, 1 };
        }

        /// <summary>Whether a voice is a man's, whether it is younger, its place among the voices like it, and how many those are.</summary>
        public static int[] About(double voice)
        {
            int group = Array.FindIndex(groups, i => i.Contains((int)voice));
            return new[] { group % 2, group / 2, Array.IndexOf(groups[group], (int)voice), groups[group].Length };
        }

        /// <summary>The same steps and limits as "adjust" in zz_voices.rpy.</summary>
        public static double[] Adjust(double[] how, string part, int by)
        {
            int[] now = About(how[0]);
            var next = (double[])how.Clone();
            if (part == "man" || part == "younger")
            {
                int[] group = groups[part == "man" ? by + 2 * now[1] : now[0] + 2 * by];
                next[0] = group[now[2] % group.Length];
            }
            else if (part == "voice") next[0] = groups[now[0] + 2 * now[1]][(now[2] + by + now[3]) % now[3]];
            else if (part == "pitch") next[1] = Math.Round(Math.Max(0.75, how[1] + 0.03 * by), 2);
            else next[2] = Math.Round(Math.Max(0.75, how[2] + 0.05 * by), 2);
            // Any higher, and a younger voice would no longer sound like an adult.
            next[1] = Math.Min(next[1], About(next[0])[1] == 1 ? 1.05 : 1.15);
            next[2] = Math.Min(next[2], 1.3);
            return next;
        }

        // Text to speech text ----------------------------------------------------------------------

        /// <summary>A line as the game shows it, turned into something to read aloud. zz_voices.rpy does the same for Ren'Py.</summary>
        public static string Speakable(string text)
        {
            string t = Regex.Replace(text, @"<br */?>", " ");
            t = Regex.Replace(t, @"<[^<>]*>|\{[^{}]*\}", "");
            t = Regex.Replace(t, @"\*([^*]+)\*", m =>
            {
                string inner = m.Groups[1].Value;
                foreach (string[] sound in new[] { new[] { "sigh|groan", "<sigh>" }, new[] { "laugh|giggl|chuckl|snicker|haha", "<laugh>" }, new[] { "yawn|gasp|pant|breath|inhale|exhale|huff", "<breath>" } })
                    if (Regex.IsMatch(inner, sound[0], RegexOptions.IgnoreCase)) return " " + sound[1] + " ";
                // An *emphasised* word inside a sentence stays.
                return Regex.IsMatch(t.Substring(0, m.Index), @"[\w,]\s$") && Regex.IsMatch(t.Substring(m.Index + m.Length), @"^(\s\w|[,.!?])") ? inner : " ";
            });
            t = t.Replace('\u2019', '\'').Replace("\u2026", "...");
            t = Regex.Replace(t, "[\u2013\u2014]|--+", ", ");
            t = Regex.Replace(t, @"\b(\w{1,2})[,-]\s?(?=\1)", "$1, ", RegexOptions.IgnoreCase);
            t = Regex.Replace(t, "[()\\[\\]{}\"\u201c\u201d\u00ab\u00bb*_~^=|\\\\]", " ");
            t = Regex.Replace(t, @"^[\s>.,\-!?]+", "");
            t = Regex.Replace(t, @"\.{2,}", "... ");
            t = Regex.Replace(t, "[!?]{2,}", m => m.Value.Contains("?") && m.Value.Contains("!") ? "?!" : m.Value.Substring(0, 1));
            t = Regex.Replace(t, @"([^\W\d_])\1{3,}", "$1$1$1");
            // Shouted words would be spelled out letter by letter.
            t = Regex.Replace(t, Regex.IsMatch(t, @"\b[A-Z]{4,}\b") ? @"\b[A-Z]{2,}\b" : @"\b(YES|NO|OH|AH|NOW|NOT|YOU|THE|AND|OUT|WHY|HOW|WHO|GET|ARE|WAS|CAN|MY|ME|IT|IS|DO|GO|SO)\b", m => m.Value.ToLowerInvariant());
            t = Regex.Replace(t, @"[^\w\s.,!?;:'%$&+/<>-]", " ");
            t = Regex.Replace(Regex.Replace(t, @"\s+", " "), @"\s+([.,!?])", "$1").Trim(' ', ',', '-');
            return Regex.IsMatch(t, @"[^\W_]") ? t : "";
        }

        /// <summary>Long lines in parts, so that the first one starts soon.</summary>
        public static List<string> Pieces(string text)
        {
            var all = new List<string>();
            foreach (string sentence in Regex.Split(text, @"(?<=[.!?])\s+").Where(i => i != ""))
            {
                int last = all.Count - 1;
                if (last >= 0 && all[last].Length + sentence.Length <= (last == 0 ? 60 : 160)) all[last] += " " + sentence;
                else all.Add(sentence);
            }
            return all;
        }

        // The engine -------------------------------------------------------------------------------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string file);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileExW(string from, string to, int flags);
        [DllImport("sherpa-onnx-c-api", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxCreateOfflineTts(IntPtr setup);
        [DllImport("sherpa-onnx-c-api", CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyOfflineTts(IntPtr engine);
        [DllImport("sherpa-onnx-c-api", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SherpaOnnxOfflineTtsGenerateWithConfig(IntPtr engine, IntPtr text, IntPtr request, IntPtr callback, IntPtr argument);
        [DllImport("sherpa-onnx-c-api", CallingConvention = CallingConvention.Cdecl)] static extern void SherpaOnnxDestroyOfflineTtsGeneratedAudio(IntPtr audio);

        static readonly string[] models = { "duration_predictor.onnx", "text_encoder.onnx", "vector_estimator.onnx", "vocoder.onnx" };
        const string Session = "SessionConfig.session.";

        /// <summary>Memory in the layout of the engine's C structures.</summary>
        sealed class Native : IDisposable
        {
            readonly List<IntPtr> all = new List<IntPtr>();

            public IntPtr Text(string text)
            {
                byte[] data = Encoding.UTF8.GetBytes(text + "\0");
                return Hold(data);
            }

            IntPtr Hold(byte[] data)
            {
                IntPtr at = Marshal.AllocHGlobal(data.Length);
                Marshal.Copy(data, 0, at, data.Length);
                all.Add(at);
                return at;
            }

            /// <summary>p is a text, i a whole number and f a fraction. Capitals take the next value, the others stay empty.</summary>
            public IntPtr Structure(string kinds, params object[] values)
            {
                var data = new MemoryStream();
                int next = 0;
                foreach (char kind in kinds)
                {
                    bool text = char.ToLower(kind) == 'p';
                    while (text && data.Length % IntPtr.Size != 0) data.WriteByte(0);
                    object value = char.IsUpper(kind) ? values[next++] : null;
                    byte[] part = value == null ? new byte[text ? IntPtr.Size : 4]
                        : text ? (IntPtr.Size == 8 ? BitConverter.GetBytes(Text((string)value).ToInt64()) : BitConverter.GetBytes(Text((string)value).ToInt32()))
                        : value is int ? BitConverter.GetBytes((int)value) : BitConverter.GetBytes((float)value);
                    data.Write(part, 0, part.Length);
                }
                data.Write(new byte[256], 0, 256);  // both structures end with room for later
                return Hold(data.ToArray());
            }

            public void Dispose()
            {
                foreach (IntPtr one in all) Marshal.FreeHGlobal(one);
            }
        }

        static IntPtr Engine(string[] models, int threads, string more)
        {
            foreach (string library in new[] { "onnxruntime.dll", "sherpa-onnx-c-api.dll" })
                if (LoadLibraryW(Path.Combine(Folder, library)) == IntPtr.Zero) throw new Exception("The voices did not start. Download them again.");
            string options = Path.Combine(Folder, "engine-app.txt");
            File.WriteAllText(options, "EnableCpuMemArena=0\n" + more);
            string[] files = models.Concat(new[] { "tts.json", "unicode_indexer.bin" }).Select(i => Path.Combine(Folder, i)).Concat(new[] { AllVoices() }).ToArray();
            using (var native = new Native())
            {
                IntPtr engine = SherpaOnnxCreateOfflineTts(native.Structure("ppppfffp" + "IiP" + "pppppffp" + "ppppfppp" + "ppppfp" + "ppppppffff" + "pppppppi" + "PPPPPPP" + "pIpF",
                    new object[] { threads, "cpu:" + options }.Concat(files).Concat(new object[] { 1, 1f }).ToArray()));
                if (engine == IntPtr.Zero) throw new Exception("The voices did not start. Download them again.");
                return engine;
            }
        }

        /// <summary>
        /// Once, and only with 64 bits: the engine writes the model down the way the processor wants it. Windows then
        /// reads what it needs from there, instead of 300 MB of memory. zz_voices.rpy does the same, with the same marks.
        /// </summary>
        static void Prepare()
        {
            string mark = Path.Combine(Folder, "prepared-1"), part = Path.Combine(Folder, "part");
            if (IntPtr.Size != 8 || File.Exists(mark) || new DriveInfo(Path.GetPathRoot(Folder)).AvailableFreeSpace < 700L << 20) return;
            if (Directory.Exists(part) && (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(part)).TotalSeconds < 120) return;  // a game is doing it
            Directory.CreateDirectory(part);
            foreach (string name in models)
                // The engine loads four models, and each writes over the one before. So the one to prepare goes last.
                SherpaOnnxDestroyOfflineTts(Engine(new[] { models[0], models[0], models[0], name }, 2,
                    Session + "optimized_model_filepath=" + Path.Combine(part, name) + "\n" + Session + "optimized_model_external_initializers_file_name=" + name + ".data\n"
                    + Session + "optimized_model_external_initializers_min_size_in_bytes=1024\n" + Session + "save_external_prepacked_constant_initializers=1\n"));
            foreach (string name in models)
                foreach (string file in new[] { name + ".data", name })
                    if (!MoveFileExW(Path.Combine(part, file), Path.Combine(Folder, file), 1)) throw new IOException("The voices could not be prepared.");
            Directory.Delete(part);
            File.WriteAllText(mark, "1");
        }

        /// <summary>The table of the younger voices in zz_voices.rpy: "F2 1 F5 -.2 / 1.0 1.02" is woman 2 less a fifth of woman 5, then pitch and speed.</summary>
        static readonly string[][] mixes = Regex.Match(Encoding.UTF8.GetString(App.Asset("zz_voices.rpy")), "YOUNGER = \"\"\"(.*?)\"\"\"", RegexOptions.Singleline).Groups[1].Value
            .Split('\n').Where(i => i.Contains("/")).Select(i => i.Split(new[] { ' ', '\r' }, StringSplitOptions.RemoveEmptyEntries)).ToArray();

        static float Number(string text)
        {
            return float.Parse(text, CultureInfo.InvariantCulture);
        }

        /// <summary>The voices of the download with the younger ones behind them, made once.</summary>
        static string AllVoices()
        {
            byte[] sum;
            using (SHA256 sha = SHA256.Create()) sum = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", mixes.Select(i => string.Join(" ", i)))));
            string path = Path.Combine(Folder, "voices-app-" + BitConverter.ToString(sum, 0, 4).Replace("-", "") + ".bin");
            if (File.Exists(path)) return path;
            byte[] plain = File.ReadAllBytes(Path.Combine(Folder, "voices.bin"));
            // The header: voices, rows and columns of how each voice sounds, and the same of its timing.
            long[] head = Enumerable.Range(0, 6).Select(i => BitConverter.ToInt64(plain, 8 * i)).ToArray();
            int count = (int)head[0], at = 48;
            int[] sizes = { (int)(head[1] * head[2]), (int)(head[4] * head[5]) };
            head[0] = head[3] = count + mixes.Length;
            using (var all = new MemoryStream())
            {
                foreach (long i in head) all.Write(BitConverter.GetBytes(i), 0, 8);
                foreach (int size in sizes)
                {
                    all.Write(plain, at, 4 * size * count);
                    foreach (string[] mix in mixes)
                        for (int i = 0; i < size; i++)
                        {
                            float value = 0;
                            for (int n = 0; mix[n] != "/"; n += 2) value += Number(mix[n + 1]) * BitConverter.ToSingle(plain, at + 4 * (((mix[n][0] == 'M' ? 14 : 0) + mix[n][1] - '1') * size + i));
                            all.Write(BitConverter.GetBytes(value), 0, 4);
                        }
                    at += 4 * size * count;
                }
                File.WriteAllBytes(path + ".part", all.ToArray());
            }
            File.Move(path + ".part", path);
            return path;
        }

        /// <summary>A WAV file, or null when there is nothing to hear.</summary>
        static byte[] Make(IntPtr engine, Piece piece)
        {
            float pitch = piece.Pitch, speed = piece.Speed;
            if (piece.Voice >= 28)
            {
                string[] tone = mixes[piece.Voice - 28];
                pitch *= Number(tone[tone.Length - 2]);
                speed *= Number(tone[tone.Length - 1]);
            }
            IntPtr audio;
            using (var native = new Native())
                audio = SherpaOnnxOfflineTtsGenerateWithConfig(engine, native.Text(piece.Text), native.Structure("FFIpiipIP", 1f, speed / pitch, piece.Voice, 5, "{\"lang\":\"en\"}"), IntPtr.Zero, IntPtr.Zero);
            if (audio == IntPtr.Zero) return null;
            float[] samples;
            int rate;
            try
            {
                samples = new float[Marshal.ReadInt32(audio, IntPtr.Size)];
                rate = Marshal.ReadInt32(audio, IntPtr.Size + 4);
                if (samples.Length > 0) Marshal.Copy(Marshal.ReadIntPtr(audio), samples, 0, samples.Length);
            }
            finally
            {
                SherpaOnnxDestroyOfflineTtsGeneratedAudio(audio);
            }
            // Every clip comes with about half a second of silence on each side.
            int first = Array.FindIndex(samples, i => Math.Abs(i) >= 0.008), last = Array.FindLastIndex(samples, i => Math.Abs(i) >= 0.008);
            if (first < 0) return null;
            first = Math.Max(0, first - rate / 25);
            int length = Math.Min(samples.Length, last + rate / 6) - first, playedAt = (int)(rate * pitch);  // another rate shifts the pitch
            using (var data = new MemoryStream())
            using (var wave = new BinaryWriter(data))
            {
                wave.Write(Encoding.ASCII.GetBytes("RIFF"));
                wave.Write(36 + 2 * length);
                wave.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                wave.Write(16);
                wave.Write((short)1);
                wave.Write((short)1);
                wave.Write(playedAt);
                wave.Write(2 * playedAt);
                wave.Write((short)2);
                wave.Write((short)16);
                wave.Write(Encoding.ASCII.GetBytes("data"));
                wave.Write(2 * length);
                for (int i = 0; i < length; i++) wave.Write((short)Math.Max(-32768, Math.Min(32767, Math.Round(samples[first + i] * 32767))));
                return data.ToArray();
            }
        }
    }
}
