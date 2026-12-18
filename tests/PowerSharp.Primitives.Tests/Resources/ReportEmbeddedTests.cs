// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of <see cref="ResourceResolutionService.ReportEmbedded"/> (T05.11.02, FR-DIA-243): the conversion of a link into embedded
/// content is reported as PS0538 with the redacted target, once per owner and target, and only for content that was resolved.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-243")]
public sealed class ReportEmbeddedTests
{
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4, 5];

    private static readonly string[] s_expectedOwners = ["slide:256/shape:2", "slide:257/shape:2"];

    private static ResourceReference Reference(string target, string? owner)
    {
        return new ResourceReference(ResourceKind.Image, ResourcePurpose.Embed, target) { OwnerRef = owner };
    }

    private static IResourceResolver Providing(ResourceResolution answer)
    {
        return ResourceResolvers.Callback((_, _) => ValueTask.FromResult(answer));
    }

    private static async Task<(CollectingDiagnosticsSink Sink, ResourceResolutionService Service, ResourceOutcome Outcome, IDisposable Owner)> StartAsync(
        ResourceResolution answer,
        ResourceReference reference)
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var blobs = new BlobStore();
        var cache = new ResourceCache();
        var service = new ResourceResolutionService(new ResourceResolutionOptions { Resolver = Providing(answer) }, scope, blobs, cache);
        ResourceOutcome outcome = await service.ResolveAsync(reference);
        return (sink, service, outcome, new Disposables(scope, blobs, cache));
    }

    [TestMethod]
    public async Task ReportEmbedded_ResolvedContent_ReportsPS0538WithTheRedactedTargetAndTheContentDescription()
    {
        ResourceReference reference = Reference("https://user:pw@example.com/a.png?sig=zzz", "slide:256/shape:2");
        (CollectingDiagnosticsSink sink, ResourceResolutionService service, ResourceOutcome outcome, IDisposable owner) =
            await StartAsync(new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, "image/png")), reference);
        using (owner)
        {
            service.ReportEmbedded(reference, outcome);

            Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
            Assert.AreEqual("PS0538", diagnostic.Code.Value);
            Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
            Assert.AreEqual("slide:256/shape:2", diagnostic.ElementRef);
            Assert.AreEqual(
                "The resolver substituted embedded content (image/png, 9 bytes) for the resource target https://example.com/a.png?[redacted].",
                diagnostic.Message);
        }
    }

    [TestMethod]
    public async Task ReportEmbedded_AContentWithoutAMediaType_SaysUnknownType()
    {
        ResourceReference reference = Reference("https://example.com/a.bin", null);
        (CollectingDiagnosticsSink sink, ResourceResolutionService service, ResourceOutcome outcome, IDisposable owner) =
            await StartAsync(new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, null)), reference);
        using (owner)
        {
            service.ReportEmbedded(reference, outcome);

            StringAssert.Contains(Assert.ContainsSingle(sink.Diagnostics).Message, "embedded content (unknown type, 9 bytes)", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public async Task ReportEmbedded_TheSameOwnerAndTarget_IsReportedOnce_AnotherOwnerAgain()
    {
        ResourceReference first = Reference("https://example.com/a.png", "slide:256/shape:2");
        (CollectingDiagnosticsSink sink, ResourceResolutionService service, ResourceOutcome outcome, IDisposable owner) =
            await StartAsync(new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, "image/png")), first);
        using (owner)
        {
            service.ReportEmbedded(first, outcome);
            service.ReportEmbedded(first, outcome);
            service.ReportEmbedded(Reference("https://example.com/a.png", "slide:257/shape:2"), outcome);

            Assert.HasCount(2, sink.Diagnostics);
            CollectionAssert.AreEqual(
                s_expectedOwners,
                sink.Diagnostics.Select(static d => d.ElementRef).ToArray());
        }
    }

    [TestMethod]
    public async Task ReportEmbedded_AnOutcomeWithoutContent_ReportsNothingMore()
    {
        ResourceReference reference = Reference("https://example.com/missing.png", "slide:256/shape:2");
        (CollectingDiagnosticsSink sink, ResourceResolutionService service, ResourceOutcome outcome, IDisposable owner) =
            await StartAsync(new ResourceResolution.NotFound("gone"), reference);
        using (owner)
        {
            service.ReportEmbedded(reference, outcome);

            Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
            Assert.AreEqual("PS0531", diagnostic.Code.Value, "Only the report of the resolution itself.");
        }
    }

    [TestMethod]
    public async Task ReportEmbedded_NullArguments_Throw()
    {
        ResourceReference reference = Reference("https://example.com/a.png", null);
        (CollectingDiagnosticsSink _, ResourceResolutionService service, ResourceOutcome outcome, IDisposable owner) =
            await StartAsync(new ResourceResolution.Provided(ResourceContent.FromBytes(s_png, "image/png")), reference);
        using (owner)
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => service.ReportEmbedded(null!, outcome));
            Assert.ThrowsExactly<ArgumentNullException>(() => service.ReportEmbedded(reference, null!));
        }
    }

    private sealed class Disposables(OperationScope scope, BlobStore blobs, ResourceCache cache) : IDisposable
    {
        public void Dispose()
        {
            cache.Dispose();
            scope.Dispose();
            blobs.Dispose();
        }
    }
}
