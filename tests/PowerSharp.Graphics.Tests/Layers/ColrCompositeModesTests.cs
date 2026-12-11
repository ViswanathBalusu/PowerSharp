// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Layers;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Layers;

// FR-DLS-048: each of the 28 COLR v1 composite modes (OpenType 1.9.1, PaintComposite) is one (BlendMode, CompositeOperator) pair:
// Porter-Duff modes as Normal plus the operator, blend modes as the mode plus SourceOver.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-048")]
public sealed class ColrCompositeModesTests
{
    // The COLR CompositeMode values 0 to 27 in table order, with their expected pair.
    private static readonly (string Name, BlendMode Blend, CompositeOperator Composite)[] s_expected =
    [
        ("COMPOSITE_CLEAR", BlendMode.Normal, CompositeOperator.Clear),
        ("COMPOSITE_SRC", BlendMode.Normal, CompositeOperator.Copy),
        ("COMPOSITE_DEST", BlendMode.Normal, CompositeOperator.Destination),
        ("COMPOSITE_SRC_OVER", BlendMode.Normal, CompositeOperator.SourceOver),
        ("COMPOSITE_DEST_OVER", BlendMode.Normal, CompositeOperator.DestinationOver),
        ("COMPOSITE_SRC_IN", BlendMode.Normal, CompositeOperator.SourceIn),
        ("COMPOSITE_DEST_IN", BlendMode.Normal, CompositeOperator.DestinationIn),
        ("COMPOSITE_SRC_OUT", BlendMode.Normal, CompositeOperator.SourceOut),
        ("COMPOSITE_DEST_OUT", BlendMode.Normal, CompositeOperator.DestinationOut),
        ("COMPOSITE_SRC_ATOP", BlendMode.Normal, CompositeOperator.SourceAtop),
        ("COMPOSITE_DEST_ATOP", BlendMode.Normal, CompositeOperator.DestinationAtop),
        ("COMPOSITE_XOR", BlendMode.Normal, CompositeOperator.Xor),
        ("COMPOSITE_PLUS", BlendMode.Normal, CompositeOperator.PlusLighter),
        ("COMPOSITE_SCREEN", BlendMode.Screen, CompositeOperator.SourceOver),
        ("COMPOSITE_OVERLAY", BlendMode.Overlay, CompositeOperator.SourceOver),
        ("COMPOSITE_DARKEN", BlendMode.Darken, CompositeOperator.SourceOver),
        ("COMPOSITE_LIGHTEN", BlendMode.Lighten, CompositeOperator.SourceOver),
        ("COMPOSITE_COLOR_DODGE", BlendMode.ColorDodge, CompositeOperator.SourceOver),
        ("COMPOSITE_COLOR_BURN", BlendMode.ColorBurn, CompositeOperator.SourceOver),
        ("COMPOSITE_HARD_LIGHT", BlendMode.HardLight, CompositeOperator.SourceOver),
        ("COMPOSITE_SOFT_LIGHT", BlendMode.SoftLight, CompositeOperator.SourceOver),
        ("COMPOSITE_DIFFERENCE", BlendMode.Difference, CompositeOperator.SourceOver),
        ("COMPOSITE_EXCLUSION", BlendMode.Exclusion, CompositeOperator.SourceOver),
        ("COMPOSITE_MULTIPLY", BlendMode.Multiply, CompositeOperator.SourceOver),
        ("COMPOSITE_HSL_HUE", BlendMode.Hue, CompositeOperator.SourceOver),
        ("COMPOSITE_HSL_SATURATION", BlendMode.Saturation, CompositeOperator.SourceOver),
        ("COMPOSITE_HSL_COLOR", BlendMode.Color, CompositeOperator.SourceOver),
        ("COMPOSITE_HSL_LUMINOSITY", BlendMode.Luminosity, CompositeOperator.SourceOver),
    ];

    [TestMethod]
    public void Count_IsTwentyEight()
    {
        Assert.AreEqual(28, ColrCompositeModes.Count);
        Assert.HasCount(28, s_expected);
    }

    [TestMethod]
    public void Map_ReturnsTheExpectedPairForEveryMode()
    {
        for (int mode = 0; mode < s_expected.Length; mode++)
        {
            (BlendMode blend, CompositeOperator composite) = ColrCompositeModes.Map(mode);

            Assert.AreEqual(s_expected[mode].Blend, blend, s_expected[mode].Name);
            Assert.AreEqual(s_expected[mode].Composite, composite, s_expected[mode].Name);
        }
    }

    [TestMethod]
    public void Map_UsesNormalWithAnOperatorOrAModeWithSourceOver_NeverBoth()
    {
        for (int mode = 0; mode < ColrCompositeModes.Count; mode++)
        {
            (BlendMode blend, CompositeOperator composite) = ColrCompositeModes.Map(mode);

            Assert.IsTrue(blend == BlendMode.Normal || composite == CompositeOperator.SourceOver, $"mode {mode}");
        }
    }

    [TestMethod]
    public void Map_CoversEveryOperatorAndEveryNonNormalBlendModeExactlyOnce()
    {
        var pairs = new HashSet<(BlendMode, CompositeOperator)>();
        for (int mode = 0; mode < ColrCompositeModes.Count; mode++)
        {
            Assert.IsTrue(pairs.Add(ColrCompositeModes.Map(mode)), $"mode {mode} repeats a pair");
        }

        foreach (CompositeOperator op in Enum.GetValues<CompositeOperator>())
        {
            Assert.IsTrue(pairs.Contains((BlendMode.Normal, op)), op.ToString());
        }

        // Every blend mode of W3C except Normal appears with SourceOver: 15 modes, 13 operators, 28 pairs minus the shared Normal+SourceOver.
        foreach (BlendMode blend in Enum.GetValues<BlendMode>())
        {
            Assert.IsTrue(pairs.Contains((blend, CompositeOperator.SourceOver)), blend.ToString());
        }

        Assert.HasCount(28, pairs);
    }

    [TestMethod]
    public void Map_WithAModeOutsideTheTable_Throws()
    {
        Assert.AreEqual("compositeMode", Assert.Throws<ArgumentOutOfRangeException>(() => ColrCompositeModes.Map(28)).ParamName);
        Assert.AreEqual("compositeMode", Assert.Throws<ArgumentOutOfRangeException>(() => ColrCompositeModes.Map(-1)).ParamName);
    }

    [TestMethod]
    public void TryMap_ReportsUndefinedModesWithoutThrowing()
    {
        Assert.IsTrue(ColrCompositeModes.TryMap(12, out BlendMode blend, out CompositeOperator composite));
        Assert.AreEqual(BlendMode.Normal, blend);
        Assert.AreEqual(CompositeOperator.PlusLighter, composite);

        Assert.IsFalse(ColrCompositeModes.TryMap(28, out blend, out composite));
        Assert.AreEqual(BlendMode.Normal, blend);
        Assert.AreEqual(CompositeOperator.SourceOver, composite);
        Assert.IsFalse(ColrCompositeModes.TryMap(-5, out _, out _));
    }
}
