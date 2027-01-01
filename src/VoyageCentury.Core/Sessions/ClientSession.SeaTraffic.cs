using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The captain's side of the ambient sea traffic (SeaWorld.Traffic, docs/sea-combat.md 4d): what attacking and sinking a
/// nation's trade ship, convoy, patrol or frigate (or a pirate faction's smuggler) does to his amity, notoriety and
/// reputation, what its hold yields, and the guards of a port whose nation he has made an enemy of.
/// <list type="bullet">
/// <item>Every attack (a broadside, ram or boarding that lands; clicking the ship to start the battle is no attack) lowers
/// amity with the ship's nation by its importance, not below -100; sinking it with amity above -1 sets it to -1, and raises
/// amity with its enemy by the importance, up to ten times the importance (17173 zt2-1, Snail 2004 [high]; Tristan: Agate
/// ships +5 Tortuga amity up to 50 [medium]; BBO EBookInfo: "Destroy White trading ships and navy ships to gain amity with
/// pirates").</item>
/// <item>Attacking a city fleet ship (patrol, frigate) earns notoriety (0.70 Suspend.ini Other_000010503 [client]): the
/// first attack gives the Pink mark, a sinking one more point, as attacking and killing a player [estimate: amounts].</item>
/// <item>A ship that struck first (volley, ram or boarding) may be fought off at no cost, amity and notoriety alike
/// (SelfDefence) [owner 2027-01-01].</item>
/// <item>Guards arrest a captain with negative amity with their port's nation (woniu 2j/xszd_7 and hhcs_10 [high]); the
/// term served, the nation is friendly again (amity 0).</item>
/// </list>
/// </summary>
public sealed partial class ClientSession
{
    private int _trafficNoticeShip;

    /// <summary>Amity with a nation or pirate faction (0 when never changed).</summary>
    public int NationAmity(string nation) => nation.Length > 0 && Character.NationAmity.TryGetValue(nation, out int value) ? value : 0;

    /// <summary>Changes amity with a nation within [floor, cap]; returns the change made.</summary>
    public int ChangeNationAmity(string nation, int delta, int floor = int.MinValue, int cap = int.MaxValue)
    {
        if (nation.Length == 0 || delta == 0) return 0;
        int before = NationAmity(nation);
        int after = before + delta;
        if (delta < 0) after = before <= floor ? before : Math.Max(floor, after);
        else after = before >= cap ? before : Math.Min(cap, after);
        if (after == before) return 0;
        Character.NationAmity[nation] = after;
        SendCountryAmity();
        return after - before;
    }

    /// <summary>The nation of a port scene's group (seacombat.json Traffic.Nations, else rules.json Nobility.GroupNations), "" for none.</summary>
    public string NationOfScene(int scene) => Nations.OfScene(GameplayData.For(Context.Settings), Sea.Combat.Traffic, Rule.Nobility, scene);

    /// <summary>One attack of this captain on a traffic ship landed (broadside, ram, boarding).</summary>
    internal void OnTrafficAttacked(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaTrafficRules rules = Sea.Combat.Traffic;
        ChooseByHand(ship); // a ram or a boarding party is his own attack as well as a click
        if (SelfDefence(ship)) return;
        bool first = _trafficNoticeShip != definition.Id;
        _trafficNoticeShip = definition.Id;
        int lost = -ChangeNationAmity(definition.Nation, -Math.Max(1, definition.Importance), floor: rules.AmityFloor);
        if (lost > 0 && first)
            SystemMessage($"You attack a ship of {definition.Nation}: your amity with {definition.Nation} falls to {NationAmity(definition.Nation)}.", SystemMessageKind.System);
        if (definition.CityFleet && Character.Notoriety < Pvp.PinkNotoriety)
        {
            Character.Notoriety = Pvp.PinkNotoriety;
            Character.NotorietyClock = 0;
            SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
            SystemMessage($"You fired on the {definition.Name} of the {definition.Nation} fleet: your notoriety rises to {Character.Notoriety}.", SystemMessageKind.System);
        }
        if (lost > 0 || first) SeaEvent(definition.Id, "TrafficAttacked", definition.Nation, NationAmity(definition.Nation), Character.Notoriety);
    }

