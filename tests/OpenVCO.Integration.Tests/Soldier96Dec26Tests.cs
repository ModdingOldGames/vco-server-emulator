using OpenVCO.Client;
using OpenVCO.Protocol;
using VoyageCentury.Core.Data;
using VoyageCentury.Core.Persistence;
using VoyageCentury.Core.Sessions;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Reports of Soldier96, 2026-12-26: Technique below zero, the hammer's grip, raw skill keys, crafting without the skill.</summary>
[Collection("server")]
public sealed class Soldier96Dec26Tests(ServerFixture fixture)
{
    private const string Hammer = "IDName00003406", Pistol = "IDName00003542";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private World World => fixture.Server!.Context.World;

    private static string Name(string account) => account[..1].ToUpperInvariant() + account[1..];

    private T On<T>(string account, Func<ClientSession, T> action)
    {
        lock (World.Sync) return action(World.FindPlayer(Name(account))!);
    }

    private async Task<(GameClient Client, List<string> Said)> JoinAsync(string account)
    {
        var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = account, Password = "secret" });
        var said = new List<string>();
        client.SystemMessageReceived += message => said.Add(message.Text);
        await client.JoinAsync(Name(account));
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0 && client.World.View(ViewId.BagEquip) != null, Wait), "not in the world");
        return (client, said);
    }

    private static void Hold(ClientSession s, string article)
    {
        s.Bags[ViewId.Equipped][1] = new ItemStack { Name = article, Photo = s.Context.Data.PhotoOf(article), Amount = 1 };
        s.RefreshStats();
        s.RefreshActionSet();
    }

    /// <summary>UI-11: a gun takes 17 off Technique; at Shooting 3 the sheet read 4294967282, cut to 429496.</summary>
    [Fact]
    public async Task Technique_with_a_gun_and_little_Shooting_is_nought_not_four_billion()
    {
        (GameClient client, _) = await JoinAsync("soldtech");
        using (client)
        {
            On("soldtech", s => { s.GrantSkill("SKILL_SHOT", 3); Hold(s, Pistol); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 5, Wait), "no gun in hand");
            Assert.Equal(0, On("soldtech", s => s.Properties.Int("SkillHap")));
            Assert.Equal(0, client.World.Self.Int("SkillHap"));
            Assert.True(On("soldtech", s => s.Properties.Int("HitRatio")) >= 0);
            On("soldtech", s => { s.GrantSkill("SKILL_SHOT", 30); s.RefreshStats(); return 0; });
            Assert.Equal(13, On("soldtech", s => s.Properties.Int("SkillHap"))); // 30 - 17: a real value stays
        }
    }

    /// <summary>ANIM-02: the hammer takes the two-handed tool stance of pickaxe and hoe, in the Codex too.</summary>
    [Fact]
    public async Task The_hammer_is_held_in_both_hands()
    {
        (GameClient client, _) = await JoinAsync("soldhammer");
        using (client)
        {
            On("soldhammer", s => { Hold(s, Hammer); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == ClientSession.HammerStance, Wait), "ActionSet " + client.World.Self.Int("ActionSet"));
            On("soldhammer", s => { s.Bags[ViewId.Equipped].Remove(1); s.RefreshActionSet(); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("ActionSet") == 0, Wait), "the stance stayed");
        }
    }

    /// <summary>TEXT-03: the GM commands name the skill, not its key.</summary>
    [Fact]
    public async Task Skill_commands_say_the_name_of_the_skill()
    {
        (GameClient client, List<string> said) = await JoinAsync("soldkeys");
        using (client)
        {
            client.Say("/skill sword 11");
            Assert.True(await client.PumpUntilAsync(() => said.Contains("Sword-playing is now level 11."), Wait), string.Join(" | ", said));
            client.Say("/exp sword 5");
            Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.StartsWith("+5 experience to Sword-playing (level ", StringComparison.Ordinal)), Wait), string.Join(" | ", said));
            client.Say("/stunt US_AXE1 2");
            Assert.True(await client.PumpUntilAsync(() => said.Contains("Thunder Hack is now level 2."), Wait), string.Join(" | ", said));
            Assert.DoesNotContain(said, text => text.Contains("SKILL_", StringComparison.Ordinal) || text.Contains("US_", StringComparison.Ordinal));
        }
    }

    /// <summary>AUDIO-05: kills in a row give one floating sum, and chat lines without the notice box and its sound.</summary>
    [Fact]
    public async Task Kills_in_a_row_float_one_sum_and_make_no_notice()
    {
        (GameClient client, _) = await JoinAsync("soldkills");
        using (client)
        {
            var lines = new List<(int Kind, string Text)>();
            var floats = new List<string>();
            client.SystemMessageReceived += message => lines.Add(((int)message.Kind, message.Text));
            client.MessageReceived += (_, body) =>
            {
                string text = System.Text.Encoding.Latin1.GetString(body);
                if (text.Contains("Vocation EXP", StringComparison.Ordinal)) floats.Add(text);
            };
            MonsterDefinition prey = fixture.Server!.Context.Data.Monsters.Values.First(m => m.Name == "Pheasant");
            On("soldkills", s => { s.SetVocationLevel(30); return 0; }); // far from the next level, which floats the sum at once
            long each = On("soldkills", s => { long b = s.VocationExperience; s.GainKillVocation(prey); return s.VocationExperience - b; });
            On("soldkills", s => { s.GainKillVocation(prey); s.GainKillVocation(prey); return 0; });
            Assert.True(await client.PumpUntilAsync(() => floats.Any(t => t.Contains($"+{3 * each} Vocation EXP", StringComparison.Ordinal)), Wait), string.Join(" | ", floats));
            Assert.Single(floats, t => t.Contains("Vocation EXP", StringComparison.Ordinal));
            var gains = lines.Where(l => l.Text == $"You have gained {each} Vocation experience.").ToList();
            Assert.Equal(3, gains.Count);
            Assert.All(gains, l => Assert.Equal((int)SystemMessageKind.Information, l.Kind)); // the kind without box, banner or sound
            // a reward keeps its notice
            On("soldkills", s => { s.GainVocationExperience(7); return 0; });
            Assert.True(await client.PumpUntilAsync(() => lines.Contains((3, "You have gained 7 Vocation experience.")), Wait), "the reward lost its notice");
        }
    }

    private MonsterDefinition TownGuard() => fixture.Server!.Context.Data.Monsters.Values
        .Where(m => m.TownGuard && m.Patrol == null && m.Scene == 1024001).OrderBy(m => m.Id).First();

    private async Task GoAsync(GameClient client, string account, int scene)
    {
        On(account, s => { s.Travel(scene); return 0; });
        Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && On(account, s => s.Scene == scene && s.Mover != null), Wait), "not in scene " + scene);
        await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
    }

    private static async Task PartyAsync(GameClient leader, GameClient mate, string mateName, Func<bool> formed)
    {
        leader.InviteToTeam(mateName);
        await mate.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
        mate.AnswerTeamInvite(true);
        Assert.True(await leader.PumpUntilAsync(formed, Wait), "party not formed");
    }

    /// <summary>A special skill used beside a guard, a team mate selected: it says why nothing happens and leaves the guard alone.</summary>
    [ClientInstallFact]
    public async Task A_skill_beside_a_guard_strikes_him_only_for_a_captain_he_is_after()
    {
        (GameClient client, List<string> said) = await JoinAsync("soldguard");
        (GameClient mate, _) = await JoinAsync("soldguardmate");
        using (client)
        using (mate)
        {
            await PartyAsync(client, mate, Name("soldguardmate"), () => On("soldguard", s => s.Team?.Members.Count) == 2);
            await GoAsync(client, "soldguard", 1024001);
            await GoAsync(mate, "soldguardmate", 1024001);
            MonsterDefinition guard = TownGuard();
            int Hurt(string skill) => On("soldguard", s =>
            {
                MonsterState state = World.Monster(guard, s.Copy);
                s.TeleportTo(state.X + 1f, state.Z);
                LandSkillTests.Arm(s, skill);
                s.SetSp(s.MaxSp);
                int before = state.Hp;
                s.UseUniqueSkill(0);
                return before - state.Hp;
            });
            On("soldguard", s => { s.SelectPlayer(World.FindPlayer(Name("soldguardmate"))!); return 0; });
            Assert.Equal(0, Hurt("US_SWORD1"));
            Assert.Equal(0, On("soldguard", s => s.Character.Notoriety));
            Assert.True(await client.PumpUntilAsync(() => said.Contains("You cannot attack a member of your team."), Wait), string.Join(" | ", said));
            // a force attack on the mate gives the same reason, not the advice to turn the PK switch on
            said.Clear();
            client.ForceAttack(On("soldguardmate", s => s.ObjectId));
            Assert.True(await client.PumpUntilAsync(() => said.Contains("You cannot attack a member of your team."), Wait), string.Join(" | ", said));
            Assert.DoesNotContain(said, t => t.Contains("PK switch", StringComparison.Ordinal));
            // a marked captain fights the guards with his skills as before
            On("soldguard", s => { s.Character.Notoriety = 1; return 0; });
            await Task.Delay(1500);
            Assert.True(On("soldguard", s =>
            {
                MonsterState state = World.Monster(guard, s.Copy);
                s.TeleportTo(state.X + 1f, state.Z);
                LandSkillTests.Arm(s, "US_FOUNDRY4");
                s.SetSp(s.MaxSp);
                s.UseUniqueSkill(0);
                return state.Target != null;
            }), "a marked captain's skill found no guard");
            On("soldguard", s => { s.Character.Notoriety = 0; return 0; });
        }
    }

    /// <summary>A plain click talks to a guard while the name is honest and fights him once it is pink; the force attack works on
    /// an honest name, and the selected guard enables its icon. Sword and gun.</summary>
    [ClientInstallTheory]
    [InlineData("soldsword", "IDName00000347")]
    [InlineData("soldgun", Pistol)]
    public async Task A_guard_is_attacked_by_force_and_by_a_plain_click_once_the_name_is_pink(string account, string weapon)
    {
        (GameClient client, List<string> said) = await JoinAsync(account);
        using (client)
        {
            var functions = new List<string>();
            client.ScriptReceived += m => { if (m.Command == ClientSession.CombatTargetVerb) functions.Add(m.Text); };
            await GoAsync(client, account, 1024001);
            MonsterDefinition guard = TownGuard();
            On(account, s =>
            {
                s.GrantSkill(weapon == Pistol ? "SKILL_SHOT" : "SKILL_SWORD", 60);
                Hold(s, weapon);
                MonsterState state = World.Monster(guard, s.Copy);
                s.TeleportTo(state.X + 1f, state.Z);
                return 0;
            });
            client.Interact(guard.Id);
            Assert.True(await client.PumpUntilAsync(() => client.World.Dialogue is { } d && d.ObjectId == guard.Id, Wait), "no guard line");
            Assert.Equal(0, On(account, s => s.AutoAttackTarget));
            Assert.Contains(functions, t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("6"));
            bool Strikes()
            {
                On(account, s =>
                {
                    s.SetHp(s.MaxHp);
                    // the guards hold their fire: one shot would end the fight with an arrest
                    foreach (MonsterDefinition g in CityGuards.In(s.Context.Data, s.Scene)) World.Monster(g, s.Copy).NextAttackAt = GameClock.TickCount64 + 60_000;
                    return 0;
                });
                return said.Any(t => t.Contains("your name turns pink", StringComparison.Ordinal));
            }
            client.ForceAttack(guard.Id);
            Assert.True(await client.PumpUntilAsync(Strikes, 4 * Wait), "the force attack never landed");
            int before = On(account, s => { s.StopAutoAttack(); return World.Monster(guard, s.Copy).Hp; });
            client.Interact(guard.Id);
            Assert.True(await client.PumpUntilAsync(() => { Strikes(); return On(account, s => s.AutoAttackTarget == guard.Id && World.Monster(guard, s.Copy).Hp < before); }, 4 * Wait),
                "a plain click did not fight the guard of a pink name");
            On(account, s => { s.StopAutoAttack(); s.Character.Notoriety = 0; return 0; });
        }
    }

    /// <summary>A pink name beside a guard, with one HP left: the next shot beats him down.</summary>
    private async Task FallAsync(GameClient client, string account)
    {
        await GoAsync(client, account, 1024001);
        On(account, s =>
        {
            s.Character.Notoriety = 1;
            MonsterState state = World.Monster(TownGuard(), s.Copy);
            s.TeleportTo(state.X + 2f, state.Z);
            s.SetHp(1);
            return 0;
        });
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.Int("Dead") == 1, TimeSpan.FromSeconds(40)), "no guard beat him down");
        Assert.True(On(account, s => s.Imprisoned), "beaten down, but not under arrest");
    }

    /// <summary>As against a player the attack counts, not whether it lands: a blow that misses a guard turns the name pink.</summary>
    [ClientInstallFact]
    public async Task A_blow_that_misses_a_guard_turns_the_name_pink_too()
    {
        (GameClient client, _) = await JoinAsync("soldmiss");
        using (client)
        {
            await GoAsync(client, "soldmiss", 1024001);
            MonsterDefinition guard = TownGuard();
            bool missed = false;
            for (int i = 0; i < 60 && !missed; i++)
            {
                GameClock.Advance(TimeSpan.FromSeconds(3)); // past the swing's own pause
                missed = On("soldmiss", s =>
                {
                    MonsterState state = World.Monster(guard, s.Copy);
                    s.TeleportTo(state.X + 1f, state.Z);
                    s.SetHp(s.MaxHp);
                    s.Character.Notoriety = 0;
                    int before = state.Hp;
                    s.Attack(guard);
                    Assert.Equal(PvpRules.Default.PinkNotoriety, s.Character.Notoriety);
                    return state.Hp == before;
                });
            }
            Assert.True(missed, "sixty blows and not one miss");
            On("soldmiss", s => { s.Character.Notoriety = 0; return 0; });
        }
    }

    /// <summary>Nobody lies there for ever: after ArrestWaitSeconds the guards take him to prison without the button.</summary>
    [ClientInstallFact]
    public async Task An_arrested_captain_who_does_not_press_the_button_is_taken_after_a_minute()
    {
        const string account = "soldwait";
        (GameClient client, _) = await JoinAsync(account);
        using (client)
        {
            GameClock.Advance(TimeSpan.FromMilliseconds(1)); // a wait begun on the untouched clock does not follow a later jump
            await FallAsync(client, account);
            GameClock.Advance(TimeSpan.FromSeconds(ClientSession.ArrestWaitSeconds - 15));
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(1));
            Assert.Equal(1024001, On(account, s => s.Scene));
            GameClock.Advance(TimeSpan.FromSeconds(15));
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.PrisonScene && client.World.Self.Int("Dead") == 0, Wait), "still lying there");
            // the minute on the ground is not served
            Assert.InRange(On(account, s => s.Character.PrisonSecondsLeft), 7185, 7200);
            On(account, s => { s.Release("The test lets you out."); return 0; });
        }
    }

    /// <summary>No way round prison by a team mate: the medic who revives a captain beaten by a monster can neither revive nor
    /// dress with a cabinet one the guards have beaten down.</summary>
    [ClientInstallFact]
    public async Task A_team_mate_cannot_revive_a_captain_under_arrest()
    {
        const string account = "soldfallen", medic = "soldmedic", revive = "WORK_USKILL_FH", cabinet = "DJ007091";
        (GameClient client, _) = await JoinAsync(account);
        (GameClient mate, List<string> said) = await JoinAsync(medic);
        using (client)
        using (mate)
        {
            await PartyAsync(client, mate, Name(medic), () => On(account, s => s.Team?.Members.Count) == 2);
            await GoAsync(client, account, 1024001);
            await GoAsync(mate, medic, 1024001);
            int Cabinets() => On(medic, s => s.Items.Values.Where(i => i.Name == cabinet).Sum(i => i.Amount));
            void Help(bool cabinetToo) => On(medic, s =>
            {
                ClientSession fallen = World.FindPlayer(Name(account))!;
                (float x, float z) = fallen.Mover!.Now();
                s.TeleportTo(x + 1f, z);
                s.SetSp(s.MaxSp);
                s.SelectPlayer(fallen);
                s.UseUniqueSkill(s.Character.UniqueSkills.FindIndex(e => e.Key == revive));
                if (cabinetToo) s.PartyAid(fallen.ObjectId);
                return 0;
            });
            On(medic, s =>
            {
                s.Character.WorkRoute = 5;
                s.SetVocationLevel(120);
                s.GrantSkill("SKILL_LEECHCRAFT", 100);
                if (s.Character.UniqueSkills.All(e => e.Key != revive)) s.Character.UniqueSkills.Add(new UniqueSkillEntry { Key = revive, Level = 1 });
                s.Items[1] = new ItemStack { Name = cabinet, Photo = s.Context.Data.PhotoOf(cabinet), Amount = 5 };
                s.RefreshStats();
                (float x, float z) = World.FindPlayer(Name(account))!.Mover!.Now();
                s.TeleportTo(x + 1f, z);
                return 0;
            });
            // beaten by a monster: the medic gets him up, so his skill works
            On(account, s => { s.TakeBossDamage(new MonsterDefinition { Scene = s.Scene, Name = "Training boss" }, s.MaxHp * 10); return 0; });
            Assert.Equal(0, On(account, s => s.Hp));
            Help(cabinetToo: false);
            Assert.True(On(account, s => s.Hp) > 0, "the medic cannot revive at all: " + string.Join(" | ", said));
            GameClock.Advance(TimeSpan.FromMinutes(20)); // the skill's pause of 15 minutes
            // beaten by a guard: refused, no cabinet is spent, he lies there until he goes to prison
            await FallAsync(client, account);
            said.Clear();
            int before = Cabinets();
            Assert.True(before > 0, "no cabinet to try");
            Help(cabinetToo: true);
            Assert.True(await mate.PumpUntilAsync(() => said.Contains("Select a fallen teammate.") && said.Any(t => t.StartsWith("Aid requires", StringComparison.Ordinal)), Wait), string.Join(" | ", said));
            Assert.Equal(before, Cabinets());
            Assert.True(On(account, s => s.Hp == 0 && s.Imprisoned), "revived out of the arrest");
            client.Command("GoHome Dead");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.PrisonScene, Wait), "not led to prison");
            On(account, s => { s.Release("The test lets you out."); return 0; });
        }
    }

    /// <summary>Beaten down by a guard he lies there under arrest: he sees reason and term, is not moved before the button, can't
    /// get round it by logging out, and loses no reputation.</summary>
    [ClientInstallFact]
    public async Task A_captain_beaten_by_a_guard_lies_there_until_the_button_and_has_no_way_round()
    {
        int prison = PvpRules.Default.PrisonScene;
        const string account = "soldarrest";
        (GameClient client, _) = await JoinAsync(account);
        using (client)
        {
            var boxes = new List<string>();
            client.ScriptReceived += m => { if (m.Command == "Arrested") boxes.Add(m.Text); };
            On(account, s => { s.SetReputation(1000); return 0; });
            await FallAsync(client, account);
            Assert.True(await client.PumpUntilAsync(() => boxes.Count > 0, Wait), "no arrest window");
            Assert.Contains("You have been arrested. The guards overpower you for the attack that turned your name pink", boxes[0]);
            Assert.Contains("120 minutes", boxes[0]);
            await client.PumpUntilAsync(() => false, TimeSpan.FromSeconds(4));
            Assert.Equal(1024001, On(account, s => s.Scene));
            Assert.True(On(account, s => s.Imprisoned && s.Hp == 0 && s.Character.PrisonSecondsLeft == 7200), "not under arrest");
            client.Command("GoHome Dead");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == prison && client.World.Self.Int("Dead") == 0, Wait), "not led to prison");
            Assert.Equal(1000, On(account, s => s.Character.Reputation));
            Assert.Equal(0, client.World.Self.Int("Notoriety"));
            // the second time he logs out while he lies there
            On(account, s => { s.Release("The test lets you out."); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.ReleaseScene, Wait), "not let out");
            await FallAsync(client, account);
            client.Disconnect();
        }
        for (int i = 0; i < 100 && Gone(); i++) await Task.Delay(100);
        bool Gone() { lock (World.Sync) return World.FindPlayer(Name(account)) != null; }
        (GameClient again, _) = await JoinAsync(account);
        using (again)
        {
            Assert.True(await again.PumpUntilAsync(() => again.World.SceneId == prison, Wait), "the logout got him round the prison");
            On(account, s => { s.Release("The test lets you out."); return 0; });
        }
    }

    /// <summary>A pet left out through a long term starved and ran away for good: the arrest calls it back, it can't be called in
    /// prison, comes again after the release, and one still out at a prisoner's login is called back too.</summary>
    [ClientInstallFact]
    public async Task The_pet_goes_back_to_its_whistle_at_the_arrest_and_comes_again_after_the_release()
    {
        int prison = PvpRules.Default.PrisonScene;
        const string account = "soldpet", back = "goes back to its whistle", refused = "No pet can be called out in prison.";
        (GameClient client, List<string> said) = await JoinAsync(account);
        PetRecord pet;
        using (client)
        {
            await GoAsync(client, account, 1024001);
            pet = On(account, s =>
            {
                PetRecord fox = s.GivePet("IDName_Pet0030")!;
                Assert.True(s.SummonPet(fox));
                return fox;
            });
            await FallAsync(client, account);
            Assert.Null(On(account, s => s.ActivePet));
            Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.Contains(back, StringComparison.Ordinal)), Wait), "not a word about the pet");
            client.Command("GoHome Dead");
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == prison, Wait), "not led to prison");
            Assert.False(On(account, s => s.SummonPet(pet)));
            Assert.True(await client.PumpUntilAsync(() => said.Contains(refused), Wait), "no reason given");
            // the term passes him by, not the pet
            (int fealty, int gorge) = (pet.Fealty, pet.Gorge);
            On(account, s => { s.PetMinutes(600); return 0; });
            Assert.Equal((fealty, gorge), (pet.Fealty, pet.Gorge));
            On(account, s => { s.Release("The test lets you out."); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.ReleaseScene, Wait), "not let out");
            Assert.True(On(account, s => s.SummonPet(pet)), "the whistle calls no pet after the release");
            // a prisoner from before this rule: in prison, the pet still out, logged off
            On(account, s => { s.Character.PrisonSecondsLeft = 7200; s.ForceLand = true; s.Travel(prison); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == prison, Wait), "not in prison");
            On(account, s => { pet.Out = true; s.Character.PetOut = pet.Id; s.Save(); return 0; });
            client.Disconnect();
        }
        for (int i = 0; i < 100 && Gone(); i++) await Task.Delay(100);
        bool Gone() { lock (World.Sync) return World.FindPlayer(Name(account)) != null; }
        (GameClient again, List<string> heard) = await JoinAsync(account);
        using (again)
        {
            Assert.True(await again.PumpUntilAsync(() => heard.Any(t => t.Contains(back, StringComparison.Ordinal)), Wait), "the pet stayed out at the login");
            Assert.Null(On(account, s => s.ActivePet));
            On(account, s => { s.Release("The test lets you out."); return 0; });
        }
    }

    /// <summary>The captain goes to prison alone: his bot waits outside and is back beside him when he is let out; a bot that
    /// stands in the prison without a term is let out.</summary>
    [ClientInstallFact]
    public async Task A_party_bot_waits_outside_the_prison_and_comes_back_at_the_release()
    {
        int prison = PvpRules.Default.PrisonScene;
        (GameClient client, List<string> said) = await JoinAsync("soldjail");
        (GameClient bot, _) = await JoinAsync("soldjailbot");
        using (client)
        using (bot)
        {
            await PartyAsync(client, bot, Name("soldjailbot"), () => On("soldjail", s => s.Team?.Members.Count) == 2);
            await GoAsync(client, "soldjail", 1024999);
            await GoAsync(bot, "soldjailbot", 1024999);
            On("soldjailbot", s =>
            {
                s.IsBot = true;
                (float x, float z) = World.FindPlayer(Name("soldjail"))!.Mover!.Now();
                s.TeleportTo(x + 2f, z);
                return 0;
            });
            On("soldjail", s => { s.Character.Notoriety = 1; s.Arrest("The guards overpower you for the attack that turned your name pink"); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == prison, Wait), "not in prison");
            Assert.True(await client.PumpUntilAsync(() => said.Contains("You are in prison, minutes left online: 120."), Wait), string.Join(" | ", said));
            Assert.Contains(said, t => t.Contains("turned your name pink and throw you into prison for 120 minutes", StringComparison.Ordinal));
            Assert.Equal(1024999, On("soldjailbot", s => s.Scene));
            Assert.Equal(2, On("soldjail", s => s.Team?.Members.Count));
            On("soldjail", s => { s.Release("The test lets you out."); return 0; });
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == PvpRules.Default.ReleaseScene, Wait), "not let out");
            Assert.Equal(PvpRules.Default.ReleaseScene, On("soldjailbot", s => s.Scene));
            // one that got in under the old rule
            On("soldjailbot", s => { s.Travel(prison); return 0; });
            Assert.True(await bot.PumpUntilAsync(() => On("soldjailbot", s => s.Scene) == PvpRules.Default.ReleaseScene, Wait), "the bot is stuck in prison");
        }
    }

    /// <summary>The cells an article is lit for are the ones MoveGear puts it in.</summary>
    [ClientInstallFact]
    public async Task Fit_cells_name_the_cell_the_article_really_goes_to()
    {
        (GameClient client, _) = await JoinAsync("soldcells");
        using (client)
        {
            On("soldcells", s =>
            {
                int seen = 0;
                foreach (string name in s.Context.Data.Items.Goods.Keys.Where(ClientSession.Wearable))
                {
                    string fits = ClientSession.FitCells(name);
                    if (ClientSession.IsShipArm(name) || ClientSession.FishingNet(name) || fits.StartsWith('S')) continue;
                    Assert.True(fits.StartsWith('E'), name + " has no cell");
                    int first = int.Parse(fits[1..].Split(',', ':')[0]);
                    Dictionary<int, ItemStack> worn = s.Bags[ViewId.Equipped], bag = s.Bags[ViewId.BagEquip];
                    worn.Clear();
                    bag.Clear();
                    bag[1] = new ItemStack { Name = name, Amount = 1 };
                    s.MoveGear(ViewId.BagEquip, 1);
                    if (worn.Count == 0) continue; // a requirement this character does not meet
                    Assert.True(worn.ContainsKey(first), $"{name}: {fits}, worn in {string.Join(',', worn.Keys)}");
                    seen++;
                }
                Assert.True(seen > 20, seen + " articles worn");
                return 0;
            });
            Assert.Equal("S" + ClientSession.MineSlot, ClientSession.FitCells("IDName00004807"));
            Assert.Equal("S4,5", ClientSession.FitCells("IDName00000579"));
        }
    }

    /// <summary>A booth's tip says the weight the buyer will carry, 0.5 for Wool, not the bale's 30.</summary>
    [ClientInstallFact]
    public async Task A_booth_shows_the_weight_of_single_goods()
    {
        (GameClient client, _) = await JoinAsync("soldbooth");
        using (client)
        {
            On("soldbooth", s =>
            {
                s.Items[1] = new ItemStack { Name = FoundGoods.Wool, Amount = 4, Found = true };
                s.StallSell(ViewId.BagItems, 1, 4, 120);
                return 0;
            });
            Assert.True(await client.PumpUntilAsync(() => client.World.View(ClientSession.StallView)?.Items.Count > 0, Wait), "no booth entry");
            Assert.Equal(0.5f, Convert.ToSingle(client.World.View(ClientSession.StallView)!.Items.Values.First()["Weight"]));
        }
    }

    /// <summary>SKILL-09: nothing is composed in a craft not learned, not even the 47 recipes of level 1.</summary>
    [ClientInstallFact]
    public async Task No_recipe_can_be_composed_without_its_skill()
    {
        (GameClient client, List<string> said) = await JoinAsync("soldcraft");
        using (client)
        {
            List<RecipeDefinition> recipes = RecipeBook.For(fixture.Server!.Settings).ByName.Values.Where(r => r.SkillLevel <= 1).ToList();
            Assert.True(recipes.Count >= 40, recipes.Count + " recipes");
            Assert.All(recipes, r => Assert.True(r.Category.Length > 0 && r.SkillLevel >= 1, r.Name + " needs no skill"));
            foreach (RecipeDefinition recipe in recipes)
            {
                said.Clear();
                On("soldcraft", s =>
                {
                    Assert.Equal(0, s.SkillLevel(recipe.Category));
                    if (recipe.Drawing.Length > 0) s.Character.Drawings.Add(recipe.Drawing);
                    for (int i = 0; i < recipe.Ingredients.Count; i++)
                        s.Items[i + 1] = new ItemStack { Name = recipe.Ingredients[i].Name, Amount = recipe.Ingredients[i].Amount };
                    s.Craft(recipe.Name);
                    return 0;
                });
                Assert.True(await client.PumpUntilAsync(() => said.Any(t => t.StartsWith("Composition requires Skill Level 1.", StringComparison.Ordinal)), Wait), recipe.Name + ": " + string.Join(" | ", said));
                On("soldcraft", s =>
                {
                    for (int i = 0; i < recipe.Ingredients.Count; i++) Assert.Equal(recipe.Ingredients[i].Amount, s.Items[i + 1].Amount);
                    s.Items.Clear();
                    return 0;
                });
            }
        }
    }
}
