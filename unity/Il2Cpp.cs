// The part of the connector for Unity games of the "IL2CPP" kind. Their code was turned into one big
// program file, GameAssembly.dll. That file can be asked for its classes, fields and methods by name
// (the functions of il2cpp), and this is how everything is reached here. It runs on the .NET Framework
// of Windows inside the game, see Start.cs. C# 5, like the app.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace RenpyTools
{
    /// <summary>The functions of il2cpp. The names are the ones that Unity gave them.</summary>
    static class Api
    {
        const string Dll = "GameAssembly.dll";
        const CallingConvention C = CallingConvention.Cdecl;

        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_domain_get();
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_domain_get_assemblies(IntPtr domain, out IntPtr count);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_thread_current();
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_assembly_get_image(IntPtr assembly);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_image_get_name(IntPtr image);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_image_get_class_count(IntPtr image);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_image_get_class(IntPtr image, IntPtr index);
        [DllImport(Dll, CallingConvention = C, CharSet = CharSet.Ansi)] public static extern IntPtr il2cpp_class_from_name(IntPtr image, string space, string name);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_from_type(IntPtr type);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_type(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_name(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_namespace(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_image(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_parent(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_declaring_type(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_element_class(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_fields(IntPtr klass, ref IntPtr at);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_methods(IntPtr klass, ref IntPtr at);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_get_static_field_data(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_class_enum_basetype(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_class_value_size(IntPtr klass, out int align);
        [DllImport(Dll, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool il2cpp_class_is_valuetype(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool il2cpp_class_is_enum(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool il2cpp_class_is_generic(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] [return: MarshalAs(UnmanagedType.I1)] public static extern bool il2cpp_class_is_assignable_from(IntPtr klass, IntPtr other);
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_runtime_class_init(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_field_get_name(IntPtr field);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_field_get_type(IntPtr field);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_field_get_flags(IntPtr field);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_field_get_offset(IntPtr field);
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_field_static_get_value(IntPtr field, IntPtr to);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_type_get_type(IntPtr type);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_type_get_object(IntPtr type);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_method_get_name(IntPtr method);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_method_get_param_count(IntPtr method);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_method_get_param(IntPtr method, int index);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_method_get_flags(IntPtr method, out int more);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr thing, IntPtr[] args, out IntPtr error);
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_format_exception(IntPtr error, byte[] text, int size);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_object_new(IntPtr klass);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_object_get_class(IntPtr thing);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_object_unbox(IntPtr thing);
        [DllImport(Dll, CallingConvention = C, CharSet = CharSet.Unicode)] public static extern IntPtr il2cpp_string_new_utf16(string text, int length);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_string_length(IntPtr text);
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_string_chars(IntPtr text);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_array_length(IntPtr array);
        [DllImport(Dll, CallingConvention = C)] public static extern int il2cpp_array_object_header_size();
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_gc_wbarrier_set_field(IntPtr thing, IntPtr at, IntPtr value);
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_gc_disable();
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_gc_enable();
        [DllImport(Dll, CallingConvention = C)] public static extern IntPtr il2cpp_gchandle_new(IntPtr thing, [MarshalAs(UnmanagedType.I1)] bool pinned);
        [DllImport(Dll, CallingConvention = C)] public static extern void il2cpp_gchandle_free(IntPtr handle);
        [DllImport(Dll, CallingConvention = C, CharSet = CharSet.Ansi)] public static extern IntPtr il2cpp_resolve_icall(string name);

        /// <summary>Names in il2cpp are UTF-8.</summary>
        public static string Text(IntPtr from)
        {
            if (from == IntPtr.Zero) return "";
            int length = 0;
            while (Marshal.ReadByte(from, length) != 0) length++;
            var data = new byte[length];
            Marshal.Copy(from, data, 0, length);
            return Encoding.UTF8.GetString(data);
        }

        public static IntPtr Plus(IntPtr at, long more)
        {
            return new IntPtr(at.ToInt64() + more);
        }
    }

    /// <summary>
    /// Something in the game's memory: an object, a struct inside of one, or a class with its static values.
    /// It is only good within one picture of the game, unless it came from Unity.Things.
    /// </summary>
    sealed class Thing
    {
        /// <summary>Where it begins. Fields are counted from here, also for a struct, which has no such beginning of its own.</summary>
        public IntPtr At, Class, Held;
        public bool Static;

        // The same thing of the game is a new one of these each time that it is read.
        public override bool Equals(object other)
        {
            var thing = other as Thing;
            return thing != null && thing.At == At && thing.Class == Class && thing.Static == Static;
        }

        public override int GetHashCode()
        {
            return At.GetHashCode();
        }
    }

    /// <summary>How to look into the things of the game, and to change them.</summary>
    static partial class Reach
    {
        /// <summary>A place that holds a value, and what kind of value.</summary>
        struct Cell
        {
            public IntPtr At, Type;
        }

        static readonly int Word = IntPtr.Size, Head = 2 * IntPtr.Size;

        // Classes -----------------------------------------------------------------------------

        static readonly Dictionary<IntPtr, bool> own = new Dictionary<IntPtr, bool>();
        static readonly Dictionary<IntPtr, string> names = new Dictionary<IntPtr, string>();
        static Dictionary<string, IntPtr> classes;
        static List<IntPtr> images;

        static bool Own(IntPtr klass)
        {
            IntPtr image = Api.il2cpp_class_get_image(klass);
            bool good;
            return own.TryGetValue(image, out good) ? good : own[image] = Values.Own(Api.Text(Api.il2cpp_image_get_name(image)));
        }

        static string FullName(IntPtr klass)
        {
            string name;
            if (names.TryGetValue(klass, out name)) return name;
            IntPtr around = Api.il2cpp_class_get_declaring_type(klass);
            string space = Api.Text(Api.il2cpp_class_get_namespace(klass));
            name = Api.Text(Api.il2cpp_class_get_name(klass));
            return names[klass] = around != IntPtr.Zero ? FullName(around) + "+" + name : space == "" ? name : space + "." + name;
        }

        static List<IntPtr> Images()
        {
            if (images != null) return images;
            images = new List<IntPtr>();
            IntPtr count, all = Api.il2cpp_domain_get_assemblies(Api.il2cpp_domain_get(), out count);
            for (int i = 0; i < count.ToInt64(); i++) images.Add(Api.il2cpp_assembly_get_image(Marshal.ReadIntPtr(all, i * Word)));
            return images;
        }

        /// <summary>The game's own classes by name.</summary>
        static Dictionary<string, IntPtr> Classes()
        {
            if (classes != null) return classes;
            classes = new Dictionary<string, IntPtr>();
            foreach (IntPtr image in Images())
            {
                if (!Values.Own(Api.Text(Api.il2cpp_image_get_name(image)))) continue;
                long count = Api.il2cpp_image_get_class_count(image).ToInt64();
                for (long i = 0; i < count; i++)
                {
                    IntPtr klass = Api.il2cpp_image_get_class(image, new IntPtr(i));
                    if (klass != IntPtr.Zero && !classes.ContainsKey(FullName(klass))) classes[FullName(klass)] = klass;
                }
            }
            return classes;
        }

        public static IntPtr Find(string name)
        {
            IntPtr klass;
            if (Classes().TryGetValue(name, out klass)) return klass;
            int dot = name.LastIndexOf('.');
            foreach (IntPtr image in Images())
            {
                klass = Api.il2cpp_class_from_name(image, dot < 0 ? "" : name.Substring(0, dot), name.Substring(dot + 1));
                if (klass != IntPtr.Zero) return Classes()[name] = klass;
            }
            return IntPtr.Zero;
        }

        public static object Class(string name)
        {
            IntPtr klass = Find(name);
            if (klass == IntPtr.Zero) return null;
            IntPtr data = Api.il2cpp_class_get_static_field_data(klass);
            if (data == IntPtr.Zero)
            {
                Api.il2cpp_runtime_class_init(klass);
                data = Api.il2cpp_class_get_static_field_data(klass);
            }
            return new Thing { At = data, Class = klass, Static = true };
        }

        public static string Kind(object thing)
        {
            IntPtr klass = ((Thing)thing).Class;
            return Own(klass) ? FullName(klass) : null;
        }

        /// <summary>Nothing is a copy here: also a struct is changed where it lies.</summary>
        public static bool Copy(object thing)
        {
            return false;
        }

        public static bool OfUnity(object thing)
        {
            return Api.il2cpp_class_is_assignable_from(Unity.Object, ((Thing)thing).Class);
        }

        sealed class Twins : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object a, object b) { return ((Thing)a).At == ((Thing)b).At && ((Thing)a).Class == ((Thing)b).Class; }
            int IEqualityComparer<object>.GetHashCode(object a) { return ((Thing)a).At.GetHashCode(); }
        }

        public static readonly IEqualityComparer<object> Same = new Twins();

        // Places ------------------------------------------------------------------------------

        /// <summary>The number that stands behind an enum, otherwise the type itself.</summary>
        static int Sort(IntPtr type)
        {
            int kind = Api.il2cpp_type_get_type(type);
            if (kind != 0x11) return kind;
            IntPtr klass = Api.il2cpp_class_from_type(type);
            return Api.il2cpp_class_is_enum(klass) ? 0x100 : kind;
        }

        static object Read(Cell cell)
        {
            switch (Sort(cell.Type))
            {
                case 2: return Marshal.ReadByte(cell.At) != 0;
                case 4: return (sbyte)Marshal.ReadByte(cell.At);
                case 5: return Marshal.ReadByte(cell.At);
                case 6: return Marshal.ReadInt16(cell.At);
                case 7: return (ushort)Marshal.ReadInt16(cell.At);
                case 8: return Marshal.ReadInt32(cell.At);
                case 9: return (uint)Marshal.ReadInt32(cell.At);
                case 10: return Marshal.ReadInt64(cell.At);
                case 11: return (ulong)Marshal.ReadInt64(cell.At);
                case 12: return BitConverter.ToSingle(BitConverter.GetBytes(Marshal.ReadInt32(cell.At)), 0);
                case 13: return BitConverter.Int64BitsToDouble(Marshal.ReadInt64(cell.At));
                case 14: return String(Marshal.ReadIntPtr(cell.At));
                case 0x11: case 0x12: case 0x14: case 0x15: case 0x1c: case 0x1d:
                    IntPtr klass = Api.il2cpp_class_from_type(cell.Type);
                    if (Api.il2cpp_class_is_valuetype(klass)) return new Thing { At = Api.Plus(cell.At, -Head), Class = klass };
                    IntPtr at = Marshal.ReadIntPtr(cell.At);
                    return at == IntPtr.Zero ? null : new Thing { At = at, Class = Api.il2cpp_object_get_class(at) };
                case 0x100: return Read(new Cell { At = cell.At, Type = Api.il2cpp_class_enum_basetype(Api.il2cpp_class_from_type(cell.Type)) });
                default: return null;  // characters and pointers
            }
        }

        static string String(IntPtr text)
        {
            return text == IntPtr.Zero ? null : Marshal.PtrToStringUni(Api.il2cpp_string_chars(text), Api.il2cpp_string_length(text));
        }

        static void Write(Cell cell, object value)
        {
            int sort = Sort(cell.Type);
            var thing = value as Thing;
            if (value == null || thing != null)
            {
                IntPtr klass = Api.il2cpp_class_from_type(cell.Type);
                if (Api.il2cpp_class_is_valuetype(klass) || thing != null && !Api.il2cpp_class_is_assignable_from(klass, thing.Class)) throw new Exception("This kind of value cannot be changed.");
                Api.il2cpp_gc_wbarrier_set_field(IntPtr.Zero, cell.At, thing == null ? IntPtr.Zero : thing.At);
                return;
            }
            if (sort == 14)
            {
                var text = (string)value;
                Api.il2cpp_gc_wbarrier_set_field(IntPtr.Zero, cell.At, Api.il2cpp_string_new_utf16(text, text.Length));
                return;
            }
            byte[] data = Bytes(cell.Type, value);
            Marshal.Copy(data, 0, cell.At, data.Length);
        }

        static byte[] Bytes(IntPtr type, object value)
        {
            CultureInfo any = CultureInfo.InvariantCulture;
            switch (Sort(type))
            {
                case 2: return new[] { (byte)(Convert.ToBoolean(value, any) ? 1 : 0) };
                case 4: return new[] { (byte)Convert.ToSByte(value, any) };
                case 5: return new[] { Convert.ToByte(value, any) };
                case 6: return BitConverter.GetBytes(Convert.ToInt16(value, any));
                case 7: return BitConverter.GetBytes(Convert.ToUInt16(value, any));
                case 8: return BitConverter.GetBytes(Convert.ToInt32(value, any));
                case 9: return BitConverter.GetBytes(Convert.ToUInt32(value, any));
                case 10: return BitConverter.GetBytes(Convert.ToInt64(value, any));
                case 11: return BitConverter.GetBytes(Convert.ToUInt64(value, any));
                case 12: return BitConverter.GetBytes(Convert.ToSingle(value, any));
                case 13: return BitConverter.GetBytes(Convert.ToDouble(value, any));
                case 0x100:
                    IntPtr klass = Api.il2cpp_class_from_type(type);
                    if (value is string)
                    {
                        foreach (KeyValuePair<long, string> one in Names(klass)) if (one.Value == (string)value) return Bytes(Api.il2cpp_class_enum_basetype(klass), one.Key);
                        throw new Exception("not there: " + value);
                    }
                    return Bytes(Api.il2cpp_class_enum_basetype(klass), value);
                default: throw new Exception("This kind of value cannot be changed.");
            }
        }

        static readonly Dictionary<IntPtr, Dictionary<long, string>> enums = new Dictionary<IntPtr, Dictionary<long, string>>();

        static Dictionary<long, string> Names(IntPtr klass)
        {
            Dictionary<long, string> found;
            if (enums.TryGetValue(klass, out found)) return found;
            found = new Dictionary<long, string>();
            IntPtr at = IntPtr.Zero, field, room = Marshal.AllocHGlobal(16);
            while ((field = Api.il2cpp_class_get_fields(klass, ref at)) != IntPtr.Zero)
            {
                if ((Api.il2cpp_field_get_flags(field) & 0x40) == 0) continue;
                Marshal.WriteInt64(room, 0);
                Api.il2cpp_field_static_get_value(field, room);
                found[Convert.ToInt64(Read(new Cell { At = room, Type = Api.il2cpp_class_enum_basetype(klass) }))] = Api.Text(Api.il2cpp_field_get_name(field));
            }
            Marshal.FreeHGlobal(room);
            return enums[klass] = found;
        }

        /// <summary>A key as it is written in a path: a text or a number. Null when it is neither.</summary>
        static object Key(Cell cell)
        {
            if (Sort(cell.Type) != 0x100)
            {
                object value = Read(cell);
                return value is string || value is int ? value : null;
            }
            IntPtr klass = Api.il2cpp_class_from_type(cell.Type);
            long number = Convert.ToInt64(Read(new Cell { At = cell.At, Type = Api.il2cpp_class_enum_basetype(klass) }));
            string name;
            return Names(klass).TryGetValue(number, out name) ? name : number.ToString(CultureInfo.InvariantCulture);
        }

        // Fields ------------------------------------------------------------------------------

        static readonly Dictionary<string, IntPtr> fields = new Dictionary<string, IntPtr>();

        static IntPtr Field(IntPtr klass, string name)
        {
            string key = klass + "\n" + name;
            IntPtr field;
            if (fields.TryGetValue(key, out field)) return field;
            for (IntPtr type = klass; type != IntPtr.Zero; type = Api.il2cpp_class_get_parent(type))
            {
                IntPtr at = IntPtr.Zero;
                while ((field = Api.il2cpp_class_get_fields(type, ref at)) != IntPtr.Zero)
                    if (Values.Plain(Api.Text(Api.il2cpp_field_get_name(field))) == name) return fields[key] = field;
            }
            return fields[key] = IntPtr.Zero;
        }

        static Cell Place(Thing owner, IntPtr field)
        {
            return new Cell { At = Api.Plus(owner.At, Api.il2cpp_field_get_offset(field).ToInt64()), Type = Api.il2cpp_field_get_type(field) };
        }

        static Thing Part(Thing owner, params string[] any)
        {
            foreach (string name in any)
            {
                IntPtr field = Field(owner.Class, name);
                if (field != IntPtr.Zero) return Read(Place(owner, field)) as Thing;
            }
            return null;
        }

        static int Count(Thing owner, params string[] any)
        {
            foreach (string name in any)
            {
                IntPtr field = Field(owner.Class, name);
                if (field != IntPtr.Zero) return (int)Read(Place(owner, field));
            }
            return 0;
        }

        // Arrays, lists and maps ----------------------------------------------------------------

        static bool IsArray(Thing thing)
        {
            return Api.il2cpp_type_get_type(Api.il2cpp_class_get_type(thing.Class)) == 0x1d;
        }

        static string Known(Thing thing)
        {
            string found;
            if (known.TryGetValue(thing.Class, out found)) return found;
            // Some games build their own kind of list or map on top of the usual one.
            for (IntPtr klass = thing.Class; klass != IntPtr.Zero; klass = Api.il2cpp_class_get_parent(klass))
            {
                string name = Api.Text(Api.il2cpp_class_get_name(klass));
                if (name.IndexOf('`') > 0 && Api.Text(Api.il2cpp_class_get_namespace(klass)) == "System.Collections.Generic") return known[thing.Class] = name;
            }
            return known[thing.Class] = "";
        }

        static readonly Dictionary<IntPtr, string> known = new Dictionary<IntPtr, string>();

        static List<Cell> Elements(Thing array, int most)
        {
            var found = new List<Cell>();
            if (array == null) return found;
            IntPtr klass = Api.il2cpp_class_get_element_class(array.Class), type = Api.il2cpp_class_get_type(klass);
            int align, size = Api.il2cpp_class_is_valuetype(klass) ? Api.il2cpp_class_value_size(klass, out align) : Word, count = Math.Min(most, Api.il2cpp_array_length(array.At));
            for (int i = 0; i < count; i++) found.Add(new Cell { At = Api.Plus(array.At, Api.il2cpp_array_object_header_size() + (long)i * size), Type = type });
            return found;
        }

        /// <summary>What is in an array, a list or a map. Null for all other things.</summary>
        static List<KeyValuePair<object, Cell>> Items(Thing thing)
        {
            string known = thing.Static ? "" : Known(thing);
            bool array = !thing.Static && known == "" && IsArray(thing);
            if (!array && known != "List`1" && known != "Dictionary`2") return null;
            var found = new List<KeyValuePair<object, Cell>>();
            if (known == "Dictionary`2")
            {
                int count = Count(thing, "_count", "count");
                if (count > Values.Long) return found;
                foreach (Cell one in Elements(Part(thing, "_entries", "entries"), count))
                {
                    var entry = (Thing)Read(one);
                    // Below zero, or below -1 for the next one, are the empty places.
                    if (Convert.ToInt64(Read(Place(entry, Field(entry.Class, "next")))) < -1 || Convert.ToInt32(Read(Place(entry, Field(entry.Class, "hashCode")))) == -1) continue;
                    object key = Key(Place(entry, Field(entry.Class, "key")));
                    if (key != null) found.Add(new KeyValuePair<object, Cell>(key, Place(entry, Field(entry.Class, "value"))));
                }
                return found;
            }
            List<Cell> cells = array ? Elements(thing, int.MaxValue) : Elements(Part(thing, "_items"), Count(thing, "_size"));
            if (cells.Count <= Values.Long) for (int i = 0; i < cells.Count; i++) found.Add(new KeyValuePair<object, Cell>(i, cells[i]));
            return found;
        }

        static Cell In(Thing owner, object key)
        {
            string text = Convert.ToString(key, CultureInfo.InvariantCulture);
            // A game asks a map of texts directly, and so do we: reading all of it first takes a thousand times as long.
            if (key is string && !owner.Static && Known(owner) == "Dictionary`2")
                foreach (IntPtr way in Named(owner, "FindEntry", 1))
                {
                    if (Sort(Api.il2cpp_method_get_param(way, 0)) != 14) break;
                    int at = Convert.ToInt32(Invoke(way, owner, new List<object> { text }));
                    if (at < 0) throw new Exception("not there: " + text);
                    Thing all = Part(owner, "_entries", "entries");
                    IntPtr klass = Api.il2cpp_class_get_element_class(all.Class);
                    int align, size = Api.il2cpp_class_value_size(klass, out align);
                    var entry = (Thing)Read(new Cell { At = Api.Plus(all.At, Api.il2cpp_array_object_header_size() + (long)at * size), Type = Api.il2cpp_class_get_type(klass) });
                    return Place(entry, Field(entry.Class, "value"));
                }
            List<KeyValuePair<object, Cell>> items = Items(owner);
            if (items != null)
            {
                foreach (KeyValuePair<object, Cell> one in items) if (Convert.ToString(one.Key, CultureInfo.InvariantCulture) == text) return one.Value;
                throw new Exception("not there: " + text);
            }
            IntPtr field = Field(owner.Class, text);
            if (field == IntPtr.Zero || (Api.il2cpp_field_get_flags(field) & 0x10) != 0 != owner.Static || owner.At == IntPtr.Zero) throw new Exception("not there: " + text);
            return Place(owner, field);
        }

        public static object Inner(object owner, object key)
        {
            return Read(In((Thing)owner, key));
        }

        public static void Place(object owner, object key, object value)
        {
            var thing = (Thing)owner;
            Cell cell = In(thing, key);
            // Many games keep "_gold" and let "Gold" tell the screen about a change. Ask that one first.
            IntPtr way = Items(thing) == null && value != null ? Way(thing, (string)key, cell.Type) : IntPtr.Zero;
            if (way != IntPtr.Zero)
                try
                {
                    Invoke(way, thing, new List<object> { value });
                    if (value.Equals(Read(cell))) return;
                }
                catch (Exception e)
                {
                    Unity.Log(e.Message);
                }
            Write(cell, value);
        }

        public static void Add(object owner, object key, object value)
        {
            Call(owner, "set_Item", new List<object> { key, value });
        }

        static readonly Dictionary<string, IntPtr> ways = new Dictionary<string, IntPtr>();

        /// <summary>The property that looks after a field, or nothing.</summary>
        static IntPtr Way(Thing owner, string name, IntPtr type)
        {
            IntPtr good, field = Field(owner.Class, name);
            string key = owner.Class + "\n" + name;
            if (ways.TryGetValue(key, out good)) return good;
            if (Values.Plain(Api.Text(Api.il2cpp_field_get_name(field))) == Api.Text(Api.il2cpp_field_get_name(field)))
                foreach (IntPtr method in Methods(owner.Class))
                {
                    string called = Api.Text(Api.il2cpp_method_get_name(method));
                    int more;
                    if (called.StartsWith("set_", StringComparison.Ordinal) && Values.Bare(called.Substring(4)) == Values.Bare(name) && Api.il2cpp_method_get_param_count(method) == 1
                        && (Api.il2cpp_method_get_flags(method, out more) & 0x10) != 0 == owner.Static
                        && Api.il2cpp_class_from_type(Api.il2cpp_method_get_param(method, 0)) == Api.il2cpp_class_from_type(type)) good = method;
                }
            return ways[key] = good;
        }

        /// <summary>Whether it is worth looking at, before its value is asked for.</summary>
        static bool Worth(IntPtr field, int flags)
        {
            if ((flags & 0x40) != 0) return false;
            IntPtr type = Api.il2cpp_field_get_type(field);
            int kind = Sort(type);
            if (kind == 0x100 || kind == 0x0f || kind == 0x18 || kind == 0x19 || kind == 0x1b) return false;
            bool simple = kind >= 2 && kind <= 14;
            if (!simple)
            {
                IntPtr klass = Api.il2cpp_class_from_type(type);
                if (klass == IntPtr.Zero || Api.il2cpp_class_is_assignable_from(Unity.Object, klass) || Unity.Delegate != IntPtr.Zero && Api.il2cpp_class_is_assignable_from(Unity.Delegate, klass)) return false;
                if (Api.il2cpp_class_is_valuetype(klass) && Shared(klass)) return false;
            }
            return !((flags & 0x20) != 0 && simple);
        }

        static readonly Dictionary<IntPtr, bool> shared = new Dictionary<IntPtr, bool>();

        /// <summary>Memory outside of .NET that several processor cores work with. A change in there ends the game.</summary>
        static bool Shared(IntPtr klass)
        {
            bool yes;
            if (shared.TryGetValue(klass, out yes)) return yes;
            IntPtr at = IntPtr.Zero, field;
            while ((field = Api.il2cpp_class_get_fields(klass, ref at)) != IntPtr.Zero)
            {
                if ((Api.il2cpp_field_get_flags(field) & 0x10) != 0) continue;
                IntPtr type = Api.il2cpp_field_get_type(field);
                int kind = Api.il2cpp_type_get_type(type);
                yes |= kind == 0x0f || (kind == 0x11 || kind == 0x15) && Api.Text(Api.il2cpp_class_get_namespace(Api.il2cpp_class_from_type(type))).StartsWith("Unity.Collections", StringComparison.Ordinal);
            }
            return shared[klass] = yes;
        }

        /// <summary>What a value holds, when it is worth looking inside.</summary>
        public static IEnumerable<KeyValuePair<object, object>> Children(object owner)
        {
            var thing = (Thing)owner;
            var found = new List<KeyValuePair<object, object>>();
            List<KeyValuePair<object, Cell>> items = Items(thing);
            if (items != null)
            {
                foreach (KeyValuePair<object, Cell> one in items) found.Add(new KeyValuePair<object, object>(one.Key, Read(one.Value)));
                return found;
            }
            for (IntPtr klass = thing.Class; klass != IntPtr.Zero && Own(klass); klass = thing.Static ? IntPtr.Zero : Api.il2cpp_class_get_parent(klass))
            {
                IntPtr at = IntPtr.Zero, field;
                while ((field = Api.il2cpp_class_get_fields(klass, ref at)) != IntPtr.Zero)
                {
                    int flags = Api.il2cpp_field_get_flags(field);
                    if ((flags & 0x10) != 0 == thing.Static && Api.il2cpp_field_get_offset(field).ToInt64() >= 0 && (int)Api.il2cpp_field_get_offset(field).ToInt64() != -1 && Worth(field, flags))
                        found.Add(new KeyValuePair<object, object>(Values.Plain(Api.Text(Api.il2cpp_field_get_name(field))), Read(Place(thing, field))));
                }
            }
            return found;
        }

        public static IEnumerable<KeyValuePair<List<object>, object>> Statics()
        {
            foreach (KeyValuePair<string, IntPtr> one in new List<KeyValuePair<string, IntPtr>>(Classes()))
            {
                // Without this the class was not used yet, and it is left alone.
                IntPtr data = Api.il2cpp_class_is_generic(one.Value) || !Own(one.Value) || one.Key.IndexOf('<') >= 0 ? IntPtr.Zero : Api.il2cpp_class_get_static_field_data(one.Value);
                if (data == IntPtr.Zero) continue;
                foreach (KeyValuePair<object, object> inner in Children(new Thing { At = data, Class = one.Value, Static = true }))
                    if (inner.Value != null) yield return new KeyValuePair<List<object>, object>(new List<object> { "static", one.Key, inner.Key }, inner.Value);
            }
        }

        // Methods -----------------------------------------------------------------------------

        static IEnumerable<IntPtr> Methods(IntPtr klass)
        {
            for (; klass != IntPtr.Zero; klass = Api.il2cpp_class_get_parent(klass))
            {
                IntPtr at = IntPtr.Zero, method;
                while ((method = Api.il2cpp_class_get_methods(klass, ref at)) != IntPtr.Zero) yield return method;
            }
        }

        static readonly Dictionary<string, List<IntPtr>> named = new Dictionary<string, List<IntPtr>>();

        /// <summary>The methods with this name that take so many things. Comparing all names of a class takes longer than most calls, so they are kept.</summary>
        static List<IntPtr> Named(Thing thing, string name, int count)
        {
            List<IntPtr> found;
            string key = thing.Class + (thing.Static ? "s" : "o") + count + name;
            if (named.TryGetValue(key, out found)) return found;
            found = new List<IntPtr>();
            int more;
            foreach (IntPtr method in Methods(thing.Class))
                if (Api.il2cpp_method_get_param_count(method) == count && Api.Text(Api.il2cpp_method_get_name(method)) == name && (Api.il2cpp_method_get_flags(method, out more) & 0x10) != 0 == thing.Static) found.Add(method);
            return named[key] = found;
        }

        public static object Call(object owner, string name, List<object> args)
        {
            var thing = (Thing)owner;
            foreach (IntPtr method in Named(thing, name, args.Count))
            {
                bool fits = true;
                for (int i = 0; i < args.Count; i++)
                {
                    int sort = Sort(Api.il2cpp_method_get_param(method, i));
                    fits &= sort == 0x100 || (args[i] is string ? sort == 14 : Values.Simple(args[i]) ? sort > 1 && sort < 14 : sort > 14);
                }
                if (fits) return Invoke(method, thing, args);
            }
            throw new Exception("not there: " + name);
        }

        public static object New(string name, List<object> args)
        {
            IntPtr klass = Find(name);
            if (klass == IntPtr.Zero) throw new Exception("not there: " + name);
            var thing = new Thing { At = Api.il2cpp_object_new(klass), Class = klass };
            Call(thing, ".ctor", args);
            return thing;
        }

        /// <summary>The class itself, for a method that asks for one.</summary>
        public static object TypeOf(string name)
        {
            IntPtr type = Find(name) == IntPtr.Zero ? IntPtr.Zero : Api.il2cpp_type_get_object(Api.il2cpp_class_get_type(Find(name)));
            return type == IntPtr.Zero ? null : new Thing { At = type, Class = Api.il2cpp_object_get_class(type) };
        }

        /// <summary>Has the game run one of its methods. An error in there comes back as an exception.</summary>
        public static object Invoke(IntPtr method, Thing owner, List<object> args)
        {
            var real = new IntPtr[args.Count];
            var room = new List<IntPtr>();
            try
            {
                for (int i = 0; i < real.Length; i++)
                {
                    var text = args[i] as string;
                    IntPtr type = Api.il2cpp_method_get_param(method, i);
                    if (args[i] == null) real[i] = IntPtr.Zero;
                    else if (args[i] is IntPtr) real[i] = (IntPtr)args[i];
                    else if (args[i] is Thing) real[i] = Api.Plus(((Thing)args[i]).At, Api.il2cpp_class_is_valuetype(((Thing)args[i]).Class) ? Head : 0);
                    else if (text != null && Sort(type) == 14) real[i] = Api.il2cpp_string_new_utf16(text, text.Length);
                    else
                    {
                        byte[] data = Bytes(type, args[i]);
                        real[i] = Marshal.AllocHGlobal(16);
                        room.Add(real[i]);
                        Marshal.Copy(data, 0, real[i], data.Length);
                    }
                }
                IntPtr error, back = Api.il2cpp_runtime_invoke(method, owner == null || owner.Static ? IntPtr.Zero : Api.il2cpp_class_is_valuetype(owner.Class) ? Api.Plus(owner.At, Head) : owner.At, real, out error);
                if (error != IntPtr.Zero)
                {
                    var text = new byte[600];
                    Api.il2cpp_format_exception(error, text, text.Length - 1);
                    throw new Exception("The game says: " + Encoding.UTF8.GetString(text).TrimEnd('\0'));
                }
                if (back == IntPtr.Zero) return null;
                IntPtr klass = Api.il2cpp_object_get_class(back), kind = Api.il2cpp_class_get_type(klass);
                if (Api.il2cpp_type_get_type(kind) == 14) return String(back);
                return Api.il2cpp_class_is_valuetype(klass) ? Read(new Cell { At = Api.il2cpp_object_unbox(back), Type = kind }) : new Thing { At = back, Class = klass };
            }
            finally
            {
                foreach (IntPtr one in room) Marshal.FreeHGlobal(one);
            }
        }

        public static IEnumerable<Thing> Array(object thing)
        {
            if (thing != null) foreach (Cell one in Elements((Thing)thing, int.MaxValue)) if (Read(one) is Thing) yield return (Thing)Read(one);
        }
    }

    /// <summary>The few things of Unity that are needed. A game keeps only the parts of Unity that it uses, so each one may be missing.</summary>
    static class Unity
    {
        public static readonly IntPtr Object = Reach.Find("UnityEngine.Object"), Delegate = Reach.Find("System.Delegate");
        static readonly List<IntPtr> handles = new List<IntPtr>();
        static Act each;

        static object Ask(string type, string method, params object[] args)
        {
            object owner = Reach.Class(type);
            return owner == null ? null : Reach.Call(owner, method, new List<object>(args));
        }

        static string Try(string property)
        {
            try
            {
                return Ask("UnityEngine.Application", "get_" + property) as string;
            }
            catch (Exception)
            {
                return null;
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetByte(byte value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetFloat(float value);

        public static void About(Dictionary<string, object> about)
        {
            string exe = Process.GetCurrentProcess().MainModule.FileName, folder = Path.GetDirectoryName(exe);
            string info = Path.Combine(folder, Path.GetFileNameWithoutExtension(exe) + "_Data", "app.info");
            string[] lines = File.Exists(info) ? File.ReadAllLines(info) : new[] { "", "" };
            about["folder"] = folder;
            about["name"] = Try("productName") ?? lines[1];
            string saves = Try("persistentDataPath");
            about["saves"] = saves != null ? saves.Replace('/', '\\') : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", lines[0], lines[1]);
            about["renpy"] = "Unity " + (Try("unityVersion") ?? FileVersionInfo.GetVersionInfo(Path.Combine(folder, "UnityPlayer.dll")).FileVersion);
            about["game"] = Try("version") ?? "";
            IntPtr run = Api.il2cpp_resolve_icall("UnityEngine.Application::set_runInBackground");
            if (run != IntPtr.Zero) ((SetByte)Marshal.GetDelegateForFunctionPointer(run, typeof(SetByte)))(1);
        }

        static SetFloat volume;

        public static void Silence()
        {
            IntPtr at = volume == null ? Api.il2cpp_resolve_icall("UnityEngine.AudioListener::set_volume") : IntPtr.Zero;
            if (at != IntPtr.Zero) volume = (SetFloat)Marshal.GetDelegateForFunctionPointer(at, typeof(SetFloat));
            if (volume != null) volume(0);
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetNumber();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void SetNumber(int value);
        static GetNumber mode;
        static SetNumber setMode;

        /// <summary>From having the whole screen for itself to a window as large as the screen, where the app's button can be above it.</summary>
        public static void Share()
        {
            if (mode == null)
            {
                IntPtr get = Api.il2cpp_resolve_icall("UnityEngine.Screen::get_fullScreenMode"), set = Api.il2cpp_resolve_icall("UnityEngine.Screen::set_fullScreenMode");
                mode = get == IntPtr.Zero || set == IntPtr.Zero ? () => 1 : (GetNumber)Marshal.GetDelegateForFunctionPointer(get, typeof(GetNumber));
                if (set != IntPtr.Zero) setMode = (SetNumber)Marshal.GetDelegateForFunctionPointer(set, typeof(SetNumber));
            }
            if (mode() == 0) setMode(1);
        }

        /// <summary>Keeps a thing from being tidied away while only this file knows it. shortcut: only walkers are released again, the rest is a few thousand lines at most.</summary>
        public static object Hold(object thing)
        {
            Release(thing);
            if (thing is Thing) ((Thing)thing).Held = Api.il2cpp_gchandle_new(((Thing)thing).At, false);
            return thing;
        }

        /// <summary>The game may clear it away again.</summary>
        public static void Release(object thing)
        {
            var held = thing as Thing;
            if (held == null || held.Held == IntPtr.Zero) return;
            Api.il2cpp_gchandle_free(held.Held);
            held.Held = IntPtr.Zero;
        }

        static readonly List<IntPtr> shown = new List<IntPtr>();

        /// <summary>Everything that shows text.</summary>
        public static IEnumerable<object> Texts()
        {
            return All(shown, "TMPro.TMP_Text", "UnityEngine.UI.Text");
        }

        /// <summary>What such a text shows right now, or null when it is not on the screen. This is asked very often.</summary>
        public static string Shown(object one)
        {
            return Alive(one) && (bool)Reach.Call(one, "get_isActiveAndEnabled", none) ? Reach.Call(one, "get_text", none) as string : null;
        }

        static readonly List<object> none = new List<object>();
        static readonly Dictionary<string, List<IntPtr>> every = new Dictionary<string, List<IntPtr>>();

        /// <summary>Everything of a class in the open scenes.</summary>
        public static IEnumerable<object> Every(string kind)
        {
            if (!every.ContainsKey(kind)) every[kind] = new List<IntPtr>();
            return All(every[kind], kind);
        }

        /// <summary>Everything of these kinds, held because it is used again in later pictures. What was held before is let go.</summary>
        static IEnumerable<object> All(List<IntPtr> held, params string[] kinds)
        {
            foreach (IntPtr handle in held) Api.il2cpp_gchandle_free(handle);
            held.Clear();
            foreach (string kind in kinds)
            {
                if (Reach.Find(kind) == IntPtr.Zero) continue;
                IntPtr type = Api.il2cpp_type_get_object(Api.il2cpp_class_get_type(Reach.Find(kind)));
                foreach (Thing thing in Reach.Array(Ask("UnityEngine.Resources", "FindObjectsOfTypeAll", new Thing { At = type, Class = Api.il2cpp_object_get_class(type) })))
                {
                    if (!Alive(thing)) continue;
                    // Texts are not the game's own kind of thing, and those that are in no scene are never active.
                    if (held != shown && (Reach.Kind(thing) == null || kind != "UnityEngine.ScriptableObject" && !InScene(thing))) continue;
                    held.Add(Api.il2cpp_gchandle_new(thing.At, false));
                    yield return thing;
                }
            }
        }

        public static void Each(Act tick)
        {
            each = tick;
        }

        /// <summary>Start.cs calls this again and again on the main thread. The game may not tidy up its memory in between.</summary>
        public static void Tick()
        {
            Api.il2cpp_gc_disable();
            try
            {
                if (each == null) UnityLink.Start();
                else each();
            }
            finally
            {
                Api.il2cpp_gc_enable();
            }
        }

        /// <summary>Whether the game has come so far that it can be asked something. Only for the main thread.</summary>
        public static bool Ready()
        {
            return Api.il2cpp_domain_get() != IntPtr.Zero && Api.il2cpp_thread_current() != IntPtr.Zero;
        }

        static int logged;

        public static void Log(string text)
        {
            if (logged++ < 200) Start.Log(text);
        }

        /// <summary>False once Unity has thrown it away, for example with its scene.</summary>
        public static bool Alive(object thing)
        {
            var here = (Thing)thing;
            return Convert.ToInt64(Marshal.ReadIntPtr(here.At, Cached()).ToInt64()) != 0;
        }

        static int cached;

        static int Cached()
        {
            if (cached != 0) return cached;
            IntPtr at = IntPtr.Zero, field;
            while ((field = Api.il2cpp_class_get_fields(Object, ref at)) != IntPtr.Zero)
                if (Api.Text(Api.il2cpp_field_get_name(field)) == "m_CachedPtr") cached = (int)Api.il2cpp_field_get_offset(field).ToInt64();
            return cached;
        }

        public static string NameOf(object thing)
        {
            return Reach.Call(thing, "get_name", new List<object>()) as string ?? "";
        }

        static bool InScene(object script)
        {
            try
            {
                object body = Reach.Call(script, "get_gameObject", new List<object>()), scene = body == null ? null : Reach.Call(body, "get_scene", new List<object>());
                return scene == null || Marshal.ReadInt32(Api.Plus(((Thing)scene).At, 2 * IntPtr.Size)) != 0;
            }
            catch (Exception)
            {
                return true;  // this game does not have that part of Unity
            }
        }

        /// <summary>Those of exactly this class, also its data files. Kept apart from what Every holds.</summary>
        public static IEnumerable<object> Things(string kind)
        {
            string key = "only " + kind;
            if (!every.ContainsKey(key)) every[key] = new List<IntPtr>();
            foreach (object thing in All(every[key], kind)) if (Reach.Kind(thing) == kind) yield return thing;
        }

        /// <summary>The scripts in the open scenes, without the patterns that new things are made from, and data files.</summary>
        public static IEnumerable<object> Things()
        {
            return All(handles, "UnityEngine.MonoBehaviour", "UnityEngine.ScriptableObject");
        }
    }
}
