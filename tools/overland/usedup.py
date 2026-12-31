# Every stop of every road with its turn of story, so that nobody writes the same thing twice: docs/design/expedition-used-up.csv.
# Run after joining a city: python tools/overland/usedup.py <server folder> [<city.json not joined yet> ...]
import csv,glob,json,os,sys
os.chdir(sys.argv[1]); rows=[]
for f in sorted(glob.glob("data/game/overland/*.json"))+sys.argv[2:]:
    t=json.load(open(f,encoding="utf-8-sig")); road=os.path.basename(f)[:-5]; stops=t if isinstance(t,list) else t.get("Stops") if isinstance(t,dict) else None
    for s in stops or []:
        if not isinstance(s,dict) or "Name" not in s: continue
        ends=" / ".join(e.get("Say","") for e in (s.get("Ends") or {}).values() if isinstance(e,dict))
        rows.append([road,s["Name"],s.get("Kind",""),s.get("Twist") or s.get("Hearsay",""),s.get("OnlyHere",""),ends])
with open("docs/design/expedition-used-up.csv","w",encoding="utf-8",newline="") as o:
    w=csv.writer(o); w.writerow(["road","stop","kind","turn of story or what is said of it","only here","how it ends"]); w.writerows(rows)
print(len(rows),"stops")
