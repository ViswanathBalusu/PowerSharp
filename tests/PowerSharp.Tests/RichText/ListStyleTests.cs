// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of <see cref="ListStyle"/> and <see cref="MasterTextStyles"/> (T11.01.07, FR-TXT-110, FR-TXT-111, FR-TXT-113,
/// FR-TXT-114, FR-TXT-115): level creation and clearing, the default level, <c>IsEmpty</c>, ownership, versioning, the
/// layout-dirty flag of the containing body and the construction of the master text styles.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-110")]
[Requirement("FR-TXT-111")]
[Requirement("FR-TXT-113")]
[Requirement("FR-TXT-114")]
[Requirement("FR-TXT-115")]
public sealed class ListStyleTests
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static (Presentation Presentation, ListStyle Style) Attached()
    {
        var presentation = new Presentation();
        var style = new ListStyle();
        style.AttachTo(presentation);
        return (presentation, style);
    }

    // ---- Construction ----

    [TestMethod]
    public void NewListStyle_DeclaresNothing()
    {
        var style = new ListStyle();

        Assert.IsTrue(style.IsEmpty);
        Assert.IsNull(style.DefaultLevel);
        for (int level = 0; level < 9; level++)
        {
            Assert.IsNull(style.GetLevel(level), "Level " + level.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void NewTextBody_HasAnEmptyOwnedListStyle()
    {
        var body = new TextBody();

        Assert.IsNotNull(body.ListStyle);
        Assert.IsTrue(body.ListStyle.IsEmpty);
        Assert.AreSame(body, body.ListStyle.Parent);
        Assert.IsFalse(body.IsLayoutDirty);
    }

    // ---- Levels ----

    [TestMethod]
    public void GetOrCreateLevel_CreatesAnEmptyOwnedSet_AndReturnsItAgain()
    {
        var style = new ListStyle();

        ParagraphProperties created = style.GetOrCreateLevel(3);

        Assert.AreSame(style, created.Parent);
        Assert.AreSame(created, style.GetLevel(3));
        Assert.AreSame(created, style.GetOrCreateLevel(3));
        Assert.IsNull(created.Alignment);
        Assert.IsNull(created.MarginLeft);
        Assert.IsNull(created.Bullet);
        Assert.IsNull(created.DefaultRunProperties.Size);
        Assert.IsNull(style.GetLevel(2));
        Assert.IsNull(style.GetLevel(4));
    }

    [TestMethod]
    public void EveryLevelFromZeroToEight_HasItsOwnSet()
    {
        var style = new ListStyle();

        var sets = new ParagraphProperties[9];
        for (int level = 0; level < 9; level++)
        {
            sets[level] = style.GetOrCreateLevel(level);
        }

        for (int level = 0; level < 9; level++)
        {
            Assert.AreSame(sets[level], style.GetLevel(level));
            for (int other = level + 1; other < 9; other++)
            {
                Assert.AreNotSame(sets[level], sets[other]);
            }
        }
    }

    [TestMethod]
    public void LevelAccessors_RejectLevelsOutsideZeroToEight()
    {
        var style = new ListStyle();

        foreach (int level in new[] { -1, 9, int.MinValue, int.MaxValue })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => style.GetLevel(level));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => style.GetOrCreateLevel(level));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => style.ClearLevel(level));
        }

        Assert.IsTrue(style.IsEmpty);
    }

    [TestMethod]
    public void ClearLevel_RemovesAndDetachesTheSet_AndKeepsItsValues()
    {
        var style = new ListStyle();
        ParagraphProperties level = style.GetOrCreateLevel(1);
        level.Alignment = TextAlignment.Center;

        style.ClearLevel(1);

        Assert.IsNull(style.GetLevel(1));
        Assert.IsNull(level.Parent);
        Assert.AreEqual(TextAlignment.Center, level.Alignment);
        Assert.IsTrue(style.IsEmpty);
        Assert.AreNotSame(level, style.GetOrCreateLevel(1));
    }

    [TestMethod]
    public void ClearLevel_OfAnAbsentLevel_ChangesNothing()
    {
        (Presentation presentation, ListStyle style) = Attached();
        style.GetOrCreateLevel(0);
        long version = presentation.Version;

        style.ClearLevel(5);

        Assert.AreEqual(version, presentation.Version);
        Assert.IsFalse(style.IsEmpty);
    }

    [TestMethod]
    public void ALevelDeclaringALevelAttribute_KeepsItAndStaysAtItsPosition()
    {
        var style = new ListStyle();

        style.GetOrCreateLevel(2).Level = 7;

        Assert.AreEqual(7, style.GetLevel(2)!.Level);
        Assert.IsNull(style.GetLevel(7));
        Assert.IsNull(style.GetLevel(6));
    }

    // ---- Default level ----

    [TestMethod]
    public void DefaultLevel_IsCreatedAndClearedApartFromTheNineLevels()
    {
        var style = new ListStyle();

        ParagraphProperties created = style.GetOrCreateDefaultLevel();

        Assert.AreSame(created, style.DefaultLevel);
        Assert.AreSame(created, style.GetOrCreateDefaultLevel());
        Assert.AreSame(style, created.Parent);
        Assert.IsFalse(style.IsEmpty);
        for (int level = 0; level < 9; level++)
        {
            Assert.IsNull(style.GetLevel(level));
        }

        style.ClearDefaultLevel();

        Assert.IsNull(style.DefaultLevel);
        Assert.IsNull(created.Parent);
        Assert.IsTrue(style.IsEmpty);
    }

    [TestMethod]
    public void ClearLevel_LeavesTheDefaultLevel_AndTheOtherWayRound()
    {
        var style = new ListStyle();
        ParagraphProperties defaults = style.GetOrCreateDefaultLevel();
        style.GetOrCreateLevel(0);

        style.ClearLevel(0);

        Assert.AreSame(defaults, style.DefaultLevel);
        Assert.IsFalse(style.IsEmpty);

        style.GetOrCreateLevel(8);
        style.ClearDefaultLevel();

        Assert.IsNotNull(style.GetLevel(8));
        Assert.IsFalse(style.IsEmpty);
    }

    // ---- IsEmpty ----

    [TestMethod]
    public void IsEmpty_IsFalseWhileAnyLevelOrPreservedContentIsHeld()
    {
        var style = new ListStyle();
        Assert.IsTrue(style.IsEmpty);

        style.GetOrCreateLevel(8);
        Assert.IsFalse(style.IsEmpty);

        style.ClearLevel(8);
        Assert.IsTrue(style.IsEmpty);

        style.Preserved.Add(Extension());
        Assert.IsFalse(style.IsEmpty);
    }

    // ---- Versioning and layout ----

    [TestMethod]
    public void CreatingAndClearingALevel_EachRecordOneMutation_AndRepeatingRecordsNone()
    {
        (Presentation presentation, ListStyle style) = Attached();
        long version = presentation.Version;

        style.GetOrCreateLevel(4);
        Assert.AreEqual(version + 1, presentation.Version);

        style.GetOrCreateLevel(4);
        Assert.AreEqual(version + 1, presentation.Version);

        style.GetOrCreateDefaultLevel();
        Assert.AreEqual(version + 2, presentation.Version);

        style.ClearLevel(4);
        Assert.AreEqual(version + 3, presentation.Version);

        style.ClearLevel(4);
        Assert.AreEqual(version + 3, presentation.Version);

        style.ClearDefaultLevel();
        Assert.AreEqual(version + 4, presentation.Version);

        style.ClearDefaultLevel();
        Assert.AreEqual(version + 4, presentation.Version);
    }

    [TestMethod]
    public void ChangingAValueInsideALevel_RecordsOneMutation()
    {
        (Presentation presentation, ListStyle style) = Attached();
        ParagraphProperties level = style.GetOrCreateLevel(0);
        long version = presentation.Version;

        level.Alignment = TextAlignment.Right;

        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    public void ChangesInTheListStyleOfABody_MarkTheBodyLayoutDirty()
    {
        var body = new TextBody();
        body.ListStyle.GetOrCreateLevel(0);
        Assert.IsTrue(body.IsLayoutDirty, "create level");

        body.MarkLayoutClean();
        body.ListStyle.GetOrCreateLevel(0);
        Assert.IsFalse(body.IsLayoutDirty, "existing level");

        body.ListStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Center;
        Assert.IsTrue(body.IsLayoutDirty, "value in level");

        body.MarkLayoutClean();
        body.ListStyle.ClearLevel(7);
        Assert.IsFalse(body.IsLayoutDirty, "absent level");

        body.ListStyle.ClearLevel(0);
        Assert.IsTrue(body.IsLayoutDirty, "clear level");

        body.MarkLayoutClean();
        body.ListStyle.GetOrCreateDefaultLevel();
        Assert.IsTrue(body.IsLayoutDirty, "create default");

        body.MarkLayoutClean();
        body.ListStyle.ClearDefaultLevel();
        Assert.IsTrue(body.IsLayoutDirty, "clear default");
    }

    [TestMethod]
    public void AListStyleOutsideABody_MarksNothing()
    {
        var style = new ListStyle();

        style.GetOrCreateLevel(0).Alignment = TextAlignment.Left;
        style.ClearLevel(0);

        Assert.IsTrue(style.IsEmpty);
    }

    // ---- MasterTextStyles ----

    [TestMethod]
    public void NewMasterTextStyles_HoldThreeDistinctOwnedEmptyListStyles()
    {
        var styles = new MasterTextStyles();

        Assert.IsNotNull(styles.Title);
        Assert.IsNotNull(styles.Body);
        Assert.IsNotNull(styles.Other);
        Assert.AreNotSame(styles.Title, styles.Body);
        Assert.AreNotSame(styles.Title, styles.Other);
        Assert.AreNotSame(styles.Body, styles.Other);
        foreach (ListStyle style in new[] { styles.Title, styles.Body, styles.Other })
        {
            Assert.AreSame(styles, style.Parent);
            Assert.IsTrue(style.IsEmpty);
        }

    }

    [TestMethod]
    public void MasterTextStyles_StylesAreEditedIndependently_AndVersioned()
    {
        var presentation = new Presentation();
        var styles = new MasterTextStyles();
        styles.AttachTo(presentation);
        long version = presentation.Version;

        styles.Body.GetOrCreateLevel(0).Alignment = TextAlignment.Justify;

        Assert.AreEqual(version + 2, presentation.Version);
        Assert.IsFalse(styles.Body.IsEmpty);
        Assert.IsTrue(styles.Title.IsEmpty);
        Assert.IsTrue(styles.Other.IsEmpty);
        Assert.AreSame(presentation, styles.Body.GetLevel(0)!.Presentation);
    }

    private static PreservedPayload Extension()
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), MainNamespace, "extLst", "<a:extLst xmlns:a=\"" + MainNamespace + "\"/>", "a");
    }
}
