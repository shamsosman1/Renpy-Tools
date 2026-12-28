# Renpy Tools

An app for Android and Windows that edits Ren'Py games while you play them. A green **EDIT** button floats over the game. Tap it to change money, stats, items and more. Changes work at once, without a restart. On Windows it also works in most games made with Unity, Unreal Engine or RPG Maker.

**Status:** early version. Tested with Android 12 and 17 and with Windows 11, in games made with Ren'Py 7.4 to 8.6, Unity 2017.2 to 6.3, Unreal Engine 5.4, 5.7 and 5.8, RPG Maker MZ 1.7 to 1.10 and RPG Maker MV 1.6. Windows 10 is not tested yet.

## What it does

- **Finds your Ren'Py games** and adds a small connector file to the ones you choose. It can take that file out again.
- **Works in every game, with an automatic basic editor.** Search for a name such as `money`, or for the number you see on the screen. Change it, lock it, undo it, or save it for next time.
- **Unity games, on Windows** (new in 0.8): search, change, lock and undo values, keep them for next time, and back up your saves. Both kinds of Unity games work, Mono and IL2CPP. Since 0.11 games from about 2017 on work too. Games that their makers locked against tools do not. Online games are refused, because changed values are unfair there and can get you banned.
- **Unreal and RPG Maker games, on Windows** (new in 0.11): the same search, locks, undo and saved values. Unreal games also get speed, jumping, flying and a way out when you are stuck. They need [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS), a free tool by other people, which the app downloads once (9 MB) when you add the first one. RPG Maker means MV and MZ. Since 0.14 every game made with them gets a big panel without a special editor: the party with its skills and gear, all items, money and counters, maps to go to, walls, battles and rewards, saving anywhere, and the variables and switches of the game by name.
- **Special editors for ten Ren'Py games:** Summertime Saga (21.0.0-wip.8648), Witch Trainer Silver (1.50.0), The Headmaster (0.17.3.7), Midnight Shifts with Femboy (the Android demo and the PC version), and for the PC versions of Harem Hotel (0.19.1), Lust Hunter (0.132.2), Indecent Wife Hana (0.6.32), NTR'd By Clumsiness (1.0.0) and ProjectERP (0.21.0, only the practice against the computer).
- **Doki Doki Literature Club! (1.1.1) has the biggest one,** for the PC version: go to any day of any act, write poems for the one you like and see who likes which word, read every poem, saves that the story cannot delete, a softer way through the hardest scenes, weather and effects, and a stage for scenes of your own.
- **Special editors for six Unity games on Windows:** Janitor of Love (0.16), Dragn Wash (9/9/2026), FAP Nights at Frenni's (0.2.2), Tropical Monster Girls (1.6.0, with every craftable item, building and boss, and repairs of the game's own mistakes), Roshutsu (alpha 7.1) and Lifeguard Holic (2.1).
- **Special editors for seven more games on Windows:** Project Exhibitionist (3.1.0: money, ranks, clothes, and runs in which nobody can catch you), NTR Office and Cloud Meadow (0.2.6.0c), made with Unity, NTR Hunter (1.4.0), made with RPG Maker, and Sapphire Safari (2.1.427), Wicked Island (26.12.15) and, new in 0.13, Sex Trainers Diary, made with Unreal. The three for Unreal games change things such as money, items, skills and time, and nothing about the scenes. The one for Sex Trainers Diary has a switch *Clean mode*, on from the start, that takes one event, one mini game and the children in the streets out of the game.
- **Outfits without the stats:** in Witch Trainer Silver, Harem Hotel and Lust Hunter, change what a character wears. No level or value changes, so nothing else in the story unlocks.
- **A BACK button in every game,** except those made with Unreal: shows the last lines again, also in games that do not let you go back. The *Back* page lists what was said, with a way back to each line. A Ren'Py game also undoes what happened since then. Among Unity games, Janitor of Love, Dragn Wash, Tropical Monster Girls, Lifeguard Holic and NTR Office can go back. In the others you can read the texts again, and in Unreal games on the *Back* page while the voices are on. RPG Maker games go back within the talk that is going on.
- **Tools for every game,** in the panel over the game:
  - *Choices:* what each answer will change, before you choose it.
  - *Scenes:* which ones you have not seen, what leads to them, and a way to watch one.
  - *Gallery:* opens it.
  - *Time machine:* saves by itself every few minutes, and goes back.
  - *Reading:* bigger text, clearer fonts, a darker text box, faster skipping.
  - *Speed:* for games that are slow or get warm.
  - *Picture:* saves the scene without the text box.
