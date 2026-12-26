# Renpy Tools connector.
# Lets the Renpy Tools app on the same phone or computer read and change values
# while the game runs. It sends nothing anywhere else.
# Remove: use the app, or delete the "renpytools" folder that holds this file.
#
# Runs in Ren'Py 7 (Python 2) and Ren'Py 8 (Python 3).

# Before this app there was a mod with an EDIT button inside the game. A few
# autosaves from its first versions only open while this name exists.
init python in live_editor:
    def toggle_open():
        pass

init 999 python in renpytools_link:

    import base64
    import io
    import json
    import os
    import shutil
    import struct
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

    VERSION = 3
    APP = "content://io.github.shamsosman1.renpytools.link"
    PIPE = "\\\\.\\pipe\\renpytools"

    PY2 = sys.version_info[0] == 2
    NUMBER = (builtins.int, builtins.long, builtins.float) if PY2 else (builtins.int, builtins.float)
    TEXT = (builtins.basestring,) if PY2 else (builtins.str,)
    SIMPLE = NUMBER + TEXT  # True and False are numbers too

    # Plain Python containers are used on purpose, also inside functions. The {}
    # and [] of a .rpy file take part in rollback and can end up in a save, and
    # they may only be made on the main thread. For the same reason S is never
    # assigned again, only changed, and nothing here is shown as a screen.
    new, many, one = builtins.dict, builtins.list, builtins.tuple
    S = new(
        # talking to the app
        session="%d" % (time.time() * 1000), report=None, commands=(), results=(), pause=0.25,
        ticks=0, ticked=0.0, begun=False, mobile_save=None, after=None, close=False,
        # the panel
        tab=None, note="", undo=many(), locks=new(), query="", found=(), more=0,
        # what the app keeps for this game: imported editors, and the user's own values
        editors=(), mine=new(values=(), presets=()), dirty=False,
        # the editor made for this game, if there is one
        editor=None,
        # the tools that work in any game (zz_renpytools_tools.rpy), and what the app says about itself
        tools=None, about=new(),
    )
    LOCK = threading.Lock()

    def running():
        """False in the main menu, and in replays, whose values are thrown away.
        Also False in the intro before the first main menu, where Ren'Py already
        says main_menu is False although no game is loaded."""
        return S["begun"] and not store.main_menu and not store._in_replay

    # Values -----------------------------------------------------------------------
    #
    # A path is a tuple: the name of a store, then the names, keys or positions
    # that lead to the value. ("store", "money") or ("store.states", "env", "gold").

    def stores():
        import renpy as engine
        return engine.python.store_dicts

    def get(owner, key):
        if isinstance(owner, (builtins.dict, builtins.list)):
            return owner[key]
        return getattr(owner, key)

    def owner_of(path):
        owner = stores()[path[0]]
        for key in path[1:-1]:
            owner = get(owner, key)
        return owner

    def read(path):
        """The value now, or None when it is not there."""
        try:
            value = get(owner_of(path), path[-1])
            return value if isinstance(value, SIMPLE) else None
        except Exception:
            return None

    def keep():
        """Without this, a change is lost when the game is saved and loaded."""
        renpy.retain_after_load()

    def write(path, value):
        owner = owner_of(path)
        if isinstance(owner, (builtins.dict, builtins.list)):
            owner[path[-1]] = value
        else:
            setattr(owner, path[-1], value)
        keep()

    def path_key(path):
        return json.dumps(path)

    def path_name(path):
        root = path[0].lstrip("#")
        root = root[6:] if root.startswith("store.") else "" if root == "store" else root
        return ".".join("%s" % (i,) for i in ((root,) if root else ()) + one(path[1:]))

    def shown(value):
        if value is None:
            return "-"
        if isinstance(value, builtins.bool):
            return "On" if value else "Off"
        if isinstance(value, builtins.float):
            return "%g" % value
        if isinstance(value, NUMBER):
            return "{:,}".format(value)
        return value if len(value) <= 60 else value[:58] + "..."

    def like(old, typed):
        """What was typed, as the same kind of value as the old one."""
        if isinstance(old, TEXT):
            return typed
        typed = ("%s" % (typed,)).replace(",", "").replace(" ", "")
        try:
            return builtins.float(typed) if isinstance(old, builtins.float) else builtins.int(builtins.float(typed) if "." in typed else typed)
        except ValueError:
            raise Exception("Type a number.")

    def remember(back, note):
        """`back` undoes a change, and `note` says what it did."""
        S["undo"].append((back, note))
        del S["undo"][:-50]

    def put(path, value):
        """Writes a value and moves its lock, if it has one, along with it."""
        write(path, value)
        if path_key(path) in S["locks"]:
            S["locks"][path_key(path)] = (path, value)

    def change(path, value, label, low=None, high=None):
        old = read(path)
        if old is None:
            raise Exception("%s is not there right now." % label)
        if isinstance(value, NUMBER) and not isinstance(value, builtins.bool):
            value = value if low is None else max(low, value)
            value = value if high is None else min(high, value)
        if value != old:
            put(path, value)
            remember(lambda: put(path, old), "%s is back to %s" % (label, shown(old)))
        S["note"] = "%s is now %s" % (label, shown(value))

    def hold():
        """Puts locked values back. Runs many times a second, so it stays cheap."""
        changed = False
        for path, value in many(S["locks"].values()):
            now = read(path)
            if now is not None and now != value:
                write(path, value)
                changed = True
        return changed

    # Finding values ---------------------------------------------------------------

    def children(thing):
        """(key, value) for what a value holds, when it is worth looking inside."""
        if isinstance(thing, builtins.dict):
            return many((k, v) for k, v in many(thing.items()) if isinstance(k, TEXT + (builtins.int,)))
        if isinstance(thing, builtins.list):
            return many(enumerate(thing))
        # Ren'Py's own objects are not part of the game's state.
        module = getattr(type(thing), "__module__", None) or ""
        if isinstance(thing, (builtins.type, type(os))) or module.split(".")[0] in ("renpy", "builtins", "__builtin__", "types", "pygame_sdl2"):
            return ()
        inside = getattr(thing, "__dict__", None)
        if not isinstance(inside, builtins.dict):
            return ()
        # Many games keep "_gold" and let their own code look after "gold". That
        # one is right to change, so it takes the place of the hidden name.
        found = many()
        for kind in type(thing).__mro__:
            for key, way in many(vars(kind).items()):
                if isinstance(way, builtins.property) and way.fset and not key.startswith("_"):
                    try:
                        found.append((key, getattr(thing, key)))
                    except Exception:
                        pass
        named = builtins.set("_" + i[0] for i in found)
        return found + many(i for i in many(inside.items()) if i[0] not in named)

    def everything():
        """(path, value) for the simple values this game has changed or can save,
        those closest to the surface first."""
        level = many()
        for name, now in many(stores().items()):
            if now.get("_constant", False) or name.startswith(("store.renpytools", "store._")):
                continue
            for key in many(getattr(now, "ever_been_changed", now)):
                if key in now and not key.startswith("_"):
                    level.append(((name, key), now[key]))
        level.sort(key=lambda i: i[0])
        seen, steps, end = builtins.set(), 0, time.time() + 1.5
        while level:
            deeper = many()
            for path, value in level:
                steps += 1
                if steps % 500 == 0 and time.time() > end:
                    return
                if isinstance(value, SIMPLE):
                    yield path, value
                elif len(path) < 6 and id(value) not in seen:
                    seen.add(id(value))
                    for key, inner in children(value):
                        if not (isinstance(key, TEXT) and key.startswith("__")):
                            deeper.append((path + (key,), inner))
            level = deeper

    def search(text, within=False):
        """Looks for a name, or for everything that has this value right now."""
        text = text.strip()
        S["query"] = text
        if not text:
            S["found"], S["more"] = (), 0
            return
        words = text.lower().split()
        try:
            number = builtins.float(text.replace(",", ""))
        except ValueError:
            number = None
        source = many((i, read(i)) for i in S["found"]) if within else everything()
        rows = many()
        for path, value in source:
            name = path_name(path).lower()
            if number is not None:
                if not isinstance(value, NUMBER) or isinstance(value, builtins.bool) or value != number:
                    continue
                score = 0
            elif all(i in name for i in words):
                last = ("%s" % (path[-1],)).lower()
                score = 0 if last == words[-1] else 1 if last.startswith(words[-1]) else 2 if words[-1] in last else 3
            elif isinstance(value, TEXT) and text.lower() in value.lower():
                score = 4
            else:
                continue
            rows.append((score, len(path), len(rows), path))
        rows.sort()
        # All of them are kept for searching within, but only some are shown.
        S["found"], S["more"] = one(i[3] for i in rows[:2000]), max(0, len(rows) - 60)

    # What the panel shows ---------------------------------------------------------
    #
    # The app draws rows and buttons without knowing what they mean. A button
    # carries the name of an action and what to pass to it, and sends that back.

    def button(label, do, on=False, off=False, ask=None):
        """`on` shows it as switched on, `off` as not available. `ask` is a
        question to answer before it does anything."""
        return new(label=label, do=do, on=builtins.bool(on), off=builtins.bool(off), ask=ask)

    def row(label="", sub="", value="", buttons=(), cells=(), entry=None, kind=""):
        """`entry` is (action, text to start with, "number" or "text"): tapping
        the row asks for a new value. `kind` is "head", "dim" or empty."""
        return new(label=label, sub=sub, value=value, buttons=buttons, cells=cells, entry=entry, kind=kind)

    def value_row(label, path, low=None, high=None, add=(), sub="", extra=()):
        """One value that can be typed, stepped, locked and undone."""
        now = read(path)
        if now is None:
            return row(label, sub or "Not there right now", "-", buttons=extra)
        limits = new(label=label, low=low, high=high)
        locked = path_key(path) in S["locks"]
        lock = button("Locked" if locked else "Lock", ("lock", path, label), on=locked)
        if isinstance(now, builtins.bool):
            return row(label, sub, buttons=(button(shown(now), ("flip", path, label), on=now), lock) + one(extra))
        plus = one(button("+{:,}".format(i), ("add", path, i, limits)) for i in add) if isinstance(now, NUMBER) else ()
        kind = "number" if isinstance(now, NUMBER) else "text"
        return row(label, sub, shown(now), entry=(("set", path, limits), "%s" % (now,), kind), buttons=plus + (lock,) + one(extra))

    def pinned():
        return builtins.set(path_key(i["path"]) for i in S["mine"]["values"])

    def view_search():
        rows = many()
        if not S["editor"] and not S["editors"]:
            rows.append(row("This is the automatic basic editor", "Nobody has made a special editor with buttons for this game yet. You can ask for one in Renpy Tools, on this game's page.", kind="dim"))
        rows.append(row("Search", "A name such as money, or the number you see in the game", S["query"], entry=(("search",), S["query"], "text")))
        if S["found"]:
            rows.append(row("%d found" % (min(60, len(S["found"])) + S["more"]), "Too many? Change the value in the game, then search these for its new number.",
                            entry=(("within",), "", "text"), value="Search these"))
        elif S["query"]:
            rows.append(row("Nothing found", "The game may use another word for it. Try the number itself.", kind="dim"))
        mine = pinned()
        for path in S["found"][:60]:
            have = path_key(path) in mine
            keeping = button("Saved" if have else "Save", ("unpin" if have else "pin", path), on=have)
            rows.append(value_row("%s" % (path[-1],), path, sub=path_name(path), extra=(keeping,)))
        if S["more"]:
            rows.append(row("%d more. Type more letters to see them." % S["more"], kind="dim"))
        return rows

    def view_mine():
        mine = S["mine"]
        rows = many()
        for item in mine["values"]:
            rows.append(value_row(item["label"], one(item["path"]), sub=path_name(item["path"]), extra=(button("Remove", ("unpin", item["path"])),)))
        if not rows:
            rows.append(row("Nothing saved yet", "Search for a value and tap Save to keep it here.", kind="dim"))
            return rows
        rows.append(row("Presets", "A preset is all the values above, as they are now. Tap one later to set them again.", kind="head"))
        for n, preset in enumerate(mine["presets"]):
            rows.append(row(preset["name"], ", ".join(shown(i[1]) for i in preset["set"][:6]), buttons=(
                button("Use", ("preset", preset)), button("Delete", ("drop_preset", n), ask="Delete the preset %s?" % preset["name"]))))
        rows.append(row("New preset", "Give it a name", "Add", entry=(("add_preset",), "", "text")))
        return rows

    def view_imported(editor, page):
        rows = many()
        if page is None:
            for preset in editor.get("presets", ()):
                rows.append(row(preset["name"], ", ".join(shown(i[1]) for i in preset["set"][:6]), buttons=(button("Use", ("preset", preset)),)))
            return rows
        for item in page["values"]:
            rows.append(value_row(item["label"], one(item["path"]), item.get("low"), item.get("high"), item.get("add", ()), item.get("about", "")))
        return rows

    def tabs():
        """(key, label, what makes its rows)"""
        found = many()
        if S["editor"]:
            for key, label in S["editor"]["tabs"]:
                found.append(("e:" + key, label, lambda key=key: S["editor"]["view"](key)))
        for n, editor in enumerate(S["editors"]):
            for m, page in enumerate(editor.get("pages", ())):
                found.append(("i:%d:%d" % (n, m), page["title"], lambda editor=editor, page=page: view_imported(editor, page)))
            if editor.get("presets"):
                found.append(("i:%d:p" % n, "%s: presets" % editor["name"], lambda editor=editor: view_imported(editor, None)))
        found.append(("search", "Search", view_search))
        found.append(("mine", "My values", view_mine))
        if S["tools"]:
            found.append(("back", "Back", S["tools"]["back"]))
            found.append(("tools", "Tools", S["tools"]["view"]))
        return found

    # What buttons do --------------------------------------------------------------

    def set_tab(key):
        S["tab"] = key
        opened = S["editor"] and S["editor"].get("opened")
        if opened:
            opened(key[2:] if key.startswith("e:") else None)

    def do_set(path, limits, typed):
        change(one(path), like(read(path), typed), limits["label"], limits["low"], limits["high"])

    def do_add(path, amount, limits):
        change(one(path), read(path) + amount, limits["label"], limits["low"], limits["high"])

    def do_flip(path, label):
        change(one(path), not read(path), label)

    def do_lock(path, label):
        key = path_key(path)
        if key in S["locks"]:
            del S["locks"][key]
            S["note"] = "%s is unlocked" % label
        else:
            S["locks"][key] = (one(path), read(path))
            S["note"] = "%s stays at %s until you load a save" % (label, shown(read(path)))

    def do_undo():
        if S["undo"]:
            back, note = S["undo"].pop()
            back()
            S["note"] = note

    def save_mine(values, presets):
        S["mine"] = new(values=one(values), presets=one(presets))
        S["dirty"] = True

    def do_pin(path):
        save_mine(S["mine"]["values"] + (new(label="%s" % (path[-1],), path=path),), S["mine"]["presets"])
        S["note"] = "Saved. You find it under My values."

    def do_unpin(path):
        save_mine((i for i in S["mine"]["values"] if path_key(i["path"]) != path_key(path)), S["mine"]["presets"])
        S["note"] = "Removed from My values"

    def do_add_preset(name):
        values = many((i["path"], read(i["path"])) for i in S["mine"]["values"])
        preset = new(name=name.strip() or "Preset", set=one(i for i in values if i[1] is not None))
        save_mine(S["mine"]["values"], S["mine"]["presets"] + (preset,))
        S["note"] = "Added: %s" % preset["name"]

    def do_drop_preset(n):
        save_mine(S["mine"]["values"], S["mine"]["presets"][:n] + S["mine"]["presets"][n + 1:])

    def do_preset(preset):
        old = many()
        for path, value in preset["set"]:
            path, now = one(path), read(path)
            if now is None:
                continue
            old.append((path, now))
            put(path, value if isinstance(now, TEXT + (builtins.bool,)) else like(now, value))
        if not old:
            raise Exception("None of these values are there right now.")

        def back():
            for path, value in old:
                put(path, value)

        remember(back, "%s is undone" % preset["name"])
        S["note"] = "%s: set %d of %d values" % (preset["name"], len(old), len(preset["set"]))

    ACTIONS = new(
        tab=set_tab, set=do_set, add=do_add, flip=do_flip, lock=do_lock, undo=do_undo, pin=do_pin, unpin=do_unpin,
        add_preset=do_add_preset, drop_preset=do_drop_preset, preset=do_preset,
        search=search, within=lambda text: search(text, True),
    )

    def panel(do=None):
        """Does what a button says, then describes what the panel has to show."""
        editor = S["editor"]
        if do:
            S["note"] = ""
            made = {"e:": editor, "t:": S["tools"]}.get(do[0][:2])
            action = made["actions"][do[0][2:]] if made else ACTIONS[do[0]]
            try:
                action(*do[1:])
            except Exception as e:
                traceback.print_exc()
                S["note"] = "%s" % e
            renpy.restart_interaction()
        close, S["close"] = S["close"], False
        found = tabs()
        if not running():
            idle = editor and editor.get("idle")
            rows = one(idle and idle() or (row("Load a game first", "Start or load a game. The values appear here then.", kind="dim"),))
            if S["tools"]:
                rows += one(S["tools"]["view"]())
            return new(tabs=(), rows=rows, note=S["note"], undo=False, close=close)
        now = next((i for i in found if i[0] == S["tab"]), None)
        if now is None:
            now = found[0]
            set_tab(now[0])
        try:
            rows = now[2]()
        except Exception as e:
            traceback.print_exc()
            rows = (row("This page does not work in this version of the game", "%s" % e, kind="dim"),)
        return new(tabs=one((i[0], i[1], i[0] == now[0]) for i in found), rows=rows, note=S["note"], undo=builtins.bool(S["undo"]), close=close)

    def register(name, version, tabs, view, actions, opened=None, idle=None, hold=None, forget=None):
        """For the editor made for this game. `view(tab)` returns rows, and the
        buttons in them name one of `actions` with "e:" in front. `opened(tab)`
        runs when a tab is opened, `hold()` a few times a second in a loaded
        game, and `forget()` when another game is loaded."""
        S["editor"] = new(name=name, version=version, tabs=tabs, view=view, actions=actions, opened=opened, idle=idle, hold=hold, forget=forget)

    def closed():
        """The panel was closed."""
        opened = S["editor"] and S["editor"].get("opened")
        if opened:
            opened(None)

    def later(action, close=True):
        """Runs something that leaves the current screen, such as a jump, once
        the app has its answer. The panel closes, unless told not to."""
        S["after"], S["close"] = action, close

    # Saves ------------------------------------------------------------------------

    def shared(name):
        """A folder next to the saves that the app is able to open."""
        return os.path.join(os.path.dirname(config.savedir.rstrip("/")), "renpytools_saves", name)

    def clear_shared():
        shutil.rmtree(os.path.dirname(shared("x")), True)

    def copy(source, target):
        """Keeps the time too, because games use it to find the newest save."""
        shutil.copyfile(source, target)
        try:
            os.utime(target, (os.path.getmtime(source),) * 2)
        except Exception:
            pass

    def copy_saves():
        """Some games lock their save files to themselves, so only the game can
        hand out copies."""
        clear_shared()
        out = shared("out")
        os.makedirs(out)
        count = 0
        for name in os.listdir(config.savedir):
            source = os.path.join(config.savedir, name)
            if os.path.isfile(source):
                copy(source, os.path.join(out, name))
                count += 1
        return count

    def put_saves(names):
        """Takes saves the app left in the shared folder into the game's own.
        Without names, the app has put them there itself."""
        import renpy as engine
        for name in names:
            name = os.path.basename(name)
            target = os.path.join(config.savedir, name)
            # Under another name first, so a half-copied save never has a real name.
            copy(os.path.join(shared("in"), name), target + ".tmp")
            if os.path.exists(target):
                os.remove(target)
            os.rename(target + ".tmp", target)
        clear_shared()
        engine.loadsave.location.scan()
        return len(names)

    # Files ------------------------------------------------------------------------
    #
    # Android lets the game into its own folder, but not the app. So once this file
    # is there, the app can ask the game to update it, or for a copy of the saves.

    def place(path):
        """Only below the game's own folder."""
        root = os.path.realpath(os.environ["ANDROID_PUBLIC"])
        full = os.path.realpath(os.path.join(root, path))
        if not full.startswith(root + os.sep):
            raise Exception("Outside the game: %s" % path)
        return full

    def file_list(path):
        """One "size time name" line for each file, or None without the folder."""
        folder = place(path)
        if not os.path.isdir(folder):
            return None
        files = many((name, os.path.join(folder, name)) for name in os.listdir(folder))
        return "".join("%d %d %s\n" % (os.path.getsize(i[1]), os.path.getmtime(i[1]) * 1000, i[0]) for i in files if os.path.isfile(i[1]))

    def file_read(path, offset, most):
        with builtins.open(place(path), "rb") as f:
            f.seek(offset)
            return base64.b64encode(f.read(most)).decode("ascii")

    def file_write(path, offset, data):
        """Offset 0 starts the file again."""
        full = place(path)
        if not os.path.isdir(os.path.dirname(full)):
            os.makedirs(os.path.dirname(full))
        with builtins.open(full, "r+b" if offset else "wb") as f:
            f.seek(offset)
            f.write(base64.b64decode(data))

    def file_time(path, milliseconds):
        os.utime(place(path), (milliseconds / 1000.0,) * 2)

    def file_move(source, target):
        os.rename(place(source), place(target))

    def file_delete(path):
        if os.path.exists(place(path)):
            os.remove(place(path))

    # The main thread --------------------------------------------------------------

    def about(what):
        """What the app says about itself. A command of its own, because older
        connectors do not know it."""
        S["about"].update(what)

    def setup(editors, mine):
        """The app sends this each time the game starts."""
        S["editors"], S["mine"] = one(editors), new(values=one(mine.get("values", ())), presets=one(mine.get("presets", ())))
        return True

    COMMANDS = new(panel=panel, closed=closed, setup=setup, about=about, copy_saves=copy_saves, put_saves=put_saves, clear_shared=clear_shared,
        file_list=file_list, file_read=file_read, file_write=file_write, file_time=file_time, file_move=file_move, file_delete=file_delete)

    def run(command):
        try:
            if command["op"].startswith(("file_", "copy_", "put_")):
                visit()
            return new(id=command["id"], ok=True, value=COMMANDS[command["op"]](*command.get("args", ())))
        except Exception as e:
            traceback.print_exc()
            return new(id=command["id"], ok=False, value="%s" % e)

    def begin():
        if S["mobile_save"] is not None:
            config.save_on_mobile_background, S["mobile_save"] = S["mobile_save"], None
        S["begun"] = True

    def visit():
        """The app opened the game only for its files, and leaves it again. Ren'Py
        would then save the intro over the place where the player had stopped.
        Not earlier than this: Ren'Py needs the setting to go back to that place."""
        if not S["begun"] and S["mobile_save"] is None:
            S["mobile_save"], config.save_on_mobile_background = config.save_on_mobile_background, False

    def forget():
        """Locks and undo steps belong to one save. A replay also runs this, but
        comes back to the same game."""
        if store._in_replay:
            return
        S["locks"].clear()
        del S["undo"][:]
        S["found"], S["more"], S["query"], S["note"] = (), 0, "", ""
        if S["editor"] and S["editor"]["forget"]:
            S["editor"]["forget"]()

    def tick():
        """Runs on the main thread many times a second, so it stays cheap."""
        S["ticks"] += 1
        S["ticked"] = time.time()
        if store.main_menu:
            begin()
        if not S["commands"] and S["ticks"] % 4:
            return
        if running():
            changed = hold()
            if S["editor"] and S["editor"]["hold"]:
                try:
                    changed = S["editor"]["hold"]() or changed
                except Exception:
                    # A broken editor must not stop the game.
                    traceback.print_exc()
                    S["editor"]["hold"] = None
            if changed:
                renpy.restart_interaction()
        with LOCK:
            commands = S["commands"]
            S["commands"] = ()
        done = one(run(i) for i in commands)
        editor, more = S["editor"], new()
        if S["tools"]:
            try:
                S["tools"]["tick"]()
                more = S["tools"]["report"]()
            except (Exception,) as e:
                if type(e).__module__.startswith("renpy"):
                    raise  # how Ren'Py leaves a scene or loads a save
                traceback.print_exc()
                S["tools"] = None
        report = new(
            session=S["session"], connector=VERSION, running=running(), ticks=S["ticks"],
            renpy=".".join("%s" % i for i in renpy.version_tuple[:3]), game="%s" % config.version,
            editor=editor and new(name=editor["name"], version=editor["version"]), **more
        )
        with LOCK:
            if S["dirty"]:
                report["mine"] = S["mine"]
            S["results"] += done
            S["report"] = report
        after, S["after"] = S["after"], None
        if after:
            after()

    # Talking to the app, on a thread of its own. ----------------------------------

    class Phone(builtins.object):
        """The way to the app on Android."""

        def __init__(self):
            from jnius import autoclass
            # Looked up here, because a thread cannot find the game's own classes.
            autoclass("android.os.Bundle")
            self.resolver = autoclass("org.renpy.android.PythonSDLActivity").mActivity.getContentResolver()
            self.uri = autoclass("android.net.Uri").parse(APP)
            self.about = new()

        def ask(self, text):
            # "Unstable" keeps Android from closing the game when it closes the app.
            client = self.resolver.acquireUnstableContentProviderClient(self.uri)
            if client is None:
                raise Exception("the app is not there")
            try:
                return client.call("poll", text, None).getString("json")
            finally:
                client.close()

    class Computer(builtins.object):
        """The way to the app on Windows: a pipe, which only programs of the same
        user on the same computer can open. Each message has its length in front."""

        def __init__(self):
            self.pipe = None
            # So that the app knows which game this is, and where its window and saves are.
            self.about = new(folder=config.basedir, name=config.name, pid=os.getpid(), saves=config.savedir and os.path.abspath(config.savedir))

        def read(self, size):
            data = b""
            while len(data) < size:
                part = self.pipe.read(size - len(data))
                if not part:
                    raise Exception("the app was closed")
                data += part
            return data

        def ask(self, text):
            try:
                if self.pipe is None:
                    self.pipe = io.open(PIPE, "r+b", buffering=0)
                data = text.encode("utf-8")
                self.pipe.write(struct.pack("<I", len(data)) + data)
                return self.read(struct.unpack("<I", self.read(4))[0]).decode("utf-8")
            except Exception:
                if self.pipe is not None:
                    pipe, self.pipe = self.pipe, None
                    pipe.close()
                raise

    def exchange(app):
        with LOCK:
            results, mine = S["results"], S["report"].get("mine")
            report = new(S["report"], results=results, **app.about)
        answer = json.loads(app.ask(json.dumps(report, default=str)))
        with LOCK:
            S["results"] = S["results"][len(results):]
            S["commands"] += one(answer["commands"])
            S["pause"] = answer["pause"]
            if mine is S["mine"]:
                S["dirty"] = False

    def talk(app, token):
        said = None
        while sys.renpytools_link is token:
            pause = S["pause"]
            # Stay quiet until the first tick, and while the game is paused.
            if S["report"] is not None and time.time() - S["ticked"] < 2:
                try:
                    exchange(app)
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
        app = Phone() if renpy.android else Computer()
        # Ren'Py can run this file again without a restart. The old thread stops
        # once the token is no longer its own.
        sys.renpytools_link = token = builtins.object()
        thread = threading.Thread(target=talk, args=(app, token))
        thread.daemon = True
        thread.start()
        print("renpytools: started")

    def clean_save():
        """Takes what that older mod left in a loaded save out of it, so that the
        next save is free of it."""
        import renpy as engine

        def left(thing, before):
            # Ren'Py keeps each changed object with its earlier contents, which
            # for the variables of a screen is a list of (name, value).
            if getattr(thing, "drag_name", None) == "live_editor_button":
                return True
            if not isinstance(thing, builtins.dict):
                return False
            names = many(thing)
            if isinstance(before, builtins.list):
                names += many(i[0] for i in before if isinstance(i, one) and i)
            return "le" in names and "S" in names

        try:
            for step in engine.game.log.log:
                step.objects = many(i for i in step.objects if not left(i[0], i[1]))
                for layer in step.context.scene_lists.layers.values():
                    for shown in layer:
                        if getattr(shown.displayable, "screen_name", ("",))[0] == "live_editor":
                            for name in ("le", "S"):
                                builtins.dict.pop(shown.displayable.scope, name, None)
        except Exception:
            traceback.print_exc()

    def hook():
        config.periodic_callbacks.append(tick)
        config.after_load_callbacks.append(begin)
        config.after_load_callbacks.append(forget)
        config.after_load_callbacks.append(clean_save)
        config.start_callbacks.append(forget)

    if os.environ.get("RENPYTOOLS_TEST"):
        hook()
    elif renpy.android or renpy.windows:
        try:
            start()
            hook()
        except Exception:
            # A broken connector must never stop the game from starting.
            traceback.print_exc()

# Ren'Py 6 cannot open a save that knows a store which is gone later. So saves there must
# not know ours, or removing these files would close the saves that were made with them.
init 1002 python in renpytools_link:
    def forget_stores():
        import renpy as engine
        for name in many(engine.python.store_dicts):
            if name.startswith(("store.renpytools_", "store.live_editor")):
                del engine.python.store_dicts[name]

    if renpy.version_tuple[0] < 7:
        forget_stores()
