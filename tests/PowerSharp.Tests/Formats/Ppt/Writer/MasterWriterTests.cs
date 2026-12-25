// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>
/// Tests of <see cref="MasterWriter"/> (T22.19.02, FR-PPT-316, FR-PPT-403): masters are main masters, layouts are content masters with round-trip records or title masters without
/// them, and masters and layouts are read back equal.
/// </summary>
[TestClass]
public sealed class MasterWriterTests
{
    private static string[] Describe(Presentation presentation)
    {
        var lines = new List<string>();
        foreach (SlideMaster master in presentation.Masters)
        {
            lines.Add("master " + master.Theme.Name);
            Add(lines, master, text: false);
            foreach (SlideLayout layout in master.Layouts)
            {
                lines.Add(string.Create(CultureInfo.InvariantCulture, $" layout {layout.Name} {layout.LayoutType} {layout.ShowMasterShapes}"));
                Add(lines, layout, text: true);
            }
        }

        return [.. lines];
    }

    private static void Add(List<string> lines, SlideBase page, bool text)
    {
        foreach (Shape shape in page.Shapes.Shapes)
        {
            // Shapes without text of a slide master are in the drawing, which a later story writes.
            if (shape.Placeholder is not { } marker)
            {
                continue;
            }

            ShapeFrame frame = shape.GetEffectiveFrame().Value;
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"  {marker.Type} {marker.Orientation} {frame.X.Emu} {frame.Y.Emu} {frame.Width.Emu} {frame.Height.Emu}"));
            if (text && marker.Type is PlaceholderType.Body or PlaceholderType.Object && shape is AutoShape { TextBody: { } body })
            {
                lines.AddRange(TextSnapshot.OfBody(body, page.GetEffectiveTheme()));
            }
        }
    }

    [TestMethod]
    public void Write_TwoMasters_ReadBackEqualWithTheirLayouts()
    {
        using Presentation presentation = PptCorpus.Load("ppt-round-trip");
        Assert.HasCount(2, presentation.Masters);
        Assert.IsGreaterThan(21, presentation.Masters.Sum(static master => master.Layouts.Count));

        var written = WrittenPpt.Write(presentation);

        string[] actual = Describe(written.Presentation);
        CollectionAssert.AreEqual(Describe(presentation), actual, string.Join('\n', actual));
        Assert.IsEmpty(written.ReadCodes, string.Join(' ', written.ReadMessages));
    }

    [TestMethod]
    public void Write_NewPresentation_ReadsBackEqual()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Masters.AddClone(presentation.Masters[0]);

        var written = WrittenPpt.Write(presentation);

        string[] actual = Describe(written.Presentation);
        CollectionAssert.AreEqual(Describe(presentation), actual, string.Join('\n', actual));
    }

    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-round-trip")]
    public void Write_DeckOfPowerPoint_HasTheChildrenInTheSameOrder(string name)
    {
        WrittenRecord[] source = [.. WrittenPpt.ReadCorpus(name).Where(static record => record.Type == RecordType.MainMaster)];
        using Presentation presentation = PptCorpus.Load(name);

        WrittenRecord[] masters = WrittenPpt.Write(presentation).MainMasters;

        Assert.HasCount(source.Length, masters);
        for (int i = 0; i < source.Length; i++)
        {
            // The tags of PowerPoint have a time stamp that the library does not keep. The name of a master that is not the one of its theme is a string more.
            CollectionAssert.AreEqual(Filter(source[i]), Filter(masters[i]), string.Join(' ', Filter(masters[i])));
            CollectionAssert.AreEqual(source[i][RecordType.SlideAtom].Body[..12], masters[i][RecordType.SlideAtom].Body[..12]);
            CollectionAssert.AreEqual(source[i][RecordType.ColorSchemeAtom, 1].Body, masters[i][RecordType.ColorSchemeAtom, 1].Body);
        }

        static RecordType[] Filter(WrittenRecord master)
        {
            return [.. master.ChildTypes.Where(static type => type is not (RecordType.ProgTags or RecordType.CString or RecordType.SlideShowSlideInfoAtom))];
        }
    }

    [TestMethod]
    public void Write_Masters_ComeBeforeContentMastersAndHaveTheColorScheme()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Masters.AddClone(presentation.Masters[0]);

        var written = WrittenPpt.Write(presentation);

        bool[] isMain = [.. written.MainMasters.Select(static master => master.Has(RecordType.RoundTripOriginalMainMasterId12Atom))];
        CollectionAssert.AreEqual(Enumerable.Range(0, isMain.Length).Select(static index => index < 2).ToArray(), isMain);
        foreach (WrittenRecord master in written.MainMasters)
        {
            Assert.HasCount(32, master[RecordType.ColorSchemeAtom, 1].Body);
            Assert.HasCount(32, master[RecordType.ColorSchemeAtom, 6].Body);
            Assert.AreNotEqual(master.Has(RecordType.RoundTripOriginalMainMasterId12Atom), master.Has(RecordType.RoundTripContentMasterInfo12Atom));
        }
    }

    [TestMethod]
    public void Write_WithoutRoundTripRecords_ATitleLayoutIsATitleMaster()
    {
        using var presentation = Presentation.Create();
        SlideLayout title = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Title);
        _ = presentation.Slides.Add(title);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false });

        Assert.HasCount(1, written.MainMasters);
        Assert.IsFalse(written.Records.SelectMany(static record => record.All).Any(static record => record.Type.ToString().StartsWith("RoundTrip", StringComparison.Ordinal)));
        WrittenRecord[] lists = [.. written.Document[RecordType.SlideListWithText, 1].Children];
        Assert.HasCount(2, lists);
        WrittenRecord titleMaster = written.Slides[0];
        Assert.AreEqual((uint)PptSlideGeometry.MasterTitle, titleMaster[RecordType.SlideAtom].Number(0));

        // The title master follows the main master, and the slide follows the title master.
        Assert.AreEqual(lists[0].Number(12), titleMaster[RecordType.SlideAtom].Number(12));
        Assert.AreEqual(lists[1].Number(12), written.Slides[1][RecordType.SlideAtom].Number(12));
        Assert.HasCount(32, titleMaster[RecordType.ColorSchemeAtom, 1].Body);
        Assert.AreEqual(SlideLayoutType.Title, written.Presentation.Slides[0].Layout!.LayoutType);
        _ = Assert.ContainsSingle(written.Presentation.Masters);
    }

    [TestMethod]
    public void Write_WithRoundTripRecords_WritesNoTitleMaster()
    {
        using var presentation = Presentation.Create();

        var written = WrittenPpt.Write(presentation);

        // PowerPoint 16.0 writes none either: the content master of the title layout has its place.
        Assert.IsEmpty(written.Slides);
        Assert.HasCount(1 + presentation.Masters[0].Layouts.Count, written.MainMasters);
    }

    // The content master repeats the title and the body of its main master, and the other shapes of the layout stand among them.
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(9)]
    public void Save_ShapeOfALayout_StaysInItsPlace(int place)
    {
        using var presentation = Presentation.Create();
        SlideLayout layout = presentation.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Title);
        AutoShape bar = layout.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(new Length(0), new Length(0), new Length(914_400), new Length(914_400)));
        bar.Name = "Bar";
        layout.Shapes.Shapes.Move(layout.Shapes.Shapes.Count - 1, Math.Min(place, layout.Shapes.Shapes.Count - 1));

        using Presentation read = SaveAndLoad(presentation);

        CollectionAssert.AreEqual(
            layout.Shapes.Shapes.Select(static shape => (shape.Placeholder?.Type, shape.Name)).ToArray(),
            read.Masters[0].Layouts.First(static layout => layout.LayoutType == SlideLayoutType.Title).Shapes.Shapes.Select(static shape => (shape.Placeholder?.Type, shape.Name)).ToArray());
    }

    [TestMethod]
    [DataRow(null, "Theme", null)]
    [DataRow("Theme", "Theme", "Theme")]
    [DataRow("Master", "Theme", "Master")]
    public void Save_NameOfAMaster_IsNotTheOneOfItsTheme(string? name, string theme, string? expected)
    {
        using var presentation = Presentation.Create();
        presentation.Masters[0].Name = name;
        presentation.Masters[0].Theme.Name = theme;

        using Presentation read = SaveAndLoad(presentation);

        Assert.AreEqual(expected, read.Masters[0].Name);
        Assert.AreEqual(theme, read.Masters[0].Theme.Name);
    }

    private static Presentation SaveAndLoad(Presentation presentation)
    {
        using var file = new System.IO.MemoryStream();
        presentation.Save(file, DocumentFormat.Ppt);
        return Presentation.Load(file.ToArray());
    }
}
