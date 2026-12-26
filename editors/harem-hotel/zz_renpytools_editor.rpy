# Editor for Harem Hotel, for the Renpy Tools app (made for 0.19.1).
# Changes money, time, the girls' values, outfits, the bar and the garden while the game runs.
# The game says that every character is 18 or older. Ally (A11-Y), the android's child, stays out.

init 1000 python in renpytools_editor:

    import builtins
    import store
    from store import persistent, renpytools_link as link

    TABS = (("hotel", "Hotel"), ("girls", "Girls"), ("clothes", "Outfits"), ("bar", "Bar"), ("rules", "Rules"))

    # name, start of her values, what the game calls her events, who else has her level
    GIRLS = (
        ("Lin", "lin", "lin", "lin"), ("Kali", "kali", "kali", "kali"), ("Ashley", "ash", "ashley", "ash"), ("Maria", "mar", "maria", "mar"),
        ("Felicity", "fel", "twins", "twin"), ("Emma", "em", "twins", "twin"), ("Autumn", "aut", "autumn", "aut"),
        ("Android", "bot", "android", "bot"),
    )
    VALUES = (("ob", "Obedience"), ("aff", "Affection"), ("lust", "Lust"), ("slut", "Sluttiness"), ("ex", "Exhibitionism"), ("sub", "Submission"))

    # label, bought, given. Without the third one, the game uses it as soon as it is bought.
    OUTFITS = builtins.dict(
        lin=(("Heart", "haslinhearts", None), ("Rope", "hasbondage", None), ("Cutiepie", "haslincutie", "linhascutie"), ("Goth", "haslingoth", "linhasgoth"),
            ("Harem set", "haslinharem", "linhasharem"), ("Slut", "haslinslut", "linhasslut")),
        kali=(("Rope", "haskalirope", None), ("Bunny", "haskalibun", "kalihasbun"), ("Goth", "haskaligoth", "kalihasgoth"), ("Harem set", "haskaliharem", "kalihasharem"),
            ("Lingerie", "haskalilin", "kalihaslin"), ("Slut", "haskalislut", "kalihasslut")),
        ash=(("Rope", "hasashrope", None), ("Bunny", "hasashbun", "ashhasbun"), ("Goth", "hasashgoth", "ashhasgoth"), ("Harem set", "hasashharem", "ashhasharem"),
            ("Lingerie", "hasashlin", "ashhaslin"), ("Slut", "hasashslut", "ashhasslut")),
        mar=(("Rope", "hasmarrope", None), ("Bunny", "hasmarbun", "marhasbun"), ("Goth", "hasmargoth", "marhasgoth"), ("Harem set", "hasmarharem", "marhasharem"),
            ("Lingerie", "hasmarlin", "marhaslin"), ("Slut", "hasmarslut", "marhasslut")),
        fel=(("Rope", "hasfelrope", None), ("Catgirl", "hasfelcat", "felhascat"), ("Goth", "hasfelgoth", "felhasgoth"), ("Slut", "hasfelslut", "felhasslut")),
        em=(("Rope", "hasemmarope", None), ("Slut", "hasemslut", "emhasslut")),
        aut=(),
        # Her Human Kit is part of the story, so it is not here.
        bot=(("Submission set", "hasbotrope", None), ("Cowgirl", "haswest", None), ("Goth", "hasbotgoth", "bothasgoth"), ("Harem set", "hasbotveil", "bothasveil"),
            ("Lingerie", "hasbotlin", "bothaslin"), ("Ninja", "hasbotnin", "bothasnin"), ("Slut", "hasbotslut", "bothasslut")),
    )

    # what the game's own code calls it, label
    BAR = (
        ("bar_drinks", "All drinks"), ("bar_seats", "All seats"), ("bar_surround", "Surround sound"), ("bar_food", "Food"),
        ("bar_livemusic", "Live music"), ("bar_egames", "Electronic games"), ("bar_specialad", "Special advertisement"),
        ("BT_bartender", "Bartender training"), ("BT_mixology", "Mixology training"),
        ("BM_DrunkenDwarf", "Music: Drunken Dwarf"), ("BM_DrivingHome", "Music: Driving Home"), ("BM_Grief", "Music: Grief"),
        ("BM_Memories", "Music: Memories"), ("BM_SilentDawn", "Music: Silent Dawn"), ("BM_RainyDay", "Music: Rainy Day"),
    )
    # What those switches change, to be put back by "Undo".
    BAR_VALUES = """barmusicbard barmusicdriving barmusicgrief barmusicmemories barmusicsilent barmusicrain buybarmusic buyallmusic
        buybarmusicbard buybarmusicdriving buybarmusicgrief buybarmusicmemories buybarmusicsilent buybarmusicrain bartrain sportsday
        barttrain mixology drinksbought buywhisky buywine buytequila buyvodka buygin buycider buyspirit buybarchair seatsbought
        surroundsound barfoodamenities barlivemusic barregames barspecialad""".split()

    RULES = (
        ("money", "Money never runs out", "What you spend comes back"),
        ("wait", "No waiting between events", "The next event of every girl can start the same day"),
        ("drop", "Her values never drop", "Obedience, affection and the others only go up"),
        ("daily", "No daily limits", "What the girls only do once a day can be asked again at once"),
    )
    # What the game itself clears every morning. The morning visits are not here: they start by themselves, so they would never end.
    DAILY = """lin_spank lin_pet lin_takeoff lin_skirtlift syl_spank syl_pet syl_takeoff bot_spank bot_pet bot_takeoff bot_skirtlift
        ash_nudes_today kali_nudes_today fel_nudes_today em_nudes_today deliver_today cooked_meal_today""".split()

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(who="lin", best=builtins.dict())

    if persistent.renpytools_rules is None:
        persistent.renpytools_rules = ()

    def note(text):
        link.S["note"] = text

    def get(name, other=None):
        return getattr(store, name, other)

    def rule(name):
        return name in persistent.renpytools_rules

    def change(values, label):
        """Sets several values of the game at once, to be undone together."""
        old = builtins.dict((k, get(k)) for k in values if hasattr(store, k))

        def put(what):
            for k, v in what.items():
                if k in old:
                    setattr(store, k, v)
            link.keep()

        put(values)
        link.remember(lambda: put(old), "%s undone" % label)

    def girl():
        return [i for i in GIRLS if i[1] == S["who"]][0]

    def met(who):
        return get(who[3] + "_friendship", 0) > 0

    def called(who):
        # The player gives the android her name.
        return u"%s" % get("botname", who[0]) if who[1] == "bot" else who[0]

    def choose():
        return link.row(buttons=[link.button(called(i), ("e:who", i[1]), on=i[1] == S["who"]) for i in GIRLS if met(i) or i[1] == "lin"])

    def set_who(name):
        S["who"] = name

    # Hotel ------------------------------------------------------------------

    TIMES = ((1, "Morning"), (2, "Noon"), (3, "Evening"), (4, "Night"))

    def view_hotel():
        rows = [
            link.value_row("Money", ("store", "money"), 0, 999999, (100, 1000, 10000)),
            link.row("Day %d" % get("day", 0), "Go to another room and back, and the hotel shows the new time", buttons=[
                link.button(label, ("e:time", n), on=get("time_of_day") == n) for n, label in TIMES]),
        ]
        waiting = [i for i in waits() if i.current_delay > 0]
        rows.append(link.row("Waiting for events", "%d characters have a pause of some days before their next event" % len(waiting) if waiting else "Nobody makes you wait", buttons=(
            link.button("End the wait", ("e:now",), off=not waiting),)))
        plots = [i for i in (get("GARDEN") or {}).get("plots", ()) if i.get("crop")]
        if plots:
            rows.append(link.row("Garden", "%d plants" % len(plots), buttons=(link.button("Full-grown now", ("e:grow",)),)))
        for name, label in (("name", "Your name"),):
            rows.append(link.row(label, value=u"%s" % get(name), entry=(("e:call", name), u"%s" % get(name), "text")))
        return rows

    def set_time(n):
        change(builtins.dict(time_of_day=n), "Time")
        note(dict(TIMES)[n])

    def waits():
        """Everyone with events that wait some days for each other."""
        return [i for i in vars(store).values() if isinstance(i, store.Girl)]

    def end_waits():
        old = [(i.name, i.current_delay) for i in waits()]

        def put(days):
            for i in waits():
                i.current_delay = days.get(i.name, i.current_delay)
            link.keep()

        put(builtins.dict((name, 0) for name, _ in old))
        link.remember(lambda: put(builtins.dict(old)), "Waiting undone")
        note("The next events can start now")

    def grow():
        plots = store.GARDEN["plots"]
        old = [(n, i["crop"]["stage"]) for n, i in enumerate(plots) if i["crop"] is not None]
        store.grow_all_crops()
        link.keep()

        def back():
            for n, stage in old:
                if store.GARDEN["plots"][n]["crop"] is not None:
                    store.GARDEN["plots"][n]["crop"]["stage"] = stage
            link.keep()

        link.remember(back, "Garden undone")
        note("Everything is full-grown")

    def call_me(name, text):
        # These would be read as commands inside the game's lines.
        text = u"".join(i for i in text if i not in u"[]{}").strip()[:30]
        if text and name == "name":
            change(builtins.dict(name=text), "Name")
            note(u"You are %s" % text)

    # Girls ------------------------------------------------------------------

    def view_girls():
        who = girl()
        rows = [choose()]
        level = get(who[3] + "_friendship", 0)
        rows.append(link.row("Level %d" % level, "The level is the story itself, so it only goes up through her events", kind="dim"))
        for name, label in VALUES:
            path = ("store", "%s_%s" % (who[1], name))
            if link.read(path) is not None:
                rows.append(link.value_row(label, path, 0, 100, (1, 5)))
        rows.append(link.row("Most scenes ask for 10 or less.", kind="dim"))
        return rows

    # Outfits ----------------------------------------------------------------

    def view_clothes():
        who = girl()
        rows = [choose(), link.row("She takes them without the usual question whether she is ready for it. Her values stay as they are.", kind="dim")]
        for label, bought, given in OUTFITS[who[1]]:
            if not hasattr(store, bought):
                continue
            has = get(given or bought)
            rows.append(link.row(label, "She has it" if has else "Bought, not given yet" if get(bought) else "", buttons=(
                link.button("Give it to her", ("e:give", who[1], bought), off=has, on=has),)))
        if len(rows) == 2:
            rows.append(link.row("The shop has no outfits for her that can be given.", kind="dim"))
        else:
            rows.append(link.row("You find them in the menus where you choose what she wears. The scene where she tries it on is skipped.", kind="dim"))
        return rows

    def give(who, bought):
        label, _, given = [i for i in OUTFITS[who] if i[1] == bought][0]
        # The shop shows it as sold then, like after buying it there.
        # The cowgirl set has two such values: buywest and buybotwest. Names the game does not have are passed over.
        values = builtins.dict(((bought, True), ("buy" + bought[3:], 1), ("buybot" + bought[3:], 1)))
        if given:
            values[given] = True
        change(values, label)
        note("%s: she has it now" % label)

    # Bar --------------------------------------------------------------------

    def view_bar():
        if not get("bardone"):
            return [link.row("You do not have the bar yet", "It opens in the story", kind="dim")]
        rows = [
            link.value_row("Money from each guest", ("store", "patronmoney"), 0, 9999, (1, 10)),
            link.row("Televisions", value="%s / 4" % get("bartv", 0), buttons=(link.button("+", ("e:screens",), off=get("bartv", 0) >= 4),)),
        ]
        for name, label in BAR:
            on = getattr(store.cheat_upgrades, "has_" + name)
            rows.append(link.row(label, buttons=(link.button("On" if on else "Off", ("e:bar", name), on=on),)))
        return rows

    def set_bar(name):
        old = builtins.dict((i, get(i)) for i in BAR_VALUES if hasattr(store, i))
        # The game's own code, which also sees to what belongs together.
        getattr(store.cheat_upgrades, "toggle_" + name)()
        link.keep()

        def back():
            for i, value in old.items():
                setattr(store, i, value)
            link.keep()

        link.remember(back, "Bar undone")

    def add_screen():
        change(builtins.dict(bartv=min(4, get("bartv", 0) + 1)), "Televisions")

    # Rules ------------------------------------------------------------------

    def view_rules():
        rows = [link.row("Rules count in every save, until you turn them off.", kind="dim")]
        for name, label, about in RULES:
            rows.append(link.row(label, about, buttons=(link.button("On" if rule(name) else "Off", ("e:rule", name), on=rule(name)),)))
        return rows

    def toggle_rule(name):
        persistent.renpytools_rules = builtins.tuple(sorted(builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))))
        S["best"].clear()
        note("On, in every save, until you turn it off" if rule(name) else "Off")

    KEPT = [who[1] + "_" + name for who in GIRLS for name, _ in VALUES if name != "lust"]

    def hold():
        """Returns True when something had to be put right."""
        changed = False
        if rule("wait"):
            for i in waits():
                if i.current_delay > 0:
                    i.current_delay = 0
                    changed = True
        for name in DAILY if rule("daily") else ():
            if get(name):
                setattr(store, name, False)
                changed = True
        for name in (["money"] if rule("money") else []) + (KEPT if rule("drop") else []):
            now, best = get(name), S["best"].get(name)
            if now is None:
                continue
            if best is not None and now < best:
                setattr(store, name, best)
                changed = True
            else:
                S["best"][name] = now
        if changed:
            link.keep()
        return changed

    VIEWS = builtins.dict(hotel=view_hotel, girls=view_girls, clothes=view_clothes, bar=view_bar, rules=view_rules)

    link.register(
        "Harem Hotel", 3, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(who=set_who, time=set_time, now=end_waits, grow=grow, call=call_me, give=give, bar=set_bar, screens=add_screen, rule=toggle_rule),
        hold=hold, forget=lambda: S["best"].clear(),
    )
