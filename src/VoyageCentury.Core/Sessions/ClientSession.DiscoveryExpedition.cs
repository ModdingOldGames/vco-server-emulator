using VoyageCentury.Core.Data;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

public sealed partial class ClientSession
{
    private sealed class DiscoveryExpedition(DiscoveryDefinition finding, int sailors, float x, float z, long start, long duration, bool ashore)
    {
        public DiscoveryDefinition Finding { get; } = finding;
        public int Sailors { get; set; } = sailors;
        public float X { get; } = x;
        public float Z { get; } = z;
        public long Start { get; } = start;
        public long Duration { get; } = duration;
        public bool Ashore { get; } = ashore;
        public int Phase { get; set; }
        public int Provisions { get; set; }
        public bool Clue { get; set; }
        public bool Rescue { get; set; }
        public int Fish { get; set; }
    }

    // Prompts between the begin/end packets are also shown as the green exploration feed.
    private void ExplorationPrompt(string message) => SystemMessage(message, SystemMessageKind.Prompt);

    private const string SearchInterrupted = "Exploration interrupted. Your ship is moving.";

    private void StartDiscoveryExpedition(DiscoveryDefinition finding, int sailors, float x, float z, long now)
    {
        // The handbook says more hands shorten the search. The reference video does not expose the server formula.
        int baseSeconds = Math.Clamp(WorldSettings.SeaExpeditionBaseSeconds, 5, 600);
        int seconds = ExpeditionRules.Seconds(baseSeconds, finding.Grade, sailors);
        var (water, land) = ExpeditionLanding(finding);
        _discoveryExpedition = new(finding, sailors, x, z, now, seconds * 1000L, water != land);
        Send(UiPackets.BeginDiscoveryExpedition(Scene, water.X, water.Z, land.X, land.Z, seconds), "(discovery expedition)");
        ExplorationPrompt($"You send {sailors} {(sailors == 1 ? "sailor" : "sailors")} to explore. Keep the ship still.");
    }

    private ((float X, float Z) Water, (float X, float Z) Land) ExpeditionLanding(DiscoveryDefinition finding)
    {
        var target = (X: finding.X, Z: finding.Z);
        if (MovementGrid is not { IsWaterLevel: true } grid) return (target, target);
        if (!InMainWater(grid, target.X, target.Z) && Afloat(grid, target.X, target.Z) is { } beach)
            return (beach, target);

        // Many authored coastal finds are a few cells offshore. Look for nearby dry ground before using an open-water search.
        float step = grid.CellSize;
        for (int ring = 1; ring <= 4; ring++)
        for (int bearing = 0; bearing < 8; bearing++)
        {
            float angle = bearing * MathF.PI / 4f;
            float landX = target.X + MathF.Cos(angle) * step * ring;
            float landZ = target.Z + MathF.Sin(angle) * step * ring;
            if (grid.IsWalkable(landX, landZ) || ClampToSea(grid, landX, landZ) != (landX, landZ)) continue;
            if (Afloat(grid, landX, landZ) is { } landing) return (landing, (landX, landZ));
        }
        return (target, target);
    }

    private void TickDiscoveryExpedition(long now)
    {
        if (_discoveryExpedition is not { } party) return;
        if (!AtSea || SeaSunk || Mover == null)
        {
            RecallDiscoveryParty("The expedition has ended.");
            return;
        }
        (float x, float z) = Mover.Now();
        // Catch displacement outside normal routing, including a forced move between ticks.
        if (Mover.SpeedNow > 0f || SeaDistance(x, z, party.X, party.Z) > 0.001f)
        {
            RecallDiscoveryParty(SearchInterrupted);
            return;
        }

        TickSearch(party, now - party.Start);
    }

