// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>Decks from outlines: titles, text, links, notes, sections, layouts and failures (T38.08.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-070")]
[Requirement("FR-AIX-182")]
public sealed class DeckBuilderTests
{
    [TestMethod]
    public void TextOfEveryKind_GoesIntoThePlaceholders()
    {
        using Presentation deck = Build("""
            { "title": "Review", "slides": [
              { "title": "Welcome", "subtitle": "The year", "notes": "Say hello.\nSmile." },
              { "title": "Plan", "bullets": [ { "text": "One **bold**", "items": [ { "text": "Two [site](https://example.com/)" } ] } ] },
              { "title": "Story", "body": "Text in `code`.\n\n1. first\n2. second" } ] }
            """);

        Assert.AreEqual("Review", deck.Properties.Core.Title);
        Assert.AreEqual("Title Slide|Title and Content|Title and Content", string.Join('|', deck.Slides.Select(static slide => slide.Layout!.Name)));
        Assert.AreEqual("Welcome", TextOf(deck.Slides[0], PlaceholderType.CenteredTitle));
        Assert.AreEqual("The year", TextOf(deck.Slides[0], PlaceholderType.Subtitle));
        Assert.AreEqual("Say hello.\nSmile.", deck.Slides[0].Notes!.Text.ReplaceLineEndings("\n"));

        IReadOnlyList<Paragraph> bullets = Body(deck.Slides[1]).Paragraphs;
        Assert.AreEqual((0, 1), (bullets[0].Level, bullets[1].Level));
        Run[] runs = [.. bullets[0].Runs];
        Assert.AreEqual("bold", runs[1].Text);
        Assert.IsTrue(runs[1].Properties.Bold);
        Assert.IsNull(runs[0].Properties.Bold);
        Assert.AreEqual("https://example.com/", bullets[1].Runs.Last().Properties.ClickHyperlink!.Url);
        Assert.IsNull(bullets[0].Properties.Bullet, "The placeholder decides how its bullets look.");

        IReadOnlyList<Paragraph> story = Body(deck.Slides[2]).Paragraphs;
        Assert.AreEqual(BulletKind.None, story[0].GetEffective().Bullet.Kind);
        Assert.AreEqual("Consolas", story[0].Runs.ElementAt(1).Properties.Latin!.Typeface);
        Assert.IsTrue(story.Skip(1).All(static p => p.GetEffective().Bullet.Kind == BulletKind.AutoNumber));
    }

    [TestMethod]
    [DataRow("""{ "title": "a", "subtitle": "b" }""", "Title Slide", DisplayName = "title")]
    [DataRow("""{ "kind": "section", "title": "a", "subtitle": "b" }""", "Section Header", DisplayName = "section")]
    [DataRow("""{ "title": "a", "body": "b" }""", "Title and Content", DisplayName = "body")]
    [DataRow("""{ "title": "a", "left": { "body": "b" }, "right": { "body": "c" } }""", "Two Content", DisplayName = "two columns")]
    [DataRow("""{ "title": "a", "left": { "heading": "x", "body": "b" }, "right": { "heading": "y", "body": "c" } }""", "Comparison", DisplayName = "comparison")]
    [DataRow("""{ "title": "a", "table": { "rows": [["1"]] } }""", "Title and Content", DisplayName = "table")]
    [DataRow("""{ }""", "Blank", DisplayName = "blank")]
    public void TheLayout_FollowsTheContent(string slide, string layout)
    {
        using Presentation deck = Build("{ \"slides\": [" + slide + "] }");
        Assert.AreEqual(layout, deck.Slides[0].Layout!.Name);
        Assert.IsFalse(deck.Slides[0].Shapes.Descendants().OfType<AutoShape>().Any(static shape => shape.Placeholder is not null && string.IsNullOrEmpty(shape.TextBody?.GetPlainText())), "No empty placeholder stays.");
    }

