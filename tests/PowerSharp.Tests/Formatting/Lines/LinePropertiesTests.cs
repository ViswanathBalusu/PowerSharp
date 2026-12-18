// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting.Lines;

/// <summary>
/// Tests of the line model of T10.02.01: <see cref="LineProperties"/> with nullable members, the width range of
/// <c>ST_LineWidth</c> (0 to 20,116,800 EMU), the rejection of picture and group line fills, the join records, the line end
/// record and the closed enumerations, whose members and order follow the tables of SR-FMT-050 and SR-FMT-054.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-090")]
[Requirement("FR-FMT-091")]
[Requirement("FR-FMT-092")]
[Requirement("FR-FMT-095")]
[Requirement("FR-FMT-096")]
public sealed class LinePropertiesTests
{
    // SHA-256 of the three bytes "abc" (FIPS 180-4 test vector).
    private const string AbcDigest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static readonly string[] s_capNames = ["Round", "Square", "Flat"];

    private static readonly string[] s_compoundNames = ["Single", "Double", "ThickThin", "ThinThick", "Triple"];

    private static readonly string[] s_alignmentNames = ["Center", "Inset"];

    private static readonly string[] s_endTypeNames = ["None", "Triangle", "Stealth", "Diamond", "Oval", "Arrow"];

    private static readonly string[] s_endSizeNames = ["Small", "Medium", "Large"];

    private static ColorSpec Red()
    {
        return ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    }

    private static ColorSpec Blue()
    {
        return ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    }

    private static GradientFill Gradient()
    {
        return Fill.LinearGradient(new Angle(0), new GradientStop(Ratio.Zero, Red()), new GradientStop(Ratio.One, Blue()));
    }

    // ---- Nullable members (FR-FMT-090) ----

    [TestMethod]
    public void NewLine_DeclaresNothing()
    {
        var line = new LineProperties();

        Assert.IsNull(line.Width);
        Assert.IsNull(line.Cap);
        Assert.IsNull(line.Compound);
        Assert.IsNull(line.Alignment);
        Assert.IsNull(line.Fill);
        Assert.IsNull(line.Join);
        Assert.IsNull(line.Head);
        Assert.IsNull(line.Tail);
    }

    [TestMethod]
    public void Line_KeepsEveryDeclaredMember()
    {
        var head = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Small);
        var tail = new LineEnd(LineEndType.Oval);
        SolidFill fill = Fill.Solid(Red());
        MiterJoin join = LineJoin.Miter(new Ratio(800_000));

        var line = new LineProperties(new Length(38_100), LineCap.Square, CompoundLine.ThickThin, PenAlignment.Inset, fill, null, join, head, tail);

