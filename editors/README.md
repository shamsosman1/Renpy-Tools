# Making an editor

There are two kinds. Start with a list of values: it is easy, and it cannot harm the rest of a save.

## 1. A list of values

The easiest way is in the app: search for values in the game, tap **Save** on the good ones, then open the game's page in Renpy Tools and tap **Share my values and presets**.

The file is plain JSON, so you can also write it yourself:

```json
{
  "renpytools": 1,
  "name": "My editor",
  "author": "You",
  "package": "org.example.game",
  "made_for": "1.0",
  "pages": [
    {
      "title": "Basics",
      "values": [
        {
          "label": "Money",
          "path": ["store", "money"],
          "low": 0,
          "high": 99999,
          "add": [100, 1000],
          "about": "What you carry"
        }
      ]
    }
  ],
  "presets": [
    { "name": "Rich", "set": [[["store", "money"], 50000]] }
  ]
}
```

- `package` is the Android name of the game, or what the app wrote there when you shared from a PC. The app refuses the file for any other game.
- `path` leads to the value: first the store, then names, or numbers for places in a list. The easiest way to get one is to save the value in the app and share it. Names that start with two underscores are refused.
- `low`, `high`, `add`, `about`, `author`, `made_for` and `presets` can be left out.

To add a file, tap **Import an editor from a file** on the game's page. On a phone you can also open the file with Renpy Tools.

## 2. An editor with code

The official editors here are of this kind. They are Ren'Py files that run in the game, so they can do anything the game can, and can break it too. A shared file can hold one in a field named `code`. The app warns people before it adds such a file, and makes a backup of their saves first.

The file describes rows, and the app draws them:

```renpy
init 1000 python in renpytools_editor:

    import store
    from store import renpytools_link as link

    def view(tab):
        return [
            link.value_row("Money", ("store", "money"), 0, 99999, (100, 1000)),
            link.row("Sleep", "Go to the next day", buttons=(link.button("Sleep", ("e:sleep",)),)),
        ]

    def sleep():
        store.day += 1
        link.keep()
        link.S["note"] = "Good morning"

    link.register("My game", 1, (("main", "Main"),), view, dict(sleep=sleep))
```

- Keep lists and dictionaries of your own in plain Python containers (`builtins.dict()`), never in `{}` or `[]`. Ren'Py replaces those with its own kind, and they end up in people's saves.
- Call `link.keep()` after you change something in the game, or the change is lost when the player rolls back or loads.
- Use `link.remember(back, note)` to make a change undoable.
- Use `link.later(action)` for anything that leaves the screen, such as a jump.
- For a rule such as "money never runs out", add `hold=check` to `link.register`. `check()` then runs a few times a second in a loaded game, and returns `True` when it changed something. `forget=clear` runs when another save is loaded.
- It has to run in Python 2.7 as well if the game uses Ren'Py 7.

The connector, `app/src/main/assets/zz_renpytools_link.rpy`, explains each of these where it is defined.

## Official editors

`index.json` lists them, and the app looks there for updates. `package` is the game's name on Android, or `pc.` and the name of its program when it is not known. `pc` holds the names of its `.exe` on Windows, in small letters, without spaces and signs. After a change, raise `version` in it and in the file, and run `python tools/update-index.py`. The apps look for new versions by themselves when they open.

Not accepted here: game files, art or scripts, and anything that makes characters minors or relatives in sexual content.
