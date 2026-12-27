using OpenVCO.Formats.Audio;

namespace OpenVCO.Formats.Tests;

/// <summary>Places whose tracks take turns (docs/design/music-places.md).</summary>
public class MusicPlanTests
{
    private static readonly int[] Halls = [1990001, 1990002, 1990003];

    [Fact]
    public void The_colonies_take_turns_with_the_owners_three_tracks_at_one_loudness()
    {
        for (int style = 1701; style <= 1703; style++)
            for (int n = 1; n <= 4; n++)
            {
                MusicPlan plan = MusicPlan.For(style * 1000 + n)!;
                Assert.Equal(["1046_1.ogg", "1047_1.ogg", "1052_1.ogg"], plan.Tracks.Select(t => t.File));
                Assert.All(plan.Tracks, t => Assert.Equal(MusicLevel.Peace, TalkDip.LoudnessOf(t.File) + TalkDip.Decibels(t.Gain), 0.05f));
            }
        Assert.Null(MusicPlan.For(1704001));
        Assert.Null(MusicPlan.For(1024001));
    }

    [Fact]
    public void A_hall_is_quieter_than_its_city()
    {
        var lufs = new Dictionary<string, double> { ["1004_1.ogg"] = -21.7, ["1047_1.ogg"] = -16.3, ["1048_1.ogg"] = -15.9, ["1049_1.ogg"] = -14.4, ["1050_1.ogg"] = -14.5, ["1051_1.ogg"] = -15.0 };
        foreach (int hall in Halls)
            foreach (MusicPlan.Track t in MusicPlan.For(hall)!.Tracks)
                Assert.InRange(lufs[t.File] + 20 * Math.Log10(t.Gain), -30.1, -29.9);
        Assert.True(MusicLevel.Room < MusicLevel.Peace);
    }

    /// <summary>The owner found Athens good, Quanzhou and London too loud: no track is louder than the kind of place allows, and none is raised.</summary>
    [Fact]
    public void Every_track_of_a_kind_of_place_is_equally_loud()
    {
        Assert.Equal(1f, MusicLevel.Gain("1005_1.ogg", MusicLevel.Peace), 0.03f); // Athens stays as it was
        for (int n = 1001; n <= 1052; n++)
        {
            string file = n + "_1.ogg";
            foreach (float level in new[] { MusicLevel.Peace, MusicLevel.Battle, MusicLevel.Login, MusicLevel.Room })
            {
                float gain = MusicLevel.Gain(file, level), heard = TalkDip.LoudnessOf(file) + TalkDip.Decibels(gain);
                Assert.InRange(gain, 0.05f, 1f);
                Assert.True(heard <= level + 0.05f && (gain == 1f || heard >= level - 0.05f), file);
            }
        }
        // a fight is a little stronger than the peace around it, and both are at least 6 dB below what they were
        Assert.InRange(MusicLevel.Battle - MusicLevel.Peace, 3f, 6f);
        Assert.True(MusicLevel.Gain("1012_1.ogg", MusicLevel.Battle) < 0.5f);
        Assert.True(MusicLevel.Gain("1025_1.ogg", MusicLevel.Login) < 0.51f);
    }

    [Fact]
    public void No_track_follows_itself_without_a_pause_and_every_round_ends_in_one()
    {
        var random = new Random(3);
        foreach (MusicPlan plan in Halls.Append(1701001).Select(s => MusicPlan.For(s)!).Append(MusicPlan.At(-24, false, 1032)).Append(MusicPlan.At(-24, true, 1049, 1004)))
        {
            var turn = new MusicTurn(plan, random.NextDouble);
            double now = 0;
            string last = "";
            int without = 0;
            for (int i = 0; i < 200; i++)
            {
                double began = now;
                while (turn.Wanted(now) == null) now++;
                double rest = now - began;
                Assert.True(rest == 0 || rest is >= MusicTurn.ShortestRest and <= MusicTurn.LongestRest + 1, $"a pause of {rest} s");
                string file = turn.Wanted(now)!.File;
                without = rest > 0 || i == 0 ? 1 : without + 1;
                Assert.True(without <= (plan.RestAfterEach ? 1 : plan.Tracks.Count), "no pause after the round");
                if (rest == 0) Assert.NotEqual(last, file);
                last = file;
                now += 100;
                turn.Ended(now);
            }
        }
    }

    [Fact]
    public void A_missing_file_is_left_out_and_with_none_there_is_silence()
    {
        var turn = new MusicTurn(MusicPlan.For(1701001)!, () => 0);
        turn.Missing("1046_1.ogg");
        Assert.Equal("1047_1.ogg", turn.Wanted(0)!.File);
        turn.Missing("1052_1.ogg");
        turn.Ended(100);
        Assert.Null(turn.Wanted(100 + MusicTurn.ShortestRest - 1));
        Assert.Equal("1047_1.ogg", turn.Wanted(100 + MusicTurn.ShortestRest)!.File);
        turn.Missing("1047_1.ogg");
        Assert.Null(turn.Wanted(1000));
        turn.Ended(1000);
        Assert.Null(turn.Wanted(5000));
    }
}
