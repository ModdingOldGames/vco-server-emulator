using OpenVCO.Formats.Animation;
using System.Globalization;
using System.Numerics;
using OpenVCO.Client;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Models;
using OpenVCO.Formats;
using OpenVCO.Protocol;
using VoyageCentury.Core.Population;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Beggars, monks and worshippers (docs/city-life.md): the right people for each city's faith and time, complete looks and words
/// in every language, and what our client is told. Where they sit is checked in TownSeatPlacementTests.</summary>
[Collection("server")]
public sealed partial class TownDevoutTests(ServerFixture fixture)
{
    private static readonly string Root = TestEnvironment.RepositoryRoot;
    private static readonly TownDevout.Book Book = TownDevout.Load(Path.Combine(Root, "data", "game", "devout.json"));
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>City groups (scene / 1000) by what people believe there in the game's time.</summary>
    private static readonly int[] Protestant = [1001, 1003, 1004, 1007, 1008, 1035, 1041],
        Catholic = [1010, 1011, 1012, 1016, 1018, 1022, 1036, 1037, 1040, 1042],
        Muslim = [1026, 1030, 1032, 1033, 1034, 1045, 1047],
        Buddhist = [1049, 1050, 1051, 1052, 1053, 1055, 1056, 1057, 1058, 1059];

    private static IEnumerable<(int City, TownDevout.Look Look, string Name)> Cast()
        => Book.Scenes.SelectMany(s => s.Value.People.Select(p => p.Look).Concat(s.Value.Walkers).Select(l => (int.Parse(s.Key, CultureInfo.InvariantCulture) / 1000, Book.Looks[l], l)));

    [Fact]
    public void Monks_fit_the_faith_of_their_city()
    {
        var allowed = new Dictionary<string, int[]>
        {
            ["friar"] = Catholic, ["orthodox"] = [1024], ["dervish"] = Muslim, ["sufi"] = Muslim, ["sadhu"] = [1048], ["sit-sadhu"] = [1048], ["theravada"] = [1049], ["sit-theravada"] = [1049],
            ["chinese"] = [1050, 1051, 1053, 1058], ["chinese-grey"] = [1052, 1057, 1058], ["korean"] = [1059], ["japanese"] = [1055, 1056],
            ["sit-chinese"] = [1050, 1052, 1053, 1058], ["sit-chinese-b"] = [1051, 1057, 1058], ["sit-japanese"] = [1055, 1056], ["sit-japanese-b"] = [1055, 1056],
        };
        foreach ((int city, TownDevout.Look look, string name) in Cast().Where(c => c.Look.Kind is "monk" or "sitter"))
        {
            Assert.True(allowed.TryGetValue(name, out int[]? cities) && cities.Contains(city), $"{name} in {city}");
            Assert.False(Protestant.Contains(city), $"{name} in Protestant {city}");
            if (look.Speech == "sit-buddhist") Assert.Contains(city, Buddhist);
        }
        // monks were kept out of the Korean capital in those centuries
        Assert.DoesNotContain(Cast(), c => c.City == 1054 && (c.Look.Kind is "monk" or "sitter"));
    }

    [Fact]
    public void Few_of_them_and_no_twins_side_by_side()
    {
        foreach (var (scene, town) in Book.Scenes)
        {
            int count(string kind) => town.People.Count(p => Book.Looks[p.Look].Kind == kind);
            Assert.True(count("beggar") <= 3, scene + ": beggars");
            Assert.True(count("sitter") <= 2, scene + ": sitters");
            Assert.True(town.Walkers.Count <= 2, scene + ": walking monks");
            bool inside = int.Parse(scene, CultureInfo.InvariantCulture) % 1000 > 3;
            Assert.True(town.People.Count <= (inside ? 6 : 5), scene + ": people on the ground");
            Assert.Equal(town.People.Count, town.People.Select(p => p.Look).Distinct().Count());
            if (inside) Assert.All(town.People, p => Assert.Equal("worshipper", Book.Looks[p.Look].Kind));
        }
    }

