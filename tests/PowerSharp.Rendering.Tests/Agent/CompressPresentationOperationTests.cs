// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Compression;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary><c>compressPresentation</c> and <c>removeUnusedMedia</c> (T34.11.01), and the rules about what they save (T34.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-200")]
public sealed class CompressPresentationOperationTests
{
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    [Requirement("FR-LOW-060")]
    public void CompressPresentation_DoesEveryStep_AndSaysWhatItDid()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        PresentationImage unused = deck.Add(CompressionDeck.Png(100, 50));

        // The new deck has a master of its own beside that of the slide, which gets a second layout.
        SlideMaster used = deck.Presentation.Masters[1];
        used.Layouts.AddClone(used.Layouts[0]).Preserve = false;

        ApplyResult result = deck.Presentation.Apply([new CompressPresentationOperation { Images = new ImageCompressionJson { TargetPpi = Ppi("96") } }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreSame(used, deck.Presentation.Masters.Single());
        Assert.HasCount(1, used.Layouts);
        PresentationImage left = deck.ImageOf(frame);
        Assert.AreEqual((192, 96), (left.Info.PixelWidth, left.Info.PixelHeight));
        Assert.AreSame(left, deck.Presentation.Images.Single(), "The image that nothing uses and the one before the compression are gone.");

        JsonElement data = result.Operations[0].Data!.Value;
        Assert.AreEqual((1, 1), (data.GetProperty("removedMasters").GetInt32(), data.GetProperty("removedLayouts").GetInt32()));
        Assert.AreEqual(image.ByteLength, data.GetProperty("images").GetProperty("bytesBefore").GetInt64());
        Assert.AreEqual(left.ByteLength, data.GetProperty("images").GetProperty("bytesAfter").GetInt64());
        Assert.IsGreaterThanOrEqualTo(unused.ByteLength, data.GetProperty("removedMediaBytes").GetInt64());
        Assert.IsFalse(data.TryGetProperty("fonts", out _));
    }

    [TestMethod]
    public void CompressPresentation_LeavesOutWhatIsTurnedOff()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        PresentationImage unused = deck.Add(CompressionDeck.Png(100, 50));

        // Nothing is left to do that needs a service.
        ApplyResult result = deck.Presentation.Apply(
            [new CompressPresentationOperation { CompressImages = false, SubsetFonts = false, RemoveUnusedMasters = false, RemoveUnusedLayouts = false, RemoveUnusedMedia = false }], ApplyOptions.Default);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.HasCount(2, deck.Presentation.Masters);
        Assert.AreSame(image, deck.ImageOf(frame));
        Assert.IsTrue(deck.Presentation.Images.Contains(unused));
    }

    [TestMethod]
    public void CompressPresentation_ChecksItsParametersAndTheServices()
    {
        using var deck = new CompressionDeck();
        _ = deck.Picture(deck.Add(CompressionDeck.Png(80, 40)), CompressionDeck.Inch, CompressionDeck.Inch);
        (string Code, string Pointer, CompressPresentationOperation Operation)[] invalid =
        [
            ("PSA1412", "/images/targetPpi", new() { Images = new ImageCompressionJson { TargetPpi = Ppi("35") } }),
            ("PSA1412", "/images/jpegQuality", new() { Images = new ImageCompressionJson { JpegQuality = 101 } }),
        ];
        foreach ((string code, string pointer, CompressPresentationOperation operation) in invalid)
        {
            OpError error = deck.Presentation.Apply([operation], s_services).Errors[0];
            Assert.AreEqual(code, error.Code);
            StringAssert.EndsWith(error.JsonPointer, pointer, StringComparison.Ordinal);
        }

        Assert.AreEqual(ApplyStatus.Rejected, deck.Presentation.Apply([new CompressPresentationOperation { CompressImages = false, Images = new ImageCompressionJson() }], s_services).Status);
        Assert.AreEqual("PSA1413", deck.Presentation.Apply([new CompressPresentationOperation()], ApplyOptions.Default).Errors[0].Code);
        Assert.AreEqual(ApplyStatus.Applied, deck.Presentation.Apply([new CompressPresentationOperation { CompressImages = false }], ApplyOptions.Default).Status, "A deck without embedded fonts needs no service for them.");
    }

    [TestMethod]
    public void CompressPresentation_InADryRun_ChangesNothing()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        PresentationImage unused = deck.Add(CompressionDeck.Png(100, 50));

