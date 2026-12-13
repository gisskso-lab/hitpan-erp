#!/usr/bin/env bash
# parse.sh <rundir> : writes parsed.txt (name=value per result row)
d=$1; awk -F'\t' '{ if ($0 ~ /^[a-z_0-9]+(\t[a-z_0-9]+)*$/ && $0 ~ /^[a-z]/) {h=$0; next} n=split(h,H,"\t"); split($0,V,"\t"); line=""; for(i=1;i<=n;i++) line=line H[i]"="V[i]" "; print line }' $d/out.txt | sed 's/b00x_tz_system=[^ ]* /b00x_tz_system=<non-ascii> /' > $d/parsed.txt
