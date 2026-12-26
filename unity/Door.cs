// Writes the way into Unity games that have no list of files to load, see Start.cs. Only runs while the app is built.
//
// Every Unity game asks Windows for winmm.dll, and looks in its own folder first. So a file with that name there
// is loaded by the game itself. Ours has all the functions of the real one and passes each call on to it, and it
// loads renpytools\RenpyToolsStart.dll. C# cannot make such a file, but ilasm, which is part of Windows, can:
// this program writes the text for it. "Door.exe 64" is for games with 64 bits, "Door.exe 32" for the others.

using System;
using System.Linq;

static class Door
{
    // Each function with how many values it takes, as in Windows' own list for programmers.
    const string Names = @"CloseDriver:3 DefDriverProc:5 DriverCallback:7 DrvGetModuleHandle:1 GetDriverModuleHandle:1 OpenDriver:3 PlaySound:3 PlaySoundA:3
        PlaySoundW:3 SendDriverMessage:4 WOWAppExit:1 auxGetDevCapsA:3 auxGetDevCapsW:3 auxGetNumDevs:0 auxGetVolume:2 auxOutMessage:4 auxSetVolume:2
        joyConfigChanged:1 joyGetDevCapsA:3 joyGetDevCapsW:3 joyGetNumDevs:0 joyGetPos:2 joyGetPosEx:2 joyGetThreshold:2 joyReleaseCapture:1 joySetCapture:4
        joySetThreshold:2 mciExecute:1 mmsystemGetVersion:0 mciDriverNotify:3 mciDriverYield:1 mciFreeCommandResource:1 mciGetCreatorTask:1 mciGetDeviceIDA:1
        mciGetDeviceIDFromElementIDA:2 mciGetDeviceIDFromElementIDW:2 mciGetDeviceIDW:1 mciGetDriverData:1 mciGetErrorStringA:3 mciGetErrorStringW:3
        mciGetYieldProc:2 mciLoadCommandResource:3 mciSendCommandA:4 mciSendCommandW:4 mciSendStringA:4 mciSendStringW:4 mciSetDriverData:2 mciSetYieldProc:3
        midiConnect:3 midiDisconnect:3 midiInAddBuffer:3 midiInClose:1 midiInGetDevCapsA:3 midiInGetDevCapsW:3 midiInGetErrorTextA:3 midiInGetErrorTextW:3
        midiInGetID:2 midiInGetNumDevs:0 midiInMessage:4 midiInOpen:5 midiInPrepareHeader:3 midiInReset:1 midiInStart:1 midiInStop:1 midiInUnprepareHeader:3
        midiOutCacheDrumPatches:4 midiOutCachePatches:4 midiOutClose:1 midiOutGetDevCapsA:3 midiOutGetDevCapsW:3 midiOutGetErrorTextA:3 midiOutGetErrorTextW:3
        midiOutGetID:2 midiOutGetNumDevs:0 midiOutGetVolume:2 midiOutLongMsg:3 midiOutMessage:4 midiOutOpen:5 midiOutPrepareHeader:3 midiOutReset:1
        midiOutSetVolume:2 midiOutShortMsg:2 midiOutUnprepareHeader:3 midiStreamClose:1 midiStreamOpen:6 midiStreamOut:3 midiStreamPause:1 midiStreamPosition:3
        midiStreamProperty:3 midiStreamRestart:1 midiStreamStop:1 mixerClose:1 mixerGetControlDetailsA:3 mixerGetControlDetailsW:3 mixerGetDevCapsA:3
        mixerGetDevCapsW:3 mixerGetID:3 mixerGetLineControlsA:3 mixerGetLineControlsW:3 mixerGetLineInfoA:3 mixerGetLineInfoW:3 mixerGetNumDevs:0 mixerMessage:4
        mixerOpen:5 mixerSetControlDetails:3 mmDrvInstall:4 mmGetCurrentTask:0 mmTaskBlock:1 mmTaskCreate:3 mmTaskSignal:1 mmTaskYield:0 mmioAdvance:3
        mmioAscend:3 mmioClose:2 mmioCreateChunk:3 mmioDescend:4 mmioFlush:2 mmioGetInfo:3 mmioInstallIOProcA:3 mmioInstallIOProcW:3 mmioOpenA:3 mmioOpenW:3
        mmioRead:3 mmioRenameA:4 mmioRenameW:4 mmioSeek:3 mmioSendMessage:4 mmioSetBuffer:4 mmioSetInfo:3 mmioStringToFOURCCA:2 mmioStringToFOURCCW:2 mmioWrite:3
        sndPlaySoundA:2 sndPlaySoundW:2 timeBeginPeriod:1 timeEndPeriod:1 timeGetDevCaps:2 timeGetSystemTime:2 timeGetTime:0 timeKillEvent:1 timeSetEvent:5
        waveInAddBuffer:3 waveInClose:1 waveInGetDevCapsA:3 waveInGetDevCapsW:3 waveInGetErrorTextA:3 waveInGetErrorTextW:3 waveInGetID:2 waveInGetNumDevs:0
        waveInGetPosition:3 waveInMessage:4 waveInOpen:6 waveInPrepareHeader:3 waveInReset:1 waveInStart:1 waveInStop:1 waveInUnprepareHeader:3 waveOutBreakLoop:1
        waveOutClose:1 waveOutGetDevCapsA:3 waveOutGetDevCapsW:3 waveOutGetErrorTextA:3 waveOutGetErrorTextW:3 waveOutGetID:2 waveOutGetNumDevs:0
        waveOutGetPitch:2 waveOutGetPlaybackRate:2 waveOutGetPosition:3 waveOutGetVolume:2 waveOutMessage:4 waveOutOpen:6 waveOutPause:1 waveOutPrepareHeader:3
        waveOutReset:1 waveOutRestart:1 waveOutSetPitch:2 waveOutSetPlaybackRate:2 waveOutSetVolume:2 waveOutUnprepareHeader:3 waveOutWrite:3";

