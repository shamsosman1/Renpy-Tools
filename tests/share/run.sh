#!/bin/sh
# Moves files between the phone's side (Share.java) and the Windows app's side (pc/Share.cs). Needs a JDK of 17 or newer.
set -e
cd "$(dirname "$0")"
out=../../build-test/share
mkdir -p $out
javac -d $out ShareTest.java ../../app/src/main/java/io/github/shamsosman1/renpytools/Share.java
(cd ../.. && cmd //c "pc\\build.cmd test $(cygpath -w "$PWD/build-test/share/test.exe")")
rm -f $out/code
# The phone's side ends when its input does.
sleep 20 | java -cp $out io.github.shamsosman1.renpytools.ShareTest $out > $out/code &
while [ ! -s $out/code ]; do sleep 0.2; done
APPDATA=$(cygpath -w "$PWD/$out") $out/test.exe share "$(tr -d '\r' < $out/code)" "$(cygpath -w "$PWD/$out")"
