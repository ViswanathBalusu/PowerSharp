// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Text;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// A typed member of the document model or of the text model and the operation that mirrors it do the same work (T11.18.06; IR-DOM-006, FR-TXT-250, FR-ARC-090): both save the same bytes, both leave the
/// same records in the journal and both report the same.
/// </summary>
/// <remarks>
/// The typed calls stand in one change set, as the operations of a batch do. The journal is compared record by record, by its kind and by what it belongs to. An operation may report more than the typed
/// call: the codes of the operations themselves (<c>PSA</c>) are for its caller, who has no exception and no return value to look at.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DOM-006")]
[Requirement("FR-TXT-250")]
[Requirement("FR-ARC-090")]
public sealed class TypedApiEquivalenceTests
{
    private static readonly Dictionary<string, Pair> s_document = new(StringComparer.Ordinal)
    {
        ["setFirstSlideNumber"] = new("""{ "op": "setFirstSlideNumber", "value": 5 }""", static deck => deck.FirstSlideNumber = 5),
        ["setSlideSize"] = new("""{ "op": "setSlideSize", "width": "10in", "height": "8in" }""", static deck => deck.SetSlideSize(new SlideSize(Length.FromInches(10), Length.FromInches(8)))),
        ["deleteSlide"] = new("""{ "op": "deleteSlide", "slides": [ "@B" ] }""", static deck => deck.Slides.Remove(deck.Slides[1])),
        ["moveSlide"] = new("""{ "op": "moveSlide", "slides": [ "@C", "@B" ], "position": 0 }""", static deck => deck.Slides.Move([deck.Slides[1], deck.Slides[2]], 0)),
        ["setSlideHidden"] = new("""{ "op": "setSlideHidden", "slides": [ "@B" ], "hidden": true }""", static deck => deck.Slides[1].Hidden = true),
        ["setSlideName"] = new("""{ "op": "setSlideName", "slides": [ "@B" ], "name": "Middle" }""", static deck => deck.Slides[1].Name = "Middle"),
        ["addSection"] = new("""{ "op": "addSection", "name": "First", "index": 0 }""", static deck => deck.Sections.AddEmpty("First", 0)),
        ["renameSection"] = new("""{ "op": "renameSection", "section": "@2", "name": "Outlook" }""", static deck => deck.Sections[1].Name = "Outlook"),
        ["moveSection"] = new("""{ "op": "moveSection", "section": "@2", "position": 0 }""", static deck => deck.Sections.Move(deck.Sections[1], 0)),
        ["moveSlidesToSection"] = new("""{ "op": "moveSlidesToSection", "slides": [ "@A" ], "section": "@2" }""", static deck => deck.Sections.MoveSlides([deck.Slides[0]], deck.Sections[1])),
        ["renameLayout"] = new("""{ "op": "renameLayout", "layout": "@Y", "name": "Cover" }""", static deck => deck.Masters[0].Layouts[0].Name = "Cover"),
        ["addLayout"] = new("""{ "op": "addLayout", "master": "@M", "type": "titleOnly", "name": "Heading" }""", static deck => deck.Masters[0].Layouts.Add(SlideLayoutType.TitleOnly, "Heading")),
        ["addCustomShow"] = new("""{ "op": "addCustomShow", "name": "Short", "slides": [ "@A", "@C" ] }""", static deck => deck.CustomShows.Add("Short", [deck.Slides[0], deck.Slides[2]])),
        ["setTags"] = new("""{ "op": "setTags", "target": "@B", "set": { "kind": "cover" } }""", static deck => deck.Slides[1].CustomData.Tags["kind"] = "cover"),
    };

