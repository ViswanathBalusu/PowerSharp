// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>
/// Tests of the formatting owners of T10.01.07: <see cref="ShapeFormat"/> on auto shapes, text boxes and connectors,
/// <see cref="GroupFormat"/> on groups, their declared fill, their journaling in a transaction, and the preserved extensions of
/// <c>p:spPr</c> and <c>p:grpSpPr</c> that stay in the order of the file.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-FMT-003")]
[Requirement("SR-FMT-111")]
public sealed class ShapeFormatOwnerTests
{
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly Guid s_seed = new("0b8e5d3c-91c2-4c53-8a8e-6a7b5b2a1f10");

    // A presentation with one shape of each kind in its shape tree, so that mutations are versioned. The tree is attached to the
    // presentation directly until the pages own their trees (T09.01.02).
    private static (Presentation Presentation, AutoShape Auto, AutoShape TextBox, Connector Connector, GroupShape Group) NewDeck()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        var auto = new AutoShape { Id = 2 };
        var textBox = new AutoShape { Id = 3, IsTextBox = true };
        var connector = new Connector { Id = 4 };
        var group = new GroupShape { Id = 5 };
        tree.Shapes.AttachLast(auto);
        tree.Shapes.AttachLast(textBox);
        tree.Shapes.AttachLast(connector);
        tree.Shapes.AttachLast(group);
        return (presentation, auto, textBox, connector, group);
    }

    private static PreservedPayload Extension(string uri, string localName)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Extension,
            PreservedAnchor.ExtensionList,
            DrawingMl,
            "ext",
            "<a:ext xmlns:a=\"" + DrawingMl + "\" uri=\"" + uri + "\"><x:" + localName + " xmlns:x=\"urn:test\"/></a:ext>",
            prefix: "a",
            extensionUri: uri);
    }

    // ---- Ownership ----

    [TestMethod]
    public void AutoShape_TextBox_AndConnector_OwnOneShapeFormatEach()
    {
        (Presentation presentation, AutoShape auto, AutoShape textBox, Connector connector, _) = NewDeck();
        using (presentation)
        {
            ShapeFormat[] formats = [auto.Format, textBox.Format, connector.Format];

            foreach (ShapeFormat format in formats)
            {
                Assert.IsNotNull(format);
            }

            Assert.AreEqual(3, formats.Distinct().Count(), "Every shape has its own formatting.");
            Assert.AreSame(formats[0], auto.Format);
            Assert.AreSame(formats[1], textBox.Format);
            Assert.AreSame(formats[2], connector.Format);
            Assert.AreSame(auto, formats[0].Parent);
            Assert.AreSame(textBox, formats[1].Parent);
            Assert.AreSame(connector, formats[2].Parent);
            Assert.AreSame(presentation, formats[0].Presentation);
        }
    }

    [TestMethod]
    public void GroupShape_OwnsOneGroupFormat()
    {
        (Presentation presentation, _, _, _, GroupShape group) = NewDeck();
        using (presentation)
        {
            GroupFormat format = group.Format;

            Assert.IsNotNull(format);
            Assert.AreSame(format, group.Format);
            Assert.AreSame(group, format.Parent);
            Assert.AreSame(presentation, format.Presentation);
        }
    }

    [TestMethod]
    public void NewFormat_DeclaresNothing()
    {
        var auto = new AutoShape();
        var connector = new Connector();
        var group = new GroupShape();

        Assert.IsNull(auto.Format.Fill);
        Assert.IsNull(auto.Format.Hidden);
        Assert.IsFalse(auto.Format.HasPreserved);
        Assert.IsTrue(auto.Format.IsEmpty);
        Assert.IsNull(connector.Format.Fill);
        Assert.IsTrue(connector.Format.IsEmpty);
        Assert.IsNull(group.Format.Fill);
        Assert.IsFalse(group.Format.HasPreserved);
        Assert.IsTrue(group.Format.IsEmpty);
    }

    [TestMethod]
    public void Format_IsCreatedOnFirstUse_AndReadingItIsNotAMutation()
    {
        (Presentation presentation, AutoShape auto, _, Connector connector, GroupShape group) = NewDeck();
        using (presentation)
        {
            long version = presentation.Version;
            Assert.IsNull(auto.FormatOrNull);
            Assert.IsNull(connector.FormatOrNull);
            Assert.IsNull(group.FormatOrNull);

            ShapeFormat format = auto.Format;
            _ = connector.Format;
            _ = group.Format;

            Assert.AreSame(format, auto.FormatOrNull);
            Assert.IsNotNull(connector.FormatOrNull);
            Assert.IsNotNull(group.FormatOrNull);
            Assert.AreEqual(version, presentation.Version);
        }
    }

    [TestMethod]
    public void Format_ReadFromSeveralThreads_YieldsOneInstance()
    {
        for (int round = 0; round < 50; round++)
        {
            var auto = new AutoShape();
            var group = new GroupShape();
            var autoSeen = new ShapeFormat[16];
            var groupSeen = new GroupFormat[16];

            _ = Parallel.For(0, 16, i =>
            {
                autoSeen[i] = auto.Format;
                groupSeen[i] = group.Format;
            });

            Assert.AreEqual(1, autoSeen.Distinct().Count());
            Assert.AreEqual(1, groupSeen.Distinct().Count());
            Assert.AreSame(auto, autoSeen[0].Parent);
            Assert.AreSame(group, groupSeen[0].Parent);
        }
    }

    [TestMethod]
    public void GetOrCreate_ServesAnyShapeKind_ForOwnersOfLaterChapters()
    {
        // The picture frame of chapter 14 calls this helper from its own Format property; any shape can stand in for it here.
        var shape = new UnknownShape(Extension("{AAAAAAAA-0000-0000-0000-000000000001}", "foo"));
        ShapeFormat? slot = null;

        var first = ShapeFormat.GetOrCreate(shape, ref slot);
        var second = ShapeFormat.GetOrCreate(shape, ref slot);

        Assert.AreSame(first, second);
        Assert.AreSame(slot, first);
        Assert.AreSame(shape, first.Parent);
    }

    [TestMethod]
    public void Format_MovesWithItsShape_ThroughRemovalAndInsertion()
    {
        (Presentation presentation, AutoShape auto, _, _, _) = NewDeck();
        using (presentation)
        {
            Fill red = Fill.Solid(ColorSpec.FromSrgb(0xFF, 0x00, 0x00));
            auto.Format.Fill = red;
            ShapeTree tree = auto.Tree!;

            _ = tree.Shapes.Remove(auto);

            Assert.AreSame(auto, auto.Format.Parent);
            Assert.IsNull(auto.Format.Presentation);
            Assert.AreEqual(red, auto.Format.Fill);

            tree.Shapes.AttachLast(auto);

            Assert.AreSame(presentation, auto.Format.Presentation);
            Assert.AreEqual(red, auto.Format.Fill);
        }
    }

    [TestMethod]
    public void DiagnosticName_NamesTheOwningShape()
    {
        var auto = new AutoShape { Id = 7 };
        var group = new GroupShape { Id = 9 };

        Assert.AreEqual("the formatting of AutoShape 7", auto.Format.DiagnosticName);
        Assert.AreEqual("the formatting of GroupShape 9", group.Format.DiagnosticName);
    }

    // ---- Declared fill ----

    [TestMethod]
    public void Fill_RoundTripsEveryDeclaredForm_AndNullIsDistinctFromNoFill()
    {
        var auto = new AutoShape();
        Fill[] fills = [Fill.None, Fill.Group, Fill.Solid(ColorSpec.FromSrgb(0x12, 0x34, 0x56))];

        foreach (Fill fill in fills)
        {
            auto.Format.Fill = fill;
            Assert.AreEqual(fill, auto.Format.Fill);
        }

        auto.Format.Fill = Fill.None;
        Assert.IsNotNull(auto.Format.Fill, "A declared no-fill is not inheritance.");
        auto.Format.Fill = null;
        Assert.IsNull(auto.Format.Fill);
    }

    [TestMethod]
    public void Fill_Assignment_RecordsOneVersionPerChange_AndNothingForAnEqualValue()
    {
        (Presentation presentation, AutoShape auto, _, Connector connector, GroupShape group) = NewDeck();
        using (presentation)
        {
            long version = presentation.Version;

            auto.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
            Assert.AreEqual(version + 1, presentation.Version);

            auto.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 2, 3));
            Assert.AreEqual(version + 1, presentation.Version, "An equal fill changes nothing.");

            auto.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(4, 5, 6));
            Assert.AreEqual(version + 2, presentation.Version);

            auto.Format.Fill = null;
            Assert.AreEqual(version + 3, presentation.Version);
            auto.Format.Fill = null;
            Assert.AreEqual(version + 3, presentation.Version, "Clearing an empty fill changes nothing.");

            connector.Format.Fill = Fill.None;
            Assert.AreEqual(version + 4, presentation.Version);

            group.Format.Fill = Fill.Group;
            Assert.AreEqual(version + 5, presentation.Version);
            group.Format.Fill = Fill.Group;
            Assert.AreEqual(version + 5, presentation.Version);
        }
    }

    [TestMethod]
    public void Fill_OfDifferentShapes_IsIndependent_AndRecordsAreShared()
    {
        var first = new AutoShape();
        var second = new AutoShape();
        SolidFill shared = Fill.Solid(ColorSpec.FromSrgb(9, 8, 7));

        first.Format.Fill = shared;

        Assert.IsNull(second.Format.Fill);
        second.Format.Fill = shared;
        Assert.AreSame(first.Format.Fill, second.Format.Fill, "The immutable record is shared, not copied.");
    }

    // ---- Transactions ----

    [TestMethod]
    public void Rollback_RestoresTheDeclaredFill_OfShapeAndGroupFormats()
    {
        (Presentation presentation, AutoShape auto, _, Connector connector, GroupShape group) = NewDeck();
        using (presentation)
        {
            SolidFill blue = Fill.Solid(ColorSpec.FromSrgb(0, 0, 0xFF));
            auto.Format.Fill = blue;
            group.Format.Fill = Fill.Group;

            using (var transaction = DeckTransaction.Begin(presentation))
            {
                auto.Format.Fill = Fill.None;
                connector.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(1, 1, 1));
                group.Format.Fill = null;
                Assert.IsTrue(transaction.IsReversible);

                transaction.Rollback();
            }

            Assert.AreEqual(blue, auto.Format.Fill);
            Assert.IsNull(connector.Format.Fill);
            Assert.AreEqual(Fill.Group, group.Format.Fill);
        }
    }

    [TestMethod]
    public void Rollback_OfAFormatCreatedInsideTheTransaction_RestoresItsEmptyState()
    {
        (Presentation presentation, AutoShape auto, _, _, _) = NewDeck();
        using (presentation)
        {
            using (var transaction = DeckTransaction.Begin(presentation))
            {
                auto.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(5, 5, 5));
                transaction.Rollback();
            }

            Assert.IsNull(auto.Format.Fill);
            Assert.IsTrue(auto.Format.IsEmpty);
        }
    }

    [TestMethod]
    public void Rollback_KeepsThePreservedExtensions_ThatTheEditDidNotTouch()
    {
        (Presentation presentation, AutoShape auto, _, _, _) = NewDeck();
        using (presentation)
        {
            PreservedPayload payload = Extension("{AAAAAAAA-0000-0000-0000-000000000002}", "keep");
            auto.Format.Preserved.Add(payload);

            using (var transaction = DeckTransaction.Begin(presentation))
            {
                auto.Format.Fill = Fill.None;
                transaction.Rollback();
            }

            Assert.AreEqual(1, auto.Format.Preserved.Count);
            Assert.AreSame(payload, auto.Format.Preserved[0]);
        }
    }

    // ---- Preserved extensions (SR-FMT-111) ----

    [TestMethod]
    public void UnknownExtensions_StayInTheOrderOfTheFile_AndSurviveEdits()
    {
        (Presentation presentation, AutoShape auto, _, Connector connector, GroupShape group) = NewDeck();
        using (presentation)
        {
            string[] uris =
            [
                "{AAAAAAAA-0000-0000-0000-00000000000A}",
                "{AAAAAAAA-0000-0000-0000-00000000000B}",
                "{AAAAAAAA-0000-0000-0000-00000000000C}",
                "{AAAAAAAA-0000-0000-0000-00000000000D}",
            ];
            PreservedPayload[] payloads = [.. uris.Select(uri => Extension(uri, "unknown"))];
            foreach (ShapeFormat format in new[] { auto.Format, connector.Format })
            {
                foreach (PreservedPayload payload in payloads)
                {
                    format.Preserved.Add(payload);
                }
            }

            foreach (PreservedPayload payload in payloads)
            {
                group.Format.Preserved.Add(payload);
            }

            auto.Format.Fill = Fill.None;
            auto.Format.Fill = null;
            group.Format.Fill = Fill.Group;

            foreach (ModelNode node in new ModelNode[] { auto.Format, connector.Format, group.Format })
            {
                Assert.AreEqual(4, node.Preserved.Count);
                for (int i = 0; i < payloads.Length; i++)
                {
                    Assert.AreSame(payloads[i], node.Preserved[i], "Extension " + i + " keeps its place.");
                    Assert.AreEqual(uris[i], node.Preserved[i].ExtensionUri);
                    Assert.AreEqual(PreservedAnchor.ExtensionList, node.Preserved[i].Anchor);
                }
            }

            Assert.IsNull(auto.Format.Hidden, "Unknown extensions are not hidden formatting.");
        }
    }

    [TestMethod]
    public void PreservedContent_MakesTheFormatNonEmpty_ForTheWriter()
    {
        var auto = new AutoShape();
        var group = new GroupShape();
        PreservedPayload payload = Extension("{AAAAAAAA-0000-0000-0000-000000000003}", "foo");

        auto.Format.Preserved.Add(payload);
        group.Format.Preserved.Add(payload);

        Assert.IsFalse(auto.Format.IsEmpty);
        Assert.IsFalse(group.Format.IsEmpty);

        auto.Format.Fill = Fill.None;
        Assert.IsFalse(auto.Format.IsEmpty);
    }

    [TestMethod]
    public void Fill_MakesTheFormatNonEmpty_ForTheWriter()
    {
        var auto = new AutoShape();
        var group = new GroupShape();

        auto.Format.Fill = Fill.None;
        group.Format.Fill = Fill.None;

        Assert.IsFalse(auto.Format.IsEmpty);
        Assert.IsFalse(group.Format.IsEmpty);

        auto.Format.Fill = null;
        group.Format.Fill = null;

        Assert.IsTrue(auto.Format.IsEmpty);
        Assert.IsTrue(group.Format.IsEmpty);
    }
}
