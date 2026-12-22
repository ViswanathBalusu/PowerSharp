// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// Imports, saves and reads back decks (T07.14.07; TR-DOM-008). The matrix is built through the public API; the decks of PowerPoint, with
/// charts, tables, media, comments and animations, come from the corpus. That PowerPoint opens the results without a repair was measured
/// with PowerPoint 16.0 build 20625 and is recorded in corpus/fixtures/import/README.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-DOM-008")]
public sealed class ImporterConformanceTests
{
    [TestMethod]
    [DataRow("match", 1, 11)]
    [DataRow("keep", 2, 13)]
    [DataRow("layout", 1, 11)]
    public void ImportedSlides_AreSavedWithTheExpectedMastersAndLayouts(string policy, int masters, int layouts)
    {
        using Presentation source = Source();
        using var target = Presentation.Create(new CreateOptions { KeepSlides = false });
        var options = new CloneOptions
        {
            Layout = policy switch
            {
                "keep" => ImportLayoutPolicy.KeepSourceFormatting,
                "layout" => ImportLayoutPolicy.UseLayout(target.Masters[0].Layouts[1]),
                _ => ImportLayoutPolicy.MatchDestination,
            },
        };

        ImportResult result = target.Importer.ImportSlides(source, [.. source.Slides], target.Slides.Count, options);
        _ = target.Importer.ImportSlides(source, [.. source.Slides], target.Slides.Count, options);

        Assert.IsEmpty(result.Warnings);
        byte[] package = FixtureRoundTrip.Save(target);
        using Presentation again = Read(package, out List<Diagnostic> found);
        Assert.IsEmpty(found, string.Join("\n", found));
        Assert.HasCount(masters, again.Masters);
        Assert.HasCount(layouts, again.Layouts);
        Assert.AreEqual("One|Two|One|Two", string.Join('|', again.Slides.Select(static slide => slide.GetTitle())));
        Assert.AreSame(again.Slides[3], again.Slides[2].Shapes.Shapes[^1].ClickAction!.TargetSlide);
        Assert.AreEqual("Said", again.Slides[2].Notes!.Text);
        FixtureRoundTrip.AssertNoSemanticDiff(policy, package);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void DecksOfPowerPoint_AreImportedWithoutLoss()
    {
        CorpusFile[] files = [.. Corpus.Query("format:pptx and not malformed").Where(static file => file.Id.StartsWith("team-authored/", StringComparison.Ordinal) && file.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus holds no deck of PowerPoint (corpus fetch has not run).");
        }

        var failures = new List<string>();
        foreach (CorpusFile file in files)
        {
            byte[] package = file.ReadAllBytes();
            foreach (ImportLayoutPolicy policy in new[] { ImportLayoutPolicy.MatchDestination, ImportLayoutPolicy.KeepSourceFormatting })
            {
                try
                {
                    Import(package, policy);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException)
                {
                    failures.Add(file.Id + " " + policy.GetType().Name + ": " + exception.GetType().Name + " " + exception.Message + " " + exception.StackTrace?.Split('\n').FirstOrDefault(static line => line.Contains("PowerSharp", StringComparison.Ordinal))?.Trim());
                }
            }
        }

        Assert.IsEmpty(failures, files.Length + " decks, " + failures.Count + " failures\n" + string.Join("\n", failures));
    }

    private static void Import(byte[] package, ImportLayoutPolicy policy)
    {
        using Presentation source = Read(package, out List<Diagnostic> ofSource);
        if (source.Slides.Count == 0)
        {
            return;
        }

        using var target = Presentation.Create(new CreateOptions { KeepSlides = false });
        // Sections and custom shows are not imported, so a section zoom or a summary zoom is replaced by its picture.
        HashSet<(int Slide, uint Shape)> replaced = [.. source.Slides.SelectMany(static slide => slide.Shapes.Descendants().Where(static shape => shape is SectionZoomFrame or SummaryZoomFrame).Select(shape => (slide.Index, shape.Id)))];
        string expected = Describe(source.Slides, replaced);
        _ = target.Importer.ImportSlides(source, [.. source.Slides], 0, new CloneOptions { Layout = policy });
        Assert.AreEqual(expected, Describe(target.Slides, replaced));

        byte[] saved = FixtureRoundTrip.Save(target);
        using Presentation again = Read(saved, out List<Diagnostic> found);
        string[] own = [.. found.Select(static diagnostic => diagnostic.Code.ToString()).Except(ofSource.Select(static diagnostic => diagnostic.Code.ToString()))];
        Assert.IsEmpty(own, string.Join(' ', found));
        Assert.AreEqual(expected, Describe(again.Slides, replaced));
    }

    private static Presentation Read(byte[] package, out List<Diagnostic> found)
    {
        var sink = new CollectingDiagnosticsSink();
        var presentation = Presentation.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink, MinimumSeverity = DiagnosticSeverity.Warning } });
        _ = Describe(presentation.Slides);
        found = [.. sink.Diagnostics];
        return presentation;
    }
    private static string Describe(IEnumerable<Slide> slides, HashSet<(int Slide, uint Shape)>? replaced = null)
    {
        return string.Join('\n', slides.Select(slide => string.Join(
            '|',
            slide.GetTitle(),
            string.Join(',', slide.Shapes.Descendants().Select(shape => shape.Id + (replaced?.Contains((slide.Index, shape.Id)) == true ? "Replaced" : shape.GetType().Name) + ((shape as AutoShape)?.TextBody?.GetPlainText().Length ?? -1))),
            slide.Notes?.Text,
            string.Join(',', slide.Comments.Select(static comment => comment.Text + comment.Replies.Count)),
            slide.Transition?.Kind,
            slide.Timing is null ? "still" : "animated")));
    }

    private static Presentation Source()
    {
        var deck = Presentation.Create();
        deck.Masters[0].Name = "Other";
        while (deck.Slides.Count > 0)
        {
            deck.Slides.RemoveAt(0);
        }

        foreach ((string title, int layout) in new[] { ("One", 1), ("Two", 5) })
        {
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[layout]);
            ((AutoShape)slide.Shapes.Shapes[0]).TextBody!.SetText(title);
        }

        var box = new Rect2D(Length.FromInches(1), Length.FromInches(3), Length.FromInches(2), Length.FromInches(1));
        deck.Slides[0].EnsureNotes().Text = "Said";
        deck.Slides[0].Shapes.Shapes.AddTextBox(box, "Next").ClickAction = Hyperlink.ToSlide(deck.Slides[1]);
        return deck;
    }
}
