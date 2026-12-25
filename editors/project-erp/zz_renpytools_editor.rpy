# Editor for ProjectERP, for the Renpy Tools app (made for 0.21.0).
# This is a game between two real people. The editor only works in the practice
# against the computer, and leaves everything alone as soon as a person is there.

init 1000 python in renpytools_editor:

    import builtins
    import store
    from store import renpytools_link as link

    TABS = (("practice", "Practice"),)

    def practice():
        return getattr(store, "glgamestate", None) == "bot" and hasattr(store, "botaiswitch")

    def view(tab):
        if not practice():
            return [link.row("This works only in the practice against the computer", "With a real person on the other side, the editor changes nothing.", kind="dim")]
        rows = [
            link.row("The computer plays along", buttons=(link.button("On" if store.botai else "Off", ("e:bot",), on=store.botai),)),
            link.row("Your side", buttons=[link.button(label, ("e:role", role), on=store.role == role) for role, label in (("dom", "Lead"), ("sub", "Follow"))]),
            link.value_row("Turns until the computer decides", ("store", "botinactivedelay"), 1, 99, (1, 5), "After you chose something, it waits this long"),
            link.row("Poses", kind="head"),
        ]
        for name in store.botposes:
            rows.append(link.row(name.capitalize() if name == "pullout" else name[1:].capitalize(), buttons=(link.button("Show", ("e:pose", name)),)))
        return rows

    def only_practice():
        if not practice():
            raise Exception("This works only in the practice against the computer.")

    def set_bot():
        only_practice()
        store.botaiswitch()

    def set_role(role):
        only_practice()
        if store.role != role:
            store.botroleswitch()

    def pose(name):
        only_practice()
        store.gamebutdelay = 0
        store.bg(name)

    link.register("ProjectERP", 1, TABS, view, builtins.dict(bot=set_bot, role=set_role, pose=pose))
