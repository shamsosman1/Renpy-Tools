# Checks the connector without a phone. See ../run.sh.

init python:
    config.name = "Renpy Tools connector test"
    config.version = "1.0"
    config.save_directory = None
    config.window_title = "Renpy Tools connector test"

    class Person(object):
        def __init__(self):
            self.love = 7
            self.name = "Ann"
            self.bag = {"coins": 41, 3: 9}
            self.friend = self  # must not go round in circles
            self._gold = 12
            self._mood = 88

        @property
        def gold(self):
            return self._gold

        @gold.setter
        def gold(self, value):
            self._gold = value
            self.told = True

    def out(text):
        import io, os
        with io.open(os.path.join(config.basedir, "result.txt"), "a", encoding="utf-8") as f:
            f.write(u"%s\n" % text)

    def check(what, good):
        out((u"ok    " if good else u"FAIL  ") + what)

    def say_and_do(*do):
        """Goes through JSON both ways, as it does between the app and the game."""
        import json
        return json.loads(json.dumps(renpytools_link.panel(json.loads(json.dumps(do)) if do else None)))

    def ask(op, *args):
        import json
        return json.loads(json.dumps(renpytools_link.run(json.loads(json.dumps({"id": "1", "op": op, "args": args})))))["value"]

    def found(rows, name):
        return [i for i in rows if i["label"] == name]

    def press(row, label, *more):
        do = [i for i in row["buttons"] if i["label"] == label][0]["do"]
        return say_and_do(*(do + list(more)))

    def tick():
        for i in range(8):
            renpytools_link.tick()

    # A stand-in for the editor of a game.
    def editor_view(tab):
        link = renpytools_link
        return [link.value_row("Coins", ("store", "ann", "bag", "coins"), 0, 100, (10,)), link.row("Go", buttons=(link.button("Go", ("e:go", 3)),))]

    def editor_go(n):
        renpytools_link.later(lambda: renpy.jump("jumped"))

init 1000 python:
    if hasattr(store, "renpytools_link"):
        renpytools_link.register("Test", 1, (("bag", "Bag"),), editor_view, {"go": editor_go})

# A pause that works the same in every version.
screen wait(seconds):
    timer seconds action Return(1)

default money = 730
default lucky = False
default ann = Person()
default later_only = 1.5
default town.shops = [3, 4]

label main_menu:
    return

