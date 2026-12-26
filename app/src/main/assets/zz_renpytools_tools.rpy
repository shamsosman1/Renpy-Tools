# Tools for any Ren'Py game, for the Renpy Tools app. The page "Back" in its panel, with
# a button for it in the game, and the page "Tools": what choices do, scenes not seen yet, galleries, a time machine, easier reading,
# less work for a slow phone, translations, and pictures without the text box.
#
# Needs zz_renpytools_link.rpy next to it, and runs in Ren'Py 6.99 to 8 like it.

init 1001 python in renpytools_tools:

    import base64
    import io
    import os
    import re
    import sys
    import threading
    import time
    import traceback
    import zipfile

    import store
    from store import config, persistent, renpy, renpytools_link as link
    from store.renpytools_link import builtins  # has another name in Python 2

    new, many, one = builtins.dict, builtins.list, builtins.tuple
    button, row = link.button, link.row

    PAGES = (
        ("choices", "Choices"), ("scenes", "Scenes"), ("gallery", "Gallery"), ("time", "Time machine"),
        ("look", "Reading"), ("speed", "Speed"), ("translate", "Translate"), ("picture", "Picture"),
    )
    # These also work in the main menu.
    ALWAYS = ("gallery", "time", "look", "speed", "translate")

    # Only changed, never assigned again: see the connector.
    T = new(
        page="choices", file=None, more=0,
        old=new(),  # functions of the engine that are wrapped below
        story=None, reading=None, share=0.0,  # which scenes lead where
        due=0.0, want=False, spare=None, busy=False, thumbs=new(),  # the time machine
        applied=False, dark=(),  # what was set for reading and speed
        said=new(), line=None, pictures=(), then=None,  # for the app, and what waits for a save
    )

    def engine():
        import renpy as engine
        return engine

    def note(text):
        link.S["note"] = text

    # What the player switched on. It counts for every save of this game. ----------------

    def setting(name, other=None):
        return new(persistent.renpytools_tools or ()).get(name, other)

    def put_setting(name, value):
        """None takes it away."""
        now = new(persistent.renpytools_tools or ())
        now.pop(name, None)
        if value is not None:
            now[name] = value
        persistent.renpytools_tools = one(sorted(now.items()))

    def switch(name):
        put_setting(name, None if setting(name) else True)
        note("On, in every save, until you turn it off" if setting(name) else "Off")

    def switch_row(label, about, name):
        return row(label, about, buttons=(button("On" if setting(name) else "Off", ("t:switch", name), on=setting(name)),))

    def wrap(module, name, make):
        """Puts a function of ours around one of the engine's. It keeps the old name,
        so that a save that refers to it opens without this file too."""
        old = getattr(module, name, None)
        if old is None:
            return
        T["old"][name] = old
        mine = make(old)
        mine.__module__, mine.__name__ = module.__name__, old.__name__
        if hasattr(mine, "__qualname__"):
            mine.__qualname__ = mine.__name__
        setattr(module, name, mine)

    def plain(text):
        """A line as the player reads it, without its commands."""
        try:
            text = renpy.substitute(text)
        except Exception:
            pass
        text = re.sub(r"\{(?:w|p|nw|fast)[^}]*\}", " ", u"%s" % (text,))
        text = re.sub(r"\{rt\}.*?\{/rt\}|\{#[^}]*\}|(?<!\{)\{[^{}]*\}", "", text)
        return re.sub(r"\s+", " ", text.replace("{{", "{").replace("[[", "[")).strip()

    # Back -------------------------------------------------------------------------------

    def ahead(node):
        """The line or choice that comes from here on, or None when it cannot be told."""
        ast, find = engine().ast, engine().game.script.namemap.get
        for _ in range(40):
            if isinstance(node, ast.Say):
                return new(who=name_of(node.who) if node.who else "", what=plain(node.what), choices=())
            if isinstance(node, ast.Menu):
                return new(who="", what="", choices=one(plain(i[0]) for i in node.items if i[2] is not None))
            if node is None or isinstance(node, (ast.If, ast.While, ast.UserStatement)):
                return None
            if isinstance(node, ast.Translate):
                node = (node.block or (node.next,))[0]
            elif isinstance(node, (ast.Jump, ast.Call)):
                node = None if node.expression else find(node.target if isinstance(node, ast.Jump) else node.label)
            else:
                node = node.next

    def remember(line):
        """What is on the screen belongs to the newest step."""
        log = engine().game.log
        if line and log.current is not None:
            T["said"][builtins.id(log.current)] = line
            if len(T["said"]) > 500:
                there = builtins.set(builtins.id(i) for i in log.log)
                for i in many(T["said"]):
                    if i not in there:
                        del T["said"][i]

    def places():
        """(steps, what was there) for each place the game can go back to, newest first.
        Only these, because Ren'Py stops with an error when it is sent back too far."""
        eng, n = engine(), 0
        for step in reversed(eng.game.log.log):
            if step.hard_checkpoint:
                n += 1
                if eng.game.script.has_label(step.context.current):
                    yield n, T["said"].get(builtins.id(step)) or ahead(eng.game.script.lookup(step.context.current)) or new(who="", what="", choices=())

    def back(count=1, choice=False, close=True):
        """Goes back that many lines, or to the last choice."""
        eng = engine()
        if len(eng.game.contexts) > 1:
            return note("Close the game's own menu first")
        found = [i[0] for i in places() if not choice or i[1]["choices"]]
        if not found:
            return note("There is nothing to go back to yet")
        # Forced, because many games turn it off.
        link.later(lambda: renpy.rollback(force=True, checkpoints=found[min(count, len(found)) - 1]), close=close)

    def talking():
        """Whether the BACK button is of use now."""
        eng = engine()
        if setting("no back") or not link.running() or len(eng.game.contexts) > 1:
            return False
        node = eng.game.script.namemap.get(eng.game.context().current)
        return isinstance(node, (eng.ast.Say, eng.ast.Menu)) or builtins.any(renpy.get_screen(i) for i in ("say", "nvl", "choice"))

    def name_of(who):
        try:
            who = engine().ast.eval_who(who)
        except Exception:
            pass
        who = getattr(who, "name", who)
        return plain(who)[:60] if isinstance(who, link.TEXT) else ""

    def view_back():
        rows = [
            row("Go back", "Undoes everything since then, as if you had not played it", buttons=(
                button("1 line", ("t:rewind", 1)), button("5 lines", ("t:rewind", 5)), button("20 lines", ("t:rewind", 20)), button("Last choice", ("t:rewind", 1, True)))),
            row("BACK button in the game", "At the top left while somebody talks", buttons=(button("Off" if setting("no back") else "On", ("t:switch", "no back"), on=not setting("no back")),)),
        ]
        for n, (steps, said) in enumerate(places()):
            if n == 40:
                break
            who, what = ("Choice", " / ".join(said["choices"])) if said["choices"] else (said["who"], said["what"] or "Something you clicked")
            rows.append(row(who or what[:300], what[:300] if who else "", buttons=(button("Go back here", ("t:rewind", n + 1)),)))
        rows.append(row("It also works in games that do not let you go back. Pictures and endings you have unlocked stay unlocked.", kind="dim"))
        return rows

    # Choices ----------------------------------------------------------------------------

    CHANGE = re.compile(r"^\s*([A-Za-z_][\w.]*(?:\[[^\]]*\][\w.]*)*)\s*(\+=|-=|\*=|=)\s*([^=].*?)\s*;?\s*$")
    CALL = re.compile(r"^\s*([A-Za-z_][\w.]*)\((.*)\)\s*;?\s*$")
    DOES = re.compile(r"(?i)add|give|gain|lose|remove|change|incr|decr|set|unlock|append|raise|lower|mood|love|relation|point|stat")
    DULL = re.compile(r"(?i)^(renpy|ui|config|gui|style|_|quick_menu|nvl)|(^|\.)(_|window|mouse_)")
    COMPARE = re.compile(r"([A-Za-z_][\w.]*(?:\[[^\]]*\][\w.]*)*)\s*(>=|<=|==|!=|>|<)\s*(-?\d+(?:\.\d+)?)")

    def nice(name):
        """"states.her_mood" is "her mood"."""
        name = re.sub(r"\[\s*[\"']?([^\]\"']*)[\"']?\s*\]", r".\1", name)
        parts = [i for i in name.split(".") if i and i not in ("store", "persistent", "self")]
        return " ".join(parts[-2:]).replace("_", " ").strip() or name

    def change_text(source):
        """What a line of Python does to the game, or None."""
        source = source.split(" #")[0]
        found = CHANGE.match(source)
        if found:
            name, sign, value = found.groups()
            if DULL.search(name):
                return None
            if sign in ("+=", "-="):
                return u"%s %s%s" % (nice(name), "+" if sign == "+=" else u"\u2212", value[:24])
            if sign == "*=":
                return u"%s x %s" % (nice(name), value[:24])
            return u"%s: %s" % (nice(name), {"True": "On", "False": "Off"}.get(value, value.strip("\"'")[:24]))
        found = CALL.match(source)
        if found and DOES.search(found.group(1)) and not DULL.search(found.group(1)):
            return u"%s (%s)" % (nice(found.group(1)), found.group(2)[:36].replace('"', "").replace("'", ""))
        return None

    def effects(block, far=3, left=None):
        """What the statements after a choice change, also a few scenes further on
        until the next choice. Returns the texts, and the scene it goes to."""
        eng, found, goes = engine(), many(), None
        left = left if left is not None else [250]
        for node in block or ():
            left[0] -= 1
            if left[0] < 0:
                break
            if isinstance(node, eng.ast.Python):
                for line in (getattr(node.code, "source", None) or "").split("\n"):
                    text = change_text(line)
                    if text and text not in found:
                        found.append(text)
            elif isinstance(node, eng.ast.If):
                for _, inner in node.entries:
                    found += [i for i in effects(inner, 0, left)[0] if i not in found]
            elif isinstance(node, eng.ast.Menu):
                break
            elif isinstance(node, (eng.ast.Jump, eng.ast.Call)) and not getattr(node, "expression", False):
                target = node.target if isinstance(node, eng.ast.Jump) else node.label
                goes = goes or target
                if far:
                    try:
                        more = effects(eng.game.script.lookup(target).block, far - 1, left)[0]
                    except Exception:
                        more = ()
                    found += [i for i in more if i not in found]
                if isinstance(node, eng.ast.Jump):
                    break
        return found, goes

    def value_of(name):
        try:
            value = engine().python.py_eval(name)
            return value if isinstance(value, link.SIMPLE) else None
        except Exception:
            return None

    def needs(condition):
        """A condition with the values as they are now."""
        def fill(found):
            now = value_of(found.group(1))
            sign = {">=": u"\u2265", "<=": u"\u2264", "==": "=", "!=": u"\u2260"}.get(found.group(2), found.group(2))
            return u"%s %s %s%s" % (nice(found.group(1)), sign, found.group(3), "" if now is None else u" (now %s)" % link.shown(now))
        return COMPARE.sub(fill, u"%s" % (condition,)).replace(" == True", "")[:200]

    def open_now(condition):
        if condition in (None, "True"):
            return True
        try:
            return builtins.bool(engine().python.py_eval(condition))
        except Exception:
            return False

    def menu_now():
        """The choice that is on the screen, or None."""
        eng = engine()
        for context in reversed(eng.game.contexts):
            try:
                node = eng.game.script.lookup(context.current)
            except Exception:
                continue
            if isinstance(node, eng.ast.Menu):
                return node
        return None

    def view_choices():
        rows = [switch_row("Show it in the game", "Writes what each answer changes next to the answer", "hints")]
        menu = menu_now()
        if menu is None:
            rows.append(row("No choice on the screen", "When the game asks you something, you see here what each answer does.", kind="dim"))
            return rows
        for item in menu.items:
            label, condition, block = item[0], item[1], item[2]
            if block is None:
                continue
            found, goes = effects(block)
            free = open_now(condition)
            about = ", ".join(found[:8]) or "Changes no value that can be seen from here"
            if goes:
                about += u"\n\u2192 %s" % goes.replace("_", " ")
            if condition not in (None, "True"):
                about += u"\n%s: %s" % ("Open because" if free else "Needs", needs(condition))
            rows.append(row(plain(label), about, "" if free else "Locked"))
        rows.append(row("It sees what happens right after the answer. What a story does much later is not shown.", kind="dim"))
        return rows

    def with_hints(show_screen):
        def show(*args, **kwargs):
            try:
                items = kwargs.get("items")
                if setting("hints") and items and hasattr(items[0], "caption"):
                    kwargs["items"] = hinted(items)
            except Exception:
                traceback.print_exc()
            return show_screen(*args, **kwargs)
        return show

    def hinted(items):
        menu, done = menu_now(), many()
        for entry in items:
            value = getattr(entry.action, "value", None)
            value = getattr(value, "value", value)
            if menu is None or not isinstance(value, builtins.int) or not 0 <= value < len(menu.items) or menu.items[value][2] is None:
                done.append(entry)
                continue
            text = ", ".join(effects(menu.items[value][2])[0][:4])
            if not text:
                done.append(entry)
                continue
            caption = u"%s {size=-6}(%s){/size}" % (entry.caption, text.replace("{", "{{").replace("[", "[["))
            # Old screens read it as a tuple, newer ones by its names.
            copy = type(entry)((caption,) + one(entry)[1:])
            copy.__dict__.update(entry.__dict__)
            copy.caption = caption
            done.append(copy)
        return type(items)(done) if isinstance(items, builtins.list) else done

    # Scenes -----------------------------------------------------------------------------

    SYSTEM = ("start", "splashscreen", "main_menu", "main_menu_screen", "before_main_menu", "after_load", "after_warp", "quit", "hide_windows", "confirm_quit")

    def read_story():
        """Notes for each scene what leads to it. A generator, so that it can be
        done in small pieces while the game goes on."""
        eng = engine()
        story = new(files=new(), ways=new())
        labels = many()
        for node in many(eng.game.script.namemap.values()):
            if not isinstance(node, eng.ast.Label):
                continue
            name = getattr(node, "_name", None) or node.name
            if not isinstance(name, link.TEXT):
                continue
            file = node.filename.replace("\\", "/")
            if name.startswith("_") or name in SYSTEM or name.startswith("rt_") or "renpytools" in file or file.startswith("renpy/"):
                continue
            labels.append((name, node))
            file = re.sub(r"\.rpyc?$", "", file.split("game/", 1)[-1])
            story["files"].setdefault(file, many()).append((node.linenumber, name))
        for found in story["files"].values():
            found.sort()
        for n, (name, label) in enumerate(labels):
            todo = [(label.block, ())]
            while todo:
                block, needed = todo.pop()
                for node in block or ():
                    if isinstance(node, eng.ast.If):
                        for condition, inner in node.entries:
                            todo.append((inner, needed + ((condition, None),) if condition != "True" else needed))
                    elif isinstance(node, eng.ast.Menu):
                        for item in node.items:
                            if item[2] is not None:
                                todo.append((item[2], needed + ((item[1], item[0]),)))
                    elif isinstance(node, eng.ast.While):
                        todo.append((node.block, needed))
                    elif isinstance(node, (eng.ast.Jump, eng.ast.Call)) and not getattr(node, "expression", False):
                        target = node.target if isinstance(node, eng.ast.Jump) else node.label
                        ways = story["ways"].setdefault(target, many())
                        if len(ways) < 3:
                            ways.append((name, needed[-3:]))
            if n % 20 == 0:
                T["share"] = n / builtins.float(len(labels) or 1)
                yield None
        T["story"] = story

    def read_more():
        end = time.time() + 0.008
        try:
            while time.time() < end:
                next(T["reading"])
        except StopIteration:
            T["reading"] = None

    def seen(name):
        try:
            return T["old"].get("seen_label", renpy.seen_label)(name)
        except Exception:
            return False

    def way_text(name):
        """What leads to a scene, in words."""
        said = many()
        for before, needed in T["story"]["ways"].get(name, ())[:2]:
            text = u"After %s" % before.replace("_", " ")
            for condition, choice in needed:
                if choice:
                    text += u", choose \"%s\"" % plain(choice)[:60]
                if condition not in (None, "True"):
                    text += u", needs %s" % needs(condition)
            said.append(text)
        return "\n".join(said) or "Started from a place, a button or the calendar"

    def view_scenes():
        if store._in_replay:
            return [row("You are watching a scene", "Nothing in it counts for your game.", buttons=(button("Stop", ("t:stop",)),))]
        if T["story"] is None:
            if T["reading"] is None:
                T["reading"] = read_story()
            return [row("Reading the story: %d%%" % builtins.int(100 * T["share"]), kind="dim")]
        files = T["story"]["files"]
        if T["file"] in files:
            names = [name for _, name in files[T["file"]] if not seen(name)]
            rows = [row(T["file"], "%d scenes you have not seen" % len(names), kind="head", buttons=(button("Back", ("t:file", None)),))]
            for name in names[T["more"]:T["more"] + 40]:
                rows.append(row(name.replace("_", " "), way_text(name), buttons=(
                    button("Watch", ("t:watch", name), ask="Watch this scene now? It may tell you things you have not reached yet, and it can look wrong without what comes before it. Your game stays as it is."),)))
            turn = many()
            if T["more"]:
                turn.append(button("Previous", ("t:more", -40)))
            if T["more"] + 40 < len(names):
                turn.append(button("Next", ("t:more", 40)))
            if turn:
                rows.append(row(buttons=turn))
            return rows
        total = sum(len(i) for i in files.values())
        rows = many()
        have = 0
        for file in sorted(files, key=lambda i: i.lower()):
            count = sum(1 for _, name in files[file] if seen(name))
            have += count
            if count < len(files[file]):
                rows.append(row(file, "%d of %d seen" % (count, len(files[file])), buttons=(button("Open", ("t:file", file)),)))
        return [row("You have seen %d of %d scenes" % (have, total), "The names come from the people who made the game. Some are parts of a scene, or not finished yet.", kind="head")] + rows

    def open_file(file):
        T["file"], T["more"] = file, 0

    def turn_page(by):
        T["more"] = max(0, T["more"] + by)

    def watch(name):
        """As a replay: Ren'Py puts everything back afterwards."""
        now = link.stores()["store"]
        scope = new((k, now[k]) for k in many(getattr(now, "ever_been_changed", ())) if k in now and not k.startswith("_") and isinstance(now[k], link.SIMPLE))
        link.later(lambda: renpy.call_replay(name, scope))

    def stop_watching():
        link.later(renpy.end_replay, close=False)

    # Gallery ----------------------------------------------------------------------------

    OPENS = re.compile(r"(?i)galler|unlock|(^|_)cg|replay|scene|memor|album|pictur|photo|image|seen|ending|extra|bonus")
    # What people pay for, or have to confirm, stays as it is.
    PAID = re.compile(r"(?i)patch|patre|dlc|premium|paid|passw|code|vip|support|demo|version|update|news|url|age|adult|warn|skip|review")

    def always_true(old):
        def ask(*args, **kwargs):
            return True if setting("gallery") else old(*args, **kwargs)
        return ask

    def closed_doors():
        """Switches of the game that look like pictures or scenes still to be opened."""
        found = many()
        for name, value in sorted(vars(persistent).items()):
            if name.startswith("_") or "renpytools" in name or name.startswith("live_") or PAID.search(name):
                continue
            if value is False and OPENS.search(name):
                found.append(("store", "persistent", name))
            elif isinstance(value, builtins.dict) and OPENS.search(name):
                found += [("store", "persistent", name, k) for k, v in sorted(value.items(), key=lambda i: "%s" % (i[0],)) if v is False and isinstance(k, link.TEXT + (builtins.int,)) and not PAID.search("%s" % (k,))]
        return found

    def view_gallery():
        rows = [switch_row("Open everything in the gallery", "For galleries that work the usual way of Ren'Py. Turn it off before you play on: some stories ask the same question.", "gallery")]
        doors = closed_doors()
        if doors:
            rows.append(row("The game's own switches", "%d of them look like pictures, scenes or endings that are still closed" % len(doors), kind="head", buttons=(
                button("Open all", ("t:doors",), ask="Turn all %d on? Undo turns them off again, until you close the game." % len(doors)),)))
            for path in doors[:60]:
                rows.append(row(nice(link.path_name(path[1:])), buttons=(button("Off", ("flip", path, "%s" % (path[-1],))),)))
        else:
            rows.append(row("No closed switches found. If the gallery is still closed, the game keeps it in its own way.", kind="dim"))
        return rows

    def open_doors():
        doors = closed_doors()

        def put(value):
            for path in doors:
                try:
                    link.write(path, value)
                except Exception:
                    pass

        put(True)
        link.remember(lambda: put(False), "The switches are off again")
        note("%d switches are on" % len(doors))

    # Time machine -------------------------------------------------------------------------

    SLOT, SLOTS = "renpytools-", 12

    def moments():
        """(time, slot), newest first."""
        found = many()
        for n in range(1, SLOTS + 1):
            slot = SLOT + "%d" % n
            when = renpy.slot_mtime(slot) if renpy.can_load(slot) else None
            if when:
                found.append((when, slot))
        found.sort(reverse=True)
        return found

    def may_save():
        eng = engine()
        return link.running() and len(eng.game.contexts) == 1 and not config.skipping and not eng.game.after_rollback and not renpy.in_rollback() \
            and not T["busy"] and eng.loadsave.autosave_not_running.is_set() and not renpy.is_init_phase()

    def save_moment():
        """In the background, the same way as Ren'Py's own autosave. Takes the
        place of the oldest moment, but never of the one to go back to."""
        eng = engine()
        have = [i for i in moments() if i[1] != T["spare"]]
        used = builtins.set(i[1] for i in have) | builtins.set((T["spare"],))
        free = [SLOT + "%d" % n for n in range(1, SLOTS + 1) if SLOT + "%d" % n not in used]
        slot = free[0] if free else have[-1][1]
        name = u"%s" % (getattr(store, "save_name", "") or "")

        def work():
            try:
                renpy.take_screenshot(background=True)
                eng.loadsave.save(slot, extra_info=name, mutate_flag=True)
                T["due"], T["want"] = time.time() + 60 * (setting("time") or 5), False
            except Exception as e:
                # The game was busy, or changed something at the same moment. Tried again soon.
                print("renpytools: moment not saved yet: %s %s" % (type(e).__name__, e))
                T["due"] = time.time() + 2
            finally:
                T["busy"] = False
                eng.loadsave.autosave_not_running.set()

        T["busy"] = True
        eng.loadsave.autosave_not_running.clear()
        thread = threading.Thread(target=work)
        thread.daemon = True
        thread.start()

    def small_picture(slot, when):
        """The picture in a save, made smaller, as text. Kept, because the panel asks often."""
        have = T["thumbs"].get(slot)
        if have and have[0] == when:
            return have[1]
        text = None
        try:
            import pygame_sdl2 as pygame
            path = os.path.join(config.savedir, slot + engine().savegame_suffix)
            with zipfile.ZipFile(path) as save:
                picture = pygame.image.load(io.BytesIO(save.read("screenshot.png")), "x.png")
            wide = 160
            size = (wide, max(1, wide * picture.get_height() // max(1, picture.get_width())))
            out = io.BytesIO()
            engine().display.module.save_png(pygame.transform.smoothscale(picture, size), out, 6)
            text = base64.b64encode(out.getvalue()).decode("ascii")
        except Exception as e:
            print("renpytools: no picture: %s" % (e,))
        T["thumbs"][slot] = (when, text)
        return text

    def ago(when):
        minutes = builtins.int((time.time() - when) / 60)
        if minutes < 1:
            return "Just now"
        if minutes < 60:
            return "%d min ago" % minutes
        if minutes < 1440:
            return "%d h ago" % (minutes // 60)
        return "%d days ago" % (minutes // 1440)

    def view_time():
        now = setting("time")
        rows = [row("Save by itself", "Keeps the last %d moments, apart from your own saves" % SLOTS, buttons=[
            button("Off" if not i else "%d min" % i, ("t:every", i), on=(now or 0) == i) for i in (0, 2, 5, 10, 20)])]
        if link.running():
            rows.append(row("Save this moment", buttons=(button("Save", ("t:moment",), off=T["want"]),)))
        for when, slot in moments():
            said = (renpy.slot_json(slot) or new()).get("_save_name") or ""
            rows.append(new(row(ago(when), u"%s  %s" % (time.strftime("%Y-%m-%d %H:%M", time.localtime(when)), plain(said)[:80]), buttons=(
                button("Go back", ("t:back", slot), ask="Go back to this moment? Where you are now is saved first."),)), picture=small_picture(slot, when)))
        return rows

    def set_every(minutes):
        put_setting("time", minutes or None)
        T["due"] = time.time() + 3
        note("Saves every %d minutes" % minutes if minutes else "Off")

    def moment():
        T["want"], T["due"] = True, 0.0
        note("It is saved as soon as the game lets it, mostly right away")

    def go_back(slot):
        """Saves the place where the player is now first."""
        T["want"], T["due"], T["spare"] = link.running(), 0.0, slot
        end = time.time() + 10

        def load():
            # The picture for the save is taken by the main thread, so it must not wait here.
            if T["want"] and time.time() < end:
                return
            good = not T["want"]
            T["want"], T["spare"], T["then"] = False, None, None
            if good:
                renpy.load(slot)
            renpy.notify("This place could not be saved right now, so nothing was changed.")

        T["then"] = load
        link.S["close"] = True

    # Reading ------------------------------------------------------------------------------

    def prefs():
        return store._preferences

    def prefer(name, value):
        renpy.run(store.Preference(name, value))

    def view_look():
        now, rows = prefs(), many()
        if hasattr(now, "font_size"):
            size = now.font_size or 1.0
            rows.append(row("Text size", value="%d%%" % builtins.round(100 * size), buttons=(
                button(u"A\u2212", ("t:size", -0.1), off=size < 0.75), button("A+", ("t:size", 0.1), off=size > 1.95))))
            rows.append(row("Font", "For games with a font that is hard to read", buttons=[
                button(label, ("t:font", name), on=now.font_transform == name) for name, label in ((None, "The game's"), ("dejavusans", "Clear"), ("opendyslexic", "OpenDyslexic"))]))
            rows.append(row("Space between lines", buttons=[
                button("%d%%" % builtins.round(100 * i), ("t:lines", i), on=abs((now.font_line_spacing or 1.0) - i) < 0.01) for i in (1.0, 1.2, 1.5)]))
        if hasattr(now, "high_contrast"):
            rows.append(row("White text with a dark edge", buttons=(button("On" if now.high_contrast else "Off", ("t:contrast",), on=now.high_contrast),)))
        rows.append(switch_row("Darker text box", "Makes the box behind the text almost black", "dark"))
        rows.append(switch_row("Skip faster", "When you skip lines, they go by much quicker", "fast"))
        rows.append(row("Skip lines you have not read too", buttons=(button("On" if now.skip_unseen else "Off", ("t:unread",), on=now.skip_unseen),)))
        rows.append(row("Keep skipping after a choice", buttons=(button("On" if now.skip_after_choices else "Off", ("t:after",), on=now.skip_after_choices),)))
        return rows

    def set_size(by):
        prefer("font size", builtins.round(max(0.7, min(2.0, (prefs().font_size or 1.0) + by)), 2))

    def set_dark(on):
        """Adds one line to the styles of the text box, and takes the same one out again."""
        eng = engine()
        for style, added in T["dark"]:
            if added in style.properties:
                style.properties.remove(added)
        T["dark"] = ()
        if on:
            done = many()
            for name in ("window", "say_window", "nvl_window"):
                if eng.style.style_exists(name) if hasattr(eng.style, "style_exists") else (name,) in eng.style.styles:
                    style = eng.style.get_style(name)
                    # The engine wants a real dict here, and in Ren'Py 7 "builtins" has one of its own.
                    added = type(vars(os))(background=store.Solid("#0a0a0ae6"))
                    style.properties.append(added)
                    done.append((style, added))
            T["dark"] = one(done)
        eng.style.rebuild()
        renpy.restart_interaction()

    # Speed --------------------------------------------------------------------------------

    CACHE = 120  # MB

    def cache():
        eng = engine()
        return getattr(eng.display.im, "cache", None)

    def view_speed():
        rows = [switch_row("Smooth mode", "For games that are slow or get warm: no fades, simpler movements, 30 pictures a second, and less memory for pictures", "smooth")]
        have = cache()
        if have is not None and hasattr(have, "get_total_size"):
            rows.append(row("Pictures in memory", "They come back by themselves when the game needs them", "%d MB" % (4 * have.get_total_size() // (1 << 20)), buttons=(button("Clear", ("t:free",)),)))
        return rows

    def set_smooth(on):
        """Remembers what was there before, also over a restart."""
        eng, now, have = engine(), prefs(), cache()
        before = setting("smooth before")
        if on:
            if before is None:
                put_setting("smooth before", (now.transitions, now.gl_framerate, now.gl_powersave))
            now.transitions, now.gl_framerate, now.gl_powersave = 0, 30, True
            if have is not None:
                T["old"].setdefault("cache", have.cache_limit)
                have.cache_limit = min(have.cache_limit, CACHE * (1 << 20) // 4)
        else:
            if before is not None:
                now.transitions, now.gl_framerate, now.gl_powersave = before
                put_setting("smooth before", None)
            if have is not None and "cache" in T["old"]:
                have.cache_limit = T["old"]["cache"]
        eng.game.less_updates = builtins.bool(on)

    def set_fast(on):
        eng = engine()
        T["old"].setdefault("skip", eng.config.skip_delay)
        eng.config.skip_delay = 5 if on else T["old"]["skip"]

    def apply():
        """Everything that does not last over a restart of the game."""
        T["applied"] = True
        for name, do in (("dark", set_dark), ("smooth", set_smooth), ("fast", set_fast)):
            if setting(name):
                try:
                    do(True)
                except Exception:
                    traceback.print_exc()
                    put_setting(name, None)

    def flip(name):
        switch(name)
        if name == "no back":
            note("Off" if setting(name) else "On, in every save, until you turn it off")
        if name in ("dark", "smooth", "fast"):
            new(dark=set_dark, smooth=set_smooth, fast=set_fast)[name](setting(name))
        if name in ("dark", "gallery", "hints", "no back"):
            renpy.restart_interaction()

    # Translations ---------------------------------------------------------------------------
    #
    # The app makes them and shows them over the game, because the fonts of games
    # do not have the letters of every language. Only the line goes to the app.

    LANGUAGES = (("ar", u"\u0627\u0644\u0639\u0631\u0628\u064a\u0629"), ("de", "Deutsch"), ("es", u"Espa\u00f1ol"), ("fr", u"Fran\u00e7ais"),
        ("id", "Bahasa Indonesia"), ("pt", u"Portugu\u00eas (Brasil)"), ("ru", u"\u0420\u0443\u0441\u0441\u043a\u0438\u0439"), ("zh", u"\u7b80\u4f53\u4e2d\u6587"))

    def view_translate():
        have, now = link.S["about"].get("languages") or (), setting("translate")
        rows = [row("Shows each line in your language over the game. The app translates on this device: nothing is sent anywhere.", kind="dim"),
            row("Off", buttons=(button("On" if not now else "Turn off", ("t:translate", None), on=not now),))]
        for code, name in LANGUAGES:
            rows.append(row(name, "" if code in have else "Not downloaded yet. Open Renpy Tools, then Settings, then Translator.", buttons=(
                button("On" if now == code else "Use", ("t:translate", code), on=now == code, off=code not in have),)))
        rows.append(row("Where", buttons=[button(label, ("t:where", name), on=(setting("where") or "top") == name) for name, label in (("top", "Top"), ("bottom", "Bottom"))]))
        rows.append(row("It is a small translator that knows short sentences best. Slang and jokes often come out wrong.", kind="dim"))
        return rows

    def current_line():
        """Who says what right now, or the answers to choose from."""
        menu = menu_now()
        said = new(who="", what="", choices=())
        if menu is not None:
            said["choices"] = one(plain(i[0]) for i in menu.items if i[2] is not None and open_now(i[1]))[:12]
        if renpy.get_screen("say") or renpy.get_screen("nvl"):
            if store._last_say_what:
                said["what"], said["who"] = plain(store._last_say_what)[:1000], name_of(store._last_say_who)
        return said if said["what"] or said["choices"] else None

    # Pictures -------------------------------------------------------------------------------

    TALK = ("say", "nvl", "choice", "nvl_choice", "quick_menu", "input", "notify", "skip_indicator", "ctc", "afm_indicator")

    def view_picture():
        return [
            row("Save the picture", "Only the scene, without the text box and buttons", buttons=(button("Save", ("t:picture", True)),)),
            row("Save the whole screen", "The way you see it now", buttons=(button("Save", ("t:picture", False)),)),
            row("You find them in the folder Pictures, under Renpy Tools.", kind="dim"),
        ]

    def picture(clean):
        eng = engine()
        interface = eng.display.interface
        tree = interface.surftree
        if clean:
            lists = eng.game.context().scene_lists
            hidden = builtins.set(TALK) | builtins.set(i for i in config.overlay_screens if isinstance(i, link.TEXT) and "menu" in i)

            def stays(entry):
                name = getattr(entry.displayable, "screen_name", None)
                return name is None or not (name[0] in hidden or name[0].startswith(("live_voices", "renpytools_")))

            kept = new((layer, lists.layers[layer]) for layer in lists.layers)
            try:
                for layer in kept:
                    if layer in ("transient",):
                        lists.layers[layer] = type(kept[layer])()
                    elif layer != "master":
                        lists.layers[layer] = type(kept[layer])(i for i in kept[layer] if stays(i))
                scene = interface.compute_scene(lists)[None]
                began = getattr(interface, "interact_time", None) or getattr(interface, "frame_time", 0)
                tree = eng.display.render.render(scene, config.screen_width, config.screen_height, max(0, getattr(interface, "frame_time", 0) - began), 0)
            finally:
                for layer in kept:
                    lists.layers[layer] = kept[layer]
        surface = eng.display.draw.screenshot(tree)
        folder = link.S["about"].get("pictures") or os.path.join(os.environ.get("ANDROID_PUBLIC") or config.basedir, "renpytools_pictures")
        if not os.path.isdir(folder):
            os.makedirs(folder)
        name = u"%s %s.png" % (re.sub(r"[^\w .-]", "", config.name or "game", flags=re.U).strip() or "game", time.strftime("%Y-%m-%d %H.%M.%S"))
        eng.display.scale.image_save_unscaled(surface, os.path.join(folder, name))
        if not link.S["about"].get("pictures"):
            # The app takes it from here and puts it with the user's pictures.
            T["pictures"] += (u"renpytools_pictures/" + name,)
        interface.force_redraw = True
        note("Saved: %s" % name)

    def picture_taken(name):
        """The app has put it with the user's pictures."""
        T["pictures"] = one(i for i in T["pictures"] if i != name)

    # All together ---------------------------------------------------------------------------

    VIEWS = new(choices=view_choices, scenes=view_scenes, gallery=view_gallery, time=view_time, look=view_look, speed=view_speed, translate=view_translate, picture=view_picture)

    def view():
        pages = [i for i in PAGES if link.running() or i[0] in ALWAYS or i[0] == "scenes" and store._in_replay]
        # Only an app that can translate says which languages it has.
        pages = [i for i in pages if i[0] != "translate" or link.S["about"].get("languages")]
        now = T["page"] if T["page"] in [i[0] for i in pages] else pages[0][0]
        rows = [row(buttons=[button(label, ("t:page", key), on=key == now) for key, label in pages])]
        try:
            return rows + many(VIEWS[now]())
        except Exception as e:
            traceback.print_exc()
            return rows + [row("This tool does not work in this game", "%s" % (e,), kind="dim")]

    def set_page(name):
        T["page"], T["file"], T["more"] = name, None, 0

    def free():
        renpy.free_memory()
        note("Cleared")

    def set_translate(code):
        put_setting("translate", code)
        T["line"] = None

    ACTIONS = new(
        page=set_page, switch=flip, file=open_file, more=turn_page, watch=watch, stop=stop_watching, doors=open_doors,
        rewind=back, every=set_every, moment=moment, back=go_back, size=set_size, free=free, translate=set_translate, picture=picture,
        font=lambda name: prefer("font transform", name), lines=lambda value: prefer("font line spacing", value),
        contrast=lambda: prefer("high contrast text", "disable" if prefs().high_contrast else "enable"),
        unread=lambda: setattr(prefs(), "skip_unseen", not prefs().skip_unseen),
        after=lambda: setattr(prefs(), "skip_after_choices", not prefs().skip_after_choices),
        where=lambda name: put_setting("where", name),
    )

    def tick():
        """Runs a few times a second on the main thread, also in the main menu."""
        if not T["applied"] and link.S["begun"]:
            apply()
        if T["reading"] is not None:
            read_more()
        if T["then"]:
            T["then"]()
        if T["busy"]:
            # The picture is only taken when something is drawn.
            engine().display.interface.force_redraw = True
        if (T["want"] or setting("time")) and time.time() > T["due"] and link.running():
            if not T["due"] and not T["want"]:
                T["due"] = time.time() + 60 * setting("time")
            elif may_save():
                save_moment()
        line = current_line() if link.running() else None
        remember(line)
        T["line"] = line if setting("translate") else None

    def report():
        """What the app has to know apart from the panel."""
        said = new()
        if T["line"]:
            said["line"] = new(T["line"], language=setting("translate"), where=setting("where") or "top")
        if T["pictures"]:
            said["pictures"] = T["pictures"]
        return said

    link.S["tools"] = new(view=view, back=view_back, actions=ACTIONS, tick=tick, report=report)
    link.COMMANDS["picture_taken"] = picture_taken
    wrap(engine().exports, "show_screen", with_hints)
    for name in ("seen_label", "seen_image", "seen_audio"):
        wrap(engine().exports, name, always_true)

    def z(size):
        """Sizes are for a screen 600 high; games are drawn at many sizes."""
        return builtins.int(round(size * max(0.8, config.screen_height / 600.0)))

    # Made here, because some games put off what style statements say until after this.
    for name, looks in (
        ("renpytools_back", new(background="#1b2430cc", hover_background="#2f4058e6", xpadding=z(14), ypadding=z(9))),
        ("renpytools_back_text", new(font="DejaVuSans.ttf", color="#ffffff", outlines=[], size=z(17))),
    ):
        setattr(store.style, name, store.Style("default"))
        for key, value in looks.items():
            setattr(getattr(store.style, name), key, value)
    config.overlay_screens.append("renpytools_back")

# Names renpytools_tools directly: what a screen is given goes into saves, which would then need this file.
# It is right above the buttons of the voices.
screen renpytools_back():
    zorder 1000
    if renpytools_tools.talking():
        button:
            style "renpytools_back"
            anchor (0.0, 1.0) pos (0.01, 0.12) yoffset -renpytools_tools.z(8)
            action Function(renpytools_tools.back)
            text "BACK" style "renpytools_back_text"
