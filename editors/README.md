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

### For a Unity game, on Windows

The same file, with paths that begin in another way: `["static", "Namespace.Class", "field", ...]` for a value that a class holds, or `["object", "Namespace.Class", "Name of the thing", 0, "field", ...]` for one that a thing in the game holds. Save a value in the app and share it, and you see its path. The official Unity editors are such files too, for example [`fap-nights-at-frennis`](fap-nights-at-frennis/editor.json) (short) and [`janitor-of-love`](janitor-of-love/editor.json) (long). They can do more than a shared file may:

| In a value | What it does |
| --- | --- |
| `"with": [[path to a method], "$"]` | Changes the value through a method of the game, so that the screen and everything else notices. `$` is the new value. |
| `"also": [[path], ...]` | Writes the same value there as well. |
| `"empty": 0` | Shown when a list or dictionary has no such entry yet. |
| `"keep": [step, ...]` | An On/Off button. While it is on, the steps are repeated, `every` so many seconds (0.2 when you leave it out). `"on": true` starts it with the game. With `"all": "Namespace.Class"` or `"each": [path of a list]`, the steps run for each one, which is `$0` in them. With `"undo": true`, turning it off puts back the values that `set` had changed. A rule with `"on": true` also works while the app is closed: the connector writes it down in `repairs.json` next to itself, until the editor or the connector is taken out. |
| `"buttons": [{"label": "...", "ask": "...", "set": [[path, value], ...], "call": [[[path to a method], argument, ...], ...]}]` | Buttons instead of a value. `ask` is a question to say yes to first. Instead of `set` and `call`, a button can have steps: `"do": [step, ...]`, with `each` or `all` like above. A `value` (a path) next to `buttons` is shown there, and `label` can be a path too. |
| `"rows": [path of a list], "row": {...}` | A row for every thing in a list of the game, with the names that the game itself uses. `row` is written like any other value, and `$0` in it is that thing. `label` and `about` can be paths, or `["text", part, ["each", [path of a list], part], ...]`, where `$1` is the thing of the inner list. `id` (a path) with `skip` or `only` (lists of ids) leaves some out. |
| `"find": true`, next to the `title` of a page | A search box on top. Without it, 100 rows are shown at once. |

| In a path | What it does |
| --- | --- |
| `"#Namespace.Class"` | In a list: the first thing of that kind. |
| `"name()"` | Calls a method without arguments and goes on with what it gives back. |
| a path in the path | Its value is the next step, for example the number of the open save. |
| `["()", "name", argument, ...]` | Calls a method with arguments. An argument can be a path. |
| `["new", "Namespace.Class", [argument, ...]]` at the start | Makes a new thing of that class. |
| `["type", "Namespace.Class"]` | The class itself, to pass on. |
| `["sum", a, b]` at the start | Two numbers added. Each can be a path. |
| `["last", [path of a list], position, "Namespace.Class", ...]` at the start | Where the closest thing of such a class is in that list, from that position upwards. |

A **step** is one of these: `[path of a method, argument, ...]`, `["set", path, value]`, `["if", path, [steps], [other steps]]`, `["unless", path, [steps]]` and `["each", [path of a list], [steps]]`, where the thing is the next free `$`: `$1`, or `$0` when there was nothing before. A path counts as true when it leads to something that is on, more than nothing, or there at all. Instead of a path, a question can be `["is", a, "<", b]` (also `>`, `=` and `!`), `["not", question]`, `["all", question, ...]` or `["any", question, ...]`.

`"world"` next to `pages` is for a repair that has to look at the game all the time. A value `{"label": "...", "world": "ground", "on": true}` is the switch for such a part. There is one, explained where it is defined in `unity/Rules.cs`, and [`tropical-monster-girls`](tropical-monster-girls/editor.json) uses it:

`ground` is for a game whose walkers fall through the ground. `lists` and `all` say who walks, `agent` is what moves them, `floor` the height that its path knows (`way` asks whether it has one, `else` is used without), and `hits` a ray that finds what lies there: the highest thing counts that is not more than a step above. Only the height is changed. Somebody who is lost goes back to the last good place; those in the list `friends` who were lost from the start go to `home`.

`"voices"` next to `pages` says where the game keeps the line on the screen (`text`), who says it (`who`, a list of paths: the first that is not empty counts) and whether it is on the screen at all (`shown`). `cast` gives a name, or a part of one, its voice (a number from the list in the app, the pitch and the speed), and `others` is `women` or `men` for everybody else. The Windows app then reads the lines aloud. Leave `lines` out when the app finds the talk by itself, which it tries in every Unity and Unreal game: `cast` and `others` alone still choose the voices. More for each entry in `lines`: `name` is a path to the name on the screen (or `names` a list of names for what `who` gives), and `spoken` leads to something that is there while the game plays a recording of its own.

Two more parts of a line make the buttons **BACK** and **AUTO** work:

