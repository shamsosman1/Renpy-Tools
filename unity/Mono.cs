// The part of the connector for Unity games of the "Mono" kind: they run ordinary .NET libraries, so
// everything is reached by name with reflection. Only mscorlib is used, so one file fits all versions of
// Unity, and also games whose other libraries were cut down. C# 5, like the app.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;

namespace RenpyTools
{
    /// <summary>How to look into the things of the game, and to change them.</summary>
    static partial class Reach
    {
        const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        static readonly Dictionary<Assembly, bool> own = new Dictionary<Assembly, bool>();
        static List<FieldInfo> statics;

        static bool Own(Type type)
        {
            bool good;
            return own.TryGetValue(type.Assembly, out good) ? good : own[type.Assembly] = Values.Own(type.Assembly.GetName().Name);
        }

        /// <summary>The class of a thing, or null when it is not one of the game's own.</summary>
        public static string Kind(object thing)
        {
            return Own(thing.GetType()) ? thing.GetType().FullName : null;
        }

        public static object Class(string name)
        {
            // Libraries can bring a class with the same name as one of .NET, so not just the first one.
            Type other = null;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(name, false);
                if (type != null && Own(type)) return type;
                other = other ?? type;
            }
            return other;
        }

        /// <summary>A struct is only a copy of what the game has.</summary>
        public static bool Copy(object thing)
        {
            return thing.GetType().IsValueType;
        }

        public static bool OfUnity(object thing)
        {
            return Unity.Object.IsInstanceOfType(thing);
        }

        public static object Inner(object owner, object key)
        {
            var map = owner as IDictionary;
            if (map != null) return map[KeyIn(map, key)];
            var list = owner as IList;
            if (list != null) return list[Convert.ToInt32(key)];
            return Field(owner, (string)key).GetValue(owner is Type ? null : owner);
        }

        public static void Place(object owner, object key, object value)
        {
            var map = owner as IDictionary;
            var list = owner as IList;
            if (map != null) map[KeyIn(map, key)] = value;
            else if (list != null) list[Convert.ToInt32(key)] = value;
            else
            {
                FieldInfo field = Field(owner, (string)key);
                object target = owner is Type ? null : owner;
                // Many games keep "_gold" and let "Gold" tell the screen about a change. Ask that one first.
                PropertyInfo way = Way(field);
                if (way != null)
                    try
                    {
                        way.GetSetMethod(true).Invoke(target, new[] { value });
                        if (value.Equals(field.GetValue(target))) return;
                    }
                    catch (Exception e)
                    {
                        Unity.Log(e.Message);
                    }
                field.SetValue(target, value);
            }
        }

        static object KeyIn(IDictionary map, object key)
        {
            string text = Convert.ToString(key, CultureInfo.InvariantCulture);
            foreach (object one in map.Keys) if (Convert.ToString(one, CultureInfo.InvariantCulture) == text) return one;
            throw new Exception("not there: " + text);
        }

        /// <summary>See Values.Add.</summary>
        public static void Add(object owner, object key, object value)
        {
            Type[] kinds = owner.GetType().GetGenericArguments();
            ((IDictionary)owner)[Like(key, kinds[0])] = Like(value, kinds[1]);
        }

        static object Like(object value, Type type)
        {
            if (value == null || type.IsInstanceOfType(value)) return value;
            if (type.IsEnum) return value is string ? Enum.Parse(type, (string)value) : Enum.ToObject(type, value);
            return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
        }

        public static object Call(object owner, string name, List<object> args)
        {
            for (Type type = owner as Type ?? owner.GetType(); type != null; type = type.BaseType)
                foreach (MethodInfo method in type.GetMethods(All))
                {
                    ParameterInfo[] takes = method.GetParameters();
                    if (method.Name != name || takes.Length != args.Count || method.ContainsGenericParameters || method.IsStatic != owner is Type) continue;
                    var real = new object[args.Count];
                    bool fits = true;
                    for (int i = 0; i < real.Length; i++) fits &= Fits(args[i], takes[i].ParameterType);
                    if (!fits) continue;
                    for (int i = 0; i < real.Length; i++) real[i] = Like(args[i], takes[i].ParameterType);
                    try
                    {
                        return method.Invoke(owner is Type ? null : owner, real);
                    }
                    catch (TargetInvocationException e)
                    {
                        throw new Exception("The game says: " + e.InnerException.Message);
                    }
                }
            throw new Exception("not there: " + name);
        }

