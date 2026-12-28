// node tests/maker/test.js: plays the app at the pipe for the plugin, in stand-ins for MZ, MV and minimal engines.
const net = require("net"), vm = require("vm"), fs = require("fs"), path = require("path"), assert = require("assert");
const pluginSrc = fs.readFileSync(path.join(__dirname, "../../maker/RenpyTools.js"), "utf8");
const wait = ms => new Promise(r => setTimeout(r, ms));

function startHarness(pipeSuffix, world) {
  let next = 0, last = null;
  const todo = [], answers = {}, speech = [];
  const server = net.createServer(s => {
    let d = Buffer.alloc(0);
    s.on("error", () => { });
    s.on("data", more => {
      d = Buffer.concat([d, more]);
      while (d.length >= 4) {
        const len = d.readInt32LE(0);
        if (d.length < 4 + len) return;
        last = JSON.parse(d.slice(4, 4 + len).toString());
        d = d.slice(4 + len);
        last.results.forEach(r => answers[r.id] = r);
        speech.push(...last.speech);
        const b = Buffer.from(JSON.stringify({ commands: todo.splice(0), pause: 0.02 })), n = Buffer.alloc(4);
        n.writeInt32LE(b.length);
        s.write(Buffer.concat([n, b]));
      }
    });
  });
  const env = Object.assign({}, process.env, { RENPYTOOLS_PIPE: pipeSuffix });
  world.process = Object.assign(Object.create(process), {
    env,
    mainModule: { filename: world.__mainFile || path.join(__dirname, "index.html") },
    execPath: path.join(__dirname, "Game.exe")
  });
  world.global = world;
  world.require = require;
  world.Buffer = Buffer;
  world.setTimeout = setTimeout;
  world.setInterval = setInterval;
  world.console = { log() { } };
  world.window = {};
  return new Promise((resolve, reject) => {
    server.listen("\\\\.\\pipe\\renpytools" + pipeSuffix, async () => {
      try {
        vm.runInNewContext(pluginSrc, world);
        while (!last) await wait(5);
        const ask = async (op, ...args) => {
          const id = String(++next);
          todo.push({ id, op, args });
          while (!answers[id]) await wait(5);
          if (!answers[id].ok) throw new Error(answers[id].value);
          return answers[id].value;
        };
        const panel = (...does) => ask("panel", does);
        const row = (p, label) => p.rows.find(i => i.label === label);
        const press = (p, label, n = 0) => {
          const r = row(p, label);
          assert(r, "Missing row: " + label);
          assert(r.buttons[n], "Missing button " + n + " on row: " + label);
          return panel(...r.buttons[n].do);
        };
        const pressLabel = (p, rowLabel, btnLabel) => {
          const r = row(p, rowLabel);
          assert(r, "Missing row: " + rowLabel);
          const b = r.buttons.find(x => x.label === btnLabel);
          assert(b, "Missing button '" + btnLabel + "' on row '" + rowLabel + "'");
          return panel(...b.do);
        };
        resolve({ server, ask, panel, row, press, pressLabel, speech, getLast: () => last, close: () => server.close() });
      } catch (e) { server.close(); reject(e); }
    }).on("error", reject);
  });
}

