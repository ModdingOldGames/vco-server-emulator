# Packages for the translators and the checks over what comes back (docs/design/expedition-writing.md, 8).
#   python translate.py make  <server folder> <package folder> <senses.json> <city>     one file per language, "text" is empty
#   python translate.py check <server folder> <package folder> <language> ...           missing, marks, numbers, length, same as English
#   python translate.py take  <server folder> <package folder> <language> ...           into data/i18n/<language>/overland.json and overland-names.json
import collections,glob,json,os,re,sys
sys.stdout.reconfigure(encoding="utf-8")
mode,ROOT,PACK=sys.argv[1:4]; G=ROOT+"/data/game/overland/"; LANG=("de","fr","es","tr","zh")
TALK={"Hearsay","Arrive","Says","Text","Say","Cry","Rules","Greeting"}
load=lambda p: json.load(open(p,encoding="utf-8-sig"))
def known(l,skip=("overland-english.json",)):   # that file holds names still in English
    out={}
    for f in glob.glob(ROOT+"/data/i18n/"+l+"/*.json"):
        if os.path.basename(f) not in skip: out.update({a:b for a,b in load(f).items() if isinstance(b,str) and b.strip()})
    return out
def spoken(o,k=""):
    if isinstance(o,dict):
        for a,b in o.items(): yield from spoken(b,a)
    elif isinstance(o,list):
        for b in o: yield from spoken(b,k)
    elif isinstance(o,str) and k in TALK and re.search("[A-Za-z]{2}",o): yield o
def make():
    S=load(sys.argv[4]); city=sys.argv[5]; t=load(G+city+".json"); own=[]; seen=set()
    files=collections.defaultdict(set); times=collections.Counter()
    for f in sorted(glob.glob(G+"*.json")):
        n=os.path.basename(f)[:-5]
        if n in ("rules","gear","effects"): continue
        for s in spoken(load(f)): files[s].add(n); times[s]+=1
    sex=S["sex"]; cap="the captain (the player, a man or a woman: the words must suit both)"
    def add(kind,en,who,to,stop,sense,when=""):
        if not en or en in seen or not re.search("[A-Za-z]{2}",en): return
        seen.add(en); own.append(dict(kind=kind,stop=stop,sense=sense,who=who,to=to,**({"when":when} if when else {}),en=en,text=""))
    for s in sorted((s for s in files if len(files[s])>1),key=lambda s:(not s.startswith("- "),s)):
        w=t["Waymaster"]; guide=s in w["Rules"] or s==w["Greeting"] or len(s)>60; pack=s in("The loads are tied. Say when.",)
        add("common",s,"a Waymaster, man or woman" if guide else "a Packmaster, a woman" if pack else cap if not s.startswith("- ") else "nobody: what the captain does instead of an answer",
            cap if guide or pack else "whoever stands there, man or woman, one or several: keep it open" if not s.startswith("- ") else "","(in %d places of %d files)"%(times[s],len(files[s])),"the rules, told before the road" if guide else "a short answer to choose; it must fit in every one of these places")
    W0,P0=t["Waymaster"],t["Packmaster"]
    say=lambda n: n+", "+sex.get(n,"?")
    for r in [W0["Greeting"]]+W0["Rules"]: add("speech",r,say(W0["Name"]),cap+", politely","(the Waymaster in the city)",S["waymaster"])
    for stop in t["Stops"]:
        n=stop["Name"]; sense=S["stops"][n]; people={p["Id"]:p["Name"] for p in stop.get("People",[])}
        add("speech",stop.get("Hearsay"),say(P0["Name"]),cap+", politely",n,sense,"said of the way ahead, before one chooses it")
        add("speech",stop.get("Arrive"),say(P0["Name"]),cap+", politely",n,sense,"on arriving; a sentence between two dashes tells what is seen")
        for page in stop.get("Talk",[]):
            who=people.get(page.get("Who","")); speaker=say(who)+"; between dashes the teller speaks" if who else "the teller: what the captain sees or finds (%s)"%page["Id"]
            to=cap+", politely" if who and "child" not in sex.get(who,"") else cap if who else ""
            add("speech",page.get("Says"),speaker,to,n,sense,"page %s"%page["Id"])
            for i in page.get("Instead",[]): add("speech",i.get("Says"),speaker,to,n,sense,"page %s, later, when it is over"%page["Id"])
            for a in page.get("Answers",[]): add("answer",a.get("Text"),cap,(say(who)+(": a child, informally" if "child" in sex.get(who,"") else ", politely")) if who else "",n,sense,"answer on page %s, leads to %s"%(page["Id"],a.get("To"))+(", a skill check" if a.get("Check") else ""))
        for f in (stop.get("Fights") or {}).values():
            for foe in (f.get("Foes") or [])+(f.get("More") or []): add("speech",foe.get("Cry"),say(foe["Name"]),cap,n,sense,"a shout in the fight")
        for k,e in (stop.get("Ends") or {}).items(): add("ending",e.get("Say"),"the teller","",n,sense,"last line of the stop (%s): it must land"%k)
    # names, titles, notes
    add("name",t["Name"],"","","","the country, as the title of the road")
    for g in ("Waymaster","Packmaster"): add("name",t[g]["Name"],"","","","a person, "+sex.get(t[g]["Name"],"?"))
    maps=set()
    for stop in t["Stops"]:
        n=stop["Name"]; sense=S["stops"][n]; maps.add(str(stop.get("Map"))); add("name",n,"","",n,"title of the stop. "+sense)
        for p in stop.get("People",[]): add("name",p.get("Name"),"","",n,"a person or animal, "+sex.get(p["Name"],"?")); add("name",p.get("Title"),"","",n,"what %s is (%s)"%(p["Name"],sex.get(p["Name"],"?")))
        for f in (stop.get("Fights") or {}).values():
            for foe in (f.get("Foes") or [])+(f.get("More") or []): add("name",foe["Name"],"","",n,"an enemy")
        for page in stop.get("Talk",[]):
            for x in (page.get("Do") or {}).get("Feel") or []: add("name",x.get("Why"),"","",n,"where an effect comes from, stands behind its title")
    for f in sorted(glob.glob(ROOT+"/data/trails/*/*.trail.txt")):
        if any(m in os.path.basename(f) for m in maps):
            for line in open(f,encoding="utf-8"):
                if line.startswith("title "): add("name",line[6:].strip(),"","","","name of the map, shown on entering")
    arts=dict(load(ROOT+"/data/game/overland-articles.json")["Articles"]); p=G+"articles/"+city+".json"
    if os.path.exists(p): arts.update(load(p)["Articles"])
    for k,a in arts.items():
        if re.fullmatch(S["articles"],k): add("name",a.get("Name"),"","","","an article"); add("name",a.get("Note"),"the teller","","","note under the article "+str(a.get("Name")))
    os.makedirs(PACK,exist_ok=True)
    for l in LANG:
        k=known(l); rows=[]
        for r in own:
            r=dict(r); r["most"]=len(r["en"]) if l=="zh" else max(int(len(r["en"])*1.3),len(r["en"])+12)
            if r["en"] in k: r["text"]=k[r["en"]]; r["done"]=True
            rows.append(r)
        f=PACK+"/"+l+".json"
        if os.path.exists(f): raise SystemExit(f+" is there already: not overwritten")
        with open(f,"w",encoding="utf-8",newline="\n") as o: o.write("[\n"+",\n".join(json.dumps(r,ensure_ascii=False) for r in rows)+"\n]\n")
        with open(PACK+"/names."+l+".json","w",encoding="utf-8",newline="\n") as o: json.dump({n:k.get(n,"") for n in S["names"]},o,ensure_ascii=False,indent=1)
        todo=[r for r in rows if not r.get("done")]
        print(l,len(rows),"texts,",len(todo),"to do,",sum(len(r["en"].split()) for r in todo),"words;",dict(collections.Counter(r["kind"] for r in todo)))
