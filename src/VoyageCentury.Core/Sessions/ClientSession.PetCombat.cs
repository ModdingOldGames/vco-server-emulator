using OpenVCO.Formats.Navigation;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Protocol;
using VoyageCentury.Core.Protocol.Packets;

namespace VoyageCentury.Core.Sessions;

/// <summary>
/// The pet beside its owner (docs/pets.md "Combat"): it follows (runs beyond 5 m, walks within 5 m, stops within 1 m
/// [IGG 2008]); Attack sends it at the owner's target (a monster, or a player the owner may attack [IGG 2008]); Defend
/// (passive) strikes whatever attacks the owner; Stay holds the spot and strikes enemies that come near [client Pet_Stop];
/// the Frenzy and Alert states fight on their own within 10 m [client]. A monster it strikes turns on the pet; the kill,
/// its experience and spoils go to the owner [IGG 2008]; the pet gains battle EXP. No pets at sea.
/// </summary>
public sealed partial class ClientSession
{
    private float _petX;
    private float _petZ;
    private bool _petStay;
    private MonsterDefinition? _petTarget;
    private ClientSession? _petPlayerTarget;
    private long _petNextStrikeAt;
    private long _petFoughtAt;

    /// <summary>Where the pet stands now (for bots and tests).</summary>
    public (float X, float Z) PetPosition => (_petX, _petZ);

    public MonsterDefinition? PetTarget => _petTarget;

    /// <summary>Pet_Attack: the owner's selected target, else the nearest monster within reach.</summary>
    public void OrderPetAttack(PetRecord pet)
    {
        if (pet.Fealty < PetRule.ObedientFealty)
        {
            SystemMessage($"{pet.Name} ignores you. Feed it to win back its loyalty.");
            return;
        }
        if (CombatTarget != 0 && Context.World.Sessions.FirstOrDefault(s => s.ObjectId == CombatTarget) is { } player)
        {
            if (!MayAttackPlayer(player, out string reason))
            {
                SystemMessage(reason.Length > 0 ? reason : $"{pet.Name} may not attack {player.Name}.");
                return;
            }
            _petPlayerTarget = player;
            _petTarget = null;
            _petStay = false;
            SetPetDictate(PetDictateAttack);
            return;
        }
        MonsterDefinition? monster = Mover == null ? null : SkillTarget();
        if (monster == null)
        {
            SystemMessage("There is no enemy within reach.");
            return;
        }
        if ((monster.Guard || PetBook.ByTamable.ContainsKey(monster.Id)) && CombatTarget != monster.Id)
        {
            SystemMessage("Select the enemy your pet should attack.");
            return;
        }
        _petTarget = monster;
        _petPlayerTarget = null;
        _petStay = false;
        SetPetDictate(PetDictateAttack);
    }

    /// <summary>Sends the pet at a monster (bots, tests): as Pet_Attack with that monster selected.</summary>
    public bool SendPetAt(MonsterDefinition monster)
    {
        if (AtSea || ActivePet is not { } pet || pet.Fealty < PetRule.ObedientFealty) return false;
        if (!MaySee(monster)) return false;
        _petTarget = monster;
        _petPlayerTarget = null;
        _petStay = false;
        SetPetDictate(PetDictateAttack);
        return true;
    }

    private void TickPetCombat(PetRecord pet)
    {
        if (Mover == null) return;
        long now = GameClock.TickCount64;
        (float ox, float oz) = Mover.Now();
        if (_petTarget != null && (Context.World.Monster(_petTarget, Copy).Dead || _petTarget.Scene != Scene)) EndPetFight();
        if (_petPlayerTarget != null && (_petPlayerTarget.Hp <= 0 || !MayAttackPlayer(_petPlayerTarget, out _))) EndPetFight();
        if (_petTarget == null && _petPlayerTarget == null) _petTarget = PetAutoTarget(pet, ox, oz);
        if (_petPlayerTarget is { Mover: not null } victim)
        {
            (float vx, float vz) = victim.Mover.Now();
            if (StepPetTowards(pet, vx, vz, 1.5f) && now >= _petNextStrikeAt) PetStrikePlayer(pet, victim, now);
            return;
        }
        if (_petTarget != null)
        {
            MonsterState state = Context.World.Monster(_petTarget, Copy);
            // a pet that runs too far from its owner (30 m) comes back [estimate]
            if ((state.X - ox) * (state.X - ox) + (state.Z - oz) * (state.Z - oz) > 900)
            {
                EndPetFight();
                return;
            }
            if (StepPetTowards(pet, state.X, state.Z, 1.5f) && now >= _petNextStrikeAt) PetStrikeMonster(pet, _petTarget, state, now);
            return;
        }
        if (_petStay) return;
        FollowOwner(pet, ox, oz);
    }

