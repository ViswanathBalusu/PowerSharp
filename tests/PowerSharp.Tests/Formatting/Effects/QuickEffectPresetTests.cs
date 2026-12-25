// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Effects;

/// <summary>The named quick effects (T10.17.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-135")]
public sealed class QuickEffectPresetTests
{
    [TestMethod]
    public void EveryName_HasExactlyOneEffect()
    {
        Assert.HasCount(24, QuickEffectPresets.Names);
        foreach (string name in QuickEffectPresets.Names)
        {
            Assert.IsTrue(QuickEffectPresets.TryGet(name, out EffectList? effects), name);
            int count = new object?[] { effects.Blur, effects.FillOverlay, effects.Glow, effects.InnerShadow, effects.OuterShadow, effects.PresetShadow, effects.Reflection, effects.SoftEdge }
                .Count(static effect => effect is not null);
            Assert.AreEqual(1, count, name);
        }

        Assert.IsFalse(QuickEffectPresets.TryGet("MediumShadow", out _));
    }

    [TestMethod]
    public void TheGlows_TakeTheAccentAndTheSize()
    {
        Assert.IsTrue(QuickEffectPresets.TryGet("accent4LargeGlow", out EffectList? effects));
        Assert.AreEqual(SchemeColor.Accent4, effects.Glow!.Color.Scheme);
        Assert.AreEqual(Length.FromPoints(18), effects.Glow.Radius);
    }
}
