// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Import.Markdown;
using PowerSharp.Inspection;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The samples of the guides about Markdown, accessibility, inspection and sanitization (T40.39.03). <c>powersharp-eng run-samples</c> compares what they print.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-ENH-060")]
[Requirement("FR-ENH-080")]
[Requirement("FR-ENH-220")]
public sealed partial class MarkdownSanitizeSampleTests
{
    [TestMethod]
    public void TheMarkdownSample_WritesTheDeckAndTheReport()
    {
        using var folder = new TestTempDirectory();
        Run("PowerSharp.Samples.MarkdownToDeck", folder.Path);

        using var deck = Presentation.Load(Path.Combine(folder.Path, "plan.pptx"));
        Assert.HasCount(6, deck.Slides);
        Assert.AreEqual("Plan for next year", deck.Properties.Core.Title);
        Assert.AreEqual("Say thank you first.\nThen the numbers.", deck.Slides[1].Notes!.Text);
        Assert.IsTrue(deck.Slides[2].Shapes.Descendants().OfType<Table>().Single().Options.FirstRow, "The first row is the header.");
        Assert.AreEqual("Four bars, each higher than the one before", deck.Slides[3].Shapes.Descendants().OfType<PictureFrame>().Single().AltText);
        Assert.AreEqual("Title Only", deck.Slides[5].Layout!.Name);
        Assert.Contains("1.1.1", File.ReadAllText(Path.Combine(folder.Path, "accessibility.md")));
    }

    // Nothing of what was masked or removed is in any part of the file.
    [TestMethod]
    public void TheSanitizeSample_LeavesNothingBehind()
    {
        using var folder = new TestTempDirectory();
        Run("PowerSharp.Samples.Sanitize", folder.Path);

        string path = Path.Combine(folder.Path, "contact.pptx");
        using (ZipArchive zip = ZipFile.OpenRead(path))
        {
            foreach (ZipArchiveEntry entry in zip.Entries)
            {
                using Stream part = entry.Open();
                using var copy = new MemoryStream();
                part.CopyTo(copy);
                string text = Encoding.UTF8.GetString(copy.ToArray());
                foreach (string secret in (string[])["Alex", "alex@example.com", "C-104711", "not agreed"])
                {
                    Assert.DoesNotContain(secret, text, entry.FullName);
                }
            }
        }

        using var deck = Presentation.Load(path);
        Assert.HasCount(1, deck.Slides);
        Assert.AreEqual(0, deck.Inspect().GetTotalCount(InspectionCategory.SpeakerNotes));
    }

    // The blocks of the guides that are no C#: the directives and the request.
    [TestMethod]
    public void TheOtherBlocksOfTheGuides_DoWhatTheyShow()
    {
        MarkdownImportResult imported = MarkdownImporter.Import("## One\n\nText\n\n" + Block("markdown-to-deck.md", "markdown"));
        using Presentation deck = imported.Presentation!;
        Assert.IsEmpty(imported.Report.Notes);
        Assert.AreEqual("Title Only", deck.Slides[0].Layout!.Name);
        Assert.AreEqual("Say thank you first.\nThen the numbers.", deck.Slides[0].Notes!.Text);

        Shape shape = deck.Slides[0].Shapes.Shapes[0];
        string request = Block("accessibility.md", "json").Replace("slide:256/shape:4", ElementRef.Of(shape).ToString(), StringComparison.Ordinal);
        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, request);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual("Sales grow in every quarter", shape.AltText);
    }

    // An operation that is refused leaves the deck as it was and shows only in what the sample prints.
    [TestMethod]
    [DoNotParallelize]
    [DataRow("PowerSharp.Samples.MarkdownToDeck")]
    [DataRow("PowerSharp.Samples.Sanitize")]
    public void TheSample_PrintsItsTranscript(string sample)
    {
        using var folder = new TestTempDirectory();
        using var printed = new StringWriter();
        TextWriter console = Console.Out;
        try
        {
            Console.SetOut(printed);
            Run(sample, folder.Path);
        }
        finally
        {
            Console.SetOut(console);
        }

        string expected = File.ReadAllText(Path.Combine(Testing.Corpus.Corpus.Default.RepositoryRoot, "samples", sample, sample + ".expected.txt"));
        Assert.AreEqual(expected.ReplaceLineEndings("\n").TrimEnd(), printed.ToString().ReplaceLineEndings("\n").TrimEnd());
    }

    private static string Block(string guide, string language)
    {
        string text = File.ReadAllText(Path.Combine(Testing.Corpus.Corpus.Default.RepositoryRoot, "docs", "guides", guide)).ReplaceLineEndings("\n");
        return Fence().Matches(text).Single(match => match.Groups[1].Value == language).Groups[2].Value;
    }

    private static void Run(string sample, string folder)
    {
        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { folder }]);
    }

    [GeneratedRegex("^```(\\w+)\n(.*?)^```", RegexOptions.Singleline | RegexOptions.Multiline, 1000)]
    private static partial Regex Fence();
}
