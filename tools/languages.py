"""Checks app/src/main/assets/languages.txt.

  python tools/languages.py          every text has all languages, and the same gaps in each
  python tools/languages.py --todo   also lists the texts in the code that are not in the file

The second list is a rough one: it holds words that nobody sees, such as names of settings.
"""
import glob, os, re, sys

HOME = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
JAVA = os.path.join(HOME, "app/src/main/java/io/github/shamsosman1/renpytools")


def read(path):
    return open(os.path.join(HOME, path), encoding="utf-8").read()


codes = re.findall(r'"(\w\w)"', re.search(r"CODES = \{(.*?)\}", read(os.path.join(JAVA, "Lang.java"))).group(1))[1:]
texts, english, wrong = {}, None, []
for n, line in enumerate(read("app/src/main/assets/languages.txt").split("\n"), 1):
    if line.startswith("= "):
        english = line[2:]
        if english in texts:
            wrong.append("line %d: twice: %s" % (n, english))
        texts[english] = {}
    elif english and line:
        code, other = line[:2], line[3:]
        if code not in codes or line[2:3] != " " or not other.strip() or code in texts[english]:
            wrong.append("line %d: %s" % (n, line[:60]))
        texts[english][code] = other
        gaps = re.findall(r"%(?:(\d)\$)?s", other)
        if sorted(int(g or i) for i, g in enumerate(gaps, 1)) != list(range(1, english.count("%s") + 1)):
            wrong.append("line %d: the %%s are not the same as in: %s" % (n, english[:60]))
        if other.count("\\n") != english.count("\\n"):
            wrong.append("line %d: the \\n are not the same as in: %s" % (n, english[:60]))
for english, others in texts.items():
    if set(others) != set(codes):
        wrong.append("%s: no %s" % (english[:60], ", ".join(i for i in codes if i not in others)))

if "--todo" in sys.argv:
    known = [re.compile(re.escape(i).replace("%s", ".*?") + "$", re.S) for i in texts if i != "%s: %s"]
    for path in sorted(glob.glob(os.path.join(JAVA, "*.java")) + glob.glob(os.path.join(HOME, "pc/*.cs")) + glob.glob(os.path.join(HOME, "unity/*.cs")) + glob.glob(os.path.join(HOME, "editors/*/*.rpy")) + [os.path.join(HOME, "app/src/main/assets/zz_renpytools_%s.rpy" % i) for i in ("link", "tools")]):
        code = re.sub(r"(?s)/\*.*?\*/|\"\"\".*?\"\"\"", "", read(path))
        code = re.sub(r'(?i:App\.log)\([^;]*;|"\s*\n?\s*\+ "', "", re.sub(r"(?m)^\s*(//|#).*$", "", code))
        for said in dict.fromkeys(re.findall(r'"((?:[^"\\\n]|\\.)*)"', code)):
            text = re.sub(r"%d%%|%[sdg]", "7", said.replace('\\"', '"'))
            if re.search(r"[A-Za-z]{2}", text) and (text[:1].isupper() or " " in text.strip()) and not any(k.match(text) for k in known) \
                    and not any(text.strip(" .?:…") and text.strip() in i for i in texts):
                print("%s: %s" % (os.path.basename(os.path.dirname(path) if path.endswith("editor.rpy") else path), said[:140]))

print("\n".join(wrong))
print("%d texts, %d languages, %d mistakes" % (len(texts), len(codes) + 1, len(wrong)))
sys.exit(bool(wrong))