// 1. Rich MZ scenario ----------------------------------------------------------------------------------
async function testMZ() {
  class Scene_Title {}
  class Scene_Map { onMapLoaded() { this._loaded = true; } }
  class Scene_Save {}
  class Game_Interpreter {
    setup(list) { this._list = list; this._index = 0; this._waitMode = ""; }
    update() {
      if (!this._list || this._waitMode === "message" && $gameMessage.isBusy()) return;
      this._waitMode = "";
      const now = this._list[this._index];
      if (!now) { this._list = null; return; }
      if (now.code === 101) this.command101(now.parameters);
      this._index++;
    }
    command101(p) {
      $gameMessage.name = p[4];
      while (this._list[this._index + 1] && this._list[this._index + 1].code === 401) $gameMessage._texts.push(this._list[++this._index].parameters[0]);
      this._waitMode = "message";
      return true;
    }
  }
  class Holder { constructor() { this._data = {}; } value(i) { return this._data[i] === undefined ? this.none : this._data[i]; } setValue(i, v) { this._data[i] = v; } }
  class Game_Variables extends Holder { get none() { return 0; } }
  class Game_Switches extends Holder { get none() { return false; } }
  class Game_SelfSwitches {
    constructor() { this._data = {}; }
    value(k) { return !!this._data[k]; }
    setValue(k, v) { if (v) this._data[k] = true; else delete this._data[k]; }
  }
  class Game_System {
    constructor() { this._saveEnabled = false; this._menuEnabled = false; this._saveCount = 3; this._battleCount = 7; this._pluginFlag = true; this._pluginNote = "secret-word"; }
    isSaveEnabled() { return this._saveEnabled; }
    isMenuEnabled() { return this._menuEnabled; }
    saveCount() { return this._saveCount; }
    battleCount() { return this._battleCount; }
    playtime() { return Math.floor(world.Graphics.frameCount / 60); }
  }
  class Game_Timer {
    constructor() { this._frames = 0; this._working = false; }
    start(c) { this._frames = c; this._working = true; }
    stop() { this._working = false; }
    isWorking() { return this._working; }
    seconds() { return Math.floor(this._frames / 60); }
  }
  let encounterPluginCalled = 0;
  class Game_Player {
    constructor() { this._moveSpeed = 4; this._through = false; this._dashing = false; this.x = 2; this.y = 2; this._dir = 2; this.transfers = []; }
    direction() { return this._dir; }
    setDirection(d) { this._dir = d; }
    locate(x, y) { this.x = x; this.y = y; }
    reserveTransfer(m, x, y, d) { this.transfers.push([m, x, y, d]); world.$gameMap._mapId = m; this.x = x; this.y = y; this._dir = d; }
    isThrough() { return this._through; }
    setThrough(v) { this._through = v; }
    isDashing() { return this._dashing; }
    isDashButtonPressed() { return false; }
    canMove() { return true; }
    isInVehicle() { return false; }
    canEncounter() { encounterPluginCalled++; return true; }
    refresh() {}
  }
  class Game_BattlerBase {
    constructor(isAct) { this._isActor = isAct; this._hp = 50; this._mp = 20; this._tp = 10; this.mhp = 100; this.mmp = 50; this._states = []; }
    get hp() { return this._hp; }
    get mp() { return this._mp; }
    get tp() { return this._tp; }
    maxTp() { return 100; }
    setHp(n) { this._hp = Math.max(0, Math.min(this.mhp, n)); }
    setMp(n) { this._mp = Math.max(0, Math.min(this.mmp, n)); }
    setTp(n) { this._tp = Math.max(0, Math.min(100, n)); }
    gainHp(v) { this.setHp(this._hp + v); }
    gainMp(v) { this.setMp(this._mp + v); }
    isActor() { return this._isActor; }
    isEnemy() { return !this._isActor; }
    isStateAffected(id) { return this._states.includes(id); }
    addState(id) { if (!this._states.includes(id)) this._states.push(id); }
    removeState(id) { this._states = this._states.filter(s => s !== id); }
    clearStates() { this._states = []; }
    recoverAll() { this.clearStates(); this._hp = this.mhp; this._mp = this.mmp; }
    refresh() {}
  }
  class Game_Battler extends Game_BattlerBase { onTurnEnd() {} }
  class Game_Actor extends Game_Battler {
    constructor(id, name, classId) {
      super(true);
      this._actorId = id; this._name = name; this._nickname = ""; this._classId = classId;
      this._level = 5; this._exp = { 1: 250, 2: 0 }; this._paramPlus = [0, 0, 0, 0, 0, 0, 0, 0];
      this._skills = [1]; this._equips = [null, null]; this._pluginPower = 777;
    }
    actorId() { return this._actorId; }
    name() { return this._name; }
    nickname() { return this._nickname; }
    setName(n) { this._name = n; }
    setNickname(n) { this._nickname = n; }
    get level() { return this._level; }
    maxLevel() { return 99; }
    currentExp() { return this._exp[this._classId] || 0; }
    changeLevel(lv) { this._level = Math.max(1, Math.min(99, lv)); }
    changeExp(exp) { this._exp[this._classId] = Math.max(0, exp); }
    changeClass(cid, keep) { if (keep) this._exp[cid] = this.currentExp(); this._classId = cid; this.refresh(); }
    param(i) { return (i === 0 ? 100 : i === 1 ? 50 : 10) + this._paramPlus[i]; }
    addParam(i, d) { this._paramPlus[i] += d; if (i === 0) this.mhp = this.param(0); if (i === 1) this.mmp = this.param(1); }
    isLearnedSkill(id) { return this._skills.includes(id); }
    learnSkill(id) { if (!this._skills.includes(id)) this._skills.push(id); }
    forgetSkill(id) { this._skills = this._skills.filter(s => s !== id); }
    equipSlots() { return [1, 2]; }
    equips() { return this._equips; }
    canEquip(it) { return it && it.id !== 2; } // weapon/armor id 2 is disallowed for test
    forceChangeEquip(slot, it) { this._equips[slot] = it; }
    optimizeEquipments() { this._equips[0] = world.$dataWeapons[1]; this._equips[1] = world.$dataArmors[1]; }
  }
  class Game_Enemy extends Game_Battler {
    constructor(name, mhp) { super(false); this._name = name; this.mhp = mhp; this._hp = mhp; }
    name() { return this._name; }
    makeDropItems() { return [world.$dataItems[1]]; }
  }
  class Game_Action {
    constructor(subj, dmg = true) { this._subj = subj; this._dmg = dmg; }
    subject() { return this._subj; }
    isDamage() { return this._dmg; }
    executeHpDamage(target, value) { target.gainHp(-value); return value; }
    executeMpDamage(target, value) { target.gainMp(-value); return value; }
  }
  class Window_Base { convertEscapeCharacters(t) { return t.replace(/\\/g, "\x1b"); } }
  class Window_Message { isTriggered() { return false; } updateShowFast() { } update() { if (this.isTriggered()) this.terminateMessage(); } terminateMessage() { $gameMessage.clear(); } }

  const $gameMessage = { _texts: [], name: "", hasText() { return this._texts.length > 0; }, isBusy() { return this.hasText(); }, clear() { this._texts = []; }, allText() { return this._texts.join("\n"); }, speakerName() { return this.name; }, scrollMode() { return false; } };
  const actors = { 1: new Game_Actor(1, "Hero", 1), 2: new Game_Actor(2, "Mage", 2), 3: new Game_Actor(3, "Scout", 1) };
  const enemies = [new Game_Enemy("Slime", 120)];
  const bagItems = {}, bagWeapons = { 1: 1 }, bagArmors = { 1: 1 };
  const win = new Window_Message();
  const mapScene = new Scene_Map();
  const titleScene = new Scene_Title();
  let sceneUpdates = 0, pushed = [], battleEnded = 0, aborted = 0;

  const world = {
    Scene_Title, Scene_Map, Scene_Save, Game_Interpreter, Game_Variables, Game_Switches, Game_SelfSwitches,
    Game_System, Game_Timer, Game_Player, Game_BattlerBase, Game_Battler, Game_Actor, Game_Enemy, Game_Action,
    Window_Base, Window_Message, $gameMessage,
    Graphics: { frameCount: 3600 },
    AudioManager: { bgmVolume: 80, bgsVolume: 70, meVolume: 60, seVolume: 90 },
    SceneManager: { _scene: titleScene, push(s) { pushed.push(s); }, updateScene() { sceneUpdates++; }, isGameActive() { return false; }, isSceneChanging() { return false; } },
    BattleManager: {
      _rewards: null, _escaped: false,
      startTurn() {},
      checkBattleEnd() { battleEnded++; return true; },
      processAbort() { aborted++; },
      makeRewards() { this._rewards = { gold: 100, exp: 50, items: world.$gameTroop.makeDropItems() }; }
    },
    DataManager: { setupNewGame() {}, extractSaveContents() {} },
    Input: { update() {} }, TouchInput: { update() {} }, Utils: { RPGMAKER_NAME: "MZ", RPGMAKER_VERSION: "1.9.0" },
    $dataSystem: {
      gameTitle: "TestMZ", currencyUnit: "Gems", equipTypes: ["", "Weapon", "Shield"],
      variables: [null, "Day", "", "Score"], switches: [null, "Door", ""]
    },
    $dataActors: [null, { id: 1, name: "Hero" }, { id: 2, name: "Mage" }, { id: 3, name: "Scout" }],
    $dataClasses: [null, { id: 1, name: "Warrior" }, { id: 2, name: "Wizard" }],
    $dataSkills: [null, { id: 1, name: "Slash", description: "Cut" }, { id: 2, name: "Fire", description: "Burn" }],
    $dataStates: [null, { id: 1, name: "Poison" }, { id: 2, name: "Haste" }],
    $dataItems: [null, { id: 1, name: "Apple", itypeId: 1, description: "Food" }, { id: 2, name: "Story Key", itypeId: 2, description: "Plot" }],
    $dataWeapons: [null, { id: 1, name: "Sword", description: "Sharp" }, { id: 2, name: "Banned Axe", description: "No" }],
    $dataArmors: [null, { id: 1, name: "Buckler", etypeId: 2, description: "Light" }],
    $dataEnemies: [null, { id: 1, name: "Slime" }],
    $dataMapInfos: [null, { id: 1, name: "Town" }, { id: 2, name: "Forest" }],
    $gameVariables: new Game_Variables(),
    $gameSwitches: new Game_Switches(),
    $gameSelfSwitches: new Game_SelfSwitches(),
    $gameSystem: new Game_System(),
    $gameTimer: new Game_Timer(),
    $gamePlayer: new Game_Player(),
    $gameTemp: { _pluginText: "temp-val" },
    $gameMap: {
      _mapId: 1, mapId() { return this._mapId; }, width() { return 5; }, height() { return 5; },
      isValid(x, y) { return x >= 0 && y >= 0 && x < 5 && y < 5; },
      isPassable(x, y) { return !(x === 0 && y === 0); },
      eventsXyNt(x, y) { return x === 3 && y === 3 ? [{ isNormalPriority: () => true }] : []; },
      events() { return [{ eventId: () => 1, x: 3, y: 3, isNormalPriority: () => true, event: () => ({ name: "Chest" }) }]; },
      event(id) { return id === 1 ? this.events()[0] : null; },
      requestRefresh() {}, isEventRunning() { return false; }
    },
    $gameTroop: {
      members() { return enemies; },
      aliveMembers() { return enemies.filter(e => e.hp > 0); },
      makeDropItems() { return enemies.reduce((a, e) => a.concat(e.makeDropItems()), []); }
    },
    $gameParty: {
      _gold: 5, _steps: 12, _actors: [1, 2], _inBattle: false, _items: bagItems, _weapons: bagWeapons, _armors: bagArmors,
      _pluginPartyVal: 4242,
      gold() { return this._gold; }, maxGold() { return 50000; },
      gainGold(n) { this._gold = Math.max(0, Math.min(this.maxGold(), this._gold + n)); },
      steps() { return this._steps; }, inBattle() { return this._inBattle; },
      members() { return this._actors.map(id => actors[id]); },
      battleMembers() { return this.members(); },
      addActor(id) { if (!this._actors.includes(id)) this._actors.push(id); },
      removeActor(id) { this._actors = this._actors.filter(x => x !== id); },
      swapOrder(a, b) { const t = this._actors[a]; this._actors[a] = this._actors[b]; this._actors[b] = t; },
      maxItems() { return 99; },
      numItems(it) { return this.itemContainer(it)[it.id] || 0; },
      itemContainer(it) { return it.itypeId ? bagItems : it.etypeId ? bagArmors : bagWeapons; }
    },
    $gameActors: { _data: [null, actors[1], actors[2], actors[3]], actor(id) { return actors[id] || null; } }
  };
  // Cyclic deep object to verify search limits don't hang
  const cyc = { a: 1 }; cyc.self = cyc; world.$gameSystem._cycle = cyc;
  world.$gameVariables._pluginExtra = "var-plugin-str";

  const h = await startHarness("-makertest-mz-" + process.pid, world);
  assert.equal(h.getLast().connector, 2);

  // Title screen opens cleanly; gameplay tabs say start/load, Game volume still works
  let p = await h.panel("tab", "party");
  assert(h.row(p, "Start or load a game first"), "title screen guard on party");
  p = await h.panel("tab", "game");
  assert.equal(h.row(p, "Music volume").value, "80");

  // Switch to map scene
  world.SceneManager._scene = mapScene; mapScene._messageWindow = win;

  // Party: money, heal + undo, reorder/add/remove + undo, stats/name/nickname/class/states/skills/equip
  p = await h.panel("tab", "party");
  assert.equal(h.row(p, "Money").value, "5");
  p = await h.press(p, "Money", 0); assert.equal(world.$gameParty._gold, 105);
  await h.panel("undo"); assert.equal(world.$gameParty._gold, 5);

  actors[1].addState(1);
  p = await h.press(p, "Party", 0); assert.equal(actors[1].hp, 100); assert(!actors[1].isStateAffected(1));
  await h.panel("undo"); assert.equal(actors[1].hp, 50); assert(actors[1].isStateAffected(1));

  // Reorder party + undo
  p = await h.panel("tab", "party");
  p = await h.pressLabel(p, "Hero", "Down"); assert.deepEqual(world.$gameParty._actors, [2, 1]);
  await h.panel("undo"); assert.deepEqual(world.$gameParty._actors, [1, 2]);
  // Add member Scout + undo
  p = await h.pressLabel(await h.panel("tab", "party"), "Add member", "Add member");
  p = await h.pressLabel(p, "Scout", "Add"); assert.deepEqual(world.$gameParty._actors, [1, 2, 3]);
  await h.panel("undo"); assert.deepEqual(world.$gameParty._actors, [1, 2]);
  // Remove Mage + undo
  p = await h.pressLabel(await h.panel("tab", "party"), "Mage", "Remove"); assert.deepEqual(world.$gameParty._actors, [1]);
  // Cannot remove last member
  p = await h.panel("own", "party_remove", 1); assert(p.note.includes("last party member"));
  await h.panel("undo"); assert.deepEqual(world.$gameParty._actors, [1, 2]);

  // Actor stats: name, nickname, level, exp, TP, atk, class + undo
  p = await h.panel("tab", "party");
  p = await h.panel(...h.row(p, "Name").entry[0], "Nova"); assert.equal(actors[1].name(), "Nova");
  p = await h.panel(...h.row(p, "Nickname").entry[0], "Ace"); assert.equal(actors[1].nickname(), "Ace");
  p = await h.panel(...h.row(p, "TP").entry[0], "75"); assert.equal(actors[1].tp, 75);
  p = await h.panel(...h.row(p, "Attack").entry[0], "55"); assert.equal(actors[1].param(2), 55);
  p = await h.pressLabel(p, "Class", "Change");
  p = await h.pressLabel(p, "Wizard", "Choose"); assert.equal(actors[1]._classId, 2);
  await h.panel("undo"); assert.equal(actors[1]._classId, 1);

  // States on/off + clear all + undo
  p = await h.pressLabel(await h.panel("tab", "party"), "Actor sections", "States");
  p = await h.pressLabel(p, "Haste", "Off"); assert(actors[1].isStateAffected(2));
  p = await h.pressLabel(p, "States", "Clear all"); assert.equal(actors[1]._states.length, 0);
  await h.panel("undo"); assert(actors[1].isStateAffected(2));

  // Skills search + learn/forget + undo
  p = await h.pressLabel(p, "Actor sections", "Skills");
  p = await h.panel("find", "fire");
  p = await h.pressLabel(p, "Fire", "Learn"); assert(actors[1].isLearnedSkill(2));
  await h.panel("undo"); assert(!actors[1].isLearnedSkill(2));

  // Equipment: equip allowed, refuse disallowed, best equipment + undo
  p = await h.pressLabel(p, "Actor sections", "Equipment");
  p = await h.pressLabel(p, "Weapon", "Change");
  assert(h.row(p, "Sword"), "allowed weapon shown");
  assert(!h.row(p, "Banned Axe"), "disallowed weapon hidden");
  p = await h.pressLabel(p, "Sword", "Equip"); assert.equal(actors[1].equips()[0].id, 1);
  p = await h.panel("own", "equip_set", 1, 0, "weapon", 2); assert(p.note.includes("cannot equip"));
  await h.panel("undo"); assert.equal(actors[1].equips()[0], null);
  p = await h.pressLabel(await h.panel("own", "party_view", "equip"), "Best equipment", "Best equipment");
  assert.equal(actors[1].equips()[0].id, 1); assert.equal(actors[1].equips()[1].id, 1);
  await h.panel("undo"); assert.equal(actors[1].equips()[0], null);

  // Items: -1/+1/+10/Most, key item marked and skipped by Get everything, only owned filter
  p = await h.panel("tab", "items");
  assert(h.row(p, "Story Key").sub.includes("Key item"), "key item marked");
  p = await h.panel(...h.row(p, "Apple").entry[0], "7"); assert.equal(bagItems[1], 7);
  assert.equal((await h.panel(...h.row(p, "Apple").entry[0], "x")).note, "Type a number.");
  p = await h.pressLabel(p, "Apple", "Most"); assert.equal(bagItems[1], 99);
  p = await h.pressLabel(p, "Bag filter", "Get everything");
  assert.equal(bagItems[2] || 0, 0, "key item skipped by get everything");
  assert.equal(bagWeapons[2], 1, "weapon added by get everything");
  await h.panel("undo"); assert.equal(bagWeapons[2] || 0, 0);
  p = await h.pressLabel(p, "Bag filter", "Only owned");
  assert(!h.row(p, "Story Key"), "unowned key item hidden");

  // Money & counters + volume + game controls
  p = await h.panel("tab", "game");
  p = await h.pressLabel(p, "Money", "Most"); assert.equal(world.$gameParty._gold, 50000);
  p = await h.panel(...h.row(p, "Steps").entry[0], "400"); assert.equal(world.$gameParty._steps, 400);
  p = await h.panel(...h.row(p, "Play time").entry[0], "120"); assert.equal(world.Graphics.frameCount, 7200);
  p = await h.pressLabel(p, "Timer", "+30 s"); assert(world.$gameTimer.isWorking()); assert.equal(world.$gameTimer.seconds(), 30);
  p = await h.pressLabel(p, "Timer", "Stop"); assert(!world.$gameTimer.isWorking());
  await h.panel("undo"); assert(world.$gameTimer.isWorking());
  p = await h.panel(...h.row(p, "Saves").entry[0], "9"); assert.equal(world.$gameSystem._saveCount, 9);
  p = await h.panel(...h.row(p, "Battles").entry[0], "15"); assert.equal(world.$gameSystem._battleCount, 15);
  // Save/menu rule wraps without mutating _saveEnabled/_menuEnabled
  assert.equal(world.$gameSystem.isSaveEnabled(), false);
  p = await h.pressLabel(p, "The menu and saving always work", "Off");
  assert.equal(world.$gameSystem.isSaveEnabled(), true);
  assert.equal(world.$gameSystem.isMenuEnabled(), true);
  assert.equal(world.$gameSystem._saveEnabled, false, "no save mutation");
  p = await h.pressLabel(p, "The menu and saving always work", "On");
  assert.equal(world.$gameSystem.isSaveEnabled(), false, "off without trace");
  // Save now + Speed + Volume
  p = await h.pressLabel(p, "Save", "Save now"); assert.equal(pushed[pushed.length - 1], Scene_Save);
  p = await h.pressLabel(p, "Speed of the game", "3x");
  sceneUpdates = 0; world.SceneManager.updateScene(); assert.equal(sceneUpdates, 3);
  p = await h.pressLabel(p, "Speed of the game", "1x");
  p = await h.pressLabel(p, "All sound", "Mute all"); assert.equal(world.AudioManager.bgmVolume, 0);
  await h.panel("undo"); assert.equal(world.AudioManager.bgmVolume, 80);

  // Variables & Switches: lock, search by number/value, changed recently (unnamed too!), self switches
  p = await h.panel("tab", "values");
  assert(p.rows[0].label.includes("Story variables"), "warning shown");
  p = await h.press(p, "Day", 1); world.$gameVariables.setValue(1, 9); assert.equal(world.$gameVariables.value(1), 0, "lock holds");
  p = await h.press(p, "Day", 0); assert.equal(world.$gameVariables.value(1), 1, "moves with change");
  await h.press(p, "Day", 1); world.$gameVariables.setValue(1, 9); assert.equal(world.$gameVariables.value(1), 9);
  // Unnamed variable #2 changed by game -> appears in Changed recently
  world.$gameVariables.setValue(2, 555);
  p = await h.pressLabel(await h.panel("tab", "values"), "Show", "Changed recently");
  assert(h.row(p, "Variable 2"), "unnamed changed variable appears");
  // Search by value in values tab
  p = await h.panel("tab", "values");
  p = await h.pressLabel(p, "Show", "Named");
  p = await h.panel("find", "9"); assert(h.row(p, "Day"), "search variable by value");
  // Self switches
  p = await h.panel("tab", "switches");
  p = await h.pressLabel(p, "Show", "Map self switches");
  p = await h.pressLabel(p, "Chest", "A"); assert.equal(world.$gameSelfSwitches.value([1, 1, "A"]), true);
  await h.panel("undo"); assert.equal(world.$gameSelfSwitches.value([1, 1, "A"]), false);

  // Map: where you are, walls, always run, no random battles, remembered places, teleport + passable + undo, event go next to it + undo
  p = await h.panel("tab", "map");
  assert(h.row(p, "Where you are").sub.includes("Town"));
  assert.equal(world.$gamePlayer.isThrough(), false);
  p = await h.pressLabel(p, "Walk through walls", "Off");
  assert.equal(world.$gamePlayer.isThrough(), true); assert.equal(world.$gamePlayer._through, false, "no _through mutation");
  p = await h.pressLabel(p, "Walk through walls", "On"); assert.equal(world.$gamePlayer.isThrough(), false);

  p = await h.pressLabel(p, "Always run", "Off"); assert.equal(world.$gamePlayer.isDashing(), true);
  p = await h.pressLabel(p, "Always run", "On"); assert.equal(world.$gamePlayer.isDashing(), false);

  encounterPluginCalled = 0; assert.equal(world.$gamePlayer.canEncounter(), true); assert.equal(encounterPluginCalled, 1);
  p = await h.pressLabel(p, "No surprise battles", "Off"); assert.equal(world.$gamePlayer.canEncounter(), false);
  p = await h.pressLabel(p, "No surprise battles", "On"); assert.equal(world.$gamePlayer.canEncounter(), true); assert.equal(encounterPluginCalled, 2);

  // Remember place + go back
  p = await h.pressLabel(p, "Remembered places", "Remember here");
  world.$gamePlayer.locate(4, 4);
  p = await h.pressLabel(await h.panel("tab", "map"), "Town (2, 2)", "Go");
  assert.equal(world.$gamePlayer.x, 2); assert.equal(world.$gamePlayer.y, 2);

  // Teleport to Forest (fallback onMapLoaded lands off impassable 0,0) + undo
  p = await h.pressLabel(p, "Map sections", "Maps (2)");
  p = await h.pressLabel(p, "Forest", "Teleport");
  assert.equal(world.$gameMap._mapId, 2);
  mapScene.onMapLoaded();
  assert(!(world.$gamePlayer.x === 0 && world.$gamePlayer.y === 0), "landed on passable tile");
  await h.panel("undo"); assert.equal(world.$gameMap._mapId, 1);

  // Event go next to it + undo
  world.$gamePlayer.locate(1, 1);
  p = await h.pressLabel(await h.panel("tab", "map"), "Map sections", "Events (1)");
  p = await h.pressLabel(p, "Chest", "Go next to it");
  assert.equal(Math.abs(world.$gamePlayer.x - 3) + Math.abs(world.$gamePlayer.y - 3), 1, "standing adjacent to event");
  await h.panel("undo"); assert.equal(world.$gamePlayer.x, 1); assert.equal(world.$gamePlayer.y, 1);

  // Battle: enemies HP/states, win, escape, full turn, no damage, one hit, rewards x5
  world.$gameParty._inBattle = true;
  p = await h.panel("tab", "battle");
  p = await h.pressLabel(p, "Slime", "1 HP"); assert.equal(enemies[0].hp, 1);
  await h.panel("undo"); assert.equal(enemies[0].hp, 120);
  p = await h.pressLabel(await h.panel("tab", "battle"), "Slime", "States");
  p = await h.pressLabel(p, "Poison", "Off"); assert(enemies[0].isStateAffected(1));
  await h.panel("undo"); assert(!enemies[0].isStateAffected(1));
  p = await h.pressLabel(await h.panel("tab", "battle"), "Battle actions", "Escape"); assert.equal(aborted, 1);
  p = await h.pressLabel(p, "Battle actions", "Win this battle"); assert.equal(enemies[0].hp, 0); assert.equal(battleEnded, 1);
  enemies[0].setHp(120);

  // No damage + One hit + Full turn + Rewards
  p = await h.pressLabel(p, "No damage to the party", "Off");
  actors[1].setHp(60); // manual set still works via editing? wait: direct setHp is blocked by safe!
  const dmgAct = new Game_Action(enemies[0], true);
  const hpBefore = actors[1].hp;
  dmgAct.executeHpDamage(actors[1], 30);
  assert.equal(actors[1].hp, hpBefore, "no damage protects actor");
  p = await h.pressLabel(p, "No damage to the party", "On");
  dmgAct.executeHpDamage(actors[1], 10);
  assert.equal(actors[1].hp, hpBefore - 10, "off without trace");

  p = await h.pressLabel(p, "One hit wins", "Off");
  const heroAtk = new Game_Action(actors[1], true);
  heroAtk.executeHpDamage(enemies[0], 1);
  assert.equal(enemies[0].hp, 0, "one hit defeats enemy");
  enemies[0].setHp(120);
  p = await h.pressLabel(p, "One hit wins", "On");
  heroAtk.executeHpDamage(enemies[0], 5);
  assert.equal(enemies[0].hp, 115, "one hit off without trace");

  p = await h.pressLabel(p, "Full HP, MP and TP each turn", "Off");
  actors[1].setHp(10); actors[1].setTp(0);
  world.BattleManager.startTurn();
  assert.equal(actors[1].hp, actors[1].mhp); assert.equal(actors[1].tp, 100);
  actors[1].setHp(10); actors[1].onTurnEnd(); assert.equal(actors[1].hp, actors[1].mhp, "TPB onTurnEnd refills");
  p = await h.pressLabel(p, "Full HP, MP and TP each turn", "On");

  p = await h.pressLabel(p, "Battle experience", "5x");
  p = await h.pressLabel(p, "Battle gold", "2x");
  p = await h.pressLabel(p, "Battle drops", "5x");
  world.BattleManager.makeRewards();
  assert.equal(world.BattleManager._rewards.exp, 250);
  assert.equal(world.BattleManager._rewards.gold, 200);
  assert.equal(world.BattleManager._rewards.items.length, 5);
  p = await h.pressLabel(p, "Battle experience", "1x");
  p = await h.pressLabel(p, "Battle gold", "1x");
  p = await h.pressLabel(p, "Battle drops", "1x");
  world.BattleManager.makeRewards();
  assert.equal(world.BattleManager._rewards.exp, 50);
  assert.equal(world.BattleManager._rewards.items.length, 1);

  // Search: finds numbers, strings, booleans from plugins in $gameSystem, $gameParty, $gameActors, $gameVariables
  await h.panel("tab", "search");
  assert(h.row(await h.panel("search", "4242"), "_pluginPartyVal"), "plugin number in $gameParty");
  assert(h.row(await h.panel("search", "777"), "_pluginPower"), "plugin number in $gameActors");
  assert(h.row(await h.panel("search", "secret-word"), "_pluginNote"), "plugin string in $gameSystem");
  assert(h.row(await h.panel("search", "var-plugin-str"), "_pluginExtra"), "plugin string in $gameVariables");
  assert(h.row(await h.panel("search", "_pluginFlag"), "_pluginFlag"), "plugin boolean in $gameSystem");

  // Compatibility with imported editor (including real ntr-hunter editor.json format)
  const ntr = JSON.parse(fs.readFileSync(path.join(__dirname, "../../editors/ntr-hunter/editor.json"), "utf8"));
  const at = ["$gamePlayer", "_moveSpeed"], custom = { name: "E", pages: [{ title: "One", values: [
    { label: "Open", keep: [["set", ["switch", 1], true]], undo: true },
    { label: "Go", buttons: [{ label: "Fast", do: [["if", ["is", at, "<", 6], [["set", at, ["sum", at, 2]]]]] }] },
    { label: "Said", value: ["$dataSystem", "gameTitle"] }
  ] }] };
  await h.ask("setup", [custom, ntr], {}, [{ back: true, next: true }]);
  p = await h.panel("tab", "i:0:0"); assert.equal(h.row(p, "Said").value, "TestMZ");
  await h.press(p, "Go", 0); assert.equal(world.$gamePlayer._moveSpeed, 6);
  await h.press(p, "Open", 0); await wait(250); world.$gameSwitches.setValue(1, false); assert.equal(world.$gameSwitches.value(1), true);
  await h.press(p, "Open", 0); assert.equal(world.$gameSwitches.value(1), false);
  p = await h.panel("tab", "i:1:0"); assert(h.row(p, "Money"), "ntr-hunter editor page renders");

  // Save load clears undo & locks
  world.DataManager.extractSaveContents();
  assert.equal((await h.panel("tab", "party")).undo, false);

  // Talk & Back
  const say = (who, text) => [{ code: 101, parameters: ["", 0, 0, 2, who] }, { code: 401, parameters: [text] }], talk = new Game_Interpreter();
  talk.setup([...say("Ann", "Good \\C[2]morning\\C[0]!"), ...say("Bob", "Hello."), ...say("", "Rain.")]);
  const iv = setInterval(() => { talk.update(); win.update(); }, 10);
  const heard = async () => { await wait(280); return h.speech.splice(0).filter(i => i.text).map(i => i.who + ":" + i.text).join(" "); };
  assert.equal(await heard(), "Ann:Good morning!");
  await h.ask("next"); assert.equal(await heard(), "Bob:Hello.");
  await h.ask("next"); assert.equal(await heard(), ":Rain.");
  await h.ask("back", 2); assert.equal(await heard(), "Ann:Good morning!");
  clearInterval(iv);
  h.close();
}

