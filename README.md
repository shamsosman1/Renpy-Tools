# Renpy Tools

An Android app that edits Ren'Py games while you play them. A green **EDIT** button floats over the game. Tap it to change money, stats, items and more. Changes work at once, without a restart.

This is an early version. It was tested on one phone (Samsung, Android 17) with two games: Summertime Saga and Witch Trainer Silver.

## What it does

- **Finds your Ren'Py games** and adds a small connector file to the ones you choose. It can take that file out again.
- **Works in games without an editor of their own.** Search for a name such as `money`, or for the number you see on the screen. Change it, lock it, undo it, or save it for next time.
- **Special editors for two games:** Summertime Saga (21.0.0-wip.8648) and Witch Trainer Silver (1.50.0).
- **Backs up your saves** and brings them back, one at a time or all together.
- **Presets:** set several values with one tap.
- **Share editors** as small files, and add the ones others made.

## Install

You need Android 8 or newer, and [Shizuku](https://shizuku.rikka.app), a free app that lets other apps reach the folders of your games. No root is needed.

1. Install Shizuku and start it. It shows you how.
2. Download the newest `.apk` from [Releases](https://github.com/shamsosman1/Renpy-Tools/releases) and install it.
3. Open Renpy Tools and allow what it asks for.
4. Tap your game, then **Add**.
5. Tap **Play**, load a save, and tap the green button.

Shizuku stops when the phone restarts. You only need it to add or update files and to make backups. The editor itself works without it.

## Good to know

- **Save your game before you change story values.** Money is harmless. Skipping story steps can leave a game stuck.
- **Your saves and values never leave the phone**, unless you share a file yourself. The app goes online only to look for updates on this page.
- **Editors that contain code** run inside the game and can damage saves. The app warns you before it adds one. Take them only from people you trust.
- **Uninstalling a game** can delete its saves. Removing Renpy Tools does not.
- This project has no connection with the makers of Ren'Py, Shizuku or any game. It contains no game files, art or scripts.

## For developers

| Folder | What is in it |
| --- | --- |
| `app/` | The Android app, in plain Java. `sh build.sh` builds it on Windows with Git Bash. |
| `app/src/main/assets/zz_renpytools_link.rpy` | The connector that goes into a game. It holds the automatic editor. |
| `editors/` | The official editors, and [how to make your own](editors/README.md). |
| `standalone/` | The same two editors as single files that work without the app, for example on a PC. Copy one into the `game` folder. |
| `tests/connector/` | Runs the connector in the engine of any Ren'Py game on a PC. |

The connector asks the app for work through a content provider, so a game needs no internet permission for it. It works with Ren'Py 7 and 8. It adds nothing to your saves, so they still open after you remove it.

No licence has been chosen yet.
