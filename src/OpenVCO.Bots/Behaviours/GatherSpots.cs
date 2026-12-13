using OpenVCO.Bots.Knowledge;
using OpenVCO.Client;
using OpenVCO.Client.World;

namespace OpenVCO.Bots.Behaviours
{
    /// <summary>
    /// The gathering objects the server shows in a district (a tree of a timber-felling district, the ore and plant
    /// markers; ids from 900000, SelectState 9 tree, 8 ore, 12 pick-up). A worker clicks one instead of gathering
    /// "anywhere in the district": the server walks him up to it (to the trunk, axe in reach), turns him to face it and
    /// keeps working it, as a player's click does.
    /// </summary>
    public static class GatherSpots
    {
        public const int FirstId = 900_000;

        public static int SelectStateFor(string skill) => skill switch
        {
            "SKILL_MINING" => 8,
            "SKILL_LUMBER" => 9,
            _ => 12,
        };

        /// <summary>The nearest such object of this district (inside its reach), or null (none shown: work it with "Gather").</summary>
        public static Entity? Nearest(BotContext c, AtlasNode node)
        {
            int state = SelectStateFor(node.Skill);
            Entity? best = null;
            float bestD = float.MaxValue;
            foreach (Entity e in c.World.Entities.Values)
            {
                if (e.Id < FirstId || e.Id >= Crops070.FirstCropId || !e.Visible || e.Int("SelectState") != state) continue;
                (float x, float z) = e.PositionAt(GameClient.Now);
                float dx = x - node.X, dz = z - node.Z;
                if (dx * dx + dz * dz > node.Reach * node.Reach) continue;
                float d = c.See.DistanceTo(x, z);
                if (d < bestD) { bestD = d; best = e; }
            }
            return best;
        }

        /// <summary>Works the district: at a tree or a rock a click on its nearest one, else (agriculture: the farm scripts
        /// count seeds and crops from the district-wide work; no object shown) the district-wide "Gather".</summary>
        public static void Work(BotContext c, AtlasNode node)
        {
            if (node.Skill is "SKILL_MINING" or "SKILL_LUMBER" && Nearest(c, node) is { } spot) c.Client.Interact(spot);
            else c.Client.Command("Gather");
        }
    }
}
