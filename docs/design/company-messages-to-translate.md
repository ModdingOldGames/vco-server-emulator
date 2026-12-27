# Company texts for the translators

The messages the server and the client put together themselves around the companies. Keys are the English texts; `{0}` holes must
survive and may change places. Translate into `data/i18n/<lang>/system.json` (first table) and `client-ui.json` (second table).
Spanish is done.

A company's name arrives in the hole without an article ("East India Company"), so word the line so that none is needed: Spanish
says "{0}: your standing rises by {1}." The captain may be a man or a woman.

## data/i18n/<lang>/system.json

| English | Where it appears |
|---|---|
| `Your standing with the {0} rises by {1}.` | message when a company task is handed in; {0} company, {1} number |
| `{0}: you are now {1}.` | message on a new rank; {0} company, {1} rank |
| `{0} standing with the {1}` | reward line on a task's page; {0} number, {1} company |
| `rank: {0}` | reward line on a task's page |
| `{0}: done.` | message when a step ends where it is done; {0} the task's name |
| `{0}: you dig it up.` | the same for something dug up |
| `{0}: {1}/{2} sold at a profit.` | progress of a task that asks for goods sold at a profit; {0} the task's name |
| `sell {0} {1} to {2} for more than you paid` | objective of such a task; {0} number, {1} goods, {2} person |
| `win the battle: {0}` | objective of a sea battle; {0} its name |
| `A choice: taking this closes "{0}" for good.` | note on a task's page; {0} the other task's name |
| `needs Eloquence {0}` | why a task cannot be taken yet, beside its name in the list; {0} skill level |
| `needs Voyage {0}` | the same |
| `needs Weapon skill {0}` | the same; the best weapon skill counts |
| `needs Eloquence {0}, Voyage {1}` | the same, East India Company |
| `needs Sea Battle {0}, Voyage {1}` | the same, Black Pennant |
| `needs Voyage {0}, Weapon skill {1}` | the same, Astrolabe Society |
| `Standing` | journal page of the companies: label before a number |
| `Weapon skill` | journal page: what the next rank asks for |
| `The next post is not open yet.` | journal page, hint |
| `There is no post above yours.` | journal page, hint at the highest rank |

Use the skill names your tables already have for Eloquence, Voyage and Sea Battle (`strings-by-english.json`).

## data/i18n/<lang>/client-ui.json

At most twice the English length plus 10 characters (Chinese: one and a half times plus 6).

| English | Where it appears |
|---|---|
| `Companies` | Voyage Log: tab and title |
| `YOUR POST` | companies' page: heading over the captain's rank |
| `NEXT POST` | companies' page: heading over the next rank |
| `Not a member` | companies' page: in place of a rank |

## data/i18n/<lang>/company-quests.json

`data/i18n/en/company-quests.json` now holds the keys. A key of a language that is not in it fails `I18nTableTests`, so old
wordings have to go when their English has changed (`company-text-changes.md`), and texts another English catalogue has are left
out ("Governor", "Guide", "Jailer", the pirate ships ...). What is still to do in a language:

    python tools/i18n/todo.py export --lang <lang> --only company-quests,system,client-ui --out <folder>

"Governor of the Company" is the captain's own rank 10 and stays neutral or generic. Honor Whitlock's title is "Governor at East
India House". The three journal lines ("Your task now: {0}. ..." and the two after it) stay in `company-quests.json`.
