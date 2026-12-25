// Runs a program on a desktop of its own that nobody sees, so that tests do not get in the way:
//   hidden.exe SECONDS PROGRAM ARGUMENTS...
// It ends the program after that many seconds, and returns its exit code.
using System;
using System.Linq;
using System.Runtime.InteropServices;

static class Hidden
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Startup
    {
        public int Size;
        public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, More;
        public IntPtr Reserved2, In, Out, Error;
    }

    [StructLayout(LayoutKind.Sequential)] struct Started { public IntPtr Process, Thread; public int Id, ThreadId; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool CreateProcess(string program, System.Text.StringBuilder line, IntPtr a, IntPtr b, bool inherit, int flags, IntPtr environment, string folder, ref Startup startup, out Started started);
    [DllImport("kernel32.dll")] static extern IntPtr GetStdHandle(int which);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr handle, int milliseconds);
    [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, int code);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out int code);

    static int Main(string[] args)
    {
        if (CreateDesktop("renpytools-test", IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero) == IntPtr.Zero) return 201;
        var startup = new Startup { Desktop = "renpytools-test", Flags = 0x100, In = GetStdHandle(-10), Out = GetStdHandle(-11), Error = GetStdHandle(-12) };
        startup.Size = Marshal.SizeOf(startup);
        Started started;
        string line = string.Join(" ", args.Skip(1).Select(i => "\"" + i + "\""));
        if (!CreateProcess(null, new System.Text.StringBuilder(line), IntPtr.Zero, IntPtr.Zero, true, 0, IntPtr.Zero, null, ref startup, out started))
        {
            Console.Error.WriteLine("cannot start " + line + ": error " + Marshal.GetLastWin32Error());
            return 202;
        }
        if (WaitForSingleObject(started.Process, int.Parse(args[0]) * 1000) != 0) TerminateProcess(started.Process, 124);
        WaitForSingleObject(started.Process, 5000);
        int code;
        GetExitCodeProcess(started.Process, out code);
        return code;
    }
}
