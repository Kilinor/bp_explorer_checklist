#!/usr/bin/env bash
# End-to-end check for bp_explorer_checklist: compile, EditMode tests, build both players, run both.
#
#   tools/e2e.sh [--quick] [--skip-windows] [--keep] [--out DIR]
#
#   --quick          stages 1-2 only (compile + EditMode tests)
#   --skip-windows   skip the Windows build and the Wine run (stages 3 and 5 build/run Linux only)
#   --keep           keep the builds and scratch HOME / Wine prefix after the run (default: delete them, keep logs)
#   --out DIR        put logs and builds under DIR/run-<time> (default ~/.cache/bp_e2e; not /tmp, which is a small tmpfs)
#
# Stages (each has its own log, a time limit and a PASS/FAIL line; the first failure stops the run, exit 1):
#   1 compile        batchmode open, fail on any "error CS"
#   2 editmode       -runTests EditMode under xvfb-run; fail on a missing/empty/failing results.xml
#   3 build          -buildLinux64Player and -buildWindows64Player (DEVELOPMENT.md, "Making a release")
#   4 run-linux      player under Xvfb with a scratch HOME for ~60 s, one simulated click, then stop it
#   5 run-windows    the .exe under Wine in a scratch WINEPREFIX, same checks
#
# Needs: Unity (the version in ProjectSettings/ProjectVersion.txt, with Linux + Windows build support), xvfb-run, Xvfb,
# python3; wine for stage 5. python3-xlib is optional (without it the click is skipped and said so).
# Run it from a checkout of the branch to test, with the Unity editor closed on that checkout.
# Exit codes: 0 all stages passed, 1 a stage failed, 2 usage or missing prerequisite.
# Every process it starts is killed by PID / process group; nothing is killed by name.
set -u

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
QUICK=0; SKIP_WIN=0; KEEP=0; OUT_BASE="${E2E_OUT_BASE:-$HOME/.cache/bp_e2e}"
while [ $# -gt 0 ]; do
  case "$1" in
    --quick) QUICK=1 ;;
    --skip-windows) SKIP_WIN=1 ;;
    --keep) KEEP=1 ;;
    --out) shift; OUT_BASE="${1:?--out needs a folder}" ;;
    -h|--help) sed -n '2,24p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "unknown option: $1 (try --help)" >&2; exit 2 ;;
  esac
  shift
done

# ---- limits (seconds); override from the environment on a slow machine
T_COMPILE="${E2E_T_COMPILE:-1200}"; T_TESTS="${E2E_T_TESTS:-1200}"; T_BUILD="${E2E_T_BUILD:-1800}"
T_RUN="${E2E_T_RUN:-60}"           # how long a player stays up
T_WINE_BOOT="${E2E_T_WINE_BOOT:-240}"

VER="$(sed -n 's/^m_EditorVersion: *//p' "$ROOT/ProjectSettings/ProjectVersion.txt" | tr -d '\r')"
UNITY="${UNITY_BIN:-$HOME/Unity/Hub/Editor/$VER/Editor/Unity}"
OUT="$OUT_BASE/run-$(date +%Y%m%d-%H%M%S)"
mkdir -p "$OUT" || exit 2
COMMIT="$(git -C "$ROOT" rev-parse --short HEAD 2>/dev/null || echo unknown)"
BRANCH="$(git -C "$ROOT" rev-parse --abbrev-ref HEAD 2>/dev/null || echo unknown)"

PIDS=()          # process-group leaders we started
XPID=""; WINEPFX=""
declare -a RES   # "name|PASS/FAIL/SKIP|seconds|detail"
PKG_SAVED=0; BAK_BEFORE=0

say() { printf '%s\n' "$*"; }

# ---- tracked processes -------------------------------------------------------------------------------------------
# Run "$@" in its own session with a time limit; the whole group is killed on timeout. Returns its exit code
# (124 = timed out). The group leader's PID is remembered so the exit trap can kill it if we are interrupted.
run_limited() {
  local limit="$1"; shift
  setsid timeout -k 20 "$limit" "$@" &
  local pid=$!; PIDS+=("$pid")
  wait "$pid"; local rc=$?
  kill_group "$pid"
  return $rc
}