- `"back": {"if": path, "same": path, "spot": [paths], "do": [steps]}`. `spot` is remembered with each line, and `$0`, `$1`... in the steps are its values (`<0`, `<1`... those of the line before). `if` says whether a talk is going on: one path, or a list of paths of which one is enough. `same` leads to something that only stays the same within one talk. Without it, a talk counts as over when `if` was false for two seconds, and nobody can go back into it. For a game that can only step back line by line, write `"one by one": true`.
- `"next": {"if": path, "unless": path, "do": [steps]}` goes on. Make `unless` true at a choice, so that AUTO never answers for the player.

### For an RPG Maker MV or MZ game, on Windows

The same again, with short paths for what the engine keeps: `["gold"]`, `["variable", 5]`, `["switch", 5]`, `["selfSwitch", 1, 2, "A"]`, `["item", 5]`, `["weapon", 5]`, `["armor", 5]`, `["actor", 1, "level"]` (also `name`, `nickname`, `hp`, `mp`, `tp`, `exp`, `mhp`, `mmp`, `atk`, `def`, `mat`, `mdf`, `agi`, `luk`), `["enemy", 0, "hp"]`, `["counter", "steps"]` (also `playtime`, `saves`, `battles`), and `["volume", "bgm"]` (also `bgs`, `me`, `se`). Any other path begins with a name of the engine: `["$gamePlayer", "_moveSpeed"]`. Steps, `keep`, `buttons`, `with`, `also`, `empty` and conditions work like above; `rows`, `find`, `world` and `"#Class"` do not. While a `keep` with `["set", ["switch", 5], true]` is on, the events of the game cannot change that switch. `voices` needs only `cast` and `others`, because the plugin knows where the lines are. Every MV and MZ game also gets a built-in generic panel covering Party, Items, Map, Battle, Game/Counters, Values, Switches (with recently changed and map self switches), and Search (including plugin values). An example of a game-specific editor is [`ntr-hunter`](ntr-hunter/editor.json).

### For an Unreal game, on Windows

Paths begin with what the game has right now: `player` (who you play), `controller`, `game` (the game instance), `world`, or the name of any class, such as `Ultra_Dynamic_Sky_C`, which takes the first thing of it. After that come the names of its values. Spaces are allowed, and the numbers that Unreal hangs on names can be left out. The page **Values** and the search in the game show the path of each value when you save and share it.

| In a path | What it does |
| --- | --- |
| `["()", "Name", argument, ...]` or `"Name()"` | Calls a function of the game. An argument can be a path, or `{"Name": ...}` for a structure. Keep structures small: a big one built by hand closes the game. |
| `["[]", key]` | What a map holds under that key. |
| `["asset", "/Game/Folder/Name.Name"]` at the start | A file of the game, such as a table. |
| `["lib", "GameplayStatics"]` at the start | The functions of an engine class. |
| `["name", "Text"]`, `["text", "Text"]`, `["sum", a, b]` | A name or a text the way Unreal keeps it, and two numbers added. |

`path`, `value`, `low`, `high`, `add`, `buttons` with `do`, `keep` with `every` and `undo`, `each`, `find`, questions and `presets` work like above. A step that calls something is only the path: `["player", ["()", "Heal", 50]]`. `["every", "Class"]` as a list means all things of that class. `"stop": [step, ...]` next to `keep` runs when it is turned off. `"kind": "head"` makes a heading. `with`, `also`, `rows`, `world` and `voices` do not exist here. Examples are [`wicked-island`](wicked-island/editor.json) and [`sapphire-safari`](sapphire-safari/editor.json).

To add a file, tap **Import an editor from a file** on the game's page. On a phone you can also open the file with Renpy Tools.

## 2. An editor with code

The official editors for Ren'Py games are of this kind. They are Ren'Py files that run in the game, so they can do anything the game can, and can break it too. You can share the `.rpy` file as it is, or put its text in a field named `code` of a `.json` file, which also says for which game it is and who made it. The app warns people before it adds such a file, and makes a backup of their saves first. It does not take code for games with pupils of a school in them (`only_lists` in `index.json`).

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

`index.json` lists them, and the app looks there for updates. `package` is the game's name on Android, or `pc.` and the name of its program when it is not known. `pc` holds the names of its `.exe` on Windows, in small letters, without spaces and signs. Unity editors have `"format": 2`, so that versions of the app from before 0.8 pass over them, those with `rows` or `do` have `"format": 3` (from 0.9.1), those with `world` or questions have `"format": 4` (from 0.10), and those for RPG Maker and Unreal games, or with anything else that came with 0.11, have `"format": 5`. `"only_lists": true` marks a game with pupils of a school in it: the app then takes no code from others for it. After a change, raise `version` in it and in the file, and run `python tools/update-index.py`. The apps look for new versions by themselves when they open. `"format": 7` is for an Unreal editor that uses `"on": true` with `"keep"`, or `"if": [a, "=", b]`, which shows a row only while the comparison is true.

Not accepted here: game files, art or scripts, and anything that makes characters minors or relatives in sexual content.