// 2. MV shape scenario (no canEncounter, uses executeEncounter, custom _playtime, www/index.html) -----
async function testMV() {
  let execCalls = 0;
  class Game_Player {
    constructor() { this._moveSpeed = 4; this._through = false; this.x = 1; this.y = 1; }
    direction() { return 2; }
    isThrough() { return this._through; }
    executeEncounter() { execCalls++; return true; }
  }
  class Game_System {
    constructor() { this._startTime = Date.now() - 5000; this._playtime = 60000; this._saveCount = 1; this._battleCount = 2; }
    playtime() { return Math.floor((Date.now() - this._startTime + this._playtime) / 1000); }
    isSaveEnabled() { return true; }
    isMenuEnabled() { return true; }
  }
  const world = {
    __mainFile: path.join(__dirname, "www", "index.html"),
    Game_Player, Game_System,
    SceneManager: { _scene: {}, updateScene() {}, isGameActive() { return false; } },
    Utils: { RPGMAKER_NAME: "MV", RPGMAKER_VERSION: "1.6.1" },
    $dataSystem: { gameTitle: "TestMV", currencyUnit: "C", variables: [null], switches: [null] },
    $gamePlayer: new Game_Player(), $gameSystem: new Game_System(), $gameMap: { mapId: () => 1, events: () => [], requestRefresh() {}, isEventRunning: () => false },
    $gameParty: { _gold: 10, _steps: 3, gold: () => 10, members: () => [], inBattle: () => false }
  };
  const h = await startHarness("-makertest-mv-" + process.pid, world);
  assert(h.getLast().saves.endsWith(path.join("www", "save")), "MV save path under www/save");
  let p = await h.panel("tab", "map");
  assert.equal(world.$gamePlayer.executeEncounter(), true); assert.equal(execCalls, 1);
  p = await h.pressLabel(p, "No surprise battles", "Off");
  assert.equal(world.$gamePlayer.executeEncounter(), false, "MV executeEncounter blocked by calm");
  p = await h.pressLabel(p, "No surprise battles", "On");
  assert.equal(world.$gamePlayer.executeEncounter(), true); assert.equal(execCalls, 2);
  p = await h.panel("tab", "game");
  p = await h.panel(...h.row(p, "Play time").entry[0], "300");
  assert(Math.abs(world.$gameSystem.playtime() - 300) <= 1, "MV custom playtime updated");
  await h.panel("undo");
  assert(Math.abs(world.$gameSystem.playtime() - 65) <= 2, "MV custom playtime undone");
  h.close();
}

