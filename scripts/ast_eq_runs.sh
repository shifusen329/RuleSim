#!/bin/bash
# The Astrologian rules (EQ_JOB=whm: the White Mage's) through the Earthquake model (AstEqModel, `run --eq`) on a set of
# pulls, one line per Earthquake.
#
#   ast_eq_runs.sh <out dir> <rules dir> <actor id> [--set=a=b,...] -- <log>=<pulls> [<log>=<pulls> ...]
#
# e.g.  ast_eq_runs.sh eq_new 'C:\...\Examples' 10041112 -- "$LOGS/Network_30307_20261215.log=3,8,9" "$LOGS/Network_30307_20261224.log=165"
# Prints the verdict of each Earthquake (ok / WIPE / DEATH / EXPIRED / NOT OFF), when each Accretion came off, and the
# lowest HP anyone was left on by a pulse (the margin: a party that lives on 2% is not a plan). Each pull is its own
# process, EQ_JOBS (default 8) at a time; its full model log goes to <out dir>/<log date>_<pull>.txt. The model drops the
# party to 1 HP at cast +7.05 (2026-12-30; it used to at +5.0, 2 s before any log does).
set -u
out="$1"; rules="$2"; me="$3"; shift 3
extra=()
while [ $# -gt 0 ] && [ "$1" != "--" ]; do extra+=("$1"); shift; done
shift
here="$(cd "$(dirname "$0")" && pwd)"
dll="$here/../src/RuleSim/bin/Release/net10.0/RuleSim.dll"
mkdir -p "$out"; rm -f "$out"/*.txt
one() {
  log="$1"; p="$2"; tag="$(basename "$log" .log | sed 's/.*_//')_$p"
  SIM_AUTOS=1 dotnet "$dll" run "$log" "$p" --job="${EQ_JOB:-ast}" --me="$me" --rules="$rules" --eq --eq-log --eq-verbose "${extra[@]}" > "$out/$tag.txt" 2>&1
}
# One process per log first: it builds the log's index cache, which parallel runs would fight over.
for spec in "$@"; do dotnet "$dll" pulls "${spec%=*}" ast --me="$me" > /dev/null 2>&1; done
n=0
for spec in "$@"; do
  log="${spec%=*}"; pulls="${spec##*=}"
  for p in ${pulls//,/ }; do
    one "$log" "$p" &
    n=$((n+1)); [ $((n % ${EQ_JOBS:-8})) -eq 0 ] && wait
  done
done
wait
cat "$out"/*.txt | grep -a "   EARTHQUAKE 2" | sed 's/ (cast at [0-9:.]*)//' | sort -t'#' -k1,1 -k2,2n | cut -c1-200
# Pulls where the logged player the rules stand in for holds an Accretion as a DPS are left out of the count: the rules
# read the holders' roles by job there.
echo "verdicts: $(cat "$out"/*.txt | grep -a '   EARTHQUAKE 2' | grep -av 'stand-in holds' | sed 's/.*): //; s/;.*//' | sort | uniq -c | tr '\n' ' ')"
cat "$out"/*.txt | grep -a '   EARTHQUAKE 2' | grep -av 'stand-in holds' | grep -a '): ok' | sed 's/.*lowest left by a pulse //; s/%.*//' | sort -n | awk '{a[NR]=$1; if ($1 < 20) k++} END {if (NR) printf "ok pulls: lowest left by a pulse min %d, median %d; under 20%%: %d of %d\n", a[1], a[int((NR+1)/2)], k, NR}'