    static void Main(string[] args)
    {
        bool wide = args[0] == "64";
        string number = wide ? "int64" : "int32";
        string[][] all = Names.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).Select(i => i.Split(':')).ToArray();
        Console.WriteLine(@".assembly extern mscorlib { .publickeytoken = (B7 7A 5C 56 19 34 E0 89) .ver 4:0:0:0 }
.assembly winmm { .ver 1:0:0:0 }
.module winmm.dll
.corflags 0x0000000" + (wide ? "0" : "2") + @"
.data VT = " + number + "[" + all.Length + @"]
.vtfixup [" + all.Length + "] " + number + @" fromunmanaged at VT
.class public abstract sealed auto ansi RenpyTools.Door extends [mscorlib]System.Object {");
        for (int i = 0; i < all.Length; i++) Console.WriteLine("  .field static assembly native int p" + i);
        // This runs before the first call gets through. The real functions come first, so the game has them whatever happens to our part.
        Console.WriteLine(@"  .method static pinvokeimpl(""kernel32.dll"" unicode winapi) native int LoadLibraryW(string) cil managed preservesig {}
  .method static pinvokeimpl(""kernel32.dll"" ansi winapi) native int GetProcAddress(native int, string) cil managed preservesig {}
  .method static specialname rtspecialname void .cctor() cil managed {
    .maxstack 6
    .locals init (native int real)
    .try {
      call string [mscorlib]System.Environment::get_SystemDirectory()
      ldstr ""\\winmm.dll""
      call string [mscorlib]System.String::Concat(string, string)
      call native int RenpyTools.Door::LoadLibraryW(string)
      stloc.0");
        for (int i = 0; i < all.Length; i++)
            Console.WriteLine(@"      ldloc.0
      ldstr """ + all[i][0] + @"""
      call native int RenpyTools.Door::GetProcAddress(native int, string)
      stsfld native int RenpyTools.Door::p" + i);
        Console.WriteLine(@"      call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::GetExecutingAssembly()
      callvirt instance string [mscorlib]System.Reflection.Assembly::get_Location()
      call string [mscorlib]System.IO.Path::GetDirectoryName(string)
      ldstr ""renpytools\\RenpyToolsStart.dll""
      call string [mscorlib]System.IO.Path::Combine(string, string)
      call class [mscorlib]System.Reflection.Assembly [mscorlib]System.Reflection.Assembly::LoadFrom(string)
      ldstr ""RenpyTools.Start""
      callvirt instance class [mscorlib]System.Type [mscorlib]System.Reflection.Assembly::GetType(string)
      ldstr ""Go""
      callvirt instance class [mscorlib]System.Reflection.MethodInfo [mscorlib]System.Type::GetMethod(string)
      ldnull
      ldnull
      callvirt instance object [mscorlib]System.Reflection.MethodBase::Invoke(object, object[])
      pop
      leave OUT
    } catch [mscorlib]System.Exception {
      pop
      leave OUT
    }
    OUT: ret
  }");
        for (int i = 0; i < all.Length; i++)
        {
            int count = int.Parse(all[i][1]);
            string takes = string.Join(", ", Enumerable.Repeat("native int", count));
            Console.WriteLine("  .method public static native int modopt([mscorlib]System.Runtime.CompilerServices.CallConvStdcall) " + all[i][0] + "(" + takes + ") cil managed {");
            Console.WriteLine("    .vtentry 1 : " + (i + 1) + "\n    .export [" + (i + 1) + "] as " + all[i][0] + "\n    .maxstack " + (count + 1));
            for (int j = 0; j < count; j++) Console.WriteLine("    ldarg " + j);
            Console.WriteLine("    ldsfld native int RenpyTools.Door::p" + i + "\n    calli unmanaged stdcall native int(" + takes + ")\n    ret\n  }");
        }
        Console.WriteLine("}");
    }
}
