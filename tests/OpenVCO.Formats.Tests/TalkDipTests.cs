using OpenVCO.Formats.Audio;

namespace OpenVCO.Formats.Tests;

/// <summary>How far music steps back for an NPC who speaks to the player (docs/voices.md).</summary>
public class TalkDipTests
{
    private const float Frame = 1f / 60;

    [Theory]
    [InlineData("1005_1.ogg", 2.8f)] // Athens
    [InlineData("1023_1.ogg", 3f)] // Quanzhou
    [InlineData("1014_1.ogg", 3f)] // London
    [InlineData("1032_1.ogg", 0f)]
    public void The_dip_is_what_the_voice_needs(string track, float dip) => Assert.Equal(dip, TalkDip.Need(TalkDip.LoudnessOf(track) + TalkDip.Decibels(MusicLevel.Gain(track, MusicLevel.Peace)), -23f), 0.05f);

    [Fact]
    public void Music_turned_down_or_off_needs_none()
    {
        Assert.Equal(0f, TalkDip.Need(TalkDip.LoudnessOf("1014_1.ogg") + TalkDip.Decibels(0.1f), -23f));
        Assert.Equal(0f, TalkDip.Need(TalkDip.LoudnessOf("1014_1.ogg") + TalkDip.Decibels(0f), -23f));
        Assert.Equal(-6f, TalkDip.Decibels(0.5f), 0.05f);
    }

    [Fact]
    public void It_goes_down_quickly_holds_between_two_sentences_and_comes_back_slowly()
    {
        var dip = new TalkDip();
        double now = 100;
        void Run(double seconds, bool speaking, float need, Action? each = null)
        {
            for (double end = now + seconds; now < end; now += Frame) { dip.Step(now, Frame, speaking, need); each?.Invoke(); }
        }
        Run(1, false, 0);
        Assert.Equal(0f, dip.Depth);
        Run(TalkDip.Down + 0.05, true, 10);
        Assert.Equal(10f, dip.Depth, 0.01f);
        Run(1, true, 10);
        Run(1.8, false, 0, () => Assert.Equal(10f, dip.Depth, 0.01f)); // the pause between two sentences
        Run(1, true, 7, () => Assert.Equal(10f, dip.Depth, 0.01f)); // a louder voice does not lift it half way
        Run(1.8, false, 0, () => Assert.Equal(10f, dip.Depth, 0.01f));
        Run(0.2 + TalkDip.Back / 2, false, 0);
        Assert.InRange(dip.Depth, 4f, 6f);
        Run(TalkDip.Back, false, 0);
        Assert.Equal(0f, dip.Depth);
        Assert.Equal(1f, dip.Music);
    }

    /// <summary>Athens: the music needs no dip, but its street covered the voice.</summary>
    [Theory]
    [InlineData(0f, 1f)]
    [InlineData(12f, 0.251f)]
    public void The_street_gives_way_at_every_talk(float need, float music)
    {
        var dip = new TalkDip();
        for (int i = 0; i < 60; i++) dip.Step(i * Frame, Frame, true, need); // a second
        Assert.Equal(music, dip.Music, 0.002f);
        Assert.Equal(0.501f, dip.Street, 0.002f);
        for (int i = 60; i < 60 * 8; i++) dip.Step(i * Frame, Frame, false, 0);
        Assert.Equal(1f, dip.Street);
    }

    /// <summary>A goodbye in a loud passage of the Quanzhou track stood 5 dB below it: the average of the file is not enough.</summary>
    [Fact]
    public void A_loud_passage_counts()
    {
        var dip = new TalkDip();
        Assert.Equal(0f, dip.Passage);
        void Play(double seconds, float square) { for (double t = 0; t < seconds; t += Frame) dip.Hear(square, Frame); }
        Play(60, 0.01f);
        Assert.Equal(0f, dip.Passage, 0.1f);
        Play(2, 0.04f); // 6 dB louder
        Assert.InRange(dip.Passage, 4.5f, 6f);
        Play(12, 0.01f);
        Assert.InRange(dip.Passage, 0f, 1f);
        Play(2, 1f);
        Assert.Equal(8f, dip.Passage);
        // a swell in the middle of a talk takes the music further down with it
        dip.Unheard();
        Play(20, 0.001f);
        float calm = dip.Passage;
        Play(0.5, 0.01f);
        Assert.True(dip.Passage > calm + 3f);

        dip.Unheard();
        Assert.Equal(0f, dip.Passage);
        Play(1, 0.0001f); // a quiet beginning
        Play(30, 0.01f);
        Assert.InRange(dip.Passage, 0f, 0.5f);
    }
}
