#!/bin/bash
# nin_top5.sh <folder of rebuilt logs> [stress] [RuleSim args ...]
#
# Replays the five top FFLogs Ninjas' Dancing Mad kills (fflogs_pull.sh's Network_39999_*.log, all in one folder) through a
# Ninja rule file and prints the replay's summary: the rules against each player's own play by the same model.
#
#   nin_top5.sh <logs> --rules=<RuleSim>/fixtures/nin --select=NIN_Simple.json --by-action --lost
#   nin_top5.sh <logs> --ab=optSomething=1            an A/B on a define of the selected file
#   nin_top5.sh <logs> stress [args]                  the same file pressed four ways: every step with no lag (the default),
#                                                     a held key with 150 ms of status lag, and mashing at 250 / 400 ms with
#                                                     200 / 300 ms of lag; one line each with the Rabbit Mediums made
#
# Defaults: WrathCombo's examples folder and NIN_ST.json. Run from anywhere; RuleSim must be built (Release).
set -eu
LOGS=$1; shift
HERE=$(cd "$(dirname "$0")" && pwd)
BIN="$HERE/../src/RuleSim/bin/Release/net10.0"
run() { (cd "$BIN" && RR_LOGS="$LOGS" dotnet RuleSim.dll run all nin --from=20200101 "$@"); }
if [ "${1:-}" = "stress" ]; then
  shift
  for o in "--press=0 --lag=0" "--press=33 --lag=150" "--press=250 --lag=200" "--press=400 --lag=300"; do
    out=$(run $o "$@" 2>&1)
    all=$(echo "$out" | grep -E "^ALL" || echo "$out" | grep -E "^[A-Z].* [0-9]+ +[0-9]+ +[0-9]+ +[0-9]+ " | head -1)
    rab=$(echo "$out" | grep -oE "Rabbit Medium [0-9.]+" | head -1)
    echo "$o: $(echo "$all" | awk '{print "pot/min rules " $4 ", logged " $5 ", " $6}') ; ${rab:-Rabbit Medium ?} per pull"
  done
else
  run "$@"
fi
