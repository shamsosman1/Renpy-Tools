# Editor for Lust Hunter, for the Renpy Tools app (made for 0.132.2).
# Changes coins, points, health, clothes, hair and items while the game runs.
# The game makes the player 20 years old, and everyone in the village is older.

init 1000 python in renpytools_editor:

    import builtins
    import store
    from store import persistent, renpytools_link as link

    TABS = (("hunter", "Hunter"), ("clothes", "Outfits"), ("hair", "Hair"), ("items", "Items"), ("rules", "Rules"))

    # what the game calls it, label, lowest, highest, steps
    VALUES = (
        ("coins", "Coins", 0, 99999999, (100, 1000, 10000)), ("points", "Points", 0, 9999999, (10, 100, 1000)),
        ("max_hp", "Most health", 1, 99999, (10, 100)), ("max_st", "Most stamina in a fight", 1, 99, (1,)),
        ("stamina_recover", "Stamina back each turn", 0, 9999, (1, 10)), ("defense", "Defense", 0, 9999, (5, 50)),
        ("seduce", "Seduction", 0, 9999, (5, 50)), ("escape", "Chance to get away", 0, 100, (5,)), ("catch_chance", "Chance to catch", 0, 100, (5,)),
    )

    RULES = (
        ("coins", "Coins never run out", "What you spend comes back"),
        ("health", "Nothing hurts you", "Attacks and cards take no health"),
        ("stamina", "Cards cost no stamina", "Play as many cards in a turn as you like"),
    )

    KINDS = (("misc", "Other"), ("food", "Food"), ("potions", "Potions"), ("plants", "Plants"))

    PAGE = 40

    # Plain Python containers, so that none of this ends up in a save.
    S = builtins.dict(set=None, kind=None, find="", best=None)

    if persistent.renpytools_rules is None:
        persistent.renpytools_rules = ()

    def note(text):
        link.S["note"] = text

    def rule(name):
        return name in persistent.renpytools_rules

    def me():
        return getattr(store, "Player", None)

    def nobody():
        return [link.row("Make your hunter first", "Then the editor has something to change", kind="dim")]

    # Hunter -----------------------------------------------------------------

    def view_hunter():
        if not me():
            return nobody()
        rows = [link.value_row(label, ("store", "Player", name), low, high, steps) for name, label, low, high, steps in VALUES if hasattr(me(), name)]
        rows.append(link.row("Health", value="%d / %d" % (me().hp, me().getMaxHp()), buttons=(link.button("Full", ("e:heal",)),)))
        return rows

    def heal():
        me().restoreHP()
        link.keep()
        note("Full health")

    # Outfits ----------------------------------------------------------------

    def catalogue():
        """All clothes of the game for this hunter, in sets that belong together."""
        sets, seen = builtins.dict(), builtins.set()
        for i in store.worldmap.cloth_list:
            # Copying needs the charm that every real piece has.
            if i.getType() != "clothing" or me().gender not in i.gender or i.relict is None or i.icon_name.startswith("schl") or (i.icon_name, i.name) in seen:
                continue
            # The list has some of them twice.
            seen.add((i.icon_name, i.name))
            words = i.name.split()
            sets.setdefault(" ".join(words[:-1]).replace("'s", "") if len(words) > 1 else i.name, []).append(i)
        return sets

    def owned(piece):
        """The one in the wardrobe, or worn."""
        for i in builtins.list(me().home_wardrobe.values()) + builtins.list(me().clothing.values()):
            if i is not None and i.icon_name == piece.icon_name and i.name == piece.name:
                return i

    def worn(piece):
        return any(i is not None and i.icon_name == piece.icon_name for i in me().clothing.values())

    def view_clothes():
        if not me():
            return nobody()
        rows = [link.row("Nothing here needs coins, points or a level. Clothes keep the bonus they have in the game.", kind="dim")]
        sets = catalogue()
        if S["set"] in sets:
            pieces = sets[S["set"]]
            rows.append(link.row(S["set"], "%d pieces" % len(pieces), kind="head", buttons=(link.button("Back", ("e:set", None)), link.button("Wear all", ("e:wear", S["set"], None)))))
            for n, i in enumerate(pieces):
                rows.append(link.row(i.name, "" if owned(i) else "Not yours yet", buttons=(link.button("Wear", ("e:wear", S["set"], n), on=worn(i)),)))
            return rows
        rows.append(link.row("Take everything off", buttons=(link.button("Take off", ("e:off",)),)))
        for name in sorted(sets):
            pieces = sets[name]
            if len(pieces) == 1:
                rows.append(link.row(pieces[0].name, "" if owned(pieces[0]) else "Not yours yet", buttons=(link.button("Wear", ("e:wear", name, 0), on=worn(pieces[0])),)))
                continue
            have = len([i for i in pieces if owned(i)])
            rows.append(link.row(name, "%d pieces, %d yours" % (len(pieces), have), buttons=(
                link.button("Pieces", ("e:set", name)), link.button("Wear all", ("e:wear", name, None), on=all(worn(i) for i in pieces)))))
        return rows

    def set_set(name):
        S["set"] = name

    def dressed():
        return [i for i in me().getUniqueClothing() if i is not None and i.getType() == "clothing"]

    def change_clothes(do, label):
        before, had = dressed(), builtins.dict(me().home_wardrobe)
        do()

        def back():
            for i in dressed():
                i.unequip()
            for i in before:
                i.equip(me())
            for k in builtins.list(me().home_wardrobe):
                if k in had:
                    me().home_wardrobe[k] = had[k]
                else:
                    del me().home_wardrobe[k]
            link.keep()

        link.remember(back, "%s undone" % label)
        link.keep()
        note(label)

    def wear(name, n):
        pieces = catalogue()[name]
        pieces = pieces if n is None else [pieces[n]]

        def do():
            for i in pieces:
                if owned(i) is None:
                    me().AddCloth(i)
                # The game loses count of clothes that are put on twice.
                if owned(i) not in me().clothing.values():
                    owned(i).equip(me())

        change_clothes(do, name if n is None else pieces[0].name)

    def undress():
        change_clothes(lambda: [i.unequip() for i in dressed()], "Clothes")

    # Hair -------------------------------------------------------------------

    def hairs(slot):
        found = [i for i in vars(store).values() if isinstance(i, store.Clothing) and i.slot == (slot,) and me().gender in i.gender]
        return builtins.dict((i.icon_name, i) for i in found)

    def view_hair():
        if not me():
            return nobody()
        rows = []
        for slot, part, title in (("hair", "hair_type", "Hair"), ("beard", "beard_type", "Beard"), ("body_hair", "body_hair_type", "Body hair")):
            styles, now = hairs(slot), me().hair.get(part)
            if not styles:
                continue
            rows.append(link.row(title, kind="head"))
            if part == "hair_type" and now is not None and len(now.getColors()) > 1:
                color = me().hair.get("hair_color") or "default"
                rows.append(link.row("Color", buttons=[link.button(i.capitalize(), ("e:color", i), on=i == color) for i in now.getColors()]))
            for key in sorted(styles, key=lambda i: styles[i].name):
                on = now is not None and now.icon_name == key
                rows.append(link.row(styles[key].name.replace("Public hair", "Style").replace("Hair ", "").capitalize(), buttons=(link.button("On" if on else "Take", ("e:hair", slot, part, key), on=on),)))
        return rows

    def set_hair(slot, part, key):
        put_hair(part, hairs(slot)[key], "Hair")

    def put_hair(part, value, label):
        old = me().hair.get(part)

        def put(what):
            me().hair[part] = what
            link.keep()

        put(value)
        link.remember(lambda: put(old), "%s undone" % label)

    def set_color(name):
        put_hair("hair_color", name, "Color")

    # Items ------------------------------------------------------------------

    def kind_of(item):
        return getattr(item, "item_type", None) or "misc"

    def view_items():
        if not me():
            return nobody()
        # Things of the story come from the story.
        items = [(k, i) for k, i in store.items_list.items() if not isinstance(i, store.StoryItem)]
        kinds = sorted(builtins.set(kind_of(i) for _, i in items))
        rows = [link.row("Find", value=S["find"], entry=(("e:find",), S["find"], "text"))]
        rows.append(link.row(buttons=[link.button(dict(KINDS).get(i, i.replace("_", " ").capitalize()), ("e:kind", i), on=i == S["kind"]) for i in kinds]))
        shown = [(k, i) for k, i in items if (S["find"].lower() in i.name.lower() if S["find"] else kind_of(i) == (S["kind"] or kinds[0]))]
        for k, i in sorted(shown, key=lambda i: i[1].name)[:PAGE]:
            rows.append(link.row(i.name.replace("_", " "), value=str(me().getCountItems(k)), buttons=[link.button("+%d" % n, ("e:item", k, n)) for n in (1, 10)]))
        if len(shown) > PAGE:
            rows.append(link.row("%d more. Type a part of the name to find them." % (len(shown) - PAGE), kind="dim"))
        return rows

    def set_kind(name):
        S["kind"], S["find"] = name, ""

    def find(text):
        S["find"] = text.strip()

    def add_item(key, count):
        me().addItem(key, count)
        link.keep()

        def back():
            me().removeItem(key, None, count)
            link.keep()

        link.remember(back, "Item undone")
        note("%s +%d" % (store.items_list[key].name, count))

    # Rules ------------------------------------------------------------------

    def view_rules():
        rows = [link.row("Rules count in every save, until you turn them off.", kind="dim")]
        for name, label, about in RULES:
            rows.append(link.row(label, about, buttons=(link.button("On" if rule(name) else "Off", ("e:rule", name), on=rule(name)),)))
        return rows

    def toggle_rule(name):
        persistent.renpytools_rules = builtins.tuple(sorted(builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))))
        S["best"] = None
        note("On, in every save, until you turn it off" if rule(name) else "Off")

    def hold():
        """Returns True when something had to be put right."""
        if not me() or not rule("coins"):
            return False
        if S["best"] is not None and me().coins < S["best"]:
            me().coins = S["best"]
            link.keep()
            return True
        S["best"] = me().coins
        return False

    def spare(name, kind):
        """The hunter's own function, but it takes nothing while the rule is on."""
        old = getattr(store.PlayerChar, name)

        def new(self, amount):
            return None if amount < 0 and rule(kind) else old(self, amount)

        new.__name__ = name
        setattr(store.PlayerChar, name, new)

    spare("addHP", "health")
    spare("addST", "stamina")

    def forget():
        S["best"] = S["set"] = None

    VIEWS = builtins.dict(hunter=view_hunter, clothes=view_clothes, hair=view_hair, items=view_items, rules=view_rules)

    link.register(
        "Lust Hunter", 1, TABS, lambda tab: VIEWS[tab](),
        builtins.dict(heal=heal, set=set_set, wear=wear, off=undress, hair=set_hair, color=set_color, kind=set_kind, find=find, item=add_item, rule=toggle_rule),
        hold=hold, forget=forget,
    )
