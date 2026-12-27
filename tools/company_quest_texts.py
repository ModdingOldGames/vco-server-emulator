"""Writes docs/design/company-quests-<company>.md, each company's quests as one file to read, and company-memories.md, the table
of what the game remembers and where it comes back, from the game data.

    python tools/company_quest_texts.py
"""
import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
GAME = ROOT / "data" / "game"
OUT = ROOT / "docs" / "design"
SKILLS = {"SKILL_SPEECHCRAFT": "Eloquence", "SKILL_NAVIGATE": "Voyage", "SKILL_SEABATTLE": "Sea Battle"}
ENDS = {"accept": "takes the quest", "done": "ends the talk, the step is done", "leave": "leaves"}


def silver(n):
    return f"{n:,} silver"


TITLES = {}


def condition(when):
    if when.startswith("!"):
        return "not: " + condition(when[1:])
    if when.startswith("q") and when[1:].isdigit():
        return f"\"{TITLES[int(when[1:])]}\" is done"
    return f"the game remembers {when}"


def memories(quests, companies):
    said, used = {}, {}
    for q in quests:
        for key in ("OfferTalk", "DoneTalk"):
            for node in q.get(key, []):
                for answer in node["Answers"]:
                    if answer.get("Remember"):
                        said[answer["Remember"]] = (q["Name"], answer["Text"])
                    if answer.get("When"):
                        used.setdefault(answer["When"].lstrip("!"), []).append(q["Name"])
                for other in node.get("Instead", []):
                    used.setdefault(other["When"].lstrip("!"), []).append(q["Name"])
    for c in companies:
        for p in c["People"]:
            for line in p["Lines"]:
                if line.get("When"):
                    used.setdefault(line["When"].lstrip("!"), []).append(f"{p['Name']}'s greeting")
    lines = ["# What the companies' quests remember", "", "Made by `tools/company_quest_texts.py`. Every word is kept when its step is handed in.", "",
             "| Word | Said in | The answer | Comes back in |", "|---|---|---|---|"]
    for word, (name, text) in said.items():
        lines.append(f"| {word} | {name} | {text} | {'; '.join(dict.fromkeys(used.get(word, []))) or '**nowhere**'} |")
    (OUT / "company-memories.md").write_text("\n".join(lines) + "\n", encoding="utf-8", newline="\n")
    return [word for word in said if word not in used]


def talk(out, nodes, who):
    number = {node["Id"]: i + 1 for i, node in enumerate(nodes)}
    for node in nodes:
        out.append(f"**{number[node['Id']]}. {who}:** {node['Says']}")
        out.append("")
        for other in node.get("Instead", []):
            out += [f"*If {condition(other['When'])}, instead:* {other['Says']}", ""]
        for answer in node["Answers"]:
            to = ENDS.get(answer["To"]) or f"to {number[answer['To']]}"
            kept = " (the game remembers this)" if answer.get("Remember") else ""
            only = f" (only if {condition(answer['When'])})" if answer.get("When") else ""
            out.append(f"- *{answer['Text']}* -> {to}{kept}{only}")
        out.append("")


def doing(q):
    n = q.get("Count", 1)
    many = f"{n} x " if n > 1 else ""
    article = ITEMS.get(q.get("Item", ""), "the find")
    if q.get("Targets"):
        return "defeat " + ", ".join(t["Name"] for t in q["Targets"])
    return {"Talk": "talk", "Kill": f"defeat {many}{q.get('TargetName', '')}", "Bring": f"bring {many}{article}", "Visit": f"go to {q.get('TargetName', '')}",
            "Deliver": "deliver " + ", ".join(ITEMS.get(i["Name"], "?") for i in q.get("GiveItems", [])), "Board": f"board {q.get('TargetName', '')}",
            "Dig": "dig" + (f" up {article}" if q.get("Item") else ""), "Sell": f"sell {many}{article} at a profit", "Battle": f"win the battle, {q.get('TargetName', '')}",
            "Discovery": f"discover {q.get('TargetName', '')}"}[q["Kind"]]


ITEMS = {}


