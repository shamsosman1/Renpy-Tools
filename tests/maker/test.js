// node tests/maker/test.js: plays the app at the pipe for the plugin, in a tiny stand-in for the engine.
const net = require("net"), vm = require("vm"), fs = require("fs"), path = require("path"), assert = require("assert");
process.env.RENPYTOOLS_PIPE = "-makertest" + process.pid;

const lists = [];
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
  command101(p) { $gameMessage.name = p[4]; while (this._list[this._index + 1] && this._list[this._index + 1].code === 401) $gameMessage._texts.push(this._list[++this._index].parameters[0]); this._waitMode = "message"; return true; }
}
class Holder { constructor() { this._data = {}; } value(i) { return this._data[i] === undefined ? this.none : this._data[i]; } setValue(i, v) { this._data[i] = v; } }
class Game_Variables extends Holder { get none() { return 0; } }
class Game_Switches extends Holder { get none() { return false; } }
class Game_Player { constructor() { this._moveSpeed = 4; } canEncounter() { return true; } setThrough(v) { this._through = v; } }
class Game_BattlerBase { setHp(n) { this._hp = n; } setMp(n) { this._mp = n; } isActor() { return true; } }
class Window_Base { convertEscapeCharacters(t) { return t.replace(/\\/g, "\x1b"); } }
class Window_Message { isTriggered() { return false; } updateShowFast() { } update() { if (this.isTriggered()) this.terminateMessage(); } terminateMessage() { $gameMessage.clear(); } }
const $gameMessage = { _texts: [], name: "", hasText() { return this._texts.length > 0; }, isBusy() { return this.hasText(); }, clear() { this._texts = []; }, allText() { return this._texts.join("\n"); }, speakerName() { return this.name; }, scrollMode() { return false; } };
const bag = {}, win = new Window_Message();
const world = {
  require, process: Object.assign(Object.create(process), { mainModule: { filename: path.join(__dirname, "index.html") }, execPath: path.join(__dirname, "Game.exe") }), console: { log() { } }, Buffer, setTimeout, setInterval, window: {},
  Game_Interpreter, Game_Variables, Game_Switches, Game_Player, Game_BattlerBase, Window_Base, Window_Message, $gameMessage,
  SceneManager: { _scene: { _messageWindow: win }, updateScene() { }, isGameActive() { return false; } }, Input: { update() { } }, TouchInput: { update() { } }, Utils: { RPGMAKER_NAME: "MZ", RPGMAKER_VERSION: "1" },
  $dataSystem: { gameTitle: "Test", currencyUnit: "G", variables: [null, "Day", ""], switches: [null, "Door"] }, $dataItems: [null, { id: 1, name: "Apple", description: "" }], $dataWeapons: [null], $dataArmors: [null],
  $gameVariables: new Game_Variables(), $gameSwitches: new Game_Switches(), $gamePlayer: new Game_Player(), $gameSystem: {}, $gameTemp: {}, $gameMap: { requestRefresh() { }, isEventRunning() { return false; } },
  $gameParty: { _gold: 5, gold() { return this._gold; }, gainGold(n) { this._gold += n; }, members() { return []; }, numItems() { return bag[1] || 0; }, itemContainer() { return bag; } }, $gameActors: { actor() { return null; } },
};
world.global = world;
const wait = ms => new Promise(r => setTimeout(r, ms));
let next = 0; const todo = [], answers = {}, speech = []; let last;
const server = net.createServer(s => {
  let d = Buffer.alloc(0);
  s.on("error", () => { });
  s.on("data", more => {
    d = Buffer.concat([d, more]);
    if (d.length < 4 || d.length < 4 + d.readInt32LE(0)) return;
    last = JSON.parse(d.slice(4).toString()); d = Buffer.alloc(0); last.results.forEach(r => answers[r.id] = r); speech.push(...last.speech);
    const b = Buffer.from(JSON.stringify({ commands: todo.splice(0), pause: 0.02 })), n = Buffer.alloc(4); n.writeInt32LE(b.length); s.write(Buffer.concat([n, b]));
  });
});
async function ask(op, ...args) { const id = String(++next); todo.push({ id, op, args }); while (!answers[id]) await wait(5); if (!answers[id].ok) throw new Error(answers[id].value); return answers[id].value; }
const panel = (...does) => ask("panel", does);
const row = (p, label) => p.rows.find(i => i.label === label);
const press = (p, label, n) => panel(...row(p, label).buttons[n].do);

