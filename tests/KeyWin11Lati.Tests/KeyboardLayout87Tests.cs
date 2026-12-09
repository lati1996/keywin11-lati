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

    [Fact]
    public void FloatCompactArrows_AlignExactlyTo15UnitsAndInvertedTGeometry()
    {
        double row4TailWidth = KeyboardLayout87.FloatRow4ArrowTail.Sum(s => s.WidthUnits);
        double row5TailWidth = KeyboardLayout87.FloatRow5ArrowTail.Sum(s => s.WidthUnits);

        Assert.Equal(KeyboardLayout87.FloatRow4TailUnits, row4TailWidth, precision: 6);
        Assert.Equal(KeyboardLayout87.FloatRow5TailUnits, row5TailWidth, precision: 6);
        Assert.Equal(KeyboardLayout87.MainBlockUnits, KeyboardLayout87.FloatRow4SharedPrefixUnits + row4TailWidth, precision: 6);
        Assert.Equal(KeyboardLayout87.MainBlockUnits, KeyboardLayout87.FloatRow5SharedPrefixUnits + row5TailWidth, precision: 6);

        // Verify Up arrow sits strictly centered directly above Down arrow (Inverted-T).
        double upStart = KeyboardLayout87.FloatRow4SharedPrefixUnits +
                         KeyboardLayout87.FloatRow4ArrowTail.TakeWhile(s => s.Key?.Id != "Up").Sum(s => s.WidthUnits);
        double downStart = KeyboardLayout87.FloatRow5SharedPrefixUnits +
                           KeyboardLayout87.FloatRow5ArrowTail.TakeWhile(s => s.Key?.Id != "Down").Sum(s => s.WidthUnits);

        Assert.Equal(downStart, upStart, precision: 6);
    }

    [Fact]
    public void MobileLayouts_AlignTo11Units_RemovePunctuationFromLetters_AndExposeThemOnSymbolsPage()
    {
        Assert.Equal(5, KeyboardLayout87.MobileLetterRows.Count);
        Assert.Equal(5, KeyboardLayout87.MobileSymbolRows.Count);

        foreach (var row in KeyboardLayout87.MobileLetterRows)
        {
            Assert.Equal(KeyboardLayout87.MobileTotalUnits, row.Sum(s => s.WidthUnits), precision: 6);
        }

        foreach (var row in KeyboardLayout87.MobileSymbolRows)
        {
            Assert.Equal(KeyboardLayout87.MobileTotalUnits, row.Sum(s => s.WidthUnits), precision: 6);
        }

        string[] removedFromLetters = ["[", "]", "\\", ";", "'", ",", ".", "/"];
        var letterLabels = KeyboardLayout87.MobileLetterRows
            .SelectMany(r => r)
            .Where(s => s.Key is not null)
            .Select(s => s.Key!.Label)
            .ToHashSet(StringComparer.Ordinal);
        var symbolLabels = KeyboardLayout87.MobileSymbolRows
            .SelectMany(r => r)
            .Where(s => s.Key is not null)
            .Select(s => s.Key!.Label)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var sym in removedFromLetters)
        {
            Assert.DoesNotContain(sym, letterLabels);
            Assert.Contains(sym, symbolLabels);
        }

        // Verify Shift toggle key exists on both pages.
        Assert.Contains(KeyboardLayout87.MobileLetterRows[3], s => s.Key?.Id == KeyboardLayout87.MobileSymbolToggleKeyId);
        Assert.Contains(KeyboardLayout87.MobileSymbolRows[3], s => s.Key?.Id == KeyboardLayout87.MobileSymbolToggleKeyId);

        // Verify Up arrow sits strictly above Down arrow in Mobile layout too.
        double mobileUpStart = KeyboardLayout87.MobileLetterRows[3].TakeWhile(s => s.Key?.Id != "Up").Sum(s => s.WidthUnits);
        double mobileDownStart = KeyboardLayout87.MobileLetterRows[4].TakeWhile(s => s.Key?.Id != "Down").Sum(s => s.WidthUnits);
        Assert.Equal(mobileDownStart, mobileUpStart, precision: 6);
    }
}
