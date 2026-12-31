using System;
using System.Linq;
using OpenVCO.Client.World;
using OpenVCO.Protocol;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The server's task dialogue: an NPC's list shows ten tasks a page ("Mining Task (Lv 20+)") with "More tasks..." for the
    /// next page; picking a task opens its details with Accept / Decline (ClientSession.ShowQuests / ShowQuestDetails).
    /// </summary>
    internal static class QuestDialogue
    {
        public const int FirstTask = 1000, FirstAccept = 20000, FirstPage = 30000;

        public static bool IsTitle(string text, string name)
            => text == name || (name.Length > 0 && text.StartsWith(name + " (Lv ", StringComparison.Ordinal));

        /// <summary>The list entry of a task whose title matches; 0 when it is not on this page.</summary>
        public static int Task(NpcDialogueMessage dialogue, Func<string, bool> title)
            => dialogue.Entries.Where(e => e.Type == DialogueEntry.Option && e.Number >= FirstTask && e.Number < FirstAccept && title(e.Text))
                .Select(e => e.Number).FirstOrDefault();

        /// <summary>Whether the list shown has this task's number.</summary>
        public static bool Offers(NpcDialogueMessage dialogue, int task)
            => task >= FirstTask && task < FirstAccept && dialogue.Entries.Any(e => e.Type == DialogueEntry.Option && e.Number == task);

        /// <summary>"More tasks..." on a list; 0 when the list has one page.</summary>
        public static int More(NpcDialogueMessage dialogue)
            => dialogue.Entries.Where(e => e.Type == DialogueEntry.Option && e.Number >= FirstPage && e.Number < FirstPage + 1000).Select(e => e.Number).FirstOrDefault();

        /// <summary>"Accept" on a task's details; 0 when the dialogue is no details page.</summary>
        public static int Accept(NpcDialogueMessage dialogue)
            => dialogue.Entries.Where(e => e.Type == DialogueEntry.Option && e.Number >= FirstAccept && e.Number < FirstPage).Select(e => e.Number).FirstOrDefault();
    }
}
