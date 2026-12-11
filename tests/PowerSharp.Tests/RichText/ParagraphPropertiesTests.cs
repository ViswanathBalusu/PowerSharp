// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the paragraph properties: nullable declared values, level and margin ranges, spacing in both forms, tab stops and
/// the four independent bullet groups (T11.01.05, FR-TXT-040 to FR-TXT-049, FR-TXT-060 to FR-TXT-064, SR-TXT-052, SR-TXT-053).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-040")]
[Requirement("FR-TXT-041")]
[Requirement("FR-TXT-042")]
[Requirement("FR-TXT-043")]
[Requirement("FR-TXT-044")]
[Requirement("FR-TXT-045")]
[Requirement("FR-TXT-046")]
[Requirement("FR-TXT-047")]
[Requirement("FR-TXT-048")]
[Requirement("FR-TXT-049")]
[Requirement("FR-TXT-060")]
public sealed class ParagraphPropertiesTests
{
    private static TabStop Tab(long emu, TabAlignment alignment = TabAlignment.Left)
    {
        return new TabStop(new Length(emu), alignment);
    }

    [TestMethod]
    public void NewProperties_DeclareNothingAndHaveDefaultRunProperties()
    {
        var properties = new ParagraphProperties();

        Assert.IsNull(properties.Level);
        Assert.IsNull(properties.MarginLeft);
        Assert.IsNull(properties.MarginRight);
        Assert.IsNull(properties.Indent);
        Assert.IsNull(properties.Alignment);
        Assert.IsNull(properties.AlignmentRawToken);
        Assert.IsNull(properties.DefaultTabSize);
        Assert.IsNull(properties.RightToLeft);
        Assert.IsNull(properties.EastAsianLineBreak);
        Assert.IsNull(properties.LatinLineBreak);
        Assert.IsNull(properties.HangingPunctuation);
        Assert.IsNull(properties.FontAlignment);
        Assert.IsNull(properties.FontAlignmentRawToken);
        Assert.IsNull(properties.LineSpacing);
        Assert.IsNull(properties.SpaceBefore);
        Assert.IsNull(properties.SpaceAfter);
        Assert.IsNull(properties.BulletColor);
        Assert.IsNull(properties.BulletSize);
        Assert.IsNull(properties.BulletFont);
        Assert.IsNull(properties.Bullet);
        Assert.IsNull(properties.TabStops);
        Assert.IsNotNull(properties.DefaultRunProperties);
        Assert.AreSame(properties, properties.DefaultRunProperties.Parent);
    }