    /// <summary>This captain sank a traffic ship (after the silver and reputation of ApplySeaNpcDamage): amity, notoriety,
    /// the hold's goods and now and then the captain's drawing.</summary>
    internal void OnTrafficSunk(SeaNpcState ship)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaWorld sea = Sea;
        SeaTrafficRules rules = sea.Combat.Traffic;
        bool defence = SelfDefence(ship);
        if (!defence && definition.Nation.Length > 0 && NationAmity(definition.Nation) > -1)
        {
            Character.NationAmity[definition.Nation] = -1;
            SendCountryAmity();
        }
        string enemy = sea.TrafficEnemyOf(definition);
        int importance = Math.Max(1, definition.Importance);
        int gained = ChangeNationAmity(enemy, importance, cap: importance * Math.Max(1, rules.EnemyAmityTimes));
        SystemMessage(gained > 0
            ? $"Amity: {definition.Nation} {NationAmity(definition.Nation)}, {enemy} {NationAmity(enemy)} (+{gained})."
            : $"Amity: {definition.Nation} {NationAmity(definition.Nation)}.", SystemMessageKind.System);
        if (definition.CityFleet && !defence)
        {
            Character.Notoriety = Math.Max(Pvp.PinkNotoriety, Character.Notoriety) + Math.Max(1, Pvp.NotorietyPerMurder);
            Character.NotorietyClock = 0;
            SetProperty("Notoriety", Character.Notoriety, visibleToOthers: true);
            SystemMessage(IsPirate ? $"Sinking a ship of the {definition.Nation} fleet raises your notoriety to {Character.Notoriety}: you are wanted as a pirate."
                : $"Sinking a ship of the {definition.Nation} fleet raises your notoriety to {Character.Notoriety}.", SystemMessageKind.System);
        }
        if (definition.CargoGoods.Count > 0 && definition.CargoAmount > 0)
        {
            string goods = definition.CargoGoods[sea.Random.Next(definition.CargoGoods.Count)];
            int amount = 1 + sea.Random.Next(Math.Max(1, definition.CargoAmount));
            bool stowed = AddSalvagedGoods(goods, amount);
            ShowSeaSpoils(0, 0, [(goods, Context.Data.PhotoOf(goods), amount, !stowed)]);
            if (stowed) AnnounceGain(goods, amount);
            else SystemMessage("Your hold is full: the salvaged cargo is lost.", SystemMessageKind.Prompt);
        }
        if (sea.Random.Next(100) < Math.Clamp(rules.DrawingPercent, 0, 100) && SeaWorld.CaptainDrawing(definition.Rank, sea.Random) is { } drawing
            && ItemCatalog.Find(drawing) != null)
        {
            bool taken = ReceiveIntoBag(drawing, 190101, 1, "(captain's drawing)");
            ShowSeaSpoils(0, 0, [(drawing, 190101, 1, !taken)]);
            if (taken) AnnounceGain(drawing, 1);
            else SystemMessage("Your bag is full: the spoils are lost.", SystemMessageKind.Prompt);
        }
        SeaEvent(definition.Id, "TrafficSunk", definition.Nation, NationAmity(definition.Nation), enemy, NationAmity(enemy), Character.Notoriety);
        Log.Info(Tag, $"{Name} sank traffic ship {definition.Name} of {definition.Nation}: amity {NationAmity(definition.Nation)}, {enemy} {NationAmity(enemy)}, notoriety {Character.Notoriety}");
    }

    /// <summary>Guards of a port whose nation this captain has negative amity with arrest him (CheckGuards).</summary>
    private bool CheckNationGuards(int scene)
    {
        if (Character.Notoriety > 0 || !Pvp.Guarded(scene, IsPirate)) return false;
        string nation = NationOfScene(scene);
        if (nation.Length == 0 || NationAmity(nation) >= 0) return false;
        Sea.Later(1.0, () =>
        {
            if (!InWorld || Scene != scene || Imprisoned || NationAmity(nation) >= 0) return;
            // served, the prisoner is a friend of the nation again (woniu 2j/hhcs_10: "friendly")
            Character.NationAmity[nation] = 0;
            SendCountryAmity();
            Arrest($"The guards of {nation} recognise an enemy of their country");
        });
        return true;
    }

    /// <summary>Rows of the CountryAmity table: every nation with a value, by name.</summary>
    private IEnumerable<object[]> CountryAmityRows()
        => Character.NationAmity.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new object[] { pair.Key, pair.Value.ToString() });

    /// <summary>Sends the Society tab's amity list again (after any change).</summary>
    public void SendCountryAmity()
    {
        if (!InWorld) return;
        SendTable(GameTables.CountryAmity, CountryAmityRows());
    }

    /// <summary>"Amity" (text command): this captain's amity with every nation and faction he has dealt with.</summary>
    public void ReportNationAmity()
    {
        if (Character.NationAmity.Count == 0)
        {
            SystemMessage("You have no amity with any nation yet (all 0).");
            return;
        }
        SystemMessage("Amity: " + string.Join(", ", Character.NationAmity.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value}")) + ".");
    }
}
