# Editor for Witch Trainer Silver, for the Renpy Tools app (made for 1.50.0).
# Changes money, items, time, characters, clothes and rules while the game runs.

init 1000 python in renpytools_editor:

    import builtins
    import re
    import store
    from store import persistent, renpy, renpytools_link as link

    TABS = (("money", "Money"), ("items", "Items"), ("time", "Time"), ("people", "People"), ("clothes", "Outfits"), ("rules", "Rules"))
    ENV = ("store.states", "env")

    MONEY = (
        ("gold", "Gold"), ("tokens", "Tokens"), ("gryffindor", "Gryffindor"), ("slytherin", "Slytherin"),
        ("ravenclaw", "Ravenclaw"), ("hufflepuff", "Hufflepuff"),
    )

    KINDS = (
        ("gifts", "Gifts"), ("ingredients", "Ingredients"), ("potions", "Potions"),
        ("books", "Books"), ("decorations", "Decorations"), ("quest items", "Quest"),
    )

    WEATHER = ("clear", "cloudy", "overcast", "rain", "storm", "snow", "blizzard")

    PEOPLE = (
        ("her", "Hermione"), ("cho", "Cho"), ("lun", "Luna"), ("sus", "Susan"),
        ("ast", "Astoria"), ("ton", "Tonks"), ("sna", "Snape"),
    )
    DRESSED = (("hermione", "Hermione"), ("cho", "Cho"), ("luna", "Luna"), ("susan", "Susan"), ("astoria", "Astoria"), ("tonks", "Tonks"))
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
        ("duel", "Can't lose the wand duel", "Your health stays full in the duel with Snape. Not for card games"),
    )

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(kind="gifts", who="her", doll="hermione", stock=builtins.dict(), weather=None, names=None)

    # The rules of the older mod carry on. They are the same.
    if persistent.renpytools_rules is None:
        persistent.renpytools_rules = tuple(persistent.live_editor_rules or ())

    # The game's own close button asks for this setting, but 1.50.0 never makes
    # it. Card duels, the puzzle and the photo studio crash without it.
    store.settings.prefs.setdefault("theme", "light")

    def note(text):
        link.S["note"] = text

    # Reading the game -------------------------------------------------------

    def env():
        """The object that holds money and time."""
        return store.states.env

    def roaming():
        """True while the office waits for a tap, with nobody visiting. The
        game's own room_menu_active is off during scenes, menus and skips."""
        return (
            renpy.context_nesting_level() == 0
            and store.room_menu_active
            and store.states.active_girl is None
            and renpy.get_screen("main_room") is not None
            and not any(renpy.get_screen(i) is not None for i in ("say", "choice", "input"))
        )

    def rule(name):
        return name in persistent.renpytools_rules

    def change(find, attribute, value, label):
        """Sets a value and records how to undo it. `find` returns the object
        afresh each time, because loading a save replaces the objects."""
        def put(value):
            setattr(find(), attribute, value)
            link.keep()

        old = getattr(find(), attribute)
        put(value)
        new = getattr(find(), attribute)
        if new != old:
            link.remember(lambda: put(old), "%s undone" % label)
        return new

    # Money ------------------------------------------------------------------

    def view_money():
        return [link.value_row(label, ENV + (key,), 0, 99999, (100, 1000, 10000)) for key, label in MONEY]

    # Items ------------------------------------------------------------------

    def item(name):
        return getattr(store, name)

    def items(kind):
        """(name, variable, how many, most you can have)"""
        if S["names"] is None:
            S["names"] = builtins.tuple(k for k, v in vars(store).items() if isinstance(v, store.Item))
        rows = builtins.list(
            (item(k).name, k, item(k).owned, item(k).limit) for k in S["names"] if item(k).type == kind
        )
        rows.sort(key=lambda row: row[0].lower())
        return rows

    def view_items():
        rows = [link.row(buttons=[link.button(label, ("e:kind", kind), on=S["kind"] == kind) for kind, label in KINDS])]
        if S["kind"] == "quest items":
            rows.append(link.row("Quest items can confuse the story. Save first.", kind="dim"))
        rows.append(link.row("All of these", "Ten of each, or as many as you can have", buttons=(link.button("Add", ("e:fill", S["kind"])),)))
        for name, variable, have, limit in items(S["kind"]):
            rows.append(link.row(name, value=str(have), buttons=(
                link.button(u"\u2212", ("e:give", variable, -1), off=not have),
                link.button("+", ("e:give", variable, 1), off=have >= limit),
                link.button("+10", ("e:give", variable, 10), off=have >= limit or limit < 2),
            )))
        return rows

    def set_kind(kind):
        S["kind"] = kind

    def give(variable, amount):
        thing = item(variable)
        value = change(lambda: item(variable), "owned", max(0, thing.owned + amount), thing.name)
        S["stock"][variable] = value
        note("%s: %d" % (thing.name, value))

    def fill(kind):
        old = builtins.dict()
        for _, variable, have, limit in items(kind):
            want = min(limit, 10)
            if have < want:
                old[variable] = have
                item(variable).owned = want
                S["stock"][variable] = want

        def back():
            for variable, have in old.items():
                item(variable).owned = have
                S["stock"][variable] = have
            link.keep()

        link.keep()
        if old:
            link.remember(back, "%s undone" % kind.capitalize())
        note("Added to %d items" % len(old))

    # Time -------------------------------------------------------------------

    def view_time():
        now, free = env(), roaming()
        label, about = ("night_start", "Skip to night") if now.daytime else ("day_start", "Skip to the next day")
        return [
            link.row("Day %d, %s" % (now.day, "daytime" if now.daytime else "night"), "" if free else "Go back to the office to use these two.", buttons=(
                link.button(about, ("e:go", label), off=not free), link.button("Game's own cheat menu", ("e:go", "cheats"), off=not free))),
            link.value_row("Day number", ENV + ("day",), 1, 99999, (1, 10), sub="Changes the counter only, nothing plays"),
            link.row("Weather", buttons=[link.button(i.capitalize(), ("e:weather", i), on=now.weather == i) for i in WEATHER]),
        ]

    def set_weather(name):
        change(env, "weather", name, "Weather")
        S["weather"] = name
        note("Weather: %s" % name)

    def go(label):
        """Leaves the office for one of the game's own labels."""
        if roaming():
            link.later(lambda: renpy.jump(label))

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

    def view_people():
        key = S["who"]
        who, name = person(key), dict(PEOPLE)[key]
        rows = [link.row(buttons=[link.button(label, ("e:who", i), on=i == key) for i, label in PEOPLE])]
        for attribute, label, amount in STEPS:
            now, most = getattr(who, attribute), highest(key, attribute)
            rows.append(link.row(label, value="%d / %d" % (now, most), buttons=(
                link.button(u"\u2212", ("e:step", key, attribute, -amount), off=now <= (1 if attribute == "tier" else 0)),
                link.button("+", ("e:step", key, attribute, amount), off=now >= most),
            )))
        rows.append(link.row("Stage decides which events can appear. Going up a stage skips the events before it, so save first.", kind="dim"))
        for attribute, label in SWITCHES:
            if hasattr(who, attribute):
                on = getattr(who, attribute)
                rows.append(link.row(label, buttons=(link.button("On" if on else "Off", ("e:flip", key, attribute), on=on),)))
        rows.append(link.row("Free again today", "Clears what %s has already done today" % name, buttons=(link.button("Do it", ("e:free", key)),)))
        return rows

    def set_who(key):
        S["who"] = key

    def step(key, attribute, amount):
        who, name = person(key), dict(PEOPLE)[key]
        label = [i[1] for i in STEPS if i[0] == attribute][0].lower()
        old, before = getattr(who, attribute), who.level
        new = max(1 if attribute == "tier" else 0, min(highest(key, attribute), old + amount))
        setattr(who, attribute, new)
        if attribute == "tier":
            # A stage is meant to start at a certain level, so match it.
            scores = store.journal.character_scores
            lowest = scores.get(JOURNAL.get(key), scores["default"]).get(new, {}).get("min", 0)
            if who.level < lowest:
                who.level = min(lowest, highest(key, "level"))
        link.keep()

        def back():
            person(key).level = before
            setattr(person(key), attribute, old)
            link.keep()

        link.remember(back, "%s: %s undone" % (name, label))
        note("%s: %s %d" % (name, label, new))

    def flip(key, attribute):
        label = "%s: %s" % (dict(PEOPLE)[key], dict(SWITCHES)[attribute].lower())
        on = change(lambda: person(key), attribute, not getattr(person(key), attribute), label)
        note("%s %s" % (label, "on" if on else "off"))

    DAILY = ("busy", "chatted", "gifted")

    def free_up(key):
        """Clears what a person has already done today."""
        who = person(key)
        found = [i for i in DAILY if getattr(who, i, False)]
        for i in found:
            setattr(who, i, False)
        return bool(found)

    def new_day_for(key):
        old = [(i, getattr(person(key), i)) for i in DAILY if hasattr(person(key), i)]
        free_up(key)
        link.keep()

        def back():
            for i, value in old:
                setattr(person(key), i, value)
            link.keep()

        link.remember(back, "%s: undone" % dict(PEOPLE)[key])
        note("%s is free again today" % dict(PEOPLE)[key])

    # Outfits ----------------------------------------------------------------

    # The game's wardrobe asks these two whether someone's level is high enough.
    # Nobody's level changes, so nothing else in the game opens.
        level_enough = store.wardrobe.wardrobe_check_equip
    unequip_enough = store.wardrobe.wardrobe_check_unequip
    outfit_enough = store.wardrobe.wardrobe_check_equip_outfit
    blacklist_enough = store.wardrobe.wardrobe_check_blacklist
    fallback_needed = store.wardrobe.wardrobe_fallback_required

    store.wardrobe.wardrobe_check_equip = lambda item: rule("clothes") or level_enough(item)
    store.wardrobe.wardrobe_check_unequip = lambda item: rule("clothes") or unequip_enough(item)
    store.wardrobe.wardrobe_check_equip_outfit = lambda outfit: rule("clothes") or outfit_enough(outfit)
    store.wardrobe.wardrobe_check_blacklist = lambda item: rule("clothes") or blacklist_enough(item)
    store.wardrobe.wardrobe_fallback_required = lambda item: False if rule("clothes") else fallback_needed(item)

    def doll():
        return getattr(store, S["doll"])

    def level_of(outfit):
        return max(builtins.list(i.level for i in outfit.group) + [0])

    def outfits():
        return [i for i in doll().outfits if i.name and not i.hidden]

    def view_clothes():
        name, who = dict(DRESSED)[S["doll"]], person(S["doll"][:3])
        rows = [
            link.row(buttons=[link.button(label, ("e:doll", i), on=i == S["doll"]) for i, label in DRESSED]),
            link.row("Any clothes at any level", "The game's own wardrobe then lets everyone put on everything they own. Nobody's level changes",
                buttons=(link.button("On" if rule("clothes") else "Off", ("e:rule", "clothes"), on=rule("clothes")),)),
        ]
        if not who.unlocked:
            return rows + [link.row("%s cannot be summoned yet" % name, "Her clothes are here as soon as you have met her in the story", kind="dim")]
        if not who.wardrobe_unlocked:
            rows.append(link.row("Her wardrobe is still closed", "The game opens it a little later in the story", buttons=(link.button("Open it", ("e:flip", S["doll"][:3], "wardrobe_unlocked")),)))
        rows.append(link.row("All her outfits", "They are in her wardrobe then. Some belong to a later part of the story", buttons=(
            link.button("Get", ("e:own", None), off=all(i.unlocked for i in outfits())),)))
        for outfit in sorted(outfits(), key=lambda i: str(i.name)):
            needs = level_of(outfit)
            rows.append(link.row(str(outfit.name), "Needs level %d in the game" % needs if needs else "", buttons=(
                link.button("Wear", ("e:wear", outfit._hash)),
                link.button("Have it" if outfit.unlocked else "Get", ("e:own", outfit._hash), on=outfit.unlocked, off=outfit.unlocked))))
        return rows

    def set_doll(name):
        S["doll"] = name

    def own(which):
        """Puts outfits in the wardrobe, without buying them."""
        name = S["doll"]
        new = [i for i in outfits() if not i.unlocked and which in (None, i._hash)]
        # By name, because loading a save replaces the objects.
        looks = builtins.set(i._hash for i in new)
        parts = builtins.set(i.id for o in new for i in builtins.list(o.group) + builtins.list(o.addons) if not i.unlocked)
        for i in new:
            i.unlock()
        link.keep()

        def back():
            for i in getattr(store, name).outfits:
                if i._hash in looks:
                    i.unlocked = False
            for i in getattr(store, name).wardrobe_list:
                if i.id in parts:
                    i.unlocked = False
            link.keep()

        if new:
            link.remember(back, "%s: undone" % dict(DRESSED)[name])
        note("%d outfits added" % len(new))

    def wearing(who):
        return builtins.list((i.id, builtins.list(tuple(c) for c in i.color) if i.color else None) for i in (v[0] for v in who.states.values()) if i is not None)

    def finish(name):
        """The game puts this one on when she comes in the next time."""
        getattr(store, name[:3] + "_outfit_last").save()
        link.keep()
        renpy.restart_interaction()

    def wear(which):
        name, who = S["doll"], doll()
        outfit = [i for i in outfits() if i._hash == which][0]
        old = wearing(who)
        for i in outfit.group:
            i.unlock()
        who.equip(outfit)
        finish(name)

        def back():
            who = getattr(store, name)
            who.unequip("clothes", "makeup")
            for id, color in old:
                for item in who.wardrobe_list:
                    if item.id == id:
                        if color:
                            item.set_color(color)
                        who.equip(item)
                        break
            finish(name)

        link.remember(back, "%s: undone" % dict(DRESSED)[name])
        note("%s wears: %s" % (dict(DRESSED)[name], outfit.name))

    # Rules ------------------------------------------------------------------

    def view_rules():
        rows = [link.row("Rules count in every save, until you turn them off.", kind="dim")]
        for name, label, about in RULES:
            rows.append(link.row(label, about, buttons=(link.button("On" if rule(name) else "Off", ("e:rule", name), on=rule(name)),)))
        return rows

    def toggle_rule(name):
        rules = builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))
        persistent.renpytools_rules = tuple(sorted(rules))
        S["stock"].clear()
        S["weather"] = env().weather if name == "weather" and name in rules else None
        note("On, in every save, until you turn it off" if name in rules else "Off")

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
                    if have < S["stock"].get(variable, 0):
                        item(variable).owned = S["stock"][variable]
                        changed = True
                    else:
                        S["stock"][variable] = have
        if rule("mail"):
            for i in builtins.list(store.mailbox.letters) + builtins.list(store.mailbox.parcels):
                if getattr(i, "wait", 0) > 0:
                    i.wait = 0
                    changed = True
        if rule("weather"):
            if S["weather"] is None:
                S["weather"] = env().weather
            elif env().weather != S["weather"]:
                env().weather = S["weather"]
                changed = True
        if changed:
            link.keep()
        return changed

    def hold():
        if not persistent.renpytools_rules:
            return False
        if rule("duel") and store.duel.genie_hp < store.duel.genie_max_hp:
            store.duel.genie_hp = store.duel.genie_max_hp
        return roaming() and apply_rules()

    def forget():
        S["stock"].clear()
        S["weather"] = None

    VIEWS = builtins.dict(money=view_money, items=view_items, time=view_time, people=view_people, clothes=view_clothes, rules=view_rules)

    link.register(
        "Witch Trainer Silver", 3, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(kind=set_kind, give=give, fill=fill, go=go, weather=set_weather, who=set_who, step=step, flip=flip, free=new_day_for, rule=toggle_rule, doll=set_doll, own=own, wear=wear),
        hold=hold, forget=forget,
    )