label start:
    if not hasattr(store, "renpytools_link"):
        # The second run, with the connector taken out.
        $ renpy.load("test-1")
    call screen wait(0.3)
    python:
        import os as _os, base64 as _b
        _os.environ["ANDROID_PUBLIC"] = config.basedir
        check("Ren'Py saves the player's place as always", config.save_on_mobile_background)
        ask("file_list", "game")
        ask("file_list", "game")
        check("but not the intro, when the app only wants files", not config.save_on_mobile_background)
        renpytools_link.begin()
        check("and it does again once the game runs", config.save_on_mobile_background)
        view = say_and_do()
        check("the game's own editor comes first", [i[1] for i in view["tabs"]] == ["Bag", "Search", "My values"])
        check("its value is shown", view["rows"][0]["value"] == "41")
        view = press(view["rows"][0], "+10")
        check("quick add", ann.bag["coins"] == 51)
        view = say_and_do(*(view["rows"][0]["entry"][0] + ["5000"]))
        check("the highest value is kept", ann.bag["coins"] == 100)
        view = say_and_do("undo")
        check("undo", ann.bag["coins"] == 51)

        some = _b.b64encode(b"\x00\r\n\xff").decode("ascii")
        ask("file_write", "game/new/a.part", 0, some)
        ask("file_write", "game/new/a.part", 4, some)
        ask("file_time", "game/new/a.part", 1600000000000)
        ask("file_write", "game/new/a", 0, some)
        _os.remove(_os.path.join(config.basedir, "game/new/a"))
        ask("file_move", "game/new/a.part", "game/new/a")
        check("files: written, dated and moved", ask("file_list", "game/new") == "8 1600000000000 a\n")
        check("files: read in parts", _b.b64decode(ask("file_read", "game/new/a", 3, 4)) == b"\xff\x00\r\n")
        ask("file_delete", "game/new/a")
        ask("file_delete", "game/new/a")
        check("files: deleted", ask("file_list", "game/new") == "" and ask("file_list", "game/none") is None)
        check("files: nothing outside the game", all("Outside" in ask("file_read", i, 0, 1) for i in ("../out.txt", "game/../../x", _os.path.abspath("/x"), "")))
        del _os, _b, some

        say_and_do("tab", "search")
        view = say_and_do("search", "730")
        check("found by number", [i["label"] for i in view["rows"][2:]] == ["money"])
        view = say_and_do("search", "mon")
        money_row = found(view["rows"], "money")[0]
        view = say_and_do(*(money_row["entry"][0] + ["1,000"]))
        check("typed number", money == 1000 and renpytools_link.shown(money) == "1,000")
        view = say_and_do(*(money_row["entry"][0] + ["abc"]))
        check("a word is refused for a number", money == 1000 and view["note"] == "Type a number.")
        view = say_and_do("search", "9")
        view = say_and_do("within", "9")
        check("search in results, number as a key", [i["sub"] for i in view["rows"][2:]] == ["ann.bag.3"])
        view = say_and_do("search", "love")
        check("found inside an object", len(found(view["rows"], "love")) == 1)
        view = say_and_do("search", "gold")
        check("a value the game looks after itself", [i["sub"] for i in view["rows"][2:]] == ["ann.gold"])
        view = say_and_do(*(view["rows"][2]["entry"][0] + ["13"]))
        check("changed through the game's own code", ann._gold == 13 and ann.told)
        view = say_and_do("search", "88")
        check("a hidden value", [i["sub"] for i in view["rows"][2:]] == ["ann._mood"])
        view = say_and_do("search", "shops")
        check("found in another store and in a list", [i["sub"] for i in view["rows"][2:]] == ["town.shops.0", "town.shops.1"])
        view = say_and_do(*(view["rows"][2]["entry"][0] + ["8"]))
        check("changed in a list", town.shops == [8, 4])
        view = say_and_do("search", "later")
        view = say_and_do(*(view["rows"][2]["entry"][0] + ["2.25"]))
        check("a fraction", later_only == 2.25)
        view = say_and_do("search", "lucky")
        view = press(view["rows"][2], "Off")
        check("a switch", lucky is True)
        view = press(view["rows"][2], "Save")
        view = say_and_do("search", "money")
        view = press(found(view["rows"], "money")[0], "Save")
        view = say_and_do("tab", "mine")
        check("saved values", [i["label"] for i in view["rows"][:2]] == ["lucky", "money"])
        view = say_and_do("add_preset", "Rich")
        view = press(view["rows"][1], "Lock")
        check("locked", view["rows"][1]["buttons"][0]["on"])
        money = 3
    call screen wait(0.3)
    python:
        tick()
        check("a lock puts the value back", money == 1000)
        view = say_and_do("lock", ["store", "money"], "money")
        money = 4
    call screen wait(0.3)
    python:
        tick()
        check("an open lock does not", money == 4)
        view = say_and_do("tab", "mine")
        view = press(view["rows"][3], "Use")
        check("a preset", money == 1000 and lucky is True)
        view = say_and_do("undo")
        check("undo of a preset", money == 4)
        import json as _json
        custom = _json.loads(_json.dumps(renpytools_link.S["mine"]))
        renpytools_link.setup([{"name": "Shared", "pages": [{"title": "Page", "values": [{"label": "Cash", "path": ["store", "money"], "high": 50}]}], "presets": custom["presets"]}], custom)
        view = say_and_do()
        check("an imported editor", [i[1] for i in view["tabs"]] == ["Bag", "Page", "Shared: presets", "Search", "My values"])
        view = say_and_do("tab", "i:0:0")
        view = say_and_do(*(view["rows"][0]["entry"][0] + ["60"]))
        check("its limit", money == 50)
        view = say_and_do("tab", "i:0:p")
        view = press(view["rows"][0], "Use")
        check("its preset", money == 1000)
        say_and_do("lock", ["store", "money"], "money")
        del view, money_row, custom, _json
    call screen wait(0.3)
    $ renpy.save("test-1")
    python:
        money = 9
        persistent.loaded = True
    call screen wait(0.3)
    $ renpy.load("test-1")

label after_load:
    if not hasattr(store, "renpytools_link"):
        $ check("the save loads without the connector", money == 1000 and ann.bag["coins"] == 51)
        $ out("done")
        $ renpy.quit()
    call screen wait(0.3)
    python:
        tick()
        check("a change is still there after loading", money == 1000)
        check("locks end when a save is loaded", not renpytools_link.S["locks"] and not renpytools_link.S["undo"])
        say_and_do("tab", "e:bag")
        check("it closes the panel, once", press(say_and_do()["rows"][1], "Go")["close"] and not say_and_do()["close"])
    call screen wait(2)
    $ check("a button that leaves the screen", False)
    $ renpy.quit()

label jumped:
    $ check("a button that leaves the screen", True)
    $ out("done")
    $ renpy.quit()
