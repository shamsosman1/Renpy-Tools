// Gets the connector into Unity games that have no list to put it on: those of the "IL2CPP" kind, and
// older ones of the "Mono" kind. In Unreal games it starts UE4SS instead, which runs our script there. Door.cs makes a file that such a game loads by itself; that file calls Go.
// All of this runs on the .NET Framework that is part of Windows, inside the game.

using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RenpyTools
{
    public static class Start
    {
        static readonly string folder = Path.GetDirectoryName(typeof(Start).Assembly.Location);

        /// <summary>The game is only just starting, so this may not wait for anything.</summary>
        public static void Go()
        {
            string unreal = Path.Combine(Path.GetDirectoryName(folder), @"ue4ss\UE4SS.dll");
            new Thread(() =>
            {
                try
                {
                    if (File.Exists(unreal)) Unreal(unreal);
                    else Wait();
                }
                catch (Exception e)
                {
                    Log(e.ToString());
                }
            }) { IsBackground = true, Name = "renpytools start" }.Start();
        }

        delegate bool OnWindow(IntPtr window, IntPtr nothing);
        delegate IntPtr OnMessage(int code, IntPtr a, IntPtr b);
        delegate void OnTime(IntPtr window, uint message, IntPtr id, uint time);

        [DllImport("user32.dll")] static extern bool EnumWindows(OnWindow each, IntPtr nothing);
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookExW(int kind, OnMessage each, IntPtr library, int thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern bool PostMessageW(IntPtr window, uint message, IntPtr a, IntPtr b);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr window, IntPtr id, uint pause, OnTime each);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr window, IntPtr id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandleW(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr library, string name);
        [DllImport("kernel32.dll")] static extern int GetCurrentProcessId();

        // Kept here, so that .NET does not tidy them up while Windows still calls them.
        static OnMessage message;
        static OnTime time;
        static IntPtr hook, timer;
        static int ticks;

        /// <summary>Waits for the game's window. The thread that made it is the one on which Unity lets itself be asked.</summary>
        static void Wait()
        {
            int main = 0;
            IntPtr game = IntPtr.Zero;
            for (int i = 0; i < 1200 && main == 0; i++)
            {
                Thread.Sleep(250);
                if (GetModuleHandleW("GameAssembly.dll") != IntPtr.Zero || Mono() != IntPtr.Zero) main = Window("UnityWndClass", out game);
            }
            if (main == 0) return;
            message = (code, a, b) =>
            {
                if (timer == IntPtr.Zero)
                {
                    time = (window, kind, id, now) => Tick();
                    timer = SetTimer(IntPtr.Zero, IntPtr.Zero, 15, time);
                    UnhookWindowsHookEx(hook);
                }
                return CallNextHookEx(hook, code, a, b);
            };
            hook = SetWindowsHookExW(3, message, IntPtr.Zero, main);
            if (hook == IntPtr.Zero) throw new Exception("Windows does not let us onto the main thread: " + Marshal.GetLastWin32Error());
            // Empty messages, so that the game comes by. While it loads it does not look at any.
            for (int i = 0; i < 1200 && timer == IntPtr.Zero; i++)
            {
                PostMessageW(game, 0, IntPtr.Zero, IntPtr.Zero);
                Thread.Sleep(250);
            }
            if (timer == IntPtr.Zero) throw new Exception("The game did not answer.");
        }

        /// <summary>The thread of the game's window of this class, or 0 while there is none.</summary>
        static int Window(string kind, out IntPtr game)
        {
            int main = 0;
            IntPtr found = IntPtr.Zero;
            EnumWindows((window, nothing) =>
            {
                int process, thread = GetWindowThreadProcessId(window, out process);
                var name = new StringBuilder(64);
                if (process == GetCurrentProcessId() && GetClassNameW(window, name, name.Capacity) > 0 && name.ToString() == kind)
                {
                    main = thread;
                    found = window;
                }
                return main == 0;
            }, IntPtr.Zero);
            game = found;
            return main;
        }

        // Unreal games ------------------------------------------------------------------------------

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll")] static extern IntPtr OpenThread(int rights, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern int SuspendThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern int ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr thing);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeoutW(IntPtr window, uint message, IntPtr a, IntPtr b, int how, int time, out IntPtr result);
        [DllImport("ntdll.dll")] static extern int NtQueryInformationThread(IntPtr thread, int what, out IntPtr start, int size, IntPtr nothing);

        /// <summary>
        /// UE4SS has to be there early, because it waits for names that the engine only makes while it starts. After that it looks
        /// for parts of the engine, and gives up for good when one is not made yet. On a slow disk that happens. So it is held
        /// in between, until the game runs: then all parts are there.
        /// </summary>
        static void Unreal(string path)
        {
            string log = Path.ChangeExtension(path, ".log");
            File.Delete(log);  // the one of the last start would tell us wrong things
            IntPtr ue4ss = LoadLibraryW(path), held = IntPtr.Zero, game;
            if (ue4ss == IntPtr.Zero) throw new Exception("Windows does not load UE4SS: " + Marshal.GetLastWin32Error());
            for (int i = 0; i < 60000 && held == IntPtr.Zero; i++)
            {
                Thread.Sleep(10);
                string said = Read(log);
                if (said.Contains("CDO located") || said.Contains("Fatal Error")) return;
                if (said.Contains("Waiting for object construction")) held = Hold(ue4ss);
            }
            if (held == IntPtr.Zero) return;
            // The window comes too early in some games. But only a game that is done starting answers again and again.
            for (int i = 0, calm = 0; i < 3000 && calm < 10; i++)
            {
                Thread.Sleep(100);
                calm = Window("#32770", out game) == 0 && Window("UnrealWindow", out game) != 0 && SendMessageTimeoutW(game, 0, IntPtr.Zero, IntPtr.Zero, 2, 200, out game) != IntPtr.Zero ? calm + 1 : 0;
            }
            ResumeThread(held);
            CloseHandle(held);
        }

        static string Read(string path)
        {
            if (!File.Exists(path)) return "";
            using (var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))) return file.ReadToEnd();
        }

        /// <summary>Stops the thread that UE4SS was started with, and gives it back. Only while it sleeps, because then it holds nothing that the game waits for.</summary>
        static IntPtr Hold(IntPtr ue4ss)
        {
            Process me = Process.GetCurrentProcess();
            long from = ue4ss.ToInt64(), to = from;
            foreach (ProcessModule part in me.Modules) if (part.BaseAddress == ue4ss) to = from + part.ModuleMemorySize;
            foreach (ProcessThread one in me.Threads)
            {
                IntPtr start, thread = OpenThread(0x42, false, one.Id);  // to ask it and to stop it
                if (thread == IntPtr.Zero) continue;
                if (NtQueryInformationThread(thread, 9, out start, IntPtr.Size, IntPtr.Zero) == 0 && start.ToInt64() >= from && start.ToInt64() < to
                    && one.ThreadState == System.Diagnostics.ThreadState.Wait && one.WaitReason == ThreadWaitReason.ExecutionDelay && SuspendThread(thread) != -1) return thread;
                CloseHandle(thread);
            }
            return IntPtr.Zero;
        }

        // Unity on the main thread --------------------------------------------------------------------

        static bool busy;

        /// <summary>On the main thread, between two pictures.</summary>
        static void Tick()
        {
            // A message box of the game runs its own messages, also while we are in here.
            if (busy) return;
            busy = true;
            try
            {
                // The first seconds belong to the game.
                if (++ticks < 100) return;
                if (GetModuleHandleW("GameAssembly.dll") != IntPtr.Zero)
                {
                    if (Unity.Ready()) Unity.Tick();
                }
                else if (StartMono()) KillTimer(IntPtr.Zero, timer);
            }
            catch (Exception e)
            {
                Log(e.ToString());
                KillTimer(IntPtr.Zero, timer);
            }
            finally
            {
                busy = false;
            }
        }

        // Older games of the Mono kind. Their .NET is Mono, so it has to load the connector itself. ---------

        static IntPtr Mono()
        {
            IntPtr now = GetModuleHandleW("mono-2.0-bdwgc.dll");
            return now != IntPtr.Zero ? now : GetModuleHandleW("mono.dll");
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Ask0();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Ask1(IntPtr a);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr AskOpen(IntPtr domain, byte[] path);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] delegate IntPtr AskClass(IntPtr image, string space, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl, CharSet = CharSet.Ansi)] delegate IntPtr AskMethod(IntPtr klass, string name, int count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr AskRun(IntPtr method, IntPtr thing, IntPtr args, out IntPtr error);

        static T Ask<T>(string name) where T : class
        {
            IntPtr at = GetProcAddress(Mono(), name);
            if (at == IntPtr.Zero) throw new Exception("This Mono has no " + name);
            return Marshal.GetDelegateForFunctionPointer(at, typeof(T)) as T;
        }

        static bool StartMono()
        {
            IntPtr domain = Ask<Ask0>("mono_domain_get")();
            if (domain == IntPtr.Zero) return false;
            IntPtr part = Ask<AskOpen>("mono_domain_assembly_open")(domain, Encoding.UTF8.GetBytes(Path.Combine(folder, "RenpyToolsUnity.dll") + "\0"));
            if (part == IntPtr.Zero) throw new Exception("Mono does not load the connector.");
            IntPtr link = Ask<AskClass>("mono_class_from_name")(Ask<Ask1>("mono_assembly_get_image")(part), "RenpyTools", "UnityLink"), error;
            Ask<AskRun>("mono_runtime_invoke")(Ask<AskMethod>("mono_class_get_method_from_name")(link, "Start", 0), IntPtr.Zero, IntPtr.Zero, out error);
            if (error != IntPtr.Zero) throw new Exception("The connector did not start.");
            return true;
        }

        // The log -------------------------------------------------------------------------------

        static bool first = true;

        /// <summary>Of this start only. Every other start empties it.</summary>
        public static void Log(string text)
        {
            try
            {
                string path = Path.Combine(folder, "log.txt"), line = DateTime.Now.ToString("HH:mm:ss ") + text + "\r\n";
                if (first) File.WriteAllText(path, line);
                else File.AppendAllText(path, line);
                first = false;
            }
            catch (Exception)
            {
                // Only the log.
            }
        }
    }
}
