// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Resources;

/// <summary>
/// Tests of <c>LinkedResourceEmbedder</c> (T05.11.02, FR-DIA-243, spec 05 section 3.5) with an in-memory resolver and fake model
/// areas: nothing happens under <c>KeepLinks</c>; under <c>EmbedResolved</c> each image and media link is resolved with the purpose
/// <c>Embed</c>, stored in the blob store, handed to its owner, and reported; failures stay links and are reported by their codes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-243")]
public sealed class LinkedResourceEmbedderTests
{
    private static readonly Guid s_seed = new("c04d9a1e-6b27-4e53-8f19-3d7a52e0b684");

    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 8, 7];

    private static readonly byte[] s_mp4 = [0, 0, 0, 0x18, 0x66, 0x74, 0x79, 0x70, 0x6D, 0x70, 0x34, 0x32];

    private static readonly string[] s_modelOrder = ["slide:256/shape:5", "slide:256/shape:2", "slide:257/shape:3", "slide:257/shape:4"];

    private static readonly SaveOptions s_embed = new() { LinkedResources = LinkedResourceSavePolicy.EmbedResolved };

    // ---- KeepLinks ----

    [TestMethod]
    public void KeepLinks_DoesNothing_NotEvenListingTheLinksOrCallingTheResolver()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));
        SaveOptions options = new() { Resources = new ResourceResolutionOptions { Resolver = resolver } };

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, options, fixture.Scope);

        Assert.AreEqual(default(LinkedResourceEmbedResult), result);
        Assert.AreEqual(0, source.ListCalls);
        Assert.IsEmpty(source.Embedded);
        Assert.IsEmpty(resolver.Requests);
        Assert.AreEqual(0, fixture.Sink.Count);
    }

    // ---- The happy path ----

    [TestMethod]
    public void EmbedResolved_ResolvesWithPurposeEmbed_StoresTheContentAndHandsItToTheOwner()
    {
        using Fixture fixture = new();
        ExternalResourceInfo picture = Link(ResourceKind.Image, "https://example.com/a.png", "slide:256/shape:2", "rId3");
        var source = new EmbeddingSource(picture);
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 1, 0, 0, 0), result);
        ResourceRequest request = Assert.ContainsSingle(resolver.Requests);
        Assert.AreEqual(ResourcePurpose.Embed, request.Purpose);
        Assert.AreEqual(ResourceKind.Image, request.Kind);
        Assert.AreEqual("https://example.com/a.png", request.Target);
        Assert.AreEqual("slide:256/shape:2", request.OwnerRef);
        Assert.AreEqual("rId3", request.RelationshipId);
        CollectionAssert.Contains(request.AcceptedMediaTypes.ToArray(), "image/*");

        (ExternalResourceInfo item, EmbeddedResourceContent content) = Assert.ContainsSingle(source.Embedded);
        Assert.AreEqual(picture, item);
        Assert.AreSame(fixture.Presentation, source.LastPresentation);
        Assert.AreEqual(s_png.Length, content.Length);
        Assert.AreEqual("image/png", content.MediaType);
        CollectionAssert.AreEqual(s_png, fixture.ReadBlob(content));
    }

    [TestMethod]
    public void EmbedResolved_EmbedsImagesSvgAudioAndVideoInTheOrderOfTheModel()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.Video, "https://example.com/v.mp4", "slide:256/shape:5"),
            Link(ResourceKind.Image, "https://example.com/a.png", "slide:256/shape:2"),
            Link(ResourceKind.Audio, "https://example.com/s.mp3", "slide:257/shape:3"),
            Link(ResourceKind.SvgImage, "https://example.com/l.svg", "slide:257/shape:4"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(request => request.Kind switch
        {
            ResourceKind.Video => Answer(s_mp4, "video/mp4"),
            ResourceKind.Audio => Answer([1, 2, 3], "audio/mpeg"),
            ResourceKind.SvgImage => Answer([0x3C, 0x73, 0x76, 0x67, 0x2F, 0x3E], "image/svg+xml"),
            _ => Answer(s_png, "image/png"),
        });

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(4, 4, 0, 0, 0), result);
        string[] owners = [.. source.Embedded.Select(static e => e.Item.OwnerRef!)];
        CollectionAssert.AreEqual(s_modelOrder, owners);
        Assert.AreEqual(0, fixture.Sink.Diagnostics.Count(static d => d.Severity > DiagnosticSeverity.Info));
    }

    [TestMethod]
    public void EmbedResolved_ReportsEachConversionOnceAsPS0538WithTheRedactedTarget()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.Image, "https://user:secret@example.com/a.png?token=abc123", "slide:256/shape:2"),
            Link(ResourceKind.Video, "https://example.com/v.mp4", "slide:256/shape:5"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(request => request.Kind == ResourceKind.Video ? Answer(s_mp4, "video/mp4") : Answer(s_png, "image/png"));

        _ = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Diagnostic[] conversions = [.. fixture.Sink.Diagnostics.Where(static d => d.Code.Value == "PS0538")];
        Assert.HasCount(2, conversions);
        Assert.AreEqual("slide:256/shape:2", conversions[0].ElementRef);
        Assert.AreEqual(DiagnosticSeverity.Info, conversions[0].Severity);
        Assert.AreEqual("embedded content (image/png, 11 bytes)", Argument(conversions[0], "substitute"));
        Assert.AreEqual("https://example.com/a.png?[redacted]", Argument(conversions[0], "target"));
        Assert.AreEqual("slide:256/shape:5", conversions[1].ElementRef);
        Assert.AreEqual("embedded content (video/mp4, 12 bytes)", Argument(conversions[1], "substitute"));
        foreach (Diagnostic diagnostic in fixture.Sink.Diagnostics)
        {
            Assert.IsFalse(diagnostic.Message.Contains("secret", StringComparison.Ordinal), diagnostic.Message);
            Assert.IsFalse(diagnostic.Message.Contains("abc123", StringComparison.Ordinal), diagnostic.Message);
        }
    }

    [TestMethod]
    public void EmbedResolved_ARelativeTargetIsResolvedAgainstTheBaseUriOfTheSaveOptions()
    {
        using Fixture fixture = new();
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "media/a.png")));
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));
        SaveOptions options = Options(resolver) with
        {
            Resources = new ResourceResolutionOptions { Resolver = resolver, BaseUri = new Uri("https://example.com/deck/") },
        };

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, options, fixture.Scope);

        Assert.AreEqual(1, result.Embedded);
        ResourceRequest request = Assert.ContainsSingle(resolver.Requests);
        Assert.AreEqual("media/a.png", request.Target);
        Assert.AreEqual(new Uri("https://example.com/deck/media/a.png"), request.ResolvedUri);
    }

    [TestMethod]
    public void EmbedResolved_ADeclaredGenericBinaryTypeIsAccepted()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png"));
        fixture.Presentation.RegisterExternalResourceSource(source);

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(
            fixture.Presentation,
            Options(new RecordingResolver(Answer(s_png, "application/octet-stream"))),
            fixture.Scope);

        Assert.AreEqual(1, result.Embedded);
    }

    // ---- Links that stay ----

    [TestMethod]
    public void EmbedResolved_WithTheDefaultDenyAllResolver_EmbedsNothingAndReportsEachLinkAsDenied()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.Image, "https://example.com/a.png"),
            Link(ResourceKind.Video, "https://example.com/v.mp4"));
        fixture.Presentation.RegisterExternalResourceSource(source);

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, s_embed, fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(2, 0, 2, 0, 0), result);
        Assert.IsEmpty(source.Embedded);
        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0530"));
    }

    [TestMethod]
    public void EmbedResolved_AnUnresolvableLinkStaysAndIsReported_TheOthersAreStillEmbedded()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.Image, "https://example.com/missing.png", "slide:256/shape:2"),
            Link(ResourceKind.Image, "https://example.com/a.png", "slide:256/shape:3"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(request => request.Target.EndsWith("missing.png", StringComparison.Ordinal)
            ? new ResourceResolution.NotFound("gone")
            : Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(2, 1, 1, 0, 0), result);
        Assert.AreEqual("slide:256/shape:3", Assert.ContainsSingle(source.Embedded).Item.OwnerRef);
        Diagnostic notFound = Assert.ContainsSingle(fixture.Sink.Diagnostics.Where(static d => d.Code.Value == "PS0531"));
        Assert.AreEqual("slide:256/shape:2", notFound.ElementRef);
        Assert.AreEqual("https://example.com/missing.png", Argument(notFound, "target"));
    }

    [TestMethod]
    public void EmbedResolved_ASkippedLinkStaysWithoutADiagnostic()
    {
        using Fixture fixture = new();
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(
            fixture.Presentation,
            Options(new RecordingResolver(new ResourceResolution.Skip())),
            fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 0, 1, 0, 0), result);
        Assert.AreEqual(0, fixture.Sink.Count);
    }

    [TestMethod]
    public void EmbedResolved_ContentOfAnotherMediaFamily_IsRefusedAndTheLinkStays()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png"));
        fixture.Presentation.RegisterExternalResourceSource(source);

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(
            fixture.Presentation,
            Options(new RecordingResolver(Answer([0x3C, 0x68], "text/html"))),
            fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 0, 1, 0, 0), result);
        Assert.IsEmpty(source.Embedded);
        Diagnostic refused = Assert.ContainsSingle(fixture.Sink.Diagnostics);
        Assert.AreEqual("PS0531", refused.Code.Value);
        Assert.AreEqual("type", Argument(refused, "reason"));
    }

    [TestMethod]
    public void EmbedResolved_AResolverThatThrows_DoesNotFailTheSave()
    {
        using Fixture fixture = new();
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")));
        var resolver = new RecordingResolver(_ => throw new InvalidOperationException("secret detail"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 0, 1, 0, 0), result);
        Diagnostic failed = Assert.ContainsSingle(fixture.Sink.Diagnostics);
        Assert.AreEqual("PS0536", failed.Code.Value);
        Assert.IsFalse(failed.Message.Contains("secret detail", StringComparison.Ordinal), failed.Message);
    }

    [TestMethod]
    public void EmbedResolved_AnOwnerThatDeclines_KeepsTheLinkAndReportsNoConversion()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")) { Accept = false };
        fixture.Presentation.RegisterExternalResourceSource(source);

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(
            fixture.Presentation,
            Options(new RecordingResolver(Answer(s_png, "image/png"))),
            fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 0, 0, 1, 0), result);
        Assert.HasCount(1, source.Embedded, "The owner was asked once.");
        Assert.AreEqual(0, fixture.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0538"));
    }

    [TestMethod]
    public void EmbedResolved_OleObjectsWorkbooksAndOtherKinds_AreNeverResolvedOrOffered()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.OleObject, "file:///C:/data/obj.xls"),
            Link(ResourceKind.Workbook, "file:///C:/data/book.xlsx"),
            Link(ResourceKind.Stylesheet, "https://example.com/s.css"),
            Link(ResourceKind.Document, "https://example.com/d.docx"),
            Link(ResourceKind.Other, "https://example.com/x"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(5, 0, 0, 0, 5), result);
        Assert.IsEmpty(resolver.Requests);
        Assert.IsEmpty(source.Embedded);
        Assert.AreEqual(0, fixture.Sink.Count);
    }

    [TestMethod]
    public void EmbedResolved_ASourceThatCannotEmbed_IsNotAskedAndItsLinksAreNotConsidered()
    {
        using Fixture fixture = new();
        var listOnly = new ListOnlySource(Link(ResourceKind.Image, "https://example.com/a.png"));
        fixture.Presentation.RegisterExternalResourceSource(listOnly);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(default(LinkedResourceEmbedResult), result);
        Assert.AreEqual(0, listOnly.ListCalls);
        Assert.IsEmpty(resolver.Requests);
    }

    [TestMethod]
    public void EmbedResolved_APresentationWithoutLinks_DoesNothing()
    {
        using Fixture fixture = new();
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(default(LinkedResourceEmbedResult), result);
        Assert.IsEmpty(resolver.Requests);
    }

    // ---- Sharing and limits ----

    [TestMethod]
    public void EmbedResolved_TwoLinksToOneTarget_AreResolvedOnceAndShareOneBlob()
    {
        using Fixture fixture = new();
        var source = new EmbeddingSource(
            Link(ResourceKind.Image, "https://example.com/logo.png", "slide:256/shape:2"),
            Link(ResourceKind.Image, "https://example.com/logo.png", "slide:257/shape:2"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(2, 2, 0, 0, 0), result);
        Assert.HasCount(1, resolver.Requests);
        Assert.AreEqual(source.Embedded[0].Content.Blob, source.Embedded[1].Content.Blob);
        Assert.AreEqual(2, fixture.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0538"), "Each owner's conversion is reported.");
    }

    [TestMethod]
    public void EmbedResolved_ContentOverMaxExternalResourceBytes_IsNotEmbeddedAndIsReported()
    {
        using Fixture fixture = new(ResourceLimits.Server with { MaxExternalResourceBytes = 4 });
        var source = new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/big.png"));
        fixture.Presentation.RegisterExternalResourceSource(source);

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(
            fixture.Presentation,
            Options(new RecordingResolver(Answer(s_png, "image/png"))),
            fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 0, 1, 0, 0), result);
        Assert.IsEmpty(source.Embedded);
        Diagnostic tooLarge = Assert.ContainsSingle(fixture.Sink.Diagnostics);
        Assert.AreEqual("PS0532", tooLarge.Code.Value);
        Assert.AreEqual("4", Argument(tooLarge, "maxBytes"));
    }

    [TestMethod]
    public void EmbedResolved_MoreLinksThanMaxExternalResources_LeavesTheRestAsLinksWithOneQuotaDiagnostic()
    {
        using Fixture fixture = new(ResourceLimits.Server with { MaxExternalResources = 1 });
        var source = new EmbeddingSource(
            Link(ResourceKind.Image, "https://example.com/a.png"),
            Link(ResourceKind.Image, "https://example.com/b.png"),
            Link(ResourceKind.Image, "https://example.com/c.png"));
        fixture.Presentation.RegisterExternalResourceSource(source);
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));

        LinkedResourceEmbedResult result = LinkedResourceEmbedder.Embed(fixture.Presentation, Options(resolver), fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(3, 1, 2, 0, 0), result);
        Assert.HasCount(1, resolver.Requests);
        Assert.AreEqual(1, fixture.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0540"));
    }

    // ---- Cancellation and arguments ----

    [TestMethod]
    public async Task EmbedAsync_ACancelledToken_ThrowsBeforeResolvingAnything()
    {
        using Fixture fixture = new();
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")));
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await LinkedResourceEmbedder.EmbedAsync(fixture.Presentation, Options(resolver), fixture.Scope, cancellation.Token));

        Assert.IsEmpty(resolver.Requests);
    }

    [TestMethod]
    public async Task EmbedAsync_TheCancellationOfTheOperation_Throws()
    {
        using var cancellation = new CancellationTokenSource();
        using Fixture fixture = new(ResourceLimits.Server, cancellation.Token);
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")));
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));
        await cancellation.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await LinkedResourceEmbedder.EmbedAsync(fixture.Presentation, Options(resolver), fixture.Scope));

        Assert.IsEmpty(resolver.Requests);
    }

    [TestMethod]
    public async Task EmbedAsync_GivesTheSameResultAsEmbed()
    {
        using Fixture fixture = new();
        fixture.Presentation.RegisterExternalResourceSource(new EmbeddingSource(Link(ResourceKind.Image, "https://example.com/a.png")));

        LinkedResourceEmbedResult result = await LinkedResourceEmbedder.EmbedAsync(
            fixture.Presentation,
            Options(new RecordingResolver(Answer(s_png, "image/png"))),
            fixture.Scope);

        Assert.AreEqual(new LinkedResourceEmbedResult(1, 1, 0, 0, 0), result);
    }

    [TestMethod]
    public void Embed_NullArguments_Throw()
    {
        using Fixture fixture = new();

        Assert.ThrowsExactly<ArgumentNullException>(() => LinkedResourceEmbedder.Embed(null!, s_embed, fixture.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => LinkedResourceEmbedder.Embed(fixture.Presentation, null!, fixture.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => LinkedResourceEmbedder.Embed(fixture.Presentation, s_embed, null!));
    }

    // ---- The resolver of the save (open question 9) ----

    [TestMethod]
    public void SaveOptions_Resources_DefaultsToTheDefaultPolicyWithTheDenyAllResolver()
    {
        SaveOptions options = new();

        Assert.AreSame(ResourceResolvers.DenyAll, options.Resources.Resolver);
        Assert.AreEqual(new ResourceResolutionOptions(), options.Resources);
        Assert.IsNotNull(typeof(SaveOptions).GetProperty("Resources"));
    }

    [TestMethod]
    public void SaveOptions_Resources_WithCopiesAndDiffersInEquality()
    {
        var resolver = new RecordingResolver(Answer(s_png, "image/png"));
        SaveOptions original = new();

        SaveOptions copy = original with { Resources = new ResourceResolutionOptions { Resolver = resolver } };

        Assert.AreSame(resolver, copy.Resources.Resolver);
        Assert.AreSame(ResourceResolvers.DenyAll, original.Resources.Resolver);
        Assert.AreNotEqual(original, copy);
    }

    [TestMethod]
    public void SaveOptions_Validate_ANullResourcesOrAnInvalidOne_ThrowsNamingResources()
    {
        ArgumentException isNull = Assert.Throws<ArgumentException>(new SaveOptions { Resources = null! }.Validate);
        ArgumentException invalid = Assert.Throws<ArgumentException>(
            new SaveOptions { Resources = new ResourceResolutionOptions { MaxRedirects = -1 } }.Validate);

        Assert.AreEqual("Resources", isNull.ParamName);
        Assert.AreEqual("Resources", invalid.ParamName);
        StringAssert.Contains(invalid.Message, "MaxRedirects", StringComparison.Ordinal);
    }

    [TestMethod]
    public void SaveOptions_Validate_TheDefaultsAndAResolver_DoNotThrow()
    {
        new SaveOptions().Validate();
        s_embed.Validate();
        new SaveOptions { Resources = new ResourceResolutionOptions { Resolver = new RecordingResolver(Answer(s_png, "image/png")) } }.Validate();
    }

    // ---- Helpers ----

    private static SaveOptions Options(IResourceResolver resolver)
    {
        return s_embed with { Resources = new ResourceResolutionOptions { Resolver = resolver } };
    }

    private static ExternalResourceInfo Link(ResourceKind kind, string target, string? owner = null, string? relationship = null)
    {
        return new ExternalResourceInfo(kind, owner, target, relationship);
    }

    private static ResourceResolution.Provided Answer(byte[] bytes, string mediaType)
    {
        return new ResourceResolution.Provided(ResourceContent.FromBytes(bytes, mediaType));
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(argument => argument.Key == name).Value;
    }

    /// <summary>A presentation, an operation scope and a collecting sink, released together.</summary>
    private sealed class Fixture : IDisposable
    {
        public Fixture(ResourceLimits? limits = null, CancellationToken cancellation = default)
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public Presentation Presentation { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public byte[] ReadBlob(EmbeddedResourceContent content)
        {
            using Stream stream = Presentation.Blobs.Get(content.Blob).OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        public void Dispose()
        {
            Scope.Dispose();
            Presentation.Dispose();
        }
    }

    /// <summary>A resolver that records its requests and answers with a function.</summary>
    private sealed class RecordingResolver(Func<ResourceRequest, ResourceResolution> answer) : IResourceResolver
    {
        public RecordingResolver(ResourceResolution fixedAnswer)
            : this(_ => fixedAnswer)
        {
        }

        public List<ResourceRequest> Requests { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            lock (Requests)
            {
                Requests.Add(request);
            }

            return ValueTask.FromResult(answer(request));
        }
    }

    /// <summary>A model area that lists links and can embed them.</summary>
    private sealed class EmbeddingSource(params ExternalResourceInfo[] items) : IEmbeddableResourceSource
    {
        public bool Accept { get; init; } = true;

        public int ListCalls { get; private set; }

        public Presentation? LastPresentation { get; private set; }

        public List<(ExternalResourceInfo Item, EmbeddedResourceContent Content)> Embedded { get; } = [];

        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            ListCalls++;
            return items;
        }

        public bool TryEmbed(Presentation presentation, ExternalResourceInfo item, EmbeddedResourceContent content)
        {
            LastPresentation = presentation;
            Embedded.Add((item, content));
            return Accept;
        }
    }

    /// <summary>A model area that lists links and cannot embed them.</summary>
    private sealed class ListOnlySource(params ExternalResourceInfo[] items) : IExternalResourceSource
    {
        public int ListCalls { get; private set; }

        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            ListCalls++;
            return items;
        }
    }
}
