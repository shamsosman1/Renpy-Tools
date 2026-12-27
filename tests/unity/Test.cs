// Checks unity\Connector.cs without Unity and without a game: the few parts of Unity that it asks for
// are played here, and so is the app at the other end of the pipe. See run.cmd.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace UnityEngine
{
    public static class Time { public static int frameCount { get; set; } }
    public class Object
    {
        public static readonly List<Object> All = new List<Object>();
        public string name { get; set; }
        public bool gone;
        public Object() { All.Add(this); }
        public static implicit operator bool(Object o) { return o != null && !o.gone; }
    }
    public struct Scene { public bool good; public bool IsValid() { return good; } }
    public class GameObject : Object { public Scene at; public Scene scene { get { return at; } } }
    public class Component : Object { public GameObject body; public GameObject gameObject { get { return body; } } public Transform parent; public Transform transform { get { return new Transform { name = name, parent = parent }; } } }
    public class Transform : Object { public Transform parent { get; set; } }
    public class MonoBehaviour : Component { }
    public class ScriptableObject : Object { }
    public static class Resources { public static Object[] FindObjectsOfTypeAll(Type type) { return Object.All.Where(i => !i.gone && type.IsInstanceOfType(i)).ToArray(); } }
    public static class Debug { public static void Log(object text) { if (Environment.GetEnvironmentVariable("LOUD") != null) Console.WriteLine("      " + text); } }
    public static class Application
    {
        public static string dataPath { get { return "C:/Games/Test/Test_Data"; } }
        public static string productName { get { return "Tést"; } }
        public static string persistentDataPath { get { return "C:/Saves/Test"; } }
        public static string unityVersion { get { return "1.2.3f4"; } }
        public static string version { get { return "0.1"; } }
        public static bool runInBackground { get; set; }
    }
    public enum FullScreenMode { ExclusiveFullScreen, FullScreenWindow, MaximizedWindow, Windowed }
    public static class Screen { public static FullScreenMode fullScreenMode { get; set; } }
    public static class PlayerPrefs
    {
        public static readonly Dictionary<string, int> kept = new Dictionary<string, int> { { "XP", 10 } };
        public static int GetInt(string key) { return GetInt(key, 0); }
        public static int GetInt(string key, int other) { int now; return kept.TryGetValue(key, out now) ? now : other; }
        public static void SetInt(string key, int value) { kept[key] = value; }
    }
}

namespace UnityEngine.UI { public class Text : MonoBehaviour { public string text { get; set; } public bool isActiveAndEnabled { get { return !gone; } } } }
namespace Unity.Jobs { public interface IJob { } }
namespace Unity.Collections { public struct NativeArray { public int length; } }

namespace TheGame
{
    public struct Physics : Unity.Jobs.IJob { public int step; }
    public struct Cloth { public Unity.Collections.NativeArray points; public int step; }
    public struct Stats { public int strength; public float luck; }
    public class Item { public string title; public int count; public Item next; }
    public class Player : UnityEngine.MonoBehaviour
    {
        public int gold = 120;
        float life = 12.34f;
        int _exp = 5;
        public int told;
        public int Exp { get { return _exp; } set { _exp = value; told++; } }
        public double Speed { get; set; }
        public bool alive = true;
        public byte tiny = 7;
        public Stats stats = new Stats { strength = 31, luck = 0.5f };
        public Dictionary<string, int> items = new Dictionary<string, int> { { "apple", 41 }, { "pear", 42 } };
        public List<Stats> teams = new List<Stats> { new Stats { strength = 1 }, new Stats { strength = 2 } };
        public Physics physics = new Physics { step = 811 };
        public Cloth cloth = new Cloth { step = 812 };
        public Item bag = new Item { title = "Sword", count = 3 };
        public Player friend;
        public Player() { bag.next = bag; Speed = 2.5; }
        public float Life { get { return life; } }
    }
    public class Service { }
    public class Gems : Service
    {
        public int count = 5, copy = 5, told;
        public void Set(string who, int value) { count = Math.Min(value, 50); told++; }
    }
    public static class Services { public static List<Service> all = new List<Service> { new Service(), new Gems() }; }
    public class Shop : UnityEngine.ScriptableObject { public int price = 77; }
    public static class Bank { public static int money = 900; public const int most = 901; public static readonly int fixedOne = 902; }
    public class Good { public string id; public int worth; public Good[] parts = new Good[0]; public Good() { } public Good(string id, int worth) { this.id = id; this.worth = worth; } public string Name() { return "The " + id; } }
    /// <summary>A game with more things than an editor wants to name.</summary>
    public static class Store
    {
        public static List<Good> goods = new List<Good>(Enumerable.Range(0, 130).Select(i => new Good("good" + i, i) { parts = new[] { new Good("screw", i), new Good("nail", 2) } }));
        public static List<Good> bag = new List<Good>();
        public static Dictionary<string, bool> doors = new Dictionary<string, bool>();
        public static void Put(Good one, int times) { for (int i = 0; i < times; i++) bag.Add(one); }
    }
    public class Payment { public string what; public int amount; public bool income; }
    /// <summary>A game that looks whether its statement still adds up to the money.</summary>
    public static class Ledger
    {
        public static int money = 120, shown;
        public static List<Payment> lines = new List<Payment>();
        public static void Pay(string what, int amount, bool income) { lines.Add(new Payment { what = what, amount = amount, income = income }); }
        public static bool Honest { get { return 120 + lines.Sum(i => i.income ? i.amount : -i.amount) == money; } }
        public static void Show() { shown = money; }
        public static void Give(Player to, int amount, float more) { }
        public static void Give(string name, int amount, float more) { money += amount + (int)more; }
    }
    /// <summary>A game in which people talk.</summary>
    public static class Talk
    {
        public class Said { public string who, text; }
        public static List<Said> story = new List<Said> { new Said { who = "Ann", text = "Hi. How are you?&1" }, new Said { who = "Bob", text = "Fine.&2" } };
        public static int at;
        public static float dark = 1;
        public static float Light() { return 1 - dark; }
        public static string Plain(string text) { return text.Split('&')[0]; }
        public static bool choice;
        public static void Go() { at++; }
    }
    public static class Sleeper { public static bool awake; }
    public static class Careful { public static int secret = 903; static Careful() { Sleeper.awake = true; } }

