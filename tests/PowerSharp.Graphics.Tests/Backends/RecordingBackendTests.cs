// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Backends;

// FR-DLS-078: the recording backend captures capability negotiation and the calls of a document; the null backend accepts everything.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-078")]
[Requirement("FR-DLS-072")]
[Requirement("FR-DLS-101")]
public sealed class RecordingBackendTests
{
    private static DisplayList Page(int index, bool withContent = true)
    {
        var builder = new DisplayListBuilder(
            new SizeF(960f, 540f),
            new PageInfo(PageKind.Slide, index, "Slide " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new ColorF(1f, 1f, 1f, 1f));
        if (withContent)
        {
            PathId path = builder.AddPath(BuilderFixtures.Triangle);
            PaintId paint = builder.AddPaint(BuilderFixtures.Red);
            builder.FillPath(path, paint);
        }

        return builder.Build();
    }

    // ------------------------------------------------------------------ the recorded sequence

    [TestMethod]
    public void TwoPageDocument_RecordsBeginPagesAndEndInOrder()
    {
        var backend = new RecordingBackend();
        var info = new DocumentInfo("Q3 review", "A. Author", "en-US", 2, structureTreeWanted: true);
        DisplayList first = Page(0);
        DisplayList second = Page(1, withContent: false);

        BackendRunner.Render(backend, info, [first, second], null, default);

        List<string> expected =
        [
            "BeginDocument title=\"Q3 review\" author=\"A. Author\" language=en-US pages=2 structure=True",
            "RenderPage 0 Slide 0 \"Slide 1\": 960 x 540 pt, 1 commands: FillPath",
            "RenderPage 1 Slide 1 \"Slide 2\": 960 x 540 pt, 0 commands",
            "EndDocument",
        ];
        CollectionAssert.AreEqual(expected, backend.Calls.ToList());
        Assert.AreEqual(
            "BeginDocument title=\"Q3 review\" author=\"A. Author\" language=en-US pages=2 structure=True\n"
            + "RenderPage 0 Slide 0 \"Slide 1\": 960 x 540 pt, 1 commands: FillPath\n"
            + "RenderPage 1 Slide 1 \"Slide 2\": 960 x 540 pt, 0 commands\n"
            + "EndDocument\n",
            backend.GetCallsText());
    }

    [TestMethod]
    public void TwoPageDocument_KeepsTheArgumentsOfEveryCall()
    {
        var backend = new RecordingBackend();
        var info = new DocumentInfo("T");
        using var source = new CancellationTokenSource();
        DisplayList first = Page(0);
        DisplayList second = Page(1);

        BackendRunner.Render(backend, info, [first, second], null, source.Token);

        Assert.HasCount(4, backend.Recorded);
        CollectionAssert.AreEqual(
            new[] { RecordedCallKind.BeginDocument, RecordedCallKind.RenderPage, RecordedCallKind.RenderPage, RecordedCallKind.EndDocument },
            backend.Recorded.Select(call => call.Kind).ToArray());
        Assert.AreSame(info, backend.Recorded[0].Info);
        Assert.AreSame(first, backend.Recorded[1].Page);
        Assert.AreSame(second, backend.Recorded[2].Page);
        Assert.AreEqual(source.Token, backend.Recorded[1].Token);
        Assert.IsNull(backend.Recorded[3].Info);
        Assert.IsNull(backend.Recorded[3].Page);
        Assert.AreSame(first, backend.Pages[0]);
        Assert.AreSame(second, backend.Pages[1]);
        Assert.AreSame(info, backend.Info);
        Assert.AreEqual(1, backend.EndedDocumentCount);
        Assert.IsFalse(backend.IsDocumentOpen);
        Assert.AreEqual(backend.Calls[2], backend.Recorded[2].Text);
    }

    [TestMethod]
    public void BeginDocument_WritesAMissingFieldAsADash()
    {
        var backend = new RecordingBackend();

        backend.BeginDocument(DocumentInfo.Default);

        Assert.AreEqual("BeginDocument title=- author=- language=- pages=- structure=False", backend.Calls[0]);
    }

    [TestMethod]
    public void RenderedDocumentsCanFollowEachOther()
    {
        var backend = new RecordingBackend();

        BackendRunner.Render(backend, [Page(0)], null, default);
        BackendRunner.Render(backend, [Page(0), Page(1)], null, default);

        Assert.AreEqual(2, backend.EndedDocumentCount);
        Assert.AreEqual(3, backend.Pages.Count);
        Assert.AreEqual(2, backend.Calls.Count(call => call.StartsWith("BeginDocument", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ capabilities

    [TestMethod]
    public void Capabilities_DefaultToEveryFlag()
    {
        var backend = new RecordingBackend();

        Assert.AreEqual(RecordingBackend.AllCapabilities, backend.Capabilities);
        foreach (BackendCapabilities flag in Enum.GetValues<BackendCapabilities>())
        {
            Assert.IsTrue(backend.Capabilities.HasFlag(flag), flag.ToString());
        }

        Assert.AreEqual(13, Enum.GetValues<BackendCapabilities>().Count(flag => flag != BackendCapabilities.None));
    }

    [TestMethod]
    public void Capabilities_AreConfigurable()
    {
        var backend = new RecordingBackend(BackendCapabilities.Links | BackendCapabilities.TextAsGlyphs);

        Assert.AreEqual(BackendCapabilities.Links | BackendCapabilities.TextAsGlyphs, backend.Capabilities);

        backend.Capabilities = BackendCapabilities.None;

        Assert.AreEqual(BackendCapabilities.None, backend.Capabilities);
    }

    [TestMethod]
    public void Capabilities_CanBeNoneExplicitly()
    {
        Assert.AreEqual(BackendCapabilities.None, new RecordingBackend(BackendCapabilities.None).Capabilities);
    }

    [TestMethod]
    public void Capabilities_CannotChangeDuringADocument()
    {
        var backend = new RecordingBackend();
        backend.BeginDocument(DocumentInfo.Default);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => backend.Capabilities = BackendCapabilities.None);

        backend.EndDocument();
        backend.Capabilities = BackendCapabilities.None;
        Assert.AreEqual(BackendCapabilities.None, backend.Capabilities);
    }

    [TestMethod]
    public void CapabilityReads_CountTheNegotiationWithoutChangingTheCallSequence()
    {
        var backend = new RecordingBackend();
        Assert.AreEqual(0, backend.CapabilityReads);

        BackendRunner.Render(backend, [Page(0)], null, default);

        Assert.IsGreaterThan(0, backend.CapabilityReads);
        Assert.HasCount(3, backend.Calls);
    }

    // ------------------------------------------------------------------ page text

    [TestMethod]
    public void PageFormatter_ReplacesTheTextOfEveryPage()
    {
        var backend = new RecordingBackend(pageFormatter: page => "commands=" + page.CommandCount);
        backend.BeginDocument(DocumentInfo.Default);

        backend.RenderPage(Page(4), default);

        Assert.AreEqual("RenderPage 4 commands=1", backend.Calls[1]);
    }

    [TestMethod]
    public void DescribePage_ListsTheOpcodesInOrder()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.PushTransform(System.Numerics.Matrix3x2.CreateTranslation(1f, 2f));
        builder.PopTransform();

        string text = RecordingBackend.DescribePage(builder.Build());

        StringAssert.EndsWith(text, ": 100 x 100 pt, 2 commands: PushTransform PopTransform");
    }

    // ------------------------------------------------------------------ call order and cancellation

    [TestMethod]
    public void APageOutsideADocumentIsRejectedAndNotRecorded()
    {
        var backend = new RecordingBackend();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => backend.RenderPage(Page(0), default));

        Assert.IsEmpty(backend.Calls);
        Assert.IsEmpty(backend.Pages);
    }

    [TestMethod]
    public void ASecondBeginBeforeTheEndIsRejected()
    {
        var backend = new RecordingBackend();
        backend.BeginDocument(DocumentInfo.Default);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => backend.BeginDocument(DocumentInfo.Default));

        Assert.HasCount(1, backend.Calls);
    }

    [TestMethod]
    public void AnEndWithoutABeginIsRejected()
    {
        var backend = new RecordingBackend();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => backend.EndDocument());

        Assert.IsEmpty(backend.Calls);
    }

