// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Lines;

/// <summary>
/// Tests of the line defaults and the visibility rule of T10.02.06: the built-in values of FR-FMT-098, the default width of
/// SR-FMT-112 and the rule that a line is visible only when its resolved fill is not no-fill (FR-FMT-099).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-098")]
[Requirement("FR-FMT-099")]
[Requirement("SR-FMT-112")]
public sealed class LineDefaultsTests
{
    private static SolidFill Red()
    {
        return Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));
    }

    private static GradientFill Gradient()
    {
        return Fill.LinearGradient(
            new Angle(0),
            new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(0xFF, 0x00, 0x00)),
            new GradientStop(Ratio.One, ColorSpec.FromSrgb(0x00, 0x00, 0xFF)));
    }

    // ---- The values of FR-FMT-098 ----

    [TestMethod]
    public void Width_Is9525Emu_ThePointSevenFivePointDefault()
    {
        Assert.AreEqual(9_525L, LineDefaults.Width.Emu);
        Assert.AreEqual(0.75, LineDefaults.Width.Emu / 12_700.0, 1e-12);
    }

    [TestMethod]
    public void Members_AreTheBuiltInDefaults()
    {
        Assert.AreEqual(LineCap.Flat, LineDefaults.Cap);
        Assert.AreEqual(CompoundLine.Single, LineDefaults.Compound);
        Assert.AreEqual(PenAlignment.Center, LineDefaults.Alignment);
        Assert.AreEqual(new PresetDash(PresetLineDash.Solid), LineDefaults.Dash);
        Assert.AreEqual(LineJoin.Round, LineDefaults.Join);
        Assert.AreEqual(LineEndType.None, LineDefaults.EndType);
        Assert.AreEqual(LineEndSize.Medium, LineDefaults.EndWidth);
        Assert.AreEqual(LineEndSize.Medium, LineDefaults.EndLength);
        Assert.AreEqual(new LineEnd(LineEndType.None, LineEndSize.Medium, LineEndSize.Medium), LineDefaults.End);
    }

    [TestMethod]
    public void MiterLimit_IsARatioOfEight()
    {
        Assert.AreEqual(800_000, LineDefaults.MiterLimit.Units);
        Assert.AreEqual(8.0, LineDefaults.MiterLimit.ToFraction(), 0.0);
    }

    [TestMethod]
    public void Properties_DeclaresEveryDefaultAndNoFill()
    {
        LineProperties defaults = LineDefaults.Properties;

        Assert.AreEqual(new Length(9_525), defaults.Width);
        Assert.AreEqual(LineCap.Flat, defaults.Cap);
        Assert.AreEqual(CompoundLine.Single, defaults.Compound);
        Assert.AreEqual(PenAlignment.Center, defaults.Alignment);
        Assert.AreSame(Fill.None, defaults.Fill);
        Assert.AreEqual(new PresetDash(PresetLineDash.Solid), defaults.Dash);
        Assert.AreEqual(LineJoin.Round, defaults.Join);
        Assert.AreEqual(new LineEnd(LineEndType.None, LineEndSize.Medium, LineEndSize.Medium), defaults.Head);
        Assert.AreEqual(new LineEnd(LineEndType.None, LineEndSize.Medium, LineEndSize.Medium), defaults.Tail);
    }

    // ---- Resolve ----

    [TestMethod]
    public void Resolve_OfNull_IsTheDefaults()
    {
        Assert.AreSame(LineDefaults.Properties, LineDefaults.Resolve(null));
    }

    [TestMethod]
    public void Resolve_OfADeclaringNothingLine_IsTheDefaults()
    {
        Assert.AreEqual(LineDefaults.Properties, LineDefaults.Resolve(new LineProperties()));
    }

    [TestMethod]
    public void Resolve_KeepsEveryDeclaredMember()
    {
        var head = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Small);
        var tail = new LineEnd(LineEndType.Oval);
        SolidFill fill = Red();
        PresetDash dash = LineDash.Preset(PresetLineDash.Dot);
        MiterJoin join = LineJoin.Miter(new Ratio(400_000));
        var declared = new LineProperties(new Length(38_100), LineCap.Round, CompoundLine.Triple, PenAlignment.Inset, fill, dash, join, head, tail);

        LineProperties resolved = LineDefaults.Resolve(declared);

        Assert.AreEqual(declared, resolved);
    }

    [TestMethod]
    public void Resolve_FillsOnlyTheMissingMembers()
    {
        var declared = new LineProperties(width: new Length(38_100), fill: Red(), dash: LineDash.Preset(PresetLineDash.SystemDash));

        LineProperties resolved = LineDefaults.Resolve(declared);

        Assert.AreEqual(new Length(38_100), resolved.Width);
        Assert.AreEqual(declared.Fill, resolved.Fill);
        Assert.AreEqual(declared.Dash, resolved.Dash);
        Assert.AreEqual(LineCap.Flat, resolved.Cap);
        Assert.AreEqual(CompoundLine.Single, resolved.Compound);
        Assert.AreEqual(PenAlignment.Center, resolved.Alignment);
        Assert.AreEqual(LineJoin.Round, resolved.Join);
        Assert.AreEqual(LineDefaults.End, resolved.Head);
        Assert.AreEqual(LineDefaults.End, resolved.Tail);
    }

    [TestMethod]
    public void Resolve_KeepsADeclaredNoFillAndAZeroWidth()
    {
        LineProperties resolved = LineDefaults.Resolve(new LineProperties(width: Length.Zero, fill: Fill.None));

        Assert.AreEqual(Length.Zero, resolved.Width);
        Assert.AreSame(Fill.None, resolved.Fill);
    }

    [TestMethod]
    public void Resolve_NeverReturnsANullMember()
    {
        (Length? width, LineCap? cap, CompoundLine? compound, PenAlignment? alignment, Fill? fill, LineDash? dash, LineJoin? join, LineEnd? head, LineEnd? tail, LineSketch? _) =
            LineDefaults.Resolve(new LineProperties(cap: LineCap.Square));

        Assert.IsNotNull(width);
        Assert.AreEqual(LineCap.Square, cap);
        Assert.IsNotNull(compound);
        Assert.IsNotNull(alignment);
        Assert.IsNotNull(fill);
        Assert.IsNotNull(dash);
        Assert.IsNotNull(join);
        Assert.IsNotNull(head);
        Assert.IsNotNull(tail);
    }

    // ---- The miter limit ----

    [TestMethod]
    public void ResolveMiterLimit_UsesTheDeclaredLimitOrEight()
    {
        Assert.AreEqual(new Ratio(250_000), LineDefaults.ResolveMiterLimit(LineJoin.Miter(new Ratio(250_000))));
        Assert.AreEqual(Ratio.Zero, LineDefaults.ResolveMiterLimit(LineJoin.Miter(Ratio.Zero)));
        Assert.AreEqual(new Ratio(800_000), LineDefaults.ResolveMiterLimit(LineJoin.Miter()));
        Assert.ThrowsExactly<ArgumentNullException>(() => LineDefaults.ResolveMiterLimit(null!));
    }

    // ---- Visibility (FR-FMT-099) ----

    [TestMethod]
    public void IsVisible_OfAFill_IsTrueExceptForNoFillAndNull()
    {
        Assert.IsTrue(LineDefaults.IsVisible(Red()));
        Assert.IsTrue(LineDefaults.IsVisible(Gradient()));
        Assert.IsTrue(LineDefaults.IsVisible(Fill.Pattern(PresetPattern.Cross, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(255, 255, 255))));
        Assert.IsFalse(LineDefaults.IsVisible(Fill.None));
        Assert.IsFalse(LineDefaults.IsVisible((Fill?)null));
    }

    [TestMethod]
    public void IsVisible_OfALine_FollowsItsFill()
    {
        Assert.IsTrue(LineDefaults.IsVisible(new LineProperties(fill: Red())));
        Assert.IsTrue(LineDefaults.IsVisible(new LineProperties(fill: Gradient())));
        Assert.IsFalse(LineDefaults.IsVisible(new LineProperties(fill: Fill.None)));
        Assert.IsFalse(LineDefaults.IsVisible(new LineProperties(width: new Length(38_100))));
        Assert.IsFalse(LineDefaults.IsVisible((LineProperties?)null));
    }

    [TestMethod]
    public void IsVisible_IsIndependentOfWidth()
    {
        Assert.IsTrue(LineDefaults.IsVisible(new LineProperties(width: Length.Zero, fill: Red())));
    }

    [TestMethod]
    public void TheBuiltInLine_IsNotVisible()
    {
        Assert.IsFalse(LineDefaults.IsVisible(LineDefaults.Properties));
        Assert.IsFalse(LineDefaults.IsVisible(LineDefaults.Resolve(null)));
        Assert.IsTrue(LineDefaults.IsVisible(LineDefaults.Resolve(new LineProperties(fill: Red()))));
    }
}