    /// <summary>m/s a pet runs at (its walk is half of it).</summary>
    private const float PetRunSpeed = 6f;

    /// <summary>Metres to the right of its owner's way a pet runs while a pack animal walks on the left [ours].</summary>
    private const float PetBesidePack = 1.2f;

    private void FollowOwner(PetRecord pet, float ox, float oz)
    {
        // follow: run beyond 5 m, walk within, stop at 1-2 m behind the owner [IGG 2008]. The pet moves once a second, so it goes
        // for where its owner will be by the next one: aimed at where he is now, it stayed a whole second behind him
        float headX = 0f, headZ = 0f;
        if (!AtSea && Mover is { SecondsLeft: > 0f } mover)
        {
            float wayX = mover.DestinationX - ox, wayZ = mover.DestinationZ - oz, way = MathF.Sqrt(wayX * wayX + wayZ * wayZ);
            if (way > 0.01f)
            {
                float ahead = MathF.Min(1f, mover.Speed / way);
                (ox, oz) = (ox + wayX * ahead, oz + wayZ * ahead);
                (headX, headZ) = (wayX / way, wayZ / way);
            }
        }
        float dx = ox - _petX, dz = oz - _petZ;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        if (distance <= (AtSea ? 7f : Math.Max(PetRule.FollowStopWithin, 2f))) return;
        if (distance > 40)
        {
            // left far behind (a door, a teleport): it catches up at once
            _petX = ox + 1.5f;
            _petZ = oz + 1.5f;
            BroadcastPetMove(_petX, _petZ, _petX, _petZ, 0);
            return;
        }
        // a pack animal walks behind on the left: the pet keeps to the right of the way, where there is room
        if (PackWalks && (headX != 0f || headZ != 0f))
        {
            float sideX = ox - headX * 1.5f + headZ * PetBesidePack, sideZ = oz - headZ * 1.5f - headX * PetBesidePack;
            if (MovementGrid is not { } room || room.IsWalkable(sideX, sideZ))
            {
                StepPetTowards(pet, sideX, sideZ, 0.2f, MathF.Max(PetRunSpeed, LandRunSpeed * 1.15f));
                return;
            }
        }
        float keep = (AtSea ? 6f : 1.5f) / distance;
        // no slower than an owner who runs faster than usual, and a little more to catch up; a sick pet still falls behind
        StepPetTowards(pet, ox - dx * keep, oz - dz * keep, 0.2f, AtSea ? PetRunSpeed : MathF.Max(PetRunSpeed, LandRunSpeed * 1.15f));
    }

    /// <summary>Who the pet fights on its own: Stay (near the pet), Frenzy (within 10 m), Defend and Alert (an enemy that
    /// fights the owner within 10 m) [client, IGG 2008]. Tamable animals and guards are never picked [IGG 2008].</summary>
    private MonsterDefinition? PetAutoTarget(PetRecord pet, float ox, float oz)
    {
        float range = PetRule.ActiveRange;
        bool frenzy = PetStateOn(pet, "1*Pet_A");
        bool guard = Character.PetDictate == PetDictateDefend || PetStateOn(pet, "1*Pet_D");
        if (!_petStay && !frenzy && !guard) return null;
        (float cx, float cz) = _petStay ? (_petX, _petZ) : (ox, oz);
        return Context.Data.Monsters.InScene(Scene)
            .Where(m => MaySee(m) && !PetBook.ByTamable.ContainsKey(m.Id))
            .Select(m => (Monster: m, State: Context.World.Monster(m, Copy)))
            .Where(p => !p.State.Dead && !p.State.Fled)
            .Where(p => (p.State.X - cx) * (p.State.X - cx) + (p.State.Z - cz) * (p.State.Z - cz) <= range * range)
            .Where(p => (frenzy || _petStay) && (p.Monster.Aggressive || p.State.Target != null) || p.State.Target == this)
            .OrderBy(p => (p.State.X - cx) * (p.State.X - cx) + (p.State.Z - cz) * (p.State.Z - cz))
            .Select(p => p.Monster).FirstOrDefault();
    }

