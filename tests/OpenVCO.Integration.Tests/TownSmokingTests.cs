using System.Globalization;
using System.Numerics;
using OpenVCO.Formats;
using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.I18n;
using OpenVCO.Formats.Models;
using VoyageCentury.Core.Population;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Tobacco pipes and water pipes (docs/city-life.md "Pipes and water pipes"): the pipe is in the fist and its tip at the lips of
/// every man who may smoke, the hose has no gap and goes through nobody, and who smokes what and where. The places of the carpets are
/// checked in TownSeatPlacementTests.</summary>
public sealed partial class TownDevoutTests
{
    private static readonly string[] Levant = ["ottoman", "maghreb", "arabia"];

    private readonly Dictionary<int, (Skeleton Skeleton, Matrix4x4[] Bones)> _standing = [];

    private Rig Standing(ResourceLocator files, int model)
    {
        if (!_standing.TryGetValue(model, out var known))
        {
            ActorRecipe figure = new ActorResolver(files).Resolve(model, new Dictionary<string, int>())!;
            var skeleton = new Skeleton(AnFile.Load(figure.AnPath!), figure.BonPath != null ? BonFile.Load(figure.BonPath) : null);
            _standing[model] = known = (skeleton, skeleton.Evaluate(AniFile.Load(figure.AniPath!).Find("standing0")!.StartFrame));
        }
        return new Rig(known.Skeleton, known.Bones);
    }

    [Client070InstallFact]
    public void The_pipe_is_in_the_fist_and_its_tip_at_the_lips()
    {
        var files = new ResourceLocator(fixture.Server!.Settings.ResourcePath!);
        string[] pipes = ["pipe-bent", "pipe-straight", "pipe-chibouk", "pipe-kiseru", "pipe-carved"];
        Assert.True(Faces.Smokers.Count() > 50);
        foreach (int model in Faces.Smokers)
        {
            Assert.True(InHands(files, model).Count == 0, model + " has something in his hand already");
            Assert.True(Faces.Mouth(model, out Vector3 mouth));
            foreach (string name in pipes)
                foreach (float t in new[] { 0f, Smoking.Raise * .5f, Smoking.Raise + 1f, Smoking.Raise + Smoking.Pull + .7f })
                {
                    Rig rig = Standing(files, model);
                    SmokeProps.Pipe pipe = SmokeProps.Of(name);
                    Smoking.Moment m = Smoking.At(t);
                    Smoking.Placed at = Smoking.Hold(rig, pipe, mouth, m, t, HandHolds.FistOf(model));
                    string who = FormattableString.Invariant($"{model} {name} at {t:0.0}");
                    if (m.Lift >= 1f) Assert.True(Vector3.Distance(at.At, rig.With(FloorPoses.Head, mouth)) < .022f, who + ": the tip is not at the lips");
                    // the stem goes through the closed hand: a palm's width from the wrist
                    Assert.True(Vector3.Distance(at.Point(pipe.Grip), rig.At(FloorPoses.RightArm + 3)) < .10f, who + ": not in the fist");
                }
        }
    }

    [Client070InstallFact]
    public void The_hose_has_no_gap_and_goes_through_nobody()
    {
        var files = new ResourceLocator(fixture.Server!.Settings.ResourcePath!);
        SmokeProps.Pipe end = SmokeProps.Of("hose-end");
        foreach (var look in Book.Looks.Values.Where(l => l.Kind == "smoker"))
            for (int seat = 0; seat < CoffeeRound.Seats.Count; seat++)
            {
                if (!CoffeeRound.Smokes(seat)) continue;
                Assert.True(Faces.Mouth(look.Model, out Vector3 mouth));
                var (chair, yaw) = CoffeeRound.Seats[seat];
                Matrix4x4 place = Matrix4x4.CreateScale(-1, 1, 1) * Matrix4x4.CreateRotationY(yaw * MathF.PI / 180) * Matrix4x4.CreateTranslation(chair);
                var hose = new Hose();
                float lift = look.Lift + AlmsProps.MatHeight, sunk = 0f;
                for (float t = 0; t < CoffeeRound.Round; t += 1 / 15f)
                {
                    Rig rig = Standing(files, look.Model);
                    FloorPoses.Apply(rig, new FloorPoses.Pose { Legs = Enum.Parse<FloorPoses.Legs>(look.Legs), Hands = FloorPoses.Hands.Thighs, Down = 1, Time = t, Lift = lift });
                    Smoking.Placed at = Smoking.Hold(rig, end, mouth, CoffeeRound.Do(seat, t), t, HandHolds.FistOf(look.Model));
                    var limbs = new List<Hose.Limb> { CoffeeRound.Belly };
                    CoffeeRound.Limbs(rig, lift, limbs, v => Vector3.Transform(v, place));
                    var (port, leaves) = SmokeProps.Port(CoffeeRound.PortYaw(seat));
                    Vector3 hand = Vector3.Transform(at.Point(end.Ember), place);
                    hose.Move(CoffeeRound.Pipe + port, leaves, hand, Vector3.Normalize(Vector3.TransformNormal(-at.Away, place)), AlmsProps.MatHeight * .8f, limbs, 1 / 15f);
                    Assert.True(Vector3.Distance(hose.P[0], CoffeeRound.Pipe + port) < .001f && Vector3.Distance(hose.P[^1], hand) < .001f, look.Model + ": gap");
                    float length = 0;
                    for (int i = 1; i < Hose.Points; i++) length += Vector3.Distance(hose.P[i - 1], hose.P[i]);
                    Assert.InRange(length, Hose.Length * .97f, Hose.Length * 1.06f);
                    if (t < 1) continue;
                    foreach (Vector3 p in hose.P[2..^2])
                        foreach (Hose.Limb l in limbs)
                        {
                            Vector3 ab = l.B - l.A;
                            float k = Math.Clamp(Vector3.Dot(p - l.A, ab) / Math.Max(1e-6f, ab.LengthSquared()), 0, 1);
                            sunk = MathF.Max(sunk, l.R - Vector3.Distance(p, l.A + ab * k));
                        }
                }
                Assert.True(sunk < .03f, FormattableString.Invariant($"{look.Model} seat {seat}: the hose sinks {sunk:0.000} m into a robe"));
            }
    }