    /// <summary>One thread for the game, like in Unity.</summary>
    sealed class Main : SynchronizationContext
    {
        public readonly Queue<KeyValuePair<SendOrPostCallback, object>> todo = new Queue<KeyValuePair<SendOrPostCallback, object>>();
        public override void Post(SendOrPostCallback d, object state) { lock (todo) todo.Enqueue(new KeyValuePair<SendOrPostCallback, object>(d, state)); }
        public void Picture()
        {
            // Unity 2017 goes on until nothing is left, also with what is added meanwhile. Newer ones do only what was there before.
            UnityEngine.Time.frameCount++;
            for (int i = 0; ; i++)
            {
                KeyValuePair<SendOrPostCallback, object> one;
                lock (todo)
                {
                    if (todo.Count == 0) return;
                    one = todo.Dequeue();
                }
                if (i == 1000) throw new Exception("the picture never ends");
                one.Key(one.Value);
            }
        }
    }

    static class Test
    {
        static int bad, next;
        static readonly JavaScriptSerializer json = new JavaScriptSerializer();
        static readonly NamedPipeServerStream pipe = new NamedPipeServerStream("renpytools" + Environment.GetEnvironmentVariable("RENPYTOOLS_PIPE"), PipeDirection.InOut, 1);
        static Dictionary<string, object> report, mine;

        static void Check(string what, bool good)
        {
            Console.WriteLine((good ? "ok    " : "FAIL  ") + what);
            if (!good) bad++;
        }

        static byte[] Read(int size)
        {
            var data = new byte[size];
            for (int at = 0; at < size;)
            {
                int n = pipe.Read(data, at, size - at);
                if (n == 0) throw new Exception("the game is gone");
                at += n;
            }
            return data;
        }

        static readonly List<string> speech = new List<string>();

        /// <summary>What the app would read aloud in the next moment.</summary>
        static string Heard()
        {
            speech.Clear();
            for (DateTime end = DateTime.UtcNow.AddSeconds(0.3); DateTime.UtcNow < end;) Exchange();
            return string.Join("|", speech);
        }

        /// <summary>One message from the game and its answer, like the app does it.</summary>
        static void Exchange(params object[] commands)
        {
            report = (Dictionary<string, object>)json.DeserializeObject(Encoding.UTF8.GetString(Read(BitConverter.ToInt32(Read(4), 0))));
            foreach (Dictionary<string, object> one in (object[])report["speech"]) speech.Add(one["who"] + ":" + one["text"]);
            if (report.ContainsKey("mine")) mine = (Dictionary<string, object>)report["mine"];
            byte[] answer = Encoding.UTF8.GetBytes(json.Serialize(new Dictionary<string, object> { { "commands", commands }, { "pause", 0.01 } }));
            pipe.Write(BitConverter.GetBytes(answer.Length).Concat(answer).ToArray(), 0, answer.Length + 4);
        }

        static object answered;
        static string Library;
        static Type Link;

        static Dictionary<string, object> Ask(string op, params object[] args)
        {
            string id = (++next).ToString();
            Exchange(new Dictionary<string, object> { { "id", id }, { "op", op }, { "args", args } });
            for (int i = 0; i < 500; i++)
            {
                Exchange();
                foreach (Dictionary<string, object> one in (object[])report["results"])
                {
                    if ((string)one["id"] != id) continue;
                    answered = one["value"];
                    if (op == "setup" && !(bool)one["ok"]) Check("setup: " + answered, false);
                    return (bool)one["ok"] ? answered as Dictionary<string, object> : new Dictionary<string, object> { { "note", answered } };
                }
            }
            throw new Exception("no answer");
        }

