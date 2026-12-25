# Editor for NTR'd By Clumsiness, for the Renpy Tools app (made for 1.0.0).
# The game is one long story without values, so this changes where you are in
# it, whose side of it you read, and what is open in the gallery.
# The game says that all characters are 18 or older.

init 1000 python in renpytools_editor:

    import builtins
    import re
    import store
    from store import persistent, renpy, renpytools_link as link

    TABS = (("story", "Story"), ("gallery", "Gallery"))

    WHO = builtins.dict(c="Chris", n="Natasha", h="Harry", y="Chris, the other way")

    def note(text):
        link.S["note"] = text

    def sets_scene(name):
        """Does this chapter bring its own place? The others go on where the last one ended."""
        node = renpy.game.script.lookup(name).block
        for i in node[:8]:
            code = getattr(i, "code", None)
            if code is not None and "newScene" in builtins.str(getattr(code, "source", "")):
                return True
        return False

    def chapters():
        found = []
        for name in renpy.get_all_labels():
            m = re.match(r"([cnhy])_(\d+)$", builtins.str(name))
            if m and sets_scene(name):
                found.append((builtins.int(m.group(2)), m.group(1), builtins.str(name)))
        return sorted(found)

    def view_story():
        rows = [link.row("Whose story", "All means that Natasha's chapters come too", buttons=[
            link.button(label, ("e:side", side), on=store.persp == side) for side, label in (("chris", "Chris"), ("all", "All"))])]
        rows.append(link.row("Chapters", "You go there right away. Save first if you want to come back.", kind="head"))
        for number, who, name in chapters():
            rows.append(link.row("Chapter %d" % number, WHO[who], buttons=(link.button("Go", ("e:go", name)),)))
        return rows

    def set_side(side):
        old = store.persp

        def put(value):
            store.persp = value
            link.keep()

        put(side)
        link.remember(lambda: put(old), "Side undone")
        note("It counts from the next chapter on")

    def go(name):
        def leave():
            renpy.set_return_stack([])
            renpy.jump(name)
        link.later(leave)

    def pictures():
        return sorted(["gal_" + builtins.str(i) for i in store.g.buttons if builtins.str(i).isdigit()], key=lambda i: builtins.int(i[4:]))

    def view_gallery():
        names = pictures()
        shut = [i for i in names if not getattr(persistent, i)]
        rows = [link.row("Pictures", "%d of %d are open" % (len(names) - len(shut), len(names)), buttons=(link.button("Open all", ("e:open", None), off=not shut),))]
        for i in names:
            on = builtins.bool(getattr(persistent, i))
            rows.append(link.row("Picture %s" % i[4:], buttons=(link.button("Open" if on else "Closed", ("e:open", i), on=on),)))
        return rows

    def open_picture(name):
        names = pictures() if name is None else [name]
        old = builtins.dict((i, getattr(persistent, i)) for i in names)
        for i in names:
            setattr(persistent, i, True if name is None else not old[i])

        def back():
            for i, value in old.items():
                setattr(persistent, i, value)

        link.remember(back, "Gallery undone")

    VIEWS = builtins.dict(story=view_story, gallery=view_gallery)

    link.register("NTR'd By Clumsiness", 1, TABS, lambda tab: VIEWS[tab](), builtins.dict(side=set_side, go=go, open=open_picture))