    [Fact]
    public void Looks_are_complete_and_long_robes_never_sit_cross_legged()
    {
        int[] bareLegged = [3203002, 3205009];
        foreach (var (name, look) in Book.Looks)
        {
            Assert.InRange(look.Size, .85f, 1.15f);
            Assert.InRange(look.Lift, 0f, .3f);
            Assert.Contains(look.Dye, new[] { "", "black", "grey", "green", "brown" });
            Assert.All(look.Props, p => Assert.Contains(AlmsProps.Which(p, 0), AlmsProps.Names));
            Assert.True(Book.Speech.TryGetValue(look.Speech, out TownDevout.Words? words) && words.Lines.Count >= 3, name + ": lines");
            Assert.Equal(look.Kind == "beggar", words!.Pleas.Count > 0);
            if (look.Kind == "monk") { Assert.Equal("", look.Legs); continue; }
            Assert.True(Enum.TryParse(look.Legs, out FloorPoses.Legs legs) & Enum.TryParse(look.Hands, out FloorPoses.Hands _), name + ": pose");
            if (legs == FloorPoses.Legs.Crossed && look.Kind != "smoker") Assert.Contains(look.Model, bareLegged);
            if (look.Kind is "beggar" or "sitter") Assert.Contains(look.Props, AlmsProps.Before);
        }
        // friars and Orthodox monks do not sit in the road to meditate
        Assert.DoesNotContain(Book.Looks.Values, l => l.Kind == "sitter" && (l.Model is 3201110 or 3300046));
    }

    [Fact]
    public void Things_stand_on_the_ground_and_are_whole_and_light()
    {
        foreach (string name in AlmsProps.Names)
        {
            var parts = AlmsProps.Make(name);
            Assert.NotNull(parts);
            float low = parts!.Min(p => p.P.Min(v => v.Y)), high = parts.Max(p => p.P.Max(v => v.Y));
            if (AlmsProps.Before(name) || AlmsProps.Under(name)) { Assert.InRange(low, -.005f, .01f); Assert.InRange(high, .002f, .3f); }
            foreach (var part in parts)
            {
                Assert.Equal(part.P.Count, part.UV.Count);
                Assert.Equal(0, part.T.Count % 3);
                Assert.All(part.T, i => Assert.InRange(i, 0, part.P.Count - 1));
            }
            Assert.True(parts.Sum(p => p.T.Count) / 3 < 1600, name + ": too many triangles");
        }
        Assert.Null(AlmsProps.Make("no such thing"));
    }

