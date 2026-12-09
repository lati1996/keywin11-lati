using KeyWin11Lati.Core.Models;
using Xunit;

namespace KeyWin11Lati.Tests;

public sealed class KeyboardLayout87Tests
{
    [Fact]
    public void Layout_ContainsExactly87PhysicalKeys()
    {
        Assert.Equal(KeyboardLayout87.ExpectedKeyCount, KeyboardLayout87.AllKeys.Count);
        Assert.Equal(87, KeyboardLayout87.AllKeys.Count);
    }

    [Fact]
    public void Layout_AllKeyIdsAreUnique()
    {
        var ids = KeyboardLayout87.AllKeys.Select(k => k.Id).ToArray();
        Assert.Equal(ids.Length, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Layout_EveryRowHasExactPhysicalRowCounts()
    {
        int[] expectedCounts = [16, 17, 17, 13, 13, 11];
        Assert.Equal(expectedCounts.Length, KeyboardLayout87.Rows.Count);

        for (int i = 0; i < expectedCounts.Length; i++)
        {
            var row = KeyboardLayout87.Rows[i];
            int actualKeys = row.MainBlock.Count(s => !s.IsSpacer) + row.NavBlock.Count(s => !s.IsSpacer);
            Assert.Equal(expectedCounts[i], actualKeys);
        }
    }

    [Fact]
    public void Layout_EveryRowAlignsToStandardTklWidths()
    {
        foreach (var row in KeyboardLayout87.Rows)
        {
            double mainWidth = row.MainBlock.Sum(s => s.WidthUnits);
            double navWidth = row.NavBlock.Sum(s => s.WidthUnits);

            Assert.Equal(KeyboardLayout87.MainBlockUnits, mainWidth, precision: 6);
            Assert.Equal(KeyboardLayout87.NavBlockUnits, navWidth, precision: 6);
        }
    }

    [Fact]
    public void Layout_AllKeysHaveValidVirtualKeyAndScanCode()
    {
        foreach (var key in KeyboardLayout87.AllKeys)
        {
            Assert.NotEqual((ushort)0, key.VirtualKey);
            Assert.NotEqual((ushort)0, key.ScanCode);
            Assert.False(string.IsNullOrWhiteSpace(key.Label));
        }
    }

    [Theory]
    [InlineData("PrtSc")]
    [InlineData("Insert")]
    [InlineData("Home")]
    [InlineData("PageUp")]
    [InlineData("Delete")]
    [InlineData("End")]
    [InlineData("PageDown")]
    [InlineData("Up")]
    [InlineData("Down")]
    [InlineData("Left")]
    [InlineData("Right")]
    [InlineData("LWin")]
    [InlineData("RWin")]
    [InlineData("Apps")]
    [InlineData("RAlt")]
    [InlineData("RCtrl")]
    public void Layout_ExtendedPhysicalKeysHaveExtendedFlag(string keyId)
    {
        var key = Assert.Single(KeyboardLayout87.AllKeys, k => k.Id == keyId);
        Assert.True(key.IsExtended);
    }
}
