#!/bin/sh
# Builds the test app. Java cannot make its internal connection in a temp folder
# whose path has a shortened name such as NAME~1, so it gets one of its own.
cd "$(dirname "$0")" && mkdir -p .gradle/sock || exit 1
export JAVA_TOOL_OPTIONS="-Djdk.net.unixdomain.tmpdir=$(cygpath -w "$PWD/.gradle/sock")"
exec "$(ls -d "$(cygpath "$GRADLE_USER_HOME")"/wrapper/dists/gradle-9.9.3-bin/*/gradle-9.9.3)/bin/gradle" --console=plain "${@:-assembleDebug}"
