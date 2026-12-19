// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the declared members of T10.26.01 (spec 10 section 3.3, IR-FMT-002, IR-FMT-003): the line, effects, scene 3D and shape 3D of <see cref="ShapeFormat"/> and the effects and scene 3D of <see cref="GroupFormat"/>,
/// their version counting, their rollback, the copy of a formatting, and the use of images in effects.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-002")]
[Requirement("IR-FMT-003")]
public sealed class ShapeFormatMembersTests
{
    private static readonly Guid s_seed = new("4c0e7b1a-6d52-4f39-9b8c-1e2a3d4f5a6b");

    private static (Presentation Presentation, AutoShape Auto, Connector Connector, PictureFrame Picture, GroupShape Group) NewDeck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var auto = new AutoShape();
        var connector = new Connector();
        var picture = new PictureFrame();
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(auto);
        slide.Shapes.Shapes.Add(connector);
        slide.Shapes.Shapes.Add(picture);
        slide.Shapes.Shapes.Add(group);
        return (presentation, auto, connector, picture, group);
    }

    private static LineProperties Line(byte red, double points)
    {
        return LineProperties.Solid(ColorSpec.FromSrgb(red, 0, 0), Length.FromPoints(points));
    }

    private static EffectList Glow(byte red)
    {
        return new EffectList(Glow: new Glow(ColorSpec.FromSrgb(red, 0, 0), Length.FromPoints(4)));
    }

    private static Scene3D Scene(PresetCamera camera)
    {
        return new Scene3D(new Camera3D(camera, null, null, null), new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null), null);
    }

    private static Shape3D Extrusion(double points)
    {
        return new Shape3D(null, Length.FromPoints(points), null, null, null, null, null, null);
    }

    // A PNG header: signature, IHDR and IEND.
    private static byte[] Png(int width)
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(8), 13);
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 4);
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static PreservedPayload Extension(string uri)
    {
        const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            A,
            "ext",
            "<a:ext xmlns:a=\"" + A + "\" uri=\"" + uri + "\"/>",
            prefix: "a",
            extensionUri: uri);
    }

    // ---- declared values ----

    [TestMethod]
    public void NewFormat_DeclaresNoneOfTheMembers()
    {
        var shape = new AutoShape();
        var group = new GroupShape();

        Assert.IsNull(shape.Format.Line);
        Assert.IsNull(shape.Format.Effects);
        Assert.IsNull(shape.Format.Scene3D);
        Assert.IsNull(shape.Format.Shape3D);
        Assert.IsTrue(shape.Format.IsEmpty);
        Assert.IsNull(group.Format.Effects);
        Assert.IsNull(group.Format.Scene3D);
        Assert.IsTrue(group.Format.IsEmpty);
    }

    [TestMethod]
    public void Members_OfEveryKindOfOwner_HoldWhatWasAssigned()
    {
        (Presentation presentation, AutoShape auto, Connector connector, PictureFrame picture, GroupShape group) = NewDeck();
        using (presentation)
        {
            foreach (ShapeFormat format in new[] { auto.Format, connector.Format, picture.Format })
            {
                format.Line = Line(1, 2);
                format.Effects = Glow(3);
                format.Scene3D = Scene(PresetCamera.OrthographicFront);
                format.Shape3D = Extrusion(5);

                Assert.AreEqual(Line(1, 2), format.Line);
                Assert.AreEqual(Glow(3), format.Effects);
                Assert.AreEqual(Scene(PresetCamera.OrthographicFront), format.Scene3D);
                Assert.AreEqual(Extrusion(5), format.Shape3D);
                Assert.IsNull(format.Fill, "The members are independent.");
            }

            group.Format.Effects = Glow(4);
            group.Format.Scene3D = Scene(PresetCamera.PerspectiveFront);
            Assert.AreEqual(Glow(4), group.Format.Effects);
            Assert.AreEqual(Scene(PresetCamera.PerspectiveFront), group.Format.Scene3D);
        }
    }

    [TestMethod]
    public void ExplicitAbsence_IsDistinctFromInheritance()
    {
        var shape = new AutoShape();

        shape.Format.Line = new LineProperties(fill: Fill.None);
        shape.Format.Effects = EffectList.Empty;

        Assert.AreEqual(Fill.None, shape.Format.Line!.Fill);
        Assert.IsNull(shape.Format.Line.Width, "A member that the line does not declare is inherited.");
        Assert.IsNotNull(shape.Format.Effects);
        Assert.IsFalse(shape.Format.IsEmpty);

        shape.Format.Line = null;
        shape.Format.Effects = null;
        Assert.IsTrue(shape.Format.IsEmpty);
    }

    [TestMethod]
    public void EachMember_MakesTheFormatNonEmpty()
    {
        Action<ShapeFormat>[] shapeSetters =
        [
            static format => format.Line = new LineProperties(),
            static format => format.Effects = EffectList.Empty,
            static format => format.Scene3D = Scene(PresetCamera.OrthographicFront),
            static format => format.Shape3D = Extrusion(0),
        ];
        foreach (Action<ShapeFormat> set in shapeSetters)
        {
            var shape = new AutoShape();
            set(shape.Format);
            Assert.IsFalse(shape.Format.IsEmpty);
        }

        Action<GroupFormat>[] groupSetters = [static format => format.Effects = EffectList.Empty, static format => format.Scene3D = Scene(PresetCamera.OrthographicFront)];
        foreach (Action<GroupFormat> set in groupSetters)
        {
            var group = new GroupShape();
            set(group.Format);
            Assert.IsFalse(group.Format.IsEmpty);
        }
    }

    // ---- versions ----

    [TestMethod]
    public void Assignment_RecordsOneVersionPerChange_AndNothingForAnEqualValue()
    {
        (Presentation presentation, AutoShape auto, _, _, GroupShape group) = NewDeck();
        using (presentation)
        {
            (Action First, Action Other, Action Clear)[] members =
            [
                (() => auto.Format.Line = Line(1, 1), () => auto.Format.Line = Line(1, 2), () => auto.Format.Line = null),
                (() => auto.Format.Effects = Glow(1), () => auto.Format.Effects = EffectList.Empty, () => auto.Format.Effects = null),
                (() => auto.Format.Scene3D = Scene(PresetCamera.OrthographicFront), () => auto.Format.Scene3D = Scene(PresetCamera.PerspectiveFront), () => auto.Format.Scene3D = null),
                (() => auto.Format.Shape3D = Extrusion(1), () => auto.Format.Shape3D = Extrusion(2), () => auto.Format.Shape3D = null),
                (() => group.Format.Effects = Glow(1), () => group.Format.Effects = EffectList.Empty, () => group.Format.Effects = null),
                (() => group.Format.Scene3D = Scene(PresetCamera.OrthographicFront), () => group.Format.Scene3D = Scene(PresetCamera.PerspectiveFront), () => group.Format.Scene3D = null),
            ];

            for (int i = 0; i < members.Length; i++)
            {
                long version = presentation.Version;
                members[i].Clear();
                Assert.AreEqual(version, presentation.Version, "Clearing an undeclared member changes nothing: " + i);
                members[i].First();
                Assert.AreEqual(version + 1, presentation.Version, "member " + i);
                members[i].First();
                Assert.AreEqual(version + 1, presentation.Version, "An equal value changes nothing: " + i);
                members[i].Other();
                Assert.AreEqual(version + 2, presentation.Version, "member " + i);
                members[i].Clear();
                Assert.AreEqual(version + 3, presentation.Version, "member " + i);
            }
        }
    }

    // ---- UpdateLine ----

    [TestMethod]
    public void UpdateLine_ReceivesTheDeclaredLine_AndDeclaresTheResultAsOneChange()
    {
        (Presentation presentation, AutoShape auto, _, _, _) = NewDeck();
        using (presentation)
        {
            auto.Format.Line = Line(9, 1);
            long version = presentation.Version;

            auto.Format.UpdateLine(static line => line with { Width = Length.FromPoints(3) });

            Assert.AreEqual(Line(9, 3), auto.Format.Line);
            Assert.AreEqual(version + 1, presentation.Version);

            auto.Format.UpdateLine(static line => line);
            Assert.AreEqual(version + 1, presentation.Version, "The same line changes nothing.");
        }
    }

    [TestMethod]
    public void UpdateLine_OfAShapeWithoutALine_StartsFromALineThatDeclaresNothing()
    {
        var shape = new AutoShape();
        LineProperties? seen = null;

        shape.Format.UpdateLine(line =>
        {
            seen = line;
            return line with { Width = Length.FromPoints(2) };
        });

        Assert.AreEqual(new LineProperties(), seen);
        Assert.AreEqual(new LineProperties(width: Length.FromPoints(2)), shape.Format.Line);
        Assert.IsNull(shape.Format.Line!.Fill, "The fill of the line stays inherited.");
    }

    [TestMethod]
    public void UpdateLine_ThatFails_ChangesNothing()
    {
        (Presentation presentation, AutoShape auto, _, _, _) = NewDeck();
        using (presentation)
        {
            auto.Format.Line = Line(9, 1);
            long version = presentation.Version;

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => auto.Format.UpdateLine(null!));
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => auto.Format.UpdateLine(static _ => null!));
            _ = Assert.ThrowsExactly<NotSupportedException>(() => auto.Format.UpdateLine(static _ => throw new NotSupportedException()));

            Assert.AreEqual(Line(9, 1), auto.Format.Line);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    // ---- transactions ----

    [TestMethod]
    public void Rollback_RestoresEveryMember_AndWhatTheReadKept()
    {
        (Presentation presentation, AutoShape auto, _, _, GroupShape group) = NewDeck();
        using (presentation)
        {
            auto.Format.Line = Line(1, 1);
            auto.Format.Effects = Glow(1);
            auto.Format.Scene3D = Scene(PresetCamera.OrthographicFront);
            auto.Format.Shape3D = Extrusion(1);
            group.Format.Effects = Glow(2);
            var details = new ShapeFormatReadDetails { Parts = ShapeFormatParts.Line | ShapeFormatParts.Effects, Line = LineReadDetails.Empty, Effects = EffectListReadDetails.Empty };
            auto.Format.SetReadDetails(details);

            using (var transaction = DeckTransaction.Begin(presentation))
            {
                auto.Format.Line = null;
                auto.Format.Effects = null;
                auto.Format.Scene3D = null;
                auto.Format.Shape3D = Extrusion(9);
                group.Format.Effects = null;
                group.Format.Scene3D = Scene(PresetCamera.PerspectiveFront);
                Assert.AreNotSame(details, auto.Format.ReadDetails);
                Assert.IsTrue(transaction.IsReversible);
                transaction.Rollback();
            }

            Assert.AreEqual(Line(1, 1), auto.Format.Line);
            Assert.AreEqual(Glow(1), auto.Format.Effects);
            Assert.AreEqual(Scene(PresetCamera.OrthographicFront), auto.Format.Scene3D);
            Assert.AreEqual(Extrusion(1), auto.Format.Shape3D);
            Assert.AreSame(details, auto.Format.ReadDetails);
            Assert.AreEqual(Glow(2), group.Format.Effects);
            Assert.IsNull(group.Format.Scene3D);
        }
    }

    // ---- what the read kept ----

    [TestMethod]
    public void ReadDetails_StayWhileTheMemberKeepsItsKind_AndGoWithIt()
    {
        var shape = new AutoShape();
        ShapeFormat format = shape.Format;
        format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 1, 1));
        format.Line = Line(1, 1);
        format.Effects = Glow(1);
        format.Scene3D = Scene(PresetCamera.OrthographicFront);
        format.Shape3D = Extrusion(1);
        format.SetReadDetails(new ShapeFormatReadDetails
        {
            Parts = ShapeFormatParts.Fill | ShapeFormatParts.Line | ShapeFormatParts.Effects | ShapeFormatParts.Scene3D | ShapeFormatParts.Shape3D,
            Fill = FillReadDetails.Empty,
            Line = LineReadDetails.Empty,
            Effects = EffectListReadDetails.Empty,
            Scene3D = ThreeDReadDetails.Empty,
            Shape3D = ThreeDReadDetails.Empty,
        });

        format.Fill = Fill.Solid(ColorSpec.FromSrgb(2, 2, 2));
        format.Line = Line(2, 2);
        format.Effects = EffectList.Empty;
        format.Scene3D = Scene(PresetCamera.PerspectiveFront);
        format.Shape3D = Extrusion(2);
        Assert.IsNotNull(format.ReadDetails.Fill);
        Assert.IsNotNull(format.ReadDetails.Line);
        Assert.IsNotNull(format.ReadDetails.Effects);
        Assert.IsNotNull(format.ReadDetails.Scene3D);
        Assert.IsNotNull(format.ReadDetails.Shape3D);

        format.Fill = Fill.None;
        format.Line = null;
        format.Effects = null;
        format.Scene3D = null;
        format.Shape3D = null;
        Assert.IsNull(format.ReadDetails.Fill, "Another kind of fill does not keep what the old one had.");
        Assert.IsNull(format.ReadDetails.Line);
        Assert.IsNull(format.ReadDetails.Effects);
        Assert.IsNull(format.ReadDetails.Scene3D);
        Assert.IsNull(format.ReadDetails.Shape3D);
        Assert.AreEqual(5, format.ReadDetails.Count, "The anchors of the preserved children still count what the file had.");
    }

    // ---- copies ----

    [TestMethod]
    public void Copy_TakesEveryMemberAndThePreservedContent_AsOneChange_AndIsIndependent()
    {
        (Presentation presentation, AutoShape auto, Connector connector, _, GroupShape group) = NewDeck();
        using (presentation)
        {
            ShapeFormat source = auto.Format;
            source.Fill = Fill.None;
            source.Line = Line(1, 1);
            source.Effects = Glow(1);
            source.Scene3D = Scene(PresetCamera.OrthographicFront);
            source.Shape3D = Extrusion(1);
            source.SetReadDetails(new ShapeFormatReadDetails { Parts = ShapeFormatParts.Line, Line = LineReadDetails.Empty });
            source.Preserved.Add(Extension("{AAAAAAAA-0000-0000-0000-000000000001}"));
            source.Preserved.Add(Extension("{AAAAAAAA-0000-0000-0000-000000000002}"));
            connector.Format.Preserved.Add(Extension("{AAAAAAAA-0000-0000-0000-000000000003}"));
            long version = presentation.Version;

            connector.Format.CopyStateFrom(source);

            Assert.AreEqual(version + 1, presentation.Version);
            Assert.AreSame(source.Fill, connector.Format.Fill);
            Assert.AreSame(source.Line, connector.Format.Line);
            Assert.AreSame(source.Effects, connector.Format.Effects);
            Assert.AreSame(source.Scene3D, connector.Format.Scene3D);
            Assert.AreSame(source.Shape3D, connector.Format.Shape3D);
            Assert.AreSame(source.ReadDetails, connector.Format.ReadDetails);
            CollectionAssert.AreEqual(source.Preserved.ToArray(), connector.Format.Preserved.ToArray());

            connector.Format.Line = null;
            Assert.AreEqual(Line(1, 1), source.Line);
            Assert.IsNotNull(source.ReadDetails.Line);

            source.CopyStateFrom(source);
            Assert.AreEqual(2, source.Preserved.Count, "Copying itself changes nothing.");

            group.Format.Fill = Fill.None;
            group.Format.Effects = Glow(7);
            group.Format.Scene3D = Scene(PresetCamera.PerspectiveFront);
            group.Format.Preserved.Add(Extension("{AAAAAAAA-0000-0000-0000-000000000004}"));
            var copy = new GroupShape();
            copy.Format.CopyStateFrom(group.Format);
            Assert.AreEqual(Fill.None, copy.Format.Fill);
            Assert.AreEqual(Glow(7), copy.Format.Effects);
            Assert.AreEqual(Scene(PresetCamera.PerspectiveFront), copy.Format.Scene3D);
            Assert.AreEqual(1, copy.Format.Preserved.Count);

            _ = Assert.ThrowsExactly<ArgumentNullException>(() => source.CopyStateFrom(null!));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => copy.Format.CopyStateFrom(null!));
        }
    }

    // ---- images in effects ----

    [TestMethod]
    [Requirement("FR-IMG-047")]
    [Requirement("FR-IMG-049")]
    public void AnImageInAFillOverlay_IsAUseOfTheShape_AndIsReplaced()
    {
        (Presentation presentation, AutoShape auto, Connector connector, PictureFrame picture, GroupShape group) = NewDeck();
        using (presentation)
        {
            PresentationImage image = presentation.Images.Add(Png(3));
            PresentationImage other = presentation.Images.Add(Png(5));
            static EffectList Overlay(PresentationImage image)
            {
                return new EffectList(FillOverlay: new FillOverlay(Fill.Picture(image.Reference), BlendMode.Over));
            }

            auto.Format.Effects = Overlay(image);
            connector.Format.Effects = Overlay(image);
            picture.Format.Effects = Overlay(image);
            group.Format.Effects = Overlay(image);
            auto.Format.Fill = Fill.Picture(image.Reference);

            Assert.HasCount(5, image.Usages);
            Assert.AreEqual(4, image.Usages.Select(static usage => usage.Node).Distinct().Count());
            Assert.IsTrue(image.Usages.All(static usage => usage.Kind == ImageUsageKind.ShapeFill));
            Assert.IsFalse(presentation.Images.Remove(image), "A used image is not removed.");

            presentation.Images.ReplaceEverywhere(image, other);

            Assert.IsEmpty(image.Usages);
            Assert.HasCount(5, other.Usages);
            Assert.AreEqual(Fill.Picture(other.Reference), auto.Format.Fill);
            Assert.AreEqual(Overlay(other), auto.Format.Effects);
            Assert.AreEqual(Overlay(other), connector.Format.Effects);
            Assert.AreEqual(Overlay(other), picture.Format.Effects);
            Assert.AreEqual(Overlay(other), group.Format.Effects);
            Assert.IsNull(connector.Format.Fill, "A shape without a fill keeps none.");
        }
    }
}
