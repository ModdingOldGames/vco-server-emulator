# Crafting window ("Workshop"): problems and plan

Only the window changes. Recipes, materials, costs, times, chances and skill EXP stay as they are.

## What makes crafting complicated today

1. **The entrance is hidden.** Command window (Ctrl+A), "On Land" tab, right-click a small icon. There is no key, and no hint after a skill tutor has taught the skill.
2. **Six separate windows, two dropdowns each.** Up to 273 articles (Sewing) stand unsorted in an 11 px list. No search, no groups, nothing shows what can be made now.
3. **Materials are words only.** "Need 9 Level 1 Cloth (lack 9)": no picture, no count of what you have, no word on where to get it.
4. **Crafts depend on each other, and nobody says so.** A sword needs iron from the Mining window and timber from the Timber-felling window.
5. **The deciding numbers are missing:** chance of success, skill EXP, time, SP, and what a failure costs.
6. **Obstacles are told too late.** Missing tool, low SP or a full bag appear only in the chat, after the button was pressed.
7. **"Auto-compound" has no number, no progress and no stop.** The result stands only in the chat.
8. **Unlearned articles are invisible,** so nobody learns that they exist or where their drawing is.
9. **Nothing is remembered.** Every opening starts at the first article again.

## Plan

One window for all six production skills, in the timber and parchment style of the conversation window, 880 x 640 (fits 1024 x 768).

- **Top:** a tab per skill with your level. Unlearned skills are grey; a click says which tutor teaches them.
- **Left:** search, "Only what I can make now", "Also show unlearned", groups to open and close (can make / all). A row has picture, name, level and a mark; the marks differ in shape, not only in colour.
- **Right:** the article, its effect, skill and tool beside your own, chance, for weapons, outfits and hats the chance of more than +1 with the most possible ("Better than +1: 35%, up to +8"), EXP, time, and what a failure costs.
- **Materials:** picture and "2 needed, 12 in bag" in words, green with a tick or red. A missing one names its source: storage, merchant, own craft, gathering or monster. "Recipe" jumps to the material's own recipe, "Back to ..." returns.
- **Storage** doesn't count, and the line says so: "8 in your storage, fetch them first".
- **Merchant:** the nearest one that sells it: this town first, then by sea distance from the player's port. Merchant and monster names are links that lead there with Find NPC / Auto Navigate, as in the quest texts.
- **Amount:** 1, 10, most, or typed. The needs count for the whole amount ("For 10 pieces": 20 needed, 12 in bag, red), and "Most" is what the bag allows.
- **While working:** bar, "Making 4 of 10", made, failed, EXP so far, Stop (the piece in hand is finished first). The window may be closed: the work goes on, and opening it again shows the progress. When the series ends early, the window and the chat say why (material, SP, tool, bag full).
- **Doing something else (changed 2026-12-29, CRAFT-01):** nobody makes anything while he fights, trades or walks on land, and beginning one of these, or to gather, or being hit, breaks the work off. Making something ends the gathering at once, at the vein or a step away; what was left of the last stroke waits until the piece is done, so the two never run side by side. The piece in hand is put aside: material, SP and tool wear are only taken when a piece is finished, so nothing is lost. A ship under sail does not count, and sitting down is allowed. Before that the work went on during a walk or a fight.
- **"Auto-compound"** is replaced by the amount; "Use better materials" stays, with clear words.
- **Unlearned article:** one line says where the drawing is, if the data knows it. Otherwise it says only that it is not learned.
- **Keys:** arrows, Enter, Tab (next skill), F (search), Esc. Last skill, article and filters are remembered per character.
- **Entrance:** the compose icons stay and open the right tab. New: one "Workshop" icon in the Command window, which can lie on the shortcut bar, and a line in the chat when a production skill is learned.
- **Classic window:** stays, under the existing setting "Classic talk and shop windows".

## Work

- **Server:** one new answer for the window with chance, EXP, time, loss, tool state, sources and unlearned recipes. It uses the functions the craft itself uses, so the window can't show other numbers. Only materials in the bag count, as today; storage is only shown.
- **Client:** new panel on the existing timber kit, repeat and stop on the client as "Auto-compound" does it today.
- **Texts** in six languages; `docs/guides/crafting.md` with new pictures.
- **Tests:** shown chance and EXP equal the craft's, every state (can make, material, skill, tool, drawing), stop, German at 1024 x 768, then a look in the game.
