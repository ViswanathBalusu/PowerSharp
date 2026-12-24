// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="DrawingWriter"/> and <see cref="PowerSharp.Formats.Ppt.Writer.ShapeIdAllocator"/> (T22.20.01, FR-PPT-321, FR-PPT-322): the parts of a drawing, and which identifiers its shapes have.</summary>
[TestClass]
public sealed class DrawingWriterTests
{
    private const int Cluster = 1024;

    [TestMethod]
    public void Write_Drawing_HasTheGroupTheBackgroundAndTheShapes()
    {
        using Presentation presentation = CreateSlide(out Slide slide, 2);

        WrittenRecord drawing = Drawing(WrittenPpt.Write(presentation).Slides[^1]);

        WrittenRecord.AreEqual(drawing.ChildTypes, RecordType.OfficeArtFDG, RecordType.OfficeArtSpgrContainer, RecordType.OfficeArtSpContainer);
        WrittenRecord[] group = drawing[RecordType.OfficeArtSpgrContainer].Children;
        Assert.HasCount(3, group);
        uint first = Id(group[0]);
        Assert.AreEqual(0u, first % Cluster);
        Assert.AreEqual(0x005u, Header(group[0]).Number(4));
        Assert.AreEqual(first + 1, Id(drawing[RecordType.OfficeArtSpContainer]));
        Assert.AreEqual(0xC00u, Header(drawing[RecordType.OfficeArtSpContainer]).Number(4));

        // The two shapes and the group around them; the background does not count (measured).
        Assert.AreEqual(3u, drawing[RecordType.OfficeArtFDG].Number(0));
        Assert.AreEqual(group.Max(Id), drawing[RecordType.OfficeArtFDG].Number(4));
        _ = slide;
    }

    [TestMethod]
    public void Write_3000Shapes_StayInTheClustersOfTheirDrawing()
    {
        using Presentation presentation = CreateSlide(out _, 3000);
        _ = AddSlide(presentation, 5);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord block = written.Document[RecordType.DrawingGroup].All.First(static record => record.Type == RecordType.OfficeArtFDGGBlock);
        Assert.AreEqual((block.Body.Length - 16) / 8, (int)block.Number(4) - 1);
        var clusters = new Dictionary<uint, (uint Drawing, uint Used)>();
        for (int i = 0; i < (block.Body.Length - 16) / 8; i++)
        {
            clusters.Add((uint)i + 1, (block.Number(16 + (8 * i)), block.Number(20 + (8 * i))));
        }

        var all = new HashSet<uint>();
        uint shapes = 0;
        int drawings = 0;
        foreach (WrittenRecord drawing in written.Records.SelectMany(static record => record.All).Where(static record => record.Type == RecordType.OfficeArtDgContainer))
        {
            drawings++;
            shapes += drawing[RecordType.OfficeArtFDG].Number(0);
            foreach (WrittenRecord header in drawing.All.Where(static record => record.Type == RecordType.OfficeArtFSP))
            {
                uint id = header.Number(0);
                Assert.IsTrue(all.Add(id), "The identifier " + id + " is there twice.");
                (uint owner, uint used) = clusters[id / Cluster];
                Assert.AreEqual((uint)drawing[RecordType.OfficeArtFDG].Instance, owner);
                Assert.IsLessThan(used, id % Cluster);
            }
        }

        Assert.AreEqual(shapes, block.Number(8));
        Assert.AreEqual((uint)drawings, block.Number(12));
        Assert.IsGreaterThan(all.Max(), block.Number(0));
        Assert.AreEqual(3, clusters.Values.Count(cluster => cluster.Drawing == clusters.Values.GroupBy(static c => c.Drawing).MaxBy(static g => g.Count())!.Key));
        Assert.HasCount(3000, written.Presentation.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    public void Allocate_IdentifiersOfTheClusters_AreKept()
    {
        var allocator = new PowerSharp.Formats.Ppt.Writer.ShapeIdAllocator();
        _ = allocator.Allocate(1, []);

        DrawingShapeIds ids = allocator.Allocate(2, [2060, 7, 2050, 2060, 2048, 0]);

        Assert.AreEqual(2048u, ids.Group);
        Assert.AreEqual(2049u, ids.Background);
        WrittenRecord.AreEqual(ids.Shapes, 2060u, 2051u, 2050u, 2052u, 2053u, 2054u);
        Assert.AreEqual(2060u, ids.Last);
    }

    [TestMethod]
    public void Write_DeckOfPowerPoint_KeepsTheIdentifiers()
    {
        using Presentation presentation = PptCorpus.Load("ppt-shape-types");

        Presentation read = WrittenPpt.Write(presentation).Presentation;

        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            CollectionAssert.AreEqual(Ids(presentation.Slides[i]), Ids(read.Slides[i]), "slide " + (i + 1));
        }

        static uint[] Ids(Slide slide)
        {
            return [.. slide.Shapes.Shapes.Select(static shape => shape.Id)];
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_IdentifiersThatDoNotFit_AreInTheRoundTripRecord(bool roundTrip)
    {
        using Presentation presentation = CreateSlide(out Slide slide, 3);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = roundTrip });

        WrittenRecord[] shapes = [.. Drawing(written.Slides[^1])[RecordType.OfficeArtSpgrContainer].Children.Skip(1)];
        for (int i = 0; i < shapes.Length; i++)
        {
            WrittenRecord? kept = shapes[i].All.FirstOrDefault(static record => record.Type == RecordType.RoundTripShapeId12Atom);
            Assert.AreEqual(roundTrip ? slide.Shapes.Shapes[i].Id : null, kept?.Number(0));
        }
    }

    [TestMethod]
    public void Write_Connector_NamesTheShapesInItsRule()
    {
        using Presentation presentation = CreateSlide(out Slide slide, 2);
        ShapeCollection shapes = slide.Shapes.Shapes;
        _ = shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.To(shapes[0], 3), ConnectorEndpoint.To(shapes[1], 1));
        _ = shapes.AddLine(default, new(new Length(900_000), new Length(900_000)));

        WrittenRecord drawing = Drawing(WrittenPpt.Write(presentation).Slides[^1]);

        uint[] ids = [.. drawing[RecordType.OfficeArtSpgrContainer].Children.Select(Id)];
        WrittenRecord[] rules = drawing[RecordType.OfficeArtSolverContainer].Children;
        WrittenRecord.AreEqual(Numbers(rules[0]), 1u, ids[1], ids[2], ids[3], 3u, 1u);
        WrittenRecord.AreEqual(Numbers(rules[1]), 2u, 0u, 0u, ids[4], uint.MaxValue, uint.MaxValue);

        static uint[] Numbers(WrittenRecord rule)
        {
            return [.. Enumerable.Range(0, 6).Select(i => rule.Number(4 * i))];
        }
    }