    [TestMethod]
    [Requirement("FR-ENH-064")]
    [DataRow("Two Content", "Two Content")]
    [DataRow(" two content ", "Two Content")]
    [DataRow("Blank", "Blank")]
    [DataRow("", "Title and Content")]
    public void ANamedLayout_IsUsedAndLosesNoContent(string name, string expected)
    {
        DeckBuildResult result = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Layout = name, Title = "Head", Body = "Text" }] });
        using Presentation deck = result.Presentation!;

        Assert.AreEqual(expected, deck.Slides.Single().Layout!.Name);
        Assert.AreEqual(expected, result.Report.Slides[0].Slides[0].Layouts[0].Name);
        Assert.AreEqual("Head|Text", string.Join('|', deck.Slides[0].Shapes.Descendants().OfType<AutoShape>().Select(static shape => shape.TextBody!.GetPlainText())));
        Assert.IsEmpty(result.Report.Warnings);
    }

    [TestMethod]
    [Requirement("FR-ENH-064")]
    [Requirement("FR-AIX-014")]
    public void AnUnknownLayout_IsAWarningAndTheBestOneIsUsed()
    {
        string name = "No" + (char)0x202E + "ne";
        DeckBuildResult result = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Title = "One" }, new OutlineSlide { Layout = name, Title = "Head", Body = "Text" }] });
        using Presentation deck = result.Presentation!;

        Assert.AreEqual("Title and Content", deck.Slides[1].Layout!.Name);
        OpError warning = result.Report.Warnings.Single();
        Assert.AreEqual("PSA0712", warning.Code);
        Assert.AreEqual("/slides/1/layout", warning.JsonPointer);
        Assert.Contains(@"'No\u202Ene'", warning.Message);
        Assert.Contains("'Two Content'", warning.Hint!);
    }

    [TestMethod]
    [Requirement("FR-ENH-064")]
    public void AContinuation_TakesTheNamedLayoutOnlyWhenItHoldsTheContent()
    {
        string body = string.Join("\n\n", Enumerable.Range(0, 60).Select(static i => "Paragraph " + i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        using Presentation two = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Layout = "Two Content", Title = "Head", Body = body }] }).Presentation!;
        using Presentation blank = DeckBuilder.Build(new DeckOutline { Slides = [new OutlineSlide { Layout = "Blank", Title = "Head", Body = body }] }).Presentation!;

        Assert.IsGreaterThan(1, two.Slides.Count);
        Assert.IsTrue(two.Slides.All(static slide => slide.Layout!.Name == "Two Content"));
        Assert.IsGreaterThan(1, blank.Slides.Count);
        Assert.AreEqual("Blank", blank.Slides[0].Layout!.Name);
        Assert.IsTrue(blank.Slides.Skip(1).All(static slide => slide.Layout!.Name == "Title and Content"));
    }

    [TestMethod]
    public void ContentWithoutALayout_ContinuesOnTheNextSlide()
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson("""
            { "slides": [ { "title": "All", "body": "a", "left": { "body": "b" }, "right": { "body": "c" }, "notes": "n" } ] }
            """));
        using Presentation deck = result.Presentation!;
        Assert.AreEqual("All|All (cont.)", string.Join('|', deck.Slides.Select(static slide => TextOf(slide, PlaceholderType.Title))));
        Assert.AreEqual("abc", string.Concat(deck.Slides.SelectMany(static slide => slide.Shapes.Descendants().OfType<AutoShape>().Skip(1)).Select(static shape => shape.TextBody!.GetPlainText())));
        Assert.IsNull(deck.Slides[1].Notes);
        Assert.HasCount(2, result.Report.Slides.Single().Slides);
    }

    [TestMethod]
    public void Sections_HoldTheirSlides()
    {
        using Presentation deck = Build("""
            { "slides": [ { "title": "Start" } ], "sections": [
              { "name": "One", "slides": [ { "title": "a" }, { "title": "b" } ] }, { "name": "Empty" }, { "name": "Two", "slides": [ { "title": "c" } ] } ] }
            """);
        Assert.AreEqual(
            "Default Section 1|One 2|Empty 0|Two 1",
            string.Join('|', deck.Sections.Select(static section => section.Name + " " + section.Slides.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    public void TheTemplate_GivesItsLayoutsAndStaysAsItIs()
    {
        using var template = Presentation.Create();
        _ = template.Slides.Add(template.Masters[0].Layouts[0]);
        template.Masters[0].Layouts[1].Name = "House style";
        long version = template.Version;
        var outline = DeckOutline.FromJson("""{ "template": "house", "slides": [ { "title": "a", "body": "b" } ] }""");
        using Presentation deck = DeckBuilder.Build(outline, new BuildOptions { ResolveTemplate = name => name == "house" ? template : null }).Presentation!;

        Assert.HasCount(1, deck.Slides);
        Assert.AreEqual("House style", deck.Slides[0].Layout!.Name);
        Assert.HasCount(1, template.Slides);
        Assert.AreEqual(version, template.Version);
    }

    [TestMethod]
    [DataRow("""{ "template": "none", "slides": [] }""", "PSA3806", "/template")]
    [DataRow("""{ "theme": "none", "slides": [] }""", "PSA3806", "/theme")]
    [DataRow("""{ "slides": [ { "title": "ok" } ], "sections": [ { "name": "s", "slides": [ { "image": { "source": "x.png" } } ] } ] }""", "PSA1402", "/sections/0/slides/0/image/source")]
    public void AFailure_LeavesNoDeck(string json, string code, string item)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(json));
        Assert.IsNull(result.Presentation);
        OpError error = result.Report.Errors.Single();
        Assert.AreEqual(code, error.Code);
        Assert.AreEqual(item, error.JsonPointer);
        Assert.IsEmpty(result.Report.Slides);
        using var document = JsonDocument.Parse(result.Report.ToJson());
        Assert.AreEqual(item, document.RootElement.GetProperty("errors")[0].GetProperty("item").GetString());
    }

    [TestMethod]
    public void AThemeByName_IsUsed()
    {
        string name = PowerSharp.Themes.BuiltInThemes.Names[^1];
        using Presentation deck = Build("{ \"theme\": " + JsonSerializer.Serialize(name) + ", \"slides\": [ { \"title\": \"a\" } ] }");
        Assert.AreEqual(PowerSharp.Themes.BuiltInThemes.Get(name).Name, deck.DescribeTemplate().Themes[0].Name);
    }

    [TestMethod]
    [DataRow("short")]
    [DataRow("long")]
    [DataRow("table")]
    [Requirement("FR-AIX-050")]
    public void TheOutlineCorpus_PassesTheStructuralLint(string name)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(OutlineCorpus.Get(name)));
        using Presentation deck = result.Presentation!;
        Assert.IsEmpty(result.Report.Lint!.Findings.Where(static finding => finding.Severity >= DiagnosticSeverity.Warning).Select(static finding => finding.RuleId + " " + finding.Message).ToArray());

        using var saved = new MemoryStream();
        deck.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var again = Presentation.Load(saved);
        Assert.HasCount(deck.Slides.Count, again.Slides);
    }

    private static Presentation Build(string json)
    {
        DeckBuildResult result = DeckBuilder.Build(DeckOutline.FromJson(json));
        Assert.IsEmpty(result.Report.Errors.Select(static error => error.Message).ToArray());
        return result.Presentation!;
    }

    private static string TextOf(Slide slide, PlaceholderType type)
    {
        return slide.Shapes.Descendants().OfType<AutoShape>().Single(shape => shape.Placeholder?.Type == type).TextBody!.GetPlainText();
    }

    private static TextBody Body(Slide slide)
    {
        return slide.Shapes.Descendants().OfType<AutoShape>().Single(static shape => shape.Placeholder is { Type: PlaceholderType.Object }).TextBody!;
    }
}