    [TestMethod]
    public void ACanceledTokenStopsThePageBeforeItIsRecorded()
    {
        var backend = new RecordingBackend();
        using var source = new CancellationTokenSource();
        backend.BeginDocument(DocumentInfo.Default);
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => backend.RenderPage(Page(0), source.Token));

        Assert.HasCount(1, backend.Calls);
        Assert.IsEmpty(backend.Pages);
    }

    [TestMethod]
    public void CancellationAfterPageTwoStopsTheRunnerAndSkipsEndDocument()
    {
        using var source = new CancellationTokenSource();
        var backend = new RecordingBackend { OnRenderPage = (page, _) => { if (page.Info.Index == 1) { source.Cancel(); } } };

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => BackendRunner.Render(backend, [Page(0), Page(1), Page(2)], null, source.Token));

        Assert.HasCount(3, backend.Calls);
        Assert.IsTrue(backend.Calls[2].StartsWith("RenderPage 1 ", StringComparison.Ordinal));
        Assert.IsTrue(backend.IsDocumentOpen);
        Assert.AreEqual(0, backend.EndedDocumentCount);
    }

    [TestMethod]
    public void AHookThatThrowsPropagatesAfterTheCallWasRecorded()
    {
        var failure = new InvalidOperationException("page 1 failed");
        var backend = new RecordingBackend { OnRenderPage = (page, _) => { if (page.Info.Index == 1) { throw failure; } } };

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => BackendRunner.Render(backend, [Page(0), Page(1), Page(2)], null, default));

        Assert.AreSame(failure, thrown);
        Assert.HasCount(3, backend.Calls);
    }

    [TestMethod]
    public void TheDocumentHooksRunAfterTheCallIsRecorded()
    {
        var seen = new List<string>();
        var backend = new RecordingBackend();
        backend.OnBeginDocument = _ => seen.Add("begin:" + backend.Calls.Count);
        backend.OnRenderPage = (_, _) => seen.Add("page:" + backend.Calls.Count);
        backend.OnEndDocument = () => seen.Add("end:" + backend.Calls.Count);

        BackendRunner.Render(backend, [Page(0)], null, default);

        List<string> expected = ["begin:1", "page:2", "end:3"];
        CollectionAssert.AreEqual(expected, seen);
    }

    // ------------------------------------------------------------------ clearing and arguments

    [TestMethod]
    public void Clear_ForgetsTheRecordingButKeepsTheCapabilitiesAndHooks()
    {
        var backend = new RecordingBackend(BackendCapabilities.Links);
        bool hookRan = false;
        backend.OnEndDocument = () => hookRan = true;
        BackendRunner.Render(backend, [Page(0)], null, default);
        hookRan = false;

        backend.Clear();

        Assert.IsEmpty(backend.Calls);
        Assert.IsEmpty(backend.Recorded);
        Assert.IsEmpty(backend.Pages);
        Assert.AreEqual(0, backend.EndedDocumentCount);
        Assert.AreEqual(0, backend.CapabilityReads);
        Assert.IsNull(backend.Info);
        Assert.AreEqual(BackendCapabilities.Links, backend.Capabilities);
        BackendRunner.Render(backend, [Page(0)], null, default);
        Assert.IsTrue(hookRan);
    }

    [TestMethod]
    public void Clear_IsRejectedWhileADocumentIsOpen()
    {
        var backend = new RecordingBackend();
        backend.BeginDocument(DocumentInfo.Default);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => backend.Clear());
    }

    [TestMethod]
    public void RejectsNullArguments()
    {
        var backend = new RecordingBackend();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => backend.BeginDocument(null!));
        backend.BeginDocument(DocumentInfo.Default);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => backend.RenderPage(null!, default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RecordingBackend.DescribePage(null!));
    }

    // ------------------------------------------------------------------ NullBackend

    [TestMethod]
    public void NullBackend_AcceptsEveryCallAndDeclaresEveryCapability()
    {
        var backend = new NullBackend();

        BackendRunner.Render(backend, [Page(0), Page(1, withContent: false)], null, default);

        Assert.AreEqual(RecordingBackend.AllCapabilities, backend.Capabilities);
        Assert.AreEqual(1, backend.DocumentCount);
        Assert.AreEqual(1, backend.EndedDocumentCount);
        Assert.AreEqual(2, backend.PageCount);
        Assert.AreEqual(1L, backend.CommandCount);
    }

    [TestMethod]
    public void NullBackend_DeclaresTheCapabilitiesItWasGiven()
    {
        Assert.AreEqual(BackendCapabilities.None, new NullBackend(BackendCapabilities.None).Capabilities);
        Assert.AreEqual(BackendCapabilities.Effects, new NullBackend(BackendCapabilities.Effects).Capabilities);
    }

    [TestMethod]
    public void NullBackend_HonoursCancellationAndRejectsNullArguments()
    {
        var backend = new NullBackend();
        using var source = new CancellationTokenSource();
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => backend.RenderPage(Page(0), source.Token));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => backend.BeginDocument(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => backend.RenderPage(null!, default));
        Assert.AreEqual(0, backend.PageCount);
    }

    [TestMethod]
    public void Backends_CanStandInForEachOtherThroughTheInterface()
    {
        IDisplayListBackend[] backends = [new RecordingBackend(), new NullBackend()];

        foreach (IDisplayListBackend backend in backends)
        {
            BackendRunner.Render(backend, [Page(0)], null, default);
        }

        Assert.AreEqual(Opcode.FillPath, ((RecordingBackend)backends[0]).Pages[0].Commands[0].Opcode);
        Assert.AreEqual(1, ((NullBackend)backends[1]).PageCount);
    }

    // ------------------------------------------------------------------ associated content (FR-DLS-101, T03.15.03)

    private const string MathMl = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mi>x</mi><mo>=</mo><mn>2</mn></math>";

    // The MathML above as UTF-8, written out by hand so that the expected bytes do not come from the encoder under test.
    private static readonly byte[] s_mathMlBytes =
    [
        0x3C, 0x6D, 0x61, 0x74, 0x68, 0x20, 0x78, 0x6D, 0x6C, 0x6E, 0x73, 0x3D, 0x22, 0x68, 0x74, 0x74, 0x70, 0x3A, 0x2F, 0x2F, 0x77, 0x77,
        0x77, 0x2E, 0x77, 0x33, 0x2E, 0x6F, 0x72, 0x67, 0x2F, 0x31, 0x39, 0x39, 0x38, 0x2F, 0x4D, 0x61, 0x74, 0x68, 0x2F, 0x4D, 0x61, 0x74,
        0x68, 0x4D, 0x4C, 0x22, 0x3E, 0x3C, 0x6D, 0x69, 0x3E, 0x78, 0x3C, 0x2F, 0x6D, 0x69, 0x3E, 0x3C, 0x6D, 0x6F, 0x3E, 0x3D, 0x3C, 0x2F,
        0x6D, 0x6F, 0x3E, 0x3C, 0x6D, 0x6E, 0x3E, 0x32, 0x3C, 0x2F, 0x6D, 0x6E, 0x3E, 0x3C, 0x2F, 0x6D, 0x61, 0x74, 0x68, 0x3E,
    ];

    // A page with a formula, then plain content: BeginTag(Formula with MathML and a second item) FillPath EndTag, FillPath.
    private static DisplayList FormulaPage()
    {
        var builder = new DisplayListBuilder(new SizeF(960f, 540f), new PageInfo(PageKind.Slide, 0, "Slide 1"), new ColorF(1f, 1f, 1f, 1f));
        PathId path = builder.AddPath(BuilderFixtures.Triangle);
        PaintId paint = builder.AddPaint(BuilderFixtures.Red);
        var tag = new StructureTag(
            StructureRole.Formula,
            alternateText: "x equals two",
            associatedContent:
            [
                AssociatedContent.CreateText(AssociatedContent.MathMlMediaType, MathMl, "formula.xml"),
                AssociatedContent.Create("application/x-tex", [0x78, 0x3D, 0x32]),
            ]);
        builder.BeginTag(builder.AddTag(tag));
        builder.FillPath(path, paint);
        builder.EndTag();
        builder.FillPath(path, paint);
        return builder.Build();
    }

    private static StructureTag TagOf(DisplayList page)
    {
        foreach (Command command in page.Commands)
        {
            if (command.Opcode == Opcode.BeginTag)
            {
                return (StructureTag)page.Resources.Tags[command.AsBeginTag().Tag];
            }
        }

        throw new AssertFailedException("The page has no BeginTag command.");
    }

    [TestMethod]
    public void AssociatedContent_ReachesABackendWithStructureTagsUnchanged()
    {
        var backend = new RecordingBackend();

        BackendRunner.Render(backend, [FormulaPage()], null, default);

        DisplayList received = backend.Pages[0];
        Assert.AreEqual(1, received.Resources.TagCount);
        Opcode[] opcodes = [.. backend.Pages[0].Commands.ToArray().Select(command => command.Opcode)];
        CollectionAssert.AreEqual(new[] { Opcode.BeginTag, Opcode.FillPath, Opcode.EndTag, Opcode.FillPath }, opcodes);
        StructureTag tag = TagOf(received);
        Assert.AreEqual(StructureRole.Formula, tag.Role);
        Assert.AreEqual("x equals two", tag.AlternateText);
        Assert.HasCount(2, tag.AssociatedContent);
        Assert.AreEqual("application/mathml+xml", tag.AssociatedContent[0].MediaType);
        Assert.AreEqual("formula.xml", tag.AssociatedContent[0].Name);
        CollectionAssert.AreEqual(s_mathMlBytes, tag.AssociatedContent[0].Bytes.ToArray());
        Assert.AreEqual("application/x-tex", tag.AssociatedContent[1].MediaType);
        Assert.IsNull(tag.AssociatedContent[1].Name);
        CollectionAssert.AreEqual(new byte[] { 0x78, 0x3D, 0x32 }, tag.AssociatedContent[1].Bytes.ToArray());
    }

    [TestMethod]
    public void AssociatedContent_ReachesASpyThroughTheBeginTagCommandOfTheRenderedPage()
    {
        // A backend reads the content at the BeginTag command while it renders the page, not afterwards.
        var seen = new List<string>();
        var backend = new RecordingBackend
        {
            OnRenderPage = (page, _) =>
            {
                foreach (Command command in page.Commands.ToArray())
                {
                    if (command.Opcode == Opcode.BeginTag && page.Resources.Tags[command.AsBeginTag().Tag] is StructureTag tag)
                    {
                        seen.AddRange(tag.AssociatedContent.Select(item => item.MediaType + ":" + item.Length));
                    }
                }
            },
        };

        BackendRunner.Render(backend, [FormulaPage()], null, default);

        List<string> expected = ["application/mathml+xml:" + s_mathMlBytes.Length, "application/x-tex:3"];
        CollectionAssert.AreEqual(expected, seen);
    }

    [TestMethod]
    public void AssociatedContent_IsLeftOutOfThePagesOfABackendWithoutStructureTags()
    {
        var backend = new RecordingBackend(RecordingBackend.AllCapabilities & ~BackendCapabilities.StructureTags);

        BackendRunner.Render(backend, [FormulaPage()], null, default);

        DisplayList received = backend.Pages[0];
        Opcode[] opcodes = [.. received.Commands.ToArray().Select(command => command.Opcode)];
        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.FillPath }, opcodes);
        Assert.AreEqual(0, received.Resources.TagCount);
        Assert.AreEqual(1, backend.EndedDocumentCount);
    }

    [TestMethod]
    public void AssociatedContent_IsIgnoredWithoutAnErrorAndReportedOnceAsAFallback()
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, MinimumSeverity = DiagnosticSeverity.Info }).CreateReporter();
        var backend = new RecordingBackend(BackendCapabilities.None);

        BackendRunner.Render(backend, [FormulaPage()], new PlannerOptions { Diagnostics = reporter }, default);

        Assert.AreEqual(1, backend.EndedDocumentCount);
        Diagnostic[] fallbacks = [.. sink.Diagnostics.Where(diagnostic => diagnostic.Code.Value == "PS0302")];
        Assert.HasCount(1, fallbacks);
        Assert.AreEqual("StructureTags", fallbacks[0].Arguments.Single(argument => argument.Key == "capability").Value);
        Assert.AreEqual("Ignore", fallbacks[0].Arguments.Single(argument => argument.Key == "rule").Value);
        Assert.AreEqual(0, sink.Diagnostics.Count(diagnostic => diagnostic.Severity >= DiagnosticSeverity.Warning));
    }

    [TestMethod]
    public void NullBackend_IgnoresAssociatedContentWithAndWithoutStructureTags()
    {
        var withTags = new NullBackend();
        var withoutTags = new NullBackend(BackendCapabilities.None);

        BackendRunner.Render(withTags, [FormulaPage()], null, default);
        BackendRunner.Render(withoutTags, [FormulaPage()], null, default);

        // It only counts commands: with the capability it gets BeginTag, two fills and EndTag; without it the two fills.
        Assert.AreEqual(4L, withTags.CommandCount);
        Assert.AreEqual(2L, withoutTags.CommandCount);
        Assert.AreEqual(1, withTags.EndedDocumentCount);
        Assert.AreEqual(1, withoutTags.EndedDocumentCount);
    }

    [TestMethod]
    public void AssociatedContent_OfAPageThatNeedsNoFallbackReachesTheBackendInTheSamePage()
    {
        // A backend that supports every construct gets the page itself, so its tags and payloads cannot differ from what was built.
        DisplayList page = FormulaPage();
        var backend = new RecordingBackend();

        BackendRunner.Render(backend, [page], null, default);

        Assert.AreSame(page, backend.Pages[0]);
    }
}