    private void EndPetFight()
    {
        _petTarget = null;
        _petPlayerTarget = null;
        if (Character.PetDictate == PetDictateAttack) SetPetDictate(PetDictateFollow);
    }

    /// <summary>Moves the pet up to one second's run toward (x, z), stopping <paramref name="within"/> short; true when it is
    /// there.</summary>
    private bool StepPetTowards(PetRecord pet, float x, float z, float within, float run = PetRunSpeed)
    {
        float dx = x - _petX, dz = z - _petZ;
        float distance = MathF.Sqrt(dx * dx + dz * dz);
        // a wall or a fence in between: round it on the players' walk grid, as the monsters go (World.StepTowards)
        bool detour = false;
        float whole = distance;
        if (!AtSea && MovementGrid is { } grid && grid.IsWalkable(_petX, _petZ) && grid.IsWalkable(x, z) && !grid.LineOfSight(_petX, _petZ, x, z)
            && grid.FindPath(_petX, _petZ, x, z, maxExpanded: 2048) is { Count: > 0 } path)
        {
            (float X, float Z) corner = FarthestInSight(grid, path, run * PetSpeedPercent(pet) / 100f) ?? (x, z);
            detour = corner != (x, z);
            if (detour)
            {
                (dx, dz, within) = (corner.X - _petX, corner.Z - _petZ, 0f);
                distance = MathF.Sqrt(dx * dx + dz * dz);
            }
        }
        if (!detour && distance <= within + 0.05f) return true;
        // run speed of the owner beyond 5 m, a walk within [IGG 2008], slowed by poor health [IGG 2008]
        float speed = (whole > PetRule.FollowRunBeyond ? run : 3f) * PetSpeedPercent(pet) / 100f;
        float step = MathF.Min(speed, distance - within);
        float tx = _petX + dx / distance * step, tz = _petZ + dz / distance * step;
        BroadcastPetMove(_petX, _petZ, tx, tz, speed);
        _petX = tx;
        _petZ = tz;
        return !detour && distance - step <= within + 0.05f;
    }

    /// <summary>The farthest point of a path, up to <paramref name="reach"/> metres along it, the pet can walk straight to. The next corner
    /// alone is not enough: beside a rock the path has one every few steps, and the pet spent a second on each.</summary>
    private (float X, float Z)? FarthestInSight(NavGrid grid, List<(float X, float Z)> path, float reach)
    {
        (float X, float Z)? best = null;
        (float X, float Z) at = (_petX, _petZ);
        float gone = 0f;
        foreach ((float X, float Z) corner in path)
        {
            float dx = corner.X - at.X, dz = corner.Z - at.Z, length = MathF.Sqrt(dx * dx + dz * dz);
            int steps = Math.Max(1, (int)MathF.Ceiling(length / 0.5f));
            for (int i = 1; i <= steps; i++)
            {
                if (gone + length * i / steps > reach + 0.5f) return best;
                (float X, float Z) point = (at.X + dx * i / steps, at.Z + dz * i / steps);
                float fromPet = (point.X - _petX) * (point.X - _petX) + (point.Z - _petZ) * (point.Z - _petZ);
                if (fromPet > 0.04f && (best == null || grid.LineOfSight(_petX, _petZ, point.X, point.Z))) best = point;
            }
            gone += length;
            at = corner;
        }
        return best;
    }

    private void BroadcastPetMove(float fromX, float fromZ, float toX, float toZ, float speed)
    {
        int heading = World.HeadingTo(fromX, fromZ, toX, toZ) ?? 0;
        byte[] move = speed > 0
            ? ScenePackets.PlaceObject(PetObjectId, fromX, GroundAt(fromX, fromZ, Height), fromZ, toX, toZ, speed, ProtocolConstants.RunAction, heading)
            : ScenePackets.PlaceObject(PetObjectId, toX, GroundAt(toX, toZ, Height), toZ, orient: heading);
        Send(move, "(pet moves)");
        ToOthers(move, "(pet moves)");
    }

