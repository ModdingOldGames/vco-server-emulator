using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using OpenVCO.Formats.Audio;
using Xunit;

namespace OpenVCO.Formats.Tests;

public class SoundBedTests
{
    const int Rate = 11025;

    static float[] Noise(double seconds, Func<double, double>? level = null)
    {
        var r = new Random(5);
        var a = new float[(int)(seconds * Rate)];
        for (int i = 0; i < a.Length; i++) a[i] = (float)((r.NextDouble() * 2 - 1) * 0.2 * (level?.Invoke(i / (double)Rate) ?? 1));
        return a;
    }

    static float[] Play(SoundBed bed, double seconds)
    {
        var all = new float[(int)(seconds * Rate) * bed.Channels];
        var part = new float[512 * bed.Channels];
        for (int at = 0; at < all.Length; at += part.Length) { bed.Read(part); Array.Copy(part, 0, all, at, Math.Min(part.Length, all.Length - at)); }
        return all;
    }

    static double[] Levels(float[] a, double window) =>
        Enumerable.Range(0, (int)(a.Length / (window * Rate))).Select(i => { int n = (int)(window * Rate); double s = 0; for (int k = i * n; k < (i + 1) * n; k++) s += a[k] * a[k]; return 10 * Math.Log10(s / n + 1e-12); }).ToArray();

    [Theory]
    [InlineData(1.5)]
    [InlineData(4.2)]
    [InlineData(9.4)]
    public void The_level_holds_through_every_seam(double seconds)
    {
        foreach (bool crowd in new[] { false, true })
        {
            var l = Levels(Play(new SoundBed(Noise(seconds), 1, Rate, 7, crowd), 120), 0.25);
            Assert.True(l.Max() - l.Min() < 4.5, $"{seconds} s: {l.Min():0.0} to {l.Max():0.0} dB");
        }
    }

    [Fact]
    public void Silence_at_the_ends_of_a_file_makes_no_hole()
    {
        var bed = new SoundBed(Noise(5.4, t => t < 0.3 || t > 5.1 ? 0.001 : 1), 1, Rate, 3);
        Assert.InRange(bed.First / (double)Rate, 0.2, 0.35);
        var l = Levels(Play(bed, 120), 0.1);
        Assert.True(l.Min() > l.OrderBy(x => x).ElementAt(l.Length / 2) - 5);
    }

    [Fact]
    public void A_single_voice_in_the_crowd_does_not_return_in_every_stretch()
    {
        var bed = new SoundBed(Noise(9.4, t => t > 5.5 && t < 6.1 ? 3 : 1), 1, Rate, 11);
        Assert.InRange(bed.SpotFrom / (double)Rate, 5.0, 5.6);
        Assert.InRange(bed.SpotTo / (double)Rate, 6.0, 6.6);
        var with = new List<bool>();
        var last = bed.Playing;
        var part = new float[256];
        for (int i = 0; i < 40000; i++)
        {
            bed.Read(part);
            if (bed.Playing == last) continue;
            last = bed.Playing;
            with.Add(last.From < bed.SpotTo && last.From + last.Length > bed.SpotFrom);
        }
        Assert.True(with.Count > 100);
        Assert.Contains(true, with);
        for (int i = 1; i < with.Count; i++) Assert.False(with[i] && with[i - 1]);
    }

    [Fact]
    public void Stretches_and_fades_differ_and_two_beds_are_not_in_step()
    {
        var bed = new SoundBed(Noise(9.4), 1, Rate, 1);
        var seen = new HashSet<(int, int, int)>();
        var part = new float[512];
        for (int i = 0; i < 5000; i++) { bed.Read(part); seen.Add(bed.Playing); }
        Assert.True(seen.Count > 20);
        Assert.All(seen, s => Assert.InRange(s.Item3 / (double)Rate, 1.2, 3.01));
        Assert.NotEqual(Play(new SoundBed(Noise(9.4), 1, Rate, 1), 1), Play(new SoundBed(Noise(9.4), 1, Rate, 2), 1));
    }

    [Fact]
    public void Stereo_keeps_its_sides()
    {
        var a = new float[2 * Rate * 4];
        for (int i = 0; i < a.Length; i += 2) { a[i] = 0.2f; a[i + 1] = 0f; }
        var p = Play(new SoundBed(a, 2, Rate, 4), 30);
        Assert.All(Enumerable.Range(0, p.Length / 2), i => Assert.Equal(0f, p[2 * i + 1]));
    }

    [Fact]
    public void Reading_allocates_nothing()
    {
        var bed = new SoundBed(Noise(9.4), 1, Rate, 9, crowd: true);
        var part = new float[1024];
        bed.Read(part);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 2000; i++) bed.Read(part);
        Assert.Equal(before, GC.GetAllocatedBytesForCurrentThread());
    }

    [Fact]
    public void The_anvil_keeps_its_beat_and_the_murmur_no_longer_breaks_off()
    {
        Assert.False(SoundBed.Wanted("SE4012", true));
        Assert.True(SoundBed.Wanted("SE4007", true));
        Assert.True(SoundBed.Wanted("SE4011", false));
        Assert.True(SoundBed.Wanted("SE5255", false));
        Assert.False(SoundBed.Wanted("SE4013", false));
        Assert.True(SoundBed.Crowd("SE4011"));
    }
}
