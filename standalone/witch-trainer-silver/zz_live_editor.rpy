# Live editor for Witch Trainer Silver (made for 1.50.0).
# Changes money, items, time, characters and rules while the game runs.
# To remove it, delete this file and the .rpyc file next to it.

init 999 python in live_editor:

    import builtins
    import re
    import types
    import store
    from store import config, persistent, renpy

    TABS = (("money", "Money"), ("items", "Items"), ("time", "Time"), ("people", "People"), ("rules", "Rules"))

    # key, label, highest value
    FIELDS = (
        ("gold", "Gold", 99999), ("tokens", "Tokens", 99999),
        ("gryffindor", "Gryffindor", 99999), ("slytherin", "Slytherin", 99999),
        ("ravenclaw", "Ravenclaw", 99999), ("hufflepuff", "Hufflepuff", 99999),
    )
    HOUSES = ("gryffindor", "slytherin", "ravenclaw", "hufflepuff")

    KINDS = (
        ("gifts", "Gifts"), ("ingredients", "Ingredients"), ("potions", "Potions"),
        ("books", "Books"), ("decorations", "Decorations"), ("quest items", "Quest"),
    )

    WEATHER = ("clear", "cloudy", "overcast", "rain", "storm", "snow", "blizzard")

    PEOPLE = (
        ("her", "Hermione"), ("cho", "Cho"), ("lun", "Luna"), ("sus", "Susan"),
        ("ast", "Astoria"), ("ton", "Tonks"), ("sna", "Snape"),
    )
    JOURNAL = {"lun": "luna", "ton": "tonks", "sna": "snape"}

    # attribute, label, step
    STEPS = (("level", "Level", 1), ("public_level", "Reputation", 1), ("tier", "Stage", 1), ("mood", "Bad mood", 5))
    SWITCHES = (
        ("unlocked", "Can be summoned"), ("favors_unlocked", "Favours"),
        ("requests_unlocked", "Requests"), ("wardrobe_unlocked", "Wardrobe"),
    )

    RULES = (
        ("limits", "No daily limits", "Talk, gift and summon as often as you like in one day"),
        ("mood", "Always in a good mood", "Nobody stays annoyed with you"),
        ("stock", "Items never run out", "Gifts, ingredients and potions refill after use"),
        ("mail", "Instant mail", "Letters and parcels don't make you wait"),
        ("weather", "Hold the weather", "Keeps the weather you have now"),
        ("duel", "Can't lose the duel", "Your health stays full"),
    )

    # Plain Python containers, so that none of this ends up in a save.
    # No screen may keep this module or S in a variable, and screens use
    # live_editor.S directly. Ren'Py writes the variables of a shown screen into
    # the save, and the undo steps in S cannot be saved.
    S = types.SimpleNamespace(
        open=False, tab="money", kind="gifts", who="her", page=0,
        key="gold", typed="", note="", locks=builtins.dict(), undo=builtins.list(),
        stock=builtins.dict(), weather=None, names=None,
    )

    # Reading the game -------------------------------------------------------

    def env():
        """The object that holds money and time, or None when no game runs."""
        if store.main_menu or store._in_replay:
            return None
        return getattr(store.states, "env", None)

    def roaming():
        """True while the office waits for a tap, with nobody visiting. The
        game's own room_menu_active is off during scenes, menus and skips."""
        return (
            env() is not None
            and renpy.context_nesting_level() == 0
            and store.room_menu_active
            and store.states.active_girl is None
            and renpy.get_screen("main_room") is not None
            and not any(renpy.get_screen(i) is not None for i in ("say", "choice", "input"))
        )

    def rule(name):
        return name in (persistent.live_editor_rules or ())

    # Changing the game ------------------------------------------------------

    def keep():
        """Without this, edits are lost when a save is loaded."""
        renpy.retain_after_load()

    def remember(fn, note):
        S.undo.append((fn, note))
        del S.undo[:-50]

    def put(target, attribute, value):
        setattr(target, attribute, value)
        keep()

    def change(find, attribute, value, label):
        """Sets a value and records how to undo it. `find` returns the object
        afresh each time, because loading a save replaces the objects."""
        old = getattr(find(), attribute)
        put(find(), attribute, value)
        new = getattr(find(), attribute)
        if new != old:
            remember(lambda: put(find(), attribute, old), "%s undone" % label)
        return new

    def undo():
        if S.undo:
            fn, note = S.undo.pop()
            fn()
            S.note = note

    # Money ------------------------------------------------------------------

    def label_of(key):
        return [i[1] for i in FIELDS if i[0] == key][0]

    def write(key, value):
        value = change(env, key, max(0, min(99999, value)), label_of(key))
        if key in S.locks:
            S.locks[key] = value
        S.note = "%s is now %s" % (label_of(key), "{:,}".format(value))

    def set_typed():
        if S.typed:
            write(S.key, int(S.typed))
            S.typed = ""

    def add(amount):
        S.typed = ""
        write(S.key, getattr(env(), S.key) + amount)

    def press(digit):
        S.typed = (S.typed + digit).lstrip("0")[:5] or "0"

    def erase():
        S.typed = S.typed[:-1]

    def select(key):
        S.key = key
        S.typed = ""

    def toggle_lock(key):
        if key in S.locks:
            del S.locks[key]
            S.note = "%s unlocked" % label_of(key)
        else:
            S.locks[key] = getattr(env(), key)
            S.note = "%s stays at %s until you load a save" % (label_of(key), "{:,}".format(S.locks[key]))

    # Items ------------------------------------------------------------------

    def item(name):
        return getattr(store, name)

    def items(kind):
        """(name, variable, how many, most you can have)"""
        if S.names is None:
            S.names = builtins.list(k for k, v in vars(store).items() if isinstance(v, store.Item))
        rows = builtins.list(
            (item(k).name, k, item(k).owned, item(k).limit) for k in S.names if item(k).type == kind
        )
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def give(variable, amount):
        thing = item(variable)
        value = change(lambda: item(variable), "owned", max(0, thing.owned + amount), thing.name)
        S.stock[variable] = value
        S.note = "%s: %d" % (thing.name, value)

    def fill(kind):
        """Ten of everything in a category, or one where one is the limit."""
        old = builtins.dict()
        for _, variable, have, limit in items(kind):
            want = min(limit, 10)
            if have < want:
                old[variable] = have
                item(variable).owned = want
                S.stock[variable] = want

        def back():
            for variable, have in old.items():
                item(variable).owned = have
                S.stock[variable] = have
            keep()

        keep()
        if old:
            remember(back, "%s undone" % kind.capitalize())
        S.note = "Added to %d items" % len(old)

    # Time -------------------------------------------------------------------

    def shift_day(amount):
        S.note = "Day %d" % change(env, "day", max(1, env().day + amount), "Day")

    def set_weather(name):
        change(env, "weather", name, "Weather")
        S.weather = name
        S.note = "Weather: %s" % name

    def go(label):
        """Leaves the office for one of the game's own labels."""
        S.open = False
        S.note = ""
        renpy.jump(label)

    # People -----------------------------------------------------------------

    def person(key):
        return getattr(store.states, key)

    def highest(key, attribute):
        who = person(key)
        if attribute == "level":
            return getattr(who, "max_level", 24)
        if attribute == "public_level":
            return getattr(who, "max_public_level", 24)
        if attribute == "mood":
            return 40
        # The last stage that any of this person's events asks for.
        found = [int(i.group(1)) for v in vars(store).values() if isinstance(v, store.Event)
                 for i in re.finditer(r"states\.%s\.tier\s*[=>]=\s*(\d+)" % key, str(v.req))]
        return max(found + [1])

    def step(key, name, attribute, label, amount):
        who = person(key)
        old = getattr(who, attribute)
        new = max(1 if attribute == "tier" else 0, min(highest(key, attribute), old + amount))
        if new == old:
            S.note = "%s: %s can't go any %s" % (name, label.lower(), "higher" if amount > 0 else "lower")
            return
        before = who.level
        put(who, attribute, new)
        if attribute == "tier":
            raise_level(key, new)

        def back():
            person(key).level = before
            put(person(key), attribute, old)

        remember(back, "%s: %s undone" % (name, label.lower()))
        S.note = "%s: %s %d" % (name, label.lower(), new)

    def raise_level(key, stage):
        """A stage is meant to start at a certain level, so match it."""
        scores = store.journal.character_scores
        table = scores.get(JOURNAL.get(key), scores["default"])
        who = person(key)
        lowest = table.get(stage, {}).get("min", 0)
        if who.level < lowest:
            put(who, "level", min(lowest, highest(key, "level")))

    def flip(key, name, attribute, label):
        on = change(lambda: person(key), attribute, not getattr(person(key), attribute), "%s: %s" % (name, label.lower()))
        S.note = "%s: %s %s" % (name, label.lower(), "on" if on else "off")

    DAILY = ("busy", "chatted", "gifted")

    def free_up(key):
        """Clears what a person has already done today."""
        who = person(key)
        found = [i for i in DAILY if getattr(who, i, False)]
        for i in found:
            setattr(who, i, False)
        return bool(found)

    def new_day_for(key, name):
        old = [(i, getattr(person(key), i)) for i in DAILY if hasattr(person(key), i)]
        free_up(key)
        keep()

        def back():
            for i, value in old:
                setattr(person(key), i, value)
            keep()

        remember(back, "%s: undone" % name)
        S.note = "%s is free again today" % name

    # Rules ------------------------------------------------------------------

    def toggle_rule(name):
        rules = builtins.set(persistent.live_editor_rules or ())
        rules ^= {name}
        persistent.live_editor_rules = tuple(sorted(rules))
        S.stock.clear()
        S.weather = env().weather if name == "weather" and name in rules else None
        S.note = "On, in every save, until you turn it off" if name in rules else "Off"

    def apply_rules():
        """Returns True when something had to be put right."""
        changed = False
        if rule("mood"):
            for key, _ in PEOPLE:
                if person(key).mood > 0:
                    person(key).mood = 0
                    changed = True
        if rule("limits"):
            for key, _ in PEOPLE:
                changed = free_up(key) or changed
            for i in ("bird_fed", "bird_petted", "cupboard_rummaged"):
                if getattr(store.states, i, False):
                    setattr(store.states, i, False)
                    changed = True
        if rule("stock"):
            for kind in ("gifts", "ingredients", "potions"):
                for _, variable, have, _ in items(kind):
                    if have < S.stock.get(variable, 0):
                        item(variable).owned = S.stock[variable]
                        changed = True
                    else:
                        S.stock[variable] = have
        if rule("mail"):
            for i in builtins.list(store.mailbox.letters) + builtins.list(store.mailbox.parcels):
                if getattr(i, "wait", 0) > 0:
                    i.wait = 0
                    changed = True
        if rule("weather"):
            if S.weather is None:
                S.weather = env().weather
            elif env().weather != S.weather:
                env().weather = S.weather
                changed = True
        return changed

    def tick():
        game = env()
        if game is None:
            return
        if rule("duel") and store.duel.genie_hp < store.duel.genie_max_hp:
            store.duel.genie_hp = store.duel.genie_max_hp
        if renpy.context_nesting_level() != 0:
            return
        changed = False
        for key, value in S.locks.items():
            if getattr(game, key) != value:
                setattr(game, key, value)
                changed = True
        if (persistent.live_editor_rules or ()) and roaming():
            changed = apply_rules() or changed
        if changed:
            keep()
            renpy.restart_interaction()

    config.periodic_callbacks.append(tick)

    # Panel ------------------------------------------------------------------

    def toggle_open():
        S.open = not S.open
        S.typed = ""
        S.note = ""

    def show(attribute, value):
        """Switches a tab, category or person and goes back to page one."""
        setattr(S, attribute, value)
        S.page = 0
        S.note = ""

    def turn(amount):
        S.page += amount

    def paged(rows, size):
        pages = max(1, (len(rows) + size - 1) // size)
        S.page = max(0, min(S.page, pages - 1))
        return rows[S.page * size:(S.page + 1) * size], pages

    def forget():
        """Locks and undo steps belong to one save. A replay also runs this,
        but comes back to the same game."""
        if store._in_replay:
            return
        S.locks.clear()
        S.undo.clear()
        S.stock.clear()
        S.weather = None
        S.open = False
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

    config.after_load_callbacks.append(forget)
    config.after_load_callbacks.append(clean_save)
    config.start_callbacks.append(forget)
    config.always_shown_screens.append("live_editor")


style le_text is default:
    font "DejaVuSans.ttf"
    size 19
    color "#f2f2f2"
    outlines []
    kerning 0
    bold False
    italic False
    textshader None
    slow_cps 0
    yalign 0.5

style le_button is default:
    background "#2c3748"
    hover_background "#3c4b62"
    selected_background "#1f7a4d"
    insensitive_background "#1d222b"
    padding (10, 4)
    yminimum 48
    activate_sound None
    hover_sound None

style le_button_text is le_text:
    xalign 0.5
    textalign 0.5
    insensitive_color "#666c75"


screen live_editor():
    zorder 9000


    if live_editor.env() is not None and renpy.context_nesting_level() == 0:
        if not live_editor.S.open:
            key "live_editor_open" action Function(live_editor.toggle_open)
            drag:
                drag_name "live_editor_button"
                draggable True
                focus_mask None
                xpos 800
                ypos 0
                clicked QueueEvent("live_editor_open")
                frame:
                    style "empty"
                    background ("#1f7a4dd0" if not persistent.live_editor_rules else "#8a5a12e0")
                    xysize (96, 46)
                    text "EDIT" style "le_text" size 18 xalign 0.5
        else:
            # Covers the game so that taps don't reach it.
            button:
                style "empty"
                background "#000000a0"
                xfill True
                yfill True
                action NullAction()

            frame:
                style "empty"
                background "#171c23f5"
                xysize (1050, 576)
                align (0.5, 0.5)
                padding (14, 12)

                vbox:
                    spacing 12
                    hbox:
                        spacing 8
                        for name, label in live_editor.TABS:
                            textbutton label:
                                style "le_button"
                                text_style "le_button_text"
                                xysize (144, 50)
                                selected live_editor.S.tab == name
                                action Function(live_editor.show, "tab", name)
                        null width 4
                        textbutton "Undo":
                            style "le_button"
                            text_style "le_button_text"
                            xysize (112, 50)
                            action (Function(live_editor.undo) if live_editor.S.undo else None)
                        textbutton "Close":
                            style "le_button"
                            text_style "le_button_text"
                            xysize (112, 50)
                            action Function(live_editor.toggle_open)

                    fixed:
                        xysize (1022, 452)
                        if live_editor.S.tab == "money":
                            use le_money
                        elif live_editor.S.tab == "items":
                            use le_items
                        elif live_editor.S.tab == "time":
                            use le_time
                        elif live_editor.S.tab == "people":
                            use le_people
                        else:
                            use le_rules

                text live_editor.S.note style "le_text" size 17 color "#9fe0bd" yalign 1.0 substitute False


screen le_money():
    $ env = live_editor.env()

    hbox:
        spacing 24
        vbox:
            spacing 8
            for key, label, most in live_editor.FIELDS:
                hbox:
                    spacing 8
                    button:
                        style "le_button"
                        xysize (420, 58)
                        selected live_editor.S.key == key
                        action Function(live_editor.select, key)
                        text label style "le_text" xalign 0.0
                        text "{:,}".format(getattr(env, key)) style "le_text" xalign 1.0
                    textbutton ("Locked" if key in live_editor.S.locks else "Lock"):
                        style "le_button"
                        text_style "le_button_text"
                        xysize (110, 58)
                        selected key in live_editor.S.locks
                        action Function(live_editor.toggle_lock, key)
        vbox:
            spacing 8
            frame:
                style "empty"
                background "#0b0e12"
                xysize (456, 50)
                padding (12, 4)
                text live_editor.label_of(live_editor.S.key) style "le_text" xalign 0.0 color "#9aa3ae"
                text (live_editor.S.typed or "Tap the numbers") style "le_text" xalign 1.0
            for row in (("1", "2", "3"), ("4", "5", "6"), ("7", "8", "9")):
                hbox:
                    spacing 8
                    for digit in row:
                        textbutton digit:
                            style "le_button"
                            text_style "le_button_text"
                            xysize (146, 58)
                            action Function(live_editor.press, digit)
            hbox:
                spacing 8
                textbutton "Delete":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (146, 58)
                    action Function(live_editor.erase)
                textbutton "0":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (146, 58)
                    action Function(live_editor.press, "0")
                textbutton "Set":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (146, 58)
                    selected bool(live_editor.S.typed)
                    action Function(live_editor.set_typed)
            hbox:
                spacing 8
                for amount in (100, 1000, 10000):
                    textbutton "+{:,}".format(amount):
                        style "le_button"
                        text_style "le_button_text"
                        xysize (146, 58)
                        action Function(live_editor.add, amount)


screen le_items():
    $ rows, pages = live_editor.paged(live_editor.items(live_editor.S.kind), 10)

    vbox:
        spacing 10
        hbox:
            spacing 8
            for kind, label in live_editor.KINDS:
                textbutton label:
                    style "le_button"
                    text_style "le_button_text"
                    text_size 18
                    xysize (163, 48)
                    selected live_editor.S.kind == kind
                    action Function(live_editor.show, "kind", kind)
        hbox:
            spacing 14
            for column in (rows[:5], rows[5:]):
                vbox:
                    spacing 8
                    for name, variable, have, limit in column:
                        hbox:
                            spacing 6
                            frame:
                                style "empty"
                                background "#20262f"
                                xysize (308, 54)
                                padding (10, 2)
                                text name style "le_text" size 16 xmaximum 240 xalign 0.0 substitute False
                                text str(have) style "le_text" xalign 1.0
                            textbutton "−":
                                style "le_button"
                                text_style "le_button_text"
                                xysize (56, 54)
                                action (Function(live_editor.give, variable, -1) if have else None)
                            textbutton "+":
                                style "le_button"
                                text_style "le_button_text"
                                xysize (56, 54)
                                action (Function(live_editor.give, variable, 1) if have < limit else None)
                            textbutton "+10":
                                style "le_button"
                                text_style "le_button_text"
                                text_size 17
                                xysize (64, 54)
                                action (Function(live_editor.give, variable, 10) if limit > 1 and have < limit else None)
        hbox:
            spacing 8
            textbutton "Previous":
                style "le_button"
                text_style "le_button_text"
                xysize (130, 48)
                action (Function(live_editor.turn, -1) if live_editor.S.page else None)
            text "%d / %d" % (live_editor.S.page + 1, pages) style "le_text" min_width 70 textalign 0.5
            textbutton "Next":
                style "le_button"
                text_style "le_button_text"
                xysize (130, 48)
                action (Function(live_editor.turn, 1) if live_editor.S.page < pages - 1 else None)
            textbutton "Add all of these":
                style "le_button"
                text_style "le_button_text"
                xysize (220, 48)
                action Function(live_editor.fill, live_editor.S.kind)
            if live_editor.S.kind == "quest items":
                text "Quest items can confuse the story. Save first." style "le_text" size 16


screen le_time():
    $ env = live_editor.env()
    $ free = live_editor.roaming()

    vbox:
        spacing 18
        text "Day %d, %s" % (env.day, "daytime" if env.daytime else "night") style "le_text" size 22
        hbox:
            spacing 8
            textbutton ("Skip to night" if env.daytime else "Skip to the next day"):
                style "le_button"
                text_style "le_button_text"
                xysize (320, 58)
                action (Function(live_editor.go, "night_start" if env.daytime else "day_start") if free else None)
            textbutton "Game's own cheat menu":
                style "le_button"
                text_style "le_button_text"
                xysize (320, 58)
                action (Function(live_editor.go, "cheats") if free else None)
        if not free:
            text "Go back to the office to use these two." style "le_text" size 16
        text "Day number (changes the counter only, nothing plays)" style "le_text" size 16 color "#b9bec6"
        hbox:
            spacing 8
            for amount in (-10, -1, 1, 10):
                textbutton "%+d" % amount:
                    style "le_button"
                    text_style "le_button_text"
                    xysize (110, 54)
                    action Function(live_editor.shift_day, amount)
        text "Weather" style "le_text" size 16 color "#b9bec6"
        hbox:
            spacing 8
            for name in live_editor.WEATHER:
                textbutton name.capitalize():
                    style "le_button"
                    text_style "le_button_text"
                    text_size 18
                    xysize (138, 54)
                    selected env.weather == name
                    action Function(live_editor.set_weather, name)


screen le_people():
    $ who = live_editor.person(live_editor.S.who)
    $ name = dict(live_editor.PEOPLE)[live_editor.S.who]

    vbox:
        spacing 12
        hbox:
            spacing 8
            for key, label in live_editor.PEOPLE:
                textbutton label:
                    style "le_button"
                    text_style "le_button_text"
                    text_size 18
                    xysize (138, 48)
                    selected live_editor.S.who == key
                    action Function(live_editor.show, "who", key)
        hbox:
            spacing 24
            vbox:
                spacing 8
                for attribute, label, amount in live_editor.STEPS:
                    hbox:
                        spacing 8
                        frame:
                            style "empty"
                            background "#20262f"
                            xysize (330, 58)
                            padding (12, 4)
                            text label style "le_text" xalign 0.0
                            text "%d / %d" % (getattr(who, attribute), live_editor.highest(live_editor.S.who, attribute)) style "le_text" xalign 1.0
                        textbutton "−":
                            style "le_button"
                            text_style "le_button_text"
                            xysize (74, 58)
                            action Function(live_editor.step, live_editor.S.who, name, attribute, label, -amount)
                        textbutton "+":
                            style "le_button"
                            text_style "le_button_text"
                            xysize (74, 58)
                            action Function(live_editor.step, live_editor.S.who, name, attribute, label, amount)
                textbutton "Free again today":
                    style "le_button"
                    text_style "le_button_text"
                    xysize (494, 58)
                    action Function(live_editor.new_day_for, live_editor.S.who, name)
            vbox:
                spacing 8
                for attribute, label in live_editor.SWITCHES:
                    if hasattr(who, attribute):
                        button:
                            style "le_button"
                            xysize (500, 58)
                            selected getattr(who, attribute)
                            action Function(live_editor.flip, live_editor.S.who, name, attribute, label)
                            text label style "le_text" xalign 0.0
                            text ("On" if getattr(who, attribute) else "Off") style "le_text" xalign 1.0
        text "Stage decides which events can appear. Going up a stage skips the events before it, so save first." style "le_text" size 16


screen le_rules():
    vbox:
        spacing 8
        for name, label, about in live_editor.RULES:
            button:
                style "le_button"
                xysize (1022, 62)
                selected live_editor.rule(name)
                action Function(live_editor.toggle_rule, name)
                vbox:
                    yalign 0.5
                    text label style "le_text" size 18
                    text about style "le_text" size 14 color "#c5cad1"
                text ("On" if live_editor.rule(name) else "Off") style "le_text" xalign 1.0
