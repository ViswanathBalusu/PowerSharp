// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Import;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of <c>importSlides</c> (T07.19.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-404")]
public sealed class ImportSlidesOperationTests
{
    private static readonly byte[] s_source = Source();

    private static ApplyOptions Options(Presentation source)
    {
        return ApplyOptions.Default with { SourceDecks = new Dictionary<string, Presentation> { ["q3"] = source } };
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ByHandle_IsAsTheTypedImport()
    {
        using var source = Presentation.Load(s_source);
        string first = ElementRef.Of(source.Slides[0]).ToString();
        string second = ElementRef.Of(source.Slides[1]).ToString();

        ApplyResult result = Same(
            $$"""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "{{second}}", "{{first}}" ], "position": 1, "layoutPolicy": "keepSourceFormatting", "includeComments": false }""",
            deck => deck.Importer.ImportSlides(source, [source.Slides[1], source.Slides[0]], 1, new CloneOptions { Layout = ImportLayoutPolicy.KeepSourceFormatting, IncludeComments = false }),
            Options(source));
        Assert.HasCount(2, result.Operations[0].Created.Where(static item => item.ToString().StartsWith("slide:", StringComparison.Ordinal)).ToArray());

        _ = Same(
            """{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all", "layoutPolicy": "useLayout", "layout": { "type": "titleOnly" }, "includeNotes": false, "section": "@1" }""",
            deck => deck.Importer.ImportSlides(
                source,
                [.. source.Slides],
                3,
                new CloneOptions { Layout = ImportLayoutPolicy.UseLayout(deck.Masters[0].Layouts.FindByName("Title Only")!), IncludeNotes = false, TargetSection = deck.Sections[0] }),
            Options(source));
    }

    [TestMethod]
    public void NotesMaster_ComesFromTheSource_OnlyWhenAsked()
    {
        using var source = Presentation.Load(s_source);
        source.EnsureNotesMaster().Theme.Name = "Notes of the source";
        source.NotesMaster!.Shapes.Shapes[0].Name = "Marked";
        using Presentation deck = Deck();
        deck.EnsureNotesMaster().Theme.Name = "Notes of the deck";

        Assert.AreEqual(ApplyStatus.Applied, Import(deck, source, replace: null).Status);
        Assert.AreEqual("Notes of the deck", deck.NotesMaster!.Theme.Name);

        ApplyResult result = Import(deck, source, replace: true);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        CollectionAssert.Contains(result.Operations[0].Changed.Select(static item => item.ToString()).ToArray(), "notesMaster");
        using Presentation again = ImportDecks.Reload(deck);
        Assert.AreEqual("Notes of the source", again.NotesMaster!.Theme.Name);
        Assert.AreEqual("Marked", again.NotesMaster.Shapes.Shapes[0].Name);
        Assert.AreEqual(source.NotesMaster.Shapes.Shapes.Count, again.NotesMaster.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void NotesMaster_OfASourceWithoutOne_GoesUnlessASlideHasNotes()
    {
        using var source = Presentation.Create();
        using Presentation deck = Deck();
        _ = deck.EnsureNotesMaster();
        foreach (Slide slide in deck.Slides)
        {
            slide.RemoveNotes();
        }

        _ = deck.Slides[0].EnsureNotes();
        Assert.IsTrue(Import(deck, source, replace: true).Succeeded);
        Assert.IsNotNull(deck.NotesMaster);

        deck.Slides[0].RemoveNotes();
        ApplyResult result = Import(deck, source, replace: true);
        Assert.IsNull(deck.NotesMaster);
        Assert.AreEqual("notesMaster", result.Operations[0].Deleted.Single().ToString());
    }

    [TestMethod]
    public void WarningsOfTheImport_AreThoseOfTheOperation()
    {
        using var source = Presentation.Load(s_source);
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, Read($$"""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "{{ElementRef.Of(source.Slides[0])}}" ] }"""), Options(source));

        // The first slide links to the two that are left behind.
        CollectionAssert.AreEqual((string[])["PS0717", "PS0717"], Codes(result), string.Join(" | ", result.Operations[0].Diagnostics.Select(static item => item.Code + " " + item.Ref + " " + item.Message)));
        Assert.AreEqual("Slide A", deck.Slides[^1].GetTitle());
    }

    [TestMethod]
    public void ByBlob_ReadsAnEmbeddedDeck()
    {
        using Presentation deck = Deck();
        string blob = deck.Blobs.Add(s_source).ToString();
        ApplyResult result = Engine.Apply(deck, Read($$"""{ "op": "importSlides", "source": { "blob": "blob:{{blob[..12]}}" }, "slides": "all", "position": 0 }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.HasCount(6, deck.Slides);

        // The source is closed when the batch ends; the copies need nothing of it.
        using Presentation again = ImportDecks.Reload(deck);
        CollectionAssert.AreEqual((string[])["Slide A", "Slide B", "Slide C", "Slide A", "Slide B", "Slide C"], ImportDecks.Titles(again));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ABlobThatIsNoDeck_IsNotAvailable()
    {
        using Presentation deck = Deck();
        string blob = deck.Blobs.Add("no deck at all"u8).ToString();
        long version = deck.Version;
        ApplyResult result = Engine.Apply(deck, Read($$"""{ "op": "importSlides", "source": { "blob": "{{blob}}" }, "slides": "all" }"""));

        Assert.AreEqual("PSA0714", result.Errors.Single().Code);
        Assert.AreEqual(version, deck.Version);
        _ = Error("""{ "op": "importSlides", "source": { "blob": "0123456789abcdef" }, "slides": "all" }""", "PSA0714", "/source/blob");
        _ = Error("""{ "op": "importSlides", "source": { "blob": "xyz" }, "slides": "all" }""", "PSA0714", "/source/blob");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void UnknownHandleAndRefs_AreRefused()
    {
        using var source = Presentation.Load(s_source);
        ApplyOptions options = Options(source);
        OpError handle = Error("""{ "op": "importSlides", "source": { "handle": "q4" }, "slides": "all" }""", "PSA0714", "/source/handle", options);
        CollectionAssert.AreEqual((string[])["q3"], handle.Expected.ToArray());
        OpError reference = Error("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "slide:9999" ] }""", "PSA0715", "/slides/0", options);
        CollectionAssert.Contains(reference.Expected.ToArray(), ElementRef.Of(source.Slides[2]).ToString());
        _ = Error("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": [ "deck" ] }""", "PSA0715", "/slides/0", options);
        _ = Error("""{ "op": "importSlides", "source": { }, "slides": "all" }""", "PSA3805", "/source", options);
        _ = Error("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all", "layoutPolicy": "useLayout" }""", "PSA3805", "/layout", options);
        _ = Error("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all", "position": 9 }""", "PSA3806", "/position", options);
    }

    [TestMethod]
    public void TheDeckItself_IsNoSource()
    {
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all" }"""), Options(deck));

        Assert.AreEqual("PSA0714", result.Errors.Single().Code);
        StringAssert.Contains(result.Errors[0].Hint, "duplicateSlide", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AFailingBatch_TakesTheImportBack()
    {
        using var source = Presentation.Load(s_source);
        byte[] before = ImportDecks.Save(source);
        _ = Error(
            """{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all", "layoutPolicy": "keepSourceFormatting" }, { "op": "deleteSlide", "slides": [ "slide:9999" ] }""",
            "PSA3803",
            "/slides/0",
            Options(source));
        CollectionAssert.AreEqual(before, ImportDecks.Save(source), "The import changed the source.");
    }

    private static byte[] Source()
    {
        using Presentation deck = ImportDecks.Create();
        deck.Masters[0].Theme.Name = "Other look";
        return ImportDecks.Save(deck);
    }

    private static ApplyResult Import(Presentation deck, Presentation source, bool? replace)
    {
        string member = replace is { } value ? ", \"replaceNotesMaster\": " + (value ? "true" : "false") : string.Empty;
        return Engine.Apply(deck, Read("""{ "op": "importSlides", "source": { "handle": "q3" }, "slides": "all" """ + member + " }"), Options(source));
    }
}
