// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the lock flags and the flags each shape kind supports (T09.01.06, IR-SHP-005, FR-SHP-041, FR-SHP-045,
/// SR-SHP-030..035).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-005")]
[Requirement("FR-SHP-041")]
[Requirement("FR-SHP-045")]
public sealed class ShapeLockTests
{
    private static readonly Guid s_seed = new("2c7b8d34-0f5e-4a6b-bc19-6a3d5e7f8091");

    private const ShapeLockFlags SpLocks =
        ShapeLockFlags.Grouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio
        | ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditPoints | ShapeLockFlags.AdjustHandles
        | ShapeLockFlags.ChangeArrowheads | ShapeLockFlags.ChangeShapeType | ShapeLockFlags.EditText;

    private const ShapeLockFlags GrpSpLocks =
        ShapeLockFlags.Grouping | ShapeLockFlags.Ungrouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate
        | ShapeLockFlags.AspectRatio | ShapeLockFlags.Move | ShapeLockFlags.Resize;

    private const ShapeLockFlags GraphicFrameLocks =
        ShapeLockFlags.Grouping | ShapeLockFlags.Drilldown | ShapeLockFlags.Select | ShapeLockFlags.AspectRatio
        | ShapeLockFlags.Move | ShapeLockFlags.Resize;

    private const ShapeLockFlags CxnSpLocks =
        ShapeLockFlags.Grouping | ShapeLockFlags.Select | ShapeLockFlags.Rotate | ShapeLockFlags.AspectRatio
        | ShapeLockFlags.Move | ShapeLockFlags.Resize | ShapeLockFlags.EditPoints | ShapeLockFlags.AdjustHandles
        | ShapeLockFlags.ChangeArrowheads | ShapeLockFlags.ChangeShapeType;

    private const ShapeLockFlags PicLocks = CxnSpLocks | ShapeLockFlags.Crop;

    private static ShapeLockFlags Expected(ShapeKind kind)
    {
        return kind switch
        {
            ShapeKind.AutoShape or ShapeKind.TextBox => SpLocks,
            ShapeKind.Group => GrpSpLocks,
            ShapeKind.Connector => CxnSpLocks,
            ShapeKind.Picture or ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed => PicLocks,
            ShapeKind.Ink or ShapeKind.InkActions or ShapeKind.UnknownContentPart => CxnSpLocks,
            ShapeKind.UnknownShape => ShapeLockFlags.None,
            _ => GraphicFrameLocks,
        };
    }

    // ---- The flags ----

