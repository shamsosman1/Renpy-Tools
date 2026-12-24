# Editor for The Headmaster, for the Renpy Tools app (made for 0.17.3.7).
# Changes money and the school's values, orders from the shop, and time limits
# while the game runs. The students' own stories are left to the game.
# Also brings back two save slots that the game hides on phones.

init 1000 python in renpytools_editor:

    import builtins
    import store
    from store import persistent, renpytools_link as link

    TABS = (("school", "School"), ("shop", "Shop"), ("days", "Days"))

    # variable, label, highest if the game does not say, steps
    VALUES = (
        ("money", "Money", 100000, (100, 1000, 10000)),
        ("grades", "Grades", 50, (1, 5, 10)),
        ("discipline", "Discipline", 50, (1, 5, 10)),
        ("popularity", "Popularity", 100, (1, 5, 10)),
        ("influence", "Influence", 11, (1,)),
        ("horniness", "Horniness", 9, (1,)),
    )

    RULES = (
        ("money", "Money never runs out", "What you spend comes back", ("money",)),
        ("school", "School values never drop", "Grades, discipline, popularity and influence only go up",
         ("grades", "discipline", "popularity", "influence")),
    )

    # What the game itself clears every morning.
    DAILY = (
        "ada_spoke", "alice_spoke", "amy_spoke", "emily_spoke", "harriet_spoke", "izzy_spoke",
        "nina_spoke", "twins_spoke", "cafe_visited",
    )

    # ordered, days so far, finished, label. The game counts to seven.
    BUILDINGS = (
        ("pool_ordered", "pool_count", "pool_unlocked", "Swimming pool"),
        ("cafe_ordered", "cafe_count", "cafe_complete", "Cafeteria"),
    )
    WEEK = 7

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(best=builtins.dict())

    # On a phone the game sets 2 x 2 slots, but draws three columns. After loading
    # a save, only four of the six slots are left, whatever is in the others.
    store.gui.file_slot_cols, store.gui.file_slot_rows = 3, 2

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

    # School -----------------------------------------------------------------

    def highest(name):
        """The game raises these limits in its second chapter."""
        return get(name + "_max") or [i[2] for i in VALUES if i[0] == name][0]

    def view_school():
        rows = [link.value_row(label, ("store", name), 0, highest(name), steps) for name, label, _, steps in VALUES]
        rows.append(link.value_row("Your pay", ("store", "salary"), 0, 100000, (50, 500), sub="What you earn each week"))
        rows.append(link.row("Grades of 100 or more can finish the second chapter. Save first.", kind="dim"))
        for name, label, about, _ in RULES:
            on = name in persistent.renpytools_rules
            rows.append(link.row(label, about, buttons=(link.button("On" if on else "Off", ("e:rule", name), on=on),)))
        for name, label in (("name", "Your first name"), ("surname", "Your last name")):
            if get(name):
                rows.append(link.row(label, value=u"%s" % get(name), entry=(("e:call", name), u"%s" % get(name), "text")))
        return rows

    def toggle_rule(name):
        persistent.renpytools_rules = builtins.tuple(sorted(builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))))
        S["best"].clear()
        note("On, in every save, until you turn it off" if name in persistent.renpytools_rules else "Off")

    def call_me(name, text):
        # These would be read as commands inside the game's lines.
        text = u"".join(i for i in text if i not in u"[]{}").strip()[:30]
        if text and name in ("name", "surname"):
            change(builtins.dict(((name, text),)), "Name")
            note(u"You are %s %s" % (get("name"), get("surname", "")))

    # Shop -------------------------------------------------------------------

    def goods():
        """What the shop offers at this point of the story. Nothing on the first
        day, because the game only starts to count orders after it."""
        return [i for i in get("items", ()) if i.to_show and not i.sold_out] if get("item_ordered") is not None else []

    def view_shop():
        rows = [link.row("Orders are free here. The game delivers them itself on another day, as usual, so the story stays in order.", kind="dim")]
        kind = None
        for i in sorted(goods(), key=lambda i: (i.category, i.name)):
            if i.category != kind:
                kind = i.category
                rows.append(link.row(kind, kind="head"))
            have, coming = get("have_" + i.var_name), get(i.var_name + "_ordered")
            rows.append(link.row(i.name, "You have it" if have else "On its way" if coming else "", buttons=(
                link.button("Order", ("e:order", i.var_name), off=have or coming),)))
        if kind is None:
            rows.append(link.row("The shop has nothing for you yet. It opens after the first day."))
        return rows

    def order(name):
        found = [i for i in goods() if i.var_name == name and not i.is_bought]
        if not found:
            return
        # What the game does when you pay.
        values = builtins.dict(((name + "_ordered", True), ("item_ordered", get("item_ordered") + 1)))
        if name == "viagra":
            # The shop asks which kind. This is the better one.
            values["good_pills_ordered"] = True
        change(values, found[0].name)
        note("%s: on its way" % found[0].name)

    # Days -------------------------------------------------------------------

    def view_days():
        part = [i for i in ("morning", "afternoon", "evening") if get(i)]
        busy = [i for i in DAILY if get(i)]
        rows = [
            link.row("%s, day %s" % (get("weekday", "Monday"), get("day", 1)), part[0].capitalize() if part else ""),
            link.row("Talk again today", "Everyone you have talked to today has time for you again", buttons=(
                link.button("Do it", ("e:free",), off=not busy),)),
            link.row("Building work", kind="head"),
        ]
        for ordered, count, done, label in BUILDINGS:
            days = get(count, 0)
            state = "Finished" if get(done) else "%d of %d days" % (min(days, WEEK), WEEK) if get(ordered) else "Not ordered yet"
            rows.append(link.row(label, state, buttons=(
                link.button("Ready tomorrow", ("e:build", count), off=get(done) or not get(ordered) or days >= WEEK - 1),)))
        return rows

    def free_up():
        change(builtins.dict((i, False) for i in DAILY if get(i)), "Talk again")
        note("Everyone has time for you again")

    def build(count):
        for ordered, i, done, label in BUILDINGS:
            if i == count and get(ordered) and not get(done):
                change(builtins.dict(((count, WEEK - 1),)), label)
                note("%s: ready tomorrow" % label)

    # Rules ------------------------------------------------------------------

    def hold():
        """Returns True when something had to be put right."""
        changed = False
        for rule, _, _, names in RULES:
            if rule not in persistent.renpytools_rules:
                continue
            for name in names:
                now, best = get(name), S["best"].get(name)
                if now is None:
                    continue
                if best is not None and now < min(best, highest(name)):
                    setattr(store, name, min(best, highest(name)))
                    changed = True
                else:
                    S["best"][name] = now
        if changed:
            link.keep()
        return changed

    VIEWS = builtins.dict(school=view_school, shop=view_shop, days=view_days)

    link.register(
        "The Headmaster", 2, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(rule=toggle_rule, call=call_me, order=order, free=free_up, build=build),
        hold=hold, forget=lambda: S["best"].clear(),
    )