        Assert.AreEqual(new Length(38_100), line.Width);
        Assert.AreEqual(LineCap.Square, line.Cap);
        Assert.AreEqual(CompoundLine.ThickThin, line.Compound);
        Assert.AreEqual(PenAlignment.Inset, line.Alignment);
        Assert.AreSame(fill, line.Fill);
        Assert.AreSame(join, line.Join);
        Assert.AreSame(head, line.Head);
        Assert.AreSame(tail, line.Tail);
    }

    [TestMethod]
    public void Line_DeclaredNoFill_IsDistinctFromNoDeclaredFill()
    {
        var declaredNone = new LineProperties(fill: Fill.None);
        var declaresNothing = new LineProperties();

        Assert.IsNotNull(declaredNone.Fill);
        Assert.IsNull(declaresNothing.Fill);
        Assert.AreNotEqual(declaredNone, declaresNothing);
    }

    [TestMethod]
    public void Line_DeclaredDefaultValue_IsDistinctFromOmittedValue()
    {
        // Equality is over declared members; a declared default is not an omitted member (semantic comparison is T10.02.07).
        Assert.AreNotEqual(new LineProperties(cap: LineCap.Flat), new LineProperties());
        Assert.AreNotEqual(new LineProperties(width: new Length(9_525)), new LineProperties());
    }

    // ---- Width range (FR-FMT-091) ----

    [TestMethod]
    public void Width_AcceptsTheBoundariesZeroAndMaximum()
    {
        Assert.AreEqual(0L, new LineProperties(width: new Length(0)).Width!.Value.Emu);
        Assert.AreEqual(20_116_800L, new LineProperties(width: new Length(20_116_800)).Width!.Value.Emu);
    }

    [TestMethod]
    public void WidthLimits_AreThoseOfStLineWidth()
    {
        // ST_LineWidth maximum is 1,584 points; one point is 12,700 EMU.
        Assert.AreEqual(1_584L * 12_700L, LineProperties.MaxWidth.Emu);
        Assert.AreEqual(20_116_800L, LineProperties.MaxWidth.Emu);
        Assert.AreEqual(0L, LineProperties.MinWidth.Emu);
    }

    [TestMethod]
    [DataRow(-1L)]
    [DataRow(20_116_801L)]
    [DataRow(long.MinValue)]
    [DataRow(long.MaxValue)]
    public void Width_OutsideTheRange_IsRejectedByTheConstructor(long emu)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties(width: new Length(emu)));
    }

    [TestMethod]
    public void Width_OutsideTheRange_IsRejectedByInitAndWithExpressions()
    {
        var line = new LineProperties(width: new Length(12_700));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line with { Width = new Length(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line with { Width = new Length(20_116_801) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties { Width = new Length(-635) });
        Assert.AreEqual(new Length(12_700), line.Width);
    }

    [TestMethod]
    public void Width_CanBeRemovedWithANullWithExpression()
    {
        var line = new LineProperties(width: new Length(12_700), cap: LineCap.Round);

        LineProperties changed = line with { Width = null };

        Assert.IsNull(changed.Width);
        Assert.AreEqual(LineCap.Round, changed.Cap);
    }

    // ---- Line fills (FR-FMT-092, invariant 1) ----

    [TestMethod]
    public void Fill_AcceptsNoFillSolidGradientAndPattern()
    {
        Fill[] accepted = [Fill.None, Fill.Solid(Red()), Gradient(), Fill.Pattern(PresetPattern.Percent50, Red(), Blue())];

        foreach (Fill fill in accepted)
        {
            Assert.AreSame(fill, new LineProperties(fill: fill).Fill, fill.GetType().Name);
            Assert.AreSame(fill, (new LineProperties() with { Fill = fill }).Fill, fill.GetType().Name);
        }
    }

    [TestMethod]
    public void Fill_GroupFill_IsRejectedWithArgumentException()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new LineProperties(fill: Fill.Group));
        Assert.ThrowsExactly<ArgumentException>(() => new LineProperties() with { Fill = Fill.Group });
    }

    [TestMethod]
    public void Fill_PictureFill_IsRejectedWithArgumentException()
    {
        PictureFill picture = Fill.Picture(new ImageReference(BlobId.Parse(AbcDigest)));

        Assert.ThrowsExactly<ArgumentException>(() => new LineProperties(fill: picture));
        Assert.ThrowsExactly<ArgumentException>(() => new LineProperties() with { Fill = picture });
    }

    [TestMethod]
    public void Fill_RejectedValue_LeavesTheLineUnchanged()
    {
        var line = LineProperties.Solid(Red(), new Length(12_700));

        Assert.ThrowsExactly<ArgumentException>(() => line with { Fill = Fill.Group });

        Assert.AreEqual(Fill.Solid(Red()), line.Fill);
    }

    // ---- Enumerations (SR-FMT-050, SR-FMT-054) ----

    [TestMethod]
    public void Enumerations_HaveTheSchemaMembersInSchemaOrder()
    {
        CollectionAssert.AreEqual(s_capNames, Enum.GetNames<LineCap>());
        CollectionAssert.AreEqual(s_compoundNames, Enum.GetNames<CompoundLine>());
        CollectionAssert.AreEqual(s_alignmentNames, Enum.GetNames<PenAlignment>());
        CollectionAssert.AreEqual(s_endTypeNames, Enum.GetNames<LineEndType>());
        CollectionAssert.AreEqual(s_endSizeNames, Enum.GetNames<LineEndSize>());
    }

    [TestMethod]
    public void Enumerations_StartAtZero()
    {
        Assert.AreEqual(0, (int)LineCap.Round);
        Assert.AreEqual(0, (int)CompoundLine.Single);
        Assert.AreEqual(0, (int)PenAlignment.Center);
        Assert.AreEqual(0, (int)LineEndType.None);
        Assert.AreEqual(0, (int)LineEndSize.Small);
    }

    [TestMethod]
    public void UndefinedEnumerationValues_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties(cap: (LineCap)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties(compound: (CompoundLine)5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties(alignment: (PenAlignment)2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties() with { Cap = (LineCap)(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties() with { Compound = (CompoundLine)99 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineProperties() with { Alignment = (PenAlignment)7 });
    }

    // ---- Joins (FR-FMT-095) ----

    [TestMethod]
    public void Joins_OfTheSameKind_AreEqual()
    {
        Assert.AreEqual(new RoundJoin(), LineJoin.Round);
        Assert.AreEqual(new BevelJoin(), LineJoin.Bevel);
        Assert.AreEqual(new MiterJoin(new Ratio(300_000)), LineJoin.Miter(new Ratio(300_000)));
        Assert.AreEqual(new MiterJoin(), LineJoin.Miter());
        Assert.AreEqual(new MiterJoin(new Ratio(300_000)).GetHashCode(), new MiterJoin(new Ratio(300_000)).GetHashCode());
    }

    [TestMethod]
    public void Joins_OfDifferentKindsOrLimits_AreNotEqual()
    {
        LineJoin[] all = [LineJoin.Round, LineJoin.Bevel, LineJoin.Miter(), LineJoin.Miter(new Ratio(800_000)), LineJoin.Miter(new Ratio(0))];

        for (int i = 0; i < all.Length; i++)
        {
            for (int j = 0; j < all.Length; j++)
            {
                Assert.AreEqual(i == j, all[i].Equals(all[j]), $"{i} vs {j}");
            }
        }
    }

    [TestMethod]
    public void MiterJoin_WithoutLimit_DeclaresNone()
    {
        Assert.IsNull(new MiterJoin().Limit);
        Assert.IsNull(LineJoin.Miter().Limit);
    }

    [TestMethod]
    public void MiterJoin_AcceptsZeroAndLargeLimits()
    {
        Assert.AreEqual(0, new MiterJoin(new Ratio(0)).Limit!.Value.Units);
        Assert.AreEqual(int.MaxValue, new MiterJoin(new Ratio(int.MaxValue)).Limit!.Value.Units);
    }

    [TestMethod]
    public void MiterJoin_NegativeLimit_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MiterJoin(new Ratio(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LineJoin.Miter(new Ratio(-100_000)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MiterJoin(new Ratio(1)) with { Limit = new Ratio(-5) });
    }

    // ---- Line ends (FR-FMT-096) ----

    [TestMethod]
    public void LineEnd_HoldsTypeWidthAndLength()
    {
        var end = new LineEnd(LineEndType.Stealth, LineEndSize.Small, LineEndSize.Large);

        Assert.AreEqual(LineEndType.Stealth, end.Type);
        Assert.AreEqual(LineEndSize.Small, end.Width);
        Assert.AreEqual(LineEndSize.Large, end.Length);

        (LineEndType type, LineEndSize? width, LineEndSize? length) = end;
        Assert.AreEqual(LineEndType.Stealth, type);
        Assert.AreEqual(LineEndSize.Small, width);
        Assert.AreEqual(LineEndSize.Large, length);
    }

    [TestMethod]
    public void LineEnd_WithoutSizes_DeclaresNone()
    {
        var end = new LineEnd(LineEndType.Arrow);

        Assert.IsNull(end.Width);
        Assert.IsNull(end.Length);
    }

    [TestMethod]
    public void LineEnd_HasValueEquality()
    {
        var a = new LineEnd(LineEndType.Diamond, LineEndSize.Medium, null);

        Assert.AreEqual(a, new LineEnd(LineEndType.Diamond, LineEndSize.Medium, null));
        Assert.AreEqual(a.GetHashCode(), new LineEnd(LineEndType.Diamond, LineEndSize.Medium, null).GetHashCode());
        Assert.AreNotEqual(a, new LineEnd(LineEndType.Diamond, LineEndSize.Large, null));
        Assert.AreNotEqual(a, new LineEnd(LineEndType.Diamond, LineEndSize.Medium, LineEndSize.Medium));
        Assert.AreNotEqual(a, new LineEnd(LineEndType.Oval, LineEndSize.Medium, null));
    }

    [TestMethod]
    public void LineEnd_UndefinedMembers_AreRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd((LineEndType)6));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd(LineEndType.None, (LineEndSize)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd(LineEndType.None, null, (LineEndSize)(-1)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd(LineEndType.Oval) with { Type = (LineEndType)42 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd(LineEndType.Oval) with { Width = (LineEndSize)9 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new LineEnd(LineEndType.Oval) with { Length = (LineEndSize)9 });
    }

    // ---- Value equality and helpers ----

    [TestMethod]
    public void Lines_OfEqualMembers_AreEqualWithEqualHashCodes()
    {
        LineProperties a = Full();
        LineProperties b = Full();

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.AreNotEqual(a, a with { Tail = new LineEnd(LineEndType.Arrow) });
        Assert.AreNotEqual(a, a with { Join = LineJoin.Bevel });
        Assert.AreNotEqual(a, a with { Fill = Fill.Solid(Blue()) });
    }

    [TestMethod]
    public void Solid_DeclaresOnlyColorAndWidth()
    {
        var line = LineProperties.Solid(Red(), new Length(25_400));

        Assert.AreEqual(new LineProperties(width: new Length(25_400), fill: Fill.Solid(Red())), line);
        Assert.IsNull(line.Cap);
        Assert.IsNull(line.Join);
    }

    [TestMethod]
    public void Solid_RejectsAnOutOfRangeWidthAndANullColor()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LineProperties.Solid(Red(), new Length(-1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => LineProperties.Solid(null!, new Length(1)));
    }

    [TestMethod]
    public void With_ReplacesOnlyTheGivenMembers()
    {
        LineProperties line = Full();

        LineProperties changed = line.With(width: new Length(6_350), color: Blue(), cap: LineCap.Flat);

        Assert.AreEqual(new Length(6_350), changed.Width);
        Assert.AreEqual(Fill.Solid(Blue()), changed.Fill);
        Assert.AreEqual(LineCap.Flat, changed.Cap);
        Assert.AreEqual(line.Compound, changed.Compound);
        Assert.AreEqual(line.Alignment, changed.Alignment);
        Assert.AreEqual(line.Join, changed.Join);
        Assert.AreEqual(line.Head, changed.Head);
        Assert.AreEqual(line.Tail, changed.Tail);
        Assert.AreEqual(new Length(38_100), line.Width);
    }

    [TestMethod]
    public void With_WithoutArguments_KeepsEverything()
    {
        LineProperties line = Full();

        Assert.AreEqual(line, line.With());
    }

    [TestMethod]
    public void With_KeepsAGradientFillWhenNoColorIsGiven_AndRejectsAnInvalidWidth()
    {
        LineProperties line = new(fill: Gradient());

        Assert.AreSame(line.Fill, line.With(cap: LineCap.Round).Fill);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => line.With(width: new Length(20_116_801)));
    }

    [TestMethod]
    public void Deconstruct_ReturnsTheMembersInConstructorOrder()
    {
        LineProperties line = Full();

        (Length? width, LineCap? cap, CompoundLine? compound, PenAlignment? alignment, Fill? fill, LineDash? dash, LineJoin? join, LineEnd? head, LineEnd? tail, LineSketch? _) = line;

        Assert.AreEqual(line.Width, width);
        Assert.AreEqual(line.Cap, cap);
        Assert.AreEqual(line.Compound, compound);
        Assert.AreEqual(line.Alignment, alignment);
        Assert.AreEqual(line.Fill, fill);
        Assert.AreEqual(line.Dash, dash);
        Assert.AreEqual(line.Join, join);
        Assert.AreEqual(line.Head, head);
        Assert.AreEqual(line.Tail, tail);
    }

    private static LineProperties Full()
    {
        return new LineProperties(
            new Length(38_100),
            LineCap.Round,
            CompoundLine.Double,
            PenAlignment.Center,
            Fill.Solid(Red()),
            LineDash.Preset(PresetLineDash.Dash),
            LineJoin.Miter(new Ratio(800_000)),
            new LineEnd(LineEndType.Triangle, LineEndSize.Medium, LineEndSize.Medium),
            new LineEnd(LineEndType.Oval, LineEndSize.Large, LineEndSize.Small));
    }
}