    [TestMethod]
    public void ShapeLockFlags_HasTheFourteenFlagsOfSection34WithStableBits()
    {
        (string Name, int Value)[] expected =
        [
            ("None", 0), ("Grouping", 1 << 0), ("Ungrouping", 1 << 1), ("Select", 1 << 2), ("Rotate", 1 << 3),
            ("AspectRatio", 1 << 4), ("Move", 1 << 5), ("Resize", 1 << 6), ("EditPoints", 1 << 7),
            ("AdjustHandles", 1 << 8), ("ChangeArrowheads", 1 << 9), ("ChangeShapeType", 1 << 10), ("EditText", 1 << 11),
            ("Drilldown", 1 << 12), ("Crop", 1 << 13),
        ];

        string[] names = Enum.GetNames<ShapeLockFlags>();
        Assert.HasCount(15, names, "None plus 14 flags");
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Name, names[i]);
            Assert.AreEqual(expected[i].Value, (int)Enum.Parse<ShapeLockFlags>(expected[i].Name));
        }

        Assert.IsTrue(typeof(ShapeLockFlags).IsDefined(typeof(FlagsAttribute), inherit: false));
        int all = 0;
        foreach (ShapeLockFlags flag in Enum.GetValues<ShapeLockFlags>())
        {
            all |= (int)flag;
        }

        Assert.AreEqual((1 << 14) - 1, all);
        Assert.AreEqual(SpLocks | GrpSpLocks | GraphicFrameLocks | PicLocks, (ShapeLockFlags)all);
    }

    // ---- Support matrix (SR-SHP-030..035) ----

    [TestMethod]
    public void SupportedLocks_MatchesTheLockElementOfEveryKind()
    {
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        {
            Assert.AreEqual(Expected(kind), Shape.GetSupportedLocks(kind), kind.ToString());
        }
    }

    [TestMethod]
    public void SupportedLocks_SpLocksSet_HasElevenAttributes()
    {
        // noGrp, noSelect, noRot, noChangeAspect, noMove, noResize, noEditPoints, noAdjustHandles, noChangeArrowheads,
        // noChangeShapeType, noTextEdit (SR-SHP-030).
        Assert.AreEqual(11, int.PopCount((int)Shape.GetSupportedLocks(ShapeKind.AutoShape)));
        Assert.AreEqual(Shape.GetSupportedLocks(ShapeKind.AutoShape), Shape.GetSupportedLocks(ShapeKind.TextBox));
        Assert.AreEqual(7, int.PopCount((int)Shape.GetSupportedLocks(ShapeKind.Group)));
        Assert.AreEqual(6, int.PopCount((int)Shape.GetSupportedLocks(ShapeKind.Table)));
        Assert.AreEqual(10, int.PopCount((int)Shape.GetSupportedLocks(ShapeKind.Connector)));
        Assert.AreEqual(11, int.PopCount((int)Shape.GetSupportedLocks(ShapeKind.Picture)));
    }

    [TestMethod]
    public void SupportedLocks_OnlyGroupsSupportUngroupingOnlyFramesSupportDrilldownOnlyAutoShapesSupportEditText()
    {
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        {
            ShapeLockFlags supported = Shape.GetSupportedLocks(kind);

            Assert.AreEqual(kind == ShapeKind.Group, supported.HasFlag(ShapeLockFlags.Ungrouping), kind + " Ungrouping");
            Assert.AreEqual(
                kind is ShapeKind.Table or ShapeKind.Chart or ShapeKind.SmartArt or ShapeKind.OleObject or ShapeKind.LegacyDiagram
                    or ShapeKind.SlideZoom or ShapeKind.SectionZoom or ShapeKind.SummaryZoom or ShapeKind.Model3D
                    or ShapeKind.UnknownGraphicFrame,
                supported.HasFlag(ShapeLockFlags.Drilldown),
                kind + " Drilldown");
            Assert.AreEqual(kind is ShapeKind.AutoShape or ShapeKind.TextBox, supported.HasFlag(ShapeLockFlags.EditText), kind + " EditText");
        }
    }

    [TestMethod]
    public void SupportedLocks_Crop_IsSupportedOnlyByPictureFramesAndTheirMediaFrames()
    {
        foreach (ShapeKind kind in Enum.GetValues<ShapeKind>())
        {
            bool expected = kind is ShapeKind.Picture or ShapeKind.Audio or ShapeKind.Video or ShapeKind.CameraFeed;

            Assert.AreEqual(expected, Shape.GetSupportedLocks(kind).HasFlag(ShapeLockFlags.Crop), kind.ToString());
        }
    }

    [TestMethod]
    public void SupportedLocks_OfAShape_IsTheSupportOfItsKind()
    {
        var group = new GroupShape();

        Assert.AreEqual(GrpSpLocks, group.SupportedLocks);
        Assert.AreEqual(Shape.GetSupportedLocks(group.Kind), group.SupportedLocks);
    }

    // ---- Locks (IR-SHP-005) ----

    [TestMethod]
    public void Locks_DefaultIsNone_AndSupportedFlagsRoundTrip()
    {
        var group = new GroupShape();
        Assert.AreEqual(ShapeLockFlags.None, group.Locks);

        group.Locks = ShapeLockFlags.Ungrouping | ShapeLockFlags.Move;
        Assert.AreEqual(ShapeLockFlags.Ungrouping | ShapeLockFlags.Move, group.Locks);

        group.Locks = GrpSpLocks;
        Assert.AreEqual(GrpSpLocks, group.Locks);

        group.Locks = ShapeLockFlags.None;
        Assert.AreEqual(ShapeLockFlags.None, group.Locks);
    }

    [TestMethod]
    public void Locks_UnsupportedFlag_ThrowsArgumentExceptionNamingTheFlagAndChangesNothing()
    {
        (Presentation presentation, GroupShape group) = NewVersionedGroup();
        using (presentation)
        {
            group.Locks = ShapeLockFlags.Move;
            long version = presentation.Version;

            ArgumentException crop = Assert.ThrowsExactly<ArgumentException>(() => group.Locks = ShapeLockFlags.Crop);
            StringAssert.Contains(crop.Message, "Crop");

            ArgumentException drill = Assert.ThrowsExactly<ArgumentException>(() => group.Locks = ShapeLockFlags.Move | ShapeLockFlags.Drilldown);
            StringAssert.Contains(drill.Message, "Drilldown");
            Assert.DoesNotContain("Move", drill.Message.Split(';')[0], "Only the unsupported flag is named first.");

            ArgumentException text = Assert.ThrowsExactly<ArgumentException>(() => group.Locks = ShapeLockFlags.EditText | ShapeLockFlags.EditPoints);
            StringAssert.Contains(text.Message, "EditText");
            StringAssert.Contains(text.Message, "EditPoints");

            Assert.AreEqual(ShapeLockFlags.Move, group.Locks);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Locks_UndefinedBit_ThrowsArgumentException()
    {
        var group = new GroupShape();

        Assert.ThrowsExactly<ArgumentException>(() => group.Locks = (ShapeLockFlags)(1 << 20));
        Assert.AreEqual(ShapeLockFlags.None, group.Locks);
    }

    [TestMethod]
    public void Locks_Setter_RaisesTheVersionOnceAndOnlyWhenTheValueDiffers()
    {
        (Presentation presentation, GroupShape group) = NewVersionedGroup();
        using (presentation)
        {
            long version = presentation.Version;

            group.Locks = ShapeLockFlags.Select | ShapeLockFlags.Resize;
            Assert.AreEqual(version + 1, presentation.Version);

            group.Locks = ShapeLockFlags.Select | ShapeLockFlags.Resize;
            Assert.AreEqual(version + 1, presentation.Version);

            group.Locks = ShapeLockFlags.None;
            Assert.AreEqual(version + 2, presentation.Version);
        }
    }

    // ---- The typed API does not enforce locks (FR-SHP-041) ----

    [TestMethod]
    public void TypedApi_DoesNotConsultLocks()
    {
        (Presentation presentation, GroupShape group) = NewVersionedGroup();
        using (presentation)
        {
            group.Locks = GrpSpLocks;
            ShapeTree tree = group.Tree!;

            group.Name = "locked";
            group.IsHidden = true;
            group.BlackWhiteMode = BlackWhiteMode.Black;
            var child = new GroupShape { Id = 9 };
            group.Shapes.AttachLast(child);
            group.Shapes.DetachAt(0);
            tree.Shapes.DetachAt(0);

            Assert.AreEqual("locked", group.Name);
            Assert.IsTrue(group.IsHidden);
            Assert.IsEmpty(tree.Shapes);
            Assert.IsNull(group.Tree);
            Assert.AreEqual(GrpSpLocks, group.Locks, "Removal and edits leave the flags as they were.");
        }
    }

    // ---- Fixtures ----

    private static (Presentation Presentation, GroupShape Group) NewVersionedGroup()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        var group = new GroupShape { Id = 2 };
        tree.Shapes.AttachLast(group);
        return (presentation, group);
    }
}
