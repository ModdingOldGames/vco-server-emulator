using OpenVCO.Client;
using OpenVCO.Client.World;
using Xunit;

namespace OpenVCO.Integration.Tests;

/// <summary>Headless client side of the wn_3dwnd text tables (ut/dt/ct, docs/protocol.md section 14).</summary>
public sealed class TextTableTests
{
    [Fact]
    public void Ut_dt_ct_keep_rows_per_owner_with_stack_count_and_countdown()
    {
        var tables = new TextTables();
        Assert.Equal(10, tables.Apply(1, ScriptCommand.Parse("ut 10\bAT1\b1\b300"), 100));
        Assert.Equal(10, tables.Apply(1, ScriptCommand.Parse("ut 10\bDF1\b1\b60"), 100));
        Assert.Equal(10, tables.Apply(77, ScriptCommand.Parse("ut 10\bZhongDu1\b1\b15"), 100));
        Assert.Equal(2, tables.Rows(10, 1).Count);
        Assert.Equal("AT1", tables.Rows(10, 1)[0].Key);
        Assert.Equal(290, tables.Rows(10, 1)[0].SecondsLeft(110));

        tables.Apply(1, ScriptCommand.Parse("ut 10\bAT1\b2\b300"), 120);
        Assert.Equal(2, tables.Rows(10, 1)[0].Count);
        Assert.Equal("2", tables.Rows(10, 1)[0].Cell(1));

        tables.Apply(1, ScriptCommand.Parse("dt 10\bAT1"), 130);
        Assert.Single(tables.Rows(10, 1));
        tables.Apply(77, ScriptCommand.Parse("ct 10"), 130);
        Assert.Empty(tables.Rows(10, 77));
        Assert.Equal(-1, tables.Apply(1, ScriptCommand.Parse("MBox hello"), 130));
    }
}