    private void TickSearch(DiscoveryExpedition party, long elapsed)
    {
        int phase = (int)Math.Min(ExpeditionRules.Steps + 1, elapsed * (ExpeditionRules.Steps + 1) / party.Duration);
        while (_discoveryExpedition == party && party.Phase < phase)
        {
            party.Phase++;
            if (party.Phase == 1)
                ExplorationPrompt(party.Ashore ? "Your sailors have gone ashore and begun the search." : "Your sailors are searching the nearby waters.");
            else if (party.Phase > ExpeditionRules.Steps) FinishDiscoveryExpedition(party);
            else DiscoveryExpeditionEvent(party);
        }
    }

    private float SearchOffset(DiscoveryExpedition party) =>
        SeaDistance(party.X, party.Z, party.Finding.X, party.Finding.Z) - ShoreGap(party.Finding.X, party.Finding.Z);

    /// <summary>The wounded sailors a treatment kit heals, 0 for other articles.</summary>
    internal static int CrewKitCapacity(string name) => name switch { "IDName00004697" => 5, "IDName00004699" => 15, ExpeditionRules.HighKit => 40, _ => 0 };

    private bool UseCrewKit(int slot, string name)
    {
        int capacity = CrewKitCapacity(name);
        if (capacity == 0) return false;
        int treated = Math.Min(capacity, Character.SailorsWounded);
        if (!AtSea || SeaSunk || treated == 0)
        {
            SystemMessage("Use this kit at sea to treat wounded sailors.");
            return true;
        }
        TakeFromBag(slot, 1, "(sailor treatment)");
        SetSailors(Character.Sailors + treated, Character.SailorsWounded - treated);
        ExplorationPrompt($"{treated} wounded sailors recovered.");
        Save();
        return true;
    }

    private bool Reinforce(DiscoveryExpedition party, int amount)
    {
        int available = Character.Sailors - party.Sailors;
        if (amount <= 0 || available < 1 || party.Sailors != 0) return false;
        party.Sailors = Math.Min(amount, available);
        ExplorationPrompt($"{party.Sailors} replacement sailors resume the search.");
        return true;
    }

    private void DiscoveryExpeditionEvent(DiscoveryExpedition party)
    {
        int grade = party.Finding.Grade;
        int exposed = Math.Min(party.Sailors, Character.Sailors);
        if (exposed <= 0)
        {
            RecallDiscoveryParty("Your search party ran out of sailors.");
            return;
        }
        var incident = ExpeditionRules.Incident(grade, Random.Shared.Next(1000));
        switch (incident)
        {
            case ExplorationEvent.Missing:
            case ExplorationEvent.Injury:
            case ExplorationEvent.Fight:
            case ExplorationEvent.Animals:
                int affected = ExpeditionRules.Casualties(exposed, grade, WornSum("ReduceSailorDamage"), Random.Shared.Next(1, 4));
                int lost = incident switch
                {
                    ExplorationEvent.Missing => affected,
                    ExplorationEvent.Fight => (affected + 1) / 2,
                    _ => 0
                };
                int healed = incident == ExplorationEvent.Fight ? (affected - lost) / 2 : 0;
                int wounded = affected - lost - healed;
                party.Sailors -= affected - healed;
                SetSailors(Character.Sailors - affected + healed, Character.SailorsWounded + wounded);
                ExplorationPrompt(incident switch
                {
                    ExplorationEvent.Missing => $"{lost} sailors lost their way and went missing.",
                    ExplorationEvent.Fight => $"A fight broke out. {lost} died, {wounded} wounded, {healed} treated.",
                    ExplorationEvent.Animals => $"Wild animals attacked. {wounded} sailors were injured.",
                    _ => $"An accident injured {wounded} sailors."
                });
                Save();
                if (party.Sailors == 0)
                {
                    if (Character.Sailors > 0 && party.Phase < ExpeditionRules.Steps)
                        ExplorationPrompt("Send replacements with Discovery before the next report.");
                    else RecallDiscoveryParty("The expedition has no healthy sailors left to continue.");
                }
                break;
            case ExplorationEvent.Provisions:
                if (party.Provisions != 0) goto default;
                party.Provisions = ExpeditionRules.Supplies(party.Finding, SearchOffset(party));
                ExplorationPrompt($"Your sailors gathered {party.Provisions} provisions.");
                break;
            case ExplorationEvent.Fish:
                party.Fish++;
                ExplorationPrompt("Your sailors brought back a basket of fish.");
                break;
            case ExplorationEvent.Recruits:
                int recruits = Math.Min(FleetSailorsMax - Character.Sailors - Character.SailorsWounded, Random.Shared.Next(1, grade + 2));
                if (recruits <= 0) goto default;
                SetSailors(Character.Sailors + recruits, Character.SailorsWounded);
                party.Clue = true;
                ExplorationPrompt($"{recruits} sailors joined your crew and pointed out a trail.");
                Save();
                break;
            case ExplorationEvent.Damage:
                if (grade < 3) goto default;
                SetShipHull(Math.Max(1, ShipHull - grade));
                SetShipSail(Math.Max(1, ShipSail - grade));
                ExplorationPrompt("A squall damaged the hull and sails.");
                Save();
                break;
            case ExplorationEvent.Trail:
                party.Clue = true;
                ExplorationPrompt("Your sailors picked up a fresh trail.");
                break;
            case ExplorationEvent.Rescue:
                if (SearchOffset(party) > 8 || party.Rescue) goto default;
                party.Rescue = true;
                ExplorationPrompt("Your sailors rescued a local chief who offered to guide the expedition.");
                break;
            default:
                ExplorationPrompt("Your sailors report that the search is still underway.");
                break;
        }
    }

