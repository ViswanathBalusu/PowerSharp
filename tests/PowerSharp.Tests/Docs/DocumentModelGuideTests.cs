// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Docs;

/// <summary>
/// Compiles and runs the code of <c>docs/user/document-model.md</c> (T07.27.01), checks that the article and the copy of its program here are in step, and checks that the
/// relative links of the article lead to files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DOM-001")]
public sealed partial class DocumentModelGuideTests
{
    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        string root = RepositoryRoot();
        var compiled = File.ReadAllLines(Path.Combine(root, "tests", "PowerSharp.Tests", "Docs", "DocumentModelGuideTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(Guide(root)).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [TestMethod]
    public void GuideLinks_LeadToFiles()
    {
        string root = RepositoryRoot();
        string folder = Path.Combine(root, "docs", "user");
        string[] targets = [.. Link().Matches(Guide(root)).Select(static match => match.Groups[1].Value).Where(static target => !target.Contains("://", StringComparison.Ordinal))];

        Assert.AreNotEqual(0, targets.Length);
        foreach (string target in targets)
        {
            string path = Path.GetFullPath(Path.Combine(folder, target.Split('#')[0]));
            Assert.IsTrue(File.Exists(path) || Directory.Exists(path), target);
        }
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)#][^)]*)\)")]
    private static partial Regex Link();

    private static string Guide(string root)
    {
        return File.ReadAllText(Path.Combine(root, "docs", "user", "document-model.md"));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "The repository root was not found.");
        return directory.FullName;
    }

    // The program of the article, block by block. Keep it in step with docs/user/document-model.md.
    [TestMethod]
    public void GuideProgram_RunsAndBehavesAsTheGuideSays()
    {
        // Pages.
        using var deck = Presentation.Create();
        SlideMaster master = deck.Masters[0];
        SlideLayout content = master.Layouts.FindByName("Title and Content")!;
        Slide slide = deck.Slides.Add(content);
        NotesSlide notes = slide.EnsureNotes();
        notes.Text = "Open with the number.";

        // Removing unused layouts.
        int removed = master.Layouts.RemoveUnused();

        // Placeholders and the chain.
        var title = (AutoShape)slide.Shapes.Shapes.First(shape => shape.Placeholder?.Type == PlaceholderType.Title);
        title.TextBody!.SetText("Quarterly results");
        IReadOnlyList<Shape> chain = title.GetPlaceholderChain();

        // Headers and footers.
        slide.HeaderFooter.SetSlideNumberVisible(true);
        slide.HeaderFooter.FooterText = "Internal";
        slide.HeaderFooter.SetFooterVisible(true);

        // Sections.
        Section results = deck.Sections.Add("Results", slide);

        // Comments.
        CommentAuthor reviewer = deck.CommentAuthors.Add("Reviewer", "R");
        Comment comment = slide.Comments.Add(reviewer, "Check the figure.");
        _ = comment.AddReply(reviewer, "Checked.");
        comment.Status = CommentStatus.Resolved;

        // Properties.
        deck.Properties.Core.Title = "Quarterly results";
        deck.Properties.Custom.Set("Cost centre", PropertyValue.From("A-12"));

        // Hyperlinks.
        title.ClickAction = Hyperlink.ToUrl("https://example.com/results");
        HyperlinkRisk risk = title.ClickAction.Classify();

        // Importing slides.
        using var source = Presentation.Create();
        Slide appendix = source.Slides.Add(source.Masters[0].Layouts.FindByName("Title Only")!);
        ImportResult imported = deck.Importer.ImportSlides(source, [appendix], deck.Slides.Count);

        Assert.AreEqual(10, removed);
        Assert.HasCount(2, chain);
        Assert.AreEqual(HyperlinkRisk.ExternalWeb, risk);
        Assert.AreEqual("Results", slide.Section!.Name);
        Assert.HasCount(1, imported.Slides);
        using var saved = new MemoryStream();
        deck.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var reloaded = Presentation.Load(saved);
        Assert.HasCount(2, reloaded.Slides);
        Assert.HasCount(1, reloaded.Slides[0].Comments);
    }
}