        public static object New(string name, List<object> args)
        {
            var type = Class(name) as Type;
            if (type == null) throw new Exception("not there: " + name);
            foreach (ConstructorInfo way in type.GetConstructors(All))
            {
                ParameterInfo[] takes = way.GetParameters();
                bool fits = !way.IsStatic && takes.Length == args.Count;
                for (int i = 0; fits && i < takes.Length; i++) fits = Fits(args[i], takes[i].ParameterType);
                if (!fits) continue;
                var real = new object[takes.Length];
                for (int i = 0; i < real.Length; i++) real[i] = Like(args[i], takes[i].ParameterType);
                return way.Invoke(real);
            }
            throw new Exception("not there: " + name);
        }

        /// <summary>The class itself, for a method that asks for one.</summary>
        public static object TypeOf(string name)
        {
            return Class(name);
        }

        /// <summary>A game can have several methods with one name.</summary>
        static bool Fits(object value, Type type)
        {
            return type.IsInstanceOfType(value) || type.IsEnum || (value == null ? !type.IsValueType : !(value is string) && Values.Simple(value) && (type.IsPrimitive || type == typeof(decimal)));
        }

        // Fields ----------------------------------------------------------------------------

        static readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();

        static FieldInfo Field(object owner, string name)
        {
            Type start = owner as Type ?? owner.GetType();
            string key = start.AssemblyQualifiedName + "\n" + name;
            FieldInfo field;
            if (fields.TryGetValue(key, out field)) return field;
            for (Type type = start; type != null; type = type.BaseType)
            {
                field = type.GetField(name, All) ?? type.GetField(Values.Hidden(name), All);
                if (field != null) return fields[key] = field;
            }
            throw new Exception("not there: " + name);
        }

        static readonly Dictionary<FieldInfo, PropertyInfo> ways = new Dictionary<FieldInfo, PropertyInfo>();

        /// <summary>The property that looks after a field, or null.</summary>
        static PropertyInfo Way(FieldInfo field)
        {
            PropertyInfo good;
            if (ways.TryGetValue(field, out good)) return good;
            if (Values.Plain(field.Name) == field.Name)
                foreach (PropertyInfo one in field.DeclaringType.GetProperties(All))
                    if (one.PropertyType == field.FieldType && one.GetSetMethod(true) != null && one.GetSetMethod(true).IsStatic == field.IsStatic && one.GetIndexParameters().Length == 0 && Values.Bare(one.Name) == Values.Bare(field.Name)) good = one;
            return ways[field] = good;
        }

        /// <summary>Whether it is worth looking at, before its value is asked for.</summary>
        static bool Worth(FieldInfo field)
        {
            Type type = field.FieldType;
            if (field.IsLiteral || type.IsPointer || typeof(Delegate).IsAssignableFrom(type) || type.IsEnum || typeof(MemberInfo).IsAssignableFrom(type)) return false;
            if (Unity.Object.IsAssignableFrom(type)) return false;  // it is found by itself
            if (Shared(type)) return false;
            return !(field.IsInitOnly && (type.IsPrimitive || type == typeof(string)));
        }

        static readonly Dictionary<Type, bool> shared = new Dictionary<Type, bool>();

        /// <summary>
        /// Work that Unity gives to several processor cores, and memory outside of .NET. A changed number
        /// in there does not fit the others any more, and Unity then ends the game at once.
        /// </summary>
        static bool Shared(Type type)
        {
            bool yes;
            if (!type.IsValueType || type.IsPrimitive) return false;
            if (shared.TryGetValue(type, out yes)) return yes;
            foreach (Type one in type.GetInterfaces()) yes |= one.Namespace == "Unity.Jobs" || one.Namespace == "UnityEngine.Jobs";
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                yes |= field.FieldType.IsPointer || (field.FieldType.Namespace ?? "").StartsWith("Unity.Collections", StringComparison.Ordinal);
            return shared[type] = yes;
        }

