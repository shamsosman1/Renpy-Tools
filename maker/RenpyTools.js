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
    var VERSION = 2, MOST = 64 << 20;
    var net = require("net"), path = require("path"), fs = null;
    try { fs = require("fs"); } catch (e) { fs = null; }
    var base = process.mainModule && process.mainModule.filename
        ? path.dirname(process.mainModule.filename)
        : (typeof window !== "undefined" && window.location && window.location.pathname
            ? path.dirname(decodeURIComponent(window.location.pathname.replace(/^\/([A-Za-z]:)/, "$1")))
            : process.cwd());

    function log(what) { console.log("renpytools: " + (what && what.stack || what)); }
    function list(from) { return Array.isArray(from) ? from : []; }
    function text(from) { return typeof from === "string" ? from : ""; }
    function simple(value) { return typeof value === "number" || typeof value === "string" || typeof value === "boolean"; }
    function toBuf(str) { return Buffer.from ? Buffer.from(str, "utf8") : new Buffer(str, "utf8"); }
    function allocBuf(n) { return Buffer.alloc ? Buffer.alloc(n) : new Buffer(n); }
    /** A name such as $gameParty or SceneManager. Some of them are not in "window". */
    function named(name) {
        if (!/^[$\w]+$/.test(name)) throw new Error("not there: " + name);
        return new Function("return typeof " + name + " === 'undefined' ? null : " + name)();
    }
    function dataReady() { return named("$dataSystem") !== null; }
    function game() { return named("$gameParty") !== null && named("$dataSystem") !== null; }
    function inPlay() {
        if (!game()) return false;
        var sm = named("SceneManager"), st = named("Scene_Title");
        if (sm && sm._scene && st && sm._scene instanceof st) return false;
        return true;
    }
    function there(thing) {
        if (thing === null || thing === undefined) throw new Error("This is not there right now. Load a save first.");
        return thing;
    }
    function dataEntries(name) {
        return list(named(name)).filter(function(one) { return one && one.name; });
    }
    function maxGold() {
        var gp = named("$gameParty");
        return gp && typeof gp.maxGold === "function" ? gp.maxGold() : 99999999;
    }
    function maxItems(thing) {
        var gp = named("$gameParty");
        return gp && typeof gp.maxItems === "function" ? gp.maxItems(thing) : 99;
    }
    function formatSeconds(sec) {
        sec = Math.max(0, Math.floor(sec || 0));
        var h = Math.floor(sec / 3600), m = Math.floor((sec % 3600) / 60), s = sec % 60;
        return (h < 10 ? "0" : "") + h + ":" + (m < 10 ? "0" : "") + m + ":" + (s < 10 ? "0" : "") + s;
    }
    function pad3(n) {
        var s = String(n);
        while (s.length < 3) s = "0" + s;
        return s;
    }

    // Values -------------------------------------------------------------------------------------------
    //
    // A path is a list: a name of the engine and the keys that lead on from there, such as ["$gameParty", "_gold"]. "name()"
    // calls something on the way, and ["()", name, what to pass...] does so with values. A path in a path is its value.
    // These have a short way, because the engine wants to know when they change:
    // ["gold"], ["variable", 5], ["switch", 5], ["selfSwitch", 1, 2, "A"], ["item", 5], ["weapon", 5], ["armor", 5],
    // ["actor", 1, "level"], ["enemy", 0, "hp"], ["counter", "steps"] and ["volume", "bgm"].

    var THINGS = { item: "$dataItems", weapon: "$dataWeapons", armor: "$dataArmors" };
    var PARAMS = ["mhp", "mmp", "atk", "def", "mat", "mdf", "agi", "luk"];
    var VOLUMES = { bgm: "bgmVolume", bgs: "bgsVolume", me: "meVolume", se: "seVolume" };
    var editing = false;

    function getPlaytime() {
        var gs = there(named("$gameSystem"));
        if (typeof gs.playtime === "function") return gs.playtime();
        var gr = named("Graphics");
        return gr && typeof gr.frameCount === "number" ? Math.floor(gr.frameCount / 60) : 0;
    }
    function setPlaytime(sec) {
        var gs = there(named("$gameSystem"));
        sec = Math.max(0, Math.floor(sec));
        if (typeof gs._playtime === "number" && typeof gs._startTime === "number") {
            gs._playtime = Math.max(0, sec * 1000 - (Date.now() - gs._startTime));
        } else {
            var gr = there(named("Graphics"));
            gr.frameCount = Math.max(0, Math.round(sec * 60));
        }
    }

    var ROOTS = {
        gold: {
            get: function() { return there(named("$gameParty")).gold(); },
            set: function(p, v) {
                var gp = there(named("$gameParty"));
                gp.gainGold(Math.floor(v) - gp.gold());
            }
        },
        variable: {
            get: function(p) { return there(named("$gameVariables")).value(p[1]); },
            set: function(p, v) { there(named("$gameVariables")).setValue(p[1], v); }
        },
        "switch": {
            get: function(p) { return !!there(named("$gameSwitches")).value(p[1]); },
            set: function(p, v) { there(named("$gameSwitches")).setValue(p[1], !!v); }
        },
        selfSwitch: {
            get: function(p) { return !!there(named("$gameSelfSwitches")).value([p[1], p[2], p[3]]); },
            set: function(p, v) { there(named("$gameSelfSwitches")).setValue([p[1], p[2], p[3]], !!v); }
        },
        actor: {
            get: function(p) {
                var one = there(there(named("$gameActors")).actor(p[1])), at = PARAMS.indexOf(p[2]);
                if (at >= 0) return one.param(at);
                if (p[2] === "exp") return one.currentExp();
                if (p[2] === "name") return typeof one.name === "function" ? one.name() : text(one._name);
                if (p[2] === "nickname") return typeof one.nickname === "function" ? one.nickname() : text(one._nickname);
                if (p[2] === "tp") return typeof one.tp === "number" ? one.tp : there(one._tp);
                return there(one["_" + p[2]]);
            },
            set: function(p, v) {
                var one = there(there(named("$gameActors")).actor(p[1])), at = PARAMS.indexOf(p[2]);
                if (at >= 0) one.addParam(at, Math.round(v) - one.param(at));
                else if (p[2] === "level") one.changeLevel(Math.round(v), false);
                else if (p[2] === "exp") one.changeExp(Math.round(v), false);
                else if (p[2] === "name") { if (typeof one.setName === "function") one.setName(String(v)); else one._name = String(v); }
                else if (p[2] === "nickname") { if (typeof one.setNickname === "function") one.setNickname(String(v)); else one._nickname = String(v); }
                else one["set" + p[2].charAt(0).toUpperCase() + p[2].slice(1)](Math.round(v));
            }
        },
        enemy: {
            get: function(p) {
                var troop = there(named("$gameTroop")), one = there(list(troop.members())[p[1]]);
                if (p[2] === "hp") return typeof one.hp === "number" ? one.hp : there(one._hp);
                if (p[2] === "mp") return typeof one.mp === "number" ? one.mp : there(one._mp);
                return there(one["_" + p[2]]);
            },
            set: function(p, v) {
                var troop = there(named("$gameTroop")), one = there(list(troop.members())[p[1]]);
                if (p[2] === "hp") { one.setHp(Math.round(v)); if (typeof one.refresh === "function") one.refresh(); }
                else if (p[2] === "mp") { one.setMp(Math.round(v)); if (typeof one.refresh === "function") one.refresh(); }
                else one["set" + p[2].charAt(0).toUpperCase() + p[2].slice(1)](Math.round(v));
            }
        },
        counter: {
            get: function(p) {
                var gp = named("$gameParty"), gs = named("$gameSystem");
                if (p[1] === "steps") return typeof there(gp).steps === "function" ? gp.steps() : there(gp._steps);
                if (p[1] === "playtime") return getPlaytime();
                if (p[1] === "saves") return typeof there(gs).saveCount === "function" ? gs.saveCount() : there(gs._saveCount);
                if (p[1] === "battles") return typeof there(gs).battleCount === "function" ? gs.battleCount() : there(gs._battleCount);
                throw new Error("Unknown counter: " + p[1]);
            },
            set: function(p, v) {
                var gp = named("$gameParty"), gs = named("$gameSystem"), n = Math.max(0, Math.floor(v));
                if (p[1] === "steps") there(gp)._steps = n;
                else if (p[1] === "playtime") setPlaytime(n);
                else if (p[1] === "saves") there(gs)._saveCount = n;
                else if (p[1] === "battles") there(gs)._battleCount = n;
                else throw new Error("Unknown counter: " + p[1]);
            }
        },
        volume: {
            get: function(p) {
                var am = there(named("AudioManager")), prop = VOLUMES[p[1]];
                if (!prop || typeof am[prop] !== "number") throw new Error("Volume is not available here.");
                return am[prop];
            },
            set: function(p, v) {
                var am = there(named("AudioManager")), prop = VOLUMES[p[1]];
                if (!prop) throw new Error("Volume is not available here.");
                am[prop] = Math.max(0, Math.min(100, Math.round(v)));
            }
        }
    };
    Object.keys(THINGS).forEach(function(kind) {
        ROOTS[kind] = {
            get: function(p) { return there(named("$gameParty")).numItems(there(list(named(THINGS[kind]))[p[1]])); },
            // Straight into the bag, because gainItem stops at the most that the game allows to buy.
            set: function(p, v) {
                var thing = there(list(named(THINGS[kind]))[p[1]]), bag = there(named("$gameParty").itemContainer(thing));
                var n = Math.max(0, Math.floor(v));
                if (n > 0) bag[p[1]] = n;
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
        var was = editing;
        editing = true;
        try {
            if (ROOTS.hasOwnProperty(p[0])) ROOTS[p[0]].set(p.map(part), value);
            else there(get(p.slice(0, -1)))[part(p[p.length - 1])] = value;
            touched = true;
        } finally {
            editing = was;
        }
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
        var ds = named("$dataSystem");
        var names = ds && p[0] === "variable" ? ds.variables : ds && p[0] === "switch" ? ds.switches : null;
        if (names) return names[p[1]] || (p[0] === "switch" ? "Switch " : "Variable ") + p[1];
        if (p[0] === "selfSwitch") return "Map " + p[1] + " event " + p[2] + " (" + p[3] + ")";
        if (THINGS[p[0]]) {
            var entry = list(named(THINGS[p[0]]))[p[1]];
            return entry && entry.name ? clean(entry.name) : p[0] + " " + p[1];
        }
        if (p[0] === "actor") {
            var ga = named("$gameActors"), one = ga && ga.actor(p[1]);
            return (one ? one.name() : "Actor " + p[1]) + ": " + (LABELS[p[2]] || p[2]);
        }
        if (p[0] === "enemy") {
            var tr = named("$gameTroop"), en = tr && list(tr.members())[p[1]];
            return (en ? en.name() : "Enemy " + (p[1] + 1)) + ": " + (LABELS[p[2]] || p[2]);
        }
        if (p[0] === "counter") return COUNTERS[p[1]] || p[1];
        if (p[0] === "volume") return VOLUME_LABELS[p[1]] || p[1];
        return p[0] === "gold" ? (ds && ds.currencyUnit) || "Money" : String(p[p.length - 1]);
    }
    var LABELS = {
        name: "Name", nickname: "Nickname", level: "Level", hp: "HP", mp: "MP", tp: "TP", exp: "Experience",
        mhp: "Most HP", mmp: "Most MP", atk: "Attack", def: "Defense", mat: "Magic attack", mdf: "Magic defense", agi: "Agility", luk: "Luck"
    };
    var COUNTERS = { steps: "Steps", playtime: "Play time", saves: "Saves", battles: "Battles" };
    var VOLUME_LABELS = { bgm: "Music volume", bgs: "Background volume", me: "Fanfare volume", se: "Sound effects volume" };
    function where(p) { return p.length === 2 && ROOTS[p[0]] ? p[0].charAt(0).toUpperCase() + p[0].slice(1) + " " + p[1] : p.join("."); }

    // What the panel can do ----------------------------------------------------------------------------

    var tab = "", note = "", query = "", filter = "", most = 100, touched = false, undo = [], locks = {}, found = [];
    var editors = [], values = [], presets = [], running = {}, mine = null, dirty = false;
    var rules = { speed: 1, expMult: 1, goldMult: 1, dropMult: 1 };
    var place = null, places = [];
    // Sub-view states for tabs
    var actorId = 0, partyView = "stats", equipSlot = -1, skillsOwned = false;
    var itemsCat = "all", itemsOwned = false;
    var mapView = "controls";
    var enemyStateIdx = -1;
    var varsRecent = false, switchesView = "list";
    // Recently changed tracker (timestamps in ms)
    var recentVars = {}, recentSwitches = {}, recentSelf = {};
    var RECENT_MS = 15000;
    // Pending landing check if teleported to a map whose JSON was not read ahead of time
    var pendingLand = null;

    function resetSessionState() {
        undo = [];
        locks = {};
        recentVars = {};
        recentSwitches = {};
        recentSelf = {};
        actorId = 0;
        equipSlot = -1;
        enemyStateIdx = -1;
        pendingLand = null;
    }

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
        how = how || {};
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

    // Map passability helpers --------------------------------------------------------------------------

    function isMapScene() {
        var sm = named("SceneManager"), mapCls = named("Scene_Map");
        if (!sm || !sm._scene) return false;
        return mapCls ? sm._scene instanceof mapCls : !!named("$gameMap");
    }
    function checkMapTileLive(gm, x, y) {
        if (typeof gm.isValid === "function" && !gm.isValid(x, y)) return false;
        if (typeof gm.isPassable !== "function") return true;
        return gm.isPassable(x, y, 2) || gm.isPassable(x, y, 4) || gm.isPassable(x, y, 6) || gm.isPassable(x, y, 8);
    }
    function checkMapTileAllDirsLive(gm, x, y) {
        if (typeof gm.isValid === "function" && !gm.isValid(x, y)) return false;
        if (typeof gm.isPassable !== "function") return true;
        return gm.isPassable(x, y, 2) && gm.isPassable(x, y, 4) && gm.isPassable(x, y, 6) && gm.isPassable(x, y, 8);
    }
    function hasBlockingEventLive(gm, x, y) {
        if (typeof gm.eventsXyNt !== "function") return false;
        return list(gm.eventsXyNt(x, y)).some(function(ev) { return ev && typeof ev.isNormalPriority === "function" && ev.isNormalPriority(); });
    }
    function findPassableLive(gm) {
        var w = typeof gm.width === "function" ? gm.width() : 0, h = typeof gm.height === "function" ? gm.height() : 0;
        if (!w || !h) return null;
        var cx = Math.floor(w / 2), cy = Math.floor(h / 2), bestAny = null, bestAll = null, bestDist = 1e9, anyDist = 1e9;
        for (var y = 0; y < h; y++) {
            for (var x = 0; x < w; x++) {
                if (hasBlockingEventLive(gm, x, y)) continue;
                var d = Math.abs(x - cx) + Math.abs(y - cy);
                if (checkMapTileAllDirsLive(gm, x, y) && d < bestDist) { bestAll = [x, y]; bestDist = d; }
                else if (!bestAll && checkMapTileLive(gm, x, y) && d < anyDist) { bestAny = [x, y]; anyDist = d; }
            }
        }
        return bestAll || bestAny;
    }
    function checkDataPassage(mapData, flags, x, y, bit) {
        var w = mapData.width, h = mapData.height, data = mapData.data;
        for (var z = 3; z >= 0; z--) {
            var tileId = data[(z * h + y) * w + x] || 0;
            var flag = flags[tileId] || 0;
            if ((flag & 0x10) !== 0) continue;
            if ((flag & bit) === 0) return true;
            if ((flag & bit) === bit) return false;
        }
        return false;
    }
    function findPassableFromFile(mapId) {
        if (!fs) return undefined;
        var file = path.join(base, "data", "Map" + pad3(mapId) + ".json");
        if (!fs.existsSync(file)) return undefined;
        var mapData;
        try { mapData = JSON.parse(fs.readFileSync(file, "utf8").replace(/^\uFEFF/, "")); } catch (e) { return undefined; }
        var tilesets = named("$dataTilesets"), ts = tilesets && tilesets[mapData.tilesetId];
        if (!ts || !ts.flags || !mapData.data || !mapData.width || !mapData.height) return undefined;
        var flags = ts.flags, w = mapData.width, h = mapData.height, blocked = {};
        list(mapData.events).forEach(function(ev) {
            if (!ev || !ev.pages || !ev.pages[0]) return;
            if (ev.pages[0].priorityType === 1) blocked[ev.x + "," + ev.y] = true;
        });
        var cx = Math.floor(w / 2), cy = Math.floor(h / 2), bestAll = null, bestAny = null, bestDist = 1e9, anyDist = 1e9;
        for (var y = 0; y < h; y++) {
            for (var x = 0; x < w; x++) {
                if (blocked[x + "," + y]) continue;
                var d = Math.abs(x - cx) + Math.abs(y - cy);
                if (checkDataPassage(mapData, flags, x, y, 0x0f)) {
                    if (d < bestDist) { bestAll = [x, y]; bestDist = d; }
                } else if (!bestAll && (checkDataPassage(mapData, flags, x, y, 0x01) || checkDataPassage(mapData, flags, x, y, 0x02) || checkDataPassage(mapData, flags, x, y, 0x04) || checkDataPassage(mapData, flags, x, y, 0x08))) {
                    if (d < anyDist) { bestAny = [x, y]; anyDist = d; }
                }
            }
        }
        return bestAll || bestAny || null;  // null means file was inspected and no passable tile exists
    }
    function mapNameOf(mapId) {
        var infos = named("$dataMapInfos"), info = infos && infos[mapId];
        return info && info.name ? clean(info.name) : "Map " + mapId;
    }

    // Actor / equipment / party helpers ----------------------------------------------------------------

    function currentActor() {
        var ga = named("$gameActors"), gp = named("$gameParty");
        if (!ga || !gp) return null;
        var members = list(gp.members());
        if (actorId && ga.actor(actorId) && members.some(function(m) { return m && m.actorId() === actorId; })) {
            return ga.actor(actorId);
        }
        if (members.length && members[0]) {
            actorId = members[0].actorId();
            return members[0];
        }
        return null;
    }
    function snapshotActorStates(one) {
        return {
            hp: one.hp, mp: one.mp, tp: typeof one.tp === "number" ? one.tp : (one._tp || 0),
            states: list(one._states).slice()
        };
    }
    function restoreActorStates(one, snap) {
        var was = editing;
        editing = true;
        try {
            if (typeof one.clearStates === "function") one.clearStates();
            snap.states.forEach(function(id) { if (typeof one.addState === "function") one.addState(id); });
            if (typeof one.setHp === "function") one.setHp(snap.hp);
            if (typeof one.setMp === "function") one.setMp(snap.mp);
            if (typeof one.setTp === "function") one.setTp(snap.tp);
            if (typeof one.refresh === "function") one.refresh();
        } finally {
            editing = was;
        }
    }
    function fillActorVitals(one) {
        if (!one) return;
        if (typeof one.recoverAll === "function") one.recoverAll();
        if (typeof one.setTp === "function") one.setTp(typeof one.maxTp === "function" ? one.maxTp() : 100);
    }
    function equipTypeName(etypeId) {
        var ds = named("$dataSystem"), types = ds && ds.equipTypes;
        return types && types[etypeId] ? clean(types[etypeId]) : "Slot " + etypeId;
    }
    function isKeyItem(one) { return !!(one && one.itypeId === 2); }
    function isRegularItem(one) { return !!(one && (one.itypeId === undefined || one.itypeId === 1)); }
    function equipKindForSlot(actor, slotIdx) {
        var slots = typeof actor.equipSlots === "function" ? actor.equipSlots() : [];
        return slots[slotIdx] === 1 ? "weapon" : "armor";
    }
    function allowedEquipsForSlot(actor, slotIdx) {
        var slots = typeof actor.equipSlots === "function" ? actor.equipSlots() : [];
        var etypeId = slots[slotIdx];
        if (!etypeId) return [];
        var isW = etypeId === 1;
        var source = dataEntries(isW ? "$dataWeapons" : "$dataArmors");
        return source.filter(function(item) {
            if (!isW && item.etypeId !== etypeId) return false;
            return typeof actor.canEquip === "function" ? actor.canEquip(item) : true;
        });
    }

    /** Buttons of the pages that every game has. */
    var OWN = {
        heal: function() {
            var members = list(there(named("$gameParty")).members());
            var snaps = members.map(function(one) { return [one, snapshotActorStates(one)]; });
            members.forEach(function(one) { one.recoverAll(); });
            remember(function() { snaps.forEach(function(pair) { restoreActorStates(pair[0], pair[1]); }); }, "Heal everybody is undone");
            note = "Everybody is well again";
        },
        party_select: function(id, view) {
            actorId = id;
            if (view) { partyView = view; filter = ""; most = 100; equipSlot = -1; }
        },
        party_view: function(view) {
            partyView = view;
            filter = "";
            most = 100;
            equipSlot = -1;
        },
        party_add: function(id) {
            var gp = there(named("$gameParty")), ga = there(named("$gameActors"));
            var one = there(ga.actor(id));
            if (list(gp._actors).indexOf(id) >= 0) throw new Error("Already in the party.");
            gp.addActor(id);
            actorId = id;
            partyView = "stats";
            remember(function() { gp.removeActor(id); }, one.name() + " is removed from the party");
            note = one.name() + " joined the party";
        },
        party_remove: function(id) {
            var gp = there(named("$gameParty")), ga = there(named("$gameActors"));
            var members = list(gp.members());
            if (members.length <= 1) throw new Error("Cannot remove the last party member.");
            var one = there(ga.actor(id)), oldOrder = list(gp._actors).slice();
            gp.removeActor(id);
            if (actorId === id) actorId = 0;
            remember(function() {
                gp._actors = oldOrder.slice();
                if (named("$gamePlayer") && typeof $gamePlayer.refresh === "function") $gamePlayer.refresh();
                if (named("$gameMap") && typeof $gameMap.requestRefresh === "function") $gameMap.requestRefresh();
            }, one.name() + " is back in the party");
            note = one.name() + " left the party";
        },
        party_swap: function(a, b) {
            var gp = there(named("$gameParty"));
            gp.swapOrder(a, b);
            remember(function() { gp.swapOrder(a, b); }, "Party order is undone");
            note = "Party order changed";
        },
        actor_class: function(id, classId) {
            var one = there(there(named("$gameActors")).actor(id)), gp = named("$gameParty");
            var cls = there(list(named("$dataClasses"))[classId]);
            if (typeof one.changeClass !== "function") throw new Error("This game does not support changing classes.");
            var oldClass = one._classId, oldLevel = one._level, oldExp = JSON.parse(JSON.stringify(one._exp || {})), oldSkills = list(one._skills).slice();
            var oldEquips = typeof one.equips === "function" ? list(one.equips()).slice() : null;
            var oldWeapons = gp && gp._weapons ? JSON.parse(JSON.stringify(gp._weapons)) : null;
            var oldArmors = gp && gp._armors ? JSON.parse(JSON.stringify(gp._armors)) : null;
            one.changeClass(classId, true);
            partyView = "stats";
            remember(function() {
                one._classId = oldClass;
                one._level = oldLevel;
                one._exp = oldExp;
                if (Array.isArray(one._skills)) one._skills = oldSkills.slice();
                if (oldEquips && typeof one.forceChangeEquip === "function") {
                    oldEquips.forEach(function(item, idx) { one.forceChangeEquip(idx, item); });
                }
                if (oldWeapons && gp) gp._weapons = JSON.parse(JSON.stringify(oldWeapons));
                if (oldArmors && gp) gp._armors = JSON.parse(JSON.stringify(oldArmors));
                if (typeof one.refresh === "function") one.refresh();
            }, one.name() + " class is undone");
            note = one.name() + " is now " + clean(cls.name);
        },
        actor_state: function(id, stateId) {
            var one = there(there(named("$gameActors")).actor(id));
            var st = there(list(named("$dataStates"))[stateId]);
            var had = typeof one.isStateAffected === "function" ? one.isStateAffected(stateId) : list(one._states).indexOf(stateId) >= 0;
            if (!had && typeof one.deathStateId === "function" && stateId === one.deathStateId() && isMapScene() && named("$gameParty") && typeof $gameParty.aliveMembers === "function" && $gameParty.aliveMembers().length <= 1) {
                throw new Error("Cannot knock out the last alive party member on the map.");
            }
            var snap = snapshotActorStates(one);
            if (had) one.removeState(stateId);
            else one.addState(stateId);
            remember(function() { restoreActorStates(one, snap); }, clean(st.name) + " is undone");
            note = clean(st.name) + (had ? ": off" : ": on");
        },
        actor_clear_states: function(id) {
            var one = there(there(named("$gameActors")).actor(id));
            var oldStates = list(one._states).slice();
            if (!oldStates.length) { note = "No states to clear"; return; }
            if (typeof one.clearStates === "function") one.clearStates();
            else oldStates.forEach(function(s) { one.removeState(s); });
            if (typeof one.refresh === "function") one.refresh();
            remember(function() { oldStates.forEach(function(s) { one.addState(s); }); if (typeof one.refresh === "function") one.refresh(); }, "States restored");
            note = "Cleared all states";
        },
        actor_skill: function(id, skillId) {
            var one = there(there(named("$gameActors")).actor(id));
            var sk = there(list(named("$dataSkills"))[skillId]);
            var had = typeof one.isLearnedSkill === "function" ? one.isLearnedSkill(skillId) : list(one._skills).indexOf(skillId) >= 0;
            if (had) one.forgetSkill(skillId);
            else one.learnSkill(skillId);
            remember(function() { if (had) one.learnSkill(skillId); else one.forgetSkill(skillId); }, clean(sk.name) + " is undone");
            note = one.name() + (had ? " forgot " : " learned ") + clean(sk.name);
        },
        skills_owned: function(flag) { skillsOwned = flag === undefined ? !skillsOwned : !!flag; most = 100; },
        equip_slot: function(slotIdx) { equipSlot = slotIdx; filter = ""; most = 100; },
        equip_set: function(id, slotIdx, kind, itemId) {
            var one = there(there(named("$gameActors")).actor(id));
            var oldItem = typeof one.equips === "function" ? one.equips()[slotIdx] : null;
            var newItem = itemId ? there(list(named(THINGS[kind]))[itemId]) : null;
            if (newItem && typeof one.canEquip === "function" && !one.canEquip(newItem)) throw new Error("This actor cannot equip that.");
            if (typeof one.forceChangeEquip === "function") one.forceChangeEquip(slotIdx, newItem);
            else if (typeof one.changeEquip === "function") one.changeEquip(slotIdx, newItem);
            else throw new Error("Equipment cannot be changed in this game.");
            equipSlot = -1;
            remember(function() {
                if (typeof one.forceChangeEquip === "function") one.forceChangeEquip(slotIdx, oldItem);
                else if (typeof one.changeEquip === "function") one.changeEquip(slotIdx, oldItem);
            }, "Equipment change is undone");
            note = newItem ? ("Equipped " + clean(newItem.name)) : "Equipment removed";
        },
        equip_best: function(id) {
            var one = there(there(named("$gameActors")).actor(id)), gp = there(named("$gameParty"));
            if (typeof one.optimizeEquipments !== "function") throw new Error("Best equipment is not supported in this game.");
            var oldEquips = list(one.equips()).slice();
            var oldWeapons = JSON.parse(JSON.stringify(gp._weapons || {}));
            var oldArmors = JSON.parse(JSON.stringify(gp._armors || {}));
            one.optimizeEquipments();
            remember(function() {
                oldEquips.forEach(function(item, idx) {
                    if (typeof one.forceChangeEquip === "function") one.forceChangeEquip(idx, item);
                });
                if (gp._weapons) gp._weapons = JSON.parse(JSON.stringify(oldWeapons));
                if (gp._armors) gp._armors = JSON.parse(JSON.stringify(oldArmors));
                if (typeof one.refresh === "function") one.refresh();
            }, "Best equipment is undone");
            note = one.name() + ": best equipment equipped";
        },
        items_cat: function(cat) { itemsCat = cat; most = 100; },
        items_owned: function(flag) { itemsOwned = flag === undefined ? !itemsOwned : !!flag; most = 100; },
        items_all: function() {
            var gp = there(named("$gameParty")), old = [], added = 0;
            Object.keys(THINGS).forEach(function(kind) {
                dataEntries(THINGS[kind]).forEach(function(one) {
                    if (kind === "item" && !isRegularItem(one)) return;  // never touch key or hidden items
                    var cur = gp.numItems(one);
                    var target = Math.max(cur, kind === "item" ? Math.min(10, maxItems(one)) : Math.min(1, maxItems(one)));
                    if (target !== cur) {
                        old.push([kind, one.id, cur]);
                        set([kind, one.id], target);
                        added++;
                    }
                });
            });
            if (!added) { note = "You already have all regular items, weapons and armor"; return; }
            remember(function() { old.forEach(function(entry) { set([entry[0], entry[1]], entry[2]); }); }, "Get everything is undone");
            note = "Added " + added + " items, weapons and armor (key items skipped)";
        },
        timer_stop: function() {
            var gt = there(named("$gameTimer"));
            var oldFrames = gt._frames || 0, oldWorking = !!gt._working;
            if (!oldWorking) { note = "Timer is already stopped"; return; }
            gt.stop();
            remember(function() { gt._frames = oldFrames; gt._working = oldWorking; }, "Timer restored");
            note = "Timer stopped";
        },
        timer_add: function(deltaSec) {
            var gt = there(named("$gameTimer"));
            var oldFrames = gt._frames || 0, oldWorking = !!gt._working;
            var nextFrames = Math.max(60, (oldWorking ? oldFrames : 0) + Math.round(deltaSec * 60));
            if (oldWorking) gt._frames = nextFrames;
            else gt.start(nextFrames);
            remember(function() { gt._frames = oldFrames; gt._working = oldWorking; }, "Timer change is undone");
            note = "Timer is now " + Math.floor(gt._frames / 60) + " s";
        },
        volume_mute: function() {
            var am = there(named("AudioManager"));
            var keys = Object.keys(VOLUMES), old = {};
            keys.forEach(function(k) { old[k] = am[VOLUMES[k]]; });
            var allZero = keys.every(function(k) { return old[k] === 0; });
            var target = allZero ? 100 : 0;
            keys.forEach(function(k) { am[VOLUMES[k]] = target; });
            remember(function() { keys.forEach(function(k) { am[VOLUMES[k]] = old[k]; }); }, "Volume restored");
            note = allZero ? "Volume restored to 100" : "Muted all sound";
        },
        vars_recent: function(flag) { varsRecent = flag === undefined ? !varsRecent : !!flag; most = 100; },
        switches_view: function(v) { switchesView = v; filter = ""; most = 100; },
        map_view: function(v) { mapView = v; filter = ""; most = 100; },
        teleport: function(mapId) {
            if (!isMapScene()) throw new Error("Only while you walk around. Close the menu or finish the battle first.");
            if (busy()) throw new Error("Somebody is talking right now. Wait until it is over.");
            var gm = there(named("$gameMap")), gp = there(named("$gamePlayer"));
            var from = [gm.mapId(), gp.x, gp.y, gp.direction()];
            var spot;
            if (mapId === gm.mapId()) {
                spot = findPassableLive(gm);
                if (!spot) throw new Error("No passable tile found on this map.");
            } else {
                spot = findPassableFromFile(mapId);
                if (spot === null) throw new Error("No passable tile found on this map.");
            }
            if (spot === undefined) {
                pendingLand = { mapId: mapId, from: from };
                spot = [0, 0];
            } else {
                pendingLand = null;
            }
            gp.reserveTransfer(mapId, spot[0], spot[1], 2, 0);
            remember(function() {
                pendingLand = null;
                gp.reserveTransfer(from[0], from[1], from[2], from[3], 0);
            }, "Back to " + mapNameOf(from[0]));
            note = "Going to " + mapNameOf(mapId);
        },
        event_goto: function(evId) {
            if (!isMapScene()) throw new Error("Only while you walk around. Close the menu or finish the battle first.");
            if (busy()) throw new Error("Somebody is talking right now. Wait until it is over.");
            var gm = there(named("$gameMap")), gp = there(named("$gamePlayer"));
            var ev = typeof gm.event === "function" ? gm.event(evId) : list(gm.events()).filter(function(e) { return e && e.eventId() === evId; })[0];
            if (!ev) throw new Error("This event is not on this map.");
            var from = [gp.x, gp.y, gp.direction()];
            var dirs = [[0, 1, 8], [-1, 0, 6], [1, 0, 4], [0, -1, 2], [0, 2, 8], [-2, 0, 6], [2, 0, 4], [0, -2, 2]];
            var spot = null;
            for (var i = 0; i < dirs.length; i++) {
                var tx = ev.x + dirs[i][0], ty = ev.y + dirs[i][1];
                if (checkMapTileLive(gm, tx, ty) && !hasBlockingEventLive(gm, tx, ty)) { spot = [tx, ty, dirs[i][2]]; break; }
            }
            if (!spot && (!ev.isNormalPriority || !ev.isNormalPriority()) && checkMapTileLive(gm, ev.x, ev.y)) {
                spot = [ev.x, ev.y, gp.direction()];
            }
            if (!spot) throw new Error("No passable tile next to this event.");
            gp.locate(spot[0], spot[1]);
            if (typeof gp.setDirection === "function") gp.setDirection(spot[2]);
            remember(function() {
                gp.locate(from[0], from[1]);
                if (typeof gp.setDirection === "function") gp.setDirection(from[2]);
            }, "Back to previous spot");
            note = "Moved next to " + ((ev.event && ev.event() && ev.event().name) || ("Event " + evId));
        },
        win: function() {
            if (!there(named("$gameParty")).inBattle()) throw new Error("There is no battle right now.");
            there(named("$gameTroop")).aliveMembers().forEach(function(one) { one.setHp(0); one.refresh(); });
            there(named("BattleManager")).checkBattleEnd();
            note = "The battle is won";
        },
        escape: function() {
            if (!there(named("$gameParty")).inBattle()) throw new Error("There is no battle right now.");
            var bm = there(named("BattleManager"));
            bm._escaped = true;
            if (typeof bm.processAbort === "function") bm.processAbort();
            else if (typeof bm.endBattle === "function") bm.endBattle(1);
            else throw new Error("Cannot escape in this version of the game.");
            note = "Escaped from battle";
        },
        enemy_states: function(idx) { enemyStateIdx = enemyStateIdx === idx ? -1 : idx; filter = ""; most = 100; },
        enemy_state: function(idx, stateId) {
            var en = there(list(there(named("$gameTroop")).members())[idx]);
            var st = there(list(named("$dataStates"))[stateId]);
            var had = typeof en.isStateAffected === "function" ? en.isStateAffected(stateId) : list(en._states).indexOf(stateId) >= 0;
            if (had) en.removeState(stateId);
            else en.addState(stateId);
            if (typeof en.refresh === "function") en.refresh();
            remember(function() { if (had) en.addState(stateId); else en.removeState(stateId); if (typeof en.refresh === "function") en.refresh(); }, clean(st.name) + " is undone");
            note = en.name() + ": " + clean(st.name) + (had ? " off" : " on");
        },
        reward: function(kind, mult) {
            rules[kind] = mult;
            note = (kind === "expMult" ? "Battle experience" : kind === "goldMult" ? "Battle gold" : "Battle drops") + ": " + mult + "x";
        },
        save: function() {
            if (!isMapScene()) throw new Error("Only while you walk around. Close the menu or finish the battle first.");
            if (busy()) throw new Error("Somebody is talking right now. Saving in the middle of a scene can break it.");
            there(named("SceneManager")).push(there(named("Scene_Save")));
            note = "The game shows its page for saving";
        },
        here: function() {
            var gm = there(named("$gameMap")), gp = there(named("$gamePlayer"));
            place = [gm.mapId(), gp.x, gp.y, gp.direction()];
            var entry = { mapId: place[0], x: place[1], y: place[2], dir: place[3], name: mapNameOf(place[0]) + " (" + place[1] + ", " + place[2] + ")" };
            places.unshift(entry);
            if (places.length > 20) places.pop();
            remember(function() { places.shift(); place = places.length ? [places[0].mapId, places[0].x, places[0].y, places[0].dir] : null; }, "Removed remembered place");
            note = "Remembered " + entry.name;
        },
        there: function(idx) {
            var p = typeof idx === "number" && places[idx] ? [places[idx].mapId, places[idx].x, places[idx].y, places[idx].dir] : place;
            if (!p) throw new Error("Remember a place first.");
            if (!isMapScene()) throw new Error("Only while you walk around. Close the menu or finish the battle first.");
            if (busy()) throw new Error("Somebody is talking right now. Wait until it is over.");
            var gm = there(named("$gameMap")), gp = there(named("$gamePlayer"));
            var from = [gm.mapId(), gp.x, gp.y, gp.direction()];
            gp.reserveTransfer(p[0], p[1], p[2], p[3], 0);
            remember(function() { gp.reserveTransfer(from[0], from[1], from[2], from[3], 0); }, "Back to previous place");
            note = "Back at " + mapNameOf(p[0]);
        },
        forget_place: function(idx) {
            if (!places[idx]) return;
            var old = places.splice(idx, 1)[0];
            place = places.length ? [places[0].mapId, places[0].x, places[0].y, places[0].dir] : null;
            remember(function() { places.splice(idx, 0, old); place = [places[0].mapId, places[0].x, places[0].y, places[0].dir]; }, "Restored remembered place");
            note = "Removed " + old.name;
        },
        speed: function(n) { rules.speed = n; note = "Speed of the game: " + n; },
        rule: function(name, label) {
            rules[name] = !rules[name];
            if (name === "fullTurn" && rules.fullTurn && game() && $gameParty.inBattle && $gameParty.inBattle()) {
                list($gameParty.battleMembers ? $gameParty.battleMembers() : $gameParty.members()).forEach(fillActorVitals);
            }
            note = label + (rules[name] ? ": on, until you turn it off or close the game" : ": off");
        }
    };
    function busy() { return named("$gameMap") && $gameMap.isEventRunning() || named("$gameMessage") && $gameMessage.isBusy(); }

    function act(does) {
        var p = Array.isArray(does[1]) ? does[1] : null, how, key;
        switch (does[0]) {
            case "tab": tab = does[1]; filter = ""; most = 100; equipSlot = -1; enemyStateIdx = -1; break;
            case "find": filter = text(does[1]).trim().toLowerCase(); most = 100; break;
            case "more": most += 100; break;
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
                touched = true;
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
                presets.push({ name: text(does[1]).trim() || "Preset", set: values.filter(function(i) { return read(i.path) !== null; }).map(function(i) { return [i.path, read(i.path)]; }) });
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

    var SEARCH_MAX_DEPTH = 4, SEARCH_MAX_NODES = 2500, SEARCH_MAX_PATHS = 8000, SEARCH_MAX_MS = 400;
    var SKIP_KEYS = { _events: 1, _interpreter: 1, _sprites: 1, _window: 1, _scene: 1, _bitmap: 1, _texture: 1, _parent: 1, _children: 1 };

    function skipObject(obj) {
        if (!obj || typeof obj !== "object" || obj instanceof Function) return true;
        if (obj.nodeType || obj.window === obj || typeof obj.render === "function") return true;
        return false;
    }

    /** Everything of the game with a value: what has a name first, then what plugins keep in the engine's own things. */
    function everything() {
        var all = [["gold"], ["counter", "steps"], ["counter", "playtime"], ["counter", "saves"], ["counter", "battles"]];
        var end = Date.now() + SEARCH_MAX_MS, seen = [], level = [], i;
        var gp = named("$gameParty"), ds = named("$dataSystem");
        if (gp) list(gp.members()).forEach(function(one) {
            ["level", "exp", "hp", "mp", "tp", "name", "nickname"].concat(PARAMS).forEach(function(key) { all.push(["actor", one.actorId(), key]); });
        });
        Object.keys(THINGS).forEach(function(kind) {
            list(named(THINGS[kind])).forEach(function(one) { if (one && one.name) all.push([kind, one.id]); });
        });
        if (ds && ds.variables) for (i = 1; i < ds.variables.length; i++) all.push(["variable", i]);
        if (ds && ds.switches) for (i = 1; i < ds.switches.length; i++) all.push(["switch", i]);
        ["$gameSystem", "$gameParty", "$gameActors", "$gameVariables", "$gamePlayer", "$gameTemp"].forEach(function(name) {
            var root = named(name);
            if (root) level.push([[name], root]);
        });
        for (var deep = 0; deep < SEARCH_MAX_DEPTH && level.length && seen.length < SEARCH_MAX_NODES && all.length < SEARCH_MAX_PATHS && Date.now() < end; deep++) {
            var deeper = [];
            for (i = 0; i < level.length && seen.length < SEARCH_MAX_NODES && all.length < SEARCH_MAX_PATHS && Date.now() < end; i++) {
                var thing = level[i][1];
                if (skipObject(thing) || seen.indexOf(thing) >= 0) continue;
                seen.push(thing);
                var keys;
                try { keys = Object.keys(thing); } catch (e) { continue; }
                for (var k = 0; k < keys.length && all.length < SEARCH_MAX_PATHS && Date.now() < end; k++) {
                    var key = keys[k];
                    if (SKIP_KEYS[key]) continue;
                    var inner;
                    try { inner = thing[key]; } catch (e) { continue; }
                    if (inner === null || inner === undefined) continue;
                    var p = level[i][0].concat([Array.isArray(thing) ? Number(key) : key]);
                    if (simple(inner)) all.push(p);
                    else if (!skipObject(inner)) deeper.push([p, inner]);
                }
            }
            level = deeper;
        }
        return all;
    }
    function search(what, within) {
        query = what = text(what).trim();
        found = [];
        if (!what || !game()) return;
        var low = what.toLowerCase(), words = low.split(/\s+/), number = Number(what.replace(/,/g, "")), rows = [];
        var wantBool = low === "true" || low === "on" ? true : low === "false" || low === "off" ? false : null;
        var listPaths = within || everything(), end = Date.now() + SEARCH_MAX_MS;
        for (var i = 0; i < listPaths.length; i++) {
            if ((i & 255) === 0 && Date.now() >= end) break;
            var p = listPaths[i], now = read(p), score;
            if (now === null) continue;
            if (number === number) {
                if (typeof now !== "number") continue;
                if (now === number) score = 0;
                else if (Math.round(now) === number || Math.floor(now) === number) score = 1;
                else continue;
            } else {
                var name = (nameOf(p) + " " + p.join(".")).toLowerCase();
                if (words.every(function(w) { return name.indexOf(w) >= 0; })) score = nameOf(p).toLowerCase() === words.join(" ") ? 0 : ROOTS[p[0]] ? 1 : 2;
                else if (typeof now === "string" && now.toLowerCase().indexOf(low) >= 0) score = 3;
                else if (wantBool !== null && typeof now === "boolean" && now === wantBool) score = 4;
                else continue;
            }
            rows.push([score * 100000 + i, p]);
        }
        rows.sort(function(a, b) { return a[0] - b[0]; });
        found = rows.slice(0, 2000).map(function(entry) { return entry[1]; });
    }

    // What the panel shows -----------------------------------------------------------------------------

    function button(label, does, on, ask) { return { label: label, "do": does, on: !!on, off: false, ask: ask || null }; }
    function row(label, sub, more) {
        var made = { label: label, sub: sub || "", value: "", buttons: [], cells: [], entry: null, kind: "" };
        Object.keys(more || {}).forEach(function(key) { made[key] = more[key]; });
        return made;
    }
    function valueRow(label, p, sub, item, extra) {
        item = item || {};
        var now = read(p, item.empty), how = { label: label }, locked = !!locks[JSON.stringify(p)], buttons = [];
        if (now === null) return row(label, sub || "Not there right now", { value: "-", buttons: extra || [] });
        ["low", "high", "empty", "with", "also"].forEach(function(key) { if (item[key] !== undefined) how[key] = item[key]; });
        if (typeof now === "boolean") buttons.push(button(shown(now), ["flip", p, how], now));
        else if (typeof now === "number") list(item.add).forEach(function(i) { buttons.push(button((i > 0 ? "+" : "") + shown(i), ["add", p, i, how])); });
        if (!item.noLock) buttons.push(button(locked ? "Locked" : "Lock", ["lock", p, label], locked));
        buttons = buttons.concat(extra || []);
        if (typeof now === "boolean") return row(label, sub, { buttons: buttons });
        return row(label, sub, { value: typeof now === "string" && now === "" ? "-" : shown(now), buttons: buttons, entry: [["set", p, how], String(now), typeof now === "string" ? "text" : "number"] });
    }
    function rule(label, name, sub) { return row(label, sub, { buttons: [button(rules[name] ? "On" : "Off", ["own", "rule", name, label], rules[name])] }); }

    /** Rows with a search box on top, at most 100 at a time. */
    function many(all, findHint, extraTop) {
        var rows = list(extraTop).slice();
        rows.push(row("Find", findHint || "Type a part of the name", { value: filter, entry: [["find"], filter, "text"] }));
        if (filter) {
            all = all.filter(function(i) {
                if (i.head) return false;
                var hay = (i.label + " " + (i.about || "") + " " + (i.search || "")).toLowerCase();
                if (hay.indexOf(filter) >= 0) return true;
                if (i.path) {
                    var v = read(i.path);
                    if (v !== null && (String(v).toLowerCase().indexOf(filter) >= 0 || shown(v).toLowerCase().indexOf(filter) >= 0)) return true;
                }
                return false;
            });
        }
        var limit = Math.min(most, all.length);
        for (var i = 0; i < limit; i++) {
            var item = all[i];
            if (item.make) rows.push(item.make());
            else if (item.head) rows.push(row(item.label, "", { kind: "head" }));
            else rows.push(valueRow(item.label, item.path, item.about, item, item.extra));
        }
        if (all.length > most) rows.push(row(all.length - most + " more", "Or type a part of the name above", { buttons: [button("Show more", ["more"])] }));
        if (!all.length) rows.push(row(filter ? "Nothing found" : "Nothing here right now", "", { kind: "dim" }));
        return rows;
    }

    function pageParty() {
        if (!inPlay()) return [row("Start or load a game first", "Party values are ready once a game has started.", { kind: "dim" })];
        var ds = named("$dataSystem"), gp = named("$gameParty"), ga = named("$gameActors");
        var mg = maxGold();
        var rows = [
            valueRow("Money", ["gold"], ds && ds.currencyUnit ? ds.currencyUnit : "", { low: 0, high: mg, add: [100, 1000] }),
            row("Party", "HP and MP full, and nothing bad left", { buttons: [button("Heal everybody", ["own", "heal"])] })
        ];
        var members = list(gp.members());
        var allActors = dataEntries("$dataActors");
        var partyIds = members.map(function(m) { return m.actorId(); });
        var reserve = allActors.filter(function(a) { return partyIds.indexOf(a.id) < 0; });

        if (members.length) {
            rows.push(row("Members", "", { kind: "head" }));
            members.forEach(function(one, idx) {
                var id = one.actorId(), active = currentActor() && currentActor().actorId() === id;
                var lv = typeof one.level === "number" ? one.level : one._level;
                var sub = "Level " + lv + " | HP " + one.hp + "/" + one.mhp + " | MP " + one.mp + "/" + one.mmp;
                var btns = [button("Edit", ["own", "party_select", id, "stats"], active)];
                if (members.length > 1) {
                    if (idx > 0) btns.push(button("Up", ["own", "party_swap", idx, idx - 1]));
                    if (idx < members.length - 1) btns.push(button("Down", ["own", "party_swap", idx, idx + 1]));
                    btns.push(button("Remove", ["own", "party_remove", id]));
                }
                rows.push(row(one.name() || ("Actor " + id), sub, { buttons: btns }));
            });
        } else {
            rows.push(row("No one is in the party right now", "", { kind: "dim" }));
        }

        if (reserve.length) {
            rows.push(row("Add member", reserve.length + " available", { buttons: [button(partyView === "add" ? "Close list" : "Add member", ["own", "party_view", partyView === "add" ? "stats" : "add"], partyView === "add")] }));
        }
        if (partyView === "add" && reserve.length) {
            return rows.concat(many(reserve.map(function(a) {
                return {
                    label: clean(a.name), about: "Actor " + a.id, search: String(a.id),
                    make: function() { return row(clean(a.name), "Actor " + a.id, { buttons: [button("Add", ["own", "party_add", a.id])] }); }
                };
            }), "Type an actor name or number"));
        }

        var actor = currentActor();
        if (!actor) return rows;
        var aid = actor.actorId();
        var statesList = dataEntries("$dataStates");
        var skillsList = dataEntries("$dataSkills");
        var hasEquip = (dataEntries("$dataWeapons").length > 0 || dataEntries("$dataArmors").length > 0) && typeof actor.equipSlots === "function" && list(actor.equipSlots()).length > 0;
        var classesList = dataEntries("$dataClasses");

        var nav = [button("Stats", ["own", "party_view", "stats"], partyView === "stats")];
        if (statesList.length) nav.push(button("States", ["own", "party_view", "states"], partyView === "states"));
        if (skillsList.length) nav.push(button("Skills", ["own", "party_view", "skills"], partyView === "skills"));
        if (hasEquip) nav.push(button("Equipment", ["own", "party_view", "equip"], partyView === "equip"));
        rows.push(row(actor.name() || ("Actor " + aid), "", { kind: "head" }));
        rows.push(row("Actor sections", "", { buttons: nav }));

        var missing = [];
        if (!statesList.length) missing.push("states");
        if (!skillsList.length) missing.push("skills");
        if (!hasEquip) missing.push("equipment");
        if (missing.length) rows.push(row("This game has no " + missing.join(", "), "", { kind: "dim" }));

        if (partyView === "states" && statesList.length) {
            var topS = [row("States", "Turn states on or off for " + actor.name(), { buttons: [button("Clear all", ["own", "actor_clear_states", aid])] })];
            return rows.concat(many(statesList.map(function(st) {
                var on = typeof actor.isStateAffected === "function" ? actor.isStateAffected(st.id) : list(actor._states).indexOf(st.id) >= 0;
                return {
                    label: clean(st.name), about: "State " + st.id, search: String(st.id) + (on ? " on" : " off"),
                    make: function() { return row(clean(st.name), "State " + st.id, { buttons: [button(on ? "On" : "Off", ["own", "actor_state", aid, st.id], on)] }); }
                };
            }), "Type a state name or number", topS));
        }

        if (partyView === "skills" && skillsList.length) {
            var topSk = [row("Skills", "", { buttons: [button("All", ["own", "skills_owned", false], !skillsOwned), button("Learned only", ["own", "skills_owned", true], skillsOwned)] })];
            var shownSkills = skillsList.filter(function(sk) {
                if (!skillsOwned) return true;
                return typeof actor.isLearnedSkill === "function" ? actor.isLearnedSkill(sk.id) : list(actor._skills).indexOf(sk.id) >= 0;
            });
            return rows.concat(many(shownSkills.map(function(sk) {
                var has = typeof actor.isLearnedSkill === "function" ? actor.isLearnedSkill(sk.id) : list(actor._skills).indexOf(sk.id) >= 0;
                return {
                    label: clean(sk.name), about: clean(sk.description || ("Skill " + sk.id)), search: String(sk.id) + (has ? " learned" : ""),
                    make: function() { return row(clean(sk.name), clean(sk.description || ("Skill " + sk.id)), { buttons: [button(has ? "Forget" : "Learn", ["own", "actor_skill", aid, sk.id], has)] }); }
                };
            }), "Type a skill name or number", topSk));
        }

        if (partyView === "equip" && hasEquip) {
            var slots = list(actor.equipSlots()), equips = list(actor.equips());
            if (equipSlot >= 0 && equipSlot < slots.length) {
                var kind = equipKindForSlot(actor, equipSlot);
                var allowed = allowedEquipsForSlot(actor, equipSlot);
                var topE = [row("Choose " + equipTypeName(slots[equipSlot]), "", { buttons: [button("Back", ["own", "equip_slot", -1]), button("Empty slot", ["own", "equip_set", aid, equipSlot, kind, 0])] })];
                return rows.concat(many(allowed.map(function(it) {
                    var worn = equips[equipSlot] && equips[equipSlot].id === it.id;
                    return {
                        label: clean(it.name), about: clean(it.description || ""), search: String(it.id),
                        make: function() { return row(clean(it.name), clean(it.description || ""), { buttons: [button(worn ? "Equipped" : "Equip", ["own", "equip_set", aid, equipSlot, kind, it.id], worn)] }); }
                    };
                }), "Type a weapon or armor name", topE));
            }
            if (typeof actor.optimizeEquipments === "function") {
                rows.push(row("Best equipment", "Equip the strongest items from your bag", { buttons: [button("Best equipment", ["own", "equip_best", aid])] }));
            }
            slots.forEach(function(etypeId, idx) {
                var worn = equips[idx], kind = etypeId === 1 ? "weapon" : "armor";
                var btns = [button("Change", ["own", "equip_slot", idx])];
                if (worn) btns.push(button("Remove", ["own", "equip_set", aid, idx, kind, 0]));
                rows.push(row(equipTypeName(etypeId), worn ? clean(worn.name) : "Empty", { buttons: btns }));
            });
            return rows;
        }

        if (partyView === "class" && classesList.length) {
            var topC = [row("Choose class", "", { buttons: [button("Back", ["own", "party_view", "stats"])] })];
            return rows.concat(many(classesList.map(function(cl) {
                var cur = actor._classId === cl.id;
                return {
                    label: clean(cl.name), about: "Class " + cl.id, search: String(cl.id),
                    make: function() { return row(clean(cl.name), "Class " + cl.id, { buttons: [button(cur ? "Current" : "Choose", ["own", "actor_class", aid, cl.id], cur)] }); }
                };
            }), "Type a class name", topC));
        }

        // Default: actor stats view
        rows.push(valueRow("Name", ["actor", aid, "name"], "", { noLock: true }));
        rows.push(valueRow("Nickname", ["actor", aid, "nickname"], "", { noLock: true }));
        if (classesList.length > 1 && typeof actor.changeClass === "function") {
            var curClass = list(named("$dataClasses"))[actor._classId];
            rows.push(row("Class", curClass ? clean(curClass.name) : "-", { buttons: [button("Change", ["own", "party_view", "class"])] }));
        }
        var maxLv = typeof actor.maxLevel === "function" ? actor.maxLevel() : 99;
        var maxTp = typeof actor.maxTp === "function" ? actor.maxTp() : 100;
        rows.push(valueRow("Level", ["actor", aid, "level"], "", { low: 1, high: maxLv, add: [-1, 1] }));
        rows.push(valueRow("Experience", ["actor", aid, "exp"], "", { low: 0, high: 99999999, add: [100, 1000] }));
        rows.push(valueRow("HP", ["actor", aid, "hp"], "", { low: 0, high: Math.max(actor.mhp || 999999, 999999), add: [10, 100] }));
        rows.push(valueRow("MP", ["actor", aid, "mp"], "", { low: 0, high: Math.max(actor.mmp || 999999, 999999), add: [10, 100] }));
        rows.push(valueRow("TP", ["actor", aid, "tp"], "", { low: 0, high: maxTp, add: [25, 100] }));
        PARAMS.forEach(function(key) {
            rows.push(valueRow(LABELS[key], ["actor", aid, key], "", { low: key === "mhp" ? 1 : 0, high: 999999, add: [10] }));
        });
        return rows;
    }

    function pageItems() {
        if (!inPlay()) return [row("Start or load a game first", "Items are ready once a game has started.", { kind: "dim" })];
        var gp = named("$gameParty");
        var hasItems = dataEntries("$dataItems").length > 0;
        var hasWeapons = dataEntries("$dataWeapons").length > 0;
        var hasArmors = dataEntries("$dataArmors").length > 0;
        if (!hasItems && !hasWeapons && !hasArmors) {
            return [row("This game has no items, weapons or armor", "", { kind: "dim" })];
        }
        var catBtns = [button("All", ["own", "items_cat", "all"], itemsCat === "all")];
        if (hasItems) catBtns.push(button("Items", ["own", "items_cat", "item"], itemsCat === "item"));
        if (hasWeapons) catBtns.push(button("Weapons", ["own", "items_cat", "weapon"], itemsCat === "weapon"));
        if (hasArmors) catBtns.push(button("Armor", ["own", "items_cat", "armor"], itemsCat === "armor"));

        var top = [
            row("Show", "", { buttons: catBtns }),
            row("Bag filter", "Key items are marked and never added by Get everything.", {
                buttons: [
                    button("All", ["own", "items_owned", false], !itemsOwned),
                    button("Only owned", ["own", "items_owned", true], itemsOwned),
                    button("Get everything", ["own", "items_all"], false, "Add regular items, weapons and armor? Key items are left out.")
                ]
            })
        ];
        var all = [];
        Object.keys(THINGS).forEach(function(kind) {
            if (itemsCat !== "all" && itemsCat !== kind) return;
            var some = dataEntries(THINGS[kind]).filter(function(one) { return !itemsOwned || gp.numItems(one) > 0; });
            if (!some.length) return;
            all.push({ head: true, label: kind === "item" ? "Items" : kind === "weapon" ? "Weapons" : "Armor" });
            some.forEach(function(one) {
                var key = kind === "item" && isKeyItem(one);
                var desc = clean(one.description || "");
                var about = key ? (desc ? "Key item | " + desc : "Key item") : desc;
                var cap = maxItems(one);
                var how = { label: clean(one.name), low: 0, high: Math.max(cap, 9999) };
                all.push({
                    label: clean(one.name), about: about, search: String(one.id) + (key ? " key item" : ""),
                    path: [kind, one.id], low: 0, high: Math.max(cap, 9999), add: [-1, 1, 10],
                    extra: [button("Most", ["set", [kind, one.id], how, cap])]
                });
            });
        });
        return many(filter ? all.filter(function(i) { return !i.head; }) : all, "Type an item name", top);
    }

    function pageMap() {
        if (!inPlay()) return [row("Start or load a game first", "Map tools are ready once a game has started.", { kind: "dim" })];
        var gm = named("$gameMap"), gp = named("$gamePlayer");
        if (!gm || !gp) return [row("No map is loaded right now", "", { kind: "dim" })];

        var infos = list(named("$dataMapInfos")).filter(function(m) { return m && m.id; });
        var events = typeof gm.events === "function" ? list(gm.events()).filter(function(e) { return !!e; }) : [];
        var nav = [button("Controls", ["own", "map_view", "controls"], mapView === "controls")];
        if (infos.length) nav.push(button("Maps (" + infos.length + ")", ["own", "map_view", "maps"], mapView === "maps"));
        nav.push(button("Events (" + events.length + ")", ["own", "map_view", "events"], mapView === "events"));
        var rows = [row("Map sections", "", { buttons: nav })];

        if (mapView === "maps" && infos.length) {
            var topM = [row("Teleport to map", "Lands on a passable tile. Undo takes you back.", { kind: "dim" })];
            return rows.concat(many(infos.map(function(m) {
                var here = gm.mapId() === m.id;
                return {
                    label: clean(m.name || ("Map " + m.id)), about: "Map " + m.id + (here ? " (here)" : ""), search: String(m.id),
                    make: function() { return row(clean(m.name || ("Map " + m.id)), "Map " + m.id + (here ? " (here)" : ""), { buttons: [button("Teleport", ["own", "teleport", m.id], here)] }); }
                };
            }), "Type a map name or number", topM));
        }

        if (mapView === "events") {
            if (!events.length) {
                rows.push(row("No events on this map", "", { kind: "dim" }));
                return rows;
            }
            return rows.concat(many(events.map(function(ev) {
                var evName = (ev.event && ev.event() && ev.event().name) ? clean(ev.event().name) : ("Event " + ev.eventId());
                var sub = "Event " + ev.eventId() + " (" + ev.x + ", " + ev.y + ")";
                return {
                    label: evName, about: sub, search: String(ev.eventId()),
                    make: function() { return row(evName, sub, { buttons: [button("Go next to it", ["own", "event_goto", ev.eventId()])] }); }
                };
            }), "Type an event name or number"));
        }

        // Default: controls view
        var mapId = gm.mapId ? gm.mapId() : 0;
        rows.push(row("Where you are", mapId ? (mapNameOf(mapId) + " | Map " + mapId + ", X " + gp.x + ", Y " + gp.y) : "Not on a map", { kind: "head" }));
        rows.push(rule("Walk through walls", "walls", "Do not save inside a wall"));
        rows.push(valueRow("Walking speed", ["$gamePlayer", "_moveSpeed"], "Normal is 4", { low: 1, high: 8, add: [-1, 1] }));
        rows.push(rule("Always run", "dash", "Move fast without holding Shift"));
        rows.push(rule("No surprise battles", "calm", "Battles that belong to the story still come"));
        rows.push(row("Remembered places", "Save spots to return to later in this session", { buttons: [button("Remember here", ["own", "here"])] }));
        places.forEach(function(pl, idx) {
            rows.push(row(pl.name, "Map " + pl.mapId, { buttons: [button("Go", ["own", "there", idx]), button("Remove", ["own", "forget_place", idx])] }));
        });
        return rows;
    }

    function pageBattle() {
        if (!inPlay()) return [row("Start or load a game first", "Battle tools are ready once a game has started.", { kind: "dim" })];
        var enemiesDb = dataEntries("$dataEnemies");
        var inBattle = named("$gameParty") && typeof $gameParty.inBattle === "function" && $gameParty.inBattle();
        if (!enemiesDb.length && !inBattle) {
            return [row("This game has no battles", "No enemies were found in the database.", { kind: "dim" })];
        }
        var rows = [];
        if (inBattle) {
            rows.push(row("Battle actions", "Win or leave this battle right away.", {
                buttons: [button("Win this battle", ["own", "win"]), button("Escape", ["own", "escape"])]
            }));
            var troop = named("$gameTroop"), members = troop ? list(troop.members()) : [];
            var statesList = dataEntries("$dataStates");
            if (enemyStateIdx >= 0 && members[enemyStateIdx] && statesList.length) {
                var target = members[enemyStateIdx];
                var topEs = [row("States: " + target.name(), "", { buttons: [button("Back", ["own", "enemy_states", -1])] })];
                return rows.concat(many(statesList.map(function(st) {
                    var on = typeof target.isStateAffected === "function" ? target.isStateAffected(st.id) : list(target._states).indexOf(st.id) >= 0;
                    return {
                        label: clean(st.name), about: "State " + st.id, search: String(st.id) + (on ? " on" : " off"),
                        make: function() { return row(clean(st.name), "State " + st.id, { buttons: [button(on ? "On" : "Off", ["own", "enemy_state", enemyStateIdx, st.id], on)] }); }
                    };
                }), "Type a state name", topEs));
            }
            if (members.length) {
                rows.push(row("Enemies", "", { kind: "head" }));
                members.forEach(function(en, idx) {
                    var hp = typeof en.hp === "number" ? en.hp : en._hp;
                    var mhp = en.mhp || Math.max(hp, 1);
                    var how = { label: en.name() + " HP", low: 0, high: mhp };
                    var extra = [button("1 HP", ["set", ["enemy", idx, "hp"], how, 1])];
                    if (statesList.length) extra.push(button("States", ["own", "enemy_states", idx]));
                    rows.push(valueRow(en.name(), ["enemy", idx, "hp"], "Max HP " + mhp, { low: 0, high: mhp, add: [-100, -10] }, extra));
                });
            }
        } else {
            rows.push(row("Not in a battle right now", "The rules below apply to your next battle.", { kind: "dim" }));
        }
        rows.push(row("Battle rules", "", { kind: "head" }));
        rows.push(rule("Full HP, MP and TP each turn", "fullTurn", "Heals the party at the start and end of each turn"));
        rows.push(rule("No damage to the party", "safe", "Party members do not lose HP or MP"));
        rows.push(rule("One hit wins", "onehit", "Any damaging attack from the party defeats an enemy"));
        rows.push(row("Battle experience", "Multiply experience won after battle", {
            buttons: [1, 2, 5, 10].map(function(n) { return button(n + "x", ["own", "reward", "expMult", n], rules.expMult === n); })
        }));
        rows.push(row("Battle gold", "Multiply money won after battle", {
            buttons: [1, 2, 5, 10].map(function(n) { return button(n + "x", ["own", "reward", "goldMult", n], rules.goldMult === n); })
        }));
        rows.push(row("Battle drops", "Multiply enemy item drops after battle", {
            buttons: [1, 2, 5, 10].map(function(n) { return button(n + "x", ["own", "reward", "dropMult", n], rules.dropMult === n); })
        }));
        return rows;
    }

    function pageGame() {
        var rows = [
            row("Speed of the game", "Also makes scenes and battles faster", { buttons: [1, 2, 3, 5].map(function(n) { return button(n + "x", ["own", "speed", n], rules.speed === n); }) }),
            rule("Show texts at once", "fast", "Without writing them letter by letter"),
            rule("Skip talks", "skip", "Until the next choice"),
            rule("The menu and saving always work", "menu", "Also where the game has turned them off. Do not save in the middle of a scene."),
            row("Save", "", { buttons: [button("Save now", ["own", "save"])] })
        ];

        var am = named("AudioManager");
        if (am && typeof am.bgmVolume === "number") {
            rows.push(row("Volume", "", { kind: "head" }));
            var allMuted = Object.keys(VOLUMES).every(function(k) { return am[VOLUMES[k]] === 0; });
            rows.push(row("All sound", "", { buttons: [button(allMuted ? "Restore volume" : "Mute all", ["own", "volume_mute"], allMuted)] }));
            Object.keys(VOLUMES).forEach(function(k) {
                if (typeof am[VOLUMES[k]] === "number") {
                    rows.push(valueRow(VOLUME_LABELS[k], ["volume", k], "", { low: 0, high: 100, add: [-10, 10], noLock: true }));
                }
            });
        } else {
            rows.push(row("Volume controls are not available here", "", { kind: "dim" }));
        }

        if (!inPlay()) {
            rows.push(row("Start or load a game to edit counters", "", { kind: "dim" }));
            return rows;
        }
        var ds = named("$dataSystem"), mg = maxGold(), unit = ds && ds.currencyUnit ? ds.currencyUnit : "Gold";
        var goldHow = { label: "Money", low: 0, high: mg };
        rows.push(row("Money and counters", "", { kind: "head" }));
        rows.push(valueRow("Money", ["gold"], unit + " (max " + mg + ")", { low: 0, high: mg, add: [-100, 100, 1000] }, [button("Most", ["set", ["gold"], goldHow, mg])]));
        rows.push(valueRow("Steps", ["counter", "steps"], "", { low: 0, high: 99999999, add: [-100, 100] }));
        rows.push(valueRow("Play time", ["counter", "playtime"], formatSeconds(read(["counter", "playtime"], 0)) + " (seconds)", { low: 0, high: 3599999, add: [-60, 60, 3600] }));
        var gt = named("$gameTimer");
        if (gt) {
            var working = typeof gt.isWorking === "function" ? gt.isWorking() : !!gt._working;
            var sec = typeof gt.seconds === "function" ? gt.seconds() : Math.floor((gt._frames || 0) / 60);
            rows.push(row("Timer", working ? (sec + " s running") : "Stopped", {
                value: working ? formatSeconds(sec) : "Off",
                buttons: [button("Stop", ["own", "timer_stop"]), button("-30 s", ["own", "timer_add", -30]), button("+30 s", ["own", "timer_add", 30]), button("+60 s", ["own", "timer_add", 60])]
            }));
        }
        rows.push(valueRow("Saves", ["counter", "saves"], "", { low: 0, high: 999999, add: [-1, 1] }));
        rows.push(valueRow("Battles", ["counter", "battles"], "", { low: 0, high: 999999, add: [-1, 1] }));
        return rows;
    }

    function pageValues() {
        if (!inPlay()) return [row("Start or load a game first", "Variables are ready once a game has started.", { kind: "dim" })];
        var vars = list(named("$dataSystem").variables), now = Date.now();
        var top = [
            row("Story variables can break quests or scenes. Save first.", "", { kind: "dim" }),
            row("Show", "", {
                buttons: [
                    button("Named", ["own", "vars_recent", false], !varsRecent),
                    button("Changed recently", ["own", "vars_recent", true], varsRecent)
                ]
            })
        ];
        var items = [];
        if (varsRecent) {
            Object.keys(recentVars).forEach(function(idStr) {
                var ts = recentVars[idStr], id = Number(idStr);
                if (now - ts > RECENT_MS) return;
                var ago = Math.max(0, Math.round((now - ts) / 1000));
                items.push({
                    label: vars[id] || ("Variable " + id),
                    about: "Variable " + id + " | changed " + ago + "s ago",
                    search: String(id), path: ["variable", id], add: [1], ts: ts
                });
            });
            items.sort(function(a, b) { return b.ts - a.ts; });
        } else {
            for (var i = 1; i < vars.length; i++) {
                if (!vars[i]) continue;
                items.push({ label: vars[i], about: "Variable " + i, search: String(i), path: ["variable", i], add: [1] });
            }
        }
        return many(items, "Type a name, number or value", top);
    }

    function pageSwitches() {
        if (!inPlay()) return [row("Start or load a game first", "Switches are ready once a game has started.", { kind: "dim" })];
        var sws = list(named("$dataSystem").switches), now = Date.now();
        var top = [
            row("Story switches can break quests or scenes. Save first.", "", { kind: "dim" }),
            row("Show", "", {
                buttons: [
                    button("Named", ["own", "switches_view", "list"], switchesView === "list"),
                    button("Changed recently", ["own", "switches_view", "recent"], switchesView === "recent"),
                    button("Map self switches", ["own", "switches_view", "self"], switchesView === "self")
                ]
            })
        ];
        if (switchesView === "self") {
            var gm = named("$gameMap"), gss = named("$gameSelfSwitches");
            if (!gm || !gss) return top.concat([row("No map is loaded right now", "", { kind: "dim" })]);
            var mapId = gm.mapId ? gm.mapId() : 0;
            var events = typeof gm.events === "function" ? list(gm.events()).filter(function(e) { return !!e; }) : [];
            if (!events.length) return top.concat([row("No events on this map", "", { kind: "dim" })]);
            var letters = ["A", "B", "C", "D"];
            return many(events.map(function(ev) {
                var evId = ev.eventId(), evName = (ev.event && ev.event() && ev.event().name) ? clean(ev.event().name) : ("Event " + evId);
                var active = letters.filter(function(ch) { return gss.value([mapId, evId, ch]); });
                return {
                    label: evName, about: "Event " + evId + " (" + ev.x + ", " + ev.y + ")",
                    search: String(evId) + (active.length ? " on " + active.join(" ") : " off"),
                    make: function() {
                        return row(evName, "Event " + evId + " (" + ev.x + ", " + ev.y + ")", {
                            buttons: letters.map(function(ch) {
                                var on = !!gss.value([mapId, evId, ch]);
                                return button(ch, ["flip", ["selfSwitch", mapId, evId, ch], { label: evName + " (" + ch + ")" }], on);
                            })
                        });
                    }
                };
            }), "Type an event name or number", top);
        }
        var items = [];
        if (switchesView === "recent") {
            Object.keys(recentSwitches).forEach(function(idStr) {
                var ts = recentSwitches[idStr], id = Number(idStr);
                if (now - ts > RECENT_MS) return;
                var ago = Math.max(0, Math.round((now - ts) / 1000));
                items.push({
                    label: sws[id] || ("Switch " + id),
                    about: "Switch " + id + " | changed " + ago + "s ago",
                    search: String(id), path: ["switch", id], ts: ts
                });
            });
            items.sort(function(a, b) { return b.ts - a.ts; });
        } else {
            for (var i = 1; i < sws.length; i++) {
                if (!sws[i]) continue;
                items.push({ label: sws[i], about: "Switch " + i, search: String(i), path: ["switch", i] });
            }
        }
        return many(items, "Type a name, number or value", top);
    }

    var PAGES = {
        party: ["Party", pageParty],
        items: ["Items", pageItems],
        map: ["Map", pageMap],
        battle: ["Battle", pageBattle],
        game: ["Game", pageGame],
        values: ["Values", pageValues],
        switches: ["Switches", pageSwitches],
        search: ["Search", function() {
            if (!inPlay()) return [row("Start or load a game first", "Search is ready once a game has started.", { kind: "dim" })];
            var rows = [row("Search", "A name such as money, a word, or the number you see in the game", { value: query, entry: [["search"], query, "text"] })];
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
            if (!dataReady()) rows = [row("The game is still loading", "", { kind: "dim" })];
            else rows = parts[0] === "i" ? (game() ? imported(editors[parts[1]], Number(parts[2])) : [row("Start or load a game first", "", { kind: "dim" })]) : PAGES[tab][1]();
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
            if (named("$gameMap") && typeof $gameMap.requestRefresh === "function") $gameMap.requestRefresh();
            if (named("$gameParty") && typeof $gameParty.members === "function") {
                list($gameParty.members()).forEach(function(one) { if (one && typeof one.refresh === "function") one.refresh(); });
            }
        } catch (e) { /* in the menu before a game */ }
    }

    // Talk ---------------------------------------------------------------------------------------------

    var past = [], speech = [], hear = false, last = "", forced = false;

    function talking() { return !!(named("$gameMessage") && $gameMessage.hasText()); }
    function messageWindow() { return named("SceneManager") && SceneManager._scene && SceneManager._scene._messageWindow || null; }

    function scroller() { return named("SceneManager") && SceneManager._scene && SceneManager._scene._scrollTextWindow || null; }

    /** The words without the signs for colors, pictures and pauses. */
    function clean(words) {
        words = text(words);
        var win = messageWindow(), wb = named("Window_Base");
        try { if (wb) words = wb.prototype.convertEscapeCharacters.call(win || Object.create(wb.prototype), words); } catch (e) { words = words.replace(/\\/g, "\x1b"); }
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
        if (talking() && $gameMessage.scrollMode && $gameMessage.scrollMode() && scroller()) { scroller().terminateMessage(); return true; }
        if (!win || !talking() || win.isAnySubWindowActive && win.isAnySubWindowActive()) return false;
        forced = true;
        return true;
    }

    // Into the engine ----------------------------------------------------------------------------------

    var wrapped = {};
    function wrap(owner, name, key, make) {
        if (!owner || typeof owner[name] !== "function" || wrapped[key]) return;
        wrapped[key] = true;
        owner[name] = make(owner[name]);
    }
    function protoOf(clsName) {
        var cls = named(clsName);
        return cls && cls.prototype || null;
    }

    // Show Text and Show Scrolling Text
    ["command101", "command105"].forEach(function(name) {
        wrap(protoOf("Game_Interpreter"), name, "GI." + name, function(old) {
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
    wrap(protoOf("Window_Message"), "isTriggered", "WM.isTriggered", function(old) {
        return function() {
            if (forced || rules.skip) { forced = false; return true; }
            return old.apply(this, arguments);
        };
    });
    wrap(protoOf("Window_Message"), "updateShowFast", "WM.updateShowFast", function(old) {
        return function() { old.apply(this, arguments); if (rules.fast || rules.skip) this._showFast = true; };
    });

    /** What a lock or a switch of an editor says a variable has to be. An event often looks at it right after it has set it. */
    function held(p, value) {
        var key = JSON.stringify(p);
        if (locks[key]) return locks[key].value;
        Object.keys(running).forEach(function(label) {
            list(running[label].item.keep).forEach(function(one) { if (one[0] === "set" && simple(one[2]) && JSON.stringify(one[1]) === key) value = one[2]; });
        });
        return value;
    }
    wrap(protoOf("Game_Variables"), "setValue", "GV.setValue", function(old) {
        return function(id, value) {
            var before = this.value(id), finalVal = held(["variable", id], value);
            if (!editing && finalVal !== before) recentVars[id] = Date.now();
            return old.call(this, id, finalVal);
        };
    });
    wrap(protoOf("Game_Switches"), "setValue", "GS.setValue", function(old) {
        return function(id, value) {
            var before = this.value(id), finalVal = held(["switch", id], value);
            if (!editing && !!finalVal !== !!before) recentSwitches[id] = Date.now();
            return old.call(this, id, finalVal);
        };
    });
    wrap(protoOf("Game_SelfSwitches"), "setValue", "GSS.setValue", function(old) {
        return function(key, value) {
            var before = this.value(key);
            if (!editing && !!value !== !!before && Array.isArray(key)) recentSelf[key.join(",")] = Date.now();
            return old.call(this, key, value);
        };
    });

    // Walk through walls (never mutates _through; off without a trace)
    wrap(protoOf("Game_Player"), "isThrough", "GP.isThrough", function(old) {
        return function() { return rules.walls ? true : old.apply(this, arguments); };
    });
    // Always run (never mutates ConfigManager.alwaysDash; off without a trace)
    wrap(protoOf("Game_Player"), "isDashing", "GP.isDashing", function(old) {
        return function() {
            if (!rules.dash) return old.apply(this, arguments);
            try { return (!this.isInVehicle || !this.isInVehicle()) && (!this.canMove || this.canMove()); } catch (e) { return old.apply(this, arguments); }
        };
    });
    wrap(protoOf("Game_Player"), "isDashButtonPressed", "GP.isDashButtonPressed", function(old) {
        return function() { return rules.dash ? true : old.apply(this, arguments); };
    });
    // No random encounters (MZ uses canEncounter; MV uses executeEncounter)
    wrap(protoOf("Game_Player"), "canEncounter", "GP.canEncounter", function(old) {
        return function() { return !rules.calm && old.apply(this, arguments); };
    });
    wrap(protoOf("Game_Player"), "executeEncounter", "GP.executeEncounter", function(old) {
        return function() { return rules.calm ? false : old.apply(this, arguments); };
    });

    // Save and menu always allowed (never mutates $gameSystem; off without a trace)
    wrap(protoOf("Game_System"), "isSaveEnabled", "GSys.isSaveEnabled", function(old) {
        return function() { return rules.menu ? true : old.apply(this, arguments); };
    });
    wrap(protoOf("Game_System"), "isMenuEnabled", "GSys.isMenuEnabled", function(old) {
        return function() { return rules.menu ? true : old.apply(this, arguments); };
    });

    // Battle rules: no damage to party, one hit wins, full HP/MP/TP each turn, rewards
    ["setHp", "setMp"].forEach(function(name) {
        wrap(protoOf("Game_BattlerBase"), name, "GBB." + name, function(old) {
            return function(n) {
                if (rules.safe && !editing && this.isActor && this.isActor()) {
                    var cur = name === "setHp" ? this._hp : this._mp;
                    if (typeof cur === "number") n = Math.max(n, cur);
                }
                return old.call(this, n);
            };
        });
    });
    wrap(protoOf("Game_Action"), "executeHpDamage", "GA.executeHpDamage", function(old) {
        return function(target, value) {
            try {
                if (rules.safe && target && target.isActor && target.isActor() && value > 0) value = 0;
                else if (rules.onehit && target && target.isEnemy && target.isEnemy() && this.subject && this.subject() && this.subject().isActor && this.subject().isActor() && (!this.isDamage || this.isDamage())) {
                    value = Math.max(value, target.hp || target.mhp || 1);
                }
            } catch (e) { /* keep original value */ }
            return old.call(this, target, value);
        };
    });
    wrap(protoOf("Game_Action"), "executeMpDamage", "GA.executeMpDamage", function(old) {
        return function(target, value) {
            try {
                if (rules.safe && target && target.isActor && target.isActor() && value > 0) value = 0;
            } catch (e) { /* keep original value */ }
            return old.call(this, target, value);
        };
    });
    wrap(named("BattleManager"), "startTurn", "BM.startTurn", function(old) {
        return function() {
            if (rules.fullTurn && game()) {
                try { list($gameParty.battleMembers ? $gameParty.battleMembers() : $gameParty.members()).forEach(fillActorVitals); } catch (e) { /* ignore */ }
            }
            return old.apply(this, arguments);
        };
    });
    wrap(protoOf("Game_Battler"), "onTurnEnd", "GB.onTurnEnd", function(old) {
        return function() {
            var out = old.apply(this, arguments);
            if (rules.fullTurn && this.isActor && this.isActor()) {
                try { fillActorVitals(this); } catch (e) { /* ignore */ }
            }
            return out;
        };
    });
    wrap(named("BattleManager"), "makeRewards", "BM.makeRewards", function(old) {
        return function() {
            var out = old.apply(this, arguments);
            if (this._rewards) {
                if (rules.expMult > 1 && typeof this._rewards.exp === "number") this._rewards.exp = Math.round(this._rewards.exp * rules.expMult);
                if (rules.goldMult > 1 && typeof this._rewards.gold === "number") this._rewards.gold = Math.round(this._rewards.gold * rules.goldMult);
            }
            return out;
        };
    });
    wrap(protoOf("Game_Enemy"), "makeDropItems", "GE.makeDropItems", function(old) {
        return function() {
            var out = old.apply(this, arguments);
            if (rules.dropMult > 1 && Array.isArray(out)) {
                var extra = out.slice();
                for (var i = 1; i < rules.dropMult; i++) {
                    var more = old.apply(this, arguments);
                    if (Array.isArray(more)) extra = extra.concat(more);
                }
                return extra;
            }
            return out;
        };
    });

    // Safe teleport fallback landing if map JSON could not be read before transfer
    wrap(protoOf("Scene_Map"), "onMapLoaded", "SM.onMapLoaded", function(old) {
        return function() {
            var out = old.apply(this, arguments);
            if (pendingLand && named("$gameMap") && $gameMap.mapId() === pendingLand.mapId) {
                var land = pendingLand;
                pendingLand = null;
                try {
                    var spot = findPassableLive($gameMap);
                    if (spot) $gamePlayer.locate(spot[0], spot[1]);
                    else $gamePlayer.reserveTransfer(land.from[0], land.from[1], land.from[2], land.from[3], 0);
                } catch (e) { /* ignore */ }
            }
            return out;
        };
    });

    // Clear per-save locks and undo history when starting or loading a game
    wrap(named("DataManager"), "setupNewGame", "DM.setupNewGame", function(old) {
        return function() { resetSessionState(); return old.apply(this, arguments); };
    });
    wrap(named("DataManager"), "extractSaveContents", "DM.extractSaveContents", function(old) {
        return function() { resetSessionState(); return old.apply(this, arguments); };
    });

    // Speed & background activity
    wrap(named("SceneManager"), "updateScene", "ScM.updateScene", function(old) {
        return function() {
            for (var i = 1; i < rules.speed; i++) {
                old.apply(this, arguments);
                // Or one press of a key would count several times.
                if (named("Input")) Input.update();
                if (named("TouchInput")) TouchInput.update();
                if (this.isSceneChanging && this.isSceneChanging()) return;
            }
            old.apply(this, arguments);
        };
    });
    // MZ stands still while the panel is in front.
    wrap(named("SceneManager"), "isGameActive", "ScM.isGameActive", function(old) {
        return function() { return Date.now() < awake || old.apply(this, arguments); };
    });

    var ticks = 0;
    function tick() {
        ticks++;
        if (!game()) return;
        try {
            Object.keys(locks).forEach(function(key) { var one = locks[key], now = read(one.path); if (now !== null && now !== one.value) set(one.path, one.value); });
            if (rules.skip && talking() && $gameMessage.scrollMode && $gameMessage.scrollMode()) next();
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

    var session = String(Date.now()), socket = null, waiting = allocBuf(0), results = [], told = null, awake = 0, errors = 0;

    function about() {
        var utils = named("Utils");
        return {
            session: session, connector: VERSION, pid: process.ppid || 0, folder: path.dirname(process.execPath), running: true, ticks: ticks, editor: null,
            name: dataReady() ? text($dataSystem.gameTitle) : "", saves: path.join(base, "save"),
            renpy: "RPG Maker " + (utils ? utils.RPGMAKER_NAME + " " + utils.RPGMAKER_VERSION : ""), game: ""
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
        var body = toBuf(JSON.stringify(report)), size = allocBuf(4);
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
