#!/bin/bash
# nin_live_bench.sh <folder of cut runs> [RuleSim args ...]
#
# Replays your own Ninja pulls (real ACT logs: positions and facing are in them, so positionals and True North count)
# through a Ninja rule file and prints one line per run and the totals: the rules against your logged play, and the
# positionals each missed. The folder is act_runs.py's --out (one sub-folder per duty run, each with its Network_*.log);
# runs with no Ninja pull of a minute or more are skipped. Any zone (--zone=any).
#
#   act_runs.py <ACT log> --from 2026-12-14T13:50:00 --job NIN --out <folder>
#   nin_live_bench.sh <folder> --me=10041112 --set=optFeintOnRaidwide=1
#   nin_live_bench.sh <folder> --me=10041112 --rules=<other examples folder>          a changed file against the same pulls
#
# User, 2026-12-14: "audit the most recent NIN pulls and optimize".
set -u
DIR=$1; shift
HERE=$(cd "$(dirname "$0")" && pwd)
BIN="$HERE/../src/RuleSim/bin/Release/net10.0"
tr=0; tl=0; tm=0; pr=0; pl=0; pn=0
for f in "$DIR"/*/Network_*.log; do
  [ $(stat -c %s "$f") -gt 2000000 ] || continue
  out=$(cd "$BIN" && dotnet RuleSim.dll run "$f" nin --zone=any "$@" 2>&1)
  row=$(echo "$out" | grep -A1 "^Ninja  " | tail -1)
  [ -n "$row" ] || continue
  name=$(basename "$(dirname "$f")")
  # columns from the right: ... pulls min rules logged diff% gcdR gcdL kunaiR kunaiL
  read -r min rules logged diff <<<"$(echo "$row" | awk '{n=NF; print $(n-7), $(n-6), $(n-5), $(n-4)}')"
  posr=$(echo "$out" | grep "losses per pull, rules" | grep -oE "positionals missed [0-9.]+ of [0-9.]+" | awk '{print $3"/"$5}')
  posl=$(echo "$out" | grep "logged: Ninki" | grep -oE "positionals missed [0-9.]+ of [0-9.]+" | awk '{print $3"/"$5}')
  pulls=$(echo "$row" | awk '{n=NF; print $(n-8)}')
  printf "%-46s %2s pulls %5s min  rules %6s logged %6s %6s  positionals missed per pull: rules %-9s logged %s\n" "${name:0:46}" "$pulls" "$min" "$rules" "$logged" "$diff" "$posr" "$posl"
  tr=$(awk -v a=$tr -v r=$rules -v m=$min 'BEGIN{print a+r*m}'); tl=$(awk -v a=$tl -v r=$logged -v m=$min 'BEGIN{print a+r*m}'); tm=$(awk -v a=$tm -v m=$min 'BEGIN{print a+m}')
  pr=$(awk -v a=$pr -v p="${posr%/*}" -v n=$pulls 'BEGIN{print a+p*n}'); pl=$(awk -v a=$pl -v p="${posl%/*}" -v n=$pulls 'BEGIN{print a+p*n}'); pn=$(awk -v a=$pn -v p="${posr#*/}" -v n=$pulls 'BEGIN{print a+p*n}')
done
awk -v r=$tr -v l=$tl -v m=$tm -v pr=$pr -v pl=$pl -v pn=$pn 'BEGIN{ if (m>0) printf "ALL %d min: rules %.0f logged %.0f potency/min (%+.2f%%); positionals missed: rules %.0f, logged %.0f of about %.0f\n", m, r/m, l/m, 100*(r/l-1), pr, pl, pn }'
