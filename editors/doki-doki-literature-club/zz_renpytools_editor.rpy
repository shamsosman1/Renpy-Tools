# Editor for Doki Doki Literature Club!, for the Renpy Tools app (made for 1.1.1, the free version).
# Starts the story on any day of any act, writes poems, keeps the saves that the game deletes,
# softens or skips what is too much, and has a stage with music and effects.
# The girls in this game go to school, so there is nothing sexual in here, and there never will be.
#
# Nothing of this file ends up in a save: what it shows is made of the game's and Ren'Py's own parts.

init 1000 python in renpytools_editor:

    import os
    import re

    import store
    from store import config, im, persistent, renpy, renpytools_link as link
    from store.renpytools_link import builtins

    new, many, one = builtins.dict, builtins.list, builtins.tuple
    button, row = link.button, link.row

    TABS = (("story", "Story"), ("poems", "Poems"), ("friends", "Friends"), ("saves", "Saves"), ("rules", "Rules"), ("stage", "Stage"), ("more", "More"))
    FRIENDS = (("sayori", "Sayori"), ("natsuki", "Natsuki"), ("yuri", "Yuri"), ("monika", "Monika"))
    NAMES = new(FRIENDS)

    # Rules count in every save. They are kept as a tuple of words.
    KEEP = ("keep", "Your saves stay safe", "At some points the story deletes all saves, and refuses to open or make any. With this on, none is deleted, and each opens in the act where it was made.")
    RULES = (
        ("skip", "Skipping always works", "Also where the game turns it off. Monika does not mind either."),
        ("pauses", "Click through every pause", "Also the long ones where the game makes you wait"),
        ("menu", "The buttons below the text are always there", "The game hides them in some scenes"),
        ("gentle", "No scares by chance", "Some frights only come now and then. With this on, they never come."),
        ("soft", "The two hardest scenes are left out", "Act 1 and act 2 each end with one. A short line says that something was left out, and the story goes on."),
        ("private", "The game forgets who you are", "It reads the name of your Windows account and which programs run, and one scene in act 3 uses them. With this on, it forgets both right away."),
    )
    # The story, in the order it is told. After the act and the texts comes where it is: a label, or a line of
    # the script as (file, kind of line, what it says, how many of the same come before). Then the chapter, and
    # how many poems have been written by then.
    STARTS = (
        (0, "Day 1", "An ordinary school day, and a club that needs a new member", "start", 0, 0),
        (0, "Day 1, evening", "Your first poem", ("script", "Call", "poem", 0), 0, 0),
        (0, "Day 2", "Everyone shares a poem", ("script", "Python", "chapter = 1", 0), 1, 1),
        (0, "Day 2, evening", "Your second poem", ("script", "Call", "poem", 1), 1, 1),
        (0, "Day 3", "Getting to know each other", ("script", "Python", "chapter = 2", 0), 2, 2),
        (0, "Day 3, evening", "Your third poem", ("script", "Call", "poem", 2), 2, 2),
        (0, "Day 4", "Plans for the festival", ("script", "Python", "chapter = 3", 0), 3, 3),
        (0, "Sunday", "Getting ready at home, with one of the girls", ("script", "Python", "chapter = 4", 0), 4, 3),
        (0, "Monday", "The day of the festival. A hard scene.", ("script", "Python", "chapter = 5", 0), 5, 3),
        (1, "It begins again", "The first morning once more. Something is wrong with it.", "start", 0, 0),
        (2, "Day 1", "The same club, but not quite", "start", 0, 0),
        (2, "Day 1, evening", "A poem", ("script", "Call", "poem", 3), 0, 0),
        (2, "Day 2", "Sharing poems", ("script", "Python", "chapter = 1", 1), 1, 1),
        (2, "Day 2, evening", "A poem", ("script", "Call", "poem", 4), 1, 1),
        (2, "Day 3", "The mood in the club gets worse", ("script", "Python", "chapter = 2", 1), 2, 2),
        (2, "Day 3, evening", "A poem", ("script", "Call", "poem", 5), 2, 2),
        (2, "Day 4", "Getting ready for the festival. A hard scene.", ("script", "Python", "chapter = 3", 1), 3, 3),
        (3, "The room", "Somebody has been waiting for you", "start", 0, 0),
        (3, "After the poem", "She reads what you wrote for her", "ch30_postpoem", 0, 0),
        (3, "Just talking", "She talks for as long as you like. The page More has what about.", "ch30_autoload", 0, 0),
        (3, "Her file is gone", "What happens when you delete monika.chr", "ch30_end", 0, 0),
        (4, "The last day", "The club once more. With all pictures seen, it ends in another way.", "start", 0, 0),
        (4, "The credits", "The song at the end", "credits", 0, 0),
    )
    ACTS = new(((0, "Act 1"), (1, "Between the acts"), (2, "Act 2"), (3, "Act 3"), (4, "Act 4")))
    # A line that only comes up once an act has been reached.
    PROOF = ((4, "ch40_main"), (3, "ch30_main"), (2, "ch20_main2"), (1, "ch10_main"))

    PLACES = (("club_day", "Club"), ("class_day", "Classroom"), ("corridor", "Corridor"), ("residential_day", "Street"), ("house", "House"), ("kitchen", "Kitchen"), ("bedroom", "Your room"), ("notebook", "Notebook"))
    MUSIC = (("t1", "Main menu"), ("t2", "On the way to school"), ("t3", "In the club"), ("t4", "Writing a poem"), ("t5", "Sharing poems"), ("t6", "Together"), ("t7", "Trouble"), ("t8", "Feelings"), ("t9", "Close"), ("t10", "Sad"), ("m1", "Monika"))
    EFFECTS = (("petals", "Petals"), ("snow", "Snow"), ("rain", "Rain"), ("lights", "Fireflies"), ("night", "Night"), ("sunset", "Sunset"), ("film", "Old film"), ("edges", "Dark edges"))
    MOMENTS = (("shake", "Shake"), ("flash", "Flash"), ("tear", "Torn screen"), ("invert", "Wrong colors"))
    PICTURES = ("Natsuki 1", "Natsuki 2", "Yuri 1", "Yuri 2", "Sunday with Natsuki", "Sunday with Yuri", "Sayori 1", "Sayori 2", "Sayori 3", "Monika")

    # Only changed, never assigned again: see the connector.
    T = new(
        favorite=None, all=False, author="sayori", lines=new(), words=(), topic=None,
        effects=(), until=0,
        stage=None, place="club_day", cast=new(), line=("", ""), speaker="sayori",
    )

    if persistent.renpytools_rules is None:
        # On from the start, because what the game deletes is gone for good.
        persistent.renpytools_rules = ("keep",)

    def engine():
        import renpy as real
        return real

    def note(text):
        link.S["note"] = text

    def rule(name):
        return name in persistent.renpytools_rules

    def set_rule(name, on):
        rules = builtins.set(persistent.renpytools_rules) - builtins.set((name,))
        persistent.renpytools_rules = one(sorted(rules | builtins.set((name,)) if on else rules))

    def flip(name):
        set_rule(name, not rule(name))
        note("On, in every save, until you turn it off" if rule(name) else "Off")

    def rule_row(what):
        name, label, about = what
        return row(label, about, buttons=(button("On" if rule(name) else "Off", ("e:rule", name), on=rule(name)),))

    # The script ----------------------------------------------------------------------------

    def file_of(node):
        return os.path.splitext(os.path.basename(node.filename))[0]

    def find(file, kind, text=None, before=0):
        """A line of the game's script, found by what it says."""
        if file not in T["lines"]:
            T["lines"][file] = sorted((i for i in engine().game.script.namemap.values() if file_of(i) == file), key=lambda i: i.linenumber)
        for node in T["lines"][file]:
            if type(node).__name__ == kind:
                says = node.code.source.strip() if kind == "Python" else node.label if kind == "Call" else node.name if kind == "Label" else getattr(node, "what", None)
                if text is None or says == text:
                    if not before:
                        return node
                    before -= 1
        raise Exception("This version of the game is built in another way.")

    def act_of(node):
        """The act that a line belongs to, as the game counts them, or None."""
        file = file_of(node)
        if file == "script":
            blocks = next(i for i in T["lines"].get(file) or (find(file, "Label", "start") and T["lines"][file]) if type(i).__name__ == "If" and i.entries[0][0] == "persistent.playthrough == 0").entries
            for condition, block in reversed(blocks):
                if block[0].linenumber <= node.linenumber:
                    return builtins.int(condition[-1])
            return None
        if file.startswith("script-exclusives"):
            return 2 if "exclusives2" in file else 0
        if file == "credits":
            return 4
        found = re.match(r"script-ch(\d+)$", file)
        return new(((1, 1), (2, 2), (3, 3), (4, 4))).get(builtins.int(found.group(1)) // 10, 0) if found else None

    def act_now():
        """Asks the script and not the game, which only remembers how far it came at last."""
        base = engine().game.contexts[0]
        for name in one(reversed(base.return_stack)) + (base.current,):
            node = engine().game.script.namemap.get(name)
            act = act_of(node) if node else None
            if act is not None:
                return act
        return None

    def in_weekend():
        """In the part of act 2 that makes the player wait for a whole weekend."""
        node = engine().game.script.namemap.get(engine().game.contexts[0].current)
        return node is not None and file_of(node) == "script-ch23" and find("script-ch23", "Label", "yuri_kill_2").linenumber <= node.linenumber < find("script-ch23", "Label", "yuri_kill_3").linenumber

    # Going somewhere -----------------------------------------------------------------------

    def clean():
        """Takes away what one act leaves behind for the others."""
        store.m.display_args["callback"], store.m.what_args["slow_abortable"] = MONIKA
        store.style.say_dialogue = store.style.normal
        store.style.say_window = store.style.window

    def leave(where):
        """Goes to a line of the script. What was there before is not returned to."""
        contexts = engine().game.contexts
        contexts[0].set_return_stack(())
        if len(contexts) > 1:
            renpy.jump_out_of_context(where)
        renpy.jump(where)

    def set_favorite(who, poems):
        """The game picks its scenes by who liked the latest poem and by how many
        poems, so both always have to fit together."""
        act2 = persistent.playthrough == 2
        if act2 and who not in ("natsuki", "yuri"):
            who = "yuri"
        store.poemwinner = [who if i < poems else "sayori" for i in range(3)]
        for name in ("sayori", "natsuki", "yuri", "monika"):
            setattr(store, name[0] + "_appeal", poems if name == who else 0)
            setattr(store, name[0] + "_poemappeal", [1 if name == who and i < poems else 0 for i in range(3)])
        return who

    def go(number):
        act, label, about, where, chapter, poems = STARTS[number]
        if not persistent.playername:
            raise Exception("Type your name first, at the top of this page.")
        if len(engine().game.contexts) > 2:
            raise Exception("Close the game's own menu first.")
        if where != "start" and not builtins.isinstance(where, link.TEXT):
            where = find(*where).name

        def start():
            persistent.playthrough, persistent.autoload, persistent.ghost_menu = act, None, False
            persistent.yuri_kill, persistent.monika_kill = 0, False
            store.restore_relevant_characters()
            renpy.save_persistent()
            clean()
            store.player = persistent.playername
            store.anticheat = persistent.anticheat
            store.chapter = chapter
            store.s_name, store.n_name, store.y_name, store.m_name = [i[1] for i in FRIENDS]
            who = set_favorite(T["favorite"] or favorite() or "sayori", poems)
            store.ch1_choice = who
            store.ch4_scene = who if who != "sayori" else "yuri"
            store.ch4_name = NAMES[store.ch4_scene]
            store.sayori_confess, store.poemsread = True, 0
            for name in ("help_sayori", "help_monika", "natsuki_23", "in_sayori_kill", "in_yuri_kill"):
                setattr(store, name, None)
            for name in ("s_readpoem", "n_readpoem", "y_readpoem", "m_readpoem", "n_read3", "y_read3", "n_poemearly", "y_gave", "y_ranaway", "n_exclusivewatched", "y_exclusivewatched", "seen_eyes_this_chapter"):
                setattr(store, name, False)
            store.quick_menu = store.allow_skipping = config.allow_skipping = True
            config.skipping = None
            for channel in ("music", "music_poem", "sound"):
                renpy.music.stop(channel=channel, fadeout=0.5)
            for screen in ("tear", "invert", "poem", "dialog", "quick_menu", "fake_skip_indicator"):
                renpy.hide_screen(screen)
            scenes = engine().game.contexts[0].scene_lists
            for layer in config.layers:
                scenes.set_layer_at_list(layer, [])
                if layer not in ("screens", "transient", "overlay"):
                    scenes.clear(layer)
            leave(where)

        link.later(start)

    def let_out():
        """The game opens right in one scene each time, and has no main menu then."""
        persistent.autoload = None
        renpy.save_persistent()
        link.later(lambda: renpy.full_restart(transition=None))

    def begin_again():
        """As if the game had never been played. Settings and saves stay."""
        def start():
            for name in ("autoload", "ghost_menu", "seen_eyes", "seen_ghost_menu", "seen_sticker", "seen_colors_poem", "deleted_saves", "monika_back", "monika_kill", "tried_skip", "clearall", "first_load", "first_poem", "menu_bg_m", "special_poems"):
                setattr(persistent, name, None)
            persistent.playthrough = persistent.yuri_kill = persistent.monika_reload = 0
            persistent.clear = [False] * 10
            persistent.monikatopics = []
            store.restore_all_characters()
            clean()
            renpy.save_persistent()
            renpy.full_restart(transition=None, label="splashscreen")
        link.later(start)

    # Story ---------------------------------------------------------------------------------

    def favorite():
        """Who liked the poems most, if somebody did."""
        found = [i for i, _ in FRIENDS if i != "monika" and getattr(store, i[0] + "_appeal", 0)]
        return builtins.max(found, key=lambda i: getattr(store, i[0] + "_appeal")) if found and link.running() else None

    def reached():
        seen = engine().game.persistent._seen_ever
        return builtins.max([persistent.playthrough or 0] + [act for act, label in PROOF if label in seen])

    def favorite_row(label, about, now, action):
        return row(label, about, buttons=[button(NAMES[i], (action, i), on=i == now) for i in ("sayori", "natsuki", "yuri")])

    def view_story():
        act = act_now() if link.running() else None
        rows = [row("You are in", value=", ".join([ACTS[act]] + [i[1] for i in STARTS if i[0] == act and i[4] == store.chapter and act in (0, 2)][:1]))] if act is not None else []
        if link.running() and in_weekend():
            rows.append(row("A long weekend", "The game makes you click until it is over", "%d of 1440" % persistent.yuri_kill, buttons=(button("Go to its end", ("e:weekend",)),)))
        if persistent.autoload:
            rows.append(row("The game always opens in this scene", "It has no main menu now", buttons=(button("Leave it", ("e:out",), ask="Go to the main menu, and let the game open there from now on?"),)))
        rows.append(row("Your name", "The girls call you this", persistent.playername or "-", entry=(("e:name",), persistent.playername or "", "text")))
        rows.append(favorite_row("Who liked your poems", "For the days below. Later scenes depend on it.", T["favorite"] or favorite() or "sayori", "e:favorite"))
        far, last = reached(), None
        for number, start in builtins.enumerate(STARTS):
            if start[0] > far and not T["all"]:
                rows.append(row("The rest is hidden", "So that the story is not given away", buttons=(button("Show all", ("e:all",), ask="Show the days of all acts? They give away how the story goes."),)))
                break
            if start[0] != last:
                last = start[0]
                rows.append(row(ACTS[last], kind="head"))
            rows.append(row(start[1], start[2], buttons=(button("Go", ("e:go", number), ask="Go to this day? You leave the scene you are in, so save first if you want to come back." if link.running() else None),)))
        rows.append(row("Start all over", "As if the game had never been played. Your saves and settings stay.", buttons=(button("Start over", ("e:again",), ask="Forget how far the story got, and start from the very beginning?"),)))
        return rows

    def set_name(text):
        text = text.strip()[:12]
        if not text:
            raise Exception("Type a name.")
        persistent.playername = store.player = text
        renpy.save_persistent()
        note("You are %s now" % text)

    def later_favorite(who):
        T["favorite"] = who
        note("%s, for the next day you go to" % NAMES[who])

    def show_all():
        T["all"] = True

    def end_weekend():
        persistent.yuri_kill = 1439
        link.later(lambda: renpy.end_interaction(True))

    # Poems ---------------------------------------------------------------------------------

    SPECIAL = builtins.range(1, 12)

    def wish():
        """Who the poems are written for, if somebody was picked."""
        return next((i for i in ("sayori", "natsuki", "yuri") if rule("for " + i)), None)

    def set_wish(who):
        for name in ("sayori", "natsuki", "yuri"):
            set_rule("for " + name, name == who)
        note("%s will like every poem you write best" % NAMES[who] if who else "The words you pick decide")

    def points(word):
        return (word.sPoint, word.nPoint, word.yPoint) if persistent.playthrough == 0 else (0, word.nPoint, word.yPoint)

    def better(word):
        """The word somebody picked, with the points that the rules want."""
        found, who = many(points(word)), wish()
        if persistent.playthrough == 3 or not (who or rule("everyone")):
            return word
        if rule("everyone"):
            found = [3, 3, 3]
        if who:
            at = ("sayori", "natsuki", "yuri").index(who)
            found = [4 if i == at else min(value, 3 if rule("everyone") else 2) for i, value in builtins.enumerate(found)]
        return store.PoemWord(word.word, *found, glitch=word.glitch and not rule("gentle"))

    def pick(words):
        """The word that the one it is for likes best."""
        words = [i for i in words if not i.glitch] or words
        who = wish()
        return builtins.max(words, key=lambda i: points(i)[("sayori", "natsuki", "yuri").index(who)]) if who else renpy.random.choice(words)

    COLORS = ("#2f7ed8", "#e0408a", "#7a3fc4")

    def word_button(label, *args, **kwargs):
        """The game makes a button for each word of the poem."""
        if kwargs.get("text_style") == "poemgame_text":
            word = kwargs["clicked"].args[0]
            T["words"] += (word,)
            found = points(word)
            if rule("colors") and persistent.playthrough in (0, 2) and builtins.max(found):
                kwargs["text_color"] = COLORS[found.index(builtins.max(found))]
        return OLD["textbutton"](label, *args, **kwargs)

    def word_wait(*args, **kwargs):
        """Then it waits for one of them to be clicked."""
        words, T["words"] = T["words"], ()
        if not words:
            return OLD["interact"](*args, **kwargs)
        if rule("write"):
            store.ui.timer(0.2, action=store.ui.returns(pick(words)))
        return better(OLD["interact"](*args, **kwargs))

    def poems_of(who):
        """The poems that somebody in the club wrote, by the name the game gives them."""
        now = link.stores()["store"]
        return sorted((k, now[k]) for k in many(now) if k.startswith("poem_") and getattr(now[k], "author", None) == who and getattr(now[k], "text", None))

    def view_poems():
        who = wish()
        rows = [
            row("Your own poems", kind="head"),
            row("Written for", "She likes it best, whichever words you pick", buttons=[button("Nobody", ("e:wish", None), on=not who)] + [button(NAMES[i], ("e:wish", i), on=i == who) for i in ("sayori", "natsuki", "yuri")]),
            rule_row(("everyone", "Everyone likes it", "Nobody is disappointed when you share it")),
            rule_row(("colors", "Show who likes a word", "Blue is Sayori, pink is Natsuki, purple is Yuri. In act 2 there is no blue.")),
            rule_row(("write", "Write it for me", "All 20 words are picked while you watch, for the one it is written for")),
            row("Read theirs", "A click closes the poem again", kind="head"),
            row(buttons=[button(label, ("e:author", name), on=name == T["author"]) for name, label in FRIENDS]),
        ]
        for name, poem in poems_of(T["author"]):
            rows.append(row(poem.title.strip() or "Without a title", buttons=(button("Read", ("e:read", name)),)))
        rows.append(row("The strange ones", "The game picks 3 of these 11 when you first play it, and shows them in act 2. Some are dark.", kind="head"))
        have = persistent.special_poems or ()
        for number in SPECIAL:
            rows.append(row("Poem %d" % number, buttons=(button("Read", ("e:special", number)), button("In act 2" if number in have else "Not in act 2", ("e:pick", number), on=number in have))))
        return rows

    def aside(label, *args, **kwargs):
        """Plays a part of the game on its own, and comes back to where you were."""
        if len(engine().game.contexts) > 1:
            raise Exception("Close the game's own menu first.")

        def play():
            menu, auto = store.quick_menu, store._window_auto
            try:
                renpy.call_in_new_context(label, *args, **kwargs)
            finally:
                store.quick_menu, store._window_auto = menu, auto
        link.later(play)

    def read(name):
        aside("showpoem", new(poems_of(T["author"]))[name], music=False)

    def set_author(who):
        T["author"] = who

    def pick_special(number):
        """There are always three, so the one picked first makes room."""
        have = [i for i in persistent.special_poems or () if i in SPECIAL]
        if number in have:
            raise Exception("There are always 3. Pick another one, and the first of them makes room.")
        persistent.special_poems = (have + [i for i in SPECIAL if i not in have and i != number])[:3][1:] + [number]
        note("Poem %s will be in act 2" % ", ".join("%d" % i for i in persistent.special_poems))

    # Friends -------------------------------------------------------------------------------

    def chr_file(who):
        return os.path.join(config.basedir, "characters", who + ".chr")

    def view_friends():
        rows = [row("Your poems", kind="head"), favorite_row("Who likes them most so far", "The next scenes with somebody follow this", favorite(), "e:likes"),
            row("What you said", kind="head"),
            favorite_row("Whose side you took on day 2", "It counts for your second poem", store.ch1_choice, "e:side"),
            row("Who you spend Sunday with", buttons=[button(NAMES[i], ("e:sunday", i), on=store.ch4_scene == i) for i in ("natsuki", "yuri")]),
            link.value_row("You told Sayori that you love her", ("store", "sayori_confess"), sub="Asked at the end of Sunday, and later scenes come back to it"),
            row("Names", "As they stand next to what they say", kind="head")]
        for who, label in FRIENDS:
            rows.append(link.value_row(label, ("store", who[0] + "_name")))
        rows.append(row("Their files", "Each girl has a file in the folder characters. The story notices when one is missing, and tells that in its own way. A new start puts the right ones back.", kind="head"))
        for who, label in FRIENDS:
            there = os.path.exists(chr_file(who))
            rows.append(row(who + ".chr", value="There" if there else "Missing", buttons=(
                button("Delete", ("e:delete", who), ask="Delete %s.chr? The story reacts to that, and some of it is dark. You can put the file back here." % who) if there else button("Put back", ("e:restore", who)),)))
        return rows

    def set_likes(who):
        act = act_now()
        if act not in (0, 2):
            raise Exception("This only counts in act 1 and act 2.")
        if not store.chapter:
            raise Exception("You have not written a poem yet.")
        if act == 2 and who == "sayori":
            raise Exception("She is not in this act.")
        names = [i[0] + j for i, _ in FRIENDS for j in ("_appeal", "_poemappeal")] + ["poemwinner"]
        before = [(i, getattr(store, i)) for i in names]
        set_favorite(who, min(store.chapter, 3))
        link.remember(lambda: [setattr(store, *i) for i in before], "Your poems are liked as before")
        note("%s likes your poems most" % NAMES[who])

    def set_story(name, value):
        before = getattr(store, name)
        setattr(store, name, value)
        if name == "ch4_scene":
            store.ch4_name = NAMES[value]
        link.remember(lambda: set_story(name, before), "%s again" % NAMES.get(before, before))
        note("%s it is" % NAMES[value])

    def restore(who):
        with builtins.open(chr_file(who), "wb") as out:
            out.write(renpy.file(who + ".chr").read())
        note("%s.chr is back" % who)

    def delete(who):
        os.remove(chr_file(who))
        note("%s.chr is gone" % who)

    # Saves ---------------------------------------------------------------------------------

    def view_saves():
        return [
            rule_row(KEEP),
            row("Saves in the game", value="%d" % len(renpy.list_saved_games(fast=True))),
            row("How it opens a save of another act", "The game remembers one act for all saves, and calls it cheating when a save does not fit. So this puts back that act and its character files first.", kind="dim"),
            row("Tools has a time machine that saves every few minutes. The app can also back up all saves.", kind="dim"),
        ]

    def keep_saves(*args, **kwargs):
        if not rule("keep"):
            return OLD["delete_all_saves"](*args, **kwargs)

    def save_button(name, page=None, **kwargs):
        """What a click on a save does. The game puts some excuses in the way."""
        return store.FileAction(name) if rule("keep") else OLD["FileActionMod"](name, page, **kwargs)

    def loaded():
        """Runs before the game compares the save with how far the story got at last."""
        if not rule("keep"):
            return
        act = act_now()
        if act is None:
            return
        if not in_weekend():
            persistent.autoload, persistent.yuri_kill = None, 0
        if act != persistent.playthrough:
            persistent.playthrough = act
            persistent.monika_kill = False
            clean()
            note("This save is from %s" % ACTS[act][:1].lower() + ACTS[act][1:])
        store.anticheat = persistent.anticheat
        store.restore_relevant_characters()
        renpy.save_persistent()

    # Rules ---------------------------------------------------------------------------------

    def view_rules():
        return [row("Rules count in every save, until you turn them off.", kind="dim")] + [rule_row(i) for i in (KEEP,) + RULES]

    def no_dismiss(event, interact=True, **kwargs):
        """In act 3 the game watches for skipping and for the file of Monika."""
        if rule("skip") and config.skipping and os.path.exists(chr_file("monika")):
            return
        return OLD["slow_nodismiss"](event, interact=interact, **kwargs)

    def left_out(text):
        renpy.scene()
        renpy.show("black")
        renpy.music.stop(fadeout=1.0)
        renpy.say(None, text)

    def lose(who):
        """The game deletes a character's file at the start of the hard scene of act 1."""
        OLD["delete_character"](who)
        node = engine().game.script.namemap.get(engine().game.context().current)
        if who == "sayori" and rule("soft") and node and file_of(node) == "script-ch5":
            left_out("(A very hard scene was left out here. Sayori dies, and it is nobody's fault. The story goes on without her.)")
            renpy.jump(find("script-ch5", "Return").name)

    def reaches(name, abnormal):
        """Ren'Py calls this at every label."""
        if OLD["label_callback"]:
            OLD["label_callback"](name, abnormal)
        if name == "autoload":
            # The game opens without a main menu, which the connector waits for.
            link.begin()
        if rule("private"):
            store.currentuser, store.process_list = "", []
        if rule("soft") and name in ("yuri_kill", "yuri_kill_1", "yuri_kill_2", "yuri_kill_3"):
            clean()
            # Where the game opens when it is closed in between.
            persistent.autoload, persistent.yuri_kill = "yuri_kill_3", 1440
            renpy.save_persistent()
            store.quick_menu = True
            left_out("(A very hard scene was left out here. Yuri dies. The next thing you see is the morning of the festival, and Natsuki has just run away.)")
            renpy.show("bg club_day")
            renpy.jump(find("script-ch23", "Say", "Natsuki runs away.").next.name)

    # Stage and effects ---------------------------------------------------------------------

    DOT = "gui/menu_particle.png"

    def effect(name):
        """Made of Ren'Py's own parts only, because what is on the screen goes into saves."""
        def fall(size, tint, count, xspeed, yspeed):
            return store.SnowBlossom(im.MatrixColor(im.Scale(DOT, *size), im.matrix.tint(*tint)), count=count, xspeed=xspeed, yspeed=yspeed, fast=True)

        return new(
            petals=lambda: fall((34, 20), (1.0, 0.55, 0.74), 50, (-60, 40), (50, 120)),
            snow=lambda: fall((18, 18), (1.0, 1.0, 1.0), 90, (-30, 30), (40, 110)),
            rain=lambda: fall((9, 110), (0.72, 0.84, 1.0), 220, (-70, -40), (1000, 1400)),
            lights=lambda: fall((22, 22), (1.0, 0.93, 0.4), 40, (-25, 25), (-40, -12)),
            night=lambda: store.Solid("#0a144680"), sunset=lambda: store.Solid("#ff7a2a40"),
            film=lambda: store.Transform("noise", alpha=0.14), edges=lambda: store.Transform("vignette"),
        )[name]()

    def tag(name):
        return "renpytools_" + name

    def put_effects():
        """Shows what is on and hides the rest. A new scene in the game takes them away too."""
        changed = False
        for name, _ in EFFECTS:
            on = name in T["effects"]
            if on != builtins.bool(renpy.showing(tag(name))):
                if on:
                    renpy.show(tag(name), what=effect(name), zorder=500)
                else:
                    renpy.hide(tag(name))
                changed = True
        return changed

    def flip_effect(name):
        now = T["effects"]
        T["effects"] = one(i for i in now if i != name) if name in now else now + (name,)
        put_effects()

    def moment(name):
        def play():
            if name in ("tear", "invert"):
                T["until"] = link.time.time() + 0.7
                renpy.show_screen(*(("tear", 8, 1, 10) if name == "tear" else ("invert", 0.4, 0.1)))
            else:
                renpy.transition(store.vpunch if name == "shake" else store.Fade(0.1, 0.1, 0.6, color="#fff"))
            renpy.restart_interaction()
        link.later(play, close=False)

    def poses(who):
        """The usual ones: a number for how she stands and a letter for her face."""
        found = builtins.set(i[1] for i in engine().display.image.images if len(i) == 2 and i[0] == who and re.match(r"\d[a-z]$", i[1]))
        return sorted(found)

    def view_stage():
        rows = [row("Effects", "They stay on in the game, until you turn them off or close it", kind="head"),
            row(buttons=[button(label, ("e:effect", name), on=name in T["effects"]) for name, label in EFFECTS]),
            row("For a moment", buttons=[button(label, ("e:moment", name)) for name, label in MOMENTS]),
            row("Your own scene", "A stage of its own. The story waits, and goes on where it was.", kind="head"),
            row("The stage", buttons=(button("Leave it", ("e:stage", False), on=True) if T["stage"] else button("Open it", ("e:stage", True)),))]
        rows.append(row("Where", buttons=[button(label, ("e:place", name), on=name == T["place"]) for name, label in PLACES]))
        for who, label in FRIENDS:
            pose = T["cast"].get(who)
            rows.append(row(label, value=pose or "", buttons=(button("There" if pose else "Not there", ("e:enter", who), on=pose),) + ((
                button("Stand", ("e:pose", who, "stand")), button("<", ("e:pose", who, -1)), button(">", ("e:pose", who, 1)), button("Any", ("e:pose", who, 0))) if pose else ())))
        rows.append(row("Who talks", buttons=[button(label, ("e:speaker", name), on=name == T["speaker"]) for name, label in FRIENDS + (("mc", "You"), ("narrator", "Nobody"))]))
        rows.append(row("What she says" if T["speaker"] in NAMES else "What is said", "Tap to type it", T["line"][1][:60] or "-", entry=(("e:line",), T["line"][1], "text")))
        return rows + music_rows()

    def draw():
        renpy.scene()
        renpy.show("bg " + T["place"])
        cast = [i for i, _ in FRIENDS if T["cast"].get(i)]
        for n, who in builtins.enumerate(cast):
            renpy.show("%s %s" % (who, T["cast"][who]), at_list=[getattr(store, "t%d%d" % (len(cast), n + 1))], zorder=2)
        put_effects()

    def perform():
        """Runs in a context of its own. Ren'Py throws it away in the end, so the story does not notice."""
        music, quick, auto = renpy.music.get_playing(), store.quick_menu, store._window_auto
        T["stage"], store.quick_menu = True, False
        try:
            while T["stage"]:
                draw()
                who, text = T["line"]
                if text:
                    # These signs mean something to Ren'Py.
                    renpy.say(getattr(store, who[0] if who in NAMES else who), text.replace("{", "{{").replace("[", "[[").replace("%", "%%"))
                else:
                    store.pause()
        finally:
            T["stage"], store.quick_menu, store._window_auto = None, quick, auto
            if renpy.music.get_playing() != music:
                if music:
                    renpy.music.play(music, fadeout=0.5)
                else:
                    renpy.music.stop(fadeout=0.5)

    def redraw():
        if T["stage"]:
            draw()

    def set_stage(on):
        if on:
            if len(engine().game.contexts) > 1:
                raise Exception("Close the game's own menu first.")
            if not T["cast"]:
                T["cast"]["sayori"] = "1a"
            link.later(lambda: renpy.invoke_in_new_context(perform), close=False)
        else:
            T["stage"] = None
            link.later(lambda: renpy.end_interaction(True), close=False)

    def set_place(name):
        T["place"] = name
        redraw()

    def enter(who):
        if T["cast"].get(who):
            del T["cast"][who]
        else:
            T["cast"][who] = poses(who)[0]
        redraw()

    def pose(who, by):
        now, found = T["cast"][who], poses(who)
        if by == "stand":
            # The next way to stand, with the same face if there is one.
            ways = sorted(builtins.set(i[0] for i in found))
            way = ways[(ways.index(now[0]) + 1) % len(ways)]
            T["cast"][who] = way + now[1] if way + now[1] in found else next(i for i in found if i[0] == way)
        else:
            T["cast"][who] = found[(found.index(now) + by) % len(found)] if by else renpy.random.choice(found)
        redraw()

    def set_speaker(who):
        T["speaker"] = who
        set_line(T["line"][1])

    def set_line(text):
        T["line"] = (T["speaker"], text.strip()[:300])
        if T["stage"]:
            link.later(lambda: renpy.end_interaction(True), close=False)

    # More ----------------------------------------------------------------------------------

    def music_rows():
        now = renpy.music.get_playing()
        return [row("Music", kind="head"), row(buttons=[button(label, ("e:music", name), on=now is not None and getattr(store.audio, name) == now) for name, label in MUSIC] + [button("Silence", ("e:music", None), on=not now)])]

    def play_music(name):
        if name:
            renpy.music.play(getattr(store.audio, name), fadeout=0.5, fadein=0.5)
        else:
            renpy.music.stop(fadeout=0.5)

    def topics():
        """(number, how it starts) for what Monika talks about in act 3."""
        if T["topic"] is None:
            found, script = many(), engine().game.script
            for number in builtins.range(1, 57):
                node = script.namemap.get("ch30_%d" % number)
                while node is not None and type(node).__name__ not in ("Say", "Return"):
                    node = node.next
                if node is not None and type(node).__name__ == "Say":
                    found.append((number, re.sub(r"\{[^}]*\}", "", node.what)))
            T["topic"] = one(found)
        return T["topic"]

    def view_more():
        rows = music_rows()
        seen = many(persistent.clear or [False] * 10)
        rows.append(row("Pictures", "With all ten, act 4 ends in the best way", "%d of 10" % seen.count(True), kind="head"))
        rows.append(row(buttons=[button(label, ("e:picture", n), on=seen[n]) for n, label in builtins.enumerate(PICTURES)]))
        rows.append(row("All of them", buttons=(button("Seen", ("e:pictures", True), on=builtins.all(seen)), button("Not seen", ("e:pictures", False), on=not builtins.any(seen)))))
        if reached() < 3 and not T["all"]:
            return rows
        there = link.running() and act_now() == 3
        rows.append(row("What Monika talks about", "Pick what she says next" if there else "Only in act 3. On the page Story, go to Just talking.", kind="head"))
        for number, text in topics():
            rows.append(row(text.replace("[player]", persistent.playername or "You").replace("[[", "["), buttons=(button("Listen", ("e:topic", number), off=not there),)))
        return rows

    def set_picture(number):
        seen = many(persistent.clear or [False] * 10)
        seen[number] = not seen[number]
        persistent.clear = [i for i in seen]
        after_pictures()

    def set_pictures(on):
        persistent.clear = [on] * 10
        after_pictures()

    def after_pictures():
        # The game only ever turns this on.
        persistent.clearall = True if builtins.all(persistent.clear) else None
        renpy.save_persistent()

    def set_topic(number):
        if act_now() != 3:
            raise Exception("She is only there in act 3.")
        if len(engine().game.contexts) > 1:
            raise Exception("Close the game's own menu first.")

        def talk():
            persistent.current_monikatopic = number
            store._window_auto = True
            # The game's own line that plays the topic it has just picked.
            leave(next(i for i in T["lines"]["script-ch30"] if type(i).__name__ == "Call" and i.linenumber > loop.linenumber).name)
        loop = find("script-ch30", "Label", "ch30_waitloop")
        link.later(talk)

    # All together --------------------------------------------------------------------------

    def hold():
        """Returns True when something had to be put right."""
        changed = False
        if rule("skip") and not (config.allow_skipping and store.allow_skipping):
            config.allow_skipping = store.allow_skipping = True
        if rule("pauses"):
            store._dismiss_pause = True
        if rule("menu") and not store.quick_menu and not T["stage"]:
            store.quick_menu = changed = True
        if rule("gentle"):
            persistent.seen_eyes = persistent.seen_ghost_menu = store.seen_eyes_this_chapter = True
        if T["until"] and link.time.time() > T["until"]:
            T["until"] = 0
            renpy.hide_screen("tear")
            changed = True
        return put_effects() or changed

    VIEWS = new(story=view_story, poems=view_poems, friends=view_friends, saves=view_saves, rules=view_rules, stage=view_stage, more=view_more)
    ACTIONS = new(
        go=go, out=let_out, again=begin_again, name=set_name, favorite=later_favorite, all=show_all, weekend=end_weekend,
        rule=flip, wish=set_wish, author=set_author, read=read, special=lambda number: aside("poem_special_%d" % number), pick=pick_special,
        likes=set_likes, side=lambda who: set_story("ch1_choice", who), sunday=lambda who: set_story("ch4_scene", who), restore=restore, delete=delete,
        effect=flip_effect, moment=moment, stage=set_stage, place=set_place, enter=enter, pose=pose, speaker=set_speaker, line=set_line,
        music=play_music, picture=set_picture, pictures=set_pictures, topic=set_topic,
    )

    # What the game or Ren'Py does itself, before this steps in.
    MONIKA = (store.m.display_args.get("callback"), store.m.what_args.get("slow_abortable"))
    OLD = new(textbutton=store.ui.textbutton, interact=store.ui.interact, label_callback=config.label_callback)
    for name in ("delete_all_saves", "delete_character", "FileActionMod", "slow_nodismiss"):
        OLD[name] = getattr(store, name)
    store.ui.textbutton, store.ui.interact, config.label_callback = word_button, word_wait, reaches
    store.delete_all_saves, store.delete_character, store.FileActionMod, store.slow_nodismiss = keep_saves, lose, save_button, no_dismiss
    config.after_load_callbacks.append(loaded)

    link.register("Doki Doki Literature Club!", 1, TABS, lambda tab: VIEWS[tab](), ACTIONS, idle=view_story, hold=hold)
