using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Logging;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The sailing AI of NPC ships (docs/sea-combat.md): patrol near home on the scene's sea mask, notice players within the
/// aggro radius (hunters), chase, turn to bring a broadside to bear and fire when the target is inside a battery's arc,
/// ram (armed ships) or board (raiding ships) when alongside, run at low hull, break off at the leash and sail home to
/// repair. Every new leg is sent like a player's ship move (0x27 with destination, speed and turn rate), so the original
/// client and Unity show the ships sailing.
/// </summary>
public sealed partial class SeaWorld
{
    private const float GoalSlack = 12f;
    private const int PathBudget = 30000;
    /// <summary>A* budget of the second try when the short search finds no way round (a chase round a large island; at most
    /// once per steering interval).</summary>
    private const int LongPathBudget = 250000;

    private NavGrid? GridOf(int scene)
        => _context.Settings.World.Collision ? SceneNavigation.ForMovement(_context.Settings.ResourcePath, scene, atSea: true) : null;

    /// <summary>Where a ship put down at (x, z) floats in the scene: on its main water, inside its bounds (ClientSession.Afloat).</summary>
    private (float X, float Z) Afloat(int scene, float x, float z)
        => GridOf(scene) is { IsWaterLevel: true } grid && ClientSession.Afloat(grid, x, z) is { } water ? water : (x, z);

    private float AggroRadiusOf(SeaNpcDefinition definition)
        => definition.AggroRadius > 0 ? definition.AggroRadius : Combat.Ai.AggroRadiusBase + Combat.Ai.AggroRadiusPerRank * Math.Max(1, definition.Rank);

    private float LeashOf(SeaNpcDefinition definition) => definition.LeashRadius > 0 ? definition.LeashRadius : Combat.Ai.LeashRadius;

    private float WanderOf(SeaNpcDefinition definition) => definition.WanderRadius > 0 ? definition.WanderRadius : Combat.Ai.WanderRadius;

    /// <summary>Rate of turn of an NPC ship now (tenths of a degree a second): her kind's and rank's (SeaAiRules.TurnTenths, BBO),
    /// less with hull damage as the captains' own ships (CombatRules.TurnFactor).</summary>
    public int TurnRateOf(SeaNpcState ship)
        => Math.Clamp((int)(Combat.Ai.TurnTenths(ship.Definition) * CombatRules.TurnFactor(Data.Rules, ship.Hull, ship.Definition.Hull)), 10, 1800);