kill_group() { # PID of a group leader: TERM, then KILL if still there
  local pid="$1" i
  kill -0 "$pid" 2>/dev/null || { kill -0 -- "-$pid" 2>/dev/null || return 0; }
  kill -TERM -- "-$pid" 2>/dev/null || kill -TERM "$pid" 2>/dev/null
  for i in 1 2 3 4 5 6 7 8 9 10; do
    kill -0 -- "-$pid" 2>/dev/null || kill -0 "$pid" 2>/dev/null || return 0
    sleep 0.5
  done
  kill -KILL -- "-$pid" 2>/dev/null || kill -KILL "$pid" 2>/dev/null
  return 0
}

cleanup() {
  local rc=$?
  trap - EXIT INT TERM
  local killed=()
  if [ -n "$WINEPFX" ] && command -v wineserver >/dev/null; then
    WINEPREFIX="$WINEPFX" wineserver -k 2>/dev/null   # stops only the servers of our scratch prefix
  fi
  local p
  for p in "${PIDS[@]:-}"; do
    [ -n "$p" ] || continue
    if kill -0 "$p" 2>/dev/null || kill -0 -- "-$p" 2>/dev/null; then kill_group "$p"; killed+=("$p"); fi
  done
  if [ -n "$XPID" ] && kill -0 "$XPID" 2>/dev/null; then kill_group "$XPID"; killed+=("$XPID(Xvfb)"); fi
  if [ "$PKG_SAVED" = 1 ]; then   # Unity rewrites packages-lock.json and unity_doctor edits the manifest: put both back
    local f
    for f in manifest.json packages-lock.json; do
      if [ -f "$OUT/$f.orig" ] && ! cmp -s "$OUT/$f.orig" "$ROOT/Packages/$f"; then
        cp "$OUT/$f.orig" "$ROOT/Packages/$f"; say "restored Packages/$f"
      fi
    done
    [ "$BAK_BEFORE" = 0 ] && rm -f "$ROOT/Packages/manifest.json.bak"
  fi
  say "cleanup: left running and killed by PID: ${killed[*]:-none}"
  if [ "$KEEP" = 0 ]; then rm -rf "$OUT/build" "$OUT/home" "$OUT/wineprefix"; fi
  exit $rc
}
trap cleanup EXIT
trap 'say "interrupted"; exit 130' INT TERM

# ---- stage bookkeeping -------------------------------------------------------------------------------------------
NOW() { date +%s; }
S_NAME=""; S_T0=0
begin() { S_NAME="$1"; S_T0=$(NOW); say ""; say "== stage $1: $2 (limit ${3}s)"; }
finish() { # PASS|FAIL detail
  local secs=$(( $(NOW) - S_T0 ))
  RES+=("$S_NAME|$1|$secs|$2")
  say "[$1] $S_NAME  ${secs}s  $2"
}
fail() { # detail [logfile]
  finish FAIL "$1"
  if [ -n "${2:-}" ] && [ -f "$2" ]; then say "--- last lines of $2"; tail -n 15 "$2"; say "---"; fi
  summary; exit 1
}
skip() { RES+=("$1|SKIP|0|$2"); say "[SKIP] $1  $2"; }

summary() {
  local total=$(( $(NOW) - RUN_T0 ))
  say ""; say "==== e2e summary: $BRANCH @ $COMMIT, Unity $VER ===="
  local r name st secs det
  for r in "${RES[@]}"; do
    IFS='|' read -r name st secs det <<<"$r"
    printf '  %-12s %-5s %5ss  %s\n' "$name" "$st" "$secs" "$det"
  done
  say "  total ${total}s   logs: $OUT"
  { say "$BRANCH @ $COMMIT"; for r in "${RES[@]}"; do say "$r"; done; } > "$OUT/summary.txt"
  local dirty; dirty="$(git -C "$ROOT" status --porcelain 2>/dev/null | grep -v -E '^\?\?|Packages/(manifest|packages-lock)\.json' | head -5)"
  [ -n "$dirty" ] && say "  note: tracked files changed during the run (Unity may re-serialise assets):" && say "$dirty"
  return 0
}

RUN_T0=$(NOW)
cp "$ROOT/Packages/manifest.json" "$OUT/manifest.json.orig"
[ -f "$ROOT/Packages/packages-lock.json" ] && cp "$ROOT/Packages/packages-lock.json" "$OUT/packages-lock.json.orig"
[ -e "$ROOT/Packages/manifest.json.bak" ] && BAK_BEFORE=1
PKG_SAVED=1
[ -x "$UNITY" ] || { say "Unity $VER not found at $UNITY (set UNITY_BIN)"; exit 2; }
command -v xvfb-run >/dev/null || { say "xvfb-run is not installed"; exit 2; }
command -v python3 >/dev/null || { say "python3 is not installed"; exit 2; }
if [ "$QUICK" = 0 ] && [ "$SKIP_WIN" = 0 ]; then
  command -v wine >/dev/null || { say "wine is not installed (use --skip-windows)"; exit 2; }
