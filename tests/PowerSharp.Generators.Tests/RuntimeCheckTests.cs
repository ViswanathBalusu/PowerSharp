// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.Loader;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Templates;
using PowerSharp.Testing;

namespace PowerSharp.Generators.Tests;

/// <summary>What generated code does with a presentation that is not made from its template (T40.29.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-242")]
public sealed class RuntimeCheckTests
{
    private const string Source = """
        public static class Runner
        {
            public static PowerSharp.Slide Run(PowerSharp.Presentation presentation)
            {
                var slide = Test.App.A.Report.AddSlide(presentation);
                slide.Notes.Text = "Text";
                return slide.Slide;
            }
        }
        """;

    private static readonly Lazy<Func<Presentation, Slide>> s_run = new(static () =>
    {
        using Presentation template = Template();
        using var host = new GeneratorHost(Source);
        byte[] assembly = host.Add("A.potx", TemplateFiles.Save(template)).Compile("PS4021", "PS4022");
        using var stream = new MemoryStream(assembly);
        return AssemblyLoadContext.Default.LoadFromStream(stream).GetType("Runner")!.GetMethod("Run")!.CreateDelegate<Func<Presentation, Slide>>();
    });

    [TestMethod]
    public void TheTemplateItself_GivesASlide()
    {
        using Presentation deck = Template();

        Slide slide = s_run.Value(deck);

        Assert.AreSame(deck.Slides[^1], slide);
        Assert.AreEqual("Report", slide.Layout!.Name);
        Assert.AreEqual("Text", ((AutoShape)slide.Shapes.Shapes.Single(static shape => shape.Placeholder is { TypeToken: "body" })).TextBody!.GetPlainText());
    }

    [TestMethod]
    public void ARenamedLayout_IsNamed()
    {
        TemplateMismatchException mismatch = Fails(static deck => Report(deck).Name = "Summary");

        Assert.AreEqual("Report", mismatch.LayoutName);
        Assert.IsNull(mismatch.PlaceholderName);
        Assert.Contains("no layout \"Report\"", mismatch.Message);
    }

    [TestMethod]
    public void ALayoutOfAnotherType_IsNamed()
    {
        TemplateMismatchException mismatch = Fails(static deck => Report(deck).LayoutType = SlideLayoutType.ObjectOnly);

        Assert.AreEqual("Report", mismatch.LayoutName);
        Assert.Contains("not of the type", mismatch.Message);
    }

    [TestMethod]
    public void ARemovedPlaceholder_IsNamedWithItsLayout()
    {
        TemplateMismatchException mismatch = Fails(static deck => Report(deck).Shapes.Shapes.Remove(Notes(deck)));

        Assert.AreEqual("Report", mismatch.LayoutName);
        Assert.AreEqual("Notes", mismatch.PlaceholderName);
        Assert.Contains("\"Report\"", mismatch.Message);
        Assert.Contains("\"Notes\"", mismatch.Message);
    }

    [TestMethod]
    public void APlaceholderOfAnotherType_IsNamed()
    {
        TemplateMismatchException mismatch = Fails(static deck => Notes(deck).Placeholder = Notes(deck).Placeholder!.Value with { Type = PlaceholderType.Picture });

        Assert.AreEqual("Notes", mismatch.PlaceholderName);
    }

    [TestMethod]
    public void WithoutAPresentation_TheArgumentIsNamed()
    {
        Assert.AreEqual("presentation", Assert.ThrowsExactly<ArgumentNullException>(static () => s_run.Value(null!)).ParamName);
    }

    // The presentation stays as it was.
    private static TemplateMismatchException Fails(Action<Presentation> change)
    {
        using Presentation deck = Template();
        change(deck);
        (long version, int slides) = (deck.Version, deck.Slides.Count);
        TemplateMismatchException mismatch = Assert.ThrowsExactly<TemplateMismatchException>(() => s_run.Value(deck));
        Assert.AreEqual((version, slides), (deck.Version, deck.Slides.Count));
        return mismatch;
    }

    private static SlideLayout Report(Presentation deck)
    {
        return deck.Layouts[^1];
    }

    private static Shape Notes(Presentation deck)
    {
        return Report(deck).Shapes.Shapes.Single(static shape => shape.Name == "Notes");
    }

    private static Presentation Template()
    {
        var deck = Presentation.Create();
        SlideLayout layout = deck.Layouts.Add(deck.Masters[0], SlideLayoutType.Custom, "Report");
        var bounds = new Rect2D(Length.FromPoints(50), Length.FromPoints(100), Length.FromPoints(300), Length.FromPoints(100));
        layout.AddPlaceholder(PlaceholderKind.Text, bounds).Name = "Notes";
        return deck;
    }
}
