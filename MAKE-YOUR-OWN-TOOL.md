# Make your own tool

All the code here is free to use, change and share, also in projects of your own. The [MIT licence](LICENSE) asks for one thing: keep the copyright notice with it.

Pick what you want to make:

| You want | Do you need to program? | Go to |
| --- | --- | --- |
| A list of values and presets for your favourite game | No | [Part 1](#1-a-list-of-values-for-a-game) |
| An editor with its own buttons and pages | A little Python | [Part 2](#2-an-editor-with-its-own-buttons) |
| Your own version of this app | Some Java, or an AI assistant | [Part 3](#3-your-own-version-of-the-app) |
| A new tool that talks to Ren'Py games | Yes, or an AI assistant | [Part 4](#4-a-new-tool-from-nothing) |

An AI coding assistant can do much of parts 2 to 4. Give it [the guide for AI assistants](AI-GUIDE.md), which holds everything it needs to know, and say what you want. Always test with a copy of your saves.

## 1. A list of values for a game

You do all of this in the app, on a phone or on a PC.

1. Open the game with Renpy Tools, load a save, and tap **EDIT**.
2. Search for a value: its name, such as `money`, or the number you see in the game.
3. Tap **Save** on the values you want to keep.
4. Open the game's page in Renpy Tools and tap **Share my values and presets**.

The file you get is your editor. Others open it with Renpy Tools on their phone, or add it on the game's page with **Import an editor from a file**. To give it pages, names and limits, open it in a text editor: [the format is explained here](editors/README.md#1-a-list-of-values).

## 2. An editor with its own buttons

This is a Ren'Py file that runs inside the game. [The guide for editors](editors/README.md#2-an-editor-with-code) shows a small one that works. Those in [`editors/`](editors) are full examples.

Every game already has the page **Tools**, with choices, scenes, the gallery, a time machine, easier reading, speed and pictures. So your editor only needs what is special in its game.

To try it out:

1. Add your `.rpy` file on the game's page with **Import an editor from a file**. The app warns you and backs up the saves first. (To say in the file for which game it is, put its text in the `code` field of a `.json` editor file instead. The app takes no code for games with pupils of a school in them.)
2. Start the game, load a save, and tap **EDIT**.
3. If a page does not work, it says so in the panel. Longer messages are in `log.txt` and `traceback.txt` in the game's folder.

An editor made on a PC also works on a phone, and the other way round. But the phone version of a game can be shorter. Before you offer a scene, ask `renpy.has_label("its_name")`.

To offer it to everyone here, open a pull request that adds a folder to `editors/` and an entry to `editors/index.json`. Once it is in, the apps find it by themselves.

## 3. Your own version of the app

You need a computer with [Android Studio](https://developer.android.com/studio), and an Android phone.

1. Download this repository: the green **Code** button, then **Download ZIP**.
2. Download `sherpa-onnx-2.0.4.aar` from [the voice engine's page](https://github.com/k2-fsa/sherpa-onnx/releases/tag/v2.0.4), and put it in `app/libs/`.
3. Open the `app` folder in Android Studio and let it download what it needs.
4. **Give your app its own name**, or it cannot be installed next to this one. Choose something like `com.example.mytool`, and put it in all three places:
   - `applicationId` in `app/build.gradle`
   - `APP` in `app/src/main/assets/zz_renpytools_link.rpy`, with `.link` behind it
   - `find_app()` in `app/src/main/assets/zz_voices.rpy`, with `.voices/say` behind it
5. Change the name people see: `android:label` in `app/src/main/AndroidManifest.xml`.
6. Send your users to your own page: change `REPO` in `Web.java`, and `TOPIC` in `Requests.java` and `tools/requests.py`. Otherwise your app offers the updates of this one, and the requests of your users arrive here. The voices come from that page too, so copy the files of the release [`voices-1`](https://github.com/shamsosman1/Renpy-Tools/releases/tag/voices-1) into a release of yours with the same name.
7. Connect the phone and press **Run**.

Before you share your app, make a signing key: **Build > Generate Signed App Bundle or APK**. Keep that file and its password safe. Without them, you can never update the app on anyone's phone. Never put them in a public repository.

**For Windows** it is quicker: change what you like in the `pc` folder and double-click `build.cmd`. It uses the compiler that is part of Windows. `build.cmd 32 FILE` makes the 32-bit version. Give your app its own names here too:

- the pipe, in `Link` in `pc/Game.cs` and in `PIPE` in the connector
- the folder, in `Home` in `pc/App.cs`
- the two names that begin with `RenpyTools.` in `Main` in `pc/App.cs`, or only one of the two apps can be open
- `Repo` and `Topic` in `pc/Web.cs`

**Updates:** both apps look for the newest release on your page when they open. To publish one:

1. Raise `versionCode` and `versionName` in `app/build.gradle`, and `Version` in `pc/App.cs`. Use the same number for both, with two or three parts, such as `1.1` or `1.1.2`.
2. Make a release on GitHub with that number as its tag, such as `v1.1`.
3. Add one `.apk` and one `.exe` to it. The 32-bit version needs `32bit` in its file name. An app that does not find its kind of file in the newest release shows no update.

Where things are:

| File | What it does |
| --- | --- |
| `GameFiles.java`, `FilesService.java` | Reach the game's folder: through Wireless debugging, Shizuku, or the game itself |
| `Adb.java`, `PairReceiver.java` | Pair with Android's Wireless debugging and use it |
| `LinkProvider.java` | The door that games knock on for work |
| `BubbleService.java`, `Panel.java` | The green button and the panel over the game |
| `Saves.java` | Backups |
| `Editors.java` | Official and imported editors |
| `Voices.java`, `VoiceProvider.java` | The download and the speech |
| `Updates.java` | Finds and installs a newer version |
| `Share.java`, `Mods.java`, `Pictures.java` | Move saves to a PC, turn mods off, and keep pictures |
| `Requests.java`, `tools/requests.py` | Send a request, and turn it into an issue on GitHub |
| `pc/` | The same for Windows. `Overlay.cs` has the button and the panel, `Game.cs` the pipe to the game, and `Web.cs` the updates, requests and voices |
| `zz_renpytools_link.rpy` | The part inside the game. It finds, changes and locks values |
| `zz_renpytools_tools.rpy` | The page **Tools**, for every game |
| `unity/`, `pc/Unity.cs` | The part inside a Unity game, and how the Windows app puts it there |
| `unreal/`, `pc/Unreal.cs` | The same for an Unreal game. UE4SS, a tool by other people, runs our script there |
| `maker/`, `pc/Maker.cs` | The same for RPG Maker MV and MZ, as a plugin |
| `pc/Speech.cs` | The voices for games that are not made with Ren'Py: there the app itself speaks |
| `languages.txt` | All texts in nine languages. `python tools/languages.py` finds mistakes |

## 4. A new tool from nothing

[`test-app/`](test-app) is the small app this project began with. It does three things only: put a file in a game, change one value while the game runs, and show a button over it. Start there.

**How it works**

1. Ren'Py loads every `.rpy` file in `Android/data/<game>/files/game/`. So a tool can add code to a game without changing the game itself.
2. Android keeps that folder closed. The phone's own Wireless debugging opens it, without root and without a computer. On older phones [Shizuku](https://shizuku.rikka.app) does.
3. The code in the game asks the app a few times a second: "Is there work for me?" It does that by calling a `ContentProvider` in the app through `jnius`, which comes with Ren'Py. The game needs no internet permission for that.
4. The app gives only the games you chose access, with `grantUriPermission`. That also lets the game see the app at all.
5. The game does the work on its main thread and sends the answer along with its next question.

**On Windows** it is simpler. The game's folder is open, so the file goes straight into `game/`. The game asks its questions through a named pipe, which only programs of the same user can open.

**What cost us crashes and lost values**

- After a change, call `renpy.retain_after_load()`, or the change is gone after loading.
- Going back in the story brings old values back. To lock a value, check it in `config.periodic_callbacks`.
- Change values only on the game's main thread. Talk to the app only on another one.
- Nothing of yours may get into a save, or the save will not open without your tool. Keep your data in `builtins.dict()` and `builtins.list()`, never in the `{}` and `[]` of a `.rpy` file. Do not give your own objects to screens.
- Use `acquireUnstableContentProviderClient`. With the ordinary call, Android closes the game when it closes your app.
- When you put a file in place, write it under another name first, check it, and then rename it. A copy that stops halfway destroys a save.
- Some games lock their saves. Then only the game itself can copy them.
- Android takes the access away when a game is force-closed or the phone restarts. Give it again each time your app opens.
- Android's window with the pairing code closes when the user leaves the settings, but not when they pull down the notifications. So let them type the code into a notification.
- Android forgets a pairing after 7 days, even when it is used. Let games that have your code do their own file work.
- Only from Android 12 may Wireless debugging open `Android/data` on every phone. Android 12 also stops telling its port some seconds after pairing, so connect at once.
- People open a game twice, by mistake or not. Give each one its own connection, so that closing one does not take the button away from the other.
- Windows does not let a running program be overwritten, but it can be renamed. That is how the app updates itself: see `Updates` in `pc/Web.cs`.
- Speech engines need a lot of memory. `VoiceProvider.java` shows how to leave the model on storage and still be as fast.
- Test like this: change a value, walk to another room, save, load, then take your tool out and load again.

## Please keep to these rules

- Do not put game files, art or scripts in your repository. They belong to the makers of the game.
- Do not make characters minors or relatives in sexual content. Such editors are not accepted here.
- Warn people before your tool changes something it cannot undo, and back up their saves first.
- The voices have [rules of use](app/src/main/assets/third-party-licences.txt) of their own. Tell people that the speech is made by a computer.
