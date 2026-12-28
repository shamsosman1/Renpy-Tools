# Live Voices: reads the dialogue of a Ren'Py game aloud while you play.
#
# Each line is spoken when it appears, in a voice that belongs to whoever is
# talking. The speech is made on the device by a small voice engine, which is
# unpacked the first time from live_voices.dat (phone) or live_voices_pc.dat
# (computer), next to this file. While a line is being read, the next few lines
# are prepared. On a computer all games share one unpacked engine, so after the
# first game this file is all that has to be copied. On a phone without that
# file, the Renpy Tools app makes the speech for all games.
#
# Works in Ren'Py 6.99 to 8, with Python 2 or 3.
#
# AUTO   move on by itself when the voice has finished
# VOICE  voices on or off
# MORE   change the voice of whoever is speaking

init 999 python in live_voices:

    import ctypes
    import io
    import json
    import os
    import platform
    import re
    import struct
    import sys
    import threading
    import time
    import traceback
    import unicodedata
    import zipfile
    import zlib
    try:
        import __builtin__ as builtins
    except ImportError:
        import builtins

    import store
    from store import config, persistent

    PACKS = ("live_voices.dat", "live_voices_pc.dat")
    VERSION = "1"
    native = builtins.str  # what Python itself wants for names, in 2 and 3
    TEXT = builtins.str if sys.version_info[0] > 2 else builtins.basestring
    AHEAD, AHEAD_SLOW = 3, 6  # lines to prepare; more if making them is slow
    KEEP = 8  # clips to hold for going back in the story
    STEPS = 5  # quality; below this the voices get noisy, above it nothing changes
    GAP = 0.3

    # The voices inside the pack, in order. The plain ones come first, then
    # blends of two: 14 women, then 14 men. After those come 8 women, 8 men, 10 more
    # women and 10 more men in their early twenties, mixed from the plain ones when
    # the engine starts: how much of which, then pitch and speed. The app reads this
    # table from here too. Phones remember the numbers, so new ones go to the end.
    YOUNGER = """
        F2 1 F1 .2 F5 -.2 / 1.0 1.02
        F1 1 F2 .4 F5 -.4 / 1.04 1.04
        F4 1 F2 .4 F5 -.4 / 1.03 1.02
        F3 .9 F2 .4 F5 -.3 / 1.05 1.04
        F1 .5 F2 .8 F5 -.3 / 1.02 1.04
        F3 .4 F2 .9 F5 -.3 / 1.0 1.06
        F4 .6 F2 .3 F1 .3 F5 -.2 / 1.04 1.02
        F5 .5 F2 .8 F3 -.3 / 1.04 1.04
        M4 1.2 M2 -.2 / 1.0 1.04
        M1 .5 M4 .8 M5 -.3 / 1.0 1.05
        M3 1 M1 .4 M2 -.4 / 1.05 1.02
        M1 1.2 M2 -.2 / 1.0 1.06
        M3 .7 M4 .6 M2 -.3 / 1.04 1.03
        M5 1 M1 .6 M2 -.6 / 1.06 1.08
        M3 .5 M1 .8 M2 -.3 / 1.0 1.02
        M4 .8 M3 .5 M5 -.3 / 1.06 1.04
        F5 1 M1 .5 M4 .4 M5 -.9 / 1.04 1.1
        F4 1 M4 .4 M5 -.4 / 1.0 1.1
        F4 1.3 F5 -.3 M1 .5 M2 -.5 / 1.02 0.98
        F4 .2 F5 .8 M4 .5 M5 -.5 / 1.04 1.1
        F4 1 M1 .2 M2 -.2 / 1.06 0.98
        F5 1 M1 .4 M5 -.4 / 1.06 1.06
        F1 .5 F2 .25 F4 1.15 F5 -.9 / 1.06 1.1
        F2 .4 F3 -.4 F4 .4 F5 .6 / 1.04 0.98
        F2 .3 F3 -.3 F4 1 / 1.06 1.06
        F1 .4 F3 .6 M1 .4 M2 -.4 / 1.02 0.98
        M1 .4 M3 1.15 M4 .25 M5 -.8 / 1.07 1.1
        F4 .5 F5 -.5 M2 .05 M3 .2 M4 .75 / 1.02 1.1
        F2 .2 F5 -.2 M1 .6 M3 .4 / 1.02 0.98
        F4 .4 F5 -.4 M1 .75 M2 -.5 M3 .75 / 1.0 1.06
        F2 .4 F5 -.4 M1 .4 M3 .6 / 1.04 0.98
        M2 .4 M3 .4 M4 1 M5 -.8 / 1.04 1.1
        F4 .4 F5 -.4 M2 -.4 M4 .4 M5 1 / 1.07 0.98
        M2 -.5 M4 1.1 M5 .4 / 1.07 1.06
        F2 .5 F5 -.5 M1 .5 M2 -.5 M4 .4 M5 .6 / 1.0 1.02
        F4 .2 F5 -.2 M1 1 M3 .2 M5 -.2 / 1.02 0.98
    """
    # (a woman, younger): the numbers of those voices
    GROUPS = {(True, False): range(0, 14), (False, False): range(14, 28),
              (True, True): builtins.list(range(28, 36)) + builtins.list(range(44, 54)),
              (False, True): builtins.list(range(36, 44)) + builtins.list(range(54, 64))}

    # Casting: (voice number, pitch, speed). Characters not listed here get a
    # free voice of their own.
    CASTS = {
        "WTS": {
            "narrator": (14, 1.0, 1.0),
            "gen": (15, 0.98, 1.0),
            "sna": (18, 0.98, 0.9),
            "her": (1, 1.0, 1.03),
            "cho": (3, 1.0, 1.06),
            "lun": (2, 1.02, 0.92),
            "ton": (4, 1.0, 1.05),
            "sus": (0, 1.0, 0.95),
            "ast": (13, 1.05, 1.06),
            "maf": (8, 0.92, 0.94),
            "fre": (16, 1.06, 1.06),
            "ger": (20, 1.02, 1.06),
        },
    }
    CASTS["SAGA"] = {
        "narrator": (38, 1.0, 0.97),  # his own thoughts
        "anon": (38, 1.0, 1.0),
        "tony": (17, 0.95, 1.0),
        "erik": (36, 1.0, 1.0),
        "kevin": (37, 1.0, 1.0),
        "debbie": (6, 0.97, 0.97),
        "diane": (7, 0.95, 0.97),
        "jenny": (30, 1.0, 1.0),
        "roxxy": (28, 1.0, 1.02),
        "maria": (0, 0.96, 0.98),
        "josie": (4, 1.0, 1.0),
        "kassy": (10, 1.0, 1.0),
        "tori": (8, 0.97, 1.0),
        "barb": (12, 0.95, 0.95),
        "tina": (9, 1.0, 1.03),
        "judith": (32, 1.0, 0.95),
        "viv": (11, 0.97, 0.97),
        "melody": (13, 1.0, 1.0),
        "lily": (2, 1.0, 1.0),
    }
    # The Headmaster: the men, and the women whose age in the game is not what
    # their title suggests. The others are guessed right.
    CASTS["HEAD"] = {
        "m": (15, 1.0, 1.0),
        "pm": (18, 0.98, 0.95),
        "cw": (17, 0.94, 0.93),
        "mr_c": (22, 1.0, 1.0),
        "gj": (38, 1.0, 1.0),
        "b": (23, 0.95, 0.97),
        "george": (20, 1.0, 1.0),
        "weatherman": (19, 1.0, 1.03),
        "radio_host": (37, 1.0, 1.0),
        "sp": (9, 0.96, 0.97),
        "academic": (2, 1.0, 1.0),
        "rt": (4, 1.0, 1.0),
        "patr": (0, 0.97, 0.97),
        "mc": (6, 1.0, 1.0),
        "cp": (29, 1.0, 1.0),
        "sn": (34, 1.0, 1.0),
        "nk": (35, 0.98, 1.0),
        "mrs_s": (31, 0.98, 0.98),
    }
    SAME_PERSON = {
        "SAGA": {"mono": "anon"},
        "HEAD": {"m_nvl": "m", "l_nvl": "lr", "pmc": "pm", "reilly1": "reilly", "nn": "nr"},
        "WTS": {"nar": "narrator", "centered": "narrator", "anon": "sna", "femv": "her"},
    }
    # Games whose narrator is the player's character, thinking. Both share one voice.
    THINKS = {"HEAD": "m"}

    # Everything that changes lives in S, so none of it ends up in saves.
    class Box(object):
        def __init__(self, **values):
            self.__dict__.update(values)

    S = Box(
        status="Starting", problem=None, engine=None, rate=44100, app=None, resolver=None,
        speaking=None, fresh=False, line=None, last=None,
        wanted=(), ready=builtins.dict(), order=builtins.list(),
        lock=threading.Condition(), took=None, load=None, strain=0.0, names=None, panel=False, clips=0, device="", slow=False,
    )

    ############################################################ small helpers

    def note(text):
        """Append to live_voices.log, next to this file."""
        try:
            if isinstance(text, builtins.bytes):
                text = text.decode("utf-8", "replace")
            with io.open(os.path.join(S.home, "live_voices.log"), "a", encoding="utf-8") as f:
                f.write(u"%s %s\n" % (time.strftime("%H:%M:%S"), text.rstrip()))
        except Exception:
            pass

    def safely(function, *args):
        """The mod must never stop the game: log problems and carry on."""
        try:
            return function(*args)
        except Exception:
            note(traceback.format_exc())

    FOLDERS = [i for i in builtins.list(config.searchpath) + [config.gamedir] if i and os.path.isdir(i)]

    def find_home():
        for folder in FOLDERS:
            if any(os.path.exists(os.path.join(folder, i)) for i in PACKS + ("zz_voices.rpy", "zz_voices.rpyc", "renpytools")):
                return folder
        return config.gamedir

    S.home = find_home()

    def game_key():
        name = u" ".join(u"%s" % (i,) for i in (config.name, config.save_directory, config.window_title))
        if re.search(r"\bWTS|Witch ?Trainer", name, re.I):
            return "WTS"
        if re.search(r"The ?Headmaster", name, re.I):
            return "HEAD"
        return "SAGA" if re.search(r"Summertime ?Saga", name, re.I) else None

    GAME = safely(game_key)

    if persistent.live_voices_on is None:
        persistent.live_voices_on = True
    if persistent.live_voices_narrator is None:
        persistent.live_voices_narrator = True
    if persistent.live_voices_cast is None:
        persistent.live_voices_cast = {}
    if persistent.live_voices_silent is None:
        persistent.live_voices_silent = {}
    if persistent.live_voices_guesses is None:
        # Guesses used to be stored like the player's own choices. Forget those,
        # so that everyone is cast again now that there are younger voices.
        persistent.live_voices_guesses = {}
        # Nobody was guessed who already had a voice in the cast.
        _cast = CASTS.get(GAME, ())
        if GAME == "HEAD":
            _cast = ("m", "pm", "cw", "mr_c", "gj", "b", "george", "weatherman", "radio_host", "sp") if persistent.live_voices_head else ()
        for _key, _value in builtins.list(persistent.live_voices_cast.items()):
            if _value[1] in (1.0, 0.95, 1.05) and _value[2] == 1.0 and _key not in _cast:
                del persistent.live_voices_cast[_key]

    ############################################################ voice engine

    def kind(name, *fields):
        return builtins.type(native(name), (ctypes.Structure,), {native("_fields_"): [(native(i), t) for i, t in fields]})

    def layout():
        """The parts of sherpa-onnx's C interface that are used here."""
        P, I, F = ctypes.c_char_p, ctypes.c_int32, ctypes.c_float

        def plain(name, spec):
            types = {"p": P, "i": I, "f": F}
            return kind(name, *[("f%d" % n, types[c]) for n, c in enumerate(spec)])

        model = kind(
            "Model",
            ("vits", plain("Vits", "ppppfffp")), ("num_threads", I), ("debug", I), ("provider", P),
            ("matcha", plain("Matcha", "pppppffp")), ("kokoro", plain("Kokoro", "ppppfppp")),
            ("kitten", plain("Kitten", "ppppfp")), ("zipvoice", plain("Zipvoice", "ppppppffff")),
            ("pocket", plain("Pocket", "pppppppi")), ("supertonic", plain("Supertonic", "ppppppp")),
        )
        setup = kind("Setup", ("model", model), ("rule_fsts", P), ("max_num_sentences", I), ("rule_fars", P), ("silence_scale", F))
        audio = kind("Audio", ("samples", ctypes.POINTER(F)), ("n", I), ("rate", I))
        request = kind(
            "Request", ("silence_scale", F), ("speed", F), ("voice", I), ("ref", ctypes.c_void_p), ("ref_len", I),
            ("ref_rate", I), ("ref_text", P), ("steps", I), ("extra", P), ("unused", ctypes.c_byte * 128),
        )
        return setup, audio, request

    MODEL_FILES = (
        "duration_predictor.onnx", "text_encoder.onnx", "vector_estimator.onnx", "vocoder.onnx",
        "tts.json", "unicode_indexer.bin", "voices.bin",
    )

    def device():
        """Which engine files this device needs, and what they are called."""
        machine = platform.machine().lower()
        wide = ctypes.sizeof(ctypes.c_void_p) == 8
        if renpy.windows:
            return "windows-x64" if wide else "windows-x86", ("onnxruntime.dll", "sherpa-onnx-c-api.dll")
        names = ("libonnxruntime.so", "libsherpa-onnx-c-api.so")
        if renpy.macintosh:
            raise Exception("There is no voice engine for Mac yet.")
        if not renpy.android and hasattr(ctypes.CDLL(None), native("_ZNSt13random_device9_M_getvalEv")):
            # The engine would mix its C++ library with the game's and crash.
            raise Exception("The voice engine does not work with the Linux version of this game.")
        if machine in ("x86_64", "amd64"):
            chip = "x86_64" if wide else "x86"
        elif wide:
            chip = "arm64"
        else:
            chip = "arm32"
        return ("android-" if renpy.android else "linux-") + chip, names

    def shared_folder():
        """Android only lets a game load engine files from its own storage. On
        a computer, one folder serves all games."""
        if renpy.android:
            return os.path.join(os.environ["ANDROID_PRIVATE"], "live_voices")
        if renpy.windows and os.environ.get("APPDATA"):
            base = os.path.join(os.environ["APPDATA"], "RenPy")
        else:
            base = os.path.expanduser("~/.renpy")
        return os.path.join(base, "live_voices")

    def find_pack(engine):
        """The pack that has this engine file."""
        found = [os.path.join(folder, i) for folder in FOLDERS + [shared_folder()] for i in PACKS if os.path.exists(os.path.join(folder, i))]
        for path in found:
            with zipfile.ZipFile(path) as z:
                if engine in z.namelist():
                    return path
        wanted = PACKS[0] if renpy.android else PACKS[1]
        if found:
            raise Exception("%s has no engine for this device (%s). Use %s." % (os.path.basename(found[0]), S.device, wanted))
        raise Exception("%s is missing. Put it next to zz_voices.rpy." % wanted)

    def unpack():
        """Copy the engine for this device out of the pack, once."""
        S.device, names = device()
        target = shared_folder() if renpy.android else os.path.join(shared_folder(), S.device)
        mark = os.path.join(target, "ready-" + VERSION)
        if not os.path.exists(mark):
            files = [(S.device + "/" + i, i) for i in names] + [("model/" + i, i) for i in MODEL_FILES]
            pack = find_pack(files[0][0])
            if not os.path.isdir(target):
                os.makedirs(target)
            with zipfile.ZipFile(pack) as z:
                for n, (source, name) in enumerate(files):
                    S.status = "Unpacking %d%%" % (100 * n // len(files))
                    with z.open(source) as a, open(os.path.join(target, name), "wb") as b:
                        while True:
                            block = a.read(1 << 20)
                            if not block:
                                break
                            b.write(block)
            with open(mark, "w") as f:
                f.write(native(VERSION))
        return target, names

    def fast_cores():
        """Phones mix fast and slow cores. Work shared between both runs at the
        speed of the slow ones, so find out which are fast."""
        speeds = {}
        for n in range(processors()):
            try:
                with open("/sys/devices/system/cpu/cpu%d/cpufreq/cpuinfo_max_freq" % n) as f:
                    speeds[n] = int(f.read())
            except Exception:
                return []
        slowest = min(speeds.values())
        return sorted(n for n in speeds if speeds[n] > slowest * 1.05)

    def processors():
        try:
            return os.sysconf(native("SC_NPROCESSORS_CONF"))
        except Exception:
            return int(os.environ.get("NUMBER_OF_PROCESSORS") or 2)

    def stay_on(cores):
        """Keep this thread, and those it starts from now on, on some cores."""
        mask = (ctypes.c_ulong * 16)()
        bits = 8 * ctypes.sizeof(ctypes.c_ulong)
        for n in cores or range(processors()):
            mask[n // bits] |= 1 << (n % bits)
        ctypes.CDLL(None).sched_setaffinity(0, ctypes.sizeof(mask), ctypes.byref(mask))

    def mixes():
        """The table of younger voices: ([(plain voice, how much), ...], pitch, speed)."""
        for row in YOUNGER.split("\n"):
            if "/" in row:
                parts, tone = [i.split() for i in row.split("/")]
                names = [(14 if i[0] == "M" else 0) + int(i[1]) - 1 for i in parts[::2]]
                yield builtins.list(zip(names, [float(i) for i in parts[1::2]])), float(tone[0]), float(tone[1])

    TONES = [i[1:] for i in mixes()]

    def as_mixed(key):
        """What to ask of the engine: the younger voices have a pitch and speed of their own."""
        voice, pitch, speed, text = key
        if voice < 28:
            return key
        return voice, pitch * TONES[voice - 28][0], speed * TONES[voice - 28][1], text

    def all_voices():
        """The voices of the pack with the younger ones added, made once."""
        path = os.path.join(S.folder, "voices-%08x.bin" % (zlib.crc32(YOUNGER.encode("utf-8")) & 0xffffffff))
        if not os.path.exists(path):
            with open(os.path.join(S.folder, "voices.bin"), "rb") as f:
                data = f.read()
            count, a, b, same, c, d = struct.unpack("<6q", data[:48])
            total, at = count + len(TONES), 48
            out = [struct.pack("<6q", total, a, b, total, c, d)]
            # Two tables: how each voice sounds, and its timing.
            for size in (a * b, c * d):
                numbers = "<%df" % size
                block = data[at:at + 4 * size * count]
                at += len(block)
                out.append(block)
                for mix, pitch, speed in mixes():
                    columns = [[much * i for i in struct.unpack(numbers, block[4 * size * n:4 * size * (n + 1)])] for n, much in mix]
                    out.append(struct.pack(numbers, *[sum(i) for i in zip(*columns)]))
            with open(path + ".part", "wb") as f:
                f.write(b"".join(out))
            safely(os.rename, path + ".part", path)  # another game may have been quicker
        return path

    def new_engine(threads, models, settings=""):
        """Loads the model. Returns None if that did not work."""
        setup = S.Setup()
        setup.model.num_threads = threads
        setup.model.provider = b"cpu"
        if settings:
            path = os.path.join(S.folder, "engine-%d.txt" % (zlib.crc32(settings.encode("utf-8")) & 0xffffffff))
            with open(path, "wb") as f:
                f.write(settings.encode("utf-8"))
            setup.model.provider = b"cpu:" + path.encode("utf-8")
        setup.max_num_sentences = 1
        setup.silence_scale = 1.0
        for n, name in enumerate(builtins.list(models) + builtins.list(MODEL_FILES[4:])):
            path = all_voices() if name == "voices.bin" else os.path.join(S.folder, name)
            setattr(setup.model.supertonic, "f%d" % n, path.encode("utf-8"))
        return S.create(ctypes.byref(setup))

    # Without this, the engine keeps memory that it no longer needs.
    LEAN = "EnableCpuMemArena=0\n"

    def prepare():
        """Windows only, and once. The engine rearranges the model for the
        processor when it loads it, which takes 300 MB of the game's memory. Here
        it writes the result to storage instead. From there, Windows reads the
        parts it needs, and can forget them again when the memory is needed."""
        mark = os.path.join(S.folder, "prepared-1")
        # A 32-bit game has too few addresses to see that much storage at once.
        if S.device != "windows-x64" or os.path.exists(mark):
            return
        system, free, part = ctypes.windll.kernel32, ctypes.c_ulonglong(), os.path.join(S.folder, "part")
        system.GetDiskFreeSpaceExW(u"%s" % S.folder, ctypes.byref(free), None, None)
        if free.value < 700 << 20:
            return note("not enough free storage to prepare the voices")
        if not os.path.isdir(part):
            os.makedirs(part)
        elif time.time() - os.path.getmtime(part) < 120:
            return  # another game is doing it
        session, small, names = "SessionConfig.session.", MODEL_FILES[0], MODEL_FILES[:4]
        for n, name in enumerate(names):
            S.status = "Preparing %d/4" % (n + 1)
            # The engine only loads four models at a time, and each writes over
            # the one before. So the one to prepare goes last.
            engine = new_engine(2, (small, small, small, name), LEAN
                + session + "optimized_model_filepath=" + os.path.join(part, name) + "\n"
                + session + "optimized_model_external_initializers_file_name=" + name + ".data\n"
                + session + "optimized_model_external_initializers_min_size_in_bytes=1024\n"
                + session + "save_external_prepacked_constant_initializers=1\n")
            if not engine:
                return note("the voices could not be prepared")
            S.destroy(engine)
        for name in names:
            for i in (name + ".data", name):
                # Replaces the plain model. Games with an older version of this file can use both.
                if not system.MoveFileExW(u"%s" % os.path.join(part, i), u"%s" % os.path.join(S.folder, i), 1):
                    return note("the prepared voices could not be put in place")
        os.rmdir(part)
        with open(mark, "w") as f:
            f.write(native("1"))

    def load_model(threads, cores):
        if S.engine:
            S.destroy(S.engine)
            S.engine = None
        if renpy.android:
            safely(stay_on, cores)
        # Without "spinning", a thread that waits leaves its core to the game.
        engine = new_engine(threads, MODEL_FILES[:4], LEAN + "SessionConfig.session.intra_op.allow_spinning=0\n" if S.device == "windows-x64" else "")
        if not engine:
            raise Exception("The voice engine did not start.")
        S.engine = engine
        make((0, 1.0, 1.0, u"Hello."))

    def speed_test():
        """How long one second of speech takes to make."""
        begun = time.time()
        wave = make((0, 1.0, 1.0, u"This is a short test, to see how fast the voices are."))
        return (time.time() - begun) / max(0.5, len(wave) / 2.0 / S.rate)

    def tune():
        """Once per phone: try a few ways to share the work, keep the best."""
        path = os.path.join(S.folder, "tuned.json")
        try:
            with open(path) as f:
                best = json.load(f)
            load_model(best["threads"], best["cores"])
            S.slow = best["cost"] > 0.6
            return best
        except (IOError, OSError, ValueError, KeyError):
            pass
        fast, everything = fast_cores(), processors()
        ways = [(min(4, len(fast)), fast), (2, fast)] if len(fast) > 2 else [(2, fast)] if len(fast) == 2 else []
        ways += [(min(4, max(1, everything // 2)), [])]
        results = []
        for n, (threads, cores) in enumerate(ways):
            S.status = "Tuning %d/%d" % (n + 1, len(ways))
            load_model(threads, cores)
            results.append((min(speed_test(), speed_test()), threads, cores))
            note("speed test: %d threads on cores %s: %.2f" % (threads, cores or "any", results[-1][0]))
        quickest = min(i[0] for i in results)
        # Fewer threads leave more of the phone to the game.
        cost, threads, cores = min((i for i in results if i[0] <= quickest * 1.15), key=lambda i: i[1])
        S.slow = cost > 0.6
        best = dict(threads=threads, cores=cores, cost=round(cost, 2))
        if ways[-1] != (threads, cores):
            load_model(threads, cores)
        with open(path, "w") as f:
            f.write(native(json.dumps(best)))
        return best

    ############################################################ the Renpy Tools app

    def find_app():
        """Before the thread starts, because only the main one finds the game's
        own classes."""
        from jnius import autoclass
        autoclass("android.os.Bundle")
        S.resolver = autoclass("org.renpy.android.PythonSDLActivity").mActivity.getContentResolver()
        S.uri = autoclass("android.net.Uri").parse("content://io.github.shamsosman1.renpytools.voices/say")

    def start_app():
        """Waits until the app is ready to speak."""
        while True:
            # "Unstable" keeps Android from closing the game when it closes the app.
            try:
                app = S.resolver.acquireUnstableContentProviderClient(S.uri)
            except Exception:
                app = None
            if app is not None:
                break
            # Android forgets which games may reach the app after a restart of
            # the phone. The app sets that right when it is opened.
            S.status = "open Renpy Tools"
            time.sleep(3)
        while True:
            answer = app.call("state", None, None)
            if answer.getString("problem"):
                raise Exception(answer.getString("problem"))
            if answer.getBoolean("ready"):
                break
            S.status = "Loading"
            time.sleep(0.3)
        S.app = app

    def ask_app(key):
        voice, pitch, speed, text = as_mixed(key)
        uri = S.uri.buildUpon()
        for name, value in (("voice", voice), ("pitch", pitch), ("speed", speed), ("quality", STEPS), ("text", text)):
            uri.appendQueryParameter(name, u"%s" % (value,))
        try:
            answer = S.app.openFile(uri.build(), "r")
        except Exception:
            # Android closed it to free memory, for example while the game was
            # in the background.
            start_app()
            S.status = "Ready"
            answer = S.app.openFile(uri.build(), "r")
        # Reading lets the game go on, which a call into Java might not.
        with os.fdopen(answer.detachFd(), "rb") as f:
            return f.read()

    def start_engine():
        if S.resolver:
            begun = time.time()
            start_app()
            S.engine, S.load = True, time.time() - begun
            note("ready through Renpy Tools, Ren'Py %s, in %.1f s" % (".".join(str(i) for i in renpy.version_tuple[:3]), S.load))
            return
        S.folder, names = unpack()

        # If the engine ever brings the game down while starting, this file is
        # left behind. After two of those in a row, skip the engine once.
        trap = os.path.join(S.folder if renpy.android else config.savedir or S.folder, "live_voices.starting")
        tries = os.path.getsize(trap) if os.path.exists(trap) else 0
        if tries >= 2:
            os.remove(trap)
            raise Exception("The voice engine stopped the game twice, so it was skipped. Restart the game to try again.")
        with open(trap, "a") as f:
            f.write(native("x"))

        S.status = "Loading"
        begun = time.time()
        for name in names:
            path = os.path.join(S.folder, name)
            if sys.version_info[0] == 2 and not renpy.windows:
                path = path.encode("utf-8")
            library = ctypes.CDLL(path, mode=ctypes.RTLD_GLOBAL)

        S.Setup, Audio, S.Request = layout()
        pointer, number = ctypes.c_void_p, ctypes.c_int32

        def link(name, returns, *takes):
            f = getattr(library, native("SherpaOnnx" + name))
            f.restype, f.argtypes = returns, builtins.list(takes)
            return f

        S.create = link("CreateOfflineTts", pointer, ctypes.POINTER(S.Setup))
        S.destroy = link("DestroyOfflineTts", None, pointer)
        S.generate = link("OfflineTtsGenerateWithConfig", ctypes.POINTER(Audio), pointer, ctypes.c_char_p, ctypes.POINTER(S.Request), pointer, pointer)
        S.discard = link("DestroyOfflineTtsGeneratedAudio", None, ctypes.POINTER(Audio))
        S.wave_size = link("WaveFileSize", ctypes.c_int64, number)
        S.wave_write = link("WriteWaveToBuffer", None, pointer, number, number, pointer)

        if renpy.android:
            way = tune()
        else:
            safely(prepare)
            S.status = "Loading"
            way = dict(threads=max(1, min(4, processors() // 2)), cores=[])
            load_model(way["threads"], [])
        os.remove(trap)
        S.load = time.time() - begun
        note("ready on %s, Ren'Py %s, %d threads on cores %s, loaded in %.1f s" % (
            S.device, ".".join(str(i) for i in renpy.version_tuple[:3]), way["threads"], way["cores"] or "any", S.load))

    def make(key):
        """Speak one piece of text. Returns the bytes of a WAV file."""
        if S.app:
            return ask_app(key)
        voice, pitch, speed, text = as_mixed(key)
        request = S.Request()
        request.silence_scale = 1.0
        request.voice = voice
        request.speed = speed / pitch
        request.steps = STEPS
        request.extra = b'{"lang":"en"}'
        audio = S.generate(S.engine, text.encode("utf-8"), ctypes.byref(request), None, None)
        if not audio:
            return b""
        try:
            samples, n, rate = audio.contents.samples, audio.contents.n, audio.contents.rate

            # Every clip comes with about half a second of silence on each side.
            hop = rate // 200
            first, last = 0, n - 1
            while first < n and abs(samples[first]) < 0.008:
                first += hop
            while last > first and abs(samples[last]) < 0.008:
                last -= hop
            first = max(0, first - rate // 25)
            length = min(n, last + rate // 6) - first
            if length <= 0:
                return b""

            # Playing at a different rate shifts the pitch.
            wave = ctypes.create_string_buffer(S.wave_size(length))
            start = ctypes.cast(ctypes.addressof(samples.contents) + 4 * first, ctypes.c_void_p)
            S.wave_write(start, length, int(rate * pitch), wave)
            return wave.raw
        finally:
            S.discard(audio)

    def keep_up(work_time, speech):
        """How long speech takes to make, compared to how long it lasts. When
        that is slow, more of the story is prepared ahead."""
        if speech > 1:
            S.strain = 0.7 * S.strain + 0.3 * work_time / speech
        if S.strain > 0.6 and not S.slow:
            S.slow = True
            note("this device is busy: %.1f s of work for a second of speech" % S.strain)

    def in_time(line):
        """Whether the rest of a line will be ready before it is needed. If not,
        starting now would leave gaps in the middle."""
        done = sum(len(i[3]) for i in line.keys if i in S.ready)
        return (sum(len(i[3]) for i in line.keys) - done) * S.strain <= done

    def work():
        """Runs in the background: starts the engine, then makes whatever is
        wanted, most urgent first."""
        try:
            start_engine()
            S.status = "Ready"
        except Exception as e:
            S.status, S.problem, S.engine = "Off", u"%s" % e, None
            note(traceback.format_exc())
            return

        while True:
            with S.lock:
                key = next((i for i in S.wanted if i not in S.ready), None)
                if key is None:
                    S.lock.wait(1.0)
                    continue
            begun = time.time()
            try:
                wave = make(key)
            except Exception:
                note(traceback.format_exc())
                wave = b""
            seconds = max(0.1, len(wave) / 2.0 / S.rate)
            S.took = (time.time() - begun, seconds)
            keep_up(*S.took)
            with S.lock:
                S.ready[key] = wave
                S.order.append(key)
                for old in builtins.list(S.order[:-KEEP]):
                    if old not in S.wanted:
                        S.order.remove(old)
                        S.ready.pop(old, None)

    ############################################################ text to speech text

    SOUNDS = (
        (r"sigh|groan", "<sigh>"),
        (r"laugh|giggl|chuckl|snicker|haha", "<laugh>"),
        (r"yawn|gasp|pant|breath|inhale|exhale|huff", "<breath>"),
    )

    def sound(match):
        """*sighs* becomes a sigh; other effects such as *knock* are left out.
        An *emphasised* word inside a sentence is kept."""
        inner = match.group(1)
        for words, tag in SOUNDS:
            if re.search(words, inner, re.I):
                return " " + tag + " "
        before, after = match.string[:match.start()], match.string[match.end():]
        if re.search(r"(?u)[\w,]\s$", before) and re.match(r"(?u)\s\w|[,.!?]", after):
            return inner
        return " "

    def speakable(what):
        """Turn a line as shown on screen into something to read aloud."""
        if "{fast}" in what:
            what = what.rsplit("{fast}", 1)[1]
        t = re.sub(r"\{(rt|alt)\}.*?\{/\1\}", "", what)
        t = re.sub(r"(?u)\{(w|p|nw|fast|vspace|space)\b[^}]*\}", " ", t)
        t = re.sub(r"\{[^{}]*\}", "", t).replace("{{", "{").replace("[[", "[")
        t = re.sub(r"\*([^*]+)\*", sound, t)
        t = t.replace(u"\u2019", "'").replace(u"\u2026", "...")
        t = re.sub(u"[\u2013\u2014]|--+", ", ", t)
        t = re.sub(r"(?u)\b(\w{1,2})[,-]\s?(?=\1)", r"\1, ", t, flags=re.I)
        t = re.sub(u"[()\\[\\]{}\"\u201c\u201d\u00ab\u00bb*_~^=|\\\\]", " ", t)
        t = re.sub(r"(?u)^[\s>.,\-!?]+", "", t)
        t = re.sub(r"\.{2,}", "... ", t)
        t = re.sub(r"([!?])[!?]+", lambda m: "?!" if "?" in m.group(0) and "!" in m.group(0) else m.group(1), t)
        t = re.sub(r"(?u)([^\W\d_])\1{3,}", r"\1\1\1", t)
        # Shouted words would be spelled out letter by letter.
        shouted = r"(?u)\b[A-Z]{2,}\b" if re.search(r"(?u)\b[A-Z]{4,}\b", t) else r"(?u)\b(?:YES|NO|OH|AH|NOW|NOT|YOU|THE|AND|OUT|WHY|HOW|WHO|GET|ARE|WAS|CAN|MY|ME|IT|IS|DO|GO|SO)\b"
        t = re.sub(shouted, lambda m: m.group(0).lower(), t)
        t = re.sub(u"(?u)[^\\w\\s.,!?;:'%$&+/<>-]", " ", t)
        t = re.sub(r"(?u)\s+([.,!?])", r"\1", re.sub(r"(?u)\s+", " ", t)).strip(" ,-")
        return t if re.search(r"(?u)[^\W_]", re.sub(r"(?u)<\w+>", "", t)) or "<" in t else ""

    def pieces(text):
        """Split long lines at sentence ends, so the first part starts soon."""
        rv, part = [], ""
        first, others = 60, 160
        for sentence in re.split(r"(?u)(?<=[.!?])\s+", text):
            if part and len(part) + len(sentence) > (others if rv else first):
                rv.append(part)
                part = sentence
            else:
                part = (part + " " + sentence).strip()
        return tuple(rv + [part]) if part else tuple(rv)

    ############################################################ who is speaking

    def namespaces():
        """Characters are kept in `character`, in newer games, or in the store."""
        both = [renpy.python.store_dicts.get("store.character"), vars(store)]
        return [i for i in both if i]

    def variable_of(char):
        """The script's own short name for a character, such as "her"."""
        if char is None:
            return None
        if S.names is None or id(char) not in S.names:
            S.names = {}
            for space in reversed(namespaces()):
                for k, v in sorted(space.items(), key=lambda i: (-len(i[0]), i[0]), reverse=True):
                    if isinstance(v, renpy.character.ADVCharacter):
                        S.names[id(v)] = k
        return S.names.get(id(char))

    def character(written):
        """What the script has in front of a line, looked up."""
        for space in namespaces():
            if written in space:
                return space[written]

    def name_of(char, written):
        """The name that will be shown for a character."""
        name = getattr(char, "name", None) if char is not None else (written or "").strip("\"'")
        if name and getattr(char, "dynamic", False):
            name = name() if callable(name) else renpy.python.py_eval(name)
        if name is None or isinstance(name, renpy.display.core.Displayable):
            return ""
        return renpy.substitutions.substitute(u"%s" % (name,))[0]

    def plain(who):
        if who is None or isinstance(who, renpy.display.core.Displayable):
            return ""
        return re.sub(r"\{[^{}]*\}", "", u"%s" % (who,)).strip()

    def speaker(char, who, written=None):
        """A lasting key for the person speaking. `written` is what the script
        itself has in front of the line, if known."""
        name = plain(who)
        if written == "extend" and S.last:
            return S.last.who
        key = written if written and re.match(r"(?u)\w+$", written) else variable_of(char)
        if not name and (key is None or key not in CASTS.get(GAME, ())):
            key = "narrator"
        elif key is None or key in ("adv", "name_only"):
            key = "name:" + name
        return SAME_PERSON.get(GAME, {}).get(key, key)

    FEMALE = r"(?u)\b(woman|girl|lady|queen|princess|mother|mom|mum|sister|aunt|grandma|mrs|miss|ms|madam|witch|wife|waitress|headmistress|mistress|she)\b"
    MALE = r"(?u)\b(man|boy|guy|king|prince|father|dad|brother|uncle|grandpa|mr|sir|husband|waiter|wizard|headmaster|master|lord|he)\b"

    # Everyone else is taken to be in their twenties.
    OLDER = r"(?u)\b(mr|mrs|miss|ms|sir|madam|prof|professor|dr|doctor|mother|mom|mum|father|dad|aunt|uncle|grandma|grandpa|king|queen|lord|old|judge|principal|headmaster|headmistress|master|mistress|captain|chief|officer|nurse|teacher|coach|priest|mayor|boss|landlord|landlady)\b"

    HER_NAMES = """abby ada adele agnes alexa alexis alice alicia alison amanda amber amelia amy andrea angel angela anita ann
        anna anne annie april aria ariel ashley astrid audrey ava barbara beatrice becky bella beth betty bianca bonnie brenda
        bridget brooke camille carla carmen carol caroline carrie cassandra cassie catherine charlotte chloe christina cindy claire
        clara claudia crystal daisy dana daphne dawn debbie deborah diana diane donna dora doris dorothy edith eileen elaine
        eleanor elena elizabeth ella ellen ellie elsa emily emma erica erin esther eva eve evelyn faith fiona florence frances
        gabrielle gina ginny gloria grace gwen hannah harriet hazel heather heidi helen hermione holly hope ida ingrid irene iris
        isabel isabelle ivy jackie jade jane janet janice jasmine jean jenna jennifer jenny jess jessica jill joan joanna jocelyn josie kassy barb becca tori viv yumi jezzi nadya katya priya indira mimi missy svetlana odette camila
        consuela connie titomi hana annika bella freya nami sakura yuki mei ling farah zoey ariane willow
        josephine joy joyce judith judy julia julie juliet june karen kate katherine kathy katie kayla kelly kim kimberly kristen
        lara laura lauren leah lena lily linda lisa liz lola lori louise lucy luna lydia lynn mabel madison maggie margaret maria
        marie marilyn marina martha mary maya megan melanie melissa mia michelle mildred minerva miranda molly monica nadia nancy
        naomi natalie natasha nicole nina nora norma olivia paige pamela pansy patricia paula peggy penny phoebe rachel rebecca rose
        rosie roxanne roxxy ruby ruth sally samantha sandra sara sarah scarlett selena sharon sheila shirley sophia sophie stacy
        stella stephanie sue susan suzy sylvia sylvie tammy tara teresa tiffany tina tracy valerie vanessa vera veronica vicky
        victoria violet virginia vivian wanda wendy yvonne zoe""".split()
    HIS_NAMES = """aaron adam al alan albert albus alex alexander alfred andrew andy anthony arthur austin barry ben benjamin bill
        billy bob bobby brad brandon brian bruce bryan caleb carl charles charlie chris christian christopher clark cole colin connor
        craig curtis dale dan daniel danny dave david dean dennis derek dexter dick don donald doug douglas draco drew duncan dylan
        earl ed eddie edgar edward elliot eric erik ernest ethan eugene evan felix francis frank fred frederick gabriel gary gavin
        george gerald gordon graham grant greg gregory gus guy hank harold harry harvey henry herbert herman howard hugh hugo ian
        igor isaac ivan jack jacob jake james jamie jason jay jeff jeffrey jeremy jerry jesse jim jimmy joe joel john johnny jon
        jonathan jordan joseph josh joshua julian justin karl keith ken kenneth kevin kurt kyle lance larry lawrence lee leo leon
        leonard leroy lewis liam logan louis lucas luke malcolm marcus mark martin marvin matt matthew max michael mick mike
        dimitri sergei pietro ricky glenn yoshi kenji hiroshi ivan boris miles mitch morgan nathan neil neville ned nick nicholas nigel noah norman oliver oscar otto owen patrick paul percy pete
        peter phil philip ralph randy ray raymond remus rex richard rick rob robert robin rodney roger roland ron ronald ross roy
        rubeus russell ryan sam samuel scott sean sebastian seth severus simon sirius stan stanley stephen steve steven stuart ted
        terry theodore thomas tim timothy toby todd tom tommy tony travis trevor tyler vernon victor vincent vladimir wade walter
        warren wayne will william xavier zach""".split()

    def sounds_female(name, key):
        """Guess from the name shown, then the script's own name for them, then
        from how the script talks about them."""
        if GAME == "SAGA":
            # Summertime Saga itself knows this for most of its women.
            import saga
            if getattr(getattr(saga.cast, key, None), "womb", None) is not None:
                return True
        if re.search(FEMALE, name, re.I):
            return True
        if re.search(MALE, name, re.I):
            return False
        bare = unicodedata.normalize("NFD", (name + u" " + key).lower().replace("_", " "))
        words = re.findall(r"(?u)[^\W\d_]+", u"".join(i for i in bare if not unicodedata.combining(i)))
        for word in words:
            if word in HER_NAMES or word in HIS_NAMES:
                return word in HER_NAMES
        she = he = 0
        # A name the player types in is not in the script, or means something else there.
        typed = "[" in u"%s" % (getattr(character(key), "name", None),)
        if len(name) > 2 and not typed:
            near = re.compile(r"(?u)\b%s\b" % re.escape(name), re.I)
            for node in builtins.list(renpy.game.script.namemap.values()):
                what = getattr(node, "what", None)
                if isinstance(what, TEXT) and near.search(what):
                    she += len(re.findall(r"(?u)\b(she|her|hers|herself)\b", what, re.I))
                    he += len(re.findall(r"(?u)\b(he|him|his|himself)\b", what, re.I))
        if she + he >= 5:
            return she > he
        return bool(words) and bool(re.search(r"(a|ie|ine|elle|ette|lyn|een|eth|ys)$", words[0]))

    def owner(who):
        """Whose voice this is."""
        return THINKS.get(GAME, who) if who == "narrator" else who

    def voice_of(who, name):
        """(voice, pitch, speed), chosen once per character and then kept."""
        who = owner(who)
        chosen = persistent.live_voices_cast.get(who) or CASTS.get(GAME, {}).get(who)
        if chosen:
            return tuple(chosen)
        if who == "narrator":
            return (14, 1.0, 1.0)
        if who not in persistent.live_voices_guesses:
            taken = [14]
            for cast in (CASTS.get(GAME, {}), persistent.live_voices_cast, persistent.live_voices_guesses):
                taken += [i[0] for i in cast.values()]
            older = bool(re.search(OLDER, name, re.I))
            voice = min(GROUPS[sounds_female(name, who), not older], key=lambda i: (taken.count(i), i))
            persistent.live_voices_guesses[who] = (voice, (1.0, 0.96, 1.03)[min(2, taken.count(voice))], 1.0)
        return tuple(persistent.live_voices_guesses[who])

    def group_of(voice):
        """Whether this is a woman, whether they are younger, and the voices like it."""
        for (woman, younger), voices in GROUPS.items():
            if voice in voices:
                return woman, younger, builtins.list(voices)

    def keys_for(who, name, what):
        if who in persistent.live_voices_silent or who == "narrator" and not persistent.live_voices_narrator:
            return ()
        voice = voice_of(who, name)
        return tuple(voice + (i,) for i in pieces(speakable(what)))

    ############################################################ following the story

    def line_shown(who, what, lasts):
        name = plain(who)
        node = renpy.game.script.namemap.get(renpy.game.context().current)
        key = speaker(S.speaking, name, getattr(node, "who", None))
        S.line = Box(
            who=key, name=name or "Narrator", what=what, keys=keys_for(key, name, what),
            next=0, started=False, lasts=lasts, seen=0, since=time.time(), wait=None,
        )
        S.last = S.line
        sit_above(S.speaking)

    def sit_above(char):
        """While text is still appearing, the dialogue box takes every tap that
        reaches it. Sit on the same layer, above it, so the buttons go first."""
        find = renpy.display.screen.get_screen_variant
        box = find(getattr(char, "screen", None) or "say") or find("say")
        buttons = find("live_voices")
        if box and box.layer != buttons.layer:
            renpy.hide_screen("live_voices", layer=buttons.layer)
            buttons.layer = box.layer

    def node_of(node):
        """Some versions keep only the name of the next statement."""
        return renpy.game.script.namemap.get(node) if isinstance(node, (builtins.tuple, TEXT)) else node

    def upcoming(steps=80):
        """The next lines of the story, as far as they are certain."""
        limit = AHEAD_SLOW if S.slow else AHEAD
        found = []
        who = (S.last.who, S.last.name) if S.last else ("narrator", "")
        context = renpy.game.context()
        node = renpy.game.script.namemap.get(context.current)
        node = node_of(getattr(node, "next", None))
        stack = builtins.list(context.return_stack)
        while node is not None and len(found) < limit and steps:
            steps -= 1
            sort = type(node).__name__
            if sort == "Translate":
                node = node_of(renpy.game.script.translator.lookup_translate(node.identifier))
                continue
            if sort in ("Say", "TranslateSay"):
                char = character(node.who) if node.who else None
                name = name_of(char, node.who)
                if node.who != "extend":
                    who = speaker(char, name, node.who), plain(name)
                found.extend(keys_for(who[0], who[1], renpy.substitutions.substitute(node.what)[0]))
            elif sort in ("Jump", "Call"):
                if node.expression:
                    break
                if sort == "Call":
                    stack.append(getattr(node.next, "name", node.next))
                node = node_of(renpy.game.script.lookup(getattr(node, "target", None) or node.label))
                continue
            elif sort == "Return":
                node = node_of(stack.pop()) if stack and not node.expression else None
                continue
            elif sort in ("If", "While", "Menu"):
                break
            node = node_of(node.next)
        return tuple(found)

    def want(*groups):
        with S.lock:
            S.wanted = tuple(i for g in groups for i in g)
            S.lock.notify()

    def active():
        line = S.line
        return line if S.engine and persistent.live_voices_on and line and line.keys else None

    def before_interaction():
        """The same line may take several taps, for example at a {w} pause.
        Do not let Ren'Py stop the voice in between."""
        line = S.line
        if line and line.started and line.seen:
            store._voice.sustain = True

    def own_recording():
        """True if the game itself has a voice file for this line."""
        if hasattr(store._voice, "playing_info"):
            return store._voice.playing_info is not None
        playing = renpy.music.get_playing("voice")
        return bool(playing) and u"live_voices" not in u"%s" % (playing,)

    def on_interaction():
        line = S.line
        voiced = False
        if line:
            line.seen += 1
            if line.seen > 1 and not line.lasts:
                line = S.line = None
        if line and line.seen == 1 and own_recording():
            line = S.line = None
        if line and persistent.live_voices_on and not config.skipping:
            ahead = safely(upcoming) or ()
            want(line.keys, ahead)
            voiced = bool(active())
            pump()
        elif not line:
            want(safely(upcoming) or () if persistent.live_voices_on and not config.skipping else ())
        config.afm_characters, config.afm_bonus = (100000, 0) if voiced else READING_PACE

    def playable(wave):
        if hasattr(renpy.audio.audio, "AudioData"):
            return renpy.audio.audio.AudioData(wave, "live_voices.wav")
        # Ren'Py 6 can only play files, so use a few in turn.
        folder = os.path.join(config.savedir, "live_voices")
        if folder not in config.searchpath:
            if not os.path.isdir(folder):
                os.makedirs(folder)
            config.searchpath.append(folder)
        S.clips = (S.clips + 1) % 12
        name = "live_voices_%d.wav" % S.clips
        with open(os.path.join(folder, name), "wb") as f:
            f.write(wave)
        return name

    def pump():
        """Play the parts of the current line that are ready."""
        line = active()
        if not line or not line.seen or config.skipping or getattr(renpy.context(), "_menu", False):
            return
        if not line.started and not in_time(line):
            return
        while line.next < len(line.keys) and line.keys[line.next] in S.ready:
            wave = S.ready[line.keys[line.next]]
            line.next += 1
            if not wave:
                continue
            clip = playable(wave)
            if line.started:
                renpy.sound.queue(clip, channel="voice")
            else:
                line.started, line.wait = True, time.time() - line.since
                renpy.sound.play(clip, channel="voice")
                store._voice.last_playing = renpy.time.time()

    def still_coming():
        line = active()
        return bool(line and line.next < len(line.keys))

    ############################################################ connections to Ren'Py

    READING_PACE = (config.afm_characters, config.afm_bonus)

    def remember_speaker(call):
        def run(self, *args, **kwargs):
            # A character called with extra arguments calls a copy of itself;
            # keep the original.
            outer, was_fresh = S.speaking, S.fresh
            if not S.fresh:
                S.speaking, S.fresh = self, True
            try:
                return call(self, *args, **kwargs)
            finally:
                S.speaking, S.fresh = outer, was_fresh
        return run

    def announce(display):
        def run(who, what, show_function, interact=True, *args, **kwargs):
            S.fresh = False
            safely(line_shown, who, what, interact)
            try:
                return display(who, what, show_function, interact, *args, **kwargs)
            finally:
                if interact:
                    S.line = None
        return run

    def short_fade(callback):
        """Some games fade all audio slowly. That suits music, but would make
        each line of speech start late."""
        if not hasattr(config, "fadeout_audio"):
            return lambda: (safely(before_interaction), callback())

        def run():
            usual = config.fadeout_audio
            config.fadeout_audio = 0.04
            try:
                safely(before_interaction)
                callback()
            finally:
                config.fadeout_audio = usual
        return run

    def start_auto():
        """Some games start with an auto-forward time of 0, which means never.
        This cannot wait for the next line, because that line would not come."""
        auto = store._preferences
        if auto.using_afm_enable and auto.afm_enable and not auto.afm_time:
            auto.afm_time = 15
            renpy.restart_interaction()

    def patient(callback):
        """AUTO waits until the whole line has been spoken."""
        def run():
            return not still_coming() and (callback is None or callback())
        return run

    renpy.character.ADVCharacter.__call__ = remember_speaker(renpy.character.ADVCharacter.__call__)
    renpy.character.display_say = announce(renpy.character.display_say)
    renpy.exports.display_say = store.renpy.display_say = renpy.character.display_say

    config.has_voice = True
    if hasattr(config, "afm_voice_delay"):
        config.afm_voice_delay = GAP
    config.afm_callback = patient(config.afm_callback)
    config.start_interact_callbacks[:] = [
        short_fade(i) if getattr(i, "__name__", "") == "voice_interact" else i for i in config.start_interact_callbacks
    ]
    config.start_interact_callbacks.append(lambda: safely(on_interaction))
    config.periodic_callbacks.append(lambda: safely(pump))
    config.periodic_callbacks.append(lambda: safely(start_auto))

    def start():
        if renpy.android and not any(os.path.exists(os.path.join(i, PACKS[0])) for i in FOLDERS):
            safely(find_app)
        thread = threading.Thread(target=work, name="live_voices")
        thread.daemon = True
        thread.start()

    # Leave the game alone while it only checks or packages its scripts.
    if getattr(getattr(renpy.game, "args", None), "command", "run") == "run":
        start()

    ############################################################ buttons

    def toggle_voices():
        persistent.live_voices_on = not persistent.live_voices_on
        if persistent.live_voices_on:
            restart_line()
        else:
            want(())
            renpy.sound.stop(channel="voice", fadeout=0.04)
        remember()

    def toggle_narrator():
        persistent.live_voices_narrator = not persistent.live_voices_narrator
        restart_line()
        remember()

    def toggle_speaker():
        """Read whoever is speaking aloud, or not. The narrator has a switch of its own."""
        line = S.line
        if line and not persistent.live_voices_silent.pop(line.who, None):
            persistent.live_voices_silent[line.who] = True
        restart_line()
        remember()

    def toggle_panel():
        S.panel = not S.panel
        renpy.restart_interaction()

    def remember():
        safely(renpy.save_persistent)
        renpy.restart_interaction()

    def restart_line():
        """Read the line on screen again, with the voice as it is now."""
        line = S.line
        if line:
            line.keys = keys_for(line.who, line.name, line.what)
            line.next, line.started, line.since = 0, False, time.time()
            renpy.sound.stop(channel="voice", fadeout=0.04)
            want(line.keys, safely(upcoming) or ())

    def adjust(part, by):
        """Change the voice, pitch or speed of whoever is speaking."""
        line = S.line
        if not line:
            return
        value = builtins.list(voice_of(line.who, line.name))
        woman, younger, voices = group_of(value[0])
        if part == "woman" or part == "younger":
            if by == (woman if part == "woman" else younger):
                return
            place = voices.index(value[0])
            voices = GROUPS[(by, younger) if part == "woman" else (woman, by)]
            value[0] = voices[place % len(voices)]
        elif part == 0:
            value[0] = voices[(voices.index(value[0]) + by) % len(voices)]
        else:
            value[part] = round(max(0.75, value[part] + by), 2)
        # Any higher, and a younger voice would no longer sound like an adult.
        value[1] = min(value[1], 1.05 if group_of(value[0])[1] else 1.15)
        value[2] = min(value[2], 1.3)
        persistent.live_voices_cast[owner(line.who)] = tuple(value)
        restart_line()
        remember()

    def reset_voice():
        if S.line:
            persistent.live_voices_cast.pop(owner(S.line.who), None)
            restart_line()
            remember()

    def state():
        if S.problem:
            return S.problem
        if S.status != "Ready":
            return "Voice engine: %s..." % S.status
        if not S.took:
            return "Voice engine: ready"
        work_time, speech = S.took
        return "Ready. %.1f s of speech took %.1f s to make." % (speech, work_time)

    def z(size):
        """Sizes are for a screen 600 high; games are drawn at many sizes."""
        return int(round(size * max(0.8, config.screen_height / 600.0)))

    for _name in ("live_voices_button", "live_voices_text"):
        _style = getattr(store.style, _name)
        if _name == "live_voices_text":
            _style.size = z(17)
        else:
            _style.xpadding, _style.ypadding = z(14), z(9)

    config.overlay_screens.append("live_voices")

# Not based on the game's own buttons: The Headmaster makes those only 30 high.
style live_voices_button is default:
    background "#1b2430cc"
    hover_background "#2f4058e6"
    selected_background "#1f7a4de6"

style live_voices_text:
    font "DejaVuSans.ttf"
    color "#ffffff"
    outlines []

# These screens name live_voices directly and never pass it on: a screen's own
# variables go into saves, which would then need the mod to load.
screen live_voices():
    zorder 1000
    if live_voices.S.line and not renpy.get_screen("choice"):
        vbox:
            anchor (0.0, 0.0) pos (0.01, 0.12)
            spacing live_voices.z(8)
            hbox:
                spacing live_voices.z(8)
                button:
                    style "live_voices_button"
                    action Preference("auto-forward", "toggle")
                    text "AUTO" style "live_voices_text"
                button:
                    style "live_voices_button"
                    selected persistent.live_voices_on
                    action Function(live_voices.toggle_voices)
                    text ("VOICE" if live_voices.S.status == "Ready" else "VOICE: " + live_voices.S.status) style "live_voices_text"
                button:
                    style "live_voices_button"
                    selected live_voices.S.panel
                    action Function(live_voices.toggle_panel)
                    text "MORE" style "live_voices_text"
            if live_voices.S.panel and live_voices.S.line:
                use live_voices_panel(live_voices.voice_of(live_voices.S.line.who, live_voices.S.line.name))
            timer 0.5 repeat True action (Function(renpy.restart_interaction) if live_voices.S.status not in ("Ready", "Off") else NullAction())

screen live_voices_panel(now):
    frame:
        background "#141a22f2"
        xpadding live_voices.z(14)
        ypadding live_voices.z(12)
        vbox:
            spacing live_voices.z(8)
            text live_voices.S.line.name style "live_voices_text" bold True substitute False
            if live_voices.S.line.who != "narrator":
                button:
                    style "live_voices_button"
                    selected live_voices.S.line.who not in persistent.live_voices_silent
                    action Function(live_voices.toggle_speaker)
                    text "Read aloud" style "live_voices_text"
            for part, choices in (("woman", (("Female", True), ("Male", False))), ("younger", (("Younger", True), ("Older", False)))):
                hbox:
                    spacing live_voices.z(8)
                    for label, choice in choices:
                        button:
                            style "live_voices_button"
                            selected live_voices.group_of(now[0])[0 if part == "woman" else 1] == choice
                            action Function(live_voices.adjust, part, choice)
                            text label style "live_voices_text"
            use live_voices_row("Voice", "%d of %d" % (live_voices.group_of(now[0])[2].index(now[0]) + 1, len(live_voices.group_of(now[0])[2])), 0, 1)
            use live_voices_row("Pitch", "%d%%" % round(now[1] * 100), 1, 0.03)
            use live_voices_row("Speed", "%d%%" % round(now[2] * 100), 2, 0.05)
            hbox:
                spacing live_voices.z(8)
                button:
                    style "live_voices_button"
                    action Function(live_voices.restart_line)
                    text "Hear again" style "live_voices_text"
                button:
                    style "live_voices_button"
                    action Function(live_voices.reset_voice)
                    text "Reset" style "live_voices_text"
                button:
                    style "live_voices_button"
                    selected persistent.live_voices_narrator
                    action Function(live_voices.toggle_narrator)
                    text "Narrator" style "live_voices_text"
            text live_voices.state() style "live_voices_text" size live_voices.z(13) color "#b8c4d4" substitute False xmaximum live_voices.z(330)

screen live_voices_row(title, value, part, by):
    hbox:
        spacing live_voices.z(8)
        fixed:
            xysize (live_voices.z(70), live_voices.z(38))
            text title style "live_voices_text" yalign 0.5 color "#b8c4d4"
        button:
            style "live_voices_button"
            action Function(live_voices.adjust, part, -by)
            text "-" style "live_voices_text"
        fixed:
            xysize (live_voices.z(110), live_voices.z(38))
            text value style "live_voices_text" align (0.5, 0.5) substitute False
        button:
            style "live_voices_button"
            action Function(live_voices.adjust, part, by)
            text "+" style "live_voices_text"

# Ren'Py 6 cannot open a save that knows a store which is gone later. So saves there must
# not know ours, or removing this file would close the saves that were made with it.
init 1002 python in live_voices:
    def forget_stores():
        import renpy as engine
        for name in builtins.list(engine.python.store_dicts):
            if name.startswith("store.live_voices"):
                del engine.python.store_dicts[name]

    if renpy.version_tuple[0] < 7:
        forget_stores()
