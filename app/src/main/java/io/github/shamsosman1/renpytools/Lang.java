package io.github.shamsosman1.renpytools;

import android.content.Context;
import android.content.SharedPreferences;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.view.View;

import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * The language of the app. The code, the games and the log speak English. A text is looked up in
 * assets/languages.txt when it is shown, so texts that come from an editor in a game work the same
 * way. "%s" in a key stands for anything, and what it stands for is looked up too. A text that is
 * not in the file stays English.
 */
final class Lang {

    /** The codes in that file, and what the languages call themselves. */
    static final String[] CODES = {"en", "ar", "de", "es", "fr", "id", "pt", "ru", "zh"};
    static final String[] NAMES = {"English", "العربية", "Deutsch", "Español", "Français", "Bahasa Indonesia", "Português (Brasil)", "Русский", "简体中文"};

    private static final class Sentence {
        Pattern english;
        String other;
        int length;
    }

    private static String code;
    private static Map<String, String> words;
    private static List<Sentence> sentences;

    private static SharedPreferences kept() {
        return App.context.getSharedPreferences("settings", Context.MODE_PRIVATE);
    }

    /** What the user chose, or "" for the phone's own language. */
    static String chosen() {
        return kept().getString("language", "");
    }

    static void choose(String language) {
        kept().edit().putString("language", language).apply();
        load();
    }

    /** The language in use. */
    static synchronized String now() {
        if (code == null) load();
        return code;
    }

    /** Follows the user's choice, or the phone. */
    static synchronized void load() {
        String wanted = chosen();
        // Not the locale of this app's own screens, which follows this class.
        if (wanted.isEmpty()) wanted = Resources.getSystem().getConfiguration().getLocales().get(0).getLanguage();
        if (wanted.equals("in")) wanted = "id";  // the old code for Indonesian
        if (!Arrays.asList(CODES).contains(wanted)) wanted = "en";
        if (!wanted.equals(code)) read(wanted);
    }

    private static void read(String wanted) {
        code = wanted;
        words = new HashMap<>();
        sentences = new ArrayList<>();
        if (code.equals("en")) return;
        String english = "";
        try {
            for (String line : new String(App.asset("languages.txt"), StandardCharsets.UTF_8).split("\r?\n")) {
                if (line.startsWith("= ")) english = line.substring(2).replace("\\n", "\n");
                else if (line.startsWith(code + " ")) add(english, line.substring(3).replace("\\n", "\n"));
            }
        } catch (IOException e) {
            App.log("languages: " + e);
        }
        // The one with the most words of its own is the right one.
        sentences.sort((a, b) -> b.length - a.length);
    }

    private static void add(String english, String other) {
        if (!english.contains("%s")) {
            words.put(english, other);
            return;
        }
        Sentence sentence = new Sentence();
        sentence.english = Pattern.compile("\\Q" + english.replace("%s", "\\E(.+?)\\Q") + "\\E", Pattern.DOTALL);
        sentence.other = other;
        sentence.length = english.replace("%s", "").length();
        sentences.add(sentence);
    }

    /** The text in the user's language. */
    static synchronized String t(String english) {
        if (english == null || english.isEmpty() || now().equals("en")) return english;
        String done = words.get(english);
        if (done != null) return done;
        done = english;
        for (Sentence sentence : sentences) {
            Matcher is = sentence.english.matcher(english);
            if (is.matches()) {
                done = fill(sentence.other, is);
                break;
            }
        }
        // Or "+100" would read "100+".
        if (rtl() && done.codePoints().noneMatch(Character::isLetter)) done = "\u2066" + done + "\u2069";
        if (words.size() > 5000) read(code);  // values that change all the time would pile up
        words.put(english, done);
        return done;
    }

    /** "%s" takes the parts in order, "%2$s" takes the second. */
    private static String fill(String other, Matcher parts) {
        Matcher gap = Pattern.compile("%(?:(\\d)\\$)?s").matcher(other);
        StringBuilder out = new StringBuilder();
        int at = 0, next = 1;
        while (gap.find()) {
            String part = parts.group(gap.group(1) == null ? next++ : Integer.parseInt(gap.group(1))), said = t(part);
            out.append(other, at, gap.start());
            // Marks that keep an English name from turning around the words next to it.
            out.append(rtl() && said.equals(part) ? "\u2068" + said + "\u2069" : said);
            at = gap.end();
        }
        return out.append(other.substring(at)).toString();
    }

    static boolean rtl() {
        return now().equals("ar");
    }

    static int direction() {
        return rtl() ? View.LAYOUT_DIRECTION_RTL : View.LAYOUT_DIRECTION_LTR;
    }

    /** So that Android's own words in our windows, and their direction, follow too. */
    static Context wrap(Context context) {
        Configuration config = new Configuration();
        config.setLocale(Locale.forLanguageTag(now().equals("pt") ? "pt-BR" : now()));
        return context.createConfigurationContext(config);
    }
}
