import json,sys
t=json.load(open(sys.argv[1],encoding="utf-8-sig")); S=t["Stops"] if isinstance(t,dict) else t
a,b=int(sys.argv[2]),int(sys.argv[3])
for s in S[a:b]:
    print("\n==",s["Name"],s["Kind"],"|",s.get("Hearsay",""),"|",s.get("Arrive",""))
    for p in s["Talk"]:
        d=p.get("Do") or {}
        print("[%s/%s]"%(p["Id"],p.get("Who","")),p.get("Says",""),{k:v for k,v in d.items() if v and k!="Feel"} or "")
        for i in p.get("Instead",[]): print("   {%s} %s"%(i.get("When"),i.get("Says")))
        for q in p.get("Answers",[]): print("   >",q.get("Text"),"->",q.get("To"),("("+q["When"]+")") if q.get("When") else "",",".join(q["Check"]["Skills"]) if q.get("Check") else "", "else "+q["Else"] if q.get("Else") else "")
    for k,e in s.get("Ends",{}).items(): print("END",k,e.get("Pay"),e.get("Say"))
