import json,csv,os,sys
os.chdir(sys.argv[1]); d=json.load(open("data/game/item-models.json")); p="docs/values/world.csv"; t=open(p,encoding="utf8",newline="").read(); nl="\r\n" if "\r\n" in t else "\n"
L=t.split(nl); at=max(i for i,l in enumerate(L) if l.startswith("models,data/game/item-models.json,34901")); add=[]
for k,v in d.items():
    if "models,data/game/item-models.json,%s,"%k in t: continue
    n=int(k)
    if not (3490105<=n<=3490122 or 4900047<=n<=4900064 or 4950031<=n<=4950038 or 4950531<=n<=4950538): continue
    kind="outfit of an expedition, "+("man" if n%2 else "woman") if n<3500000 else "weapon of an expedition" if n<4950000 else "hat of an expedition, "+("man" if n%1000<500 else "woman")
    add.append('models,data/game/item-models.json,%s,%s,-,-,-,reborn-addition,our own model (CC-BY-SA-4.0; OpenVCO-ItemModels),"%s: own work, no 0.70 or BBO original; the value is the 0.70 model shown to a client that cannot draw ours",2026-12-28'%(k,v,kind))
L[at+1:at+1]=add; open(p,"w",encoding="utf8",newline="").write(nl.join(L)); print(len(add),add[:1])
