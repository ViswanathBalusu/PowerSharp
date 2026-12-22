// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.15.01: stretched glyphs from variants, assemblies and synthesized shapes (OpenType MATH, MathVariants; MathML Core section 5.3).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-182")]
public sealed class StretchyGlyphTests
{
    private static readonly System.Text.Rune s_bracket = new('[');

    [TestMethod]
    [DataRow(0f, 1)]
    [DataRow(4.4f, 1)]
    [DataRow(4.5f, 6)]
    [DataRow(6.5f, 12)]
    [DataRow(99f, 12)]
    public void Vertical_TakesTheFirstLargeEnoughVariantElseTheLargest(float height, int expected)
    {
        MathLayoutBox box = StretchyGlyphs.Vertical(Kit(hasAssembly: false).NewContext(), s_bracket, Size, height, height, null);

        Assert.AreEqual(expected, Flatten(box).Single().Glyph);
    }

    /// <summary>
    /// The parts are 4.4 and 5.2 long, the extender 4.8, and the joints overlap by 0.2 to 1. Without an extender the assembly is 8.6 to 9.4 long, with
    /// one 12.4 to 14, with two 16.2 to 18.6 and with three 20 to 23.2.
    /// </summary>
    [TestMethod]
    [DataRow(9f, 9f, 2)]
    [DataRow(12f, 12.4f, 3)]
    [DataRow(13f, 13f, 3)]
    [DataRow(18f, 18f, 4)]
    [DataRow(20f, 20f, 5)]
    public void Assembly_CoversTheHeightWithTheFewestExtenders(float height, float expected, int parts)
    {
        MathLayoutBox box = StretchyGlyphs.Vertical(Kit(hasAssembly: true).NewContext(), s_bracket, Size, height, height, null);

        List<Drawn> drawn = Flatten(box);
        Assert.HasCount(parts, drawn);
        Assert.AreEqual(expected, box.Ascent, Tolerance);
        Assert.AreEqual(0, box.Descent, Tolerance);
        Assert.AreEqual((1, 3), (drawn[0].Glyph, drawn[^1].Glyph));

        // The first part stands on the bottom, and the last one ends at the top: glyph 3 is 4.9 high above its origin.
        Assert.AreEqual(-0.1f, drawn[0].Y, Tolerance);
        Assert.AreEqual(-expected, drawn[^1].Y - 4.9f, Tolerance);
    }

    [TestMethod]
    [Requirement("FR-MTH-194")]
    public void HugeHeights_AreLimited()
    {
        MathLayoutBox box = StretchyGlyphs.Vertical(Kit(hasAssembly: true).NewContext(), s_bracket, Size, 1e9f, 1e9f, null);

        Assert.HasCount(StretchyGlyphs.MaxAssemblyRepetitions + 2, Flatten(box));
    }

    /// <summary>A font without a form for a fence gets a synthesized one.</summary>
    [TestMethod]
    public void AFenceWithoutVariants_IsSynthesized()
    {
        MathLayoutTestKit kit = new() { Characters = { ['['] = 1 } };

        MathLayoutBox box = StretchyGlyphs.Vertical(kit.NewContext(), s_bracket, Size, 20, 20, null);

        Assert.AreEqual(-2, Flatten(box).Single().Glyph);
        Assert.AreEqual(20, box.Height, 0.1f);
    }

    [TestMethod]
    public void Horizontal_CoversTheWidth()
    {
        MathLayoutTestKit kit = new()
        {
            Characters = { [0x23DE] = 1 },
            Horizontal = { [1] = [(1, 320), (6, 420)] },
            Assemblies = { [1] = [(1, 0, 100, 320, false), (2, 100, 100, 340, true), (3, 100, 0, 360, false)] },
        };

        Assert.AreEqual(6, Flatten(StretchyGlyphs.Horizontal(kit.NewContext(), new System.Text.Rune(0x23DE), Size, 4, null)).Single().Glyph);
        MathLayoutBox wide = StretchyGlyphs.Horizontal(kit.NewContext(), new System.Text.Rune(0x23DE), Size, 9, null);
        Assert.HasCount(3, Flatten(wide));
        Assert.AreEqual(9, wide.Width, Tolerance);
    }

    private static MathLayoutTestKit Kit(bool hasAssembly)
    {
        var kit = new MathLayoutTestKit { Characters = { ['['] = 1 }, Vertical = { [1] = [(1, 440), (6, 640), (12, 880)] } };
        if (hasAssembly)
        {
            kit.Assemblies[1] = [(1, 0, 100, 440, false), (2, 100, 100, 480, true), (3, 100, 0, 520, false)];
        }

        return kit;
    }
}
