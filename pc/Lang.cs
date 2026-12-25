using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;

namespace RenpyTools
{
    /// <summary>
    /// The same as Lang.java, with the same file: a text is looked up by its English words when it
    /// is shown. "%s" stands for anything. What is not in the file stays English.
    /// </summary>
    static class Lang
    {
        public static readonly string[] Codes = { "en", "ar", "de", "es", "fr", "id", "pt", "ru", "zh" };
        public static readonly string[] Names = { "English", "العربية", "Deutsch", "Español", "Français", "Bahasa Indonesia", "Português (Brasil)", "Русский", "简体中文" };

        class Sentence
        {
            public Regex English;
            public string Other;
            public int Length;
        }

        static readonly object busy = new object();
        static string code = "en";
        static Dictionary<string, string> words = new Dictionary<string, string>();
        static List<Sentence> sentences = new List<Sentence>();

        /// <summary>What the user chose, or "" for the language of Windows.</summary>
        public static string Chosen
        {
            get { return Settings.Get("language") as string ?? ""; }
        }

        public static void Choose(string language)
        {
            Settings.Set("language", language);
            Load();
        }

        public static void Load()
        {
            string wanted = Chosen == "" ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName : Chosen;
            lock (busy) Read(Codes.Contains(wanted) ? wanted : "en");
        }

        static void Read(string wanted)
        {
            code = wanted;
            words = new Dictionary<string, string>();
            sentences = new List<Sentence>();
            string english = "";
            foreach (string line in Encoding.UTF8.GetString(App.Asset("languages.txt")).Split('\n'))
            {
                if (line.StartsWith("= ")) english = line.Substring(2).TrimEnd('\r').Replace("\\n", "\n");
                else if (line.StartsWith(code + " ")) Add(english, line.Substring(3).TrimEnd('\r').Replace("\\n", "\n"));
            }
            // The one with the most words of its own is the right one.
            sentences = sentences.OrderByDescending(i => i.Length).ToList();
        }

        static void Add(string english, string other)
        {
            if (!english.Contains("%s")) words[english] = other;
            else sentences.Add(new Sentence
            {
                English = new Regex("^" + Regex.Escape(english).Replace("%s", "(.+?)") + "$", RegexOptions.Singleline),
                Other = other,
                Length = english.Replace("%s", "").Length,
            });
        }

        /// <summary>The text in the user's language.</summary>
        public static string T(string english)
        {
            if (string.IsNullOrEmpty(english)) return "";
            lock (busy)
            {
                // The phone app taps, this one clicks. Only English has a word that fits just one.
                if (code == "en") return Regex.Replace(english, @"\b([Tt])ap\b", i => i.Groups[1].Value == "T" ? "Click" : "click");
                string done;
                if (words.TryGetValue(english, out done)) return done;
                done = english;
                foreach (Sentence sentence in sentences)
                {
                    Match found = sentence.English.Match(english);
                    if (!found.Success) continue;
                    done = Fill(sentence.Other, found);
                    break;
                }
                if (words.Count > 5000) Read(code);  // values that change all the time would pile up
                words[english] = done;
                return done;
            }
        }

        /// <summary>"%s" takes the parts in order, "%2$s" takes the second.</summary>
        static string Fill(string other, Match parts)
        {
            int next = 1;
            return Regex.Replace(other, @"%(?:(\d)\$)?s", gap =>
            {
                string part = parts.Groups[gap.Groups[1].Success ? int.Parse(gap.Groups[1].Value) : next++].Value, said = T(part);
                // Marks that keep an English name from turning around the words next to it.
                return Rtl && said == part ? "\u202A" + said + "\u202C" : said;
            });
        }

        public static bool Rtl
        {
            get { return code == "ar"; }
        }

        public static FlowDirection Direction
        {
            get { return Rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight; }
        }
    }
}
