using System;
using System.Collections.Generic;
using System.Linq;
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

        private const string OwnKey = "own-gather-spot";

        /// <summary>The bot's own tree or heap of this district: near ones likelier, one another bot works far less; kept while it works there.</summary>
        private static Entity? Own(BotContext c, AtlasNode node)
        {
            int state = SelectStateFor(node.Skill);
            var spots = c.World.Entities.Values.Where(e => e.Id >= FirstId && e.Id < Crops070.FirstCropId && e.Visible && e.Int("SelectState") == state)
                .Where(e => { (float x, float z) = e.PositionAt(GameClient.Now); return HuntBoard.Metres(x - node.X, z - node.Z) <= node.Reach; }).ToList();
            Entity? own = c.Memory.TryGetValue(OwnKey, out object? value) && value is ValueTuple<int, double> kept && c.Time - kept.Item2 < 30
                ? spots.FirstOrDefault(e => e.Id == kept.Item1) : null;
            if (own == null)
            {
                HashSet<int> claimed = HuntBoard.ClaimedIn(c.See.Name, c.See.SceneId);
                int i = HuntBoard.Choose(c.Random, spots.Select(e => (c.See.DistanceTo(e), 0f, claimed.Contains(e.Id))).ToList());
                own = i < 0 ? null : spots[i];
            }
            if (own == null) return null;
            c.Memory[OwnKey] = (own.Id, c.Time);
            HuntBoard.Claim(c.See.Name, c.See.SceneId, own.Id);
            return own;
        }

        /// <summary>Works the district: at a tree or a rock a click on its nearest one, else (agriculture: the farm scripts
        /// count seeds and crops from the district-wide work; no object shown) the district-wide "Gather". False when a bot first
        /// steps to another side of its tree, out of somebody who stands there.</summary>
        public static bool Work(BotContext c, AtlasNode node)
        {
            c.Memory[KeepApartReflex.WorkKey] = c.Time;
            if (node.Skill is "SKILL_MINING" or "SKILL_LUMBER" && (c.KeepsApart ? Own(c, node) : Nearest(c, node)) is { } spot)
            {
                (float x, float z) = spot.PositionAt(GameClient.Now);
                if (c.KeepsApart && !c.See.IsMoving && c.See.DistanceTo(x, z) < 2.5f && Elbow.Crowded(c) && Elbow.Side(c, x, z, 1.6f) is { } side
                    && c.See.DistanceTo(side.X, side.Z) > 0.8f)
                {
                    c.Client.MoveTo(side.X, side.Z);
                    return false;
                }
                c.Client.Interact(spot);
            }
            else c.Client.Command("Gather");
            return true;
        }
    }
}
