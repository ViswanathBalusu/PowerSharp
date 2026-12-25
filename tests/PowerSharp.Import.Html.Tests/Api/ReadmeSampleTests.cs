// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Html.Tests.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Api;

/// <summary>The samples of the README of the package, which have to compile and work.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReadmeSampleTests
{
    [TestMethod]
    public void HtmlIntoAText()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3)));
        HtmlImportResult result = HtmlImporter.ImportParagraphs(box.TextBody!, "<p>Sales <b>grew</b>.</p><ul><li>North</li><li>South</li></ul>");
        Assert.AreEqual("Sales grew.|North|South", HtmlDeck.Texts(result.Paragraphs));
    }

    [TestMethod]
    public void HtmlIntoSlides()
    {
        using var presentation = Presentation.Create();
        HtmlSlidesImportResult result = HtmlImporter.ImportSlides(presentation, "<h1>Plan</h1><p>We grow.</p><table><tr><th>Region</th><th>Sales</th></tr><tr><td>North</td><td>12</td></tr></table>");
        Assert.HasCount(1, result.Slides);
        Assert.AreEqual(1, result.Report.Units[0].Tables);
    }
}
