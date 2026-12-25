// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Conversion;

/// <summary>Tests of how a document is distributed over slides (T31.25.07, FR-IMP-382 to FR-IMP-384, spec 31 section 6.10).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SlideFlowTests
{
    private static string Slides(Presentation presentation, string html, HtmlSlideImportOptions? options = null)
    {
        return Texts(HtmlImporter.ImportSlides(presentation, html, options).Slides);
    }

    // Each slide as title: text.
    private static string Texts(IEnumerable<Slide> slides)
    {
        return string.Join(" || ", slides.Select(static slide =>
        {
            string title = string.Join('+', slide.Shapes.Shapes.OfType<AutoShape>().Where(IsTitle).Select(static shape => HtmlDeck.Texts(shape.TextBody!.Paragraphs)));
            string rest = string.Join('+', slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => !IsTitle(shape)).Select(static shape => HtmlDeck.Texts(shape.TextBody!.Paragraphs)));
            return title + ": " + rest;
        }));
    }

    private static bool IsTitle(Shape shape)
    {
        return shape.Placeholder?.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle;
    }

    private static SlideLayout Layout(Presentation presentation, SlideLayoutType type)
    {
        return presentation.Layouts.First(layout => layout.LayoutType == type);
    }

    [TestMethod]
    [DataRow("<p>a<p>b", 1, ": a|b")]
    [DataRow("<h1>A</h1><p>a<h1>B</h1><p>b", 1, "A: a || B: b")]
    [DataRow("<p>a<h1>B</h1><p>b", 1, ": a || B: b")]
    [DataRow("<h1>A</h1><h1>B</h1>", 1, "A:  || B: ")]
    [DataRow("<h1>A</h1><h2>B</h2><p>b", 1, "A: B|b")]
    [DataRow("<h1>A</h1><h2>B</h2><p>b", 2, "A:  || B: b")]
    [DataRow("<h1>A</h1><p>a", 0, ": A|a")]
    [DataRow("", 1, "")]
    [Requirement("FR-IMP-382")]
    public void Headings_StartSlides(string html, int level, string expected)
    {
        using var presentation = Presentation.Create();
        Assert.AreEqual(expected, Slides(presentation, html, new HtmlSlideImportOptions { SplitAtHeadingLevel = level }));
    }

    [TestMethod]
    [Requirement("FR-IMP-382")]
    public void Titles_LookLikeThoseOfTheLayout()
    {
        using var presentation = Presentation.Create();
        Slide slide = HtmlImporter.ImportSlides(presentation, "<h1>A <i>b</i></h1><h1 style=\"color:red\">C</h1>").Slides[0];
        Paragraph title = slide.Shapes.Shapes.OfType<AutoShape>().First(IsTitle).TextBody!.Paragraphs.Single();
        Assert.AreEqual("A b{i}", string.Concat(title.Runs.Select(static run => run.Text + HtmlDeck.Describe(run.Properties))));
        Assert.AreEqual(string.Empty, HtmlDeck.Describe(title.Properties));
        title = presentation.Slides[^1].Shapes.Shapes.OfType<AutoShape>().First(IsTitle).TextBody!.Paragraphs.Single();
        Assert.AreEqual("{fill=#FF0000}", HtmlDeck.Describe(title.Runs.Single().Properties));
    }

    [TestMethod]
    [Requirement("FR-IMP-382")]
    public void Layouts_AreChosen()
    {
        using var presentation = Presentation.Create();
        Slide first = HtmlImporter.ImportSlides(presentation, "a").Slides.Single();
        Assert.IsNotNull(SlidePage.FindBody(first.Layout!));
        Assert.Contains(IsTitle, first.Layout!.Shapes.Shapes);
        SlideLayout blank = Layout(presentation, SlideLayoutType.Blank);
        Slide other = HtmlImporter.ImportSlides(presentation, "<h1>A</h1><p>a", new HtmlSlideImportOptions { Layout = blank }).Slides.Single();
        Assert.AreSame(blank, other.Layout);
        Assert.IsTrue(other.Shapes.Shapes.OfType<AutoShape>().Single().IsTextBox);
        Assert.AreEqual(": A|a", Texts([other]));
    }

    [TestMethod]
    [Requirement("FR-IMP-382")]
    public void Slides_GoWhereTheOptionsSay()
    {
        using var presentation = Presentation.Create();
        int before = presentation.Slides.Count;
        _ = Slides(presentation, "<h1>X</h1><h1>Y</h1>");
        _ = Slides(presentation, "<h1>A</h1><h1>B</h1>", new HtmlSlideImportOptions { InsertAt = before + 1 });
        Assert.AreEqual("X:  || A:  || B:  || Y: ", Texts(presentation.Slides.Skip(before)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Slides(presentation, "a", new HtmlSlideImportOptions { InsertAt = 99 }));
    }

    [TestMethod]
    [Requirement("FR-IMP-383")]
    public void AStartSlide_IsFilledFirst()
    {
        using var presentation = Presentation.Create();
        int before = presentation.Slides.Count;
        _ = Slides(presentation, "<h1>S</h1><p>s<h1>T</h1>");
        Slide start = presentation.Slides[before];
        Assert.AreEqual("S: s|a || B: b", Slides(presentation, "<p>a<h1>B</h1><p>b", new HtmlSlideImportOptions { StartSlide = start }));
        Assert.AreEqual("S: s|a || B: b || T: ", Texts(presentation.Slides.Skip(before)));
        Slide empty = presentation.Slides.Add(start.Layout!);
        Assert.AreEqual("E: e", Slides(presentation, "<h1>E</h1><p>e", new HtmlSlideImportOptions { StartSlide = empty }));
        string many = string.Concat(Enumerable.Range(1, 40).Select(static i => "<p>p" + i));
        string[] slides = Slides(presentation, many, new HtmlSlideImportOptions { StartSlide = start }).Split(" || ");
        Assert.IsGreaterThan(1, slides.Length);
        Assert.StartsWith("S (cont.): ", slides[1]);
    }

    [TestMethod]
    [Requirement("FR-IMP-384")]
    public void TooMuchText_ContinuesBetweenParagraphs()
    {
        using var presentation = Presentation.Create();
        var fit = new CountingFit(3);
        string found = Slides(presentation, "<h1>A <b>B</b></h1>" + string.Concat(Enumerable.Range(1, 7).Select(static i => "<p>" + i)), new HtmlSlideImportOptions { TextFit = fit });
        Assert.AreEqual("A B: 1|2|3 || A B (cont.): 4|5|6 || A B (cont.): 7", found);
    }

    [TestMethod]
    [Requirement("FR-IMP-384")]
    public void WithoutAService_TheSpaceIsEstimated()
    {
        using var presentation = Presentation.Create();
        IReadOnlyList<Slide> slides = HtmlImporter.ImportSlides(presentation, "<h1>A</h1>" + string.Concat(Enumerable.Range(1, 100).Select(static i => "<p>" + i))).Slides;
        Assert.IsGreaterThan(4, slides.Count);
        Assert.IsLessThan(30, slides.Count);
        Assert.AreEqual(string.Join('|', Enumerable.Range(1, 100)), string.Join('|', slides.Select(static slide => HtmlDeck.Texts(SlidePage.FindBody(slide)!.TextBody!.Paragraphs))));
        foreach (Slide slide in slides)
        {
            AutoShape body = SlidePage.FindBody(slide)!;
            var room = new TextRoom(body, body.TextBody!);
            Assert.IsTrue(room.Holds(body.TextBody!.Paragraphs.Select((paragraph, i) => room.HeightOf(paragraph, i == 0)).Sum()));
        }
    }

    [TestMethod]
    [DataRow("Aa bb. Cc dd! Ee ff? Gg hh.", 14, "Aa bb. Cc dd!| Ee ff? Gg hh.", DisplayName = "sentences")]
    [DataRow("aa bb cc dd", 6, "aa bb|cc dd", DisplayName = "words")]
    [DataRow("aa e.g. bb cc", 9, "aa e.g.|bb cc", DisplayName = "no sentence ends before a small letter")]
    [DataRow("\u4E00\u4E8C\u3002\u4E09\u56DB\u3002", 4, "\u4E00\u4E8C\u3002|\u4E09\u56DB\u3002")]
    [Requirement("FR-IMP-384")]
    public void ALargeParagraph_IsCut(string text, int most, string expected)
    {
        using var presentation = Presentation.Create();
        string found = Slides(presentation, "<p>" + text, new HtmlSlideImportOptions { TextFit = new CountingFit(int.MaxValue, most) });
        Assert.AreEqual(expected.Replace("| ", "|", StringComparison.Ordinal), string.Join('|', found.Split(" || ").Select(static slide => slide[2..])));
    }

    [TestMethod]
    [Requirement("FR-IMP-384")]
    public void ACutParagraph_KeepsItsFormatting()
    {
        using var presentation = Presentation.Create();
        IReadOnlyList<Slide> slides = HtmlImporter.ImportSlides(presentation, "<ul><li>aa <b>bb cc</b> dd</ul>", new HtmlSlideImportOptions { TextFit = new CountingFit(int.MaxValue, 5) }).Slides;
        Assert.AreEqual("aa bb{b}|cc{b} dd", string.Join('|', slides.Select(static slide => string.Concat(SlidePage.FindBody(slide)!.TextBody!.Paragraphs.Single().Runs.Select(static run => run.Text + HtmlDeck.Describe(run.Properties))))));
        Assert.IsInstanceOfType<Bullet.Character>(SlidePage.FindBody(slides[0])!.TextBody!.Paragraphs[0].Properties.Bullet);
        Assert.IsInstanceOfType<Bullet.None>(SlidePage.FindBody(slides[1])!.TextBody!.Paragraphs[0].Properties.Bullet);
    }

    [TestMethod]
    [Requirement("FR-IMP-384")]
    public void Numbers_GoOnOnTheNextSlide()
    {
        using var presentation = Presentation.Create();
        IReadOnlyList<Slide> slides = HtmlImporter.ImportSlides(presentation, "<ol><li>a<li>b<li>c<li>d</ol>", new HtmlSlideImportOptions { TextFit = new CountingFit(2) }).Slides;
        Assert.AreEqual("1 1|3 3", string.Join('|', slides.Select(static slide => string.Join(' ', SlidePage.FindBody(slide)!.TextBody!.Paragraphs.Select(static paragraph => ((Bullet.AutoNumber)paragraph.Properties.Bullet!).StartAt)))));
    }

    [TestMethod]
    [Requirement("FR-IMP-384")]
    public void Shrink_DeclaresTheScaleOfTheService()
    {
        using var presentation = Presentation.Create();
        string many = string.Concat(Enumerable.Repeat("<p>a", 40));
        Slide slide = HtmlImporter.ImportSlides(presentation, many, new HtmlSlideImportOptions { Overflow = HtmlOverflow.Shrink, TextFit = new CountingFit(3) }).Slides.Single();
        var autofit = (Autofit.Normal)SlidePage.FindBody(slide)!.TextBody!.Properties.Autofit!;
        Assert.AreEqual(Ratio.FromPercent(62.5), autofit.FontScale);
        Assert.AreEqual(Ratio.FromPercent(20), autofit.LineSpacingReduction);
        slide = HtmlImporter.ImportSlides(presentation, many, new HtmlSlideImportOptions { Overflow = HtmlOverflow.Shrink }).Slides.Single();
        Assert.IsNull(((Autofit.Normal)SlidePage.FindBody(slide)!.TextBody!.Properties.Autofit!).FontScale);
        slide = HtmlImporter.ImportSlides(presentation, many, new HtmlSlideImportOptions { Overflow = HtmlOverflow.None }).Slides.Single();
        Assert.HasCount(40, SlidePage.FindBody(slide)!.TextBody!.Paragraphs);
        Assert.IsNull(SlidePage.FindBody(slide)!.TextBody!.Properties.Autofit);
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    [Requirement("TR-IMP-017")]
    public void TooManySlides_FailAndChangeNothing()
    {
        using var presentation = Presentation.Create();
        int before = presentation.Slides.Count;
        var options = new HtmlSlideImportOptions { Content = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxSlides = 5 } } };
        ResourceLimitExceededException error = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Slides(presentation, string.Concat(Enumerable.Repeat("<h1>a</h1>", 6)), options));
        Assert.AreEqual("HtmlImportLimits.MaxSlides", error.LimitId.Name);
        Assert.HasCount(before, presentation.Slides);
        Assert.HasCount(5, HtmlImporter.ImportSlides(presentation, string.Concat(Enumerable.Repeat("<h1>a</h1>", 5)), options).Slides);
    }

    [TestMethod]
    [Requirement("TR-IMP-016")]
    [Requirement("TR-IMP-017")]
    public void AHugeParagraph_StopsAtTheLimit()
    {
        using var presentation = Presentation.Create();
        int before = presentation.Slides.Count;
        foreach (string text in new[] { new string('a', 5_000_000), string.Concat(Enumerable.Repeat("Aa bb. ", 700_000)) })
        {
            Assert.ThrowsExactly<ResourceLimitExceededException>(() => Slides(presentation, text, new HtmlSlideImportOptions { Content = new HtmlImportOptions { Limits = new HtmlImportLimits { MaxSlides = 50 } } }));
        }

        Assert.HasCount(before, presentation.Slides);
    }

    [TestMethod]
    [Requirement("TR-IMP-017")]
    public void AFailureInTheMiddle_ChangesNothing()
    {
        using var presentation = Presentation.Create();
        _ = Slides(presentation, "<h1>S</h1><p>s");
        Slide start = presentation.Slides[^1];
        string before = Texts(presentation.Slides);
        for (int calls = 1; calls < 12; calls += 3)
        {
            var options = new HtmlSlideImportOptions { StartSlide = start, TextFit = new CountingFit(2) { FailsAt = calls } };
            Assert.ThrowsExactly<InvalidOperationException>(() => Slides(presentation, string.Concat(Enumerable.Repeat("<p>a", 20)), options));
            Assert.AreEqual(before, Texts(presentation.Slides));
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-003")]
    public void Progress_ReachesTheEnd()
    {
        using var presentation = Presentation.Create();
        var seen = new List<ProgressInfo>();
        _ = Slides(presentation, "<p>a<p>b", new HtmlSlideImportOptions { Content = new HtmlImportOptions { Progress = new Sink(seen) } });
        Assert.AreEqual(1.0, seen[^1].Fraction);
    }

    [TestMethod]
    public void Report_HasAUnitForEachSlide()
    {
        using var presentation = Presentation.Create();
        HtmlSlidesImportResult result = HtmlImporter.ImportSlides(presentation, "<h1>A</h1><h1>B</h1>");
        Assert.AreEqual(string.Join(' ', result.Slides.Select(slide => "slide:" + (presentation.Slides.IndexOf(slide) + 1))), string.Join(' ', result.Report.Units.Select(static unit => unit.Unit)));
        Assert.IsTrue(result.Report.Units.All(static unit => unit.Created is not null));
    }

    [TestMethod]
    public void Options_AreChecked()
    {
        using var presentation = Presentation.Create();
        using var other = Presentation.Create();
        Slide foreign = other.Slides.Add(other.Layouts[0]);
        HtmlSlideImportOptions[] wrong =
        [
            new() { Content = null! },
            new() { SplitAtHeadingLevel = 7 },
            new() { Overflow = (HtmlOverflow)9 },
            new() { StartSlide = foreign },
            new() { Layout = foreign.Layout },
        ];
        foreach (HtmlSlideImportOptions options in wrong)
        {
            Assert.ThrowsExactly<ArgumentException>(() => HtmlImporter.ImportSlides(presentation, "a", options));
        }
    }

    private sealed class Sink(List<ProgressInfo> seen) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            seen.Add(value);
        }
    }

    /// <summary>A service for which text fits when it has not more than a number of paragraphs and of characters.</summary>
    private sealed class CountingFit(int paragraphs, int characters = int.MaxValue) : ITextFitService
    {
        private int _calls;

        internal int FailsAt { get; init; } = int.MaxValue;

        public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
        {
            if (++_calls >= FailsAt)
            {
                throw new InvalidOperationException("The service failed.");
            }

            TextBody body = ((AutoShape)textOwner).TextBody!;
            bool overflows = body.Paragraphs.Count > paragraphs || body.Paragraphs.Sum(static paragraph => HtmlDeck.Text(paragraph).Length) > characters;
            return new TextFitMeasurement(overflows, overflows ? Ratio.FromPercent(62.5) : Ratio.One, overflows ? Ratio.FromPercent(20) : Ratio.Zero, Length.FromPoints(20 * body.Paragraphs.Count));
        }
    }
}