// 3. Minimal / missing engine parts scenario -----------------------------------------------------------
async function testMissingParts() {
  const world = {
    SceneManager: { _scene: {} },
    Utils: { RPGMAKER_NAME: "MZ", RPGMAKER_VERSION: "1.10.0" },
    $dataSystem: { gameTitle: "Minimal", currencyUnit: "", variables: [null], switches: [null] },
    $dataActors: [null, { id: 1, name: "Solo" }],
    $dataItems: [null], $dataWeapons: [null], $dataArmors: [null],
    $dataSkills: [null], $dataStates: [null], $dataEnemies: [null],
    $gameParty: { _gold: 0, gold() { return 0; }, members() { return []; }, inBattle() { return false; } },
    $gameActors: { actor() { return null; } },
    $gameMap: { mapId() { return 0; }, events() { return []; }, isEventRunning() { return false; } },
    $gamePlayer: { x: 0, y: 0, _moveSpeed: 4 }
  };
  const h = await startHarness("-makertest-min-" + process.pid, world);
  for (const t of ["party", "items", "map", "battle", "game", "values", "switches", "search", "mine", "back"]) {
    const p = await h.panel("tab", t);
    assert(Array.isArray(p.rows) && p.rows.length > 0, "tab " + t + " renders cleanly");
    assert(!p.rows.some(r => r.label.includes("does not work")), "no error on tab " + t);
  }
  assert(h.row(await h.panel("tab", "items"), "This game has no items, weapons or armor"));
  assert(h.row(await h.panel("tab", "battle"), "This game has no battles"));
  assert(h.row(await h.panel("tab", "game"), "Volume controls are not available here"));
  h.close();
}

(async () => {
  await testMZ();
  await testMV();
  await testMissingParts();
  console.log("all good");
  process.exit(0);
})().catch(e => { console.error(e); process.exit(1); });
setTimeout(() => { console.error("too slow"); process.exit(1); }, 25000);