fi
say "e2e: $BRANCH @ $COMMIT  Unity $VER  out $OUT"

# ---- stage 1: compile --------------------------------------------------------------------------------------------
begin 1-compile "batchmode open, fail on 'error CS'" "$T_COMPILE"
run_limited "$T_COMPILE" "$UNITY" -batchmode -quit -nographics -projectPath "$ROOT" -logFile "$OUT/compile.log"
rc=$?
if [ ! -s "$OUT/compile.log" ]; then fail "no log written (exit $rc)"; fi
if grep -qE 'error CS[0-9]+' "$OUT/compile.log"; then
  n=$(grep -cE 'error CS[0-9]+' "$OUT/compile.log")
  fail "$n compiler error line(s), first: $(grep -m1 -oE '[^ ]+: error CS[0-9]+: .*' "$OUT/compile.log")" "$OUT/compile.log"
fi
[ $rc -eq 124 ] && fail "timed out after ${T_COMPILE}s" "$OUT/compile.log"
[ $rc -ne 0 ] && fail "Unity exited $rc" "$OUT/compile.log"
finish PASS "no compiler errors"

# ---- stage 2: EditMode tests -------------------------------------------------------------------------------------
begin 2-editmode "-runTests EditMode under xvfb-run" "$T_TESTS"
if ! grep -q '"com.unity.test-framework"' "$ROOT/Packages/manifest.json"; then
  say "Test Framework missing from the manifest: running tools/unity_doctor.py --fix --tests (Packages/ files are restored at exit)"
  ( cd "$ROOT" && python3 -I tools/unity_doctor.py --fix --tests ) > "$OUT/doctor.log" 2>&1 \
    || fail "unity_doctor.py failed" "$OUT/doctor.log"
fi
rm -f "$OUT/results.xml"
run_limited "$T_TESTS" xvfb-run -a -s "-screen 0 1280x1024x24" "$UNITY" -batchmode -projectPath "$ROOT" \
  -runTests -testPlatform EditMode -testResults "$OUT/results.xml" -logFile "$OUT/tests.log"
rc=$?
[ $rc -eq 124 ] && fail "timed out after ${T_TESTS}s (no results)" "$OUT/tests.log"
[ -s "$OUT/results.xml" ] || fail "results.xml missing (Unity exit $rc)" "$OUT/tests.log"
counts="$(python3 -I - "$OUT/results.xml" <<'PY'
import sys, xml.etree.ElementTree as ET
r = ET.parse(sys.argv[1]).getroot()
g = lambda k: int(r.get(k, "0") or 0)
print(g("total"), g("passed"), g("failed"), g("skipped"), g("inconclusive"))
for c in r.iter("test-case"):
    if c.get("result") == "Failed":
        print("FAILED:", c.get("fullname"), file=sys.stderr)
PY
)" 2> "$OUT/failed-tests.txt" || fail "results.xml unreadable" "$OUT/tests.log"
read -r T_TOTAL T_PASS T_FAIL T_SKIP T_INC <<<"$counts"
TESTS_DETAIL="passed $T_PASS / failed $T_FAIL / total $T_TOTAL (skipped $T_SKIP, inconclusive $T_INC)"
[ "${T_TOTAL:-0}" -eq 0 ] && fail "0 tests ran" "$OUT/tests.log"
if [ "$T_FAIL" -gt 0 ]; then head -10 "$OUT/failed-tests.txt"; fail "$TESTS_DETAIL"; fi
finish PASS "$TESTS_DETAIL"

if [ "$QUICK" = 1 ]; then
  skip 3-build "--quick"; skip 4-run-linux "--quick"; skip 5-run-win "--quick"
  summary; exit 0
fi