    [Fact]
    public void Rugs_and_mats_have_pictures_and_neighbours_never_the_same_rug()
    {
        var seen = new HashSet<string>();
        foreach (string name in WovenArt.Names)
        {
            Assert.True(WovenArt.Size(name, out int width, out int height));
            byte[] picture = WovenArt.Draw(name)!;
            Assert.Equal(width * height * 4, picture.Length);
            Assert.True(seen.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(picture))), name + " looks like another one");
            Assert.Equal(picture, WovenArt.Draw(name));
            double mean = 0;
            for (int i = 0; i < picture.Length; i++) { if (i % 4 == 3) Assert.Equal(255, picture[i]); else mean += picture[i]; }
            Assert.InRange(mean / (width * height * 3), name == "coal" ? 25 : 45, 150); // no brighter than the floors round it
        }
        Assert.False(WovenArt.Size("Handle", out _, out _));
        Assert.Null(WovenArt.Draw("Handle"));
        // every surface that is woven belongs to a thing, and the other way round
        Assert.Equal(WovenArt.Names.Order(), AlmsProps.Names.Concat(SmokeProps.Names).SelectMany(n => AlmsProps.Make(n)!).Select(p => p.Tile).Where(t => WovenArt.Size(t, out _, out _)).Distinct().Order());

        int mosques = 0;
        foreach (var town in Book.Scenes.Values)
        {
            var rugs = town.People.Where(p => Book.Looks[p.Look].Props.Contains("rug")).Select((_, n) => AlmsProps.Which("rug", n)).ToList();
            if (rugs.Count > 0) mosques++;
            Assert.Equal(rugs.Count, rugs.Distinct().Count());
        }
        Assert.True(mosques >= 2);
    }

    /// <summary>Whoever carries a staff has his fist round it at every moment of a step, with the arm bent and the foot of the staff at rest
    /// on the ground while he passes it; a bowl is held in both hands.</summary>
    [Client070InstallFact]
    public void A_staff_goes_through_the_fist_and_does_not_slide()
    {
        var files = new ResourceLocator(fixture.Server!.Settings.ResourcePath!);
        int staffs = 0;
        foreach (var look in Book.Looks.Values.Where(l => l.Kind == "monk" && (l.Props.Contains("staff") || l.Props.Contains("bowl-carried"))))
        {
            ActorRecipe figure = new ActorResolver(files).Resolve(look.Model, new Dictionary<string, int>())!;
            var skeleton = new Skeleton(AnFile.Load(figure.AnPath!), figure.BonPath != null ? BonFile.Load(figure.BonPath) : null);
            var clip = AniFile.Load(figure.AniPath!).Find("walking0")!;
            var steps = new StaffStep();
            Vector3 root = default, before = default;
            bool wasDown = false;
            int down = 0, all = 0;
            for (int i = 0; i < 64 * 3; i++)
            {
                float phase = i % 64 / 64f;
                root += new Vector3(0f, 0f, 1.586f / 64f);
                var rig = new Rig(skeleton, skeleton.Evaluate(clip.StartFrame + (clip.EndFrame - clip.StartFrame) * phase));
                if (!look.Props.Contains("staff"))
                {
                    Vector3 bowl = HandHolds.Bowl(rig, .11f, 0f);
                    foreach (int hand in new[] { FloorPoses.RightArm + 3, FloorPoses.LeftArm + 3 })
                        Assert.InRange(Vector3.Distance(rig.At(hand), bowl), .04f, .17f);
                    continue;
                }
                staffs++;
                var (grip, length) = HandHolds.Fit(rig);
                float shoulder = rig.At(FloorPoses.RightArm).Y;
                Assert.InRange(length, shoulder, rig.At(FloorPoses.Head).Y + .2f);
                var aside = new Vector3(HandHolds.Side(rig) * HandHolds.Aside(rig), 0f, 0f);
                Vector3 tip = steps.Step(root, Vector3.UnitZ, aside, 0f, phase, true, 1f / 40f);
                Vector3 fist = HandHolds.Staff(rig, tip - root, grip, HandHolds.FistOf(look.Model));
                Assert.InRange(Vector3.Distance(fist, tip - root), grip - .02f, grip + .02f); // the hand never slides on the staff
                Assert.InRange(fist.Y, shoulder * .62f, shoulder * .84f);
                float arm = Vector3.Distance(rig.At(FloorPoses.RightArm), rig.At(FloorPoses.RightArm + 1)) + Vector3.Distance(rig.At(FloorPoses.RightArm + 1), rig.At(FloorPoses.RightArm + 2));
                Assert.True(Vector3.Distance(rig.At(FloorPoses.RightArm), rig.At(FloorPoses.RightArm + 2)) < arm * .985f, look.Model + ": the arm is stretched");
                Assert.InRange(tip.Y, 0f, StaffStep.Lift + .001f);
                if (steps.Down && wasDown) Assert.Equal(before, tip);
                before = tip; wasDown = steps.Down;
                if (i >= 64) { all++; if (steps.Down) down++; }
            }
            if (all > 0) Assert.InRange(down / (float)all, .35f, .5f);
        }
        Assert.True(staffs > 0);
    }

    /// <summary>A figure's bones, turned like the client turns them.</summary>
    private sealed class Rig : IPoseRig
    {
        private readonly Skeleton _skeleton;
        private readonly Matrix4x4[] _bones;
        private readonly Vector3[] _palms = new Vector3[2];

        public Rig(Skeleton skeleton, Matrix4x4[] bones)
        {
            (_skeleton, _bones) = (skeleton, (Matrix4x4[])bones.Clone());
            for (int i = 0; i < 2; i++)
            {
                Matrix4x4 hand = _bones[Hand(i)];
                Matrix4x4.Invert(hand, out Matrix4x4 back);
                _palms[i] = Vector3.TransformNormal(new Vector3(hand.Translation.X >= 0f ? -1f : 1f, 0f, 0f), back);
            }
        }

        private static int Hand(int i) => (i == 0 ? FloorPoses.RightArm : FloorPoses.LeftArm) + 2;
        public Vector3 At(int bone) => _bones[bone].Translation;
        public Vector3 Palm(int hand) => Vector3.Normalize(Vector3.TransformNormal(_palms[hand], _bones[Hand(hand)]));
        public Vector3 With(int bone, Vector3 atRest) => Vector3.Transform(atRest + _skeleton.BindWorld[bone].Translation, _skeleton.InverseBind[bone] * _bones[bone]);
        public void Shift(Vector3 by) { for (int i = 0; i < _bones.Length; i++) _bones[i].Translation += by; }

        public void Aim(int bone, Vector3 from, Vector3 to)
        {
            (from, to) = (Vector3.Normalize(from), Vector3.Normalize(to));
            var turn = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(new Quaternion(Vector3.Cross(from, to), 1f + Vector3.Dot(from, to))));
            Vector3 at = At(bone);
            for (int i = 0; i < _bones.Length; i++)
            {
                int k = i;
                while (k >= 0 && k != bone) k = _skeleton.Parents[k];
                if (k == bone) _bones[i] *= Matrix4x4.CreateTranslation(-at) * turn * Matrix4x4.CreateTranslation(at);
            }
        }
    }

    /// <summary>Some 0.70 figures hold a sword or a stick that is part of their body: a separate piece on the bones of one hand that
    /// reaches out of it. Nobody who prays, begs or begs with a bowl may have one.</summary>
    [Client070InstallFact]
    public void Hands_are_empty()
    {
        var files = new ResourceLocator(fixture.Server!.Settings.ResourcePath!);
        Assert.NotEmpty(InHands(files, 3205022)); // the swordsman: the check sees what it should
        foreach (int model in Book.Looks.Values.Select(l => l.Model).Distinct())
            Assert.True(InHands(files, model).Count == 0, model + ": " + string.Join(", ", InHands(files, model)));
    }

    private static List<string> InHands(ResourceLocator files, int model)
    {
        var found = new List<string>();
        ActorRecipe figure = new ActorResolver(files).Resolve(model, new Dictionary<string, int>())!;
        foreach (ActorPart part in figure.Parts.Where(p => p.Visible))
        {
            GmModel mesh = GmModel.Load(part.ModelPath);
            foreach (GmObject piece in mesh.Objects.Where(o => mesh.IsSkinned && o.IsVisible && o.TriangleCount > 0))
            {
                GmVertexBuffer v = mesh.Buffers[piece.BufferIndex];
                // corners at one place belong together; then whatever shares a triangle
                var group = new Dictionary<Vector3, Vector3>();
                Vector3 key(int i) => new(MathF.Round(v.Positions[i].X, 3), MathF.Round(v.Positions[i].Y, 3), MathF.Round(v.Positions[i].Z, 3));
                Vector3 top(Vector3 k) { while (group.TryGetValue(k, out Vector3 up) && up != k) k = up; return k; }
                var corners = new HashSet<int>();
                foreach ((int a, int b, int c) in mesh.ObjectTriangles(piece))
                {
                    foreach (int i in new[] { a, b, c }) { corners.Add(i); group.TryAdd(key(i), key(i)); }
                    group[top(key(a))] = top(key(b));
                    group[top(key(b))] = top(key(c));
                }
                foreach (var loose in corners.GroupBy(i => top(key(i))))
                    foreach (int hand in new[] { FloorPoses.RightArm + 2, FloorPoses.LeftArm + 2 })
                    {
                        bool onHand(int i)
                        {
                            float w = Math.Clamp(v.BlendWeights[i], 0, 1), sum = 0;
                            if (v.BoneIndices[i * 4] is var one && (one == hand || one == hand + 1)) sum += w;
                            if (v.BoneIndices[i * 4 + 1] is var two && (two == hand || two == hand + 1)) sum += 1 - w;
                            return sum > .8f;
                        }
                        if (!loose.All(onHand)) continue;
                        Vector3 low = loose.Select(i => v.Positions[i]).Aggregate(Vector3.Min), high = loose.Select(i => v.Positions[i]).Aggregate(Vector3.Max);
                        if (Vector3.Distance(low, high) > .3f) found.Add($"{Vector3.Distance(low, high):F2} m on bone {hand}");
                    }
            }
        }
        return found;
    }

    [Fact]
    public void Every_line_is_translated()
    {
        foreach (string language in new[] { "en", "de", "tr", "es", "fr", "zh" })
        {
            var table = FlatJson.Parse(File.ReadAllText(Path.Combine(Root, "data", "i18n", language, "chatter.json")));
            foreach (string line in Book.Speech.Values.SelectMany(w => w.Pleas.Concat(w.Lines)))
            {
                Assert.True(table.TryGetValue(line, out string? text) && text.Length > 0, language + ": " + line);
                Assert.InRange(line.Length, 4, 120);
            }
        }
    }

    [ClientInstallFact]
    public async Task The_client_is_told_who_is_there()
    {
        using var client = new GameClient(new GameClientOptions { Host = "127.0.0.1", ListPort = fixture.Server!.ListPort, Account = "itdevout", Password = "secret" });
        string? reply = null;
        client.ScriptReceived += m => { if (m.Command == "TownDevout") reply = m.Text; };
        await client.JoinAsync("Itdevout");
        Assert.True(await client.PumpUntilAsync(() => client.World.Self.MoveCount > 0, Wait));
        foreach (int scene in new[] { 1048002, 1026006, 1507001, 1026002 })
        {
            client.Say("/go " + scene);
            Assert.True(await client.PumpUntilAsync(() => client.World.SceneId == scene && client.World.Self.MoveCount > 0, Wait), "did not reach " + scene);
            reply = null;
            client.Command("TownLife Devout");
            Assert.True(await client.PumpUntilAsync(() => reply != null, Wait), "no reply");
            string[] w = reply!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            TownDevout.Town? town = Book.In(scene);
            int people = town == null ? 0 : town.People.Count + town.Walkers.Count + town.Carpets.Count * (1 + CoffeeRound.Seats.Count);
            Assert.Equal(scene.ToString(CultureInfo.InvariantCulture), w[1]);
            Assert.Equal(people, int.Parse(w[2], CultureInfo.InvariantCulture));
            int at = 3 + 13 * people, lines = int.Parse(w[at], CultureInfo.InvariantCulture);
            Assert.Equal(at + 1 + 3 * lines, w.Length);
            Assert.Equal(people > 0, lines > 0);
            for (int i = 0; i < lines; i++) Assert.Contains(ScriptText.Untoken(w[at + 3 + 3 * i]), Book.Speech[w[at + 1 + 3 * i]].Pleas.Concat(Book.Speech[w[at + 1 + 3 * i]].Lines));
        }
    }
}