        /// <summary>What a value holds, when it is worth looking inside.</summary>
        public static IEnumerable<KeyValuePair<object, object>> Children(object thing)
        {
            var map = thing as IDictionary;
            var list = thing as IList;
            var found = new List<KeyValuePair<object, object>>();
            if (map != null)
            {
                if (map.Count <= Values.Long)
                    foreach (DictionaryEntry one in map)
                        if (one.Key is string || one.Key is int || one.Key is Enum) found.Add(new KeyValuePair<object, object>(one.Key is int ? one.Key : one.Key.ToString(), one.Value));
            }
            else if (list != null)
            {
                if (list.Count <= Values.Long && !(thing is Array && ((Array)thing).Rank > 1)) for (int i = 0; i < list.Count; i++) found.Add(new KeyValuePair<object, object>(i, list[i]));
            }
            else
            {
                for (Type type = thing.GetType(); type != null && Own(type); type = type.BaseType)
                    foreach (FieldInfo field in type.GetFields(All))
                        if (!field.IsStatic && Worth(field)) found.Add(new KeyValuePair<object, object>(Values.Plain(field.Name), field.GetValue(thing)));
            }
            return found;
        }

        public static IEnumerable<KeyValuePair<List<object>, object>> Statics()
        {
            foreach (FieldInfo field in StaticFields())
            {
                object value = null;
                try
                {
                    value = field.GetValue(null);
                }
                catch (Exception)
                {
                    // A class that cannot start here.
                }
                if (value != null) yield return new KeyValuePair<List<object>, object>(new List<object> { "static", field.DeclaringType.FullName, Values.Plain(field.Name) }, value);
            }
        }