# ---- stage 3: build ----------------------------------------------------------------------------------------------
begin 3-build "Linux64 and Windows64 players" "$T_BUILD"
LIN="$OUT/build/linux/bp_explorer_checklist.x86_64"; WIN="$OUT/build/windows/bp_explorer_checklist.exe"
mkdir -p "$OUT/build/linux" "$OUT/build/windows"
run_limited "$T_BUILD" "$UNITY" -batchmode -quit -nographics -projectPath "$ROOT" -buildLinux64Player "$LIN" -logFile "$OUT/build-linux.log"
rc=$?
[ $rc -eq 124 ] && fail "Linux build timed out after ${T_BUILD}s" "$OUT/build-linux.log"
{ [ $rc -ne 0 ] || [ ! -x "$LIN" ]; } && fail "Linux build failed (exit $rc, executable missing=$([ -x "$LIN" ] && echo no || echo yes))" "$OUT/build-linux.log"
grep -qE 'error CS[0-9]+' "$OUT/build-linux.log" && fail "compiler errors in the Linux build" "$OUT/build-linux.log"
if [ "$SKIP_WIN" = 0 ]; then
  run_limited "$T_BUILD" "$UNITY" -batchmode -quit -nographics -projectPath "$ROOT" -buildWindows64Player "$WIN" -logFile "$OUT/build-windows.log"
  rc=$?
  [ $rc -eq 124 ] && fail "Windows build timed out after ${T_BUILD}s" "$OUT/build-windows.log"
  { [ $rc -ne 0 ] || [ ! -f "$WIN" ]; } && fail "Windows build failed (exit $rc, exe missing=$([ -f "$WIN" ] && echo no || echo yes))" "$OUT/build-windows.log"
  grep -qE 'error CS[0-9]+' "$OUT/build-windows.log" && fail "compiler errors in the Windows build" "$OUT/build-windows.log"
fi
sz() { du -sm "$1" | cut -f1; }
finish PASS "linux $(sz "$OUT/build/linux") MB$([ "$SKIP_WIN" = 0 ] && echo ", windows $(sz "$OUT/build/windows") MB")"

# ---- shared Xvfb for stages 4-5 (our own, so we know its PID and display) -----------------------------------------
command -v Xvfb >/dev/null || { RES+=("4-run-linux|FAIL|0|Xvfb not installed"); summary; exit 2; }
setsid Xvfb -displayfd 5 -screen 0 1280x1024x24 -nolisten tcp 5>"$OUT/xdisplay" >"$OUT/xvfb.log" 2>&1 &
XPID=$!
for _ in $(seq 1 40); do [ -s "$OUT/xdisplay" ] && break; sleep 0.25; done
[ -s "$OUT/xdisplay" ] || { say "Xvfb did not start"; RES+=("4-run-linux|FAIL|0|Xvfb did not start"); summary; exit 1; }
export DISPLAY=":$(tr -d '\n' < "$OUT/xdisplay")"
say "Xvfb pid $XPID on $DISPLAY"

# Simulated tick: a left click on the first checklist row's checkbox. Window position is found from the X tree, so no window
# manager is needed. Prints OK / SKIP reason.
click_tick() {
  python3 - "$1" <<'PY'
import sys, time
try:
    from Xlib import X, display
    from Xlib.ext import xtest
except Exception:
    print("SKIP python3-xlib not installed"); sys.exit(0)
d = display.Display(); root = d.screen().root
want_w, want_h = 340, 580
best = None
def walk(w, depth=0):
    global best
    try:
        for c in w.query_tree().children:
            try:
                g = c.get_geometry(); a = c.get_attributes()
            except Exception:
                continue
            if a.map_state == X.IsViewable and abs(g.width - want_w) <= 40 and abs(g.height - want_h) <= 60:
                best = c
            if depth < 2: walk(c, depth + 1)
    except Exception:
        pass
walk(root)
if best is None:
    print("SKIP no 340x580 window found"); sys.exit(0)
c = best.translate_coords(root, 0, 0)  # root coords of window origin = -(c.x), -(c.y)
ox, oy = -c.x, -c.y
x, y = ox + int(sys.argv[1].split(",")[0]), oy + int(sys.argv[1].split(",")[1])
root.warp_pointer(x, y); d.sync(); time.sleep(0.4)
xtest.fake_input(d, X.ButtonPress, 1); d.sync(); time.sleep(0.08)
xtest.fake_input(d, X.ButtonRelease, 1); d.sync(); time.sleep(0.8)
print("OK clicked at", x, y, "window origin", ox, oy)
PY
}
CLICK_XY="${E2E_CLICK_XY:-24,150}"   # first checkbox, relative to the 340x580 window

