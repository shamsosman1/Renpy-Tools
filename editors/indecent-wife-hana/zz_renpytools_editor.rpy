# Editor for Indecent Wife Hana, for the Renpy Tools app (made for 0.6.32, also works in 0.46).
# Changes where you are in the story, the choices the game remembers, and its minigame.
# The game says that everyone who takes part in anything sexual is 18 or older.
# What the makers keep for supporters, and their key screen, stay as they are.

init 1000 python in renpytools_editor:

    import builtins
    import re
    import store
    from store import persistent, renpy, renpytools_link as link

    TABS = (("story", "Story"), ("choices", "Your choices"), ("rules", "Rules"))
    RULES = (("win", "The minigame is won with one click", "However slow you are"),)

    if persistent.renpytools_rules is None:
        persistent.renpytools_rules = ()

    def note(text):
        link.S["note"] = text

    def rule(name):
        return name in persistent.renpytools_rules

    def plain(text):
        return re.sub(r"\{[^}]*\}", "", renpy.translate_string(text)).strip()

    def view_story():
        rows = [link.row("Scenes", "You go there right away. Save first if you want to come back.", kind="head")]
        now = store.current_label
        for label, name, about in store.LABELS_NAMES_DESCRIPTIONS_TUPLE:
            if label != "start" and renpy.has_label(label):
                rows.append(link.row(plain(name), plain(about), buttons=(link.button("Go", ("e:go", label), on=label == now),)))
        return rows

    def go(label):
        if renpy.get_screen("keyblock"):
            raise Exception("The game asks for its key first.")
        # The game's own way to start a scene.
        link.later(lambda: renpy.run(store.SelectScene(label)))

    def view_choices():
        rows = [link.row("What the game remembers of your choices", "Later scenes ask for these", kind="head")]
        names = sorted(k for k, v in vars(store.route).items() if isinstance(v, builtins.bool) and k.islower() and not k.startswith("_"))
        for name in names:
            rows.append(link.value_row(name.replace("_", " ").capitalize(), ("store", "route", name)))
        return rows

    def view_rules():
        rows = [link.row("Rules count in every save, until you turn them off.", kind="dim")]
        for name, label, about in RULES:
            rows.append(link.row(label, about, buttons=(link.button("On" if rule(name) else "Off", ("e:rule", name), on=rule(name)),)))
        return rows

    def toggle_rule(name):
        persistent.renpytools_rules = builtins.tuple(sorted(builtins.set(persistent.renpytools_rules) ^ builtins.set((name,))))
        note("On, in every save, until you turn it off" if rule(name) else "Off")

    def hold():
        """Returns True when something had to be put right."""
        ready = store.MINIGAME_MAX - store.MINIGAME_PER_CLICK
        if rule("win") and renpy.get_screen("minigame_screen") and store.minigame_bar < ready:
            store.minigame_bar = ready
            return True
        return False

    VIEWS = builtins.dict(story=view_story, choices=view_choices, rules=view_rules)

    link.register("Indecent Wife Hana", 1, TABS, lambda tab: VIEWS[tab](), builtins.dict(go=go, rule=toggle_rule), hold=hold)
