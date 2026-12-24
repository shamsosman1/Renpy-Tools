# Live Editor for Summertime Saga 21.0 (built against 21.0.0-wip.8648)
# Changes money, stats, items, time, places and story state while the game runs,
# and finds characters: where they are now, how to get there and when they move.
#
# Install: put this file in the game's external "game" folder:
#   Android/data/com.kompasproductions.summertimesaga/files/game/
# Remove: delete this file and the .rpyc file next to it.

init 999 python in live_editor:

    import builtins
    import re
    import types
    from store import config, persistent, renpy

    # Plain Python containers are used on purpose. The {} and [] of a .rpy file
    # take part in rollback and can end up inside save files. These do not, so
    # saves still load after the mod is removed.
    #
    # For the same reason no screen may keep this module or S in a variable, and
    # screens use live_editor.S directly. Ren'Py writes the variables of a shown
    # screen into the save, and the undo steps in S cannot be saved.

    # (attribute, label, highest value, quick-add amounts)
    FIELDS = (
        ("cash", "Cash", 999999999, (100, 1000, 10000)),
        ("bank", "Bank", 999999999, (100, 1000, 10000)),
        ("str", "Strength", 100, (1, 5, 10)),
        ("dex", "Dexterity", 100, (1, 5, 10)),
        ("int", "Intelligence", 100, (1, 5, 10)),
        ("chr", "Charm", 100, (1, 5, 10)),
    )
    BY_KEY = builtins.dict((f[0], f) for f in FIELDS)

    TABS = (("values", "Money", 200), ("items", "Items", 200), ("people", "People", 210), ("world", "Time & places", 300), ("story", "Story", 200))
    PARTS = (("quests", "Quests"), ("phone", "Contacts"), ("games", "Mini-games"), ("scenes", "Scenes"), ("baby", "Pregnancy"))

    # Shops and "nowhere". An item held by a character or placed by the story is
    # left alone, because moving it could undo a quest.
    STOCK = ("null", "gift_", "toy_", "store_", "comic_")

    # Storylines, named by the character they follow where the two differ.
    LINES = {
        "ano": "Main story", "bar": "barb", "bri": "bridget", "deb": "debbie",
        "dia": "diane", "ell": "Ella", "jen": "jenny", "jez": "jezzi",
        "jos": "josie", "jud": "judith", "kas": "kassy", "mar": "maria",
        "mel": "melody", "tin": "tina", "tor": "tori", "viv": "viv",
    }

    # Mini-games that start on their own. The others need details that only a
    # story scene supplies.
    GAMES = (
        ("altar", "Altar"), ("french", "French class"), ("keypad", "Keypad"), ("maze", "Maze"),
        ("paint", "Painting"), ("pushup", "Push-ups"), ("safe", "Safe"),
        ("scuffle", "Scuffle"), ("serum", "Serum"), ("vault", "Vault"), ("wrench", "Wrench"),
    )

    STAGES = (("normal", "None"), ("late", "Late"), ("bump", "Bump"), ("belly", "Belly"), ("post", "After"))
    BABIES = (("boy", "Boy"), ("girl", "Girl"), ("twins", "Twins"))

    S = types.SimpleNamespace(
        open=False,
        tab="values",
        part="quests",
        playing=False,
        page=0,
        key="cash",
        typed="",
        note="",
        locks=builtins.dict(),
        undo=builtins.list(),
        who=None,
        ahead=builtins.dict(),
    )

    def player():
        """The player object, or None when no game is running. Replays count as
        not running, because the game throws their values away afterwards."""
        if renpy.store.main_menu or renpy.store._in_replay:
            return None
        try:
            import saga
            who = saga.cast.anon
            who.cash
            return who
        except Exception:
            return None

    def read(key):
        who = player()
        return getattr(who, key, None) if who is not None else None

    def show(value):
        return "-" if value is None else "{:,}".format(value)

    def write(key, value):
        who = player()
        if who is None:
            return False
        setattr(who, key, value)
        # Without this, a change made in the middle of a scene is lost when the
        # game is saved and loaded.
        renpy.retain_after_load()
        return True

    def change(key, value):
        old = read(key)
        if old is None:
            S.note = "Load a game first."
            return
        value = max(0, min(int(value), BY_KEY[key][2]))
        S.typed = ""
        if value != old:
            put(key, value)
            remember(lambda: put(key, old), "%s back to %s" % (BY_KEY[key][1], show(old)))
        S.note = "%s: %s" % (BY_KEY[key][1], show(value))

    def put(key, value):
        """Writes a value and moves its lock, if it has one, along with it."""
        write(key, value)
        if key in S.locks:
            S.locks[key] = value

    def remember(fn, note):
        S.undo.append((fn, note))
        del S.undo[:-50]

    def add(key, amount):
        old = read(key)
        change(key, (old or 0) + amount)

    def set_typed():
        if S.typed:
            change(S.key, int(S.typed))
        else:
            S.note = "Type a number first."

    def press(digit):
        S.typed = (S.typed + digit).lstrip("0")[:9] or "0"

    def erase():
        S.typed = S.typed[:-1]

    def select(key):
        S.key = key
        S.typed = ""
        S.note = ""

    def undo():
        if not S.undo:
            S.note = "Nothing to undo."
            return
        fn, note = S.undo.pop()
        fn()
        S.note = note

    def toggle_lock(key):
        if key in S.locks:
            del S.locks[key]
            S.note = "%s unlocked" % BY_KEY[key][1]
            return
        value = read(key)
        if value is not None:
            S.locks[key] = value
            S.note = "%s locked at %s" % (BY_KEY[key][1], show(value))

    def toggle_open():
        S.open = not S.open
        S.typed = ""
        S.note = ""
        look_ahead()

    def set_tab(tab):
        S.tab = tab
        S.page = 0
        S.who = None
        S.typed = ""
        S.note = ""
        look_ahead()

    def set_part(part):
        S.part = part
        S.page = 0
        S.note = ""

    def paged(rows, size):
        """The rows on the current page, and the number of pages."""
        pages = max(1, (len(rows) + size - 1) // size)
        S.page = max(0, min(S.page, pages - 1))
        return rows[S.page * size:(S.page + 1) * size], pages

    def turn(step):
        S.page += step

    def title(thing):
        return renpy.substitute(thing.name or thing.ref)

    # Items ------------------------------------------------------------------

    def items():
        """(name, item, state) for things sold in shops. Vehicle keys are left
        out, since the dealership does more than hand over a key."""
        import saga
        rows = builtins.list()
        for item in saga.prop:
            if not getattr(item, "cost", 0) or item.ref.startswith("key_"):
                continue
            where = getattr(item, "where", None)
            if where is saga.cast.anon:
                state = "have"
            elif where is not None and where.ref.startswith(STOCK):
                state = "add"
            else:
                state = "used"
            rows.append((title(item), item, state))
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def give(item):
        import saga
        old = (item.where, item.when)

        def back():
            item.where, item.when = old
            renpy.retain_after_load()

        item.where = saga.cast.anon
        item.when = saga.time.now
        renpy.retain_after_load()
        remember(back, "%s removed" % title(item))
        S.note = "Added: %s" % title(item)

    # Places -----------------------------------------------------------------

    def places():
        """(name, place) for map locations that are still locked."""
        import saga
        rows = builtins.list(
            (title(i), i) for i in saga.sets if getattr(i, "hide", False)
        )
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def unlock(place):
        def back():
            place.hide = True
            renpy.retain_after_load()

        place.open()
        renpy.retain_after_load()
        remember(back, "%s locked again" % title(place))
        S.note = "Unlocked: %s" % title(place)

    # Time -------------------------------------------------------------------

    def clock():
        import saga
        return "Day %d, %s, %s" % (int(saga.time.date) + 1, saga.time.dow, saga.time.tod)

    def roaming():
        """True while walking around or using the phone, not during a scene."""
        import saga
        return (
            renpy.context_nesting_level() == 0
            and any(renpy.get_screen(i) is not None for i in ("nav", "use"))
            and not saga.event.more
        )

    def can_skip():
        """Only while walking around, because moving time inside a scene breaks
        it. Not at night either: the day ends with a sleep scene that only
        exists for the bedroom, and the game crashes anywhere else."""
        import saga
        return (
            saga.time.now % 4 != 3
            and roaming()
            and renpy.get_screen("nav") is not None
        )

    def skip():
        import saga
        clock = saga.time
        clock.tick(1)
        renpy.retain_after_load()
        S.open = False
        # tick() queues an event. The game's loop only looks at the queue after
        # the current screen returns an event, so hand it that same one.
        saga.event.queue.pop()
        renpy.end_interaction(
            builtins.dict(dow=clock.dow, skip=0, tick=clock.now, tod=clock.tod)
        )

    # People -----------------------------------------------------------------

    def is_place(thing):
        return thing is not None and getattr(thing, "ref", "null") != "null"

    def routes():
        """{place: the way there from the city map}, from the game's own room map."""
        import saga
        if ROUTES:
            return ROUTES
        for i in saga.sets:
            if i.ref.endswith("_main") and not is_place(getattr(i, "esc", None)):
                ROUTES[i] = (i,)
        # Doors the game leaves out of its own directions come last.
        for avoid in (saga.nav.exc, ()):
            queue = builtins.list(ROUTES)
            while queue:
                here = queue.pop(0)
                # The map marks some doors with True or None instead of a place.
                doors = [i for i in saga.nav.fwd.get(here, ()) if is_place(i) and i not in avoid]
                for i in sorted(doors, key=lambda i: i.ref):
                    if i not in ROUTES:
                        ROUTES[i] = ROUTES[here] + (i,)
                        queue.append(i)
        return ROUTES

    ROUTES = builtins.dict()
    NOWHERE = builtins.dict()

    def way(place):
        """The names on the way to a place, without repeats."""
        names = builtins.list()
        for i in routes().get(place) or (place,):
            # A lift panel is on the way too, but it is not a place.
            if isinstance(i, type(place)):
                name = title(i)
                floor = re.search("_hall([0-9])([ew]?)$", i.ref)
                if floor and name in ("Hall", "Concourse"):
                    name += " (floor %s%s)" % (floor.group(1), {"e": ", east", "w": ", west"}.get(floor.group(2), ""))
                if not names or names[-1] != name:
                    names.append(name)
        return names

    def building(place):
        """(building, room) as short as possible. The room can be empty."""
        names = way(place)
        if len(names) > 1:
            return names[0], names[-1]
        import saga
        owner = getattr(saga.cast, place.ref.split("_")[0], None)
        if place.ref.endswith("_main") or owner is None:
            return names[0], ""
        return "%s's home" % title(owner), names[0]

    def locked(place):
        """True while the building is not on the player's map yet."""
        return bool(getattr((routes().get(place) or (place,))[0], "hide", False))

    def now_at(who):
        """Where a character is right now, or None."""
        place = getattr(who, "where", None)
        return place if is_place(place) else None

    def people():
        """(name, character, place or None), without the player and without
        characters whose name the game still hides."""
        import saga
        rows = builtins.list()
        for who in saga.cast:
            name = title(who)
            if who is saga.cast.anon or not name[:1].isupper():
                continue
            place = now_at(who)
            if place is None and not getattr(who, "type", None) and who.ref not in regulars():
                continue
            rows.append((name, who, place))
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def movers():
        """(character, rule) for everyone the game moves around as time passes."""
        import saga
        now = saga.time
        values = builtins.dict(skip=0, tick=now.now, tod=now.tod, dow=now.dow)
        event = (frozenset(values), frozenset(values.items()))
        found = [i for i in saga.event.find(event) if i[0] == saga.logic.MOVE]
        for weight, who, event, rule, lock in found:
            names = getattr(rule, "_req", ())
            given = builtins.dict((k, v) for k, v in values.items() if k in names)
            if getattr(rule, "_ctx", False):
                given["ctx"] = who
            yield who, rule, given

    def regulars():
        """Characters that have a place to be at some point this week."""
        return builtins.set(ref for slot in S.ahead.values() for ref in slot)

    def look_ahead():
        """Fills S.ahead with {time: {character: place}} for this week. Runs
        once each time the People tab is opened.

        The game has no timetable. It has a rule per character that looks at the
        day, the time and the story, and then moves them. This asks those rules
        about later times and puts everything they touched back."""
        S.ahead.clear()
        if not S.open or S.tab != "people" or player() is None or not roaming():
            return
        import saga
        kept = remember_all()
        start = saga.time.now
        try:
            for slot in range(start + 1, (start // 4 + 7) * 4):
                saga.time.now = slot
                for who, rule, given in builtins.list(movers()):
                    try:
                        rule(**given)
                    except Exception:
                        pass
                S.ahead[slot] = builtins.dict(
                    (who.ref, who.where) for who in saga.cast if now_at(who) is not None
                )
                put_back(kept)
        finally:
            put_back(kept)

    def remember_all():
        """A copy of everything the game stores about its world."""
        import renpy as engine
        kept = builtins.list()
        for name, now in engine.python.store_dicts.items():
            if name.startswith("#saga") and not now.get("_constant", False):
                boxes = builtins.list(
                    (i, i.copy()) for i in now.values()
                    if isinstance(i, (builtins.list, builtins.dict, builtins.set))
                )
                kept.append((now, builtins.dict(now), boxes))
        return kept

    def put_back(kept):
        for now, old, boxes in kept:
            if len(now) != len(old) or not all(now.get(k, kept) is v for k, v in old.items()):
                now.clear()
                now.update(old)
            for box, content in boxes:
                if box != content:
                    box.clear()
                    if isinstance(box, builtins.list):
                        box.extend(content)
                    else:
                        box.update(content)

    def week(who):
        """[(day, [(place, is it now)] * 4)] for today and the next 6 days."""
        import saga
        now = saga.time.now
        rows = builtins.list()
        for day in range(now // 4, now // 4 + 7):
            cells = builtins.list()
            for slot in range(day * 4, day * 4 + 4):
                if slot == now:
                    cells.append((now_at(who), True))
                else:
                    cells.append((S.ahead.get(slot, NOWHERE).get(who.ref), False))
            rows.append((day_name(day), cells))
        return rows

    def day_name(day):
        import saga
        today = saga.time.now // 4
        if day == today:
            return "Today"
        days = builtins.list(saga.enum.dow)
        return str(days[(days.index(saga.time.dow) + day - today) % 7])

    def part_names():
        import saga
        return [str(i) for i in saga.enum.tod]

    def story_hint(who):
        """What the game says to do next in this character's storyline."""
        name = title(who)
        for line_name, line, text, finished in lines(240):
            if line_name == name:
                return text
        return ""

    def cast():
        import saga
        return saga.cast

    def find(who):
        S.who = who
        S.note = ""

    # Quests -----------------------------------------------------------------

    def done(step):
        """How far through its storyline a step is, 0 to 100."""
        value = getattr(step, "done", None)
        return -1 if value is None else value

    def steps(line):
        """The storyline's steps in the game's own order."""
        import saga
        rows = builtins.list(
            i for i in saga.step if done(i) >= 0 and re.match(line.ref + "[0-9][0-9]_", i.ref)
        )
        rows.sort(key=done)
        return rows

    def lines(longest=66):
        """(name, storyline, what to do now, finished)"""
        import saga
        rows = builtins.list()
        for ref, name in LINES.items():
            line = getattr(saga.flow, ref, None)
            if line is None or not steps(line):
                continue
            step = getattr(line, "step", None)
            who = getattr(saga.cast, name, None)
            finished = step is saga.step.null
            if finished:
                text = "Finished"
            else:
                hint = getattr(step, "hint", None)
                hint = renpy.filter_text_tags(renpy.substitute(str(hint)), allow=[]) if hint else ""
                if len(hint) > longest:
                    hint = hint[:longest - 2].rstrip() + "…"
                text = "%d%%  %s" % (max(0, done(step)), hint)
            rows.append((title(who) if who is not None else name, line, text, finished))
        return rows

    def advance(name, line, how):
        import saga
        old = line.step
        rows = steps(line)
        new = saga.step.null
        if how != "end":
            chapter = old.ref[:5] if old is not None else ""
            for i in rows:
                if done(i) > done(old) and (how == "step" or i.ref[:5] != chapter):
                    new = i
                    break

        def move(step):
            # The game's own way to move a storyline along.
            line.next(step)
            renpy.retain_after_load()

        move(new)
        remember(lambda: move(old), "%s: back to where it was" % name)
        S.note = "%s: %s" % (name, "finished" if new is saga.step.null else "moved to %d%%" % done(new))

    # Phone ------------------------------------------------------------------

    def contacts():
        """(name, character, already in the phone)"""
        import saga
        have = saga.prop.anon_phone.cast
        rows = builtins.list(
            (title(i), i, i in have) for i in saga.cast if getattr(i, "type", None)
        )
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def toggle_contact(who):
        import saga

        def flip():
            have = saga.prop.anon_phone.cast
            if who in have:
                have.remove(who)
            else:
                have.append(who)
            renpy.retain_after_load()
            return who in have

        now = flip()
        remember(flip, "%s: undone" % title(who))
        S.note = "%s %s" % (title(who), "added to contacts" if now else "removed from contacts")

    # Mini-games and scenes --------------------------------------------------

    def play(ref):
        """Runs a mini-game as a replay. The game puts everything back
        afterwards, so the result never reaches the save."""
        S.open = False
        S.playing = True
        try:
            renpy.call_replay("mini." + ref)
        finally:
            S.playing = False

    def stop():
        renpy.end_replay()

    def install_replay():
        import saga
        cls = type(saga.lewd)
        original = cls.init

        def init(self, key):
            # The game expects every replay to be one of its own scenes.
            if isinstance(key, str) and key.startswith("mini."):
                return "_setup_replay"
            return original(self, key)

        cls.init = init

    install_replay()

    def toggle_scenes():
        """The switch behind Settings > Cheats > Unlock all."""
        persistent.cookies = not persistent.cookies
        if persistent.cookies:
            persistent.cheats = max(persistent.cheats or 0, 7)
        S.note = "All scenes unlocked." if persistent.cookies else "Only scenes you have seen."

    # Pregnancy --------------------------------------------------------------

    def mothers():
        """(name, character, stage, baby) for the characters the game has
        pregnancy content for, and whose age in the game's data is over 20."""
        import saga
        rows = builtins.list()
        for who in saga.cast:
            if "baby" not in (getattr(who, "info", None) or ()):
                continue
            if getattr(who, "womb", None) is None or getattr(who, "baby", None) is None:
                continue
            if (getattr(who, "age", None) or 0) < 21:
                continue
            stage = [k for k, _ in STAGES if who.womb.state is getattr(saga.enum.sow, k)]
            baby = [k for k, _ in BABIES if who.baby.kind is getattr(saga.enum.kob, k)]
            rows.append((title(who), who, stage[0] if stage else "", baby[0] if baby else ""))
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def set_baby(who, stage=None, baby=None):
        import saga
        sow, kob = saga.enum.sow, saga.enum.kob
        old = (who.womb.state, who.baby.kind)
        state = getattr(sow, stage) if stage else old[0]
        kind = getattr(kob, baby) if baby else old[1]
        if state is sow.normal:
            kind = kob.none
        elif kind is kob.none:
            kind = kob.girl

        def put_baby(state, kind):
            who.womb.state = state
            who.baby.kind = kind
            renpy.retain_after_load()

        put_baby(state, kind)
        remember(lambda: put_baby(*old), "%s: undone" % title(who))
        S.note = "%s updated" % title(who)

    def hold_locks():
        """Puts locked values back. Runs many times a second, so stay cheap."""
        if not S.locks or player() is None:
            return
        changed = False
        for key, value in S.locks.items():
            if read(key) != value:
                write(key, value)
                changed = True
        if changed:
            renpy.restart_interaction()

    def forget():
        """A lock or undo step from one save must not touch another one.
        Replays also run this, but they come back to the same game."""
        if renpy.store._in_replay:
            return
        S.locks.clear()
        del S.undo[:]
        S.who = None
        S.ahead.clear()
        S.note = ""

    def clean_save():
        """Saves made with earlier versions point at this mod, and only open
        while it is installed. This takes those pointers out of a loaded save,
        so that the next save is free of them."""
        import builtins, renpy as engine

        def ours(thing, before):
            # Ren'Py keeps each changed object with its earlier contents, which
            # for the variables of a screen is a list of (name, value).
            if getattr(thing, "drag_name", None) == "live_editor_button":
                return True
            if not isinstance(thing, builtins.dict):
                return False
            names = builtins.list(thing)
            if isinstance(before, builtins.list):
                names += [i[0] for i in before if isinstance(i, builtins.tuple) and i]
            return "le" in names and "S" in names

        steps = engine.game.log.log
        for step in steps:
            step.objects = builtins.list(i for i in step.objects if not ours(i[0], i[1]))
        for step in steps:
            for layer in step.context.scene_lists.layers.values():
                for shown in layer:
                    if getattr(shown.displayable, "screen_name", ("",))[0] == "live_editor":
                        for name in ("le", "S"):
                            builtins.dict.pop(shown.displayable.scope, name, None)

    # The EDIT button can be dragged, so the game records it in the save. It must
    # not point at this module, or that save needs this mod to open. It sends a
    # named event instead, and the screen answers that.
    config.keymap["live_editor_open"] = []

    config.periodic_callbacks.append(hold_locks)
    config.after_load_callbacks.append(forget)
    config.after_load_callbacks.append(clean_save)
    config.start_callbacks.append(forget)
    config.always_shown_screens.append("live_editor")


style le_text is empty:
    font "DejaVuSans.ttf"
    size 34
    color "#f4f1ea"
    yalign 0.5

style le_button is empty:
    background Solid("#2b3646")
    hover_background Solid("#3a4a60")
    selected_background Solid("#1f7a4d")
    selected_hover_background Solid("#1f7a4d")
    insensitive_background Solid("#20262f")
    padding (18, 10)
    yminimum 92

style le_button_text is le_text:
    xalign 0.5
    text_align 0.5
    insensitive_color "#7d8590"


screen live_editor():
    zorder 10000


    if live_editor.player() is not None and not live_editor.S.open:
        key "live_editor_open" action Function(live_editor.toggle_open)
        drag:
            drag_name "live_editor_button"
            draggable True
            droppable False
            focus_mask None
            xpos 1160
            ypos 8
            clicked QueueEvent("live_editor_open")
            frame:
                style "empty"
                background Solid("#1f7a4de6")
                padding (30, 14)
                text "EDIT" style "le_text" size 30

    elif live_editor.S.playing:
        textbutton "STOP":
            style "le_button"
            text_style "le_button_text"
            background Solid("#a03030e6")
            xpos 1160
            ypos 8
            yminimum 70
            action Function(live_editor.stop)

    elif live_editor.S.open:
        # Covers the game so taps cannot reach it while the panel is open.
        button:
            style "empty"
            xysize (1920, 1080)
            background Solid("#000000a0")
            action NullAction()

        frame:
            style "empty"
            align (0.5, 0.5)
            xysize (1720, 980)
            background Solid("#171b22")
            padding (40, 28)

            vbox:
                spacing 24

                hbox:
                    spacing 12
                    for name, label, width in live_editor.TABS:
                        textbutton label:
                            style "le_button"
                            text_style "le_button_text"
                            xysize (width, 92)
                            selected live_editor.S.tab == name
                            action Function(live_editor.set_tab, name)
                    null width 10
                    textbutton "Undo":
                        style "le_button"
                        text_style "le_button_text"
                        xysize (180, 92)
                        action (Function(live_editor.undo) if live_editor.S.undo else None)
                    textbutton "Close":
                        style "le_button"
                        text_style "le_button_text"
                        xysize (180, 92)
                        action Function(live_editor.toggle_open)

                fixed:
                    ysize 720
                    if live_editor.S.tab == "values":
                        use le_values
                    elif live_editor.S.tab == "items":
                        use le_items
                    elif live_editor.S.tab == "people":
                        if live_editor.S.who is None:
                            use le_people
                        else:
                            use le_person(live_editor.S.who.ref)
                    elif live_editor.S.tab == "world":
                        use le_world
                    else:
                        use le_story

                text live_editor.S.note style "le_text" size 30 color "#9fd8b8" substitute False


screen le_values():
    $ field = live_editor.BY_KEY[live_editor.S.key]

    hbox:
        spacing 60

        vbox:
            spacing 16
            for key, label, top, steps in live_editor.FIELDS:
                hbox:
                    spacing 14
                    button:
                        style "le_button"
                        xysize (700, 96)
                        selected live_editor.S.key == key
                        action Function(live_editor.select, key)
                        text label style "le_text" xalign 0.0
                        text live_editor.show(live_editor.read(key)) style "le_text" xalign 1.0
                    textbutton ("Locked" if key in live_editor.S.locks else "Lock"):
                        style "le_button"
                        text_style "le_button_text"
                        xysize (210, 96)
                        selected key in live_editor.S.locks
                        action Function(live_editor.toggle_lock, key)

        vbox:
            spacing 14
            text "[field[1]]: new value" style "le_text"
            frame:
                style "empty"
                background Solid("#0c0f14")
                xysize (630, 90)
                padding (20, 10)
                text (live_editor.show(int(live_editor.S.typed)) if live_editor.S.typed else "Tap the numbers") style "le_text" xalign 1.0
            grid 3 4:
                spacing 12
                for d in "123456789":
                    textbutton d:
                        style "le_button"
                        text_style "le_button_text"
                        xysize (202, 92)
                        action Function(live_editor.press, d)
                textbutton "Delete":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (202, 92)
                    action Function(live_editor.erase)
                textbutton "0":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (202, 92)
                    action Function(live_editor.press, "0")
                textbutton "Set":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (202, 92)
                    background Solid("#1f7a4d")
                    action Function(live_editor.set_typed)
            hbox:
                spacing 12
                for n in field[3]:
                    textbutton "+{:,}".format(n):
                        style "le_button"
                        text_style "le_button_text"
                        xysize (202, 92)
                        action Function(live_editor.add, live_editor.S.key, n)


screen le_pager(pages):
    hbox:
        spacing 24
        textbutton "Previous":
            style "le_button"
            text_style "le_button_text"
            xysize (240, 92)
            action (Function(live_editor.turn, -1) if live_editor.S.page > 0 else None)
        text "[live_editor.S.page + 1] / [pages]" style "le_text"
        textbutton "Next":
            style "le_button"
            text_style "le_button_text"
            xysize (240, 92)
            action (Function(live_editor.turn, 1) if live_editor.S.page + 1 < pages else None)


screen le_items():
    $ rows, pages = live_editor.paged(live_editor.items(), 10)
    $ words = {"have": "Have it", "add": "Add", "used": "In use"}

    vbox:
        spacing 24
        vpgrid:
            cols 2
            spacing 16
            ysize 544
            for name, item, state in rows:
                button:
                    style "le_button"
                    xysize (812, 96)
                    selected state == "have"
                    action (Function(live_editor.give, item) if state == "add" else NullAction() if state == "have" else None)
                    text name style "le_text" size 28 xalign 0.0 substitute False
                    text words[state] style "le_text" size 28 xalign 1.0
        use le_pager(pages)


screen le_people():
    $ rows, pages = live_editor.paged(live_editor.people(), 18)

    vbox:
        spacing 20
        vpgrid:
            cols 3
            spacing 12
            ysize 612
            for name, who, place in rows:
                button:
                    style "le_button"
                    xysize (538, 92)
                    action Function(live_editor.find, who)
                    vbox:
                        yalign 0.5
                        text name style "le_text" size 28 substitute False
                        text (": ".join(i for i in live_editor.building(place) if i) if place else "Not around right now") style "le_text" size 22 color ("#9fd8b8" if place else "#b9bec6") substitute False layout "nobreak"
        hbox:
            spacing 40
            use le_pager(pages)
            text "Tap a name for directions and the week ahead." style "le_text" size 26


screen le_person(ref):
    $ who = getattr(live_editor.cast(), ref)
    $ place = live_editor.now_at(who)
    $ hint = live_editor.story_hint(who)

    vbox:
        spacing 12
        hbox:
            spacing 24
            textbutton "Back":
                style "le_button"
                text_style "le_button_text"
                xysize (180, 84)
                yminimum 84
                action Function(live_editor.find, None)
            vbox:
                yalign 0.5
                text live_editor.title(who) style "le_text" size 34 substitute False
                if place:
                    text "Now: %s%s" % (" → ".join(live_editor.way(place)), " (still locked on your map)" if live_editor.locked(place) else "") style "le_text" size 28 color "#9fd8b8" substitute False
                else:
                    text "Not around right now" style "le_text" size 28 color "#b9bec6"
        if live_editor.roaming():
            vbox:
                spacing 6
                hbox:
                    spacing 6
                    null width 180
                    for name in live_editor.part_names():
                        text name style "le_text" size 24 min_width 356 text_align 0.5
                for day, cells in live_editor.week(who):
                    hbox:
                        spacing 6
                        text day style "le_text" size 24 min_width 180
                        for spot, current in cells:
                            frame:
                                style "empty"
                                background Solid("#1f7a4d" if current else "#2b3646" if spot else "#1b2028")
                                xysize (356, 62)
                                padding (10, 4)
                                if spot:
                                    vbox:
                                        yalign 0.5
                                        for part in live_editor.building(spot):
                                            if part:
                                                text part style "le_text" size 21 substitute False layout "nobreak"
            text "A forecast from the game's own rules. Story events can change it." style "le_text" size 22 color "#b9bec6"
        else:
            text "Finish or leave the current scene first to see the week ahead." style "le_text"
        if hint:
            text "Story: %s" % hint style "le_text" size 24 xmaximum 1620 substitute False


screen le_world():
    $ rows, pages = live_editor.paged(live_editor.places(), 5)

    hbox:
        spacing 60

        vbox:
            spacing 16
            text live_editor.clock() style "le_text" substitute False
            textbutton "Skip to next part of day":
                style "le_button"
                text_style "le_button_text"
                xysize (700, 96)
                action (Function(live_editor.skip) if live_editor.can_skip() else None)
            text "Works while you walk around, not during a scene. At night, use your bed to start the next day." style "le_text" size 26 xmaximum 700

        vbox:
            spacing 16
            text "Locked places" style "le_text"
            if rows:
                for name, place in rows:
                    button:
                        style "le_button"
                        xysize (840, 84)
                        action Function(live_editor.unlock, place)
                        text name style "le_text" size 28 xalign 0.0 substitute False
                        text "Unlock" style "le_text" size 28 xalign 1.0
                use le_pager(pages)
                text "Save first: unlocking early can skip story steps." style "le_text" size 26
            else:
                text "Everything is unlocked." style "le_text"


screen le_story():
    vbox:
        spacing 20
        hbox:
            spacing 12
            for name, label in live_editor.PARTS:
                textbutton label:
                    style "le_button"
                    text_style "le_button_text"
                    xysize (318, 84)
                    yminimum 84
                    selected live_editor.S.part == name
                    action Function(live_editor.set_part, name)
        if not live_editor.roaming():
            text "Finish or leave the current scene first." style "le_text"
        elif live_editor.S.part == "quests":
            use le_quests
        elif live_editor.S.part == "phone":
            use le_contacts
        elif live_editor.S.part == "games":
            use le_games
        elif live_editor.S.part == "scenes":
            use le_scenes
        else:
            use le_babies


screen le_quests():
    $ rows, pages = live_editor.paged(live_editor.lines(), 4)

    vbox:
        spacing 14
        for name, line, hint, finished in rows:
            hbox:
                spacing 12
                frame:
                    style "empty"
                    background Solid("#20262f")
                    xysize (880, 96)
                    padding (18, 8)
                    vbox:
                        text name style "le_text" size 30 substitute False
                        text hint style "le_text" size 22 color "#b9bec6" substitute False layout "nobreak"
                for how, label in (("step", "Next step"), ("chapter", "Next chapter"), ("end", "Finish")):
                    textbutton label:
                        style "le_button"
                        text_style "le_button_text"
                        text_size 26
                        xysize (236, 96)
                        action (None if finished else Function(live_editor.advance, name, line, how))
        use le_pager(pages)
        text "Save first. Skipped steps don't play, and you don't get their items or unlocks." style "le_text" size 26


screen le_contacts():
    $ rows, pages = live_editor.paged(live_editor.contacts(), 12)

    vbox:
        spacing 14
        vpgrid:
            cols 3
            spacing 12
            ysize 372
            for name, who, have in rows:
                button:
                    style "le_button"
                    xysize (538, 84)
                    yminimum 84
                    selected have
                    action Function(live_editor.toggle_contact, who)
                    text name style "le_text" size 28 xalign 0.0 substitute False
                    text ("Added" if have else "Add") style "le_text" size 28 xalign 1.0
        use le_pager(pages)
        text "Tap again to remove. New contacts only have messages once the story sends them." style "le_text" size 26


screen le_games():
    vbox:
        spacing 16
        vpgrid:
            cols 4
            spacing 12
            ysize 420
            for ref, label in live_editor.GAMES:
                textbutton label:
                    style "le_button"
                    text_style "le_button_text"
                    xysize (400, 92)
                    action Function(live_editor.play, ref)
        text "Just for fun: money, items and progress stay as they were. Tap STOP at the top to leave." style "le_text" size 26


screen le_scenes():
    vbox:
        spacing 16
        textbutton ("All scenes unlocked" if persistent.cookies else "Unlock all scenes"):
            style "le_button"
            text_style "le_button_text"
            xysize (700, 96)
            selected bool(persistent.cookies)
            action Function(live_editor.toggle_scenes)
        textbutton "Open the Cookie Jar":
            style "le_button"
            text_style "le_button_text"
            xysize (700, 96)
            action [Function(live_editor.toggle_open), ShowMenu("cast")]
        text "Uses the game's own scene gallery. Watching a scene there doesn't change your save." style "le_text" size 26


screen le_babies():
    $ rows, pages = live_editor.paged(live_editor.mothers(), 5)

    vbox:
        spacing 12
        for name, who, stage, baby in rows:
            hbox:
                spacing 10
                text name style "le_text" size 28 min_width 230 substitute False
                for key, label in live_editor.STAGES:
                    textbutton label:
                        style "le_button"
                        text_style "le_button_text"
                        text_size 26
                        xysize (150, 80)
                        yminimum 80
                        selected stage == key
                        action Function(live_editor.set_baby, who, stage=key)
                null width 14
                for key, label in live_editor.BABIES:
                    textbutton label:
                        style "le_button"
                        text_style "le_button_text"
                        text_size 26
                        xysize (150, 80)
                        yminimum 80
                        selected baby == key
                        action (None if stage == "normal" else Function(live_editor.set_baby, who, baby=key))
        if pages > 1:
            use le_pager(pages)
        text "Save first. This sets the state only, and doesn't play the story scenes for it." style "le_text" size 26
