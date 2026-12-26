//=============================================================================
// Renpy Tools connector for games made with RPG Maker MV and MZ
//=============================================================================
/*:
 * @target MV MZ
 * @plugindesc Lets the Renpy Tools app on the same computer read and change values while the game runs.
 * @author shamsosman1
 * @url https://github.com/shamsosman1/Renpy-Tools
 * @help It sends nothing anywhere else. The app puts this file and its line in plugins.js here, and takes both out again.
 */
// It speaks like zz_renpytools_link.rpy (Ren'Py) and unity/Connector.cs. Old games run on an old browser, so this is plain ES5.

(function() {
    "use strict";
    if (typeof require !== "function" || typeof process !== "object") return;  // in a browser or on a phone
    var VERSION = 1, MOST = 64 << 20;
    var net = require("net"), path = require("path");
    var base = path.dirname(process.mainModule.filename);

    function log(what) { console.log("renpytools: " + (what && what.stack || what)); }
    function list(from) { return Array.isArray(from) ? from : []; }
    function text(from) { return typeof from === "string" ? from : ""; }
    function simple(value) { return typeof value === "number" || typeof value === "string" || typeof value === "boolean"; }
    /** A name such as $gameParty or SceneManager. Some of them are not in "window". */
    function named(name) {
        if (!/^[$\w]+$/.test(name)) throw new Error("not there: " + name);
        return new Function("return typeof " + name + " === 'undefined' ? null : " + name)();
    }
    function game() { return named("$gameParty") !== null && named("$dataSystem") !== null; }
    function there(thing) {
        if (thing === null || thing === undefined) throw new Error("This is not there right now. Load a save first.");
        return thing;
    }

    // Values -------------------------------------------------------------------------------------------
    //
    // A path is a list: a name of the engine and the keys that lead on from there, such as ["$gameParty", "_gold"]. "name()"
    // calls something on the way, and ["()", name, what to pass...] does so with values. A path in a path is its value.
    // These have a short way, because the engine wants to know when they change:
    // ["gold"], ["variable", 5], ["switch", 5], ["item", 5], ["weapon", 5], ["armor", 5] and ["actor", 1, "level"].

    var THINGS = { item: "$dataItems", weapon: "$dataWeapons", armor: "$dataArmors" };
    var PARAMS = ["mhp", "mmp", "atk", "def", "mat", "mdf", "agi", "luk"];

    var ROOTS = {
        gold: { get: function() { return $gameParty.gold(); }, set: function(p, v) { $gameParty.gainGold(v - $gameParty.gold()); } },
        variable: { get: function(p) { return $gameVariables.value(p[1]); }, set: function(p, v) { $gameVariables.setValue(p[1], v); } },
        "switch": { get: function(p) { return !!$gameSwitches.value(p[1]); }, set: function(p, v) { $gameSwitches.setValue(p[1], !!v); } },
        actor: {
            get: function(p) {
                var one = there($gameActors.actor(p[1])), at = PARAMS.indexOf(p[2]);
                return at >= 0 ? one.param(at) : p[2] === "exp" ? one.currentExp() : there(one["_" + p[2]]);
            },
            set: function(p, v) {
                var one = there($gameActors.actor(p[1])), at = PARAMS.indexOf(p[2]);
                if (at >= 0) one.addParam(at, v - one.param(at));
                else if (p[2] === "level") one.changeLevel(v, false);
                else if (p[2] === "exp") one.changeExp(v, false);
                else one["set" + p[2].charAt(0).toUpperCase() + p[2].slice(1)](v);
            }
        }
    };
    Object.keys(THINGS).forEach(function(kind) {
        ROOTS[kind] = {
            get: function(p) { return $gameParty.numItems(there(named(THINGS[kind])[p[1]])); },
            // Straight into the bag, because gainItem stops at the most that the game allows to buy.
            set: function(p, v) {
                var thing = there(named(THINGS[kind])[p[1]]), bag = $gameParty.itemContainer(thing);
                if (v > 0) bag[p[1]] = v;
                else delete bag[p[1]];
            }
        };
    });

    function part(one) { return Array.isArray(one) ? get(one) : one; }
    function step(owner, key) {
        there(owner);
        if (Array.isArray(key)) {
            if (key[0] !== "()") return owner[part(key)];
            return there(owner[key[1]]).apply(owner, key.slice(2).map(part));
        }
        if (typeof key === "string" && key.slice(-2) === "()") return there(owner[key.slice(0, -2)]).call(owner);
        return owner[key];
    }
    function get(p) {
        if (p[0] === "sum") return Number(part(p[1])) + Number(part(p[2]));
        if (p[0] === "new") { var made = named(p[1]); return new (Function.prototype.bind.apply(made, [null].concat(list(p[2]).map(part))))(); }
        if (ROOTS.hasOwnProperty(p[0])) return ROOTS[p[0]].get(p.map(part));
        var now = typeof p[0] === "string" ? named(p[0]) : p[0];
        for (var i = 1; i < p.length; i++) now = step(now, p[i]);
        return now;
    }
    function set(p, value) {
        if (ROOTS.hasOwnProperty(p[0])) ROOTS[p[0]].set(p.map(part), value);
        else there(get(p.slice(0, -1)))[part(p[p.length - 1])] = value;
        touched = true;
    }
    function call(p, args) {
        var owner = there(get(p.slice(0, -1))), what = there(owner[p[p.length - 1]]);
        touched = true;
        return what.apply(owner, list(args).map(part));
    }
    /** What stands at a path, or null when it is not there. */
    function read(p, other) {
        try {
            var now = get(p);
            if (simple(now) && now === now) return now;
        } catch (e) { /* before a game was loaded, or in another part of it */ }
        return other === undefined ? null : other;
    }
    /** A typed value as the same kind as the one before. */
    function like(old, value) {
        if (typeof old === "number") {
            var n = typeof value === "number" ? value : text(value).trim() === "" ? NaN : Number(value);
            if (!isFinite(n)) throw new Error("Type a number.");
            return n;
        }
        return typeof old === "boolean" ? value === true || value === "true" : String(value);
    }
    function shown(value) {
        if (typeof value === "boolean") return value ? "On" : "Off";
        if (typeof value === "number") return String(Math.round(value * 1000) / 1000);
        value = String(value === null || value === undefined ? "-" : value).replace(/\s+/g, " ");
        return value.length > 60 ? value.slice(0, 60) + "..." : value;
    }

    /** What the engine and the maker of the game call it. */
    function nameOf(p) {
        var names = p[0] === "variable" ? $dataSystem.variables : p[0] === "switch" ? $dataSystem.switches : null;
        if (names) return names[p[1]] || (p[0] === "switch" ? "Switch " : "Variable ") + p[1];
        if (THINGS[p[0]]) return named(THINGS[p[0]])[p[1]].name;
        if (p[0] === "actor") return $gameActors.actor(p[1]).name() + ": " + (LABELS[p[2]] || p[2]);
        return p[0] === "gold" ? $dataSystem.currencyUnit || "Money" : String(p[p.length - 1]);
    }
    var LABELS = { level: "Level", hp: "HP", mp: "MP", tp: "TP", exp: "Experience", mhp: "Most HP", mmp: "Most MP", atk: "Attack", def: "Defense", mat: "Magic attack", mdf: "Magic defense", agi: "Agility", luk: "Luck" };
    function where(p) { return p.length === 2 && ROOTS[p[0]] ? p[0].charAt(0).toUpperCase() + p[0].slice(1) + " " + p[1] : p.join("."); }

    // What the panel can do ----------------------------------------------------------------------------

    var tab = "", note = "", query = "", filter = "", most = 100, touched = false, undo = [], locks = {}, found = [];
    var editors = [], values = [], presets = [], running = {}, mine = null, dirty = false;
    var rules = { speed: 1 }, place = null;

    function remember(back, said) {
        undo.push([back, said]);
        if (undo.length > 50) undo.shift();
    }
    function bring(p, value, how) {
        var key = JSON.stringify(p);
        // First, because the lock also watches what is written, see held.
        if (locks[key]) locks[key].value = value;
        if (how["with"]) call(how["with"][0], how["with"].slice(1).map(function(i) { return i === "$" ? value : i; }));
        else set(p, value);
        list(how.also).forEach(function(i) { set(i, value); });
    }
    function change(p, value, how) {
        var old = read(p, how.empty), label = how.label || nameOf(p);
        if (old === null) throw new Error("This is not there right now. Load a save first.");
        value = like(old, value);
        if (typeof value === "number") {
            if (typeof how.low === "number") value = Math.max(value, Math.min(how.low, old));
            if (typeof how.high === "number") value = Math.min(value, Math.max(how.high, old));
        }
        if (value !== old) {
            bring(p, value, how);
            remember(function() { bring(p, old, how); }, label + " is back to " + shown(old));
        }
        note = label + " is now " + shown(read(p, value));
    }

    /** "$0" in a step stands for the thing it is done with. */
    function fill(one, own) {
        if (Array.isArray(one)) return one.map(function(i) { return fill(i, own); });
        if (one && typeof one === "object") {
            var made = {};
            Object.keys(one).forEach(function(key) { made[key] = fill(one[key], own); });
            return made;
        }
        return typeof one === "string" && /^\$\d$/.test(one) && own && Number(one[1]) < own.length ? own[Number(one[1])] : one;
    }
    function yes(what) {
        if (!Array.isArray(what)) return !!what;
        if (what[0] === "not") return !yes(what[1]);
        if (what[0] === "all") return what.slice(1).every(yes);
        if (what[0] === "any") return what.slice(1).some(yes);
        if (what[0] === "is") {
            var a = part(what[1]), b = part(what[3]);
            return what[2] === "<" ? a < b : what[2] === ">" ? a > b : what[2] === "!" ? a !== b : a === b;
        }
        try {
            var now = get(what);
            return typeof now === "number" ? now > 0 : !!now;
        } catch (e) {
            return false;
        }
    }
    function things(p) {
        var all = there(get(p));
        return Array.isArray(all) ? all : Object.keys(all).map(function(key) { return all[key]; });
    }
    function steps(all, own, old) {
        all.forEach(function(one) {
            var now = fill(one, own);
            if (now[0] === "if" || now[0] === "unless") steps(list(yes(now[1]) === (now[0] === "if") ? now[2] : now[3]), own, old);
            // The inner steps are filled for each thing, so they are taken as they were.
            else if (now[0] === "each") things(now[1]).forEach(function(thing) { if (thing !== null && thing !== undefined) steps(one[2], list(own).concat([thing]), old); });
            else if (now[0] === "set") {
                var to = part(now[2]), was = read(now[1]);
                if (old && !old.hasOwnProperty(JSON.stringify(now[1])) && was !== null) old[JSON.stringify(now[1])] = was;
                if (was !== to) set(now[1], to);
            } else call(now[0], now.slice(1));
        });
    }
    function perform(item, all, old) {
        if (item.each) things(item.each).forEach(function(thing) { if (thing) steps(all, [thing], old); });
        else steps(all, null, old);
    }

    function usePreset(preset) {
        var old = [];
        list(preset.set).forEach(function(pair) {
            var now = read(pair[0]);
            if (now === null) return;
            old.push([pair[0], now]);
            set(pair[0], like(now, pair[1]));
        });
        if (!old.length) throw new Error("None of these values are there right now.");
        remember(function() { old.forEach(function(one) { set(one[0], one[1]); }); }, preset.name + " is undone");
        note = preset.name + ": set " + old.length + " of " + preset.set.length + " values";
    }

    /** Buttons of the pages that every game has. */
    var OWN = {
        heal: function() { $gameParty.members().forEach(function(one) { one.recoverAll(); }); note = "Everybody is well again"; },
        win: function() {
            if (!$gameParty.inBattle()) throw new Error("There is no battle right now.");
            $gameTroop.aliveMembers().forEach(function(one) { one.setHp(0); one.refresh(); });
            BattleManager.checkBattleEnd();
            note = "The battle is won";
        },
        save: function() {
            if (!(SceneManager._scene instanceof Scene_Map)) throw new Error("Only while you walk around. Close the menu or finish the battle first.");
            if (busy()) throw new Error("Somebody is talking right now. Saving in the middle of a scene can break it.");
            SceneManager.push(Scene_Save);
            note = "The game shows its page for saving";
        },
        here: function() {
            place = [there($gameMap).mapId(), $gamePlayer.x, $gamePlayer.y, $gamePlayer.direction()];
            note = "Remembered, until you close the game";
        },
        there: function() {
            if (!place) throw new Error("Remember a place first.");
            if (busy()) throw new Error("Somebody is talking right now. Wait until it is over.");
            $gamePlayer.reserveTransfer(place[0], place[1], place[2], place[3], 0);
            note = "Back at the place you remembered";
        },
        speed: function(n) { rules.speed = n; note = "Speed of the game: " + n; },
        rule: function(name, label) {
            rules[name] = !rules[name];
            // Whoever walked through a wall may stand in one, and still gets out: only the next step is checked.
            if (name === "walls" && !rules.walls && game()) $gamePlayer.setThrough(false);
            note = label + (rules[name] ? ": on, until you turn it off or close the game" : ": off");
        }
    };
    function busy() { return $gameMap && $gameMap.isEventRunning() || $gameMessage && $gameMessage.isBusy(); }

    function act(does) {
        var p = Array.isArray(does[1]) ? does[1] : null, how, key;
        switch (does[0]) {
            case "tab": tab = does[1]; filter = ""; most = 100; break;
            case "find": filter = does[1].trim().toLowerCase(); most = 100; break;
            case "more": most += 120; break;
            case "own": OWN[does[1]].apply(null, does.slice(2)); touched = true; break;
            case "back": back(does[1]); break;
            case "hear": speech.push({ text: does[1], who: does[2], name: "", again: true }); break;
            case "search": search(does[1], null); break;
            case "within": search(does[1], found); break;
            case "set": change(p, does[3], does[2]); break;
            case "add": change(p, read(p, does[3].empty) + Number(does[2]), does[3]); break;
            case "flip": change(p, !read(p, does[2].empty), does[2]); break;
            case "lock":
                key = JSON.stringify(p);
                if (locks[key]) { delete locks[key]; note = does[2] + " is unlocked"; break; }
                if (read(p) === null) throw new Error(does[2] + " is not there right now.");
                locks[key] = { path: p, value: read(p) };
                note = does[2] + " stays at " + shown(read(p)) + " until you unlock it or close the game";
                break;
            case "undo":
                if (!undo.length) break;
                var last = undo.pop();
                last[0]();
                note = last[1];
                break;
            case "pin": values.push({ label: nameOf(p), path: p }); dirty = true; note = "Saved. You find it under My values."; break;
            case "unpin":
                key = JSON.stringify(p);
                values = values.filter(function(i) { return JSON.stringify(i.path) !== key; });
                dirty = true;
                note = "Removed from My values";
                break;
            case "add_preset":
                presets.push({ name: does[1].trim() || "Preset", set: values.filter(function(i) { return read(i.path) !== null; }).map(function(i) { return [i.path, read(i.path)]; }) });
                dirty = true;
                note = "Added: " + presets[presets.length - 1].name;
                break;
            case "drop_preset": presets.splice(does[1], 1); dirty = true; break;
            case "preset": usePreset(does[1]); break;
            case "keep":
                how = does[1];
                if (running[how.label]) { release(how.label); note = how.label + ": off"; }
                else { running[how.label] = { item: how, old: how.undo ? {} : null, next: 0 }; note = how.label + ": on, until you turn it off or close the game"; }
                break;
            case "do":
                how = does[1];
                if (list(how.set).length) usePreset({ name: does[2] + ": " + how.label, set: how.set });
                list(how.call).forEach(function(one) { call(one[0], one.slice(1)); });
                if (list(how["do"]).length) perform(how, how["do"], null);
                if (!list(how.set).length) note = does[2] + ": " + how.label;
                break;
            default: throw new Error("Unknown: " + does[0]);
        }
    }
    function release(label) {
        var old = running[label].old;
        delete running[label];
        if (old) Object.keys(old).forEach(function(key) { try { set(JSON.parse(key), old[key]); } catch (e) { log(e); } });
    }

    // Searching ----------------------------------------------------------------------------------------

    /** Everything of the game with a value: what has a name first, then what plugins keep in the engine's own things. */
    function everything() {
        var all = [["gold"]], end = Date.now() + 1000, seen = [], level = [], i;
        $gameParty.members().forEach(function(one) { ["level", "hp", "mp", "tp"].concat(PARAMS).forEach(function(key) { all.push(["actor", one.actorId(), key]); }); });
        Object.keys(THINGS).forEach(function(kind) { list(named(THINGS[kind])).forEach(function(one) { if (one && one.name) all.push([kind, one.id]); }); });
        for (i = 1; i < $dataSystem.variables.length; i++) all.push(["variable", i]);
        for (i = 1; i < $dataSystem.switches.length; i++) all.push(["switch", i]);
        ["$gameSystem", "$gameParty", "$gamePlayer", "$gameTemp"].forEach(function(name) { level.push([[name], named(name)]); });
        for (var deep = 0; deep < 4 && level.length; deep++) {
            var deeper = [];
            for (i = 0; i < level.length && Date.now() < end; i++) {
                var thing = level[i][1];
                if (!thing || seen.indexOf(thing) >= 0) continue;
                seen.push(thing);
                Object.keys(thing).forEach(function(key) {
                    var inner = thing[key], p = level[i][0].concat([Array.isArray(thing) ? Number(key) : key]);
                    if (simple(inner)) all.push(p);
                    else if (inner && typeof inner === "object" && !(inner instanceof Function)) deeper.push([p, inner]);
                });
            }
            level = deeper;
        }
        return all;
    }
    function search(what, within) {
        query = what = what.trim();
        found = [];
        if (!what || !game()) return;
        var words = what.toLowerCase().split(/\s+/), number = Number(what.replace(/,/g, "")), rows = [];
        (within || everything()).forEach(function(p, i) {
            var now = read(p), score;
            if (now === null) return;
            if (number === number) {
                if (typeof now !== "number") return;
                if (now === number) score = 0;
                else if (Math.round(now) === number || Math.floor(now) === number) score = 1;
                else return;
            } else {
                var name = (nameOf(p) + " " + p.join(".")).toLowerCase();
                if (words.every(function(w) { return name.indexOf(w) >= 0; })) score = nameOf(p).toLowerCase() === words.join(" ") ? 0 : ROOTS[p[0]] ? 1 : 2;
                else if (typeof now === "string" && now.toLowerCase().indexOf(what.toLowerCase()) >= 0) score = 3;
                else return;
            }
            rows.push([score * 100000 + i, p]);
        });
        rows.sort(function(a, b) { return a[0] - b[0]; });
        found = rows.slice(0, 2000).map(function(i) { return i[1]; });
    }

    // What the panel shows -----------------------------------------------------------------------------

    function button(label, does, on, ask) { return { label: label, "do": does, on: !!on, off: false, ask: ask || null }; }
    function row(label, sub, more) {
        var made = { label: label, sub: sub || "", value: "", buttons: [], cells: [], entry: null, kind: "" };
        Object.keys(more || {}).forEach(function(key) { made[key] = more[key]; });
        return made;
    }
    function valueRow(label, p, sub, item, extra) {
        var now = read(p, item.empty), how = { label: label }, locked = !!locks[JSON.stringify(p)], buttons = [];
        if (now === null) return row(label, sub || "Not there right now", { value: "-", buttons: extra || [] });
        ["low", "high", "empty", "with", "also"].forEach(function(key) { if (item[key] !== undefined) how[key] = item[key]; });
        if (typeof now === "boolean") buttons.push(button(shown(now), ["flip", p, how], now));
        else if (typeof now === "number") list(item.add).forEach(function(i) { buttons.push(button((i > 0 ? "+" : "") + shown(i), ["add", p, i, how])); });
        buttons.push(button(locked ? "Locked" : "Lock", ["lock", p, label], locked));
        buttons = buttons.concat(extra || []);
        if (typeof now === "boolean") return row(label, sub, { buttons: buttons });
        return row(label, sub, { value: shown(now), buttons: buttons, entry: [["set", p, how], String(now), typeof now === "string" ? "text" : "number"] });
    }
    function rule(label, name, sub) { return row(label, sub, { buttons: [button(rules[name] ? "On" : "Off", ["own", "rule", name, label], rules[name])] }); }

    /** Rows with a search box on top, some at a time. */
    function many(all) {
        var rows = [row("Find", "Type a part of the name", { entry: [["find"], filter, "text"] })];
        if (filter) all = all.filter(function(i) { return (i.label + " " + (i.about || "")).toLowerCase().indexOf(filter) >= 0; });
        all.slice(0, most).forEach(function(i) { rows.push(i.head ? row(i.label, "", { kind: "head" }) : valueRow(i.label, i.path, i.about, i)); });
        if (all.length > most) rows.push(row(all.length - most + " more", "Or type a part of the name above", { buttons: [button("Show more", ["more"])] }));
        if (!all.length) rows.push(row(filter ? "Nothing found" : "Nothing here right now", "", { kind: "dim" }));
        return rows;
    }

    var PAGES = {
        party: ["Party", function() {
            var rows = [valueRow("Money", ["gold"], $dataSystem.currencyUnit, { low: 0, high: 99999999, add: [100, 1000] })];
            $gameParty.members().forEach(function(one) {
                rows.push(row(one.name() || "You", "", { kind: "head" }));
                ["level", "hp", "mp"].concat(PARAMS).forEach(function(key) { rows.push(valueRow(LABELS[key], ["actor", one.actorId(), key], "", { low: key === "level" ? 1 : 0, high: key === "level" ? 99 : 999999, add: [key === "level" ? 1 : 10] })); });
            });
            rows.splice(1, 0, row("Party", "HP and MP full, and nothing bad left", { buttons: [button("Heal everybody", ["own", "heal"])] }));
            return rows;
        }],
        items: ["Items", function() {
            var all = [];
            Object.keys(THINGS).forEach(function(kind) {
                var some = list(named(THINGS[kind])).filter(function(one) { return one && one.name; });
                if (some.length) all.push({ head: true, label: kind === "item" ? "Items" : kind === "weapon" ? "Weapons" : "Armor" });
                some.forEach(function(one) { all.push({ label: clean(one.name), about: clean(one.description || ""), path: [kind, one.id], low: 0, high: 9999, add: [1, 10] }); });
            });
            return many(filter ? all.filter(function(i) { return !i.head; }) : all);
        }],
        world: ["World", function() {
            return [
                row("Speed of the game", "Also makes scenes and battles faster", { buttons: [1, 2, 3, 5].map(function(n) { return button(n + "x", ["own", "speed", n], rules.speed === n); }) }),
                valueRow("Walking speed", ["$gamePlayer", "_moveSpeed"], "Normal is 4", { low: 1, high: 8, add: [1] }),
                rule("Walk through walls", "walls", "Do not save inside a wall"),
                rule("No surprise battles", "calm", "Battles that belong to the story still come"),
                rule("Show texts at once", "fast", "Without writing them letter by letter"),
                rule("Skip talks", "skip", "Until the next choice"),
                rule("The menu and saving always work", "menu", "Also where the game has turned them off. Do not save in the middle of a scene."),
                row("Save", "", { buttons: [button("Save now", ["own", "save"])] }),
                row("Place", place ? "One is remembered" : "Remember where you are now, and come back later", { buttons: [button("Remember", ["own", "here"]), button("Go back there", ["own", "there"])] }),
                row("Battle", "Most enemies are beaten at once. A few of the story may refuse.", { buttons: [button("Win this battle", ["own", "win"])] }),
                rule("Nobody of you loses HP", "safe", "Nor MP")
            ];
        }],
        values: ["Values", function() {
            return many($dataSystem.variables.map(function(name, i) { return { label: name, about: "Variable " + i, path: ["variable", i], add: [1] }; }).filter(function(i) { return i.label; }));
        }],
        switches: ["Switches", function() {
            return many($dataSystem.switches.map(function(name, i) { return { label: name, about: "Switch " + i, path: ["switch", i] }; }).filter(function(i) { return i.label; }));
        }],
        search: ["Search", function() {
            var rows = [row("Search", "A name such as money, or the number you see in the game", { value: query, entry: [["search"], query, "text"] })];
            if (found.length) rows.push(row(found.length + " found", "Too many? Change the value in the game, then search these for its new number.", { value: "Search these", entry: [["within"], "", "text"] }));
            else if (query) rows.push(row("Nothing found", "The game may use another word for it. Try the number itself.", { kind: "dim" }));
            found.slice(0, 60).forEach(function(p) {
                var key = JSON.stringify(p), have = values.some(function(i) { return JSON.stringify(i.path) === key; });
                rows.push(valueRow(nameOf(p), p, where(p), {}, [button(have ? "Saved" : "Save", [have ? "unpin" : "pin", p], have)]));
            });
            if (found.length > 60) rows.push(row(found.length - 60 + " more. Type more letters to see them.", "", { kind: "dim" }));
            return rows;
        }],
        mine: ["My values", function() {
            if (!values.length) return [row("Nothing saved yet", "Search for a value and tap Save to keep it here.", { kind: "dim" })];
            var rows = values.map(function(i) { return valueRow(i.label, i.path, where(i.path), {}, [button("Remove", ["unpin", i.path])]); });
            rows.push(row("Presets", "A preset is all the values above, as they are now. Tap one later to set them again.", { kind: "head" }));
            presets.forEach(function(one, i) { rows.push(row(one.name, preview(one), { buttons: [button("Use", ["preset", one]), button("Delete", ["drop_preset", i], false, "Delete the preset " + one.name + "?")] })); });
            rows.push(row("New preset", "Give it a name", { value: "Add", entry: [["add_preset"], "", "text"] }));
            return rows;
        }],
        back: ["Back", function() {
            var here = talking() ? past.length - 1 : past.length;
            var rows = [row("Go back", "The game shows the lines again. What they have already changed can stay changed.", { buttons: [button("1 line", ["back", 1]), button("5 lines", ["back", 5])] })];
            for (var i = past.length - 1; i >= 0 && i > past.length - 60; i--) {
                var buttons = [];
                if (i < here && reachable(past[i])) buttons.push(button("Go back here", ["back", here - i]));
                if (hear) buttons.push(button("Hear", ["hear", past[i].text, past[i].who]));
                rows.push(row(past[i].who || past[i].text, past[i].who ? past[i].text : "", { buttons: buttons }));
            }
            if (!past.length) rows.push(row("Nothing has been said yet", "", { kind: "dim" }));
            return rows;
        }]
    };
    function preview(preset) { return list(preset.set).slice(0, 6).map(function(i) { return shown(i[1]); }).join(", "); }

    /** A page of an editor that was made for this game. */
    function imported(editor, page) {
        if (page < 0) return list(editor.presets).map(function(one) { return row(one.name, preview(one), { buttons: [button("Use", ["preset", one])] }); });
        return list(editor.pages[page].values).map(function(item) {
            if (item.keep) return row(item.label, item.about, { buttons: [button(running[item.label] ? "On" : "Off", ["keep", item], running[item.label])] });
            if (item.path) return valueRow(item.label, item.path, item.about, item);
            return row(item.label, item.about, { kind: item.kind || "", value: item.value ? shown(read(item.value)) : "",
                buttons: list(item.buttons).map(function(one) { return button(one.label, ["do", one, item.label], one.on ? yes(one.on) : false, one.ask); }) });
        });
    }

    function panel(does) {
        if (does && does.length) {
            note = "";
            try { act(does); } catch (e) { log(e); note = e.message; }
            settle();
        }
        var names = [], rows;
        editors.forEach(function(editor, n) {
            list(editor.pages).forEach(function(page, m) { names.push(["i:" + n + ":" + m, page.title]); });
            if (list(editor.presets).length) names.push(["i:" + n + ":-1", editor.name + ": presets"]);
        });
        Object.keys(PAGES).forEach(function(key) { names.push([key, PAGES[key][0]]); });
        if (!names.some(function(i) { return i[0] === tab; })) tab = names[0][0];
        try {
            var parts = tab.split(":");
            if (!game()) rows = [row("The game is still loading", "", { kind: "dim" })];
            else rows = parts[0] === "i" ? imported(editors[parts[1]], Number(parts[2])) : PAGES[tab][1]();
        } catch (e) {
            log(e);
            rows = [row("This page does not work in this version of the game", e.message, { kind: "dim" })];
        }
        return { tabs: names.map(function(i) { return [i[0], i[1], i[0] === tab]; }), rows: rows, note: note, undo: undo.length > 0, close: false };
    }

    /** So that the game notices a change by itself. */
    function settle() {
        if (!touched) return;
        touched = false;
        try {
            if ($gameMap) $gameMap.requestRefresh();
            $gameParty.members().forEach(function(one) { one.refresh(); });
        } catch (e) { /* in the menu before a game */ }
    }

    // Talk ---------------------------------------------------------------------------------------------

    var past = [], speech = [], hear = false, last = "", forced = false;

    function talking() { return !!(named("$gameMessage") && $gameMessage.hasText()); }
    function messageWindow() { return SceneManager._scene && SceneManager._scene._messageWindow || null; }

    function scroller() { return SceneManager._scene && SceneManager._scene._scrollTextWindow || null; }

    /** The words without the signs for colors, pictures and pauses. */
    function clean(words) {
        var win = messageWindow();
        try { words = Window_Base.prototype.convertEscapeCharacters.call(win || Object.create(Window_Base.prototype), words); } catch (e) { words = words.replace(/\\/g, "\x1b"); }
        return words.replace(/\x1b[A-Z]*[<\[][^>\]]*[>\]]|\x1b[A-Z]+|\x1b[^A-Za-z\s]/gi, "").replace(/<[^>]*>/g, "").replace(/\s+/g, " ").trim();
    }
    /** In MZ the engine knows who speaks. In MV a plugin does, or the first line says it. */
    function speaker(words) {
        if ($gameMessage.speakerName && $gameMessage.speakerName()) return [clean($gameMessage.speakerName()), words];
        var sign = /^\s*\\n[a-z]?(?:<([^>]*)>|\[([^\]\d][^\]]*)\])/i.exec(words);
        if (sign) return [clean(sign[1] || sign[2]), words.slice(sign[0].length)];
        if ($gameMessage.speakerName) return ["", words];
        sign = /^((?:\\[a-z]+\[\d+\])*)([^\n:：\\]{1,24})(?:\\[a-z]+\[\d+\])*\s*[:：]\s*\n?/i.exec(words);
        return sign && sign[0].length < words.trim().length ? [clean(sign[2]), words.slice(sign[0].length)] : ["", words];
    }
    function record(interpreter, index) {
        var both = speaker($gameMessage.allText ? $gameMessage.allText() : $gameMessage._texts.join("\n")), said = clean(both[1]);
        if (!said) return;
        past.push({ text: said, who: both[0], at: interpreter, list: interpreter && interpreter._list, index: index });
        if (past.length > 200) past.shift();
    }
    function listen() {
        var now = talking() ? $gameMessage._texts.join("\n") : "";
        if (now === last) return;
        // A plugin can show a text without an event.
        if (now && (!past.length || past.fresh !== now)) record(null, 0);
        last = now;
        var line = past[past.length - 1];
        speech.push(now && line ? { text: line.text, who: line.who, name: line.who, spoken: false } : { text: "", who: "", name: "", spoken: false });
    }
    function reachable(line) { return !!line.at && !!line.list && line.at._list === line.list; }
    function back(n) {
        var at = (talking() ? past.length - 1 : past.length) - n;
        if (at < 0 && past.length > 1) at = 0;
        var line = past[at], win = messageWindow();
        if (!line || !reachable(line) || !win) throw new Error("There is no line to go back to in this talk.");
        ["_choiceListWindow", "_choiceWindow", "_numberInputWindow", "_numberWindow", "_eventItemWindow", "_itemWindow"].forEach(function(name) {
            if (win[name] && win[name].deactivate) { win[name].deactivate(); win[name].close(); }
        });
        win._textState = null;
        win.pause = false;
        win.terminateMessage();
        if (scroller()) scroller().terminateMessage();
        line.at._childInterpreter = null;
        line.at._index = line.index;
        line.at._waitMode = "";
        line.at._waitCount = 0;
        // They come once more, so they are not kept twice.
        past.length = at;
        last = "";
        note = "";
    }
    function next() {
        var win = messageWindow();
        if (talking() && $gameMessage.scrollMode() && scroller()) { scroller().terminateMessage(); return true; }
        if (!win || !talking() || win.isAnySubWindowActive && win.isAnySubWindowActive()) return false;
        forced = true;
        return true;
    }

    // Into the engine ----------------------------------------------------------------------------------

    function wrap(owner, name, make) { if (owner && typeof owner[name] === "function") owner[name] = make(owner[name]); }

    // Show Text and Show Scrolling Text
    ["command101", "command105"].forEach(function(name) {
        wrap(Game_Interpreter.prototype, name, function(old) {
            return function() {
                var free = !$gameMessage.isBusy(), index = this._index, answer = old.apply(this, arguments);
                if (free && talking()) {
                    record(this, index);
                    past.fresh = $gameMessage._texts.join("\n");
                    last = "";  // also when somebody says the same thing twice
                }
                return answer;
            };
        });
    });
    wrap(Window_Message.prototype, "isTriggered", function(old) {
        return function() {
            if (forced || rules.skip) { forced = false; return true; }
            return old.apply(this, arguments);
        };
    });
    wrap(Window_Message.prototype, "updateShowFast", function(old) { return function() { old.apply(this, arguments); if (rules.fast || rules.skip) this._showFast = true; }; });
    /** What a lock or a switch of an editor says a variable has to be. An event often looks at it right after it has set it. */
    function held(p, value) {
        var key = JSON.stringify(p);
        if (locks[key]) return locks[key].value;
        Object.keys(running).forEach(function(label) {
            list(running[label].item.keep).forEach(function(one) { if (one[0] === "set" && simple(one[2]) && JSON.stringify(one[1]) === key) value = one[2]; });
        });
        return value;
    }
    wrap(Game_Variables.prototype, "setValue", function(old) { return function(id, value) { return old.call(this, id, held(["variable", id], value)); }; });
    wrap(Game_Switches.prototype, "setValue", function(old) { return function(id, value) { return old.call(this, id, held(["switch", id], value)); }; });
    wrap(Game_Player.prototype, "canEncounter", function(old) { return function() { return !rules.calm && old.apply(this, arguments); }; });
    ["setHp", "setMp"].forEach(function(name) {
        wrap(Game_BattlerBase.prototype, name, function(old) {
            return function(n) { return old.call(this, rules.safe && this.isActor && this.isActor() ? Math.max(n, name === "setHp" ? this._hp : this._mp) : n); };
        });
    });
    wrap(SceneManager, "updateScene", function(old) {
        return function() {
            for (var i = 1; i < rules.speed; i++) {
                old.apply(this, arguments);
                // Or one press of a key would count several times.
                Input.update();
                TouchInput.update();
                if (this.isSceneChanging()) return;
            }
            old.apply(this, arguments);
        };
    });
    // MZ stands still while the panel is in front.
    wrap(SceneManager, "isGameActive", function(old) { return function() { return Date.now() < awake || old.apply(this, arguments); }; });

    var ticks = 0;
    function tick() {
        ticks++;
        if (!game()) return;
        try {
            Object.keys(locks).forEach(function(key) { var one = locks[key], now = read(one.path); if (now !== null && now !== one.value) set(one.path, one.value); });
            if (rules.walls) $gamePlayer.setThrough(true);
            if (rules.skip && talking() && $gameMessage.scrollMode()) next();
            if (rules.menu) { $gameSystem._saveEnabled = true; $gameSystem._menuEnabled = true; }
            Object.keys(running).forEach(function(label) {
                var one = running[label];
                if (Date.now() < one.next) return;
                one.next = Date.now() + (one.item.every || 0.2) * 1000;
                try { perform(one.item, one.item.keep, one.old); } catch (e) { /* not in this part of the game */ }
            });
            listen();
            settle();
        } catch (e) {
            if (errors++ < 20) log(e);
        }
    }

    // Talking to the app -------------------------------------------------------------------------------

    var session = String(Date.now()), socket = null, waiting = Buffer.alloc ? Buffer.alloc(0) : new Buffer(0), results = [], told = null, awake = 0, errors = 0;

    function about() {
        return {
            session: session, connector: VERSION, pid: process.ppid || 0, folder: path.dirname(process.execPath), running: true, ticks: ticks, editor: null,
            name: game() ? $dataSystem.gameTitle : "", saves: path.join(base, "save"),
            renpy: "RPG Maker " + Utils.RPGMAKER_NAME + " " + Utils.RPGMAKER_VERSION, game: ""
        };
    }
    function run(command) {
        var args = list(command.args), value = true;
        try {
            switch (command.op) {
                case "panel": value = panel(args[0]); break;
                case "setup":
                    editors = list(args[0]);
                    values = list(args[1] && args[1].values);
                    presets = list(args[1] && args[1].presets);
                    hear = list(args[2]).length > 0;
                    break;
                case "back": back(args[0]); break;
                case "next": value = next(); break;
                case "again": last = ""; break;
                case "closed": case "about": case "put_saves": break;
                default: throw new Error("Unknown: " + command.op);
            }
            return { id: command.id, ok: true, value: value };
        } catch (e) {
            log(e);
            return { id: command.id, ok: false, value: e.message };
        }
    }
    function send() {
        if (!socket) return;
        var report = about();
        if (dirty) { mine = JSON.parse(JSON.stringify({ values: values, presets: presets, watch: false })); dirty = false; }
        if (mine) report.mine = told = mine;
        report.results = results;
        report.speech = speech;
        results = [];
        speech = [];
        var body = new Buffer(JSON.stringify(report), "utf8"), size = new Buffer(4);
        size.writeInt32LE(body.length, 0);
        socket.write(Buffer.concat([size, body]));
    }
    function receive(data) {
        waiting = Buffer.concat([waiting, data]);
        if (waiting.length < 4) return;
        var size = waiting.readInt32LE(0);
        if (size < 0 || size > MOST) { socket.destroy(); return; }
        if (waiting.length < size + 4) return;
        var answer = JSON.parse(waiting.slice(4, size + 4).toString("utf8"));
        waiting = waiting.slice(size + 4);
        if (list(answer.commands).length || answer.pause < 0.2) awake = Date.now() + 1500;
        if (told && told === mine) mine = null;
        list(answer.commands).forEach(function(command) { results.push(run(command)); });
        setTimeout(send, results.length ? 1 : Number(answer.pause) * 1000);
    }
    var said = "";
    function connect() {
        // The end of the name is for tests, so that they and a game that is being played do not get mixed up.
        var one = net.connect("\\\\.\\pipe\\renpytools" + (process.env.RENPYTOOLS_PIPE || "")), now = "";
        one.on("connect", function() { socket = one; waiting = waiting.slice(0, 0); now = "connected"; if (said !== now) log(said = now); send(); });
        one.on("data", function(data) { try { receive(data); } catch (e) { log(e); one.destroy(); } });
        one.on("error", function(e) { now = "waiting: " + e.message; });
        // The app is not there, was closed, or has not been opened yet.
        one.on("close", function() { socket = null; speech = []; if (said !== now) log(said = now); setTimeout(connect, 3000); });
    }

    setInterval(tick, 100);
    connect();
})();