server.listen("\\\\.\\pipe\\renpytools" + process.env.RENPYTOOLS_PIPE, async () => {
  vm.runInNewContext(fs.readFileSync(path.join(__dirname, "../../maker/RenpyTools.js"), "utf8"), world);
  while (!last) await wait(5);
  assert.equal(last.folder, __dirname);
  let p = await panel("tab", "party");
  assert.equal(row(p, "Money").value, "5");
  p = await press(p, "Money", 0); assert.equal(world.$gameParty._gold, 105);
  await panel("undo"); assert.equal(world.$gameParty._gold, 5);
  p = await panel(...row(await panel("tab", "items"), "Apple").entry[0], "7"); assert.equal(bag[1], 7);
  assert.equal((await panel(...row(p, "Apple").entry[0], "x")).note, "Type a number.");
  p = await press(await panel("tab", "values"), "Day", 1); world.$gameVariables.setValue(1, 9); assert.equal(world.$gameVariables.value(1), 0, "a lock holds inside an event");
  p = await press(p, "Day", 0); assert.equal(world.$gameVariables.value(1), 1, "and moves with a change");
  await press(p, "Day", 1); world.$gameVariables.setValue(1, 9); assert.equal(world.$gameVariables.value(1), 9);
  assert.equal(row(await panel("search", "9"), "Day").value, "9");
  // An editor for one game
  const at = ["$gamePlayer", "_moveSpeed"], editor = { name: "E", pages: [{ title: "One", values: [
    { label: "Open", keep: [["set", ["switch", 1], true]], undo: true }, { label: "Go", buttons: [{ label: "Fast", do: [["if", ["is", at, "<", 6], [["set", at, ["sum", at, 2]]]]] }] }, { label: "Said", value: ["$dataSystem", "gameTitle"] }] }] };
  await ask("setup", [editor], {}, [{ back: true, next: true }]);
  p = await panel("tab", "i:0:0"); assert.equal(row(p, "Said").value, "Test");
  await press(p, "Go", 0); assert.equal(world.$gamePlayer._moveSpeed, 6);
  await press(p, "Open", 0); await wait(300); world.$gameSwitches.setValue(1, false); assert.equal(world.$gameSwitches.value(1), true);
  await press(p, "Open", 0); assert.equal(world.$gameSwitches.value(1), false, "puts back what was there");
  // Talk
  const say = (who, text) => [{ code: 101, parameters: ["", 0, 0, 2, who] }, { code: 401, parameters: [text] }], talk = new Game_Interpreter();
  talk.setup([...say("Ann", "Good \\C[2]morning\\C[0]!"), ...say("Bob", "Hello."), ...say("", "Rain.")]);
  setInterval(() => { talk.update(); win.update(); }, 10);
  const heard = async () => { await wait(350); return speech.splice(0).filter(i => i.text).map(i => i.who + ":" + i.text).join(" "); };
  assert.equal(await heard(), "Ann:Good morning!");
  await ask("next"); assert.equal(await heard(), "Bob:Hello.");
  await ask("next"); assert.equal(await heard(), ":Rain.");
  await ask("back", 2); assert.equal(await heard(), "Ann:Good morning!");
  await ask("next"); assert.equal(await heard(), "Bob:Hello.");
  assert.equal((await panel("tab", "back")).rows.length, 3);
  console.log("all good"); process.exit();
}).on("error", e => { throw e; });
setTimeout(() => { console.log("too slow"); process.exit(1); }, 20000);
