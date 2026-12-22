// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>The layouts of the template view (T38.07.02) and the capacity estimate without fonts (T38.07.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TemplateLayoutsTests
{
    [TestMethod]
    [Requirement("FR-AIX-020")]
    [Requirement("FR-DOM-406")]
    public void TheDefaultTemplate_IsDescribed()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;

        TemplateView view = presentation.DescribeTemplate();

        Assert.AreEqual(
            "Title Slide title, Title and Content bullets, Section Header section, Two Content twoColumn, Comparison comparison, Title Only closing, Blank blank, "
            + "Content with Caption quote, Picture with Caption picture, Title and Vertical Text bullets, Vertical Title and Text bullets",
            string.Join(", ", view.Layouts.Select(static layout => layout.Name + " " + char.ToLowerInvariant(layout.Hint.ToString()![0]) + layout.Hint.ToString()![1..])));
        CollectionAssert.AreEqual(presentation.Masters[0].Layouts.Select(ElementRef.Of).ToArray(), view.Layouts.Select(static layout => layout.Ref).ToArray());
        TemplateLayout comparison = view.Layouts[4];
        Assert.AreEqual(SlideLayoutType.TwoTextAndTwoObjects, comparison.Type);
        Assert.AreEqual("Title,Body,Object,Body,Object,DateTime,Footer,SlideNumber", string.Join(',', comparison.Placeholders.Select(static placeholder => placeholder.Role)));
        Assert.AreEqual(version, presentation.Version);
    }

    /// <summary>A layout placeholder without bounds and size of its own takes them from the master.</summary>
    [TestMethod]
    [Requirement("FR-AIX-020")]
    [Requirement("FR-AIX-120")]
    public void Bounds_Sizes_AndCapacities_AreEffective()
    {
        using var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        var masterBody = (AutoShape)master.Shapes.Shapes.First(static shape => shape.Placeholder?.Type == PlaceholderType.Body);
        SlideLayout layout = master.Layouts[1];
        var body = (AutoShape)layout.Shapes.Shapes.First(static shape => shape.Placeholder is { Type: PlaceholderType.Object or PlaceholderType.Body });
        body.Transform = null;
        masterBody.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(50), Length.FromPoints(100)), new Size2D(Length.FromPoints(420), Length.FromPoints(250)), null, null, null);
        masterBody.TextBody!.Properties.InsetLeft = masterBody.TextBody.Properties.InsetRight = Length.FromPoints(10);
        masterBody.TextBody.Properties.InsetTop = masterBody.TextBody.Properties.InsetBottom = Length.FromPoints(5);
        master.TextStyles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Length.FromPoints(20);
        master.TextStyles.Body.GetOrCreateLevel(0).MarginLeft = Length.FromPoints(20);

        TemplatePlaceholder described = presentation.DescribeTemplate().Layouts[1].Placeholders.First(placeholder => placeholder.Index == body.Placeholder!.Value.EffectiveIndex);

        Assert.AreEqual(new Rect2D(Length.FromPoints(50), Length.FromPoints(100), Length.FromPoints(420), Length.FromPoints(250)), described.Bounds);
        Assert.AreEqual(20.0, described.FontSizePoints);

        // 240 points of height hold ten lines of 24; 380 points of width hold 38 characters of 10.
        Assert.AreEqual(10, described.CapacityLines);
        Assert.AreEqual(380, described.CapacityCharacters);
    }

    [TestMethod]
    [Requirement("FR-AIX-020")]
    public void APicturePlaceholder_HasNoTextFields()
    {
        using var presentation = Presentation.Create();

        TemplatePlaceholder picture = presentation.DescribeTemplate().Layouts.SelectMany(static layout => layout.Placeholders).First(static placeholder => placeholder.Role == PlaceholderType.Picture);

        Assert.IsNotNull(picture.Bounds);
        Assert.AreEqual((null, null, null), (picture.FontSizePoints, picture.CapacityCharacters, picture.CapacityLines));
    }

    /// <summary>The templates that PowerPoint made: every layout is there, and placeholders with a size say what they hold.</summary>
    [TestMethod]
    [Requirement("FR-AIX-020")]
    public void CorpusTemplates_AreDescribed()
    {
        CorpusFile[] files = [.. CorpusApi.Query("format:potx").Where(static file => file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no template (corpus fetch has not run).");
        }

        foreach (CorpusFile file in files)
        {
            using Stream stream = file.OpenRead();
            using var presentation = Presentation.Load(stream);

            TemplateView view = presentation.DescribeTemplate();

            Assert.HasCount(presentation.Masters.Sum(static master => master.Layouts.Count), view.Layouts, file.Id);
            foreach (TemplatePlaceholder placeholder in view.Layouts.SelectMany(static layout => layout.Placeholders))
            {
                Assert.IsNotNull(placeholder.Bounds, file.Id);
                Assert.IsTrue(placeholder.FontSizePoints is null or (>= 1 and <= 200), file.Id);
                Assert.AreEqual(placeholder.FontSizePoints is null, placeholder.CapacityCharacters is null, file.Id);
            }

            TemplateLayout title = view.Layouts.First(static layout => layout.Type == SlideLayoutType.Title);
            Assert.AreEqual(SlideKind.Title, title.Hint);
            Assert.IsGreaterThan(10, title.Placeholders[0].CapacityCharacters!.Value);
        }
    }
}
