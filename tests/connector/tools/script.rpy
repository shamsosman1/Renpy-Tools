# Checks the tools (zz_renpytools_tools.rpy) without a phone. See ../run.sh.

init python:
    config.name = "Renpy Tools: test"
    config.version = "1.0"
    config.save_directory = None

    class Person(object):
        def __init__(self):
            self.love = 7

        def add_love(self, by):
            self.love += by

    def out(text):
        import io, os
        with io.open(os.path.join(config.basedir, "result.txt"), "a", encoding="utf-8") as f:
            f.write(u"%s\n" % text)

    def check(what, good):
        out((u"ok    " if good else u"FAIL  ") + what)

    def ask(op, *args):
        import json
        answer = json.loads(json.dumps(renpytools_link.run(json.loads(json.dumps({"id": "1", "op": op, "args": args})))))
        return answer["value"]

    def panel(*do):
        return ask("panel", *([list(do)] if do else []))

    def page(name):
        panel("tab", "tools")
        return panel("t:page", name)["rows"][1:]

    def press(rows, label, which=0):
        """Presses a button of the row with this name."""
        do = [i for i in rows if i["label"] == label][0]["buttons"][which]["do"]
        return panel(*do)["rows"][1:]

    def ticks(count=8):
        for i in range(count):
            renpytools_link.tick()

    def safely(what):
        try:
            what()
        except Exception as e:
            import traceback
            traceback.print_exc()
            check("%s: %r" % (what.__name__, e), False)
        out("..... %s" % what.__name__)

    def see_choices():
        rows = page("choices")
        found = dict((i["label"], i) for i in rows)
        gift = found["Give 730 coins"]["sub"]
        check("an answer with its changes", "coins +5" in gift and u"ann love \u22121" in gift)
        check("what comes a scene later too", "later only: On" in gift and "gift" in gift and "99" not in gift)
        check("a function that gives something", "ann add love (3)" in found["Be nice"]["sub"])
        check("a locked answer and what it needs", found["Marry her"]["value"] == "Locked" and u"ann love \u2265 100 (now 7)" in found["Marry her"]["sub"])
        press(rows, "Show it in the game")

    def see_hints():
        items = renpy.get_screen("choice").scope["items"]
        check("the game shows it next to the answer", "coins +1" in items[0].caption and items[0][0] == items[0].caption and "Nothing" == items[1].caption)
        press(page("choices"), "Show it in the game")

    def see_line():
        labels = lambda: [i["label"] for i in panel("t:page", "time")["rows"][0]["buttons"]]
        before = labels()
        ask("about", {"languages": ["de"]})
        check("the translator only shows with an app that has languages", "Translate" not in before and "Translate" in labels())
        panel("t:translate", "de")
        ticks()
        said = renpytools_link.S["report"].get("line")
        check("the line for the translator", said and said["who"] == "Ann" and said["what"] == "Hello, 730 friends!" and said["language"] == "de")
        panel("t:translate", None)
        ticks()
        check("and nothing when it is off", "line" not in renpytools_link.S["report"])

    def see_replay():
        store.in_replay_seen = True
        rows = renpytools_link.panel()["rows"]
        persistent.replayed = (store.money, [i["label"] for i in rows if "scene" in i["label"]])

# Runs something while a line or a choice is on the screen.
screen soon(what, seconds=0.4, then=None):
    timer seconds action [Function(safely, what), then or NullAction()]

screen wait(seconds):
    timer seconds action Return(1)

init python:
    def too_long():
        out("FAIL  it hangs")
        renpy.quit()
    config.overlay_screens.append("guard")

screen guard():
    timer 25 action Function(too_long)

screen say(who, what):
    vbox:
        text "[who]" id "who"
        text what id "what"

screen choice(items):
    vbox:
        for i in items:
            textbutton i.caption action i.action

define a = Character("Ann")
default money = 730
default coins = 0
default ann = Person()
default later_only = False
default persistent.gallery_beach = False
default persistent.patch_gallery = False
default persistent.cg = {"one": False, "two": True}

label main_menu:
    return

label start:
    call screen wait(0.3)
    python:
        renpytools_link.begin()
        view = panel()
        check("the automatic editor says what it is", "automatic basic editor" in view["rows"][0]["label"])
        check("the tools have a tab of their own", view["tabs"][-1][1] == "Tools")
        del view
    show screen soon(see_choices, then=Return(2))
    menu first:
        "What now?"
        "Give [money] coins":
            $ coins += 5
            $ ann.love -= 1
            jump gift
        "Be nice":
            $ ann.add_love(3)
        "Marry her" if ann.love >= 100:
            $ coins = 0
    jump after_first

label gift:
    $ later_only = True
    menu:
        "Stop here":
            $ coins = 99
    return

