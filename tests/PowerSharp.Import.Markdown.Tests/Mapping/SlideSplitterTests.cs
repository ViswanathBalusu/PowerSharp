// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Mapping;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Mapping;

/// <summary>Tests of the slide splitting (T40.11.01, FR-ENH-061).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-061")]
public sealed class SlideSplitterTests
{
    private const string Document = "intro\n\n# Part\n\n## One\n\ntext\n\n## Two\n";

    [TestMethod]
    [DataRow(MarkdownSplitOn.Auto, "Title1 Section1 Content2 Content1")]
    [DataRow(MarkdownSplitOn.Heading1, "Title1 Content4")]
    [DataRow(MarkdownSplitOn.Heading2, "Title2 Content2 Content1")]
    [DataRow(MarkdownSplitOn.ThematicBreak, "Title5")]
    public void Split_EachMode(MarkdownSplitOn mode, string expected)
    {
        Assert.AreEqual(expected, Shape(Document, mode));
    }

    [TestMethod]
    public void Split_AutoUsesThematicBreaksWhenPresent_AndConsecutiveOnesMakeNoEmptySlide()
    {
        Assert.AreEqual("Title1 Content2", Shape("a\n\n***\n\n---\n\n## One\n\nb\n\n---\n", MarkdownSplitOn.Auto));
        Assert.AreEqual("Content1", Shape("---\n\na\n", MarkdownSplitOn.ThematicBreak));
    }

    private static string Shape(string markdown, MarkdownSplitOn mode)
    {
        IReadOnlyList<SlideChunk> chunks = SlideSplitter.Split(MarkdownParser.Parse(markdown).Document, mode);
        return string.Join(' ', chunks.Select(static chunk => $"{chunk.Kind}{chunk.Blocks.Count}"));
    }
}
