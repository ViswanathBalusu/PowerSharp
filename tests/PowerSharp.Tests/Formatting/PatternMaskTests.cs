// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;

namespace PowerSharp.Tests.Formatting;

/// <summary>The cells of the preset patterns (T10.07.06, FR-FMT-041, FR-FMT-043).</summary>
[TestClass]
public sealed class PatternMaskTests
{
    [TestMethod]
    public void EveryPreset_HasAMask()
    {
        PresetPattern[] presets = [.. Enum.GetValues<PresetPattern>().Where(static preset => preset != PresetPattern.Unknown)];

        Assert.HasCount(54, presets);
        foreach (PresetPattern preset in presets)
        {
            PatternMask mask = PatternMasks.Get(preset);
            Assert.IsTrue(BitOperations.PopCount(mask.Foreground) is > 0 and < 64, preset.ToString());
            Assert.AreEqual(0UL, mask.Foreground & mask.Edge, preset.ToString());
            Assert.AreEqual(preset is PresetPattern.DownwardDiagonal or PresetPattern.UpwardDiagonal or PresetPattern.DiagonalCross, mask.Edge != 0, preset.ToString());
        }

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => PatternMasks.Get(PresetPattern.Unknown));
    }

    /// <summary>The highest bit is the upper left cell and the rows follow from top to bottom.</summary>
    [TestMethod]
    public void Coverage_ReadsRowsFromTheHighestBit()
    {
        var mask = new PatternMask(0x8000_0000_0000_0002, 0);
        var smooth = new PatternMask(0x8000_0000_0000_0000, 1);

        Assert.AreEqual(1f, mask.GetCoverage(0, 0));
        Assert.AreEqual(1f, mask.GetCoverage(6, 7));
        Assert.AreEqual(0f, mask.GetCoverage(7, 7));
        Assert.AreEqual(PatternMask.SmoothLineCoverage, smooth.GetCoverage(0, 0));
        Assert.AreEqual(PatternMask.EdgeCoverage, smooth.GetCoverage(7, 7));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => mask.GetCoverage(8, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => mask.GetCoverage(0, -1));
    }
}
