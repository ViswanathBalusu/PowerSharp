// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Rendering.Equations.Layout;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType.Tables;
using static PowerSharp.Rendering.Tests.Equations.MathLayoutTestKit;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>T19.15.03: accents over their letters (MathML Core section 3.4.3, OpenType MATH MathTopAccentAttachment).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-187")]
public sealed class AccentLayoutTests
{
    private const int Hat = 3;

    /// <summary>The attachment point of the hat (2) goes over that of a (1.5), and the hat rises by the 0.7 that a is higher than AccentBaseHeight.</summary>
    [TestMethod]
    public void AttachmentPoints_AreAligned()
    {
        MathLayoutTestKit kit = Kit();
        kit.Accents[Hat] = 200;
        kit.Accents[A] = 150;

        AssertAt(1.5f - 2, -0.7f, Glyph(kit.Layout(true, Accent("a")), Hat));
    }

    [TestMethod]
    public void WithoutAttachmentPoints_TheMiddlesAreAligned()
    {
        AssertAt((3.8f - 3.6f) / 2, -0.7f, Glyph(Kit().Layout(true, Accent("a")), Hat));
    }

    [TestMethod]
    public void ALowBase_DoesNotLowerTheAccent()
    {
        MathLayoutTestKit kit = Kit();
        kit.Constants[MathConstant.AccentBaseHeight] = 600;

        Assert.AreEqual(0, Glyph(kit.Layout(true, Accent("a")), Hat).Y, Tolerance);
    }

    /// <summary>Over ab (8.4 wide) the accent takes its largest form that is not wider; an accent built from parts covers the base.</summary>
    [TestMethod]
    public void AWideBase_StretchesTheAccent()
    {
        MathLayoutTestKit kit = Kit();
        kit.Horizontal[Hat] = [(Hat, 360), (5, 400), (12, 900)];

        Assert.AreEqual((8.4f - 4) / 2, Glyph(kit.Layout(true, Accent("ab")), 5).X, Tolerance);

        kit = Kit();
        kit.Horizontal[Hat] = [(Hat, 360)];
        kit.Assemblies[Hat] = [(1, 0, 100, 320, false), (2, 100, 100, 340, true)];
        MathLayoutBox box = kit.Layout(true, Accent("ab"));
        Assert.HasCount(5, Flatten(box));
        Assert.AreEqual(0, Glyph(box, 1).X, Tolerance);
    }

    [TestMethod]
    public void TheAccent_KeepsTheWidthOfTheBase()
    {
        AssertExtent(3.8f, 4.9f + 0.7f, 0.4f, Kit().Layout(true, Accent("a")));
    }

    private static MathAccent Accent(string text)
    {
        return With(new MathAccent { Character = "\u0302" }, (static a => a.Base, Run(text)));
    }

    private static MathLayoutTestKit Kit()
    {
        return new MathLayoutTestKit
        {
            Characters = { [0x0302] = Hat },
            Constants = { [MathConstant.AccentBaseHeight] = 450, [MathConstant.FlattenedAccentBaseHeight] = 900 },
        };
    }
}
