# Editor for Midnight Shifts with Femboy, for the Renpy Tools app (made with the
# PC version of March 2026). It also works in the Android demo, which stops after
# the second story event.
# Changes money, affection, the day, and what can be done each day while the
# game runs. The story events themselves are left to the game.

init 1000 python in renpytools_editor:

    import builtins
    import store
    from store import persistent, renpy, renpytools_link as link

    TABS = (("game", "Game"), ("story", "Story"))

    # what the game checks before it lets you do these once more
    DAILY = ("actionwork", "actionsoratalk", "actionrestroom")

    RULES = (
        ("money", "Money never runs out", "What you spend comes back"),
        ("daily", "No daily limits", "Work, talk to Sora, give gifts and use the restroom as often as you like"),
    )

    # affection the game asks for, its own name for the event, what says it was seen
    EVENTS = (
        (20, "First Contact", "heartevent1happen"),
        (40, "Buddy Level", "heartevent2happen"),
        (60, "Close Bond", "heartevent3happen"),
        (80, "Intimate", "heartevent4happen"),
        (100, "Soulmates", "heartevent5happen"),
    )
    CAMERAS = 80000

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(money=None)

    if persistent.renpytools_rules is None:
        persistent.renpytools_rules = ()

    def note(text):
        link.S["note"] = text

    def get(name, other=None):
        return getattr(store, name, other)

    def change(values, label):
        """Sets several values of the game at once, to be undone together."""
        old = builtins.dict((k, get(k)) for k in values)

        def put(what):
            for k, v in what.items():
                setattr(store, k, v)
            link.keep()

        put(values)
        link.remember(lambda: put(old), "%s undone" % label)

    def here(seen):
        """The demo offers later events too, but crashes because it has no scene for them."""
        return renpy.has_label(seen.replace("happen", ""))

    # Game -------------------------------------------------------------------

    def affection_row():
        """The game draws the hearts of all events that are due on top of each
        other, and the last one wins. So stop short of the one after the next."""
        due = [i for i in EVENTS if not get(i[2])]
        if due and here(due[0][2]):
            most, about = min(100, due[0][0] + 19), "The next story event, %s, comes at %d%%" % (due[0][1], due[0][0])
        elif due:
            most, about = due[0][0] - 1, "This version of the game has no story events after this"
        else:
            most, about = 100, "You have seen all the events it brings"
        return link.value_row("Sora's affection", ("store", "sorapoint"), 0, max(most, get("sorapoint", 0)), (1, 5, 20), sub=about)

    def view_game():
        rows = [link.value_row("Money", ("store", "money"), 0, 999999999, (1000, 10000, 100000)), affection_row()]
        for name, label, about in RULES:
            on = name in persistent.renpytools_rules
            rows.append(link.row(label, about, buttons=(link.button("On" if on else "Off", ("e:rule", name), on=on),)))
        busy = [i for i in DAILY if get(i)]
        rows.append(link.row("Do everything again today", "You can work, talk and use the restroom once more", buttons=(
            link.button("Do it", ("e:free",), off=not busy),)))
        today = get("current_weekday_index")
        rows.append(link.row("Day of the week", "Sora does other things at the weekend", buttons=[
            link.button(day[:3], ("e:day", n), on=n == today) for n, day in enumerate(get("weekdays", ()))]))
        if persistent.MC_Name:
            rows.append(link.row("Your name", value=persistent.MC_Name, entry=(("e:call",), persistent.MC_Name, "text")))
        return rows

    def toggle_rule(name):
        persistent.renpytools_rules = builtins.tuple(sorted(builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))))
        S["money"] = None
        note("On, in every save, until you turn it off" if name in persistent.renpytools_rules else "Off")

    def free_up():
        change(builtins.dict((i, False) for i in DAILY if get(i)), "Do everything again")
        note("You can do everything again today")

    def set_day(n):
        change(builtins.dict(current_weekday_index=n), "Day")
        note("It is %s now" % get("weekdays")[n])

    def call_me(text):
        # These would be read as commands inside the game's lines.
        text = u"".join(i for i in text if i not in u"[]{}").strip()[:30]
        if text:
            old = persistent.MC_Name

            def put(name):
                persistent.MC_Name = name
                # The demo's lines use this one.
                store.MC_Name = name
                link.keep()

            put(text)
            link.remember(lambda: put(old), "Name undone")
            note(u"You are %s" % text)

    # Story ------------------------------------------------------------------

    def view_story():
        rows = [link.row("When an event is ready, a heart appears in the shop. Tap it there to play the event.", kind="dim")]
        ready = True
        for need, label, seen in EVENTS:
            if get(seen):
                rows.append(link.row(label, "Seen"))
                continue
            if not here(seen):
                rows.append(link.row(label, "Not in this version of the game"))
                continue
            cameras = need == 60 and not get("camerahappened")
            enough = get("sorapoint", 0) >= need and not (cameras and get("money", 0) < CAMERAS)
            about = "Needs %d%% affection" % need
            if cameras:
                about += " and the cameras from the shop, for %s" % "{:,}".format(CAMERAS)
            if not ready:
                about = "Comes after the one before it"
            elif enough:
                about = "Ready. Buy the cameras in the shop first." if cameras else "Ready in the shop"
            rows.append(link.row(label, about, buttons=(link.button("Get ready", ("e:ready", need), off=enough or not ready),)))
            ready = False
        return rows

    def make_ready(need):
        if not all(here(seen) for at, _, seen in EVENTS if at == need):
            return
        values = builtins.dict(sorapoint=max(need, get("sorapoint", 0)))
        if need == 60 and not get("camerahappened"):
            values["money"] = max(CAMERAS, get("money", 0))
        change(values, "Get ready")
        note("Ready. The heart appears in the shop.")

    # Rules ------------------------------------------------------------------

    def hold():
        """Returns True when something had to be put right."""
        changed = False
        if "money" in persistent.renpytools_rules:
            now = get("money")
            if S["money"] is not None and now < S["money"]:
                store.money = S["money"]
                changed = True
            else:
                S["money"] = now
        if "daily" in persistent.renpytools_rules:
            for name in DAILY:
                if get(name):
                    setattr(store, name, False)
                    changed = True
        if changed:
            link.keep()
        return changed

    def forget():
        S["money"] = None

    VIEWS = builtins.dict(game=view_game, story=view_story)

    link.register(
        "Midnight Shifts with Femboy", 1, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(rule=toggle_rule, free=free_up, day=set_day, call=call_me, ready=make_ready),
        hold=hold, forget=forget,
    )
