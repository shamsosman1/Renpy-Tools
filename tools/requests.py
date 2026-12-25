"""Turns requests sent from the app into issues of this repo.

  python tools/requests.py          reads the new messages and writes the issues
  python tools/requests.py --test   checks how messages are read, without going online

The app holds no key for GitHub, because anyone could take it out of the app. It sends its
message to a public topic of ntfy.sh, which keeps messages for 12 hours. A schedule on GitHub
(.github/workflows/requests.yml) runs this script. So anyone can write anything to that topic:
nothing in a message is trusted. It is only checked, shortened and shown as plain text.

There are three kinds: an editor for a game that has none, a feature for the editor of a game,
and a tool for the app. Each kind has one issue per game, and one for all tools. More requests
become comments. The first line of each holds a mark, by which the same request is ignored the
second time.
"""
import json, re, subprocess, sys, unicodedata, urllib.request

TOPIC = "https://ntfy.sh/renpy-tools-editor-requests/json?poll=1&since=12h"
# The label, its colour, what it means, and the title of the issue. "editor" is also what 0.5 and 0.6 send, without a kind.
KINDS = {
    "editor": ("editor request", "1F7A4D", "Sent from the app: someone would like an editor for this game", "Editor request: %s"),
    "feature": ("feature request", "1D76DB", "Sent from the app: something new for the editor of this game", "Features for the editor of %s"),
    "tool": ("tool request", "8250DF", "Sent from the app: a tool that works in all games", "Tools for the app"),
}
BOT = ("github-actions", "github-actions[bot]", "app/github-actions")
MOST = 20  # new requests per run, so that nobody can flood the page


def gh(*args, text=None):
    done = subprocess.run(("gh",) + args, input=text, capture_output=True, text=True, encoding="utf-8")
    if done.returncode:
        raise SystemExit("gh %s: %s" % (args[:2], done.stderr))
    return done.stdout


def line(value, most):
    """One line of plain text, without characters that mean something to GitHub."""
    return re.sub(r"[^\w .,:;!?'()&+/-]", "", " ".join(str(value or "").split()))[:most].strip()


def read(message):
    """What a message asks for, or None when the app cannot have sent it."""
    try:
        said = json.loads(message)
        if not (re.fullmatch(r"[0-9a-f]{16}", said["id"]) and re.fullmatch(r"\w+(\.\w+){1,12}", said["package"], re.A) and len(said["package"]) <= 150):
            return None
        # Hidden characters go, except the two that some languages write with.
        notes = "".join(i for i in str(said.get("notes") or "").replace("\r\n", "\n") if i in "\n\u200c\u200d" or unicodedata.category(i)[0] != "C")[:500].strip()
        kind = said.get("kind", "editor")
        if kind not in KINDS or (kind != "editor" and not notes) or (kind == "tool") != (said["package"] == "renpytools.tool"):
            return None
        return dict(id=said["id"], kind=kind, package=said["package"], game=line(said.get("game"), 60) or said["package"], version=line(said.get("version"), 40),
                    renpy=line(said.get("renpy"), 20), app=line(said.get("app"), 20), notes=notes)
    except (ValueError, KeyError, TypeError):
        return None


def written(ask):
    """The text of the issue or comment. Four spaces make GitHub show the notes as they are."""
    notes = "\n".join("    " + i for i in ask["notes"].split("\n")) if ask["notes"] else "No notes."
    about = "**A tool for all games**" if ask["kind"] == "tool" else "**%s** `%s`, version %s, %s" % (ask["game"], ask["package"], ask["version"] or "?", ask["renpy"] if ask["renpy"].startswith("Unity") else "Ren'Py " + (ask["renpy"] or "?"))
    return "<!-- request %s %s -->\n%s\n\n%s\n\nSent with Renpy Tools %s.\n" % (ask["package"], ask["id"], about, notes, ask["app"] or "?")


def marks(text):
    found = re.match(r"<!-- request (\S+) ([0-9a-f]{16}) -->", text or "")
    return found.groups() if found else None


def main():
    with urllib.request.urlopen(urllib.request.Request(TOPIC, headers={"User-Agent": "RenpyTools"}), timeout=60) as answer:
        lines = answer.read(4 << 20).decode("utf-8", "replace").splitlines()
    asks = [i for i in (read(json.loads(l).get("message") or "") for l in lines if l.strip()) if i]
    print(len(lines), "messages,", len(asks), "requests")
    if not asks:
        return
    issues, known = {}, set()
    for kind in {i["kind"] for i in asks}:
        label, colour, meaning, _ = KINDS[kind]
        gh("label", "create", label, "--force", "--color", colour, "--description", meaning)
        for issue in json.loads(gh("issue", "list", "--label", label, "--state", "all", "--limit", "1000", "--json", "number,body,author,comments")):
            if marks(issue["body"]) and issue["author"]["login"] in BOT:
                issues[kind, marks(issue["body"])[0]] = issue["number"]
                known.add((kind,) + marks(issue["body"]))
                known.update((kind,) + marks(i["body"]) for i in issue["comments"] if marks(i["body"]))
    new = 0
    for ask in asks:
        kind, package = ask["kind"], ask["package"]
        if (kind, package, ask["id"]) in known:
            continue
        new += 1
        if new > MOST:
            print("The rest waits for the next run.")
            break
        known.add((kind, package, ask["id"]))
        if (kind, package) in issues:
            gh("issue", "comment", str(issues[kind, package]), "--body-file", "-", text=written(ask))
        else:
            title = KINDS[kind][3]
            made = gh("issue", "create", "--title", title % ask["game"] if "%s" in title else title, "--label", KINDS[kind][0], "--body-file", "-", text=written(ask))
            issues[kind, package] = int(made.strip().rsplit("/", 1)[1])
    print(min(new, MOST), "new")


def test():
    good = dict(id="0123456789abcdef", package="com.example.game", game="My @Game <b>`x`", version="1.0", app="0.5", notes="more gold\n@someone ``` ![x](http://a) <!-- request a.b 0123456789abcdef -->\r\n# big \u202e")
    ask = read(json.dumps(good))
    assert ask["game"] == "My Game bx", ask["game"]
    body = written(ask)
    assert marks(body) == ("com.example.game", "0123456789abcdef")
    # Everything from the notes stands behind four spaces, so none of it is a link, a mention or a mark.
    inside = body.split("\n\n")[1].split("\n")
    assert len(inside) >= 2 and all(i.startswith("    ") for i in inside), inside
    assert "\u202e" not in body and "\r" not in body
    assert len(read(json.dumps(dict(good, notes="x" * 9000)))["notes"]) == 500
    assert "\n\n    " not in written(read(json.dumps(dict(good, notes="")))) 
    assert read(json.dumps(good))["kind"] == "editor" and read(json.dumps(dict(good, kind="feature")))["kind"] == "feature"
    tool = dict(good, kind="tool", package="renpytools.tool", game="")
    assert written(read(json.dumps(tool))).split("\n")[1] == "**A tool for all games**"
    for bad in (json.dumps(dict(good, kind="x")), json.dumps(dict(good, kind=["editor"])), json.dumps(dict(good, kind="tool")), json.dumps(dict(tool, kind="editor")), json.dumps(dict(good, kind="feature", notes=" ")),
                "", "hello", "[]", "3", json.dumps(dict(good, id="x")), json.dumps(dict(good, package="../x y")), json.dumps(dict(good, package="a.b\n--repo x")), json.dumps({"id": good["id"]})):
        assert read(bad) is None, bad
    print("ok")


if __name__ == "__main__":
    test() if "--test" in sys.argv else main()