# check_player LABEL DATA_DIR LOGFILE PLAYER_PID_FILE...  (shared by stages 4 and 5)
check_player() {
  local label="$1" data="$2" plog="$3" ppid="$4" t0
  t0=$(NOW)
  local up=0 i
  # app started: process alive after 20 s
  for i in $(seq 1 20); do sleep 1; kill -0 "$ppid" 2>/dev/null || break; up=$i; done
  [ "$up" -ge 20 ] || fail "$label: player exited after ${up}s" "$plog"
  local clicked; clicked="$(click_tick "$CLICK_XY" 2>&1)"; say "$label click: $clicked"
  # stay up for the rest of the window
  while [ $(( $(NOW) - t0 )) -lt "$T_RUN" ]; do
    kill -0 "$ppid" 2>/dev/null || fail "$label: player died before ${T_RUN}s" "$plog"
    sleep 2
  done
  say "$label: alive after ${T_RUN}s, stopping it (pid $ppid)"
  kill_group "$ppid"
  [ -s "$plog" ] || fail "$label: Player.log missing or empty ($plog)"
  if grep -nE 'Exception|Unhandled|Caught fatal signal|Crash!|SIGSEGV|Assertion failed' "$plog" > "$OUT/$label-exceptions.txt"; then
    head -8 "$OUT/$label-exceptions.txt"; fail "$label: $(wc -l < "$OUT/$label-exceptions.txt") exception line(s) in Player.log" "$plog"
  fi
  local prog="$data/progress.json"
  case "$clicked" in
    OK*) [ -s "$prog" ] || fail "$label: progress.json not written in $data after a tick" ;;
    *)   # no click: progress.json is only guaranteed on a change, so require the app's other saved files
         { [ -s "$prog" ] || [ -s "$data/checklist.json" ]; } || fail "$label: the app wrote no files in $data" ;;
  esac
  if [ -s "$prog" ]; then
    python3 -I -c 'import json,sys; json.load(open(sys.argv[1]))' "$prog" 2>/dev/null || fail "$label: progress.json is not valid JSON"
  fi
  local detail="started, ran ${T_RUN}s, no exceptions, saved files valid"
  case "$clicked" in
    OK*) python3 -I -c 'import json,sys; d=json.load(open(sys.argv[1])); sys.exit(0 if any(i.get("id")=="pre_rules" and i.get("done") for i in d.get("items",[])) else 1)' "$prog" \
           || fail "$label: clicked the first row but progress.json does not show it ticked"
         detail="$detail, simulated tick saved" ;;
    *) detail="$detail, click skipped ($clicked)" ;;
  esac
  finish PASS "$detail"
}

# ---- stage 4: run the Linux player -------------------------------------------------------------------------------
begin 4-run-linux "Linux player, ~${T_RUN}s, scratch HOME" "$((T_RUN + 60))"
LH="$OUT/home"; mkdir -p "$LH"
LDATA="$LH/.config/unity3d/DefaultCompany/bp_explorer_checklist"
setsid env -i HOME="$LH" DISPLAY="$DISPLAY" PATH="$PATH" "$LIN" -screen-fullscreen 0 -logFile "$OUT/player-linux.log" >/dev/null 2>&1 &
LPID=$!; PIDS+=("$LPID")
check_player linux "$LDATA" "$OUT/player-linux.log" "$LPID"

# ---- stage 5: run the Windows player under Wine ------------------------------------------------------------------
if [ "$SKIP_WIN" = 1 ]; then skip 5-run-win "--skip-windows"; summary; exit 0; fi
begin 5-run-win "Windows .exe under Wine, ~${T_RUN}s, scratch WINEPREFIX" "$((T_RUN + T_WINE_BOOT))"
WINEPFX="$OUT/wineprefix"
export WINEPREFIX="$WINEPFX" WINEARCH=win64 WINEDEBUG=-all WINEDLLOVERRIDES="mscoree,mshtml="
run_limited "$T_WINE_BOOT" wine wineboot -u >"$OUT/wineboot.log" 2>&1 || fail "wineboot failed or timed out" "$OUT/wineboot.log"
setsid wine "$WIN" -screen-fullscreen 0 >"$OUT/player-windows.stdout" 2>&1 &
WPID=$!; PIDS+=("$WPID")
# Wine's Player.log: <prefix>/drive_c/users/<user>/AppData/LocalLow/DefaultCompany/bp_explorer_checklist/Player.log
WDATA=""; WLOG=""
for i in $(seq 1 30); do
  WLOG="$(find "$WINEPFX/drive_c/users" -path '*LocalLow*bp_explorer_checklist*' -name Player.log 2>/dev/null | head -1)"
  [ -n "$WLOG" ] && break; sleep 1
done
[ -n "$WLOG" ] || fail "windows: no Player.log appeared under the prefix's AppData/LocalLow" "$OUT/player-windows.stdout"
WDATA="$(dirname "$WLOG")"
check_player windows "$WDATA" "$WLOG" "$WPID"
summary
exit 0
