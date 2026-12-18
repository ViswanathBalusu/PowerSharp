// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the fill records and shared value types of T10.01.01: the closed <see cref="Fill"/> hierarchy, value equality,
/// sharing between owners, the static helpers, and the <see cref="TileFlip"/> and <see cref="RectAlignment"/> enumerations.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-001")]
[Requirement("IR-FMT-005")]
[Requirement("IR-FMT-006")]
[Requirement("FR-FMT-001")]
[Requirement("FR-FMT-002")]
[Requirement("FR-FMT-003")]
public sealed class FillRecordTests
{
    private static readonly string[] s_tileFlipNames = ["None", "X", "Y", "XY"];

    private static readonly string[] s_alignmentNames = ["TopLeft", "Top", "TopRight", "Left", "Center", "Right", "BottomLeft", "Bottom", "BottomRight"];

    private static readonly int[] s_tileFlipValues = [0, 1, 2, 3];

    private static readonly int[] s_alignmentValues = [0, 1, 2, 3, 4, 5, 6, 7, 8];

    private static ColorSpec Red()
    {
        return ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    }

    // ---- Equality ----

    [TestMethod]
    public void SolidFills_OfEqualColorSpecs_AreEqualWithEqualHashCodes()
    {
        SolidFill a = Fill.Solid(ColorSpec.FromSrgb(0x12, 0x34, 0x56));
        SolidFill b = new(ColorSpec.FromHex("123456"));

        Assert.AreEqual(a, b);
        Assert.IsTrue(a == b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsFalse(ReferenceEquals(a, b));
    }

    [TestMethod]
    public void SolidFills_OfDifferentColors_AreNotEqual()
    {
        Assert.AreNotEqual(Fill.Solid(Red()), Fill.Solid(ColorSpec.FromSrgb(0xFE, 0x00, 0x00)));
        Assert.AreNotEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1)), Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)));
    }

    [TestMethod]
    public void SolidFills_DifferingOnlyInTransforms_AreNotEqual()
    {
        var plain = ColorSpec.FromScheme(SchemeColor.Accent1);
        ColorSpec tinted = plain.AddTransform(ColorTransform.Tint(Ratio.FromPercent(40)));
        ColorSpec tintedAgain = plain.AddTransform(ColorTransform.Tint(Ratio.FromPercent(40)));

        Assert.AreNotEqual(Fill.Solid(plain), Fill.Solid(tinted));
        Assert.AreEqual(Fill.Solid(tinted), Fill.Solid(tintedAgain));
    }

    [TestMethod]
    public void SolidFill_KeepsDeclaredColorSpecWithoutResolvingIt()
    {
        var scheme = ColorSpec.FromScheme(SchemeColor.Accent3);

        SolidFill fill = Fill.Solid(scheme);

        Assert.AreEqual(ColorKind.Scheme, fill.Color.Kind);
        Assert.AreEqual(SchemeColor.Accent3, fill.Color.Scheme);
        Assert.AreEqual(scheme, fill.Color);
    }

    [TestMethod]
    public void DifferentFillKinds_AreNeverEqual()
    {
        Fill[] all = [Fill.None, Fill.Group, Fill.Solid(Red())];

        for (int i = 0; i < all.Length; i++)
        {
            for (int j = 0; j < all.Length; j++)
            {
                Assert.AreEqual(i == j, all[i].Equals(all[j]), $"{all[i]} vs {all[j]}");
            }
        }
    }

    // ---- Sharing and helpers ----

    [TestMethod]
    public void NoneAndGroup_AreSharedInstances_AndEqualToFreshOnes()
    {
        NoFill none = Fill.None;
        GroupFill group = Fill.Group;

        Assert.AreSame(none, Fill.None);
        Assert.AreSame(group, Fill.Group);
        Assert.AreEqual(Fill.None, new NoFill());
        Assert.AreEqual(Fill.Group, new GroupFill());
        Assert.AreEqual(new NoFill().GetHashCode(), Fill.None.GetHashCode());
        Assert.AreEqual(new GroupFill().GetHashCode(), Fill.Group.GetHashCode());
    }

    [TestMethod]
    public void OneFillInstance_CanBeHeldByManyOwnerKinds()
    {
        SolidFill shared = Fill.Solid(Red());
        Fill?[] owners = [shared, shared, shared, shared, shared];

        foreach (Fill? owner in owners)
        {
            Assert.AreSame(shared, owner);
        }

        // Records are immutable: a with-expression makes a new value and leaves the shared one unchanged.
        SolidFill changed = shared with { Color = ColorSpec.FromSrgb(0, 0, 0xFF) };
        Assert.AreNotEqual(shared, changed);
        Assert.AreEqual(Red(), shared.Color);
    }

    [TestMethod]
    public void NullDeclaredFill_MeansInherit_AndIsNotAFillRecord()
    {
        Fill? declared = null;

        Assert.IsNull(declared);
        Assert.IsFalse(Fill.None.Equals(declared));
        Assert.IsFalse(Fill.Group.Equals(declared));
    }

    [TestMethod]
    public void Solid_RejectsNullColor()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Fill.Solid(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new SolidFill(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => Fill.Solid(Red()) with { Color = null! });
    }

    [TestMethod]
    public void SolidFill_Deconstructs()
    {
        ColorSpec color = Red();
        Fill.Solid(color).Deconstruct(out ColorSpec c);

        Assert.AreEqual(color, c);
    }

    [TestMethod]
    public void Switch_OverTheClosedHierarchy_ClassifiesEachKind()
    {
        Assert.AreEqual("none", Describe(Fill.None));
        Assert.AreEqual("group", Describe(Fill.Group));
        Assert.AreEqual("solid", Describe(Fill.Solid(Red())));
    }

    private static string Describe(Fill fill)
    {
        return fill switch
        {
            NoFill => "none",
            GroupFill => "group",
            SolidFill => "solid",
            _ => "other",
        };
    }

    // ---- Enumerations ----

    [TestMethod]
    public void TileFlip_HasTheFourSchemaValuesInOrder()
    {
        CollectionAssert.AreEqual(s_tileFlipNames, Enum.GetNames<TileFlip>());
        CollectionAssert.AreEqual(s_tileFlipValues, Array.ConvertAll(Enum.GetValues<TileFlip>(), v => (int)v));
    }

    [TestMethod]
    public void RectAlignment_HasTheNineSchemaValuesInOrder()
    {
        CollectionAssert.AreEqual(s_alignmentNames, Enum.GetNames<RectAlignment>());
        CollectionAssert.AreEqual(s_alignmentValues, Array.ConvertAll(Enum.GetValues<RectAlignment>(), v => (int)v));
    }
}
