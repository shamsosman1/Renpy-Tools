# Renpy Tools

An Android app that edits Ren'Py games while you play them. A green **EDIT** button floats over the game. Tap it to change money, stats, items and more. Changes work at once, without a restart.

This is an early version. It was tested on one phone (Samsung, Android 17) with three games: Summertime Saga, Witch Trainer Silver and The Headmaster. Pairing was tested on that phone, and on virtual phones with Android 12 and 17.

## What it does

- **Finds your Ren'Py games** and adds a small connector file to the ones you choose. It can take that file out again.
- **Works in games without an editor of their own.** Search for a name such as `money`, or for the number you see on the screen. Change it, lock it, undo it, or save it for next time.
- **Special editors for three games:** Summertime Saga (21.0.0-wip.8648), Witch Trainer Silver (1.50.0) and The Headmaster (0.17.3.7).
- **Backs up your saves** and brings them back, one at a time or all together.
- **Presets:** set several values with one tap.
- **Share editors** as small files, and add the ones others made.
- **Voices** (you choose): reads the story aloud in any of your games, with a voice for each character. The speech is made by a computer, on the phone itself. There are 64 voices: women and men, younger and older adults. English only.
- **Nine languages:** English, Arabic, Chinese, French, German, Indonesian, Portuguese, Russian and Spanish, for the app and the panel over the game. The app follows your phone, or choose one under Settings.
- **Ask for an editor:** a game without one has a button for that on its page. The request appears in [this list](https://github.com/shamsosman1/Renpy-Tools/issues?q=label%3A%22editor+request%22).

## Install

You need Android 12 or newer and Wi-Fi. No root, no computer and no other app.

1. Download the newest `.apk` from [Releases](https://github.com/shamsosman1/Renpy-Tools/releases) and install it.
2. Open Renpy Tools and allow what it asks for.
3. Android keeps the folders of games closed, so pair Renpy Tools with your phone once. The app opens the right settings and tells you what to tap. At the end you type a 6-digit code that Android shows you.
4. Tap your game, then **Add**.
5. Tap **Play**, load a save, and tap the green button.

You need Wi-Fi and the pairing only to add a game. After that the game can update its own files and hand over its own saves. Android forgets the pairing after 7 days, so if you add another game later, you may have to pair again.

**Android 11** can pair too, but only some phones then open the folders. The app tells you.

**Android 8 to 10** has no such pairing. There you need [Shizuku](https://shizuku.rikka.app), a free app that opens the folders, started with a computer. The app shows you how. Shizuku also works on newer phones, if you already use it.

## Good to know

- **Save your game before you change story values.** Money is harmless. Skipping story steps can leave a game stuck.
- **Your saves and values never leave the phone**, unless you share a file yourself. The app goes online only to look for updates on this page, to download the voices, and to send a request for an editor, each time when you tap a button for it.
- **A request for an editor is public.** It holds the name and version of the game, your notes, and a code that is the same only for your phone and this game, so that each phone asks once. No name, no account and no save. It travels through [ntfy.sh](https://ntfy.sh), a free message service, and shows up under [Issues](https://github.com/shamsosman1/Renpy-Tools/issues) within a few hours.
- **Editors that contain code** run inside the game and can damage saves. The app warns you before it adds one. Take them only from people you trust.
- **The voices** need 137 MB to download and 400 MB of storage, once for all games. They stay on storage while they speak, so they take little memory. The game shows **AUTO**, **VOICE** and **MORE** while someone talks. Android can cut off the app's contact with a game, for example after the phone restarts. The button then says "open Renpy Tools": do that once, and go back to the game.
- **What the pairing allows:** it uses Android's own Wireless debugging, which can do much more than open folders. Renpy Tools uses it only for the folders of your games. It switches Wireless debugging on when it needs it, and off again right after. The key stays locked in your phone. To take the access back, open Developer options, Wireless debugging, tap RenpyTools and then Forget.
- **Uninstalling a game** can delete its saves. Removing Renpy Tools does not.
- This project has no connection with the makers of Ren'Py, Shizuku or any game. It contains no game files, art or scripts.

## Make your own

[Make your own tool](MAKE-YOUR-OWN-TOOL.md) explains it step by step, from a list of values that needs no programming to an app of your own.

## For developers

| Folder | What is in it |
| --- | --- |
| `app/` | The Android app, in plain Java. `sh build.sh` builds it on Windows with Git Bash. It needs the voice engine in `app/libs/`: see `build.gradle`. |
| `app/src/main/assets/zz_renpytools_link.rpy` | The connector that goes into a game. It holds the automatic editor. |
| `app/src/main/assets/zz_voices.rpy` | The voices. On a phone the app makes the speech. On a PC this file does it alone, but it needs a file with the voice engine, which is not published here. |
| `app/src/main/assets/languages.txt` | The app's texts in all languages. Corrections are welcome: change a line and send it. |
| `tools/` | Makes the list of official editors and the download with the voices, checks the translations, and turns requests for editors into issues. |
| `editors/` | The official editors, and [how to make your own](editors/README.md). |
| `standalone/` | The same two editors as single files that work without the app, for example on a PC. Copy one into the `game` folder. |
| `test-app/` | The small app this began with: a good example to start from. |
| `tests/connector/` | Runs the connector in the engine of any Ren'Py game on a PC. |

The connector asks the app for work through a content provider, so a game needs no internet permission for it. It works with Ren'Py 7 and 8. It adds nothing to your saves, so they still open after you remove it.

This project's own code has the [MIT licence](LICENSE): you may use, change and share it. It uses the work of others: see [the list and their licences](app/src/main/assets/third-party-licences.txt). The voices have rules of use, which come with the download.
