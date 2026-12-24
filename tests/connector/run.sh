#!/bin/sh
# Checks the connector in the engine of any Ren'Py game on this PC:
#   sh run.sh "D:/path/to/a/game"...
# Copies the test into a folder of its own first, so nothing of the game changes.
here=$(cd "$(dirname "$0")" && pwd)
work=$here/../../build-test
play() { # game, folder
  python=$(ls "$1"/lib/py3-windows-x86_64/python.exe "$1"/lib/py2-windows-x86_64/python.exe "$1"/lib/windows-x86_64/python.exe 2>/dev/null | head -1)
  RENPYTOOLS_TEST=1 timeout 40 "$python" "$(ls "$1"/*.py | head -1)" "$(cygpath -m "$2")" run --savedir "$(cygpath -m "$2/saves")" >>"$2/out.txt" 2>&1
}
one() {
  dir="$work/$(basename "$1")"
  rm -rf "$dir" && mkdir -p "$dir" && cp -r "$here/game" "$dir/" && cp "$here/../../app/src/main/assets/zz_renpytools_link.rpy" "$dir/game/"
  play "$1" "$dir"
  # Once more without the connector, to load the save it was used in.
  rm "$dir"/game/zz_renpytools_link.rpy*
  play "$1" "$dir"
  echo "== $(basename "$1"): $(grep -c '^ok' "$dir/result.txt") passed"
  grep -v '^ok' "$dir/result.txt" | grep -v '^done'
  [ "$(grep -c '^done' "$dir/result.txt")" = 2 ] || { echo "DID NOT FINISH, see $dir"; tail -15 "$dir/traceback.txt" "$dir/errors.txt" 2>/dev/null; }
}
for i; do one "$i" & done
wait
