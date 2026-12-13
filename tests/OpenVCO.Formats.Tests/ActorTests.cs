using OpenVCO.Formats.Actors;
using OpenVCO.Formats.Animation;
using OpenVCO.Formats.Models;

namespace OpenVCO.Formats.Tests;

public class ActorTests
{
    [Fact]
    public void FormatsPrintfHoles()
    {
        Assert.Equal(@"resource\ini\objects\weapon\0\4001.ini", ActorResolver.Format(@"resource\ini\objects\weapon\%d\%d.ini", new[] { 0, 4001 }));
        Assert.Equal(@"object\actor\head\0\", ActorResolver.Format(@"object\actor\head\%d\", Array.Empty<int>()));
    }

    internal static readonly Dictionary<string, int> Player = new()
    {
        ["Face"] = 3101001, ["BodyType"] = 3401001, ["Hair"] = 0, ["HairColor"] = 0, ["TexColor"] = 0,
        ["Hat"] = 0, ["CapColor"] = 0, ["LeftHand"] = 0, ["RightHand"] = 0, ["ArmToxicLevel"] = 0,
    };

    [ClientFact]
    public void AssemblesAPlayerFromAppearanceProperties()
    {
        var recipe = new ActorResolver(ClientInstall.Locator).Resolve(3001001, Player)!;
        Assert.EndsWith("mainman.ani", recipe.AniPath!, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("man.AN", recipe.AnPath!, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("man.BON", recipe.BonPath!, StringComparison.OrdinalIgnoreCase);
        var names = recipe.Parts.Select(p => Path.GetFileNameWithoutExtension(p.ModelPath) + (p.Visible ? "" : "!") + (p.Kind == ActorPartKind.Rigid ? "@" + p.Point : "")).ToArray();
        // hidden skeleton carrier, face/hair (skinned), head (rigid on the face's RigidBone label), clothes body
        Assert.Equal(new[] { "man!", "3101001", "310100115@310100115", "3401001" }, names);
        Assert.Contains(@"object\actor\body\0\", recipe.Parts[3].TextureFolders);
        Assert.Contains(@"object\actor\head\0\", recipe.Parts[1].TextureFolders);
    }

    [ClientFact]
    public void ResolvesNpcAndCreatureModels()
    {
        var resolver = new ActorResolver(ClientInstall.Locator);
        var npc = resolver.Resolve(3201016, new Dictionary<string, int>())!;
        Assert.EndsWith("3201016.BON", npc.BonPath!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, npc.Parts.Count);
        var crab = resolver.Resolve(3322802, new Dictionary<string, int>())!;
        Assert.EndsWith("crab.AN", crab.AnPath!, StringComparison.OrdinalIgnoreCase);
        Assert.Single(crab.Parts, p => p.Visible);
        Assert.Null(resolver.Resolve(98765432, new Dictionary<string, int>()));
    }

    /// <summary>Every actor ini: the skeleton loads and every drawn skinned part only uses bones it has; every rigid part's
    /// POINT label exists on some part of the same actor.</summary>
    [ClientFact]
    public void EveryActorResolvesConsistently()
    {
        var resolver = new ActorResolver(ClientInstall.Locator);
        int actors = 0, skinnedParts = 0, rigidParts = 0;
        var failures = new List<string>();
        foreach (string file in Directory.EnumerateFiles(ClientInstall.Resource("ini/objects"), "*.ini"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(file), out int id) || id / 1000000 != 3) continue; // 3xxxxxx = people and creatures
            var recipe = resolver.Resolve(id, Player);
            if (recipe == null || !recipe.HasSkeleton) continue;
            Skeleton skeleton;
            try
            {
                var an = AnFile.Load(recipe.AnPath!);
                var bon = recipe.BonPath != null ? BonFile.Load(recipe.BonPath) : null;
                skeleton = new Skeleton(an, bon != null && bon.BoneCount == an.BoneCount ? bon : null);
            }
            catch (Exception e) { failures.Add($"{id}: skeleton {e.Message}"); continue; }
            actors++;
            var models = recipe.Parts.Select(p => (Part: p, Gm: GmModel.Load(p.ModelPath))).ToList();
            foreach (var (part, gm) in models.Where(m => m.Part.Visible))
            {
                if (part.Kind == ActorPartKind.Rigid)
                {
                    rigidParts++;
                    if (!models.Any(m => m.Gm.Labels.Any(l => string.Equals(l.Name, part.Point, StringComparison.OrdinalIgnoreCase))))
                        failures.Add($"{id}: label {part.Point} missing");
                    continue;
                }
                skinnedParts++;
                foreach (var buffer in gm.Buffers.Where(b => b.BoneIndices != null))
                    for (int v = 0; v < buffer.VertexCount; v++)
                        if (buffer.BoneIndices![v * 4] >= skeleton.BoneCount || buffer.BoneIndices[v * 4 + 1] >= skeleton.BoneCount)
                        {
                            failures.Add($"{id}: {Path.GetFileName(part.ModelPath)} bone index beyond {skeleton.BoneCount}");
                            v = buffer.VertexCount;
                        }
            }
        }
        Assert.True(actors > 400, $"only {actors} actors");
        // A few data bugs are tolerated (they fall back to the root bone at runtime); report them.
        Assert.True(failures.Count < actors / 20, $"{actors} actors, {skinnedParts} skinned, {rigidParts} rigid parts, {failures.Count} failures:\n" + string.Join("\n", failures.Take(40)));
        Console.WriteLine($"{actors} actors, {skinnedParts} skinned, {rigidParts} rigid parts, {failures.Count} failures: " + string.Join("; ", failures));
    }
}