        foreach (DeckOperation operation in (DeckOperation[])[new CompressPresentationOperation(), new RemoveUnusedMediaOperation()])
        {
            ApplyResult result = deck.Presentation.Apply([operation], s_services with { DryRun = true });

            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
            Assert.HasCount(2, deck.Presentation.Masters);
            Assert.AreSame(image, deck.ImageOf(frame));
            Assert.IsTrue(deck.Presentation.Images.Contains(unused));
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-067")]
    public void RemoveUnusedMedia_KeepsWhatIsUsed_AndCountsTheRest()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(80, 40));
        PictureFrame frame = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);
        PresentationImage unused = deck.Add(CompressionDeck.Png(100, 50));
        string expected = "{\"removedMedia\":1,\"bytes\":" + unused.ByteLength.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";

        ApplyResult result = deck.Presentation.Apply([new RemoveUnusedMediaOperation()], ApplyOptions.Default);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(expected, result.Operations[0].Data!.Value.GetRawText());
        Assert.AreSame(image, deck.Presentation.Images.Single());
        Assert.AreSame(image, deck.ImageOf(frame));
    }

    [TestMethod]
    public void CompressPresentation_CanBeUndone_AndTheDeckSaves()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(800, 400));
        PictureFrame frame = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);
        AgentInterface.History.PresentationHistory history = deck.Presentation.EnableHistory(new AgentInterface.History.HistoryOptions());

        ApplyResult result = deck.Presentation.Apply([new CompressPresentationOperation { Images = new ImageCompressionJson { TargetPpi = Ppi("96") } }], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.AreEqual(192, deck.ImageOf(frame).Info.PixelWidth);
        _ = history.Undo();

        // The picture shows its first image again although the collection no longer listed it.
        Assert.AreEqual(800, deck.ImageOf(frame).Info.PixelWidth);
        using var file = new System.IO.MemoryStream(deck.Save(null, RenderingLayoutServices.Default));
        using var reopened = Presentation.Load(file);
        Assert.AreEqual(800, reopened.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single().Image!.Value.Resolve(reopened).Info.PixelWidth);
    }

    [TestMethod]
    public void RemoveUnusedMedia_InABatchThatFails_LeavesTheDeckWhole()
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(80, 40)), CompressionDeck.Inch, CompressionDeck.Inch);
        string request = "{ \"ops\": [ { \"op\": \"deleteElement\", \"targets\": [ \"" + ElementRef.Of(frame) + "\" ] }, { \"op\": \"removeUnusedMedia\" }, { \"op\": \"deleteElement\", \"targets\": [ \"" + ElementRef.Of(frame) + "\" ] } ] }";

        ApplyResult result = deck.Presentation.Apply(RequestReader.Read(request, OperationRegistry.Core, null).Request!.Operations, s_services);

        Assert.AreNotEqual(ApplyStatus.Applied, result.Status);
        PictureFrame back = deck.Slide.Shapes.Shapes.OfType<PictureFrame>().Single();
        Assert.AreEqual(80, deck.ImageOf(back).Info.PixelWidth);
        using var file = new System.IO.MemoryStream(deck.Save(null, RenderingLayoutServices.Default));
        using var reopened = Presentation.Load(file);
        Assert.AreEqual(80, reopened.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single().Image!.Value.Resolve(reopened).Info.PixelWidth);
    }

    [TestMethod]
    [Requirement("FR-LOW-201")]
    public void Psl3401_AnImageThatNoUseNeeds_IsReportedAndFixed()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(900, 450));
        _ = deck.Picture(image, CompressionDeck.Inch / 2, CompressionDeck.Inch / 4);
        PictureFrame largest = deck.Picture(image, 2 * CompressionDeck.Inch, CompressionDeck.Inch);

        LintFinding finding = Assert.ContainsSingle(Lint(deck.Presentation, "PSL3401"));

        Assert.AreEqual(ElementRef.Of(largest), finding.Ref);
        Assert.AreEqual(DiagnosticSeverity.Info, finding.Severity);
        StringAssert.Contains(finding.Message, "900 by 450 pixels; its largest use needs 440 by 220.", StringComparison.Ordinal);
        ApplyResult result = deck.Presentation.Apply([.. finding.SuggestedOps], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Lint(deck.Presentation, "PSL3401"));
        Assert.AreEqual(440, deck.ImageOf(largest).Info.PixelWidth);
    }

    [TestMethod]
    [Requirement("FR-LOW-201")]
    [DataRow(880, 440, 2.0, 0, DisplayName = "Exactly twice the pixels")]
    [DataRow(900, 440, 2.0, 0, DisplayName = "More than twice in one direction only")]
    [DataRow(900, 450, 2.1, 0, DisplayName = "One use needs the pixels")]
    [DataRow(120, 60, 0.1, 0, DisplayName = "A small file")]
    [DataRow(900, 450, 2.0, 1)]
    public void Psl3401_HasThresholds(int width, int height, double inches, int expected)
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(width, height));
        _ = deck.Picture(image, CompressionDeck.Inch / 10, CompressionDeck.Inch / 20);
        _ = deck.Picture(image, (long)(inches * CompressionDeck.Inch), (long)(inches * CompressionDeck.Inch / 2));

        Assert.HasCount(expected, Lint(deck.Presentation, "PSL3401"));
    }

    [TestMethod]
    [Requirement("FR-LOW-201")]
    public void Psl3403_ALargeDeck_IsReportedAndFixed()
    {
        using var deck = new CompressionDeck();
        _ = deck.Picture(deck.Add(CompressionDeck.Png(900, 450)), CompressionDeck.Inch, CompressionDeck.Inch / 2);
        LintOptions options = Only("PSL3403", ("maxFileMegabytes", 0.5));

        Assert.IsEmpty(Lint(deck.Presentation, "PSL3403"));
        LintFinding finding = Assert.ContainsSingle(new DeckLinter().Lint(deck.Presentation, options).Findings);

        Assert.AreEqual(ElementRef.Deck, finding.Ref);
        Assert.IsInstanceOfType<CompressPresentationOperation>(Assert.ContainsSingle(finding.SuggestedOps));
        ApplyResult result = deck.Presentation.Apply([.. finding.SuggestedOps], s_services);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(new DeckLinter().Lint(deck.Presentation, options).Findings);
    }

    [TestMethod]
    [Requirement("FR-LOW-201")]
    public void Psl3402_AWholeFont_IsReportedAndFixed()
    {
        using var deck = new FontLintDeck();
        _ = deck.Box("abc");
        Embed(deck, FontLintDeck.Main, 0);

        LintFinding finding = deck.FixAndRecheck("PSL3402");

        // The space is always kept.
        StringAssert.Contains(finding.Message, "The deck uses 4 of the 95 characters of the embedded font Main Font.", StringComparison.Ordinal);
        Assert.IsTrue(deck.Presentation.Fonts.EmbeddedFonts.Single().IsSubset);
    }

    [TestMethod]
    [Requirement("FR-LOW-201")]
    public void Psl3402_LeavesFontsThatAreUsedOrMustStayWhole()
    {
        using var used = new FontLintDeck();
        _ = used.Box("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");
        Embed(used, FontLintDeck.Main, 0);
        Assert.IsEmpty(used.Findings("PSL3402"));

        // The no-subsetting bit of OS/2.
        using var whole = new FontLintDeck();
        _ = whole.Box("abc");
        Embed(whole, FontLintDeck.Main, 0x0100);
        Assert.IsEmpty(whole.Findings("PSL3402"));
    }

    private static void Embed(FontLintDeck deck, string family, ushort permissions)
    {
        string data = "data:font/ttf;base64," + Convert.ToBase64String(EmbeddingTestFont.Create(family, fsType: permissions));
        ApplyResult result = deck.Presentation.Apply(
            [new AgentInterface.Operations.Fonts.EmbedFontOperation { Data = data, Scope = FontEmbeddingScope.AllCharacters }], new ApplyOptions { Layout = RenderingLayoutServices.Create(deck.Fonts) });
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    private static LintFinding[] Lint(Presentation presentation, string rule)
    {
        return [.. new DeckLinter().Lint(presentation, Only(rule)).Findings];
    }

    private static LintOptions Only(string rule, params (string Name, double Value)[] thresholds)
    {
        return new LintOptions { OnlyEnabledRules = true }.WithRule(rule, new LintRuleSettings { Enabled = true, Thresholds = thresholds.ToDictionary(static item => item.Name, static item => item.Value) });
    }

    private static TargetPpiJson Ppi(string json)
    {
        return new TargetPpiJson(JsonElement.Parse(json));
    }
}