    [Fact]
    public void Smokers_take_turns_and_rest_between()
    {
        Assert.Equal(0f, Smoking.At(-1).Lift);
        Assert.Equal(0f, Smoking.At(Smoking.Turn + .1f).Lift + Smoking.At(Smoking.Turn + .1f).Breath);
        float idle = 0;
        for (float t = 0; t < CoffeeRound.Round; t += .05f)
        {
            Assert.False(CoffeeRound.Do(0, t).Draw > 0 && CoffeeRound.Do(1, t).Draw > 0);
            // nobody breathes out with the mouthpiece still at his lips
            for (int s = 0; s < 2; s++) Assert.False(CoffeeRound.Do(s, t).Breath > .2f && CoffeeRound.Do(s, t).Lift > .75f);
            if (Enumerable.Range(0, 3).All(s => CoffeeRound.Do(s, t).Lift <= 0)) idle += .05f;
        }
        Assert.InRange(idle, 5f, 20f);
    }

    [Fact]
    public void Each_culture_has_its_pipe_and_carpets_lie_in_ottoman_and_arab_towns_only()
    {
        foreach (string c in Levant) Assert.Equal("pipe-chibouk", SmokeProps.For(c, 1));
        foreach (string c in new[] { "china", "korea", "japan" }) Assert.Equal("pipe-kiseru", SmokeProps.For(c, 0));
        foreach (string c in new[] { "north", "atlantic", "mediterranean" }) Assert.NotEqual(SmokeProps.For(c, 0), SmokeProps.For(c, 1));
        int carpets = 0;
        foreach (var (scene, town) in Book.Scenes)
            foreach (TownDevout.Carpet c in town.Carpets)
            {
                carpets++;
                string culture = TownLife.CultureOf(fixture.Server!.Context, int.Parse(scene, CultureInfo.InvariantCulture));
                Assert.Contains(culture, Levant);
                Assert.Equal(CoffeeRound.Seats.Count, c.Men.Distinct().Count());
                foreach (string man in c.Men)
                {
                    TownDevout.Look look = Book.Looks[man];
                    Assert.Equal("smoker", look.Kind);
                    Assert.Equal(culture == "ottoman" ? "carpet-ottoman" : "carpet-arab", look.Speech);
                    Assert.True(Faces.Mouth(look.Model, out _) && !Faces.PaintedCap(look.Model));
                }
            }
        Assert.InRange(carpets, 8, 16);
        // no prayer rug among them
        Assert.DoesNotContain(CoffeeRound.Things, t => t.Name.Contains("rug", StringComparison.Ordinal));
    }

    [Fact]
    public void Things_to_smoke_with_are_whole_and_light()
    {
        foreach (string name in SmokeProps.Names)
        {
            var parts = AlmsProps.Make(name)!;
            foreach (var part in parts)
            {
                Assert.Equal(part.P.Count, part.UV.Count);
                Assert.Equal(0, part.T.Count % 3);
                Assert.All(part.T, i => Assert.InRange(i, 0, part.P.Count - 1));
            }
            Assert.True(parts.Sum(p => p.T.Count) / 3 < 3000, name + ": " + parts.Sum(p => p.T.Count) / 3 + " triangles");
        }
    }
}
