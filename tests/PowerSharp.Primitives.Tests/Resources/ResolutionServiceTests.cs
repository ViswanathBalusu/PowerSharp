// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of <see cref="ResourceResolutionService"/> and <see cref="ResourceCache"/> (T05.04.04, spec 05 section 6.6, FR-DIA-231 to
/// FR-DIA-242, TR-DIA-009) with fake resolvers and a test clock: every kind of result, chains, redirects and their limit, the
/// per-resource timeout, the size limits, media types, resolver failures, data URIs, the quota, caching with single flight, one
/// diagnostic per target and kind, and cancellation.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-DIA-009")]
public sealed class ResolutionServiceTests
{
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static readonly Uri s_base = new("https://example.com/deck/");

    // ------------------------------------------------------------------ fixture

    private sealed class Fixture : IDisposable
    {
        public Fixture(
            IResourceResolver resolver,
            ResourceLimits? limits = null,
            Func<ResourceResolutionOptions, ResourceResolutionOptions>? configure = null,
            ResourceCache? cache = null,
            CancellationToken cancellation = default)
        {
            Clock = new TestClock();
            Sink = new RecordingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), timeProvider: Clock, cancellation: cancellation);
            Blobs = new BlobStore();
            Cache = cache ?? new ResourceCache();
            var options = new ResourceResolutionOptions { Resolver = resolver, BaseUri = s_base };
            Options = configure is null ? options : configure(options);
            Service = new ResourceResolutionService(Options, Scope, Blobs, Cache);
        }

        public TestClock Clock { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public ResourceCache Cache { get; }

        public ResourceResolutionOptions Options { get; }

        public ResourceResolutionService Service { get; }

        public async Task<ResourceOutcome> ResolveAsync(string target, ResourceKind kind = ResourceKind.Image, params string[] accepted)
        {
            return await Service.ResolveAsync(Reference(target, kind, accepted));
        }

        public byte[] Read(ResourceOutcome outcome)
        {
            Assert.IsTrue(outcome.IsResolved, $"Expected content, got {outcome.Status}.");
            using Stream stream = Blobs.Get(outcome.Blob!.Value).OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    /// <summary>A resolver that records its requests and answers with a function.</summary>
    private sealed class FakeResolver(Func<ResourceRequest, CancellationToken, ValueTask<ResourceResolution>> answer) : IResourceResolver
    {
        private int _calls;

        public List<ResourceRequest> Requests { get; } = [];

        public int Calls => Volatile.Read(ref _calls);

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            _ = Interlocked.Increment(ref _calls);
            lock (Requests)
            {
                Requests.Add(request);
            }

            return answer(request, cancellationToken);
        }

        public static FakeResolver Returning(ResourceResolution resolution)
        {
            return new FakeResolver((_, _) => ValueTask.FromResult(resolution));
        }

        public static FakeResolver Content(byte[] bytes, string? mediaType = "image/png", bool declareLength = true)
        {
            return new FakeResolver((_, _) => ValueTask.FromResult<ResourceResolution>(Provide(bytes, mediaType, declareLength)));
        }
    }

    private static ResourceReference Reference(string target, ResourceKind kind = ResourceKind.Image, params string[] accepted)
    {
        return new ResourceReference(kind, ResourcePurpose.Render, target)
        {
            SourcePartName = "/ppt/slides/slide1.xml",
            RelationshipId = "rId7",
            OwnerRef = "slide[1]/shape[2]",
            AcceptedMediaTypes = accepted,
        };
    }

    private static ResourceResolution.Provided Provide(byte[] bytes, string? mediaType = "image/png", bool declareLength = true, Uri? cacheKey = null)
    {
        return new ResourceResolution.Provided(new ResourceContent(
            _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
            declareLength ? bytes.Length : null,
            mediaType,
            cacheKey));
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            if (argument.Key == name)
            {
                return argument.Value;
            }
        }

        Assert.Fail($"The diagnostic {diagnostic.Code} has no argument '{name}'.");
        return string.Empty;
    }

    // ------------------------------------------------------------------ results of the resolver

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public async Task Provided_IsStoredInTheBlobStoreWithoutDiagnostics()
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver);

        ResourceOutcome outcome = await fixture.ResolveAsync("media/logo.png");

        Assert.AreEqual(ResourceOutcomeStatus.Resolved, outcome.Status);
        CollectionAssert.AreEqual(s_png, fixture.Read(outcome));
        Assert.AreEqual(s_png.Length, outcome.Length);
        Assert.AreEqual("image/png", outcome.MediaType);
        Assert.AreEqual(new Uri("https://example.com/deck/media/logo.png"), outcome.ResolvedUri);
        fixture.Sink.AssertNone();

        // The request carries the reference, the target as written and the target resolved against the base URI.
        ResourceRequest request = resolver.Requests.Single();
        Assert.AreEqual("media/logo.png", request.Target);
        Assert.AreEqual(new Uri("https://example.com/deck/media/logo.png"), request.ResolvedUri);
        Assert.AreEqual(s_base, request.BaseUri);
        Assert.AreEqual("/ppt/slides/slide1.xml", request.SourcePartName);
        Assert.AreEqual("rId7", request.RelationshipId);
        Assert.AreEqual(ResourceLimits.Server.MaxExternalResourceBytes, request.MaxBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public async Task Denied_ReportsPS0530WithTheReason()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Denied("not on the allow-list")));

        ResourceOutcome outcome = await fixture.ResolveAsync("https://example.org/a.png");

        Assert.AreEqual(ResourceOutcomeStatus.Denied, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0530");
        Assert.AreEqual("https://example.org/a.png", Argument(diagnostic, "target"));
        Assert.AreEqual("not on the allow-list", Argument(diagnostic, "reason"));
        Assert.AreEqual("slide[1]/shape[2]", diagnostic.ElementRef);
        fixture.Sink.AssertPart("PS0530", "/ppt/slides/slide1.xml");
    }

    [TestMethod]
    public async Task NotFound_ReportsPS0531()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.NotFound()));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.NotFound, outcome.Status);
        fixture.Sink.AssertCodes("PS0531");
    }

    [TestMethod]
    public async Task Skip_IsSilent()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Skip()));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.Skipped, outcome.Status);
        fixture.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public async Task UseDefaultAtTheEndOfTheChain_IsDenied()
    {
        using var fixture = new Fixture(ResourceResolvers.Chain(
            FakeResolver.Returning(new ResourceResolution.UseDefault()),
            FakeResolver.Returning(new ResourceResolution.UseDefault())));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.Denied, outcome.Status);
        fixture.Sink.AssertCodes("PS0530");
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public async Task Chain_AsksTheNextResolverAfterUseDefault()
    {
        var first = FakeResolver.Returning(new ResourceResolution.UseDefault());
        var second = FakeResolver.Content(s_png);
        using var fixture = new Fixture(ResourceResolvers.Chain(first, second));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        CollectionAssert.AreEqual(s_png, fixture.Read(outcome));
        Assert.AreEqual(1, first.Calls);
        Assert.AreEqual(1, second.Calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public async Task DefaultOptions_DenyEverything()
    {
        using var fixture = new Fixture(ResourceResolvers.DenyAll);

        Assert.AreEqual(ResourceOutcomeStatus.Denied, (await fixture.ResolveAsync("a.png")).Status);
        fixture.Sink.AssertCodes("PS0530");
    }

    // ------------------------------------------------------------------ redirects

    [TestMethod]
    [Requirement("FR-DIA-237")]
    public async Task Redirect_IsFollowedAndReportedAsSubstitution()
    {
        var resolver = new FakeResolver((request, _) => ValueTask.FromResult<ResourceResolution>(
            request.Target == "old.png" ? new ResourceResolution.Redirect(new Uri("new.png", UriKind.Relative)) : Provide(s_png)));
        using var fixture = new Fixture(resolver);

        ResourceOutcome outcome = await fixture.ResolveAsync("old.png");

        CollectionAssert.AreEqual(s_png, fixture.Read(outcome));
        Assert.AreEqual("new.png", outcome.Substitute);
        Assert.AreEqual(new Uri("https://example.com/deck/new.png"), outcome.ResolvedUri);
        Assert.AreEqual(2, resolver.Calls);
        Assert.AreEqual(new Uri("https://example.com/deck/new.png"), resolver.Requests[1].ResolvedUri);
        Diagnostic diagnostic = fixture.Sink.Only("PS0538");
        Assert.AreEqual("new.png", Argument(diagnostic, "substitute"));
        Assert.AreEqual(2L, fixture.Service.RequestCount);
    }

    [TestMethod]
    [Requirement("FR-DIA-237")]
    public async Task RedirectLoop_StopsAtMaxRedirectsWithPS0537()
    {
        int hop = 0;
        var resolver = new FakeResolver((_, _) =>
        {
            int next = Interlocked.Increment(ref hop);
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.Redirect(new Uri($"https://example.com/hop{next}")));
        });
        using var fixture = new Fixture(resolver, configure: static options => options with { MaxRedirects = 3 });

        ResourceOutcome outcome = await fixture.ResolveAsync("start.png");

        Assert.AreEqual(ResourceOutcomeStatus.RedirectLimit, outcome.Status);
        Assert.AreEqual(4, resolver.Calls);
        Assert.AreEqual("3", Argument(fixture.Sink.Only("PS0537"), "maxRedirects"));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task RedirectToADeniedScheme_IsRefused()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Redirect(new Uri("ftp://example.com/a.png"))));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.SchemeNotAllowed, outcome.Status);
        Assert.AreEqual("ftp", Argument(fixture.Sink.Only("PS0535"), "scheme"));
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public async Task RedirectToADataUri_IsDecoded()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Redirect(new Uri("data:text/plain;base64,SGk="))));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.txt");

        CollectionAssert.AreEqual("Hi"u8.ToArray(), fixture.Read(outcome));
        fixture.Sink.AssertCodes("PS0538");
    }

    // ------------------------------------------------------------------ the timeout

    [TestMethod]
    [Requirement("FR-DIA-238")]
    public async Task HangingResolver_TimesOutOnTheTestClockAndTheOperationContinues()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (request, token) =>
        {
            if (request.Target == "slow.png")
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Provide(s_png);
        });
        using var fixture = new Fixture(resolver, configure: static options => options with { PerResourceTimeout = TimeSpan.FromSeconds(5) });

        Task<ResourceOutcome> pending = fixture.ResolveAsync("slow.png");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.Advance(TimeSpan.FromSeconds(4));
        Assert.IsFalse(pending.IsCompleted);
        fixture.Clock.Advance(TimeSpan.FromSeconds(1));
        ResourceOutcome outcome = await pending.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.AreEqual(ResourceOutcomeStatus.TimedOut, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0533");
        Assert.AreEqual("slow.png", Argument(diagnostic, "target"));
        Assert.AreEqual("00:00:05", Argument(diagnostic, "timeout"));
        Assert.IsTrue((await fixture.ResolveAsync("fast.png")).IsResolved);
        Assert.AreEqual(1, fixture.Cache.Count, "Only the fast result is cached.");
    }

    [TestMethod]
    [Requirement("FR-DIA-238")]
    public async Task ResolverThatIgnoresTheToken_StillTimesOut()
    {
        var never = new TaskCompletionSource<ResourceResolution>();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver((_, _) =>
        {
            entered.TrySetResult();
            return new ValueTask<ResourceResolution>(never.Task);
        });
        using var fixture = new Fixture(resolver);

        Task<ResourceOutcome> pending = fixture.ResolveAsync("a.png");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.Advance(fixture.Options.PerResourceTimeout);

        Assert.AreEqual(ResourceOutcomeStatus.TimedOut, (await pending.WaitAsync(TimeSpan.FromSeconds(10))).Status);
    }

    [TestMethod]
    [Requirement("FR-DIA-238")]
    public async Task TimedOutResult_IsNotCached()
    {
        int calls = 0;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Provide(s_png);
        });
        var cache = new ResourceCache();
        using (var first = new Fixture(resolver, cache: cache))
        {
            Task<ResourceOutcome> pending = first.ResolveAsync("a.png");
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
            first.Clock.Advance(first.Options.PerResourceTimeout);
            Assert.AreEqual(ResourceOutcomeStatus.TimedOut, (await pending.WaitAsync(TimeSpan.FromSeconds(10))).Status);
            first.Scope.Complete();
        }

        Assert.AreEqual(0, cache.Count);
        using var second = new Fixture(resolver, cache: cache);
        Assert.IsTrue((await second.ResolveAsync("a.png")).IsResolved);
        Assert.AreEqual(2, resolver.Calls);
    }

    // ------------------------------------------------------------------ sizes and media types

    [TestMethod]
    [Requirement("FR-DIA-239")]
    public async Task DeclaredLengthOverTheLimit_IsRefusedWithoutOpening()
    {
        bool opened = false;
        var content = new ResourceContent(
            _ =>
            {
                opened = true;
                return ValueTask.FromResult<Stream>(new MemoryStream(new byte[100]));
            },
            100,
            "image/png");
        using var fixture = new Fixture(
            FakeResolver.Returning(new ResourceResolution.Provided(content)),
            ResourceLimits.Server with { MaxExternalResourceBytes = 99 });

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, outcome.Status);
        Assert.IsFalse(opened);
        Assert.AreEqual("99", Argument(fixture.Sink.Only("PS0532"), "maxBytes"));
    }

    [TestMethod]
    [Requirement("FR-DIA-239")]
    public async Task UndeclaredLengthOverTheLimit_StopsTheReadAndLeavesNoBlob()
    {
        using var fixture = new Fixture(
            FakeResolver.Content(new byte[100], declareLength: false),
            ResourceLimits.Server with { MaxExternalResourceBytes = 64 });

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, outcome.Status);
        fixture.Sink.AssertCodes("PS0532");
        Assert.AreEqual(0, fixture.Blobs.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-239")]
    public async Task ContentAtTheLimit_IsAccepted()
    {
        using var fixture = new Fixture(
            FakeResolver.Content(new byte[64], declareLength: false),
            ResourceLimits.Server with { MaxExternalResourceBytes = 64 });

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(64, fixture.Read(outcome).Length);
    }

    [TestMethod]
    public async Task UnacceptedMediaType_IsReportedAsNotFoundWithReasonType()
    {
        using var fixture = new Fixture(FakeResolver.Content(s_png, "text/html"));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png", ResourceKind.Image, "image/png", "image/jpeg");

        Assert.AreEqual(ResourceOutcomeStatus.UnacceptableMediaType, outcome.Status);
        Assert.AreEqual("type", Argument(fixture.Sink.Only("PS0531"), "reason"));
    }

    [TestMethod]
    [DataRow("image/png", "image/png")]
    [DataRow("image/PNG; charset=x", "image/png")]
    [DataRow("image/svg+xml", "image/*")]
    [DataRow("application/pdf", "*/*")]
    [DataRow(null, "image/png")]
    public async Task AcceptedMediaTypes_MatchExactlyByWildcardOrUnknown(string? mediaType, string accepted)
    {
        using var fixture = new Fixture(FakeResolver.Content(s_png, mediaType));

        Assert.IsTrue((await fixture.ResolveAsync("a.png", ResourceKind.Image, accepted)).IsResolved);
    }

    // ------------------------------------------------------------------ failures of the resolver

    [TestMethod]
    [Requirement("FR-DIA-240")]
    public async Task ThrowingResolver_IsIsolatedAsPS0536WithoutTheMessage()
    {
        using var fixture = new Fixture(new FakeResolver((_, _) => throw new InvalidDataException("secret detail")));

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0536");
        Assert.AreEqual(typeof(InvalidDataException).FullName, Argument(diagnostic, "exceptionType"));
        Assert.DoesNotContain("secret", diagnostic.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-DIA-240")]
    public async Task FaultedResolverTaskAndFailingStream_AreIsolated()
    {
        using var fixture = new Fixture(new FakeResolver(async (request, _) =>
        {
            await Task.Yield();
            if (request.Target == "throws.png")
            {
                throw new IOException("boom");
            }

            return new ResourceResolution.Provided(new ResourceContent(
                _ => ValueTask.FromResult<Stream>(new FailingStream()),
                null,
                "image/png"));
        }));

        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, (await fixture.ResolveAsync("throws.png")).Status);
        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, (await fixture.ResolveAsync("stream.png")).Status);
        fixture.Sink.AssertCount("PS0536", 2);
        Assert.AreEqual(0, fixture.Blobs.Count);
    }

    [TestMethod]
    [Requirement("FR-DIA-240")]
    public async Task ResolverReturningNull_IsAFailure()
    {
        using var fixture = new Fixture(new FakeResolver((_, _) => ValueTask.FromResult<ResourceResolution>(null!)));

        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, (await fixture.ResolveAsync("a.png")).Status);
    }

    // ------------------------------------------------------------------ targets, schemes and data URIs

    [TestMethod]
    [Requirement("FR-DIA-234")]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("http://[bad")]
    public async Task MalformedTarget_ReportsPS0534WithoutCallingTheResolver(string target)
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver);

        Assert.AreEqual(ResourceOutcomeStatus.InvalidTarget, (await fixture.ResolveAsync(target)).Status);
        fixture.Sink.AssertCodes("PS0534");
        Assert.AreEqual(0, resolver.Calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    [DataRow("javascript:alert(1)", "javascript")]
    [DataRow("ftp://example.com/a.png", "ftp")]
    public async Task SchemeNotAllowed_ReportsPS0535WithoutCallingTheResolver(string target, string scheme)
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver);

        Assert.AreEqual(ResourceOutcomeStatus.SchemeNotAllowed, (await fixture.ResolveAsync(target)).Status);
        Assert.AreEqual(scheme, Argument(fixture.Sink.Only("PS0535"), "scheme"));
        Assert.AreEqual(0, resolver.Calls);
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public async Task DataUri_IsDecodedWithoutTheResolverAndWithoutCounting()
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver);

        ResourceOutcome outcome = await fixture.ResolveAsync("data:image/png;base64,iVBORw==");

        Assert.AreEqual("image/png", outcome.MediaType);
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, fixture.Read(outcome));
        Assert.AreEqual(0, resolver.Calls);
        Assert.AreEqual(0L, fixture.Service.RequestCount);
        fixture.Sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public async Task DataUri_IsLimitedAndChecked()
    {
        using var fixture = new Fixture(FakeResolver.Content(s_png), ResourceLimits.Server with { MaxExternalResourceBytes = 2 });

        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, (await fixture.ResolveAsync("data:text/plain,abc")).Status);
        Assert.AreEqual(ResourceOutcomeStatus.InvalidTarget, (await fixture.ResolveAsync("data:image/png;base64,***")).Status);
        Assert.AreEqual(ResourceOutcomeStatus.UnacceptableMediaType, (await fixture.ResolveAsync("data:text/plain,a", ResourceKind.Image, "image/*")).Status);
        fixture.Sink.AssertCodes("PS0532", "PS0534", "PS0531");
    }

    [TestMethod]
    [Requirement("FR-DIA-236")]
    public async Task DataUrisNotDecoded_GoToTheResolver()
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver, configure: static options => options with { DecodeDataUris = false });

        Assert.IsTrue((await fixture.ResolveAsync("data:text/plain,abc")).IsResolved);
        Assert.AreEqual(1, resolver.Calls);
    }

    // ------------------------------------------------------------------ the quota

    [TestMethod]
    [Requirement("FR-DIA-242")]
    public async Task Quota_SkipsLaterRequestsAndReportsPS0540Once()
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver, ResourceLimits.Server with { MaxExternalResources = 2 });

        Assert.IsTrue((await fixture.ResolveAsync("a.png")).IsResolved);
        Assert.IsTrue((await fixture.ResolveAsync("b.png")).IsResolved);
        Assert.IsTrue((await fixture.ResolveAsync("a.png")).IsResolved, "A key that was counted stays allowed.");
        Assert.AreEqual(ResourceOutcomeStatus.QuotaReached, (await fixture.ResolveAsync("c.png")).Status);
        Assert.AreEqual(ResourceOutcomeStatus.QuotaReached, (await fixture.ResolveAsync("d.png")).Status);

        Assert.AreEqual(2, resolver.Calls);
        Assert.AreEqual(2L, fixture.Service.RequestCount);
        Assert.AreEqual("2", Argument(fixture.Sink.Only("PS0540"), "maxExternalResources"));
    }

    // ------------------------------------------------------------------ the cache

    [TestMethod]
    [Requirement("FR-DIA-241")]
    public async Task ThirtyTwoConcurrentRequestsForOneUri_MakeOneResolverCall()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            await gate.Task.WaitAsync(token);
            return Provide(s_png);
        });
        using var fixture = new Fixture(resolver);

        var requests = new Task<ResourceOutcome>[32];
        for (int i = 0; i < requests.Length; i++)
        {
            requests[i] = Task.Run(() => fixture.ResolveAsync("https://example.com/shared.png"));
        }

        while (resolver.Calls == 0)
        {
            await Task.Yield();
        }

        await Task.Delay(50);
        gate.SetResult();
        ResourceOutcome[] outcomes = await Task.WhenAll(requests).WaitAsync(TimeSpan.FromSeconds(10));

        Assert.AreEqual(1, resolver.Calls);
        BlobId blob = outcomes[0].Blob!.Value;
        Assert.IsTrue(outcomes.All(outcome => outcome.IsResolved && outcome.Blob == blob));
        Assert.AreEqual(1, fixture.Blobs.Count);
        Assert.AreEqual(1L, fixture.Service.RequestCount);
    }

    [TestMethod]
    [Requirement("FR-DIA-241")]
    public async Task CachedResult_IsSharedWithLaterOperations()
    {
        var resolver = FakeResolver.Returning(new ResourceResolution.NotFound("gone"));
        var cache = new ResourceCache();
        using (var first = new Fixture(resolver, cache: cache))
        {
            Assert.AreEqual(ResourceOutcomeStatus.NotFound, (await first.ResolveAsync("a.png")).Status);
            first.Scope.Complete();
        }

        using var second = new Fixture(resolver, cache: cache);
        Assert.AreEqual(ResourceOutcomeStatus.NotFound, (await second.ResolveAsync("a.png")).Status);
        Assert.AreEqual(1, resolver.Calls);
        second.Sink.AssertCodes("PS0531");
        Assert.AreEqual(1L, second.Service.RequestCount, "A cache hit still counts against the quota of the operation.");
    }

    [TestMethod]
    public async Task KindIsPartOfTheKey()
    {
        var resolver = FakeResolver.Content(s_png, mediaType: null);
        using var fixture = new Fixture(resolver);

        _ = await fixture.ResolveAsync("a.bin", ResourceKind.Image);
        _ = await fixture.ResolveAsync("a.bin", ResourceKind.Audio);

        Assert.AreEqual(2, resolver.Calls);
    }

    [TestMethod]
    public async Task CacheResultsOff_AsksEveryTime()
    {
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver, configure: static options => options with { CacheResults = false });

        _ = await fixture.ResolveAsync("a.png");
        _ = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(2, resolver.Calls);
        Assert.AreEqual(0, fixture.Cache.Count);
    }

    [TestMethod]
    public async Task FailedOperation_ReleasesItsCacheEntries()
    {
        var resolver = FakeResolver.Content(s_png);
        var cache = new ResourceCache();
        using (var fixture = new Fixture(resolver, cache: cache))
        {
            _ = await fixture.ResolveAsync("a.png");
            Assert.AreEqual(1, cache.Count);
            fixture.Scope.Fail(new InvalidOperationException("the operation failed"));
        }

        Assert.AreEqual(0, cache.Count);
    }

    [TestMethod]
    public async Task CachedContent_IsCheckedAgainstTheLimitsOfTheLaterRequest()
    {
        var resolver = FakeResolver.Content(new byte[50], "image/png");
        var cache = new ResourceCache();
        using (var first = new Fixture(resolver, cache: cache))
        {
            Assert.IsTrue((await first.ResolveAsync("a.png")).IsResolved);
            first.Scope.Complete();
        }

        using var second = new Fixture(resolver, ResourceLimits.Server with { MaxExternalResourceBytes = 10 }, cache: cache);
        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, (await second.ResolveAsync("a.png")).Status);
        using var third = new Fixture(resolver, cache: cache);
        Assert.AreEqual(ResourceOutcomeStatus.UnacceptableMediaType, (await third.ResolveAsync("a.png", ResourceKind.Image, "image/jpeg")).Status);
        Assert.AreEqual(1, resolver.Calls);
    }

    [TestMethod]
    public void DisposedCache_IsRefused()
    {
        var cache = new ResourceCache();
        cache.Dispose();

        Assert.IsTrue(cache.IsDisposed);
        using var fixture = new Fixture(FakeResolver.Content(s_png), cache: cache);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => fixture.Service.ResolveAsync(Reference("a.png")).AsTask().GetAwaiter().GetResult());
    }

    // ------------------------------------------------------------------ diagnostics

    [TestMethod]
    [Requirement("FR-DIA-241")]
    public async Task OneDiagnosticPerTargetAndKind()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Denied("no")),
            configure: static options => options with { CacheResults = false });

        _ = await fixture.ResolveAsync("a.png", ResourceKind.Image);
        _ = await fixture.ResolveAsync("a.png", ResourceKind.Image);
        _ = await fixture.ResolveAsync("a.png", ResourceKind.Image);
        _ = await fixture.ResolveAsync("a.png", ResourceKind.Video);
        _ = await fixture.ResolveAsync("b.png", ResourceKind.Image);

        fixture.Sink.AssertCount("PS0530", 3);
    }

    [TestMethod]
    public async Task TargetInTheMessage_IsSanitized()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.NotFound("line\nbreak")));

        _ = await fixture.ResolveAsync("a%0Ab.png");

        Diagnostic diagnostic = fixture.Sink.Only("PS0531");
        Assert.DoesNotContain("\n", diagnostic.Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ cancellation

    [TestMethod]
    [Requirement("FR-DIA-240")]
    public async Task CallerCancellation_Propagates()
    {
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Provide(s_png);
        });
        using var fixture = new Fixture(resolver, cancellation: cancellation.Token);

        Task<ResourceOutcome> pending = fixture.ResolveAsync("a.png");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cancellation.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
        fixture.Sink.AssertNone();
        Assert.AreEqual(0, fixture.Cache.Count, "An abandoned entry is removed.");
    }

    [TestMethod]
    public async Task CancelledBeforeTheRequest_DoesNotCallTheResolver()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var resolver = FakeResolver.Content(s_png);
        using var fixture = new Fixture(resolver, cancellation: cancellation.Token);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.ResolveAsync("a.png"));
        Assert.AreEqual(0, resolver.Calls);
    }

    [TestMethod]
    public async Task RequestToken_CancelsOnlyThatRequest()
    {
        using var cancellation = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (request, token) =>
        {
            if (request.Target == "slow.png")
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }

            return Provide(s_png);
        });
        using var fixture = new Fixture(resolver);

        Task<ResourceOutcome> pending = fixture.Service.ResolveAsync(Reference("slow.png"), cancellation.Token).AsTask();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cancellation.CancelAsync();

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.IsTrue((await fixture.ResolveAsync("fast.png")).IsResolved);
    }

    [TestMethod]
    [Requirement("FR-DIA-240")]
    public async Task MaxDuration_EndsTheOperationWithPS0512()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Provide(s_png);
        });
        using var fixture = new Fixture(resolver, ResourceLimits.Server with { MaxDuration = TimeSpan.FromSeconds(2) });

        Task<ResourceOutcome> pending = fixture.ResolveAsync("a.png");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));

        ResourceLimitExceededException exception = await Assert.ThrowsAsync<ResourceLimitExceededException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.AreEqual(LimitIds.MaxDuration, exception.LimitId);
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var fixture = new Fixture(FakeResolver.Content(s_png));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceResolutionService(null!, fixture.Scope, fixture.Blobs, fixture.Cache));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceResolutionService(fixture.Options, null!, fixture.Blobs, fixture.Cache));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceResolutionService(fixture.Options, fixture.Scope, null!, fixture.Cache));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceResolutionService(fixture.Options, fixture.Scope, fixture.Blobs, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ResourceReference(ResourceKind.Image, ResourcePurpose.Render, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => fixture.Service.ResolveAsync(null!).AsTask().GetAwaiter().GetResult());
        _ = Assert.Throws<ArgumentException>(() => new ResourceResolutionService(
            fixture.Options with { MaxRedirects = -1 }, fixture.Scope, fixture.Blobs, fixture.Cache));
    }

    private sealed class FailingStream : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new IOException("broken");
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
