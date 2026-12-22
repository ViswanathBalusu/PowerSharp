// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects.Zoom;

/// <summary>The expected places are those that PowerPoint 16.0 build 20625 gave the items when it opened and saved a grid layout.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-168")]
[Requirement("FR-MED-169")]
public sealed class SummaryZoomLayoutTests
{
    [TestMethod]
    [DataRow(1, 10515600, 4351338, 12192000, 6858000, "1776730,217567,6962141,3916204")]
    [DataRow(2, 10515600, 4351338, 12192000, 6858000, "437054,844788,4732020,2661761|5346525,844788,4732020,2661761")]
    [DataRow(3, 10515600, 4351338, 12192000, 6858000, "1711460,152297,3481070,1958102|5323070,152297,3481070,1958102|1711460,2240939,3481070,1958102")]
    [DataRow(5, 10515600, 4351338, 12192000, 6858000, "407479,342010,3154680,1774508|3680460,342010,3154680,1774508|6953441,342010,3154680,1774508|407479,2234819,3154680,1774508|3680460,2234819,3154680,1774508")]
    [DataRow(3, 8000000, 3000000, 12192000, 6858000, "1555001,105000,2399999,1350000|4045000,105000,2399999,1350000|1555001,1545000,2399999,1350000")]
    [DataRow(2, 6000000, 6000000, 12192000, 6858000, "600000,210000,4800000,2700000|600000,3090000,4800000,2700000")]
    [DataRow(2, 8000000, 4000000, 9144000, 6858000, "310000,650000,3600000,2700000|4090000,650000,3600000,2700000")]
    public void GridLayout_IsThatOfPowerPoint(int count, int width, int height, int slideWidth, int slideHeight, string expected)
    {
        var presentation = Presentation.Create();
        presentation.SetSlideSize(new SlideSize(new Length(slideWidth), new Length(slideHeight)));
        Slide home = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = presentation.Sections.Add("Home", home);
        var sections = new List<Section>();
        for (int i = 0; i < count; i++)
        {
            sections.Add(presentation.Sections.Add("S" + i, presentation.Slides.Add(presentation.Layouts[^1])));
        }

        SummaryZoomFrame zoom = home.Shapes.Shapes.AddSummaryZoom(sections, new Rect2D(default, new Size2D(new Length(width), new Length(height))));

        string[] places = expected.Split('|');
        Assert.HasCount(places.Length, zoom.Items);
        for (int i = 0; i < places.Length; i++)
        {
            long[] values = [.. places[i].Split(',').Select(long.Parse)];
            Rect2D bounds = zoom.Items[i].Bounds;
            long[] actual = [bounds.X.Emu, bounds.Y.Emu, bounds.Width.Emu, bounds.Height.Emu];
            for (int k = 0; k < 4; k++)
            {
                // PowerPoint rounds some values down.
                Assert.AreEqual(values[k], actual[k], 2, $"item {i} value {k}");
            }
        }
    }

    [TestMethod]
    public void RemovingAnItem_LaysOutAgain_AndAFixedLayoutDoesNot()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        SummaryZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSummaryZoom([.. presentation.Sections], new Rect2D(default, new Size2D(new Length(10_515_600), new Length(4_351_338))));

        zoom.RemoveItem(zoom.Items[1]);

        Assert.AreEqual(3_916_204, zoom.Items[0].Bounds.Height.Emu);
        zoom.Layout = SummaryZoomLayout.Fixed;
        Rect2D before = zoom.Items[0].Bounds;
        _ = zoom.AddItem(presentation.Sections[1]);
        Assert.AreEqual(before, zoom.Items[0].Bounds);
        Assert.AreEqual(default, zoom.Items[1].Bounds);
    }

    [TestMethod]
    public void ItemFormatting_IsWrittenAndRead()
    {
        Presentation presentation = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        SummaryZoomFrame zoom = presentation.Slides[0].Shapes.Shapes.AddSummaryZoom([.. presentation.Sections], new Rect2D(default, new Size2D(new Length(1_000_000), new Length(1_000_000))));
        var line = LineProperties.Solid(ColorSpec.FromHex("FF0000"), new Length(12_700));
        zoom.Items[1].FrameFormat.Line = line;

        Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(presentation));

        SummaryZoomFrame read = loaded.Slides[0].Shapes.Shapes.OfType<SummaryZoomFrame>().Single();
        Assert.AreEqual(line, read.Items[1].FrameFormat.Line);
        Assert.IsNull(read.Items[0].FrameFormat.Line);
        read.Items[1].FrameFormat.Line = null;
        SummaryZoomFrame again = ObjectDecks.Load(ObjectDecks.Save(loaded)).Slides[0].Shapes.Shapes.OfType<SummaryZoomFrame>().Single();
        Assert.IsNull(again.Items[1].FrameFormat.Line);
    }
}