- **Moves saves between your phone and your PC** over your own Wi-Fi, encrypted, with a code that you type once.
- **Turns mods on and off,** and shows which one was in the last error of a game.
- **Backs up your saves** and brings them back, one at a time or all together.
- **Update all:** when the app brings newer files or editors, one button puts them into all your games.
- **Presets:** set several values with one tap.
- **List or grid, and a search:** the games on the first page below each other or side by side, as many as the screen has room for. Type a part of a name to find one.
- **Share editors** as small files, and [add the ones others made](#add-an-editor-that-somebody-else-made). The app never replaces them by itself.
- **Voices** (you choose): reads the story aloud in every game that you add, with a voice for each character. No special editor is needed: since 0.12 this also goes for every Unity and Unreal game, where the app finds the talk on the screen by itself. If it reads the wrong text there or misses some, open EDIT in the game and correct it once under *Back*. The speech is made by a computer, on your own phone or PC. There are 64 voices: women and men, younger and older adults. English only. In Unity, Unreal and RPG Maker games the app itself speaks, so leave it open. **AUTO** goes on by itself after each line, **VOICE** turns the sound off and on, and **MORE** changes how a character sounds. **Read aloud** under MORE turns off the voice of only the character who is speaking.
- **Nine languages:** English, Arabic, Chinese, French, German, Indonesian, Portuguese, Russian and Spanish, for the app and the panel over the game. The app follows your phone or Windows, or choose one under Settings.
- **Ask for something:** a game without an editor has a button to request one, a game with an editor has a button to request a feature, and the first page has one to request a tool. The requests appear under [Issues](https://github.com/shamsosman1/Renpy-Tools/issues).

## Install on Android

You need Android 12 or newer and Wi-Fi. No root, no computer and no other app.

1. Download the newest `.apk` from [Releases](https://github.com/shamsosman1/Renpy-Tools/releases) and install it.
2. Open Renpy Tools and allow what it asks for.
3. Android keeps the folders of games closed, so pair Renpy Tools with your phone once. The app opens the right settings and tells you what to tap. At the end you type a 6-digit code that Android shows you.
4. Tap your game, then **Add**.
5. Tap **Play**, load a save, and tap the green button.

You need Wi-Fi and the pairing only to add a game. After that the game can update its own files and hand over its own saves. Android forgets the pairing after 7 days, so if you add another game later, you may have to pair again.

**Android 11** can pair too, but only some phones then open the folders. The app tells you.

**Android 8 to 10** has no such pairing. There you need [Shizuku](https://shizuku.rikka.app), a free app that opens the folders, started with a computer. The app shows you how. Shizuku also works on newer phones, if you already use it.

## Install on Windows

You need Windows 10 or 11. The app is one small file. There is nothing to install. Keep it in a folder of your own, such as your desktop, so that it can update itself there.

1. Download the newest `.exe` from [Releases](https://github.com/shamsosman1/Renpy-Tools/releases) and open it. The one with `32bit` in its name is only for a Windows with 32 bits. The normal one can also play the 32-bit version of a game. Windows may say that it does not know the program, because it has no paid certificate. Then click **More info** and **Run anyway**.
2. Click **Choose a game** and pick the game's own `.exe`. Other games in the same place then show up by themselves.
3. Click the game, then **Add**, then **Play**.
4. Load a save and click the green button. If you do not see it, press **F** in the game to leave full screen. In a Unity or Unreal game that is **Alt+Enter**, in an RPG Maker game **F4**. The **F8** key does the same as the button, also when a game holds on to the mouse.

To remove the app, first take it out of your games with the button on each game's page. Then delete the file, and the folder `%APPDATA%\RenpyTools`, which holds your settings and the backups of your saves.

## Add an editor that somebody else made

1. Open the game's page in the app. If the game is not added yet, tap **Add** first.
2. Tap **Import an editor from a file** and choose the file. The app takes two kinds:
   - a `.json` file. Most are only a list of values, which is safe. Some hold program code, and the app says so.
   - a `.rpy` file, for Ren'Py games. That is always program code. Such a file does not say for which game it is, so make sure that you are on the right page.
3. For program code, the app warns you and backs up your saves first. Then close the game fully and open it again.

What happens then:

- An editor with code takes the place of the official one. **Update all** leaves that game alone, so your editor stays.
- When a newer official editor comes out, the game shows **New official editor available**. Nothing changes until you tap **Use the official editor** on its page. Import your file again to go back.
- If the game does not start any more, open its page and tap **Turn off**.
- Three games have pupils of a school in them: Witch Trainer Silver, The Headmaster and Doki Doki Literature Club. For these, the app takes lists of values, but no editors with code.

How to make one: [editors/README.md](editors/README.md).

## Good to know

- **In a game that is not made with Ren'Py, save before you change something.** A wrong value can make the game close, for example when you lock a clock that the game needs. It starts normally again, because changes are only in memory until you save.
- **Save your game before you change story values.** Money is harmless. Skipping story steps can leave a game stuck.
- **Your saves and values never leave your phone or PC**, unless you share a file yourself. When you open the app, it looks on this page for updates, which sends nothing about you or your games. It downloads an update or the voices, and sends a request, only when you tap a button for it. Moving saves goes straight from one of your devices to the other.
- **A request is public.** It holds the name and version of the game, your notes, and a code that is the same only for your device and this request, so that nobody can send the same one again and again. No name, no account and no save. It travels through [ntfy.sh](https://ntfy.sh), a free message service, and shows up under [Issues](https://github.com/shamsosman1/Renpy-Tools/issues) within a few hours.
- **Editors that contain code** run inside the game and can damage saves. The app warns you before it adds one. Take them only from people you trust.
- **The voices** need 137 MB to download and 400 MB of storage, once for all games. They stay on storage while they speak, so they take little memory. On Windows it is 153 MB to download and 600 MB of storage. The game shows **AUTO**, **VOICE** and **MORE** while someone talks. Android can cut off the app's contact with a game, for example after the phone restarts. The button then says "open Renpy Tools": do that once, and go back to the game.
- **What the pairing allows:** it uses Android's own Wireless debugging, which can do much more than open folders. Renpy Tools uses it only for the folders of your games. It switches Wireless debugging on when it needs it, and off again right after. The key stays locked in your phone. To take the access back, open Developer options, Wireless debugging, tap RenpyTools and then Forget.
- **Uninstalling a game** can delete its saves. Removing Renpy Tools does not.
- This project has no connection with the makers of Ren'Py, Shizuku or any game. It contains no game files, art or scripts.

**Not part of this project, only for those who want it:** [Better game for Tropical Monster Girls](https://github.com/shamsosman1/Renpy-Tools/releases/tag/extra-better-game-1), a fan's mod for that one game: a real map, goals, talks between companions, repairs, and Arabic as one more language in the game's own menu. It needs no app.

## Make your own

[Make your own tool](MAKE-YOUR-OWN-TOOL.md) explains it step by step, from a list of values that needs no programming to an app of your own.

Do you use an AI assistant? Give it [the Ren'Py guide for AI assistants](AI-GUIDE.md). It covers Ren'Py and the other engines, with examples for Ren'Py 7.4 to 8.6.

## For developers

| Folder | What is in it |
| --- | --- |
| `app/` | The Android app, in plain Java. `sh build.sh` builds it on Windows with Git Bash. It needs the voice engine in `app/libs/`: see `build.gradle`. |
| `pc/` | The Windows app, in plain C#. `build.cmd` builds it with the compiler that is part of Windows, so there is nothing to install. |
| `app/src/main/assets/zz_renpytools_link.rpy` | The connector that goes into a game. It holds the automatic editor. |
| `app/src/main/assets/zz_renpytools_tools.rpy` | The tools for every game. |
| `app/src/main/assets/zz_voices.rpy` | The voices. On a phone the app makes the speech. On a PC this file does it alone, with the engine and voices that the app downloads. |
| `unity/` | The same for Unity games: the connector, and the way into the games that need one. `build.cmd` builds it into the Windows app. |
| `unreal/` | The connector for Unreal games, a Lua script that UE4SS runs. |
| `maker/` | The connector for RPG Maker MV and MZ, as a plugin. |
| `app/src/main/assets/languages.txt` | The app's texts in all languages. Corrections are welcome: change a line and send it. |
| `tools/` | Makes the list of official editors and the download with the voices, checks the translations, and turns requests for editors into issues. |
| `editors/` | The official editors, and [how to make your own](editors/README.md). |
| `standalone/` | Older editors for two games as single files that work without the app. Copy one into the `game` folder. |
| `test-app/` | A minimal Android app: a good example to start from. |
| `tests/connector/` | Runs the connector and the tools in the engine of any Ren'Py game on a PC. |
| `tests/pc/` | Checks the Windows app without its windows. |
| `tests/unity/` | Checks the part for Unity games, without Unity and without a game. |
| `tests/maker/` | Checks the plugin for RPG Maker games with Node.js, without a game. |
| `tests/share/` | Moves files between the phone's code and the Windows app's code. |

The connector asks the app for work: on Android through a content provider, on Windows through a named pipe that only your own programs can open. So nothing goes over the network, and a game needs no internet permission for it. It works with Ren'Py 7 and 8. It adds nothing to your saves, so they still open after you remove it.

This project's own code has the [MIT licence](LICENSE): you may use, change and share it. It uses the work of others: see [the list and their licences](app/src/main/assets/third-party-licences.txt). The voices have rules of use, which come with the download.
