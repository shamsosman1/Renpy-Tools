# Editor for Summertime Saga, for the Renpy Tools app (made for 21.0.0-wip.8648).
# Changes money, stats, items, time, places and story state while the game runs,
# and finds characters: where they are now, how to get there and when they move.

init 1000 python in renpytools_editor:

    import builtins
    import re
    import store
    from store import persistent, renpy, renpytools_link as link

    TABS = (
        ("values", "Money"), ("items", "Items"), ("people", "People"), ("world", "Time & places"),
        ("quests", "Quests"), ("phone", "Contacts"), ("fun", "Games & scenes"), ("baby", "Pregnancy"),
    )
    PLAYER = "#saga.cast.anon"

    # attribute, label, highest value, quick-add amounts
    FIELDS = (
        ("cash", "Cash", 999999999, (100, 1000, 10000)),
        ("bank", "Bank", 999999999, (100, 1000, 10000)),
        ("str", "Strength", 100, (1, 5, 10)),
        ("dex", "Dexterity", 100, (1, 5, 10)),
        ("int", "Intelligence", 100, (1, 5, 10)),
        ("chr", "Charm", 100, (1, 5, 10)),
    )

    # Shops and "nowhere". An item held by a character or placed by the story is
    # left alone, because moving it could undo a quest.
    STOCK = ("null", "gift_", "toy_", "store_", "comic_")

    # Storylines, named by the character they follow where the two differ.
    LINES = (
        ("ano", "Main story"), ("bar", "barb"), ("bri", "bridget"), ("deb", "debbie"),
        ("dia", "diane"), ("ell", "Ella"), ("jen", "jenny"), ("jez", "jezzi"),
        ("jos", "josie"), ("jud", "judith"), ("kas", "kassy"), ("mar", "maria"),
        ("mel", "melody"), ("tin", "tina"), ("tor", "tori"), ("viv", "viv"),
    )

    # Mini-games that start on their own. The others need details that only a
    # story scene supplies.
    GAMES = (
        ("altar", "Altar"), ("french", "French class"), ("keypad", "Keypad"), ("maze", "Maze"),
        ("paint", "Painting"), ("pushup", "Push-ups"), ("safe", "Safe"),
        ("scuffle", "Scuffle"), ("serum", "Serum"), ("vault", "Vault"), ("wrench", "Wrench"),
    )

    STAGES = (("normal", "None"), ("late", "Late"), ("bump", "Bump"), ("belly", "Belly"), ("post", "After"))
    BABIES = (("boy", "Boy"), ("girl", "Girl"), ("twins", "Twins"))

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(who=None, ahead=builtins.dict(), when=None, playing=False)
    ROUTES = builtins.dict()

    def note(text):
        link.S["note"] = text

    def title(thing):
        return renpy.substitute(thing.name or thing.ref)

    def by_name(rows):
        rows = builtins.list(rows)
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def dim(text):
        return link.row(text, kind="dim")

    BUSY = "Finish or leave the current scene first."

    # Money ------------------------------------------------------------------

    def view_values():
        return [link.value_row(label, (PLAYER, key), 0, most, add) for key, label, most, add in FIELDS]

    # Items ------------------------------------------------------------------

    def items():
        """(name, item, state) for things sold in shops. Vehicle keys are left
        out, since the dealership does more than hand over a key."""
        import saga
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
            yield title(item), item, state

    def view_items():
        words = {"have": "Have it", "add": "Add", "used": "In use"}
        return [
            link.row(name, buttons=(link.button(words[state], ("e:give", item.ref), on=state == "have", off=state != "add"),))
            for name, item, state in by_name(items())
        ]

    def give(ref):
        import saga
        item = getattr(saga.prop, ref)
        old = (item.where, item.when)

        def back():
            item.where, item.when = old
            link.keep()

        item.where = saga.cast.anon
        item.when = saga.time.now
        link.keep()
        link.remember(back, "%s removed" % title(item))
        note("Added: %s" % title(item))

    # Time and places ----------------------------------------------------------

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
        return saga.time.now % 4 != 3 and walking()

    def walking():
        return roaming() and renpy.get_screen("nav") is not None

    def hand_over(**event):
        """The game's loop only looks at its queue of events after the current
        screen returns one. So take the event that was just queued, and return
        that. Until then, the game counts as busy."""
        import saga
        saga.event.queue.pop()
        renpy.end_interaction(builtins.dict(event))

    def skip():
        import saga
        clock = saga.time

        def leave():
            clock.tick(1)
            link.keep()
            hand_over(dow=clock.dow, skip=0, tick=clock.now, tod=clock.tod)

        if can_skip():
            link.later(leave, close=False)

    def view_world():
        import saga
        rows = [link.row(
            "Day %d, %s, %s" % (int(saga.time.date) + 1, saga.time.dow, saga.time.tod),
            "Skipping works while you walk around, not during a scene. At night, use your bed to start the next day.",
            buttons=(link.button("Skip to next part of day", ("e:skip",), off=not can_skip()),),
        )]
        places = by_name((title(i), i) for i in saga.sets if getattr(i, "hide", False))
        rows.append(link.row("Locked places" if places else "Every place is unlocked", kind="head"))
        if places:
            rows.append(dim("Save first: unlocking early can skip story steps."))
        for name, place in places:
            rows.append(link.row(name, buttons=(link.button("Unlock", ("e:unlock", place.ref)),)))
        return rows

    def unlock(ref):
        import saga
        place, free = getattr(saga.sets, ref), walking()

        def back():
            place.hide = True
            link.keep()

        place.open()
        link.keep()
        link.remember(back, "%s locked again" % title(place))
        note("Unlocked: %s" % title(place))
        if free:
            link.later(lambda: hand_over(open=place), close=False)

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
        """Building and room, as short as possible."""
        names = way(place)
        if len(names) > 1:
            return "%s: %s" % (names[0], names[-1])
        import saga
        owner = getattr(saga.cast, place.ref.split("_")[0], None)
        if place.ref.endswith("_main") or owner is None:
            return names[0]
        return "%s's home: %s" % (title(owner), names[0])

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
        regulars = builtins.set(ref for slot in S["ahead"].values() for ref in slot)
        for who in saga.cast:
            name = title(who)
            if who is saga.cast.anon or not name[:1].isupper():
                continue
            place = now_at(who)
            if place is None and not getattr(who, "type", None) and who.ref not in regulars:
                continue
            yield name, who, place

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

    def look_ahead():
        """Fills S["ahead"] with {time: {character: place}} for this week. Runs
        once each time the People tab is opened, and when the time changes.

        The game has no timetable. It has a rule per character that looks at the
        day, the time and the story, and then moves them. This asks those rules
        about later times and puts everything they touched back."""
        import saga
        S["ahead"].clear()
        start = S["when"] = saga.time.now
        kept = remember_all()
        try:
            for slot in range(start + 1, (start // 4 + 7) * 4):
                saga.time.now = slot
                for who, rule, given in builtins.list(movers()):
                    try:
                        rule(**given)
                    except Exception:
                        pass
                S["ahead"][slot] = builtins.dict(
                    (who.ref, who.where) for who in saga.cast if now_at(who) is not None
                )
                put_back(kept)
        finally:
            put_back(kept)

    def remember_all():
        """A copy of everything the game stores about its world."""
        kept = builtins.list()
        for name, now in link.stores().items():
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

    def opened(tab):
        # The next look at the People tab works out the week again.
        S["ahead"].clear()
        S["when"] = None
        if tab != "people":
            S["who"] = None

    def view_people():
        import saga
        if roaming() and S["when"] != saga.time.now:
            look_ahead()
        if S["who"]:
            return view_person(getattr(saga.cast, S["who"]))
        rows = [dim("Directions and the week ahead:")]
        for name, who, place in by_name(people()):
            rows.append(link.row(name, building(place) if place else "Not around right now", buttons=(link.button("Find", ("e:find", who.ref)),)))
        return rows

    def view_person(who):
        import saga
        place, now = now_at(who), saga.time.now
        rows = [link.row(
            title(who),
            u"Now: %s%s" % (u" \u2192 ".join(way(place)), " (still locked on your map)" if locked(place) else "") if place else "Not around right now",
            buttons=(link.button("Back", ("e:find", None)),),
        )]
        for name, line, text, finished in lines(240):
            if name == title(who):
                rows.append(link.row("Story", text))
        if not roaming():
            rows.append(dim("Finish or leave the current scene first to see the week ahead."))
            return rows
        rows.append(link.row(cells=[(str(i), False) for i in saga.enum.tod]))
        for day in range(now // 4, now // 4 + 7):
            cells = builtins.list()
            for slot in range(day * 4, day * 4 + 4):
                spot = place if slot == now else S["ahead"].get(slot, {}).get(who.ref)
                cells.append((building(spot) if spot else "", slot == now))
            rows.append(link.row(day_name(day), cells=cells))
        rows.append(dim("A forecast from the game's own rules. Story events can change it."))
        return rows

    def day_name(day):
        import saga
        today = saga.time.now // 4
        if day == today:
            return "Today"
        days = builtins.list(saga.enum.dow)
        return str(days[(days.index(saga.time.dow) + day - today) % 7])

    def find(ref):
        S["who"] = ref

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

    def lines(longest):
        """(name, storyline, what to do now, finished)"""
        import saga
        for ref, name in LINES:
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
                    hint = hint[:longest - 3].rstrip() + "..."
                text = "%d%%  %s" % (max(0, done(step)), hint)
            yield title(who) if who is not None else name, line, text, finished

    def view_quests():
        if not roaming():
            return [dim(BUSY)]
        rows = [dim("Save first. Skipped steps don't play, and you don't get their items or unlocks.")]
        for name, line, hint, finished in lines(120):
            rows.append(link.row(name, hint, buttons=[
                link.button(label, ("e:advance", name, line.ref, how), off=finished)
                for how, label in (("step", "Next step"), ("chapter", "Next chapter"), ("end", "Finish"))
            ]))
        return rows

    def advance(name, ref, how):
        import saga
        line = getattr(saga.flow, ref)
        old = line.step
        new = saga.step.null
        if how != "end":
            chapter = old.ref[:5] if old is not None else ""
            for i in steps(line):
                if done(i) > done(old) and (how == "step" or i.ref[:5] != chapter):
                    new = i
                    break

        def move(step):
            # The game's own way to move a storyline along.
            line.next(step)
            link.keep()

        move(new)
        link.remember(lambda: move(old), "%s: back to where it was" % name)
        note("%s: %s" % (name, "finished" if new is saga.step.null else "moved to %d%%" % done(new)))

    # Phone ------------------------------------------------------------------

    def view_phone():
        if not roaming():
            return [dim(BUSY)]
        import saga
        have = saga.prop.anon_phone.cast
        rows = [dim("Tap again to remove. New contacts only have messages once the story sends them.")]
        for name, who in by_name((title(i), i) for i in saga.cast if getattr(i, "type", None)):
            rows.append(link.row(name, buttons=(link.button("Added" if who in have else "Add", ("e:contact", who.ref), on=who in have),)))
        return rows

    def toggle_contact(ref):
        import saga
        who = getattr(saga.cast, ref)

        def flip():
            have = saga.prop.anon_phone.cast
            if who in have:
                have.remove(who)
            else:
                have.append(who)
            link.keep()
            return who in have

        now = flip()
        link.remember(flip, "%s: undone" % title(who))
        note("%s %s" % (title(who), "added to contacts" if now else "removed from contacts"))

    # Mini-games and scenes --------------------------------------------------

    def view_fun():
        if not roaming():
            return [dim(BUSY)]
        return [
            link.row("Mini-games", "Just for fun: money, items and progress stay as they were. To leave, open the editor again and tap Stop.",
                     buttons=[link.button(label, ("e:play", ref)) for ref, label in GAMES]),
            link.row("Scene gallery", "The game's own switch for all scenes. Watching one there does not change your save.", buttons=(
                link.button("All unlocked" if persistent.cookies else "Unlock all", ("e:scenes",), on=persistent.cookies),
                link.button("Open the Cookie Jar", ("e:jar",)),
            )),
        ]

    def idle():
        """What the panel shows when no save is loaded, or in a mini-game."""
        if S["playing"]:
            return (link.row("A mini-game is running", buttons=(link.button("Stop", ("e:stop",)),)),)

    def play(ref):
        """Runs a mini-game as a replay. The game puts everything back
        afterwards, so the result never reaches the save."""
        def begin():
            S["playing"] = True
            try:
                renpy.call_replay("mini." + ref)
            finally:
                S["playing"] = False

        if roaming():
            link.later(begin)

    def stop():
        link.later(renpy.end_replay)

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
        note("All scenes unlocked." if persistent.cookies else "Only scenes you have seen.")

    def open_jar():
        link.later(lambda: renpy.run(store.ShowMenu("cast")))

    # Pregnancy --------------------------------------------------------------

    def mothers():
        """(name, character, stage, baby) for the characters the game has
        pregnancy content for, and whose age in the game's data is over 20."""
        import saga
        for who in saga.cast:
            if "baby" not in (getattr(who, "info", None) or ()):
                continue
            if getattr(who, "womb", None) is None or getattr(who, "baby", None) is None:
                continue
            if (getattr(who, "age", None) or 0) < 21:
                continue
            stage = [k for k, _ in STAGES if who.womb.state is getattr(saga.enum.sow, k)]
            baby = [k for k, _ in BABIES if who.baby.kind is getattr(saga.enum.kob, k)]
            yield title(who), who, stage[0] if stage else "", baby[0] if baby else ""

    def view_baby():
        if not roaming():
            return [dim(BUSY)]
        rows = [dim("Save first. This sets the state only, and doesn't play the story scenes for it.")]
        for name, who, stage, baby in by_name(mothers()):
            rows.append(link.row(name, buttons=(
                [link.button(label, ("e:baby", who.ref, key, None), on=stage == key) for key, label in STAGES]
                + [link.button(label, ("e:baby", who.ref, None, key), on=baby == key, off=stage == "normal") for key, label in BABIES]
            )))
        return rows

    def set_baby(ref, stage, baby):
        import saga
        who = [i[1] for i in mothers() if i[1].ref == ref][0]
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
            link.keep()

        put_baby(state, kind)
        link.remember(lambda: put_baby(*old), "%s: undone" % title(who))
        note("%s updated" % title(who))

    VIEWS = builtins.dict(
        values=view_values, items=view_items, people=view_people, world=view_world,
        quests=view_quests, phone=view_phone, fun=view_fun, baby=view_baby,
    )

    link.register(
        "Summertime Saga", 2, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(give=give, skip=skip, unlock=unlock, find=find, advance=advance, contact=toggle_contact,
                      play=play, stop=stop, scenes=toggle_scenes, jar=open_jar, baby=set_baby),
        opened=opened, idle=idle, forget=lambda: opened(None),
    )