def main():
    quests = json.loads((GAME / "company-quests.json").read_text(encoding="utf-8"))
    companies = json.loads((GAME / "companies.json").read_text(encoding="utf-8"))["Companies"]
    npcs = json.loads((GAME / "generated" / "npcs.json").read_text(encoding="utf-8"))
    npcs = npcs["Npcs"] if isinstance(npcs, dict) else npcs
    ITEMS.update({k: v for k, v in json.loads((GAME / "generated" / "strings.json").read_text(encoding="utf-8")).get("Strings", {}).items()})
    ITEMS.update({k: v["Name"] for k, v in json.loads((GAME / "company-articles.json").read_text(encoding="utf-8"))["Articles"].items()})
    names = {n["Id"]: f"{n.get('PersonalName') or n['Name']} ({n.get('Title') or n['Name']})" for n in npcs}
    names.update({p["Id"]: f"{p['Name']} ({p['Title']})" for c in companies for p in c["People"]})
    short = lambda i: names[i].split(" (")[0]
    TITLES.update({q["Id"]: q["Name"] for q in quests})
    for company in companies:
        out = [f"# {company['Name']}: all quest texts", "",
               "Made by `tools/company_quest_texts.py` from `data/game/company-quests.json` and `companies.json`: change the texts there.", "",
               "How to read it: each numbered line is one page of the conversation window. The lines in italics are the player's answers,",
               "with the page they lead to. A question that has been asked is not offered again. A quest that waits for something is in",
               "the game's data and switched off until that is built.", ""]
        mine = [q for q in quests if q["Company"] == company["Key"]]
        stories = {}
        for q in mine:
            stories.setdefault(q["Id"] // 100, []).append(q)
        for nr, steps in enumerate(stories.values(), 1):
            first, last = steps[0], steps[-1]
            title = re.sub(r" \(\d+/\d+\)$", "", first["Name"])
            out += [f"## {nr}. {title}{' (side story)' if first['Id'] % 10000 >= 1500 else ''}", ""]
            waits = list(dict.fromkeys(q["WaitsFor"] for q in steps if q.get("WaitsFor")))
            if waits:
                out += [f"*Switched off. Waits for:* {'; '.join(waits)}.", ""]
            others = [q for q in quests if q["Id"] in first.get("Excludes", [])]
            if others:
                out += [f"*A choice:* taking this closes \"{others[0]['Name']}\".", ""]
            needs = [f"{SKILLS[k]} {v}" for k, v in first.get("MinSkills", {}).items()]
            if first.get("MinWeapon"):
                needs.append(f"a weapon skill of {first['MinWeapon']}")
            if first.get("MinCompanyRank"):
                needs.append("rank " + company["Ranks"][first["MinCompanyRank"] - 1]["Title"])
            pays = [f"{sum(q.get('Standing', 0) for q in steps)} standing", silver(sum(q.get("Gold", 0) for q in steps))]
            if last.get("CompanyRank"):
                pays.append(f"rank {last['CompanyRank']}: **{company['Ranks'][last['CompanyRank'] - 1]['Title']}** and its outfit")
            out += [f"*Needs:* {', '.join(needs) or 'the quest before it'}. *Pays:* {', '.join(pays)}.", ""]
            out += [f"### The offer: {names[first['Giver']]}", ""]
            talk(out, first["OfferTalk"], short(first["Giver"]))
            if first.get("TooSoon"):
                out += [f"**When the skill is still too low:** {first['TooSoon']}", ""]
            if first.get("Waiting"):
                out += [f"**Asked again before it is done:** {first['Waiting']}", ""]
            for i, q in enumerate(steps, 1):
                out += [f"### Step {i}: {doing(q)}" + (f", then {names[q.get('ReturnNpc') or q['Target']]}" if q.get("ReturnNpc") or q["Target"] else ""), "", f"**Journal:** {q['Journal']}", ""]
                if q.get("TooPoor"):
                    out += [f"**Without the money:** {q['TooPoor']}", ""]
                if q.get("DoneTalk"):
                    talk(out, q["DoneTalk"], short(q.get("ReturnNpc") or q["Target"] or first["Giver"]))
                if q.get("Done"):
                    out += [f"**Last words:** {q['Done']}", ""]
        out += ["## What the people say when there is nothing to do", ""]
        for p in company["People"]:
            out += [f"### {p['Name']}, {p['Title']}", ""]
            for line in p["Lines"]:
                when = f"if {condition(line['When'])}" if line.get("When") else f"after {next(q['Name'] for q in mine if q['Id'] == line['After'])}" if line.get("After") else \
                    company["Ranks"][line["MinRank"] - 1]["Title"] if line.get("MinRank") else "Not a member"
                out.append(f"- *{when}:* {line['Text']}")
            out.append("")
        path = OUT / f"company-quests-{company['Key']}.md"
        path.write_text("\n".join(out).rstrip() + "\n", encoding="utf-8", newline="\n")
        print(f"{path}: {len(stories)} stories, {len(mine)} steps")
    if nowhere := memories(quests, companies):
        raise SystemExit("remembered and never used: " + ", ".join(nowhere))


if __name__ == "__main__":
    main()
