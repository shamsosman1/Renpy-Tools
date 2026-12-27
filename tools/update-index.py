"""Writes the SHA-256 of each official editor into editors/index.json.

Run it after changing an editor. Raise the editor's "version" by hand, or phones
that have the old one will not notice. "--check" only says whether it is right.
"""
import hashlib, json, pathlib, sys

folder = pathlib.Path(__file__).resolve().parent.parent / "editors"
index = folder / "index.json"
old = index.read_text(encoding="utf-8")
data = json.loads(old)
for editor in data["editors"]:
    code = (folder / editor["file"]).read_bytes()
    assert b"\r" not in code, editor["file"] + " has Windows line ends"
    assert editor.get("pc") or not editor["package"].startswith("pc."), editor["name"] + " needs \"pc\", or the Windows app does not know the game"
    editor["sha256"] = hashlib.sha256(code).hexdigest()
new = json.dumps(data, indent=2, ensure_ascii=False) + "\n"
if "--check" in sys.argv:
    sys.exit(0 if new == old else "editors/index.json is out of date: run tools/update-index.py")
index.write_text(new, encoding="utf-8", newline="\n")
