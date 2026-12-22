// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-134")]
public sealed class WindowsMediaPlayerTests
{
    private static readonly XNamespace s_ax = "http://schemas.microsoft.com/office/2006/activeX";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly string[] s_urls = ["https://example.com/a.wmv", "https://example.com/b.wmv"];
    // The size of the control that PowerPoint made for the template: 400 by 300 points.
    private static readonly Rect2D s_bounds = new(new Point2D(new Length(1_270_000), new Length(1_270_000)), new Size2D(new Length(5_080_000), new Length(3_810_000)));

    [TestMethod]
    public void AddWindowsMediaPlayer_WritesThePropertyBagOfPowerPoint()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);

        ActiveXControl control = slide.Controls.AddWindowsMediaPlayer(s_bounds, new Uri("https://example.com/a.wmv"));
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual(("WindowsMediaPlayer1", ActiveXPersistence.PropertyBag, 25), (control.Name, control.Persistence, control.Properties.Count));
        XElement part = ObjectDecks.Xml(saved, "ppt/activeX/activeX1.xml");
        Assert.AreEqual("{6BF52A52-394A-11D3-B153-00C04F79FAA6}", part.Attribute(s_ax + "classid")!.Value);
        Assert.AreEqual(
            "URL=https://example.com/a.wmv,rate=1,autoStart=-1,volume=50,uiMode=full,_cx=14111,_cy=10583",
            string.Join(',', part.Elements()
                .Where(static element => element.Attribute(s_ax + "name")!.Value is "URL" or "rate" or "autoStart" or "volume" or "uiMode" or "_cx" or "_cy")
                .Select(static element => element.Attribute(s_ax + "name")!.Value + "=" + element.Attribute(s_ax + "value")!.Value)));
        XElement[] elements = [.. ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p + "control")];
        Assert.HasCount(2, elements);
        Assert.AreEqual(("5079960", "3809880"), (elements[0].Attribute("imgW")!.Value, elements[0].Attribute("imgH")!.Value));
        Assert.IsNotNull(elements[1].Element(s_p + "pic"));
        StringAssert.Contains(ObjectDecks.Text(saved, "[Content_Types].xml"), "application/vnd.ms-office.activeX+xml", StringComparison.Ordinal);

        ActiveXControl read = ObjectDecks.Load(saved).Slides[0].Controls.Single();
        Assert.AreEqual((control.Name, control.ClassId, control.Frame), (read.Name, read.ClassId, read.Frame));
        Assert.IsNotNull(read.Fallback);
        Assert.AreEqual("https://example.com/a.wmv", read.Properties[0].Value);
        CollectionAssert.AreEqual(saved, ObjectDecks.Save(presentation));
    }

    [TestMethod]
    public void AddToALoadedSlideWithAControl_AddsToItsElement()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        _ = slide.Controls.AddWindowsMediaPlayer(s_bounds, new Uri("https://example.com/a.wmv"));
        Presentation loaded = ObjectDecks.Load(ObjectDecks.Save(presentation));

        ActiveXControl second = loaded.Slides[0].Controls.AddWindowsMediaPlayer(s_bounds, new Uri("https://example.com/b.wmv"));
        byte[] saved = ObjectDecks.Save(loaded);

        Assert.AreEqual("WindowsMediaPlayer2", second.Name);
        Assert.HasCount(1, ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p + "controls"));
        CollectionAssert.AreEqual(
            s_urls,
            ObjectDecks.Load(saved).Slides[0].Controls.Select(static control => control.Properties[0].Value).ToArray());
    }

    [TestMethod]
    public void EmptyBounds_AreRefused()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => slide.Controls.AddWindowsMediaPlayer(default, new Uri("https://example.com/a.wmv")));
    }
}