    private static readonly Dictionary<string, Pair> s_text = new(StringComparer.Ordinal)
    {
        ["setText"] = new("""{ "op": "setText", "target": "@B/text/para:1", "text": "Costs rose" }""", static deck => TextOps.Body(deck).Paragraphs[1].Text = "Costs rose"),
        ["deleteText"] = new("""{ "op": "deleteText", "target": "@B/text/para:0@0..8" }""", static deck => TextOps.Body(deck).GetRange(0, 8).Delete()),
        ["replaceText"] = new("""{ "op": "replaceText", "find": "grew", "replace": "rose" }""", static deck => deck.ReplaceText("grew", "rose")),
        ["replaceText, of a field"] = new(
            """{ "op": "replaceText", "find": "Page 12", "replace": "x", "includeFields": true }, { "op": "replaceText", "find": "fell", "replace": "rose" }""",
            static deck =>
            {
                Assert.HasCount(1, deck.ReplaceText("Page 12", "x", TextSearchOptions.Default with { IncludeFields = true }).Skipped);
                _ = deck.ReplaceText("fell", "rose");
            }),
        ["highlightText"] = new("""{ "op": "highlightText", "find": "fell", "color": "#FFFF00" }""", static deck => deck.HighlightText("fell", ColorSpec.FromSrgb(0xFF, 0xFF, 0x00))),
        ["moveParagraph"] = new("""{ "op": "moveParagraph", "target": "@B/text/para:2", "toIndex": 0 }""", static deck => TextOps.Body(deck).MoveParagraph(2, 0)),
        ["splitParagraph"] = new("""{ "op": "splitParagraph", "target": "@B/text/para:0@8..8" }""", static deck => TextOps.Body(deck).Paragraphs[0].SplitAt(8)),
        ["mergeParagraphs"] = new("""{ "op": "mergeParagraphs", "target": "@B/text/para:0" }""", static deck => TextOps.Body(deck).Paragraphs[0].MergeWithNext()),
        ["setBullets"] = new("""{ "op": "setBullets", "target": "@B/text/para:1", "bullet": { "kind": "none" } }""", static deck => TextOps.Body(deck).Paragraphs[1].Properties.Bullet = new Bullet.None()),
        ["setTextBodyFormat"] = new("""{ "op": "setTextBodyFormat", "target": "@B", "anchor": "bottom" }""", static deck => TextOps.Body(deck).Properties.Anchor = TextAnchor.Bottom),
        ["copyFormat"] = new(
            """{ "op": "copyFormat", "source": "@B/text/para:0@0..7", "targets": [ "@B/text/para:1@0..5" ] }""",
            static deck => TextOps.Body(deck).Paragraphs[1].GetRange(0, 5).CopyFormatFrom(TextOps.Body(deck).Paragraphs[0].GetRange(0, 7))),
        ["materializeFormatting"] = new("""{ "op": "materializeFormatting", "target": "@B" }""", static deck => TextOps.Body(deck).Materialize()),
        ["removeRedundantFormatting"] = new("""{ "op": "removeRedundantFormatting", "target": "@B" }""", static deck => TextOps.ShapeOf(deck, "B").RemoveRedundantFormatting()),
        ["normalizeRuns"] = new(
            """{ "op": "formatText", "target": "@B/text/para:1@0..5", "normalize": false, "format": { "language": "fr-FR" } }, { "op": "normalizeRuns", "target": "@B", "ignore": [ "language" ] }""",
            static deck =>
            {
                TextOps.Body(deck).Paragraphs[1].GetRange(0, 5).ApplyRunFormat(new RunFormatPatch { Language = "fr-FR" });
                _ = TextOps.Body(deck).NormalizeRuns(new RunNormalizationOptions { IgnoredProperties = [nameof(RunProperties.Language)] });
            }),
    };

    public static IEnumerable<string> DocumentPairs => s_document.Keys;

    public static IEnumerable<string> TextPairs => s_text.Keys;

    [TestMethod]
    [DynamicData(nameof(DocumentPairs))]
    public void DocumentMember_DoesWhatItsOperationDoes(string name)
    {
        using Presentation deck = DocumentOps.Deck();
        string layout = ElementRef.Of(deck.Masters[0].Layouts[0]).ToString();
        AssertSame(ObjectDecks.Save(deck), s_document[name], json => DocumentOps.Json(json.Replace("@Y", layout, StringComparison.Ordinal)));
    }

    [TestMethod]
    [DynamicData(nameof(TextPairs))]
    public void TextMember_DoesWhatItsOperationDoes(string name)
    {
        using Presentation deck = TextOps.Deck();
        AssertSame(ObjectDecks.Save(deck), s_text[name], TextOps.Json);
    }

    private static void AssertSame(byte[] package, Pair pair, Func<string, string> refs)
    {
        (byte[] Bytes, string[] Journal, string[] Codes) typed = Run(package, deck =>
        {
            using ChangeSetScope scope = deck.History!.BeginChangeSet();
            pair.Typed(deck);
            return [];
        });
        (byte[] Bytes, string[] Journal, string[] Codes) mirrored = Run(package, deck =>
        {
            ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{ \"ops\": [ " + refs(pair.Operations) + " ] }");
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));

            // What an operation reports beside the notes of the agent interface comes from the library, which reports it to the document as well.
            return [.. result.Operations.SelectMany(static o => o.Diagnostics).Select(static d => d.Code).Where(static c => !c.StartsWith("PSA", StringComparison.Ordinal))];
        });

        Assert.IsNotEmpty(typed.Journal);
        Assert.AreEqual(string.Join('\n', typed.Journal), string.Join('\n', mirrored.Journal), "The journals differ.");
        Assert.AreEqual(string.Join(' ', typed.Codes), string.Join(' ', mirrored.Codes), "The diagnostics differ.");
        CollectionAssert.AreEqual(typed.Bytes, mirrored.Bytes, "The saved files differ.");
    }

    private static (byte[] Bytes, string[] Journal, string[] Codes) Run(byte[] package, Func<Presentation, string[]> change)
    {
        var sink = new CollectingDiagnosticsSink();
        using var deck = Presentation.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        _ = deck.EnableHistory(HistoryOptions.Default);
        int loaded = sink.Count;

        string[] reported = change(deck);

        string[] codes = [.. sink.Diagnostics.Skip(loaded).Select(static d => d.Code.ToString())];
        CollectionAssert.IsSubsetOf(reported, codes);
        ChangeSet set = deck.History!.ChangeSets.Single();
        Assert.IsTrue(set.IsReversible);
        string[] journal = [.. set.Records.Where(static r => r.Kind != ChangeRecordKind.Tracking).Select(static r => r.Kind + " " + r.Scope.GetType().Name + " " + r.Node?.GetType().Name)];
        return (ObjectDecks.Save(deck), journal, codes);
    }

    private sealed record Pair(string Operations, Action<Presentation> Typed);
}
