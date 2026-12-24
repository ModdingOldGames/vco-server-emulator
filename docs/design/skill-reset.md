# Resets at the Skill Tutor

Owner decision 2026-12-23: a player can spread his skill points anew at any Skill Tutor, **free of charge**. 0.70 has "Demote" and "Efface"
for 90 item-mall points; nobody can earn those here.

| Reset | Command | What comes back | What is lost |
|---|---|---|---|
| Special skills: one, all of one skill, or all | `Skill 6 <special skill, skill or ALL>` | the points, the tuition | nothing |
| Profession points: a pool, or all three | `Skill 7 <Sea, Land, Make or ALL>` | the points | nothing; the chosen profession stays |
| A promoted skill back to level 31 | `Skill 5 <skill>` | the place, its promotion fee, the tuition of its special skills | the levels above 31 and their experience |

Code: `ClientSession.SkillReset.cs`, client `SkillTutorPanel.cs` (tab Reset). Tests: `SkillResetTests`.

## Silver

No order of learning, erasing, demoting and promoting may ever make silver. So the server remembers what was paid:

- **Lessons** (`UniqueSkillEntry.Paid`): erasing returns today's price of the levels, never more than was paid. Levels that came free
  (study skills, quests, GM) add nothing.
- **Lessons from before the record** (`Paid` missing): level N cost 300 x N until 2026-12-21, much less than today's list. They return the
  lower of the two. The rest of today's price becomes **lesson credit** (`TuitionCredit`), which pays for special skills and never turns
  into silver. So a player who bought cheaply can learn as much again as he had, for nothing. The two days between the new prices and
  the record cannot be told apart: such lessons also return 300 x N, and the rest as credit.
- **Promotion** (`PromotionFees`): only the seventh place costs a fee (5,000,000). Giving up any skill while seven are held returns it; the next
  promotion to seven asks it again. A seventh place without a recorded fee (older saves, GM) returns a free promotion (`PromotionCredit`)
  instead of silver.

## Rules

- Only beside a Skill Tutor, on land, alive, not in a fight, not while trading or keeping a stall, and not if the silver would overflow the purse.
- Refused while something worn or fitted needs what would go: gear above skill level 31 on a demotion, cannons that need Cannon Fight.
- Ore, Log and Botany Study stay at level 1. Voyage cannot be demoted: it is promoted from birth.
- Demoting erases the special skills of that skill, since the points of level 31 may not carry them.
- Every other trace goes in the same step: shortcuts on both bars, automatic skills, cooldowns, stances, auras and support buffs, maximum HP
  and SP, load, cannon arcs. Everything is one save.
- Any tutor resets, but each teaches only up to his level. The question before the reset warns if this tutor cannot teach the old level again.
- Bots do not use resets.
