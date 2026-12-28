using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;

[assembly: AssemblyTitle("Renpy Tools")]
[assembly: AssemblyProduct("Renpy Tools")]
[assembly: AssemblyCopyright("Copyright (c) 2026 shamsosman1, MIT License")]
[assembly: AssemblyVersion(RenpyTools.App.Version + ".0")]
[assembly: AssemblyFileVersion(RenpyTools.App.Version + ".0")]
// Without this, Windows treats the program as one from 2010, with outdated encryption.
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace RenpyTools
{
    static class App
    {
        public const string Version = "0.13.1";

        /// <summary>What the app keeps: its settings, a log, and backups of saves.</summary>
        public static readonly string Home = Path.Combine(Environment.GetEnvironmentVariable("APPDATA"), "RenpyTools");

        public static readonly string Exe = Assembly.GetExecutingAssembly().Location;

        [STAThread]
        static void Main()
        {
            bool first;
            using (new Mutex(true, "RenpyTools.app", out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "RenpyTools.show"))
            {
                if (!first)
                {
                    // The app is open already, so only bring it to the front.
                    show.Set();
                    return;
                }
                Directory.CreateDirectory(Home);
                Updates.Clean();
                AppDomain.CurrentDomain.UnhandledException += (s, e) => Log("CRASH " + e.ExceptionObject);
                var app = new Application();
                app.DispatcherUnhandledException += (s, e) =>
                {
                    Log("ERROR " + e.Exception);
                    e.Handled = true;
                    if (MainWindow.Shown != null) MainWindow.Shown.Say(e.Exception.Message, true);
                };
                Ui.Setup(app);
                Lang.Load();
                Link.Start();
                var window = new MainWindow();
                new Overlay(window).Start();
                ThreadPool.RegisterWaitForSingleObject(show, (s, late) => window.Dispatcher.BeginInvoke(new Action(window.ToFront)), null, -1, false);
                app.Run(window);
            }
            // Only now, because a second one would just bring this one to the front.
            if (Updates.Installed) Process.Start(Exe);
        }

        static readonly object logging = new object();

        public static void Log(string line)
        {
            try
            {
                lock (logging)
                {
                    string path = Path.Combine(Home, "log.txt");
                    if (File.Exists(path) && new FileInfo(path).Length > 1 << 20) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + line + "\r\n");
                }
            }
            catch (IOException) { }
        }

        /// <summary>A file that is built into the program.</summary>
        public static byte[] Asset(string name)
        {
            using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var to = new MemoryStream())
            {
                from.CopyTo(to);
                return to.ToArray();
            }
        }

        public static string Sha256(byte[] data)
        {
            using (var sum = SHA256.Create()) return Hex(sum.ComputeHash(data));
        }

        public static string Hex(byte[] data)
        {
            return string.Concat(data.Select(b => b.ToString("x2")));
        }

        /// <summary>Under another name first, so that a file is never half there.</summary>
        public static void Write(string path, byte[] data)
        {
            string part = path + ".tmp";
            File.WriteAllBytes(part, data);
            for (int tries = 1; ; tries++)
            {
                try
                {
                    if (File.Exists(path)) File.Replace(part, path, null);
                    else File.Move(part, path);
                    return;
                }
                catch (Exception e)
                {
                    // Another program, such as a virus scanner, may hold the file for a moment.
                    if (tries == 10 || !(e is IOException || e is UnauthorizedAccessException)) throw;
                    Thread.Sleep(30);
                }
            }
        }
    }

    /// <summary>JSON as plain dictionaries and arrays, with getters that forgive what is missing.</summary>
    static class Json
    {
        static JavaScriptSerializer Tool()
        {
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 200 };
        }

        public static Dictionary<string, object> Parse(string text)
        {
            var found = Tool().DeserializeObject(text) as Dictionary<string, object>;
            if (found == null) throw new Exception("This is not what was expected.");
            return found;
        }

        public static string Write(object value)
        {
            return Tool().Serialize(value);
        }

        public static object Get(this Dictionary<string, object> from, string key)
        {
            object value;
            return from != null && from.TryGetValue(key, out value) ? value : null;
        }

        public static string Text(this Dictionary<string, object> from, string key)
        {
            object value = from.Get(key);
            return value == null ? "" : value.ToString();
        }

        public static bool Yes(this Dictionary<string, object> from, string key)
        {
            object value = from.Get(key);
            return value is bool && (bool)value;
        }

        public static int Number(this Dictionary<string, object> from, string key)
        {
            object value = from.Get(key);
            return value is int ? (int)value : 0;
        }

        public static Dictionary<string, object> Object(this Dictionary<string, object> from, string key)
        {
            return from.Get(key) as Dictionary<string, object> ?? new Dictionary<string, object>();
        }

        public static object[] List(this Dictionary<string, object> from, string key)
        {
            return from.Get(key) as object[] ?? new object[0];
        }
    }

    /// <summary>Everything the app remembers, in one file.</summary>
    static class Settings
    {
        static readonly string path = Path.Combine(App.Home, "settings.json");
        static readonly Dictionary<string, object> all = Read();

        static Dictionary<string, object> Read()
        {
            try
            {
                if (File.Exists(path)) return Json.Parse(File.ReadAllText(path, Encoding.UTF8));
            }
            catch (Exception e)
            {
                // Kept for a look, and never overwritten.
                App.Log("settings: " + e.Message);
                File.Copy(path, path + ".broken", true);
            }
            return new Dictionary<string, object>();
        }

        public static object Get(string key)
        {
            lock (all) return all.Get(key);
        }

        /// <summary>A stored object, to be changed and set again.</summary>
        public static Dictionary<string, object> Copy(string key)
        {
            var now = Get(key) as Dictionary<string, object>;
            return now == null ? new Dictionary<string, object>() : new Dictionary<string, object>(now);
        }

        /// <summary>Null removes it.</summary>
        public static void Set(string key, object value)
        {
            lock (all)
            {
                if (value == null) all.Remove(key);
                else all[key] = value;
                App.Write(path, Encoding.UTF8.GetBytes(Json.Write(all)));
            }
        }
    }
}