        static List<FieldInfo> StaticFields()
        {
            if (statics != null) return statics;
            statics = new List<FieldInfo>();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types;
                }
                foreach (Type type in types)
                {
                    if (type == null) continue;
                    if (!Own(type)) break;
                    // Asking for a value starts a class that was not used yet. One with start-up code of its own is left alone.
                    if (type.IsEnum || type.ContainsGenericParameters || type.Name.StartsWith("<", StringComparison.Ordinal) || type.TypeInitializer != null && (type.Attributes & TypeAttributes.BeforeFieldInit) == 0) continue;
                    foreach (FieldInfo field in type.GetFields(All)) if (field.IsStatic && Worth(field)) statics.Add(field);
                }
            }
            return statics;
        }

        public static readonly IEqualityComparer<object> Same = new Twins();

        /// <summary>Compares by being the same thing, and never asks the game's own code.</summary>
        sealed class Twins : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) { return ReferenceEquals(a, b); }
            int IEqualityComparer<object>.GetHashCode(object a) { return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(a); }
        }
    }

    /// <summary>The few things of Unity that are needed, reached by name.</summary>
    static class Unity
    {
        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
        static readonly Dictionary<string, Type> types = new Dictionary<string, Type>();

        public static readonly Type Object = Find("UnityEngine.Object");
        static readonly MethodInfo alive = Object.GetMethod("op_Implicit", new[] { Object }), log = Find("UnityEngine.Debug").GetMethod("Log", new[] { typeof(object) }),
            all = Find("UnityEngine.Resources").GetMethod("FindObjectsOfTypeAll", new[] { typeof(Type) });
        static readonly PropertyInfo name = Object.GetProperty("name"), body = Find("UnityEngine.Component").GetProperty("gameObject"), scene = Find("UnityEngine.GameObject").GetProperty("scene");
        static readonly MethodInfo valid = scene.PropertyType.GetMethod("IsValid", Type.EmptyTypes);

        static Type Find(string called)
        {
            Type type;
            if (types.TryGetValue(called, out type)) return type;
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                type = assembly.GetType(called, false);
                if (type != null) return types[called] = type;
            }
            return null;
        }

        static object Read(Type type, string property)
        {
            return type.GetProperty(property, Any).GetValue(null, null);
        }

        static void Write(Type type, string property, object value)
        {
            type.GetProperty(property, Any).SetValue(null, value, null);
        }

        public static void Log(string text)
        {
            try
            {
                log.Invoke(null, new object[] { "renpytools: " + text });
            }
            catch (Exception)
            {
                // Only the log.
            }
        }

        /// <summary>Tells the app which game this is.</summary>
        public static void About(Dictionary<string, object> about)
        {
            Type app = Find("UnityEngine.Application");
            var data = (string)Read(app, "dataPath");
            about["folder"] = data.Substring(0, data.LastIndexOf('/')).Replace('/', '\\');
            about["name"] = Read(app, "productName");
            about["saves"] = ((string)Read(app, "persistentDataPath")).Replace('/', '\\');
            about["renpy"] = "Unity " + Read(app, "unityVersion");
            about["game"] = Read(app, "version");
            // Otherwise the game stands still while the user is in the panel, and cannot answer.
            Write(app, "runInBackground", true);
        }

        /// <summary>Only for tests.</summary>
        public static void Silence()
        {
            Write(Find("UnityEngine.AudioListener"), "volume", 0f);
        }

        /// <summary>From having the whole screen for itself to a window as large as the screen, where the app's button can be above it.</summary>
        public static void Share()
        {
            PropertyInfo mode = Find("UnityEngine.Screen").GetProperty("fullScreenMode", Any);
            if (mode != null && Convert.ToInt32(mode.GetValue(null, null)) == 0) mode.SetValue(null, Enum.ToObject(mode.PropertyType, 1), null);
        }

        /// <summary>Here nothing has to be done to keep a thing. See Il2Cpp.cs.</summary>
        public static object Hold(object thing)
        {
            return thing;
        }

        public static void Release(object thing)
        {
        }

        /// <summary>Everything that shows text.</summary>
        public static IEnumerable<object> Texts()
        {
            // Those that are not in a scene are never active, so nobody has to ask for that, which takes long.
            foreach (string kind in new[] { "TMPro.TMP_Text", "UnityEngine.UI.Text" })
                if (Find(kind) != null) foreach (object one in (IEnumerable)all.Invoke(null, new object[] { Find(kind) })) yield return one;
        }

        static readonly Dictionary<Type, PropertyInfo[]> showing = new Dictionary<Type, PropertyInfo[]>();

        /// <summary>What such a text shows right now, or null when it is not on the screen. This is asked very often.</summary>
        public static string Shown(object one)
        {
            if (!Alive(one)) return null;
            PropertyInfo[] of;
            if (!showing.TryGetValue(one.GetType(), out of)) showing[one.GetType()] = of = new[] { one.GetType().GetProperty("isActiveAndEnabled"), one.GetType().GetProperty("text", typeof(string)) };
            return (bool)of[0].GetValue(one, null) ? of[1].GetValue(one, null) as string : null;
        }

        /// <summary>Everything of a class in the open scenes.</summary>
        public static IEnumerable<object> Every(string kind)
        {
            if (Find(kind) != null) foreach (object one in (IEnumerable)all.Invoke(null, new object[] { Find(kind) })) if (InScene(one)) yield return one;
        }

        /// <summary>From now on this runs once in every picture of the game.</summary>
        public static void Each(Act tick)
        {
            SynchronizationContext main = SynchronizationContext.Current;
            if (main == null) throw new Exception("no main thread");
            PropertyInfo count = Find("UnityEngine.Time").GetProperty("frameCount", Any);
            SendOrPostCallback again = null;
            object picture = null;
            again = nothing =>
            {
                object now = count.GetValue(null, null);
                if (now.Equals(picture))
                {
                    // Unity 2017 goes on until nothing is waiting any more, so asking again at once would stop the game here.
                    ThreadPool.QueueUserWorkItem(wait =>
                    {
                        Thread.Sleep(5);
                        main.Post(again, null);
                    });
                    return;
                }
                picture = now;
                main.Post(again, null);
                tick();
            };
            main.Post(again, null);
        }

        /// <summary>False once Unity has thrown it away, for example with its scene.</summary>
        public static bool Alive(object thing)
        {
            return (bool)alive.Invoke(null, new[] { thing });
        }

        public static string NameOf(object thing)
        {
            return (string)name.GetValue(thing, null);
        }

        static bool InScene(object script)
        {
            return (bool)valid.Invoke(scene.GetValue(body.GetValue(script, null), null), null);
        }

        /// <summary>Those of exactly this class, also when it is one of data files.</summary>
        public static IEnumerable<object> Things(string kind)
        {
            Type type = Find(kind);
            bool script = type != null && Find("UnityEngine.MonoBehaviour").IsAssignableFrom(type);
            if (type != null) foreach (object one in (IEnumerable)all.Invoke(null, new object[] { type })) if (one.GetType() == type && (!script || InScene(one))) yield return one;
        }

        /// <summary>The scripts in the open scenes, without the patterns that new things are made from, and data files.</summary>
        public static IEnumerable<object> Things()
        {
            foreach (object thing in Every("UnityEngine.MonoBehaviour")) yield return thing;
            foreach (object thing in (IEnumerable)all.Invoke(null, new object[] { Find("UnityEngine.ScriptableObject") })) yield return thing;
        }
    }
}