NUMBER=load(os.path.join(os.path.dirname(os.path.abspath(__file__)),"numbers.json"))   # the number words in each language
def check(l):
    faults=[]; rows=load(PACK+"/"+l+".json"); same=collections.defaultdict(set)
    for i,r in enumerate(rows):
        e,x=r["en"],r["text"]; at="%s %d [%s]"%(l,i+1,e[:50])
        if not x.strip(): faults.append(at+" missing"); continue
        for m in re.findall(r"\{[^}]*\}|%\w|\\n",e):
            if m not in x: faults.append(at+" lacks "+m)
        dash=lambda s: len(re.findall(r"(?:^|\s)[-\u2013\u2014]+(?=\s|$)",s))
        if dash(e)!=dash(x): faults.append("%s dashes %d instead of %d"%(at,dash(x),dash(e)))
        if e.startswith("- ")!=x.startswith("- "): faults.append(at+" begins otherwise")
        if l!="zh" and sorted(re.findall(r"\d+",e))!=sorted(re.findall(r"\d+",x)): faults.append(at+" numbers")
        if r.get("numbers")!="meant":
            low=x.replace("\u0130","i").lower(); english=e.lower().replace("quarter","four").replace("third","three").replace("eighty","eighty four")   # quatre-vingts
            for n in re.findall(r"[a-z]+",e.lower()):
                if n in NUMBER and not re.search(NUMBER[n][l],low): faults.append(at+" number "+n+" not found (or mark the line \"numbers\": \"meant\")")
            for n,words in NUMBER.items() if l!="zh" else ():      # a number the English hasn't got: it was changed, or slipped in
                if n not in("two","ten","six","hundred","thousand") and not re.search(r"\b%s"%n[:5],english) and re.search(r"(?<!on )\b(%s)\b"%words[l],low): faults.append(at+" says "+n+", the English doesn't")
        if len(x)>r["most"]: faults.append("%s %d letters, at most %d"%(at,len(x),r["most"]))
        if x==e and r["kind"]!="name": faults.append(at+" is still English")
        if x!=x.strip() or "  " in x: faults.append(at+" blanks")
        same[e].add(x)
    faults+=["%s: two translations of %s"%(l,e[:60]) for e,v in same.items() if len(v)>1]
    print(l,len(rows),"texts,",len(faults),"remarks"); print("\n".join(faults[:400]))
def take(l):      # run tools/i18n/extract.py --only overland-names and --only overland first: a text goes where the English catalogue has it
    files={n:os.path.join(ROOT,"data","i18n",l,n+".json") for n in ("overland-names","overland")}
    tables={n:load(f) for n,f in files.items()}; english={n:load(os.path.join(ROOT,"data","i18n","en",n+".json")) for n in files}; put=collections.Counter()
    for r in load(PACK+"/"+l+".json"):
        if r.get("done") or not r["text"].strip(): continue
        n=next((n for n in files if r["en"] in english[n]),None); put[n or "not said on a settled road, or known elsewhere"]+=1
        if n: tables[n][r["en"]]=r["text"]
    for n,f in files.items():
        gone=[k for k in tables[n] if k not in english[n]]; put["no longer said"]+=len(gone)
        for k in gone: del tables[n][k]
        with open(f,"w",encoding="utf-8",newline="\n") as o: json.dump(dict(sorted(tables[n].items())),o,ensure_ascii=False,indent=1); o.write("\n")
    print(l,dict(put))
if mode=="make": make()
else:
    for l in sys.argv[4:]: (check if mode=="check" else take)(l)