    private void FinishDiscoveryExpedition(DiscoveryExpedition party)
    {
        var finding = party.Finding;
        bool replacement = MissingRecord(finding);
        if ((Character.Discoveries.Contains(finding.Id) && !MissingRecord(finding)) || !DiscoveryBook.CanSurvey(finding, DiscoveryGrade, PilotReady, EquippedTelescopeLevel, ActiveShip.LevelMove))
        {
            RecallDiscoveryParty("Your sailors return.");
            return;
        }
        void Give(string key, int amount)
        {
            if (amount <= 0) return;
            if (GiveItem(key, amount)) AnnounceGain(key, amount);
            else ExplorationPrompt($"No room aboard for {Context.Data.NameOf(key)}.");
        }
        Give(ProvisionItem, party.Provisions);
        Give(ExpeditionRules.Fish, party.Fish);
        RefreshSupplies();
        var gear = Bags[ViewId.Equipped].Values.Select(i => i.Name).ToHashSet();
        int chance = ExpeditionRules.Chance(finding.Grade, SearchOffset(party), party.Clue,
            gear.Contains(ExpeditionRules.Compass) && ActiveShip.LevelMove >= 91,
            gear.Contains(ExpeditionRules.Ring), gear.Contains(ExpeditionRules.Necklace));
        if (finding.Id == 0 || Math.Min(party.Sailors, Character.Sailors) <= 0 || (!party.Rescue && !CombatRules.Chance(chance)))
            RecallDiscoveryParty("Your sailors return without a discovery. Try the centre of the sparkle.");
        else
        {
            RecallDiscoveryParty("Your sailors return with a discovery.");
            Discover(finding);
            if (party.Rescue && !replacement && Character.Discoveries.Contains(finding.Id))
            {
                Give(ExpeditionRules.HighKit, ExpeditionRules.RescueKits);
                Give(ExpeditionRules.RescueGift, 1);
                SetMoney((long)Money + ExpeditionRules.RescueSilver);
                ExplorationPrompt("The chief rewarded you with 35,000 silver.");
            }
        }
        Save();
    }

    private void RecallDiscoveryParty(string message)
    {
        if (_discoveryExpedition == null) return;
        _discoveryExpedition = null;
        if (message.Length > 0) ExplorationPrompt(message);
        Send(UiPackets.EndDiscoveryExpedition(), "(discovery expedition ended)");
    }
}