    /// <summary>One strike every 2 s [estimate]: hit and damage by the pet's attributes against the monster's; the monster
    /// turns on the pet when nobody holds it; battle EXP (monster EXP + 1000) / 250 - level, 0-5 [IGG 2008].</summary>
    private void PetStrikeMonster(PetRecord pet, MonsterDefinition monster, MonsterState state, long now)
    {
        _petNextStrikeAt = CombatRules.NextBlowAt(_petNextStrikeAt, now, CombatRules.MonsterBlowPace(Rule.Combat, PetRule.AttackSeconds * 1000));
        _petFoughtAt = now;
        PetStatLine stats = PetStats(pet);
        byte[] swing = ScenePackets.PlayAction(PetObjectId, Context.Data.Actions.Attack, attack: true);
        Send(swing, "(pet attacks)");
        ToOthers(swing, "(pet attacks)");
        if (state.Target == null)
        {
            Context.World.Provoke(monster, this);
            state.TargetsPet = true;
        }
        int battle = Math.Clamp((monster.KillExp + PetRule.BattleExperienceBase) / Math.Max(1, PetRule.BattleExperienceDivisor) - pet.Level, 0, PetRule.BattleExperienceMax);
        PetGainExperience(battle * PetRule.AttackSeconds);
        if (!CombatRules.Hits(Rule.Combat, stats.Hit, monster.Dodge))
        {
            Send(ChatPackets.FloatingText(monster.Id, "Miss", 0xffffff), "(pet miss)");
            return;
        }
        int dealt = CombatRules.Damage(Rule.Combat, stats.Attack, MonsterDefence(monster, state));
        if (!Wound(monster, state, dealt, 0x80ff80)) EndPetFight();
    }

    private void PetStrikePlayer(PetRecord pet, ClientSession victim, long now)
    {
        _petNextStrikeAt = CombatRules.NextBlowAt(_petNextStrikeAt, now, CombatRules.MonsterBlowPace(Rule.Combat, PetRule.AttackSeconds * 1000));
        _petFoughtAt = now;
        PetStatLine stats = PetStats(pet);
        byte[] swing = ScenePackets.PlayAction(PetObjectId, Context.Data.Actions.Attack, attack: true);
        Send(swing, "(pet attacks)");
        ToOthers(swing, "(pet attacks)");
        if (!CombatRules.Hits(Rule.Combat, stats.Hit, victim.Properties.Int("DodgeRatio"))) return;
        int dealt = victim.ReduceTaken(CombatRules.Damage(Rule.Combat, stats.Attack, victim.Properties.Int("DF")));
        if (dealt > 0) victim.TakePlayerHit(this, dealt);
    }

    /// <summary>A monster that holds the pet strikes it (World.TickMonsters through TakeMonsterHit); false when the pet is not
    /// out any more (the monster turns on the owner).</summary>
    private bool PetTakesMonsterHit(MonsterDefinition monster, MonsterState state)
    {
        PetRecord? pet = ActivePet;
        if (pet == null || AtSea)
        {
            state.TargetsPet = false;
            return false;
        }
        byte[] swing = ScenePackets.PlayAction(monster.Id, Context.Data.Actions.Attack, attack: true);
        Send(swing, "(monster swings)");
        ToOthers(swing, "(monster swings)");
        PetStatLine stats = PetStats(pet);
        if (!CombatRules.Hits(Rule.Combat, monster.Hit, stats.Dodge))
        {
            Send(ChatPackets.FloatingText(PetObjectId, "Miss", 0xffffff), "(pet dodges)");
            return true;
        }
        int taken = CombatRules.Damage(Rule.Combat, monster.Attack, stats.Defence);
        pet.Hp = Math.Max(0, pet.Hp - taken);
        Send(ChatPackets.FloatingText(PetObjectId, $"-{taken}", 0xff0000), "(pet hurt)");
        // the pet strikes back at whatever strikes it (passive strategy [IGG 2008])
        if (_petTarget == null && _petPlayerTarget == null && !PetBook.ByTamable.ContainsKey(monster.Id)) _petTarget = monster;
        if (pet.Hp <= 0)
        {
            state.TargetsPet = false;
            state.Target = null;
            PetDies(pet, $"killed by a {monster.Name}");
            return true;
        }
        UpdatePet(new PropertyBag { ["HP"] = pet.Hp, ["RatioHP"] = 100 * pet.Hp / Math.Max(1, stats.MaxHp) }, everyone: true);
        return true;
    }

    /// <summary>The owner strikes a monster: a guarding pet (Defend / Alert) joins in on that monster.</summary>
    private void PetJoinsOwner(MonsterDefinition monster)
    {
        if (ActivePet is not { } pet || AtSea || _petTarget != null || _petPlayerTarget != null) return;
        if (Character.PetDictate == PetDictateDefend || PetStateOn(pet, "1*Pet_D") || PetStateOn(pet, "1*Pet_A")) _petTarget = monster;
    }
}
