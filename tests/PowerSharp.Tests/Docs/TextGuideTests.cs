// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Docs;

/// <summary>
/// Compiles and runs the code of the guides in <c>docs/user/text</c> (T11.27.01). The blocks of each guide are one program, copied into one method below; a second
/// test checks that no line of a guide is missing here. The expected values are what the guides say, written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-141")]
public sealed partial class TextGuideTests
{
    [TestMethod]
    [DataRow("model")]
    [DataRow("inheritance")]
    [DataRow("agent-text")]
    [DataRow("search-replace")]
    public void GuideCode_IsTheCodeThatThisTestCompiles(string name)
    {
        string root = RepositoryRoot();
        var compiled = File.ReadAllLines(Path.Combine(root, "tests", "PowerSharp.Tests", "Docs", "TextGuideTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(File.ReadAllText(Path.Combine(root, "docs", "user", "text", name + ".md"))).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [TestMethod]
    public void ModelProgram_RunsAndBehavesAsTheGuideSays()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(4)), "Plan");
        TextBody body = box.EnsureTextBody();
        body.SetText("Revenue plan\nCosts and risks");
        Paragraph first = body.Paragraphs[0];
        Run year = first.AppendRun(" 2026");
        year.Properties.Bold = true;
        year.Properties.Size = Length.FromPoints(28);
        _ = first.AppendLineBreak();
        _ = first.AppendRun("Draft");
        Paragraph added = body.AddParagraph("Next steps");
        added.IncreaseLevel();
        Paragraph second = added.SplitAt(4);
        added.MergeWithNext();
        body.MoveParagraph(body.Paragraphs.Count - 1, 0);
        _ = body.NormalizeRuns();
        int removed = first.RemoveRedundantFormatting();
        body.SetMarkdown("**Bold** and *italic*\n\n- one\n- two");
        string markdown = body.ToMarkdown();

        Assert.IsNotNull(second);
        Assert.IsGreaterThanOrEqualTo(0, removed);
        Assert.Contains("**Bold**", markdown, StringComparison.Ordinal);
    }

    [TestMethod]
    public void InheritanceProgram_RunsAndBehavesAsTheGuideSays()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Total");
        TextBody body = box.EnsureTextBody();
        var run = (Run)body.Paragraphs[0].Items[0];
        Length? declared = run.Properties.Size;
        Length effective = run.GetEffective().Size;
        EffectiveExplanation explanation = run.GetEffective().Explain(RunProperty.Size);
        SourceLevel before = explanation.Source;
        run.Properties.Size = Length.FromPoints(30);
        SourceLevel after = run.GetEffective().Explain(RunProperty.Size).Source;
        SourceLevel alignment = body.Paragraphs[0].GetEffective().Explain(ParagraphProperty.Alignment).Source;
        EffectiveBullet bullet = body.Paragraphs[0].GetEffectiveBullet();

        Assert.IsNull(declared);
        Assert.IsGreaterThan(Length.Zero, effective);
        Assert.AreNotEqual(SourceLevel.Declared, before);
        Assert.AreEqual(SourceLevel.Declared, after);
        Assert.AreNotEqual(SourceLevel.Declared, alignment);
        Assert.IsNotNull(bullet);
    }

    [TestMethod]
    public void AgentTextGuideProgram_RunsAndBehavesAsTheGuideSays()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "x");
        TextBody body = box.EnsureTextBody();
        body.SetText("Revenue\nCosts");
        _ = body.Paragraphs[0].AppendLineBreak();
        _ = body.Paragraphs[0].AppendRun("by region");
        string text = AgentText.GetText(body);
        int length = AgentText.GetLength(body);
        int bodyOffset = AgentText.ToBodyOffset(body, 1, 2);
        bool found = AgentText.TryGetParagraphOffset(body, bodyOffset, out int paragraph, out int offset);
        bool boundary = AgentText.IsBoundary(body, bodyOffset);
        TextRange range = body.GetRange(0, 7);

        Assert.AreEqual("Revenue\nby region\nCosts", text);
        Assert.AreEqual(text.Length, length);
        Assert.IsTrue(found && boundary);
        Assert.AreEqual(1, paragraph);
        Assert.AreEqual(2, offset);
        Assert.AreEqual(7, range.Length);
    }

    [TestMethod]
    public void SearchReplaceProgram_RunsAndBehavesAsTheGuideSays()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Revenue 2025 and revenue 2026");
        TextSearchResult matches = presentation.FindText("revenue");
        TextSearchResult exact = presentation.FindText("revenue", new TextSearchOptions { MatchCase = true, WholeWords = true });
        string context = matches[0].Context;
        bool isComplete = matches.Skipped.Count == 0;
        TextReplaceResult result = presentation.ReplaceText("revenue", "income", replaceOptions: new ReplaceOptions { PreserveCase = true });
        int count = result.Replaced;
        var regex = new TextSearchOptions { UseRegex = true, RegexTimeout = TimeSpan.FromSeconds(1) };
        _ = presentation.ReplaceText(@"20(\d\d)", "FY$1", regex);
        int highlighted = box.EnsureTextBody().HighlightText("income", ColorSpec.FromSrgb(255, 255, 0));

        Assert.HasCount(2, matches);
        Assert.IsTrue(isComplete);
        Assert.HasCount(1, exact);
        Assert.Contains("Revenue", context, StringComparison.Ordinal);
        Assert.AreEqual(2, count);
        Assert.AreEqual("Income FY25 and income FY26", AgentText.GetText(box.EnsureTextBody()));
        Assert.AreEqual(2, highlighted);
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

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
}