    private static float SpeedOf(SeaNpcDefinition definition) => definition.Speed > 0 ? definition.Speed : 9f;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));

    private static bool Fightable(ClientSession session, SeaNpcDefinition ship)
        => session.InWorld && session.AtSea && !session.SeaSunk && session.Scene == ship.Scene && session.Copy == ship.Copy && session.Mover != null;

    private void AiTick(SeaNpcState ship, List<ClientSession> sailors, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaAiRules rules = Combat.Ai;
        // a quest battle's ship sails by her battle's rules (SeaWorld.QuestBattles)
        if (definition.Battle.Length > 0)
        {
            QuestShipTick(ship, sailors, now);
            return;
        }
        if (definition.Transient && EncounterShipDone(ship, now)) return;
        (float x, float z) = ship.Position;

        ClientSession? target = ship.Target;
        if (target != null && (!Fightable(target, definition) || (!definition.Aggressive && now > ship.AggroUntil)))
            target = ship.Target = null;

        float fromHome = Distance(x, z, ship.HomeX, ship.HomeZ);
        if (target != null && !definition.Transient && fromHome > LeashOf(definition))
        {
            Log.Debug("Sea", $"{definition.Name} breaks off the chase (leash)");
            target = ship.Target = null;
            ship.Mode = SeaNpcMode.Return;
        }

        if (target == null && definition.Aggressive && ship.Mode is not (SeaNpcMode.Return or SeaNpcMode.Flee))
        {
            target = Acquire(ship, sailors, x, z);
            if (target != null)
            {
                ship.Target = target;
                ship.AggroUntil = now + Data.Rules.AggroSeconds * 1000L;
                ship.NextShotAt = Math.Max(ship.NextShotAt, now + 1500);
                ship.Mode = SeaNpcMode.Chase;
                target.OnSeaNpcAggro(ship);
            }
        }

        // On the world map nobody fights: the hunter sails up to the captain and the battle moves offshore when the ships
        // meet (OceanContactRadius, Soldier96 2026-12-18 SEA-05); a captain who gets clear away is let go.
        if (target != null && IsOceanScene(definition.Scene))
        {
            (float tx, float tz) = target.Mover!.Now();
            float gap = Distance(x, z, tx, tz);
            if (gap > Combat.OceanContactRadius)
            {
                if (gap > AggroRadiusOf(definition) * 2f)
                {
                    ship.Target = null;
                    ship.Mode = SeaNpcMode.Return;
                    return;
                }
                ship.Mode = SeaNpcMode.Chase;
                Steer(ship, tx, tz, SpeedOf(definition), now, force: gap < Combat.OceanContactRadius * 3f);
                return;
            }
            if (!Engage(ship, target)) ship.Target = null;
            return;
        }

        int flee = definition.FleePercent >= 0 ? definition.FleePercent : definition.Boss ? 0 : rules.FleeHullPercent;
        if (target != null && flee > 0 && ship.RatioHull < flee)
        {
            Flee(ship, target, x, z, now);
            return;
        }
        if (target != null)
        {
            ship.Mode = SeaNpcMode.Chase;
            Fight(ship, target, x, z, now);
            return;
        }
        if (ship.Mode == SeaNpcMode.Flee || ship.Mode == SeaNpcMode.Chase) ship.Mode = SeaNpcMode.Return;
        // ambient traffic sails its lane to the far port (SeaWorld.Traffic)
        if (IsTraffic(definition) && !definition.Transient)
        {
            ship.Mode = SeaNpcMode.Patrol;
            TrafficSail(ship, now);
            return;
        }
        if (definition.Route.Count < 2 && (ship.Mode == SeaNpcMode.Return || fromHome > WanderOf(definition) * 1.5f))
        {
            ReturnHome(ship, x, z, now);
            return;
        }
        Patrol(ship, x, z, now);
    }

    /// <summary>The nearest player a hunter goes for: encounter ships only for their quarry; navy ships only for wanted
    /// players; pirates spare captains with notoriety (rules.PiratesSpareWanted) and protected newcomers.</summary>
    private ClientSession? Acquire(SeaNpcState ship, List<ClientSession> sailors, float x, float z)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (ship.Owner != null) return Fightable(ship.Owner, definition) ? ship.Owner : null;
        float aggro = AggroRadiusOf(definition);
        int protectedBelow = Combat.Encounters.ProtectedBelowTotalLevel;
        ClientSession? best = null;
        float bestDistance = float.MaxValue;
        foreach (ClientSession session in sailors)
        {
            if (!Fightable(session, definition)) continue;
            // traffic: patrols, frigates and armed merchants only go for notorious captains and enemies of their nation
            if (IsTraffic(definition)) { if (!TrafficHostileTo(definition, session)) continue; }
            // 0.70 Suspend.ini Other_000010503: "when Notoriety is 0, you will be attacked by Pirates NPC": NPC pirates leave a
            // captain with any notoriety alone (Crete pirates included), the navy goes only for the wanted
            else if (definition.Navy ? !session.IsPirate : Combat.Ai.PiratesSpareWanted && session.Notoriety > 0) continue;
            if (protectedBelow > 0 && session.TotalSkillLevel < protectedBelow) continue;
            if (definition.LuredByCargo && CargoLevel(session) <= 0) continue;
            // Protecting Flag: NPC pirates leave the captain alone (not the navy, not inside a sea instance he sailed into).
            if (!definition.Navy && !IsTraffic(definition) && definition.Instance.Length == 0 && session.SeaProtected) continue;
            // Instance ships go only for captains inside their waters (entered: told and level-checked first).
            if (definition.Instance.Length > 0 && !(_insideInstance.TryGetValue(session, out string? inside) && inside == definition.Instance)) continue;
            (float sx, float sz) = session.Mover!.Now();
            float distance = Distance(x, z, sx, sz);
            if (distance > aggro || distance >= bestDistance) continue;
            best = session;
            bestDistance = distance;
        }
        return best;
    }

    private void Fight(SeaNpcState ship, ClientSession target, float x, float z, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaAiRules rules = Combat.Ai;
        CannonDefinition cannon = CannonOf(definition);
        (float tx, float tz) = target.Mover!.Now();
        float distance = Distance(x, z, tx, tz);
        float speed = SpeedOf(definition);
        double bearing = Math.Atan2(tx - x, tz - z);

        bool closing = false;
        // A charge or a grapple under way sails itself (SeaWorld.Ram.cs); a grappled ship's guns are silent.
        if (ship.GrappleUntil > now) return;
        if (ship.ChargeUntil > now) closing = true;
        // A rammer closes in from anywhere inside gun range, as a boarder does below: the broadside stand-off keeps it near
        // 60 % of the range, so "< 60 %" was met only by chance and a rammer that came in from the side circled the target.
        else if (definition.Rams && now >= ship.NextRamAt && distance < CannonReach(cannon) * 1.2f)
        {
            closing = true;
            float reach = rules.RamReach + HullContact(ship, target, rules.RamContactDistance) - rules.RamContactDistance;
            if (distance <= reach && WayIn(ship, x, z, tx, tz, distance - reach + rules.RamReach - rules.RamContactDistance)) StartCharge(ship, target, now);
            else Steer(ship, tx, tz, speed, now, force: distance < reach * 3f, closingOn: target);
        }
        // A raider that may board closes in from anywhere inside gun range: the broadside stand-off below keeps it near
        // StandOffPercent (60 %) of the range, so the old "< 60 % of range" test was met only by chance and raiders shelled
        // the target until it sank (Unity raider runs, AUDIT 104/107).
        else if (definition.Boards && now >= ship.NextBoardAt && distance < CannonReach(cannon) * 1.2f && MayBoard(ship, target, now))
        {
            closing = true;
            float reach = rules.BoardReach + HullContact(ship, target, rules.BoardAlongsideDistance) - rules.BoardAlongsideDistance;
            if (distance <= reach && WayIn(ship, x, z, tx, tz, distance - reach + rules.BoardReach - rules.BoardAlongsideDistance)) StartGrapple(ship, target, now);
            else Steer(ship, tx, tz, speed, now, force: distance < reach * 3f, closingOn: target);
        }
        if (!closing)
        {
            float standOff = CannonReach(cannon) * Math.Clamp(rules.StandOffPercent, 20, 95) / 100f;
            if (distance > CannonReach(cannon) * 0.85f)
            {
                // Close in to a point on our side of the target, inside cannon range.
                float k = standOff / Math.Max(1f, distance);
                Steer(ship, tx - (tx - x) * k, tz - (tz - z) * k, speed, now);
            }
            else
            {
                // Bring a broadside to bear: sail across the line of sight, keeping the side the target is already on.
                double relative = RelativeBearing(ship.Heading, tx - x, tz - z);
                double course = bearing + (relative >= 0 ? -Math.PI / 2 : Math.PI / 2);
                // Too close: open the distance a little while turning.
                if (distance < standOff * 0.5f) course += relative >= 0 ? -0.5 : 0.5;
                const float Lead = 45f;
                Steer(ship, x + (float)Math.Sin(course) * Lead, z + (float)Math.Cos(course) * Lead, speed * 0.85f, now);
            }
        }

        if (now < ship.NextShotAt || distance > CannonReach(cannon)) return;
        double off = RelativeBearing(ship.Heading, tx - x, tz - z);
        int side = off >= 0 ? 1 : 0;
        if (!CombatRules.InFiringArc(off, side, cannon.FireAngle, rules.FireArcSlackDegrees)) return;
        // land between the ships stops the ball: hold fire (and look again in a second)
        if (!CannonPathClear(definition.Scene, x, z, tx, tz, cannon)) { ship.NextShotAt = now + 1000; return; }
        ship.NextShotAt = now + (long)(Math.Max(1f, cannon.ReloadSeconds) * 1000);
        ship.VolleysFired++;
        target.TakeSeaVolley(ship);
    }

    private void Flee(SeaNpcState ship, ClientSession from, float x, float z, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        if (ship.Mode != SeaNpcMode.Flee)
        {
            ship.Mode = SeaNpcMode.Flee;
            from.SeaAlert($"The {definition.Name} turns tail and runs!");
            from.SeaEvent(definition.Id, "Flees", ship.RatioHull);
        }
        (float tx, float tz) = from.Mover!.Now();
        float distance = Distance(x, z, tx, tz);
        if (distance > AggroRadiusOf(definition) * 2f)
        {
            ship.Target = null;
            if (definition.Transient)
            {
                from.SystemMessage($"The {definition.Name} escapes.");
                from.SeaEvent(definition.Id, "Escaped");
                Despawn(definition.Id);
                return;
            }
            ship.Mode = SeaNpcMode.Return;
            return;
        }
        float dx = x - tx, dz = z - tz;
        float length = Math.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
        Steer(ship, x + dx / length * 60f, z + dz / length * 60f, SpeedOf(definition), now);
        FleeingMine(ship, from, now);
    }

    private void ReturnHome(SeaNpcState ship, float x, float z, long now)
    {
        if (Distance(x, z, ship.HomeX, ship.HomeZ) > 10f)
        {
            ship.Mode = SeaNpcMode.Return;
            ship.HomeSince = 0;
            Steer(ship, ship.HomeX, ship.HomeZ, SpeedOf(ship.Definition), now);
            return;
        }
        if (ship.Mode == SeaNpcMode.Return)
        {
            ship.Mode = SeaNpcMode.Patrol;
            ship.HomeSince = now;
        }
        Patrol(ship, x, z, now);
    }

    private void Patrol(SeaNpcState ship, float x, float z, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        SeaAiRules rules = Combat.Ai;
        // Repairs at home after a fight.
        if (ship.HomeSince > 0 && now - ship.HomeSince > rules.RepairAtHomeSeconds * 1000L)
        {
            ship.HomeSince = 0;
            if (ship.Hull < definition.Hull || ship.Sailors < definition.Sailors || ship.Sail < definition.Sail)
            {
                ship.Hull = definition.Hull;
                ship.Sail = definition.Sail;
                ship.Sailors = definition.Sailors;
                SendRatios(ship);
            }
        }
        // a held ship (rammed, immobilised) starts no leg of her patrol either
        if (now < ship.HeldUntil || GivesWay(ship, now)) return;
        if (now < ship.NextDecisionAt) return;
        if (FollowRoute(ship, x, z, now)) return;
        if (ship.Moving) return;
        float wander = WanderOf(definition);
        NavGrid? grid = GridOf(definition.Scene);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            double angle = Random.NextDouble() * Math.PI * 2;
            float reach = wander * (0.3f + (float)Random.NextDouble() * 0.7f);
            float gx = ship.HomeX + (float)Math.Sin(angle) * reach, gz = ship.HomeZ + (float)Math.Cos(angle) * reach;
            if (grid != null && (!grid.IsWalkable(gx, gz) || !grid.LineOfSightClear(x, z, gx, gz))) continue;
            if (attempt < 4 && !CourseClear(ship, gx, gz)) continue;
            float speed = SpeedOf(definition) * Math.Clamp(rules.PatrolSpeedPercent, 10, 100) / 100f;
            MoveShip(ship, gx, gz, speed);
            float patrolSpeed = IsOceanScene(definition.Scene) ? ship.Mover.Speed : Math.Max(0.5f, speed);
            float seconds = Distance(x, z, gx, gz) / patrolSpeed;
            int pause = Random.Next(Math.Max(0, rules.WanderPauseMinSeconds), Math.Max(rules.WanderPauseMinSeconds, rules.WanderPauseMaxSeconds) + 1);
            ship.NextDecisionAt = now + (long)((seconds + pause) * 1000);
            return;
        }
        ship.NextDecisionAt = now + 3000;
    }

    /// <summary>Heads for a goal on the sea mask: kept on water, routed around land with A* (the first waypoint is sailed),
    /// re-sent only when the goal moved or the steering interval passed.</summary>
    private void Steer(SeaNpcState ship, float gx, float gz, float speed, long now, bool force = false, ClientSession? closingOn = null)
    {
        if (now < ship.HeldUntil || GivesWay(ship, now, closingOn)) return;
        (float x, float z) = ship.Position;
        NavGrid? grid = GridOf(ship.Definition.Scene);
        if (grid != null)
        {
            // a chase or flight towards the scene's edge stops at it (the goal is kept inside the water's bounds)
            if (grid.IsWaterLevel) (gx, gz) = ClientSession.ClampToSea(grid, gx, gz);
            if (!grid.IsWalkable(gx, gz))
            {
                if (grid.NearestWalkable(gx, gz, 16) is not { } water) return;
                (gx, gz) = water;
            }
            if (!grid.LineOfSightClear(x, z, gx, gz))
            {
                List<(float X, float Z)>? path = grid.FindPath(x, z, gx, gz, PathBudget, 8);
                // round a large island the short search runs out: look further, but not on every tick
                if (path is not { Count: > 0 } && (force || now >= ship.NextSteerAt)) path = grid.FindPath(x, z, gx, gz, LongPathBudget, 8);
                if (path is not { Count: > 0 })
                {
                    ship.NextSteerAt = now + 2000;
                    return;
                }
                (gx, gz) = path[0];
            }
        }
        (float goalX, float goalZ) = ship.Goal;
        bool newGoal = Distance(gx, gz, goalX, goalZ) > GoalSlack || !ship.Moving;
        if (!force && (!newGoal || now < ship.NextSteerAt) && ship.Moving) return;
        if (Distance(x, z, gx, gz) < 1f) return;
        ship.NextSteerAt = now + (long)(Math.Max(0.3f, Combat.Ai.SteerSeconds) * 1000);
        MoveShip(ship, gx, gz, speed);
    }

    /// <summary>A course to (gx, gz). World-map ships sail straight legs. Offshore, a manoeuvre is sent chord by chord
    /// when enabled and when the arc fits the sea mask.</summary>
    private void MoveShip(SeaNpcState ship, float gx, float gz, float speed, Action<ManeuverSettings>? tune = null)
    {
        Mover mover = ship.Mover;
        // Damage Square Sail / Damage Rudder accidents slow her (SeaWorld.Weapons.cs).
        float cruise = Math.Max(0.5f, speed * ship.SpeedFactor);
        bool worldMap = IsOceanScene(ship.Definition.Scene);
        if (worldMap) cruise = _context.Settings.World.WorldMapCoordinateSpeed(cruise);
        int rate = worldMap ? 0 : TurnRateOf(ship);
        ship.Legs++;
        ship.Chords.Clear();
        int serial = ++ship.ChordSerial;
        // a ship found off the scene's water (a spawn from older data) is put afloat first, never sailed over the land
        if (GridOf(ship.Definition.Scene) is { IsWaterLevel: true } sea && !ClientSession.InMainWater(sea, mover.Now().X, mover.Now().Z)
            && ClientSession.Afloat(sea, mover.Now().X, mover.Now().Z) is { } afloat)
        {
            Log.Debug("Sea", $"{ship.Definition.Name} off the water at ({mover.Now().X:F1}, {mover.Now().Z:F1}): put afloat at ({afloat.X:F1}, {afloat.Z:F1})");
            ship.PlaceAt(afloat.X, afloat.Z, mover.HeadingNow());
            mover = ship.Mover;
            serial = ship.ChordSerial;
            byte[] place = ship.PlacePacket();
            foreach (ClientSession session in Sailors(ship.Definition)) session.Send(place, $"({ship.Definition.Name} afloat)");
        }
        if (!worldMap && _context.Settings.World.ShipManoeuvres)
        {
            (float x, float z) = mover.Now();
            var settings = new ManeuverSettings
            {
                CruiseSpeed = cruise,
                TurnRate = rate,
                StartSpeed = mover.SpeedNow,
                StartTurn = mover.Manoeuvring && mover.HeadingNow() != mover.Heading ? mover.Turn : 0,
                AccelerationSeconds = _context.Settings.World.ShipAccelerationSeconds,
                DecelerationSeconds = _context.Settings.World.ShipDecelerationSeconds,
                TurnAccelerationSeconds = _context.Settings.World.ShipTurnAccelerationSeconds,
                TurnDecelerationSeconds = _context.Settings.World.ShipTurnDecelerationSeconds,
            };
            tune?.Invoke(settings);
            NavGrid? grid = GridOf(ship.Definition.Scene);
            Func<float, float, float, float, bool>? clear = grid != null && grid.IsWalkable(x, z) ? grid.LineOfSight : null;
            List<ManeuverLeg>? plan = ShipManeuver.PlanInside(x, z, mover.HeadingNow(), [(gx, gz)], settings, clear);
            if (plan is { Count: > 0 })
            {
                foreach (ManeuverLeg chord in plan.Skip(1)) ship.Chords.Enqueue(chord);
                SailChord(ship, plan[0], chained: false);
                if (ship.Chords.Count > 0) FollowChords(ship, serial);
                return;
            }
        }
        mover.TurnRate = rate;
        mover.MoveTo(gx, gz);
        mover.Speed = cruise;
        byte[] move = ship.PlacePacket();
        foreach (ClientSession session in Sailors(ship.Definition)) session.Send(move, $"({ship.Definition.Name} sails)");
    }

    private void SailChord(SeaNpcState ship, ManeuverLeg chord, bool chained)
    {
        ship.Mover.Begin(chord, chained);
        byte[] move = ship.PlacePacket();
        foreach (ClientSession session in Sailors(ship.Definition)) session.Send(move, $"({ship.Definition.Name} sails)");
    }

    /// <summary>Sends the queued chords of a ship's manoeuvre a moment before each previous one ends.</summary>
    private void FollowChords(SeaNpcState ship, int serial)
    {
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TimeSpan delay;
                lock (_context.World.Sync)
                {
                    if (serial != ship.ChordSerial || ship.Dead || ship.Gone || ship.Chords.Count == 0) return;
                    float left = ship.Mover.SecondsLeft;
                    if (left <= 0.12f)
                    {
                        SailChord(ship, ship.Chords.Dequeue(), chained: true);
                        if (ship.Chords.Count == 0) return;
                        left = ship.Mover.SecondsLeft;
                    }
                    delay = TimeSpan.FromSeconds(Math.Clamp(left - 0.1f, 0.02f, 1f));
                }
                await GameClock.Delay(delay);
            }
        });
    }

    private void SendRatios(SeaNpcState ship)
    {
        byte[] state = ScenePackets.ObjectProperties(ship.Definition.Id, SeaPackets.Known(new PropertyBag
        {
            ["RatioShipHP"] = ship.RatioHull,
            ["RatioHP"] = ship.RatioHull,
            ["RatioSailHP"] = ship.RatioSail,
            ["RatioSailorHP"] = ship.RatioSailors,
                ["S/HP"] = Math.Max(0, ship.Hull),
                ["S/MaxHP"] = ship.Definition.Hull,
                ["S/SailHP"] = Math.Max(0, ship.Sail),
                ["S/MaxSailHP"] = ship.Definition.Sail,
                ["NumSailor"] = Math.Max(0, ship.Sailors),
                ["NumSailorMax"] = ship.Definition.Sailors,
        }));
        foreach (ClientSession session in Sailors(ship.Definition)) session.Send(state, $"({ship.Definition.Name} state)");
    }

    /// <summary>Armed ships ram: hull damage by their speed and their own whole hull, limited by their level (CombatRules.NpcRamHull).</summary>
    private void Ram(SeaNpcState ship, ClientSession target, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        ship.NextRamAt = now + Combat.Ai.RamSeconds * 1000L;
        int hull = CombatRules.RamOnCaptain(CombatRules.NpcRamHull(SpeedOf(definition), definition.Hull, definition.Level), target.ShipHullMax);
        // the pirate's own planks suffer a tenth, as before (on BBO a captain's ram costs him nothing; a pirate's was not seen)
        ship.Hull = Math.Max(1, ship.Hull - Math.Max(1, hull / 10));
        SendRatios(ship);
        Log.Info("Sea", $"{definition.Name} rams {target.Name} for {hull}");
        // the blow: the rammer's Bumping glow, SpecialEffect "bump" on the rammed ship (0.70 SpecialEffect.ini, sound 275)
        NpcBumping(ship, 1);
        Later(2, () => { if (!ship.Dead && !ship.Gone) NpcBumping(ship, 0); });
        (float sx, float sz) = ship.Position;
        ShipEffect(definition, target.ObjectId, target, "bump", sx, sz);
        target.TakeSeaNpcBlow(ship, hull, 0, 0, $"The {definition.Name} rams your ship!");
        // Bounce off: open the distance again, first astern (a long hull that turned at once would sweep across the target).
        (float x, float z) = ship.Position;
        float back = SpeedOf(definition) * 0.5f;
        (float bx, float bz) = Ahead(x, z, ship.Mover.HeadingNow(), -back * BackOffMilliseconds / 1000f);
        if (Hulls.Of(definition.Model) != null && (GridOf(definition.Scene)?.LineOfSight(x, z, bx, bz) ?? true))
        {
            ship.GivingWayUntil = now + BackOffMilliseconds;
            BackOff(ship, bx, bz, back);
            return;
        }
        (float tx, float tz) = target.Mover!.Now();
        float dx = x - tx, dz = z - tz;
        float length = Math.Max(0.1f, MathF.Sqrt(dx * dx + dz * dz));
        Steer(ship, x + dx / length * 40f, z + dz / length * 40f, SpeedOf(definition), now, force: true);
    }

    /// <summary>Raiders board only alongside a weaker crew (SeaAiRules.BoardCrewAdvantagePercent) and once the guns have done
    /// their work: after BoardAfterSeconds of fighting or with the target's hull under BoardTargetHullPercent. Before, a raider
    /// with one sailor more grappled at once and starter ships lost their crew in the first minute.</summary>
    public bool MayBoard(SeaNpcState ship, ClientSession target, long now)
    {
        SeaAiRules rules = Combat.Ai;
        int theirs = ship.Sailors, mine = target.Character.Sailors;
        if (theirs <= 0) return false;
        BoardingDirectory decks = BoardingDirectory.Of(_context);
        if (decks.Holds(ship) || decks.EncounterOf(target) != null) return false;
        if (theirs * 100L < (long)Math.Max(1, mine) * Math.Max(100, rules.BoardCrewAdvantagePercent)) return false;
        bool softened = target.ShipHull * 100L < (long)target.ShipHullMax * Math.Clamp(rules.BoardTargetHullPercent, 0, 100);
        return softened || now - ship.FightingSince >= rules.BoardAfterSeconds * 1000L;
    }

    /// <summary>Rounds of crew fighting (boarders' rank against the defending captain's Sea Battle level): sailors lost on each
    /// side. Shared by the AI and the balance model (SeaBattleSim).</summary>
    public static (int LostDefenders, int LostBoarders) BoardingFight(int boarders, int defenders, int rank, int seaBattleLevel, int rounds, Random random,
        int defenderAttackPercent = 100, int defenderTakenPercent = 100)
    {
        double theirPower = (100 + 10 * Math.Max(1, rank)) * Math.Max(0, defenderTakenPercent) / 100.0;
        double myPower = (100 + 5 * Math.Max(0, seaBattleLevel)) * Math.Max(0, defenderAttackPercent) / 100.0;
        int lostMine = 0, lostTheirs = 0;
        for (int round = 0; round < Math.Max(1, rounds) && defenders > 0 && boarders > 0; round++)
        {
            int hitMe = Math.Min(defenders, Math.Max(1, (int)Math.Round(boarders * theirPower / 100.0 * (0.12 + random.NextDouble() * 0.12))));
            int hitThem = Math.Min(boarders, Math.Max(0, (int)Math.Round(defenders * myPower / 100.0 * (0.12 + random.NextDouble() * 0.12))));
            defenders -= hitMe;
            boarders -= hitThem;
            lostMine += hitMe;
            lostTheirs += hitThem;
        }
        return (lostMine, lostTheirs);
    }

    /// <summary>Raiding ships board: a few rounds of crew fighting; a crew beaten to the last man loses the boarding (its ship
    /// sinks), boarders beaten to the last man lose theirs.</summary>
    private void Board(SeaNpcState ship, ClientSession target, long now)
    {
        SeaNpcDefinition definition = ship.Definition;
        ship.NextBoardAt = now + Combat.Ai.BoardSeconds * 1000L;
        int theirs = ship.Sailors, mine = target.Character.Sailors;
        if (theirs <= 0) return;
        if (mine <= 0)
        {
            // An empty deck (every sailor wounded): nobody is left to fight the boarders off, the boarding is lost and the ship
            // sinks. Before, the raider came alongside, found no defender to beat and shelled the helpless ship for minutes (live 0.70 audit).
            Log.Info("Sea", $"{definition.Name} boards {target.Name}: no healthy sailor aboard, the boarding is lost");
            target.TakeSeaNpcBlow(ship, 0, 0, 0,
                $"Pirates of the {definition.Name} board your ship! None of your sailors is fit to fight them off.", boarding: true);
            return;
        }
        // with healthy sailors on both sides the crews fight on the boarding deck (BoardingDirectory, the one owner of boardings)
        BoardingDirectory decks = BoardingDirectory.Of(_context);
        if (decks.DeckAvailable && target.InWorld && target.AtSea && !target.SeaSunk)
        {
            if (decks.Refusal(target, ship) is null) decks.Start(target, ship, playerAttacks: false);
            return;
        }
        (int lostMine, int lostTheirs) = BoardingFight(theirs, mine, definition.Rank, target.SkillLevel("SKILL_SEABATTLE"), Combat.Ai.BoardingRounds, Random,
            target.BoardingAttackPercent, target.BoardingTakenPercent);
        ship.Sailors = Math.Max(0, ship.Sailors - lostTheirs);
        SendRatios(ship);
        Log.Info("Sea", $"{definition.Name} boards {target.Name}: {lostMine} of his crew down, {lostTheirs} pirates down");
        target.TakeSeaNpcBlow(ship, 0, 0, lostMine,
            $"Pirates of the {definition.Name} board your ship! {lostMine} of your sailors are wounded, {lostTheirs} boarders fall.", boarding: true, boardersLost: lostTheirs);
        if (ship.Sailors <= 0 && !ship.Dead) target.SinkSeaNpcBy(ship);
    }

    private static double RelativeBearing(int headingTenths, float dx, float dz)
    {
        double bearing = Math.Atan2(dx, dz) * 1800.0 / Math.PI;
        double relative = (bearing - headingTenths) % 3600.0;
        if (relative > 1800.0) relative -= 3600.0;
        if (relative <= -1800.0) relative += 3600.0;
        return relative;
    }
}
