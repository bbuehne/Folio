#!/bin/bash
# Starts a built Folio for Mac with a data folder of its own, waits until an editor page has opened a document, and quits it the way
# the Dock does. Fails when the page does not open, Folio does not end, or its log holds an error (folio-kgc.22).
# Usage: check-start.sh <path to Folio.app> <empty work folder>
# On your own Mac quit Folio first: the request to quit goes to the app by its name.
set -u
app="$1"
work="$2"
mkdir -p "$work"
export FOLIO_DATA_DIR="$work/data"
printf '# Hello\n\nText\n' > "$work/hello.md"

log() { find "$FOLIO_DATA_DIR" -name '*.log' -exec cat {} + 2>/dev/null; }
fail() {
  echo "::error::$1"
  log
  tail -40 "$work/output.txt"
  kill "$pid" 2>/dev/null
  exit 1
}
# wait_for <seconds> <command...>: looks twice a second.
wait_for() {
  local tries=$(($1 * 2))
  shift
  for ((i = 0; i < tries; i++)); do
    "$@" && return 0
    sleep 0.5
  done
  return 1
}
opened() { log | grep -q "An editor page opened its document"; }
opened_or_gone() { opened || gone; }
gone() { ! kill -0 "$pid" 2>/dev/null; }

"$app/Contents/MacOS/Folio.App.Maui" "$work/hello.md" > "$work/output.txt" 2>&1 &
pid=$!
wait_for 90 opened_or_gone
opened || fail "Folio did not open the document."
screencapture -x "$work/folio.png" || echo "No picture could be taken."

osascript -e 'tell application id "io.github.bbuehne.folio" to quit' || fail "Folio could not be asked to quit."
wait_for 30 gone || fail "Folio did not end."
wait "$pid"
code=$?
log
[ "$code" -eq 0 ] || fail "Folio ended with code $code."
log | grep -q "Folio ended" || fail "Folio went away without writing its session."
if log | grep -E "\[(ERR|CRT|FTL)\]"; then fail "Folio logged an error."; fi
echo "Folio started, opened a document and ended."