    [TestMethod]
    [DataRow(-1, true)]
    [DataRow(0, false)]
    [DataRow(8, false)]
    [DataRow(9, true)]
    public void Level_AcceptsZeroToEight(int level, bool throws)
    {
        var properties = new ParagraphProperties();

        if (throws)
        {
            ArgumentOutOfRangeException ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Level = level);
            Assert.AreEqual("value", ex.ParamName);
            Assert.IsNull(properties.Level);
        }
        else
        {
            properties.Level = level;
            Assert.AreEqual(level, properties.Level);
        }
    }

    [TestMethod]
    public void Margins_AcceptZeroToTheSchemaMaximum()
    {
        var properties = new ParagraphProperties
        {
            MarginLeft = Length.Zero,
            MarginRight = new Length(51_206_400),
        };

        Assert.AreEqual(Length.Zero, properties.MarginLeft);
        Assert.AreEqual(new Length(51_206_400), properties.MarginRight);

        ArgumentOutOfRangeException ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.MarginLeft = new Length(-1));
        Assert.AreEqual("value", ex.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.MarginLeft = new Length(51_206_401));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.MarginRight = new Length(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.MarginRight = new Length(51_206_401));
        Assert.AreEqual(Length.Zero, properties.MarginLeft);
        Assert.AreEqual(new Length(51_206_400), properties.MarginRight);
    }

    [TestMethod]
    public void Indent_AcceptsNegativeAndPositiveWithinTheSchemaRange()
    {
        var properties = new ParagraphProperties { Indent = new Length(-51_206_400) };
        Assert.AreEqual(new Length(-51_206_400), properties.Indent);

        properties.Indent = new Length(51_206_400);
        Assert.AreEqual(new Length(51_206_400), properties.Indent);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Indent = new Length(-51_206_401));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Indent = new Length(51_206_401));
        Assert.AreEqual(new Length(51_206_400), properties.Indent);
    }

    [TestMethod]
    public void Alignment_HoldsAllSevenSchemaValues()
    {
        var properties = new ParagraphProperties();
        TextAlignment[] schema = Enum.GetValues<TextAlignment>().Where(a => a != TextAlignment.Unknown).ToArray();

        Assert.AreEqual(7, schema.Length);
        foreach (TextAlignment alignment in schema)
        {
            properties.Alignment = alignment;
            Assert.AreEqual(alignment, properties.Alignment);
            Assert.IsNull(properties.AlignmentRawToken);
        }

        properties.Alignment = TextAlignment.ThaiDistributed;
        Assert.AreEqual(TextAlignment.ThaiDistributed, properties.Alignment);
    }

    [TestMethod]
    public void UnknownTokens_KeepTheirRawTokenAndTheSettersRejectTheUnknownMember()
    {
        var properties = new ParagraphProperties();

        properties.SetAlignmentToken("justFuture");
        properties.SetFontAlignmentToken("middle");

        Assert.AreEqual(TextAlignment.Unknown, properties.Alignment);
        Assert.AreEqual("justFuture", properties.AlignmentRawToken);
        Assert.AreEqual(FontAlignment.Unknown, properties.FontAlignment);
        Assert.AreEqual("middle", properties.FontAlignmentRawToken);

        properties.SetAlignmentToken("ctr");
        properties.FontAlignment = FontAlignment.Baseline;

        Assert.AreEqual(TextAlignment.Center, properties.Alignment);
        Assert.IsNull(properties.AlignmentRawToken);
        Assert.AreEqual(FontAlignment.Baseline, properties.FontAlignment);
        Assert.IsNull(properties.FontAlignmentRawToken);

        Assert.ThrowsExactly<ArgumentException>(() => properties.Alignment = TextAlignment.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.FontAlignment = FontAlignment.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Alignment = (TextAlignment)77);
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.SetAlignmentToken(null!));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetAlignmentToken(string.Empty));
        Assert.AreEqual(TextAlignment.Center, properties.Alignment);

        properties.Alignment = null;
        Assert.IsNull(properties.Alignment);
        Assert.IsNull(properties.AlignmentRawToken);
    }

    [TestMethod]
    public void Spacing_KeepsTheDeclaredFormForEachOfTheThreeProperties()
    {
        var properties = new ParagraphProperties
        {
            LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90)),
            SpaceBefore = TextSpacing.FromPoints(Length.FromPoints(12)),
            SpaceAfter = TextSpacing.FromPercent(Ratio.Zero),
        };

        Assert.AreEqual(TextSpacingUnit.Percent, properties.LineSpacing!.Value.Unit);
        Assert.AreEqual(Ratio.FromPercent(90), properties.LineSpacing.Value.Percent);
        Assert.AreEqual(TextSpacingUnit.Points, properties.SpaceBefore!.Value.Unit);
        Assert.AreEqual(Length.FromPoints(12), properties.SpaceBefore.Value.Points);
        Assert.AreEqual(TextSpacingUnit.Percent, properties.SpaceAfter!.Value.Unit);
        Assert.AreNotEqual(TextSpacing.FromPercent(Ratio.Zero), TextSpacing.FromPoints(Length.Zero));

        properties.LineSpacing = null;
        Assert.IsNull(properties.LineSpacing);
    }

    [TestMethod]
    public void DefaultTabSize_AcceptsZeroAndMoreAndRejectsNegative()
    {
        var properties = new ParagraphProperties { DefaultTabSize = new Length(914_400) };
        Assert.AreEqual(new Length(914_400), properties.DefaultTabSize);

        ArgumentOutOfRangeException ex = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.DefaultTabSize = new Length(-1));
        Assert.AreEqual("value", ex.ParamName);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.DefaultTabSize = new Length(int.MaxValue + 1L));
        Assert.AreEqual(new Length(914_400), properties.DefaultTabSize);
    }

    [TestMethod]
    public void LoadDefaultTabSize_KeepsNegativeValuesOfAFile()
    {
        var properties = new ParagraphProperties();

        properties.LoadDefaultTabSize(new Length(-914_400));

        Assert.AreEqual(new Length(-914_400), properties.DefaultTabSize);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.LoadDefaultTabSize(new Length(int.MinValue - 1L)));
    }

    [TestMethod]
    public void Booleans_KeepFalseDifferentFromUndeclared()
    {
        var properties = new ParagraphProperties
        {
            RightToLeft = false,
            EastAsianLineBreak = false,
            LatinLineBreak = true,
            HangingPunctuation = false,
        };

        Assert.AreEqual(false, properties.RightToLeft);
        Assert.AreEqual(false, properties.EastAsianLineBreak);
        Assert.AreEqual(true, properties.LatinLineBreak);
        Assert.AreEqual(false, properties.HangingPunctuation);
    }

    // ---- Tab stops ----

    [TestMethod]
    public void TabStops_NotDeclaredIsNullAndDeclaredEmptyIsAnEmptyList()
    {
        var properties = new ParagraphProperties();
        Assert.IsNull(properties.TabStops);

        properties.SetTabStops([]);

        Assert.IsNotNull(properties.TabStops);
        Assert.AreEqual(0, properties.TabStops.Count);

        properties.SetTabStops(null);
        Assert.IsNull(properties.TabStops);
    }

    [TestMethod]
    public void SetTabStops_SortsByPosition()
    {
        var properties = new ParagraphProperties();

        properties.SetTabStops([Tab(300), Tab(100, TabAlignment.Right), Tab(200, TabAlignment.Decimal)]);

        Assert.AreEqual(3, properties.TabStops!.Count);
        Assert.AreEqual(Tab(100, TabAlignment.Right), properties.TabStops[0]);
        Assert.AreEqual(Tab(200, TabAlignment.Decimal), properties.TabStops[1]);
        Assert.AreEqual(Tab(300), properties.TabStops[2]);
    }

    [TestMethod]
    public void SetTabStops_DropsDuplicatePositionsAndTheLastOneWins()
    {
        var properties = new ParagraphProperties();

        properties.SetTabStops([Tab(100), Tab(50), Tab(100, TabAlignment.Center), Tab(100, TabAlignment.Right)]);

        Assert.AreEqual(2, properties.TabStops!.Count);
        Assert.AreEqual(Tab(50), properties.TabStops[0]);
        Assert.AreEqual(Tab(100, TabAlignment.Right), properties.TabStops[1]);
    }

    [TestMethod]
    public void AddTabStop_DeclaresTheListKeepsItSortedAndReplacesTheSamePosition()
    {
        var properties = new ParagraphProperties();

        properties.AddTabStop(Tab(200));
        properties.AddTabStop(Tab(100));
        properties.AddTabStop(Tab(300));
        properties.AddTabStop(Tab(200, TabAlignment.Center));

        Assert.AreEqual(3, properties.TabStops!.Count);
        Assert.AreEqual(Tab(100), properties.TabStops[0]);
        Assert.AreEqual(Tab(200, TabAlignment.Center), properties.TabStops[1]);
        Assert.AreEqual(Tab(300), properties.TabStops[2]);
    }

    [TestMethod]
    public void TabStops_AtMostThirtyTwoAreAccepted()
    {
        var properties = new ParagraphProperties();
        for (int i = 0; i < 32; i++)
        {
            properties.AddTabStop(Tab(i * 100));
        }

        Assert.AreEqual(32, properties.TabStops!.Count);

        ArgumentException ex = Assert.ThrowsExactly<ArgumentException>(() => properties.AddTabStop(Tab(5_000)));
        Assert.AreEqual("tabStop", ex.ParamName);
        Assert.AreEqual(32, properties.TabStops.Count);

        // Replacing the tab stop at a position needs no 33rd place.
        properties.AddTabStop(Tab(100, TabAlignment.Right));
        Assert.AreEqual(32, properties.TabStops.Count);
        Assert.AreEqual(Tab(100, TabAlignment.Right), properties.TabStops[1]);

        var other = new ParagraphProperties();
        ArgumentException setEx = Assert.ThrowsExactly<ArgumentException>(() => other.SetTabStops(Enumerable.Range(0, 33).Select(i => Tab(i))));
        Assert.AreEqual("tabStops", setEx.ParamName);
        Assert.IsNull(other.TabStops);

        // Duplicates of one position count once.
        other.SetTabStops(Enumerable.Range(0, 33).Select(i => Tab(i % 32)));
        Assert.AreEqual(32, other.TabStops!.Count);
    }

    [TestMethod]
    public void RemoveTabStop_RemovesByPositionAndKeepsTheEmptyListDeclared()
    {
        var properties = new ParagraphProperties();
        Assert.IsFalse(properties.RemoveTabStop(new Length(100)));
        Assert.IsNull(properties.TabStops);

        properties.SetTabStops([Tab(100), Tab(200)]);

        Assert.IsFalse(properties.RemoveTabStop(new Length(150)));
        Assert.IsTrue(properties.RemoveTabStop(new Length(100)));
        Assert.AreEqual(1, properties.TabStops!.Count);
        Assert.IsTrue(properties.RemoveTabStop(new Length(200)));
        Assert.IsNotNull(properties.TabStops);
        Assert.AreEqual(0, properties.TabStops.Count);
    }

    [TestMethod]
    public void TabStops_ReadSnapshotDoesNotChangeWhenTheListChanges()
    {
        var properties = new ParagraphProperties();
        properties.SetTabStops([Tab(100)]);
        IReadOnlyList<TabStop> snapshot = properties.TabStops!;

        properties.AddTabStop(Tab(200));

        Assert.AreEqual(1, snapshot.Count);
        Assert.AreEqual(2, properties.TabStops!.Count);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = snapshot[1]);
        Assert.AreEqual(Tab(100), snapshot.Single());
    }

    [TestMethod]
    public void TabStops_KeepTheRawTokenOfAnUnknownAlignment()
    {
        var properties = new ParagraphProperties();
        var odd = new TabStop(new Length(10), TabAlignment.Unknown, "bar");

        properties.AddTabStop(odd);
        properties.AddTabStop(Tab(5));

        Assert.AreEqual("bar", properties.TabStops![1].RawToken);
        Assert.AreEqual(TabAlignment.Unknown, properties.TabStops[1].Alignment);
    }

    [TestMethod]
    public void LoadTabStops_KeepsTheDeclaredOrderDuplicatesAndMoreThanThirtyTwo()
    {
        var properties = new ParagraphProperties();
        TabStop[] declared = Enumerable.Range(0, 40).Select(i => Tab(1_000 - (i % 20) * 10)).ToArray();

        properties.LoadTabStops(declared);

        Assert.AreEqual(40, properties.TabStops!.Count);
        CollectionAssert.AreEqual(declared, properties.TabStops.ToArray());

        properties.AddTabStop(Tab(5));

        Assert.AreEqual(21, properties.TabStops.Count);
        Assert.AreEqual(Tab(5), properties.TabStops[0]);

        properties.LoadTabStops([]);
        Assert.AreEqual(0, properties.TabStops.Count);
        properties.LoadTabStops(null);
        Assert.IsNull(properties.TabStops);
    }

    // ---- Bullets ----

    [TestMethod]
    public void BulletGroups_AreIndependentOfEachOther()
    {
        var properties = new ParagraphProperties();

        properties.BulletColor = new BulletColor.FollowText();
        Assert.IsNull(properties.BulletSize);
        Assert.IsNull(properties.BulletFont);
        Assert.IsNull(properties.Bullet);

        properties.Bullet = new Bullet.Character("•");
        Assert.IsInstanceOfType<BulletColor.FollowText>(properties.BulletColor);
        Assert.IsNull(properties.BulletSize);
        Assert.IsNull(properties.BulletFont);

        properties.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        properties.BulletFont = new BulletTypeface.Explicit(new TextFont("Wingdings"));

        properties.Bullet = new Bullet.None();
        properties.BulletColor = null;

        Assert.IsInstanceOfType<Bullet.None>(properties.Bullet);
        Assert.IsNull(properties.BulletColor);
        Assert.AreEqual(new BulletSize.Percent(Ratio.FromPercent(80)), properties.BulletSize);
        Assert.AreEqual(new TextFont("Wingdings"), ((BulletTypeface.Explicit)properties.BulletFont!).Font);

        properties.Bullet = null;
        Assert.IsNull(properties.Bullet);
        Assert.IsNotNull(properties.BulletSize);
        Assert.IsNotNull(properties.BulletFont);
    }

    [TestMethod]
    public void Bullet_HoldsEveryGroupValue()
    {
        var properties = new ParagraphProperties
        {
            Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 4),
            BulletSize = new BulletSize.Points(Length.FromPoints(20)),
            BulletColor = new BulletColor.Explicit(ColorSpec.FromSrgb(0x11, 0x22, 0x33)),
            BulletFont = new BulletTypeface.FollowText(),
        };

        var number = (Bullet.AutoNumber)properties.Bullet!;
        Assert.AreEqual(AutoNumberScheme.RomanUcPeriod, number.Scheme);
        Assert.AreEqual(4, number.StartAt);
        Assert.AreEqual(Length.FromPoints(20), ((BulletSize.Points)properties.BulletSize!).Value);
        Assert.IsInstanceOfType<BulletColor.Explicit>(properties.BulletColor);
        Assert.IsInstanceOfType<BulletTypeface.FollowText>(properties.BulletFont);
    }

    // ---- Versioning ----

    [TestMethod]
    public void Setters_RecordOneMutationEachAndIgnoreEqualValues()
    {
        var presentation = new Presentation();
        var properties = new ParagraphProperties();
        properties.AttachTo(presentation);
        long version = presentation.Version;

        properties.Level = 1;
        properties.Level = 1;
        properties.Alignment = TextAlignment.Right;
        properties.SetAlignmentToken("weird");
        properties.SetAlignmentToken("weird");
        properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(120));
        properties.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(120));
        properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        properties.SetTabStops([Tab(1), Tab(2)]);
        properties.SetTabStops([Tab(2), Tab(1)]);
        properties.AddTabStop(Tab(1));
        properties.AddTabStop(Tab(3));
        properties.RemoveTabStop(new Length(3));
        properties.RemoveTabStop(new Length(3));
        properties.SetTabStops(null);
        properties.SetTabStops(null);

        Assert.AreEqual(version + 9, presentation.Version);

        long before = presentation.Version;
        _ = properties.TabStops;
        _ = properties.Level;
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void FailedSetters_RecordNoMutation()
    {
        var presentation = new Presentation();
        var properties = new ParagraphProperties();
        properties.AttachTo(presentation);
        properties.SetTabStops([Tab(1)]);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Level = 9);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.MarginLeft = new Length(-1));
        Assert.ThrowsExactly<ArgumentException>(() => properties.Alignment = TextAlignment.Unknown);
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetTabStops(Enumerable.Range(0, 33).Select(i => Tab(i))));
        Assert.ThrowsExactly<ArgumentNullException>(() => properties.SetAlignmentToken(null!));

        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(1, properties.TabStops!.Count);
    }

    [TestMethod]
    public void DefaultRunProperties_IsTheSameInstanceForTheLifeOfTheProperties()
    {
        var properties = new ParagraphProperties();

        RunProperties first = properties.DefaultRunProperties;
        properties.Level = 3;

        Assert.AreSame(first, properties.DefaultRunProperties);
    }
}
