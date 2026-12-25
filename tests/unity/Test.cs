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
    public class Component : Object { public GameObject body; public GameObject gameObject { get { return body; } } }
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
}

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
    public class Shop : UnityEngine.ScriptableObject { public int price = 77; }
    public static class Bank { public static int money = 900; public const int most = 901; public static readonly int fixedOne = 902; }
    public static class Sleeper { public static bool awake; }
    public static class Careful { public static int secret = 903; static Careful() { Sleeper.awake = true; } }

    /// <summary>One thread for the game, like in Unity.</summary>
    sealed class Main : SynchronizationContext
    {
        public readonly Queue<KeyValuePair<SendOrPostCallback, object>> todo = new Queue<KeyValuePair<SendOrPostCallback, object>>();
        public override void Post(SendOrPostCallback d, object state) { lock (todo) todo.Enqueue(new KeyValuePair<SendOrPostCallback, object>(d, state)); }
        public void Picture()
        {
            int n;
            lock (todo) n = todo.Count;
            for (; n > 0; n--)
            {
                KeyValuePair<SendOrPostCallback, object> one;
                lock (todo) one = todo.Dequeue();
                one.Key(one.Value);
            }
        }
    }

    static class Test
    {
        static int bad, next;
        static readonly JavaScriptSerializer json = new JavaScriptSerializer();
        static readonly NamedPipeServerStream pipe = new NamedPipeServerStream("renpytools", PipeDirection.InOut, 1);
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

        /// <summary>One message from the game and its answer, like the app does it.</summary>
        static void Exchange(params object[] commands)
        {
            report = (Dictionary<string, object>)json.DeserializeObject(Encoding.UTF8.GetString(Read(BitConverter.ToInt32(Read(4), 0))));
            if (report.ContainsKey("mine")) mine = (Dictionary<string, object>)report["mine"];
            byte[] answer = Encoding.UTF8.GetBytes(json.Serialize(new Dictionary<string, object> { { "commands", commands }, { "pause", 0.01 } }));
            pipe.Write(BitConverter.GetBytes(answer.Length).Concat(answer).ToArray(), 0, answer.Length + 4);
        }

        static Dictionary<string, object> Ask(string op, params object[] args)
        {
            string id = (++next).ToString();
            Exchange(new Dictionary<string, object> { { "id", id }, { "op", op }, { "args", args } });
            for (int i = 0; i < 500; i++)
            {
                Exchange();
                foreach (Dictionary<string, object> one in (object[])report["results"])
                    if ((string)one["id"] == id) return (bool)one["ok"] ? one["value"] as Dictionary<string, object> : new Dictionary<string, object> { { "note", one["value"] } };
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
            Check("an editor file has a page", ((object[])page["tabs"]).Length == 3 && (string)Row(page, "Gold")["value"] == "120");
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
            Assembly.LoadFrom(args[0]).GetType("RenpyTools.UnityLink").GetMethod("Start").Invoke(null, null);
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
