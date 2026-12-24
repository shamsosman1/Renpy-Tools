# Renpy Tools connector, test version.
# Lets the Renpy Tools app on the same phone read and change values while the
# game runs. It sends nothing anywhere else.
# Remove: delete the "renpytools" folder that holds this file.

init 999 python in renpytools_link:

    import json
    import os
    import shutil
    import sys
    import threading
    import time
    import traceback

    try:
        import builtins
    except ImportError:
        import __builtin__ as builtins

    import store
    from store import config, renpy

    APP = "content://io.github.shamsosman1.renpytools.test.link"

    # Plain Python containers are used on purpose, also inside functions. The {}
    # and [] of a .rpy file take part in rollback and can end up in a save, and
    # they may only be made on the main thread. For the same reason S is never
    # assigned again, only changed.
    S = builtins.dict(report=None, commands=(), results=(), watch=(), ticks=0, ticked=0.0, begun=False)
    LOCK = threading.Lock()

    def running():
        """False in the main menu, and in replays, whose values are thrown away.
        Also False in the intro before the first main menu, where Ren'Py already
        says main_menu is False although no game is loaded."""
        return S["begun"] and not store.main_menu and not store._in_replay

    def begin():
        S["begun"] = True

    def find(path):
        """(owner, attribute) of a dotted path. "store.a.b" starts at the game's
        own variables, anything else at a module, such as "saga.cast.anon.cash"."""
        names = path.split(".")
        owner = store if names[0] == "store" else __import__(names[0])
        for name in names[1:-1]:
            owner = getattr(owner, name)
        return owner, names[-1]

    def read(path):
        try:
            return getattr(*find(path))
        except Exception:
            return None

    # Commands from the app. They run on the main thread. ------------------------

    def set_value(path, value):
        if not running():
            raise Exception("Load a game first.")
        owner, name = find(path)
        old = getattr(owner, name)
        setattr(owner, name, type(old)(value))
        # Without this, the change is lost when the game is saved and loaded.
        renpy.retain_after_load()
        renpy.restart_interaction()
        return getattr(owner, name)

    def shared(name):
        """A folder next to the saves that the app is able to open."""
        return os.path.join(os.path.dirname(config.savedir.rstrip("/")), "renpytools_saves", name)

    def copy_saves():
        """Some games lock their save files to themselves, so only the game can
        hand out copies."""
        out = shared("out")
        if os.path.isdir(out):
            shutil.rmtree(out)
        os.makedirs(out)
        count = 0
        for name in os.listdir(config.savedir):
            source = os.path.join(config.savedir, name)
            if os.path.isfile(source):
                shutil.copyfile(source, os.path.join(out, name))
                count += 1
        return count

    def put_save(slot):
        """Takes a save the app left in the shared folder into the game's own."""
        import renpy as engine
        name = slot + engine.loadsave.savegame_suffix
        target = os.path.join(config.savedir, name)
        # Under another name first, so a half-copied save never has a real name.
        shutil.copyfile(os.path.join(shared("in"), name), target + ".tmp")
        os.rename(target + ".tmp", target)
        return check_save(slot)

    def check_save(slot):
        """True when the game itself can open the save."""
        import renpy as engine
        engine.loadsave.location.scan()
        return bool(renpy.can_load(slot)) and renpy.slot_json(slot) is not None

    def drop_save(slot):
        renpy.unlink_save(slot)
        return not renpy.can_load(slot)

    COMMANDS = builtins.dict(
        set=set_value, copy_saves=copy_saves, put_save=put_save,
        check_save=check_save, drop_save=drop_save,
    )

    def run(command):
        try:
            value = COMMANDS[command["op"]](*command.get("args", ()))
            return builtins.dict(id=command["id"], ok=True, value=value)
        except Exception as e:
            traceback.print_exc()
            return builtins.dict(id=command["id"], ok=False, value=str(e))

    def tick():
        """Runs on the main thread many times a second, so it stays cheap."""
        S["ticks"] += 1
        S["ticked"] = time.time()
        if store.main_menu:
            begin()
        if not S["commands"] and S["ticks"] % 4:
            return
        with LOCK:
            commands = S["commands"]
            S["commands"] = ()
        done = builtins.tuple(run(i) for i in commands)
        report = builtins.dict(
            running=running(),
            ticks=S["ticks"],
            values=builtins.dict((i, read(i)) for i in S["watch"]) if running() else None,
        )
        with LOCK:
            S["results"] += done
            S["report"] = report

    # Talking to the app, on a thread of its own. ---------------------------------

    def exchange(resolver, uri):
        with LOCK:
            results = S["results"]
            report = builtins.dict(S["report"], results=results)
        # "Unstable" keeps Android from closing the game when it closes the app.
        client = resolver.acquireUnstableContentProviderClient(uri)
        if client is None:
            raise Exception("the app is not there")
        try:
            answer = json.loads(client.call("poll", json.dumps(report, default=str), None).getString("json"))
        finally:
            client.close()
        with LOCK:
            S["results"] = S["results"][len(results):]
            S["commands"] += builtins.tuple(answer["commands"])
            S["watch"] = builtins.tuple(answer["watch"])

    def talk(resolver, uri, token):
        said = None
        while sys.renpytools_link is token:
            pause = 0.25
            # Stay quiet until the first tick, and while the game is paused.
            if S["report"] is not None and time.time() - S["ticked"] < 2:
                try:
                    exchange(resolver, uri)
                    now = "connected"
                except Exception as e:
                    # The app is not there, or has not been opened yet.
                    now = "waiting: %s" % e
                    pause = 3
                if now != said:
                    said = now
                    print("renpytools: " + now)
            time.sleep(pause)

    def start():
        from jnius import autoclass
        # Looked up here, because a thread cannot find the game's own classes.
        autoclass("android.os.Bundle")
        resolver = autoclass("org.renpy.android.PythonSDLActivity").mActivity.getContentResolver()
        uri = autoclass("android.net.Uri").parse(APP)
        # Ren'Py can run this file again without a restart. The old thread stops
        # once the token is no longer its own.
        sys.renpytools_link = token = builtins.object()
        thread = threading.Thread(target=talk, args=(resolver, uri, token))
        thread.daemon = True
        thread.start()
        config.periodic_callbacks.append(tick)
        config.after_load_callbacks.append(begin)
        print("renpytools: started")

    if renpy.android:
        try:
            start()
        except Exception:
            # A broken connector must never stop the game from starting.
            traceback.print_exc()
