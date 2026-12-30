#!/bin/bash
# Which presses change when a rules folder starts using the `mt` / `ot` targets (BossMod's party roles)?
#
#   tank_roles_ab.sh <log> <sge|ast|whm> <actor id> <old rules dir> <new rules dir> <pull> [pull ...]
#
# Replays each pull three times: the old files, the new files with the roles known (World.RoleTank: the main tank is the
# tank the enemy's first hit or aimed cast lands on), and the new files with no roles (SIM_TANK_ROLES=0, as with BossMod
# not loaded). Prints every rule press that differs between old and new, and says whether new-without-roles equals old
# (it must: every mt / ot target has the old pick behind it). SIM_TANK_ROLES=swap in the environment shows what a wrong
# assignment would do. Run from anywhere; needs a Release build of RuleSim.
set -u
log="$1"; job="$2"; me="$3"; old="$4"; new="$5"; shift 5
here="$(cd "$(dirname "$0")" && pwd)"
dll="$here/../src/RuleSim/bin/Release/net10.0/RuleSim.dll"
tmp="$(mktemp -d)"
jobarg=(); [ "$job" != "sge" ] && jobarg=("--job=$job")
roles="${SIM_TANK_ROLES:-}"
changed=0; same0=0; diff0=0; pulls=0
for p in "$@"; do
  SIM_AUTOS=1 SIM_TANK_ROLES=0 dotnet "$dll" timeline "$log" "$p" --me="$me" --rules="$old" "${jobarg[@]}" 2>&1 | grep "RULES" > "$tmp/old.txt"
  SIM_AUTOS=1 SIM_TANK_ROLES="$roles" dotnet "$dll" timeline "$log" "$p" --me="$me" --rules="$new" "${jobarg[@]}" 2>&1 | grep "RULES" > "$tmp/new.txt"
  SIM_AUTOS=1 SIM_TANK_ROLES=0 dotnet "$dll" timeline "$log" "$p" --me="$me" --rules="$new" "${jobarg[@]}" 2>&1 | grep "RULES" > "$tmp/new0.txt"
  pulls=$((pulls+1))
  n=$(wc -l < "$tmp/new.txt")
  if cmp -s "$tmp/old.txt" "$tmp/new0.txt"; then same0=$((same0+1)); z="no roles = old"; else diff0=$((diff0+1)); z="NO ROLES DIFFERS FROM OLD"; fi
  d=$(diff "$tmp/old.txt" "$tmp/new.txt" | grep -c '^[<>]')
  echo "== pull $p: $n rule presses, $d differing lines; $z"
  [ "$d" -gt 0 ] && { changed=$((changed+1)); diff "$tmp/old.txt" "$tmp/new.txt" | grep '^[<>]' | sed 's/^</  old/; s/^>/  new/' | cut -c1-230; }
done
echo "pulls $pulls; with a changed press $changed; new without roles equal to old $same0, different $diff0"
rm -rf "$tmp"
