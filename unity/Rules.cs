// What the rules of an editor for a Unity game can ask, and bigger repairs that have to look at the game all the time.
// Such a repair is a part of "world" in the editor file, and a value with "world" and its name is the switch for it.
// Compiled into both kinds of the connector, see Connector.cs. C# 5, like the app.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RenpyTools
{
    public static partial class UnityLink
    {
        static Dictionary<string, object> world = new Dictionary<string, object>();

        // For a mod of one game that does more than an editor can say. It is compiled together with these files and fills these in.
        // Here, without one, they do nothing. The file mod.json next to the connector tells the app that a game has such a mod.
        static partial void MoreEditors(List<object> editors);
        static partial void MoreWork();
        static partial void MoreNotes();
        static partial void MoreOp(string op, List<object> args, ref bool known);
        static partial void MoreStep(List<object> step, object[] own, object[] before, ref bool known);
        static partial void MorePath(List<object> path, ref object value, ref bool known);

        public static bool More(List<object> path, out object value)
        {
            bool known = false;
            value = null;
            MorePath(path, ref value, ref known);
            return known;
        }

        static Dictionary<string, object> Part(string name)
        {
            return Json.Get(world, name) as Dictionary<string, object>;
        }

        /// <summary>Whether the switch for a part of "world" is on.</summary>
        static bool Active(string name)
        {
            foreach (Dictionary<string, object> item in running.Values) if (Json.Text(item, "world") == name) return true;
            return false;
        }

        /// <summary>A few times a second or in every picture. One that fails does not stop the others.</summary>
        static void World()
        {
            if (world.Count > 0) Alone(Walk);
            MoreWork();
        }

        static readonly Dictionary<string, int> failed = new Dictionary<string, int>();

        static void Alone(Action part)
        {
            long from = Clock();
            try
            {
                part();
            }
            catch (Exception e)
            {
                // In the menu of the game most of it is not there. The first few are worth reading.
                int count;
                failed.TryGetValue(part.Method.Name, out count);
                if (count < 3) Unity.Log(part.Method.Name + ": " + (silent ? e.ToString() : e.Message));
                failed[part.Method.Name] = count + 1;
            }
            Cost(part.Method.Name, from);
        }

        static object Call(object thing, string name, params object[] args)
        {
            return Reach.Call(thing, name, new List<object>(args));
        }

        static object Made(string kind, params object[] args)
        {
            return Reach.New("UnityEngine." + kind, new List<object>(args));
        }

        static double Number(object from, string key)
        {
            return Convert.ToDouble(Reach.Inner(from, key), CultureInfo.InvariantCulture);
        }

        static double Number(Dictionary<string, object> from, string key, double other)
        {
            return Convert.ToDouble(Json.Get(from, key) ?? other, CultureInfo.InvariantCulture);
        }

        /// <summary>A path or a ready value, with "$0" and so on filled in. Null when it is not there.</summary>
        static object Get(object part, params object[] own)
        {
            object full = Fill(part, own, null);
            return full is List<object> ? Read((List<object>)full, true) : full;
        }

        static bool Is(object part, params object[] own)
        {
            return part == null || True(Fill(part, own, null));
        }

        /// <summary>Whether it is so: a path that leads to something, ["is", a, "&lt;", b], ["not", ...], ["all", ...] or ["any", ...].</summary>
        static bool True(object part)
        {
            var path = part as List<object>;
            if (path == null) return !(part == null || false.Equals(part));
            switch (path[0] as string)
            {
                case "not": return !True(path[1]);
                case "all": return path.TrueForAll(i => i is string || True(i));
                case "any": return path.Exists(i => !(i is string) && True(i));
                case "is":
                    object a = Get(path[1]), b = Get(path[3]);
                    if (a == null || b == null) return false;
                    if (a is string || b is string) return (Convert.ToString(a, CultureInfo.InvariantCulture) == Convert.ToString(b, CultureInfo.InvariantCulture)) == "=".Equals(path[2]);
                    double c = Convert.ToDouble(a, CultureInfo.InvariantCulture), d = Convert.ToDouble(b, CultureInfo.InvariantCulture);
                    return "<".Equals(path[2]) ? c < d : ">".Equals(path[2]) ? c > d : "=".Equals(path[2]) ? c == d : c != d;
                default: return Yes(Json.Map("is", part), "is", false);
            }
        }

        // Walking ----------------------------------------------------------------------------------
        // "ground" is for a game whose walkers do not notice the ground and fall through it. They stay on their way, and only their
        // height is looked after: the way says on which floor they are, and what lies there says how high it is.

        sealed class Walker
        {
            public object Agent, Body, Home;
            public bool On, Good;
            public double X, Y, Z;
        }

        static readonly Dictionary<object, Walker> walkers = new Dictionary<object, Walker>();

        static void Walk()
        {
            Dictionary<string, object> how = Part("ground");
            if (how == null || !Active("ground"))
            {
                foreach (KeyValuePair<object, Walker> one in new List<KeyValuePair<object, Walker>>(walkers)) Leave(one);
                return;
            }
            if (ticks % 6 == 0)
            {
                bool first = walkers.Count == 0;
                foreach (List<object> list in Json.List(how, "lists"))
                {
                    object all = Read(list, true);
                    if (all == null) continue;
                    foreach (KeyValuePair<object, object> one in Reach.Children(all))
                    {
                        if (one.Value == null || walkers.ContainsKey(one.Value)) continue;
                        Walker walker = walkers[Unity.Hold(one.Value)] = Join(how, one.Value);
                        if (walker != null && Json.Write(list) == Json.Write(Json.Get(how, "friends"))) walker.Home = how["home"];
                    }
                }
                // Those who are in none of the lists were there from the start. Looking for them takes long, so it is done once, while the game loads.
                if (first && walkers.Count > 0)
                    foreach (object one in Unity.Every(Json.Text(how, "all")))
                    {
                        Walker walker = Join(how, one);
                        if (walker != null && !new List<Walker>(walkers.Values).Exists(i => i != null && i.Agent.Equals(walker.Agent))) walkers[Unity.Hold(one)] = walker;
                    }
            }
            foreach (KeyValuePair<object, Walker> one in new List<KeyValuePair<object, Walker>>(walkers))
            {
                if (!Unity.Alive(one.Key)) Leave(one);
                else if (one.Value == null)
                {
                    // It has just appeared and is not complete yet, or it never walks.
                    if (ticks % 30 == 0) walkers[one.Key] = Join(how, one.Key);
                }
                else if (Unity.Alive(one.Value.Agent))
                    try
                    {
                        Stand(how, one.Value);
                    }
                    catch (Exception)
                    {
                        // Not ready yet, and the others go on.
                    }
            }
        }

        static void Leave(KeyValuePair<object, Walker> one)
        {
            walkers.Remove(one.Key);
            foreach (object held in one.Value == null ? new[] { one.Key } : new[] { one.Key, one.Value.Agent, one.Value.Body }) Unity.Release(held);
        }

        static Walker Join(Dictionary<string, object> how, object one)
        {
            object agent = Get(how["agent"], one);
            return agent == null ? null : new Walker { Agent = Unity.Hold(agent), Body = Unity.Hold(Call(agent, "get_transform")) };
        }

        static void Stand(Dictionary<string, object> how, Walker one)
        {
            if (ticks % 6 == 0)
            {
                // Someone who sleeps in a bed or climbs through a door is not on the way.
                one.On = Is(how["if"], one.Agent);
                if (one.On) Steps(Json.List(how, "do"), new[] { one.Agent }, null);
            }
            if (!one.On) return;
            object at = Call(one.Body, "get_position");
            double x = Number(at, "x"), y = Number(at, "y"), z = Number(at, "z");
            if (x == one.X && y == one.Y && z == one.Z && ticks % 30 != 0) return;
            object way = Is(how["way"], one.Agent) ? Get(how["floor"], one.Agent) : Get(how["else"], x, y + 1, z);
            if (way == null) return;
            double floor = Convert.ToDouble(way, CultureInfo.InvariantCulture), best = floor, near = Number(how, "near", 0.7);
            // Where the game knows no way at all, it answers "endlessly far". Nobody comes back from there by walking.
            if (!Real(x + y + z + floor) || !one.Good && one.Home != null && Math.Abs(floor - y) > 1.5)
            {
                if (ticks % 30 != 0) return;
                object home = one.Good ? Made("Vector3", (float)one.X, (float)one.Y, (float)one.Z) : Get(one.Home);
                one.Good = false;
                if (home != null) Call(one.Agent, "Teleport", home, true);
                return;
            }
            object hits = Get(how["hits"], x, floor + near, z);
            bool found = false;
            if (hits != null)
                foreach (KeyValuePair<object, object> hit in Reach.Children(hits))
                {
                    double high = Number(Call(hit.Value, "get_point"), "y");
                    // What lies on top counts, but nothing that is higher than a step: that would be a table or the next floor.
                    if (floor - high < near && high - floor < 0.5 && (!found || high > best)) best = high;
                    found |= best == high;
                }
            double off = best - y;
            if (Math.Abs(off) > 0.01)
            {
                // A step of a stair is taken softly, a real fall is put right at once.
                y = Math.Abs(off) > 0.6 ? best : y + off * 0.4;
                Call(one.Body, "set_position", Made("Vector3", (float)x, (float)y, (float)z));
            }
            one.X = x;
            one.Y = y;
            one.Z = z;
            one.Good = true;
        }

        static bool Real(double number)
        {
            return !double.IsNaN(number) && !double.IsInfinity(number);
        }
    }
}