    [TestMethod]
    public void Write_BackgroundOfASlide_IsReadBack()
    {
        using Presentation presentation = CreateSlide(out Slide slide, 0);
        Slide plain = AddSlide(presentation, 0);
        slide.Background.SetFill(Fill.Solid(ColorSpec.FromSrgb(10, 20, 30)));

        Presentation read = WrittenPpt.Write(presentation).Presentation;

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(10, 20, 30)), read.Slides[0].GetEffectiveBackground().Fill.Value);
        Assert.IsNull(read.Slides[1].BackgroundOrNull);
        _ = plain;
    }

    [TestMethod]
    public void Write_ShapesWithoutAForm_AreReported()
    {
        using Presentation presentation = CreateSlide(out Slide slide, 1);
        _ = slide.Shapes.Shapes.AddChart(PowerSharp.Charts.ChartType.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS0102");
        Assert.HasCount(1, written.Presentation.Slides[0].Shapes.Shapes);
    }

    private static Presentation CreateSlide(out Slide slide, int shapes)
    {
        var presentation = Presentation.Create();
        slide = AddSlide(presentation, shapes);
        return presentation;
    }

    private static Slide AddSlide(Presentation presentation, int shapes)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        for (int i = 0; i < shapes; i++)
        {
            _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, PictureDeck.Box(i * 2000, i * 1000, 500_000, 300_000));
        }

        return slide;
    }

    private static WrittenRecord Drawing(WrittenRecord page)
    {
        return page[RecordType.Drawing][RecordType.OfficeArtDgContainer];
    }

    private static WrittenRecord Header(WrittenRecord shape)
    {
        return shape.All.First(static record => record.Type == RecordType.OfficeArtFSP);
    }

    private static uint Id(WrittenRecord shape)
    {
        return Header(shape).Number(0);
    }
}