        static Dictionary<string, object> Panel(params object[] does) { return Ask("panel", new object[] { does }); }

        static Dictionary<string, object> Row(Dictionary<string, object> panel, string where)
        {
            return ((object[])panel["rows"]).Cast<Dictionary<string, object>>().FirstOrDefault(i => ((string)i["sub"]).StartsWith(where) || (string)i["label"] == where);
        }

        static Dictionary<string, object> Find(string word, string where) { return Row(Panel("search", word), where); }

        static Dictionary<string, object> Press(Dictionary<string, object> row, string button)
        {
            return Panel((object[])((object[])row["buttons"]).Cast<Dictionary<string, object>>().First(i => (string)i["label"] == button)["do"]);
        }

        static Dictionary<string, object> Type(Dictionary<string, object> row, object text) { return Panel(((object[])((object[])row["entry"])[0]).Concat(new[] { text }).ToArray()); }

        static Player Make(string name, bool real)
        {
            return new Player { name = name, body = new UnityEngine.GameObject { name = name, at = new UnityEngine.Scene { good = real } } };
        }

        static void App()
        {
            pipe.WaitForConnection();
            Player hero = UnityEngine.Object.All.OfType<Player>().First(i => i.name == "Hero");
            Exchange();
            Check("the game says who it is", (string)report["name"] == "Tést" && (string)report["folder"] == @"C:\Games\Test" && (string)report["saves"] == @"C:\Saves\Test" && (string)report["renpy"] == "Unity 1.2.3f4" && UnityEngine.Application.runInBackground);
            object path = new object[] { "object", "TheGame.Player", "Hero", 0, "gold" };
            Ask("setup", new object[] { new Dictionary<string, object> { { "name", "E" }, { "pages", new object[] { new Dictionary<string, object> { { "title", "Hero" }, { "values", new object[] {
                new Dictionary<string, object> { { "label", "Gold" }, { "path", path }, { "low", 0 }, { "high", 500 }, { "add", new object[] { 100 } } } } } } } } } }, new Dictionary<string, object>());
            Dictionary<string, object> page = Panel();
            Check("an editor file has a page", ((object[])page["tabs"]).Length == 4 && (string)Row(page, "Gold")["value"] == "120");
            Press(Row(page, "Gold"), "+100");
            Check("a step", hero.gold == 220);
            Type(Row(page, "Gold"), "9,999");
            Check("no more than the limit", hero.gold == 500);
            Panel("undo");
            Panel("undo");
            Check("undone twice", hero.gold == 120);
            Panel("tab", "search");

            Check("by name", (string)Find("gold", "TheGame.Player.gold  (Hero)")["value"] == "120");
            Check("the pattern for new things is left out", Find("gold", "TheGame.Player.gold  (Pattern)") == null);
            Check("two with one name", Find("gold", "TheGame.Player.gold  (Hero 2)") != null);
            Check("a hidden number, as the game shows it", (string)Find("12", "TheGame.Player.life  (Hero)")["value"] == "12.34");
            Check("a value of a class", Find("900", "TheGame.Bank.money") != null && Find("901", "TheGame.Bank.most") == null && Find("902", "TheGame.Bank.fixedOne") == null);
            Check("a data file", Find("77", "TheGame.Shop.price") != null);
            Check("no class is woken up", Find("903", "TheGame.Careful.secret") == null && !Sleeper.awake);
            Check("nothing that several cores work on", Find("811", "Nothing found") != null && Find("812", "Nothing found") != null);
            Check("text, and things that hold themselves", (string)Find("sword", "TheGame.Player.bag.title")["value"] == "Sword");

            Type(Find("strength", "TheGame.Player.stats.strength  (Hero)"), "50");
            Check("inside a struct", hero.stats.strength == 50 && hero.stats.luck == 0.5f);
            Type(Find("teams 1 strength", "TheGame.Player.teams.1.strength  (Hero)"), "60");
            Check("a struct in a list", hero.teams[1].strength == 60 && hero.teams[0].strength == 1);
            Type(Find("41", "TheGame.Player.items.apple  (Hero)"), "99");
            Check("in a dictionary", hero.items["apple"] == 99 && hero.items["pear"] == 42);
            Type(Find("exp", "TheGame.Player._exp  (Hero)"), "8");
            Check("the game is told of the change", hero.Exp == 8 && hero.told == 1);
            Type(Find("speed", "TheGame.Player.Speed  (Hero)"), "3.75");
            Check("a property of its own", hero.Speed == 3.75);
            Press(Find("alive", "TheGame.Player.alive  (Hero)"), "On");
            Check("a switch", !hero.alive);
            Dictionary<string, object> tiny = Find("tiny", "TheGame.Player.tiny  (Hero)");
            Check("too big for its kind", ((string)Type(tiny, "256")["note"]).StartsWith("The game cannot hold") && hero.tiny == 7 && (string)Type(tiny, "x")["note"] == "Type a number.");

            Dictionary<string, object> gold = Find("gold", "TheGame.Player.gold  (Hero)");
            Press(gold, "Lock");
            hero.gold = 1;
            Exchange();
            Exchange();
            Check("a lock holds", hero.gold == 120);
            Type(gold, "130");
            hero.gold = 1;
            Exchange();
            Exchange();
            Check("and moves with a change", hero.gold == 130);
            Press(gold, "Lock");
            hero.gold = 1;
            Exchange();
            Exchange();
            Check("unlocked", hero.gold == 1);

            Panel("search", "gold");
            hero.gold = 555;
            Check("searching within", ((object[])Panel("within", "555")["rows"]).Length == 3);
            mine = null;
            Press(Row(Panel(), "TheGame.Player.gold  (Hero)"), "Save");
            for (int i = 0; i < 50 && (mine == null || report.ContainsKey("mine")); i++) Exchange();
            Check("the app gets the saved value", ((object[])mine["values"]).Length == 1 && !report.ContainsKey("mine"));
            Type(Row(Panel("tab", "mine"), "New preset"), "Now");
            hero.gold = 2;
            Press(Row(Panel(), "Now"), "Use");
            Check("a preset", hero.gold == 555);

            // What only the editors of this project can do
            Func<string, object[], object[], Dictionary<string, object>> item = (label, to, more) =>
            {
                var one = new Dictionary<string, object> { { "label", label } };
                if (to != null) one["path"] = to;
                for (int i = 0; i < more.Length; i += 2) one[(string)more[i]] = more[i + 1];
                return one;
            };
            Func<string, object[], object[], Dictionary<string, object>> button = (label, set, call) => new Dictionary<string, object> { { "label", label }, { "set", set }, { "call", call } };
            object[] money = { "static", "TheGame.Ledger", "money" };
            Ask("setup", new object[] { new Dictionary<string, object> {
                { "name", "E" }, { "after", new object[] { new object[] { "static", "TheGame.Ledger", "Show" } } },
                { "statement", new Dictionary<string, object> { { "lines", new object[] { "static", "TheGame.Ledger", "lines" } }, { "amount", "amount" }, { "income", "income" }, { "start", 120 },
                    { "total", money }, { "add", new object[] { "static", "TheGame.Ledger", "Pay" } }, { "text", "Found" } } },
                { "pages", new object[] { new Dictionary<string, object> { { "title", "Bank" }, { "values", new object[] {
                    item("Money", money, new object[] { "add", new object[] { 100 } }),
                    item("Plums", new object[] { "object", "TheGame.Player", "*", 0, "items", "plum" }, new object[] { "empty", 0, "add", new object[] { 1 } }),
                    item("Nothing", new object[] { "object", "TheGame.Player", "*", 0, "nothing", "plum" }, new object[] { "empty", 0 }),
                    item("Gems", new object[] { "static", "TheGame.Services", "all", "#TheGame.Gems", "count" }, new object[] {
                        "with", new object[] { new object[] { "static", "TheGame.Services", "all", "#TheGame.Gems", "Set" }, "me", "$" }, "also", new object[] { new object[] { "static", "TheGame.Services", "all", 1, "copy" } } }),
                    item("Points", new object[] { "prefs", "int", "XP" }, new object[] { "add", new object[] { 5 } }),
                    item("Gift", null, new object[] { "buttons", new object[] {
                        button("Rich", new object[] { new object[] { money, 1000 } }, new object[0]),
                        button("Call", new object[0], new object[] { new object[] { new object[] { "static", "TheGame.Ledger", "Give" }, "me", 7, 1 } }) } }) } } } } } } }, mine);
            page = Panel("tab", "i:0:0");
            Press(Row(page, "Money"), "+100");
            Check("a payment for the changed money", Ledger.money == 220 && Ledger.Honest && Ledger.lines.Count == 1 && Ledger.lines[0].what == "Found" && Ledger.shown == 220);
            Panel("undo");
            Check("also when it goes back", Ledger.money == 120 && Ledger.Honest && Ledger.lines.Count == 2);
            Ledger.money -= 20;
            Ledger.Pay("Bread", 20, false);
            Press(Row(page, "Money"), "Lock");
            Ledger.money -= 50;
            Ledger.Pay("Wine", 50, false);
            Exchange();
            Exchange();
            Check("and with a lock", Ledger.money == 100 && Ledger.Honest);
            Press(Row(page, "Money"), "Lock");
            Check("the first of a kind", (string)Row(page, "Plums")["value"] == "0" && (string)Row(page, "Nothing")["value"] == "-" && !hero.items.ContainsKey("plum"));
            Press(Row(page, "Plums"), "+1");
            Check("is added", hero.items["plum"] == 1);
            var gems = (Gems)Services.all[1];
            Check("through a method of the game, which has the last word", (string)Type(Row(page, "Gems"), "80")["note"] == "Gems is now 50" && gems.count == 50 && gems.told == 1);
            Check("with its copy", gems.copy == 80);
            Panel("undo");
            Check("and back the same way", gems.count == 5 && gems.copy == 5 && gems.told == 2);
            Press(Row(page, "Points"), "+5");
            Check("a setting of Unity", UnityEngine.PlayerPrefs.kept["XP"] == 15);
            Press(Row(page, "Gift"), "Rich");
            Check("a button that sets", Ledger.money == 1000 && Ledger.Honest);
            Press(Row(page, "Gift"), "Call");
            Check("a button that calls the right one of two", Ledger.money == 1008 && Ledger.Honest);

            // What is said, for the voices and for going back
            Check("nothing is said without an editor", Heard() == "");
            Func<string, object[]> talk = i => new object[] { "static", "TheGame.Talk", i };
            object[] now = { "static", "TheGame.Talk", "story", talk("at") }, at = talk("at");
            var editor = new Dictionary<string, object> {
                { "name", "Talk" }, { "pages", new object[] { new Dictionary<string, object> { { "title", "Rules" }, { "values", new object[] {
                    new Dictionary<string, object> { { "label", "Stay rich" }, { "keep", new object[] { new object[] { "set", new object[] { "static", "TheGame.Bank", "money" }, 900 } } } },
                    new Dictionary<string, object> { { "label", "Everyone wins" }, { "on", true }, { "all", "TheGame.Player" }, { "keep", new object[] { new object[] { "unless", new object[] { "$0", "told" }, new object[] { new object[] { new object[] { "$0", "set_Exp" }, 99 } } } } } },
                } } } } },
                { "voices", new Dictionary<string, object> { { "lines", new object[] { new Dictionary<string, object> {
                    { "text", now.Concat(new[] { "text" }).ToArray() }, { "who", new object[] { new object[] { "static", "TheGame.Nobody", "name" }, now.Concat(new[] { "who" }).ToArray() } },
                    { "shown", talk("Light()") }, { "with", new object[] { talk("Plain"), "$" } },
                    { "back", new Dictionary<string, object> { { "same", talk("story") }, { "spot", new object[] { at } }, { "do", new object[] { new object[] { "set", at, "$0" } } } } },
                    { "next", new Dictionary<string, object> { { "unless", talk("choice") }, { "do", new object[] { new object[] { talk("Go") } } } } } } } } } } };
            hero.told = 0;
            Ask("setup", new object[] { editor }, mine);
            Check("a hidden line is not said", Heard() == "");
            Check("a repair that is on from the start, for everyone who needs it", hero.Exp == 99 && hero.told == 1 && hero.friend.Exp == 99);
            Talk.dark = 0;
            Check("a line and who says it", Heard() == "Ann:Hi. How are you?");
            Check("only once", Heard() == "");
            Ask("next");
            Check("the next one", Heard() == "Bob:Fine." && Talk.at == 1);
            Talk.choice = true;
            Check("not past a choice", Ask("next") == null && false.Equals(answered) && Talk.at == 1);
            page = Panel("tab", "back");
            Check("what was said, newest first, and only the older ones to go back to", (string)Row(page, "Bob")["sub"] == "Fine." && ((object[])Row(page, "Bob")["buttons"]).Length == 0 && ((object[])Row(page, "Ann")["buttons"]).Length == 1);
            Press(Row(page, "Go back"), "5 lines");
            Check("back as far as it goes", Talk.at == 0 && Heard() == "Ann:Hi. How are you?");
            Check("no further", ((string)Press(Row(Panel(), "Go back"), "1 line")["note"]).Contains("cannot go back"));
            Talk.at = 2;
            Check("the end of the talk", Heard() == ":");
            Ask("back", 1);
            Check("back to the last line when nobody speaks", Talk.at == 0 && Heard() == "Ann:Hi. How are you?");
            Talk.at = 1;
            Heard();
            Talk.story = new List<Talk.Said>(Talk.story);
            Check("not into another talk", ((string)Press(Row(Panel(), "Go back"), "1 line")["note"]).Contains("cannot go back") && ((object[])Row(Panel(), "Ann")["buttons"]).Length == 0);
            var back = (Dictionary<string, object>)((Dictionary<string, object>)((object[])((Dictionary<string, object>)editor["voices"])["lines"])[0])["back"];
            back.Remove("same");
            back["if"] = new object[] { new object[] { "static", "TheGame.Nobody", "name" }, talk("choice") };
            Talk.choice = true;
            Talk.at = 0;
            Ask("setup", new object[] { editor }, mine);
            Heard();
            Talk.at = 1;
            Heard();
            Ask("back", 1);
            Check("one of two places is enough to tell that they still talk", Talk.at == 0);
            Heard();
            Talk.at = 1;
            Heard();
            Talk.choice = false;
            for (DateTime end = DateTime.UtcNow.AddSeconds(2.2); DateTime.UtcNow < end;) Heard();
            Talk.choice = true;
            Check("not into a talk that is over", ((string)Press(Row(Panel(), "Go back"), "1 line")["note"]).Contains("cannot go back") && Talk.at == 1);
            Ask("setup", new object[] { editor }, mine, new object[] { 1 });
            speech.Clear();
            Press(Row(Panel(), "Ann"), "Hear");
            Check("heard again", speech.Contains("Ann:Hi. How are you?"));
            Bank.money = 5;
            Press(Row(Panel("tab", "i:0:0"), "Stay rich"), "Off");
            Heard();
            Check("kept as it is", Bank.money == 900 && (string)((Dictionary<string, object>)((object[])Row(Panel(), "Stay rich")["buttons"])[0])["label"] == "On");
            Press(Row(Panel(), "Stay rich"), "On");
            Bank.money = 5;
            Heard();
            Check("until it is turned off", Bank.money == 5);
            Bank.money = 900;
            Ask("setup", new object[0], mine);
            Talk.at = 0;
            Check("and off again", Heard() == "");

            // Rows for each thing of a list, steps for each of them, and switches that put back what was there
            Func<string, object[]> store = i => new object[] { "static", "TheGame.Store", i };
            Func<object[], Dictionary<string, object>> only = i => new Dictionary<string, object> { { "name", "S" }, { "pages", new object[] { new Dictionary<string, object> { { "title", "Store" }, { "find", true }, { "values", i } } } } };
            Dictionary<string, object> shelf = only(new object[] {
                new Dictionary<string, object> { { "label", new object[] { "static", "TheGame.Store", "goods", 1, "Name()" } }, { "value", new object[] { "static", "TheGame.Store", "bag", "get_Count()" } }, { "buttons", new object[] {
                    new Dictionary<string, object> { { "label", "Cheaper" }, { "each", store("goods") }, { "do", new object[] { new object[] { "each", new object[] { "$0", "parts" }, new object[] { new object[] { "set", new object[] { "$1", "worth" }, 1 } } } } } } } } },
                new Dictionary<string, object> { { "label", "Free" }, { "undo", true }, { "each", store("goods") }, { "keep", new object[] { new object[] { "set", new object[] { "$0", "worth" }, 0 } } } },
                new Dictionary<string, object> { { "rows", store("goods") }, { "id", new object[] { "$0", "id" } }, { "skip", new object[] { "good0" } }, { "row", new Dictionary<string, object> {
                    { "label", new object[] { "$0", "Name()" } }, { "about", new object[] { "text", new object[] { "$0", "worth" }, " made of ", new object[] { "each", new object[] { "$0", "parts" }, new object[] { "text", new object[] { "$1", "worth" }, " ", new object[] { "$1", "id" } } } } },
                    { "buttons", new object[] {
                        new Dictionary<string, object> { { "label", "Take" }, { "do", new object[] { new object[] { store("Put"), new object[] { "$0" }, 2 } } } },
                        new Dictionary<string, object> { { "label", "New" }, { "do", new object[] { new object[] { store("Put"), new object[] { "new", "TheGame.Good", new object[] { new object[] { "$0", "id" }, 7 } }, 1 } } } },
                        new Dictionary<string, object> { { "label", "Parts" }, { "do", new object[] { new object[] { "each", new object[] { "$0", "parts" }, new object[] { new object[] { "set", new object[] { "$1", "worth" }, 5 } } } } } } } } } } },
            });
            Ask("setup", new object[] { shelf }, mine);
            page = Panel("tab", "i:0:0");
            Check("a row for each, but not all at once", ((object[])page["rows"]).Length == 104 && (string)Row(page, "The good2")["sub"] == "2 made of 2 screw, 2 nail" && ((object[])page["rows"]).Cast<Dictionary<string, object>>().Count(i => (string)i["label"] == "The good0") == 0 && Row(page, "29 more") != null);
            Check("the rest", ((object[])Press(Row(page, "29 more"), "Show more")["rows"]).Length == 132);
            Check("found by a part of its name", ((object[])Type(Row(page, "Find"), "GOOD12")["rows"]).Length == 12 && Row(Panel(), "Free") == null && Row(Panel("find", "zzz"), "Nothing found") != null);
            page = Panel("tab", "i:0:0");
            Press(Row(page, "The good5"), "Take");
            Check("a button in such a row is for its own thing", Store.bag.Count == 2 && Store.bag[0] == Store.goods[5]);
            page = Press(Row(page, "The good5"), "New");
            Check("a new thing", Store.bag.Count == 3 && Store.bag[2] != Store.goods[5] && Store.bag[2].id == "good5" && Store.bag[2].worth == 7);
            page = Press(Row(page, "The good6"), "Parts");
            Check("all in the one thing of a row", Store.goods[6].parts.All(k => k.worth == 5) && Store.goods[7].parts.All(k => k.worth != 5));
            Check("a name and a value from the game", (string)((Dictionary<string, object>)((object[])page["rows"])[1])["label"] == "The good1" && (string)((Dictionary<string, object>)((object[])page["rows"])[1])["value"] == "3");
            Panel((object[])((Dictionary<string, object>)((object[])((Dictionary<string, object>)((object[])page["rows"])[1])["buttons"])[0])["do"]);
            Check("steps for the parts of each", Store.goods.All(i => i.parts.All(k => k.worth == 1)));
            Press(Row(page, "Free"), "Off");
            Heard();
            Check("a switch for each", Store.goods.All(i => i.worth == 0));
            Press(Row(Panel(), "Free"), "On");
            Check("puts back what was there", Store.goods[5].worth == 5 && Store.goods[129].worth == 129);

            // Numbers that belong together, the last thing of a kind, and a switch that the game has not made yet
            page = Panel("tab", "i:0:0");
            Ask("setup", new object[] { only(new object[] {
                new Dictionary<string, object> { { "label", "Both" }, { "value", new object[] { "sum", new object[] { "static", "TheGame.Bank", "money" }, 11 } } },
                new Dictionary<string, object> { { "label", "Before" }, { "value", new object[] { "last", new object[] { "static", "TheGame.Services", "all" }, 1, "TheGame.Service" } } },
                new Dictionary<string, object> { { "label", "Door" }, { "path", new object[] { "static", "TheGame.Store", "doors", "lab" } }, { "empty", false } } }) }, mine);
            page = Panel("tab", "i:0:0");
            Check("a sum", (string)Row(page, "Both")["value"] == (Bank.money + 11).ToString());
            Check("the last of a kind", (string)Row(page, "Before")["value"] == "0");
            Press(Row(page, "Door"), "Off");
            Check("a switch that was not there", Store.doors["lab"]);
            Panel("undo");
            Check("and undone", !Store.doors["lab"]);

            // Repairs also work without the app, and stay off when the user turned them off
            string notes = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Library), "repairs.json");
            Action again = () => Link.GetMethod("Repair", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            Dictionary<string, object> repair = only(new object[] { new Dictionary<string, object> { { "label", "Bank" }, { "on", true }, { "undo", true }, { "keep", new object[] { new object[] { "set", new object[] { "static", "TheGame.Bank", "money" }, 901 } } } } });
            Ask("setup", new object[] { repair }, mine);
            Heard();
            Check("a repair is written down for the time without the app", Bank.money == 901 && System.IO.File.ReadAllText(notes).Contains("901"));
            Press(Row(Panel("tab", "i:0:0"), "Bank"), "On");
            Check("turned off", Bank.money == 900);
            Ask("setup", new object[] { repair }, mine);
            again();
            Heard();
            Check("it stays off", Bank.money == 900 && System.IO.File.Exists(notes));
            Press(Row(Panel("tab", "i:0:0"), "Bank"), "Off");
            Heard();
            Check("until it is turned on", Bank.money == 901);
            Ask("setup", new object[0], mine);
            Check("without its editor it is over", Bank.money == 900 && !System.IO.File.Exists(notes));

            // Rules that ask first, and a switch that is off until somebody turns it on
            object[] count = { "static", "TheGame.Store", "goods", "get_Count()" }, coins = { "static", "TheGame.Bank", "money" };
            var rule = new Dictionary<string, object> { { "label", "Later" }, { "on", false }, { "every", 0 }, { "keep", new object[] {
                new object[] { "if", new object[] { "all", new object[] { "is", count, "=", 130 }, new object[] { "any", new object[] { "is", coins, "<", 0 }, new object[] { "not", new object[] { "is", coins, ">", 950 } } } },
                    new object[] { new object[] { "set", coins, 950 } }, new object[] { new object[] { "set", coins, 1 } } },
                new object[] { "if", new object[] { "is", count, "!", 130 }, new object[] { new object[] { "set", coins, 2 } } } } } };
            Ask("setup", new object[] { only(new object[] { rule }) }, mine);
            Func<string> turned = () => (string)((Dictionary<string, object>)((object[])Row(Panel("tab", "i:0:0"), "Later")["buttons"])[0])["label"];
            Heard();
            Check("a switch that is off at first", turned() == "Off" && Bank.money == 900 && !System.IO.File.ReadAllText(notes).Contains("\"Later\"]"));
            Press(Row(Panel(), "Later"), "Off");
            Heard();
            Check("a rule that asks first", Bank.money == 950);
            Bank.money = 960;
            Heard();
            Check("and does something else otherwise", Bank.money == 950 || Bank.money == 1);
            again();
            Check("stays on once it was turned on", turned() == "On" && System.IO.File.ReadAllText(notes).Contains("\"Later\"]"));
            Dictionary<string, object> other = only(new object[] { new Dictionary<string, object> { { "label", "Later" }, { "on", false }, { "every", 0 }, { "keep", new object[] { new object[] { "set", coins, 77 } } } } });
            Ask("setup", new object[] { only(new object[] { rule }), other }, mine);
            Heard();
            Check("the last of two with one name counts", Bank.money == 77);
            Ask("setup", new object[0], mine);
            Bank.money = 900;

            // Texts on the screen of a game without an editor
            var sign = new UnityEngine.UI.Text { text = "One two three four 5", body = hero.body };
            Press(Row(Panel("tab", "back"), "Remember the texts on the screen"), "Off");
            for (DateTime end = DateTime.UtcNow.AddSeconds(5); DateTime.UtcNow < end && !((object[])Panel()["rows"]).Any(i => (string)((Dictionary<string, object>)i)["label"] == sign.text);) Heard();
            sign.text = "One two three four 6";
            Heard(); Heard();
            Check("a long text on the screen, but not again for another number", ((object[])Panel()["rows"]).Count(i => ((string)((Dictionary<string, object>)i)["label"]).StartsWith("One two")) == 1 && (bool)mine["watch"]);
            sign.gone = true;

            // The same game with voices on: it finds the talk by itself
            var box = new UnityEngine.Transform { name = "DialogueBox (Clone)" };
            var line = new UnityEngine.UI.Text { name = "Dialogue Text", parent = box, text = "Hello there, how are you?", body = hero.body };
            var who = new UnityEngine.UI.Text { name = "Speaker Name", parent = box, text = "<b>Ann</b>", body = hero.body };
            var typed = new UnityEngine.UI.Text { name = "Words", text = "", body = hero.body };
            var help = new UnityEngine.UI.Text { name = "Hint", parent = box, text = "Press E to talk to her", body = hero.body };
            Ask("setup", new object[0], mine, new object[] { 1 });
            Thread.Sleep(3100);  // it does not gather them more often
            Func<string> all = () => string.Join("|", Enumerable.Range(0, 4).Select(i => Heard()).Where(i => i != "").ToArray());
            Check("the talk is found by the name of its place", all() == "Ann:Hello there, how are you?");
            Check("and said once", all() == "");
            line.text = "Fine.";
            Check("a short answer in the same place", all() == "Ann:Fine.");
            line.text = "";
            Check("silence when it is gone", all() == ":");
            typed.text = "The night is"; all();
            typed.text = "The night is dark and"; all();
            typed.text = "The night is dark and long.";
            Check("a text that is typed is a talk", all().EndsWith(":The night is dark and long."));
            Press(Row(Panel("tab", "back"), "The night is dark and long."), "Never read this");
            typed.text = "Bob: It is not that long.";
            Check("the user can say no", all() == "" || all() == ":");
            Press(Row(Panel("tab", "back"), "Bob: It is not that long."), "Read this aloud");
            typed.text = "Bob: And it is over.";
            Check("and yes, and a name can stand in front", all() == "Bob:And it is over.");
            foreach (UnityEngine.UI.Text one in new[] { line, who, typed, help }) one.gone = true;
            Ask("setup", new object[0], mine);
            Check("not alone on the whole screen any more", UnityEngine.Screen.fullScreenMode == UnityEngine.FullScreenMode.FullScreenWindow);

            Panel("tab", "mine");
            hero.gone = true;
            Player second = Make("Hero", true);
            Thread.Sleep(2100);  // it does not look again more often
            Check("another one in its place after a new scene", (string)Row(Panel(), "gold")["value"] == "120" && second.gold == 120);
            Check("a wrong order is no accident", (string)Ask("nonsense")["note"] == "Unknown: nonsense" && (string)Panel("nonsense")["note"] == "Unknown: nonsense");
        }

        static int Main(string[] args)
        {
            new Shop { name = "Shop" };
            Make("Pattern", false);
            Player hero = Make("Hero", true);
            hero.friend = Make("Hero", true);
            var main = new Main();
            SynchronizationContext.SetSynchronizationContext(main);
            Library = args[0];
            Link = Assembly.LoadFrom(Library).GetType("RenpyTools.UnityLink");
            Link.GetMethod("Start").Invoke(null, null);
            Exception wrong = null;
            var app = new Thread(() => { try { App(); } catch (Exception e) { wrong = e; } }) { IsBackground = true };
            app.Start();
            for (DateTime end = DateTime.UtcNow.AddSeconds(50); app.IsAlive && DateTime.UtcNow < end; Thread.Sleep(1)) main.Picture();
            Check("it comes to its end" + (wrong == null ? "" : ": " + wrong), !app.IsAlive && wrong == null);
            Console.WriteLine(bad == 0 ? "all good" : bad + " FAILED");
            return bad;
        }
    }
}
