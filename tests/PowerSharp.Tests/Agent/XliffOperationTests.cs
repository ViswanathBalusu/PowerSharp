// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>exportXliff</c> and the operation <c>importXliff</c> (T40.19.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class XliffOperationTests
{
    private static readonly Rect2D s_box = new(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(50));

    [TestMethod]
    [Requirement("FR-ENH-140")]
    [Requirement("FR-ENH-141")]
    public void AnExportWithTargets_IsAppliedToTheDeck()
    {
        using Presentation deck = Deck("One", "Two");
        long version = deck.Version;
        ExportXliffResult export = ExportXliffTool.Run(deck, "de-DE");
        Assert.IsNull(export.ErrorCode, export.ErrorMessage);
        Assert.AreEqual(version, deck.Version);
        Assert.Contains("trgLang=\"de-DE\"", export.Xliff!);

        ApplyResult result = deck.Apply([new ImportXliffOperation { Xliff = Translate(export.Xliff!) }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual("<One>|<Two>", Texts(deck));
        Assert.HasCount(2, result.Operations[0].Changed);
        Assert.AreEqual("""{"units":2,"updated":2,"unchanged":0,"notApplied":0}""", result.Operations[0].Data!.Value.GetRawText());
        Assert.AreEqual("de-DE", ((Run)Shapes(deck)[0].TextBody!.Paragraphs[0].Items[0]).Properties.Language);
    }

    [TestMethod]
    public void ADryRun_ChangesNothing()
    {
        using Presentation deck = Deck("One", "Two");
        long version = deck.Version;
        var operation = new ImportXliffOperation { Xliff = Translate(ExportXliffTool.Run(deck, "de").Xliff!) };

        ApplyResult result = deck.Apply([operation], new ApplyOptions { DryRun = true });

        Assert.IsEmpty(result.Errors);
        Assert.HasCount(2, result.Operations[0].Changed);
        Assert.AreEqual("One|Two", Texts(deck));
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    [DataRow("not xml")]
    [DataRow("<xliff/>")]
    [DataRow("<!DOCTYPE xliff [<!ENTITY a 'b'>]><xliff xmlns=\"urn:oasis:names:tc:xliff:document:2.0\" version=\"2.1\" srcLang=\"en\"><file id=\"f\"/></xliff>")]
    [DataRow("<!DOCTYPE xliff SYSTEM \"file:///etc/hosts\"><xliff/>")]
    [Requirement("FR-ENH-404")]
    public void AMalformedDocument_FailsWithPsa4008(string xliff)
    {
        using Presentation deck = Deck("One");
        long version = deck.Version;

        ApplyResult result = deck.Apply([new ImportXliffOperation { Xliff = xliff }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA4008", error.Code);
        Assert.AreEqual("/ops/0/xliff", error.JsonPointer);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void AnEmptyText_IsRefusedByTheSchema()
    {
        using Presentation deck = Deck("One");

        OpError error = Assert.ContainsSingle(deck.Apply([new ImportXliffOperation { Xliff = "" }]).Errors);

        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/0/xliff", error.JsonPointer);
    }

    [TestMethod]
    public void TargetsWithoutATargetLanguage_FailWithPsa4008()
    {
        using Presentation deck = Deck("One");

        ApplyResult result = deck.Apply([new ImportXliffOperation { Xliff = Translate(ExportXliffTool.Run(deck).Xliff!) }]);

        Assert.AreEqual("PSA4008", Assert.ContainsSingle(result.Errors).Code);
        Assert.AreEqual("One", Texts(deck));
    }

    [TestMethod]
    public void AUnitThatDoesNotFit_IsAWarningAndTheOthersAreApplied()
    {
        using Presentation deck = Deck("One", "Two");
        string xliff = Translate(ExportXliffTool.Run(deck, "de").Xliff!);
        Shapes(deck)[1].TextBody!.Paragraphs[0].Text = "Changed";

        ApplyResult result = deck.Apply([new ImportXliffOperation { Xliff = xliff }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual("<One>|Changed", Texts(deck));
        OperationDiagnostic warning = Assert.ContainsSingle(result.Operations[0].Diagnostics);
        Assert.AreEqual("PSA4008", warning.Code);
        Assert.AreEqual(1, result.Operations[0].Data!.Value.GetProperty("notApplied").GetInt32());

        // The same document again finds no text to change.
        Assert.IsEmpty(deck.Apply([new ImportXliffOperation { Xliff = xliff }]).Operations[0].Changed);
    }

    [TestMethod]
    public void ALaterFailure_TakesTheTranslationBack()
    {
        using Presentation deck = Deck("One");
        string xliff = Translate(ExportXliffTool.Run(deck, "de").Xliff!);

        ApplyResult result = deck.Apply([new ImportXliffOperation { Xliff = xliff }, new ImportXliffOperation { Xliff = "<x/>" }]);

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("One", Texts(deck));
    }

    [TestMethod]
    public void ARightToLeftLanguage_SetsTheDirectionUnlessAskedNotTo()
    {
        foreach (bool? set in new bool?[] { null, false })
        {
            using Presentation deck = Deck("One");
            string xliff = Translate(ExportXliffTool.Run(deck, "ar").Xliff!);

            _ = deck.Apply([new ImportXliffOperation { Xliff = xliff, SetRtlDirection = set }]);

            Assert.AreEqual(set is null, Shapes(deck)[0].TextBody!.Paragraphs[0].Properties.RightToLeft == true);
        }
    }

    [TestMethod]
    public void Granularity_Shape_JoinsTheParagraphs()
    {
        using Presentation deck = Deck("One\nTwo");

        Assert.AreEqual(2, Units(ExportXliffTool.Run(deck, null, "paragraph").Xliff!));
        Assert.AreEqual(1, Units(ExportXliffTool.Run(deck, null, "shape").Xliff!));
        Assert.AreEqual(ExportXliffTool.Run(deck).Xliff, ExportXliffTool.Run(deck, null, "paragraph").Xliff);

        static int Units(string xliff)
        {
            return xliff.Split("<unit ").Length - 1;
        }
    }

    [TestMethod]
    [DataRow("not a tag", null, "/language")]
    [DataRow("", null, "/language")]
    [DataRow("de", "word", "/granularity")]
    public void AnInvalidRequest_FailsWithPsa3805(string? language, string? granularity, string expected)
    {
        using Presentation deck = Deck("One");

        ExportXliffResult result = ExportXliffTool.Run(deck, language, granularity);

        Assert.AreEqual("PSA3805", result.ErrorCode);
        Assert.AreEqual(expected, result.JsonPointer);
        Assert.IsNull(result.Xliff);
    }

    [TestMethod]
    public void TheOperation_IsReadFromJsonAndADryRunReportsTheRealRun()
    {
        var kit = new OperationTestKit(new OperationEngine(OperationRegistry.Core));
        using Presentation deck = Deck("One");
        string xliff = Translate(ExportXliffTool.Run(deck, "de").Xliff!);

        _ = kit.DryRunThenRealRun(deck, new ImportXliffOperation { Xliff = xliff });

        Assert.AreEqual("<One>", Texts(deck));
        string json = "{\"ops\":[{\"op\":\"importXliff\",\"xliff\":\"<x/>\",\"setRtlDirection\":false}]}";
        Assert.AreEqual("PSA4008", kit.ApplyJson(deck, json).Result.Errors[0].Code);
    }

    // Puts a target into every segment; the text of these decks has no inline codes.
    private static string Translate(string xliff)
    {
        return System.Text.RegularExpressions.Regex.Replace(xliff, "<source([^>]*)>([^<]*)</source>", static match => match.Value + "<target" + match.Groups[1].Value + ">&lt;" + match.Groups[2].Value + "&gt;</target>");
    }

    private static AutoShape[] Shapes(Presentation deck)
    {
        return [.. deck.Slides[0].Shapes.Shapes.Cast<AutoShape>()];
    }

    private static string Texts(Presentation deck)
    {
        return string.Join('|', Shapes(deck).Select(static shape => string.Join('\n', shape.TextBody!.Paragraphs.Select(static paragraph => paragraph.Text))));
    }

    private static Presentation Deck(params string[] texts)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        foreach (string text in texts)
        {
            _ = slide.Shapes.Shapes.AddTextBox(s_box, text);
        }

        return presentation;
    }
}