label after_first:
    hide screen soon
    call screen wait(0.1)
    show screen soon(see_hints, then=Return(1))
    menu:
        "Take one":
            $ coins += 1
        "Nothing":
            pass
    hide screen soon
    call screen wait(0.1)
    show screen soon(see_line, then=Return(1))
    a "Hello, {b}[money]{/b} friends!{#note}"
    hide screen soon
    python:
        # The gallery
        rows = page("gallery")
        names = [i["label"] for i in rows]
        check("closed switches are found, but not what is paid for", "gallery beach" in names and "cg one" in names and not [i for i in names if "patch" in i or "two" in i])
        check("a label not seen", not renpy.seen_label("hidden_one"))
        press(rows, "The game's own switches")
        check("they open", persistent.gallery_beach and persistent.cg["one"] and not persistent.patch_gallery)
        panel("undo")
        check("and close again", persistent.gallery_beach is False and persistent.cg["one"] is False and persistent.cg["two"])
        press(page("gallery"), "Open everything in the gallery")
        check("the gallery thinks everything was seen", renpy.seen_label("hidden_one") and renpy.seen_image("nothing here"))
        press(page("gallery"), "Open everything in the gallery")
        check("until it is turned off", not renpy.seen_label("hidden_one"))

        # Reading and speed
        old_back = style.window.background
        old_size, old_skip, old_fade, old_frames = _preferences.font_size, config.skip_delay, _preferences.transitions, _preferences.gl_framerate
        rows = press(page("look"), "Text size", 1)
        check("bigger text", _preferences.font_size > old_size and rows[0]["value"] == "110%")
        press(rows, "Text size", 0)
        check("and back", abs(_preferences.font_size - 1.0) < 0.001)
        press(page("look"), "Darker text box")
        check("a dark text box", len(renpytools_tools.T["dark"]) > 0 and style.window.background is not old_back)
        press(page("look"), "Darker text box")
        check("and the old one again", not renpytools_tools.T["dark"] and style.window.background is old_back)
        press(page("look"), "Skip faster")
        check("faster skipping", config.skip_delay == 5)
        press(page("look"), "Skip faster")
        check("and the old speed", config.skip_delay == old_skip)
        press(page("speed"), "Smooth mode")
        check("smooth mode", _preferences.transitions == 0 and _preferences.gl_framerate == 30)
        press(page("speed"), "Smooth mode")
        check("and off", _preferences.transitions == old_fade and _preferences.gl_framerate == old_frames)
    call screen wait(0.2)
    python:
        # Pictures
        import os as _os
        folder = config.basedir + "/pictures"
        ask("about", {"pictures": folder})
        page("picture")
        for clean in (True, False):
            panel("t:picture", clean)
            made = _os.listdir(folder) if _os.path.isdir(folder) else []
            check("a picture is saved (%s)" % clean, len(made) == 1 and _os.path.getsize(folder + "/" + made[0]) > 100)
            for i in made:
                _os.remove(folder + "/" + i)
        renpytools_link.S["about"].clear()
        panel("t:picture", False)
        said = renpytools_tools.report()
        check("on a phone, the app hears about it", len(said.get("pictures", ())) == 1)
        ask("picture_taken", said["pictures"][0])
        check("and it is over once the app has it", "pictures" not in renpytools_tools.report())

        # Scenes
        page("scenes")
        ticks(400)
        rows = page("scenes")
        out("..... %r" % (rows[:2],))
        check("how much was seen", "scenes" in rows[0]["label"] and rows[1]["label"] == "script")
        rows = press(rows, "script")
        missed = dict((i["label"], i["sub"]) for i in rows)
        check("a scene not seen, and what leads there", "hidden one" in missed and "ann love" in missed["hidden one"] and "Go in" in missed["hidden one"] and "after first" not in missed)
        money = 731
        panel(*[i for i in rows if i["label"] == "hidden one"][0]["buttons"][0]["do"])
        del rows, names, said, missed, made, folder, _os
    call screen wait(1.5)
    python:
        check("a scene is played as a replay: %r" % (persistent.replayed,), persistent.replayed == (731, ["You are watching a scene"]))
        check("and changes nothing", money == 731 and not hasattr(store, "in_replay_seen"))
        persistent.replayed = None

        # The time machine
        page("time")
        panel("t:moment")
    call screen wait(4)
    python:
        rows = page("time")
        check("a moment is kept, with its picture", len(rows) == 3 and rows[2]["label"] == "Just now" and len(rows[2]["picture"] or "") > 50)
        money = 5
        view = panel(*rows[2]["buttons"][0]["do"])
        check("the panel closes", view["close"])
        del rows, view
    call screen wait(9)
    $ check("back to that moment", False)
    $ renpy.quit()

label after_load:
    call screen wait(0.4)
    python:
        check("back to that moment", money == 731)
        check("and the place it came from is kept too", len(page("time")) == 4)
        out("done")
        out("done")
    $ renpy.quit()

label hallway:
    menu:
        "Go in" if ann.love > 50:
            jump hidden_one
    return

label hidden_one:
    show screen soon(see_replay, 0.2, Return(1))
    a "You should not be here yet."
    hide screen soon
    $ money = 1
    return
