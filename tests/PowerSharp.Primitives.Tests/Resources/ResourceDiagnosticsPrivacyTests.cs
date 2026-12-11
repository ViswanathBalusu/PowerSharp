// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of the privacy of resource diagnostics (T05.04.08, FR-DIA-267, FR-DIA-007): every outcome of the resolution service that is
/// reported as PS0530 to PS0540 is driven with sentinel text in the content, in resolver exceptions, in the credentials, query and
/// fragment of the target, in data URI payloads and in the directory of a file-system root, and the diagnostics (message, arguments,
/// location, element reference), the outcome detail and the exceptions that the service throws are searched for the sentinels. The
/// diagnostics name the target as written, truncated, and nothing else about the resource.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-267")]
public sealed class ResourceDiagnosticsPrivacyTests
{
    private const string ContentMarker = "SENTINEL-CONTENT-7f3a91";
    private const string ExceptionMarker = "SENTINEL-EXCEPTION-91bc40";
    private const string PasswordMarker = "SENTINEL-PASSWORD-5d2e18";
    private const string TokenMarker = "SENTINEL-TOKEN-c04a77";
    private const string FragmentMarker = "SENTINEL-FRAGMENT-1e7702";
    private const string RootMarker = "SENTINEL-ROOT-88d1c3";

    // What a target as written looks like when it carries everything that must not be logged, and what the diagnostic shows of it.
    private const string CredentialTarget = "https://alice:" + PasswordMarker + "@example.org/media/a.png?token=" + TokenMarker + "#" + FragmentMarker;
    private const string CredentialTargetShown = "https://example.org/media/a.png?[redacted]";

    private static readonly byte[] s_contentBytes = Encoding.UTF8.GetBytes(ContentMarker + " the secret text of the resource");

    private static readonly string s_contentBase64 = Convert.ToBase64String(s_contentBytes);

    private static readonly string[] s_markers =
    [
        ContentMarker,
        Convert.ToBase64String(Encoding.UTF8.GetBytes(ContentMarker)),
        s_contentBase64,
        Convert.ToHexString(Encoding.UTF8.GetBytes(ContentMarker)),
        ExceptionMarker,
        PasswordMarker,
        TokenMarker,
        FragmentMarker,
        RootMarker,
    ];

    // ------------------------------------------------------------------ fixture

    private sealed class Fixture : IDisposable
    {
        public Fixture(
            IResourceResolver resolver,
            ResourceLimits? limits = null,
            Func<ResourceResolutionOptions, ResourceResolutionOptions>? configure = null,
            DiagnosticAction sinkResponse = DiagnosticAction.Continue)
        {
            Clock = new TestClock();
            Sink = new RecordingDiagnosticsSink(sinkResponse);
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink), timeProvider: Clock);
            Blobs = new BlobStore();
            var options = new ResourceResolutionOptions { Resolver = resolver, BaseUri = new Uri("https://example.com/deck/") };
            Service = new ResourceResolutionService(configure is null ? options : configure(options), Scope, Blobs, new ResourceCache());
        }

        public TestClock Clock { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public ResourceResolutionService Service { get; }

        public async Task<ResourceOutcome> ResolveAsync(string target, ResourceKind kind = ResourceKind.Image, params string[] accepted)
        {
            var reference = new ResourceReference(kind, ResourcePurpose.Render, target)
            {
                SourcePartName = "/ppt/slides/slide1.xml",
                RelationshipId = "rId7",
                OwnerRef = "slide[1]/shape[2]",
                AcceptedMediaTypes = accepted,
            };
            return await Service.ResolveAsync(reference);
        }

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    private sealed class FakeResolver(Func<ResourceRequest, CancellationToken, ValueTask<ResourceResolution>> answer) : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return answer(request, cancellationToken);
        }

        public static FakeResolver Returning(ResourceResolution resolution)
        {
            return new FakeResolver((_, _) => ValueTask.FromResult(resolution));
        }

        public static FakeResolver Throwing(Func<Exception> create)
        {
            return new FakeResolver((_, _) => throw create());
        }
    }

    private sealed class ThrowingStream(Func<Exception> create) : Stream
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
            throw create();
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

    private static ResourceResolution.Provided Provide(byte[] bytes, string? mediaType = "image/png", bool declareLength = true)
    {
        return new ResourceResolution.Provided(new ResourceContent(
            _ => ValueTask.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
            declareLength ? bytes.Length : null,
            mediaType,
            null));
    }

    private static Exception LeakyException()
    {
        var exception = new InvalidOperationException(
            "The resolver failed on " + ExceptionMarker + " with " + ContentMarker,
            new IOException("inner " + ExceptionMarker + " at " + RootMarker));
        exception.Data["secret"] = ExceptionMarker;
        return exception;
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

    private static string Text(Diagnostic diagnostic)
    {
        var text = new StringBuilder();
        _ = text.AppendLine(diagnostic.ToString()).AppendLine(diagnostic.Message).AppendLine(diagnostic.ElementRef);
        _ = text.AppendLine(diagnostic.Location?.ToString());
        foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
        {
            _ = text.Append(argument.Key).Append('=').AppendLine(argument.Value);
        }

        return text.ToString();
    }

    private static string Text(Exception exception)
    {
        var text = new StringBuilder();
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            _ = text.AppendLine(current.ToString()).AppendLine(current.Message);
            foreach (System.Collections.DictionaryEntry entry in current.Data)
            {
                _ = text.Append(entry.Key).Append('=').AppendLine(Convert.ToString(entry.Value, CultureInfo.InvariantCulture));
            }
        }

        return text.ToString();
    }

    private static void AssertNoMarkers(string text, string what)
    {
        foreach (string marker in s_markers)
        {
            Assert.DoesNotContain(marker, text, StringComparison.OrdinalIgnoreCase, $"{what} carries '{marker}': {text}");
        }
    }

    private static void AssertClean(Fixture fixture, ResourceOutcome? outcome = null, params Exception[] exceptions)
    {
        foreach (Diagnostic diagnostic in fixture.Sink.Diagnostics)
        {
            AssertNoMarkers(Text(diagnostic), $"Diagnostic {diagnostic.Code}");
        }

        if (outcome is not null)
        {
            AssertNoMarkers(outcome.Detail ?? string.Empty, "The detail of the outcome");
        }

        foreach (Exception exception in exceptions)
        {
            AssertNoMarkers(Text(exception), "An exception");
        }
    }

    private static string TempDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "ps-diag-" + Guid.NewGuid().ToString("N"), RootMarker);
        _ = Directory.CreateDirectory(path);
        return path;
    }

    private static void DeleteTree(string directory)
    {
        try
        {
            Directory.Delete(Path.GetDirectoryName(directory)!, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The temporary directory is left behind; nothing depends on it.
        }
    }

    // ------------------------------------------------------------------ the target as written

    [TestMethod]
    [Requirement("FR-DIA-007")]
    [DataRow("https://alice:pw@example.org/a.png", "https://example.org/a.png")]
    [DataRow("https://alice@example.org:8443/a.png", "https://example.org:8443/a.png")]
    [DataRow("https://a:b@c@example.org/a.png", "https://example.org/a.png")]
    [DataRow("//alice:pw@example.org/a.png", "//example.org/a.png")]
    [DataRow("https://example.org/a.png?token=x", "https://example.org/a.png?[redacted]")]
    [DataRow("https://example.org/a.png#frag", "https://example.org/a.png#[redacted]")]
    [DataRow("https://example.org/a.png?x=1#frag", "https://example.org/a.png?[redacted]")]
    [DataRow("https://example.org?x=a@b", "https://example.org?[redacted]")]
    [DataRow("https://alice:pw@example.org", "https://example.org")]
    [DataRow("media/a.png?token=x", "media/a.png?[redacted]")]
    [DataRow("media/a.png", "media/a.png")]
    [DataRow("mailto:alice@example.org", "mailto:alice@example.org")]
    [DataRow("a/b://c@d/e.png", "a/b://c@d/e.png")]
    [DataRow("file:///C:/decks/a.png", "file:///C:/decks/a.png")]
    [DataRow("data:image/png;base64,iVBORw0KGgo=", "data:image/png;base64,[redacted]")]
    [DataRow("DATA:text/plain,hello", "DATA:text/plain,[redacted]")]
    [DataRow("data:text/plain,", "data:text/plain,")]
    [DataRow("data:text/plain;base64", "data:[redacted]")]
    [DataRow("", "")]
    public void Target_RemovesWhatMustNotBeLogged(string target, string expected)
    {
        Assert.AreEqual(expected, ResourceDiagnostics.Target(target));
    }

    [TestMethod]
    [Requirement("FR-DIA-007")]
    public void Target_TruncatesTo64CharactersAfterTheRedaction()
    {
        string longPath = "https://alice:" + PasswordMarker + "@example.org/" + new string('a', 100) + ".png";

        string shown = ResourceDiagnostics.Target(longPath);

        Assert.AreEqual(MessageText.MaxValueLength + MessageText.Ellipsis.Length, shown.Length);
        Assert.StartsWith("https://example.org/aaaa", shown);
        Assert.EndsWith(MessageText.Ellipsis, shown);
        AssertNoMarkers(shown, "The shown target");
    }

    [TestMethod]
    [Requirement("FR-DIA-007")]
    public void Target_EscapesControlAndBidirectionalCharacters()
    {
        Assert.AreEqual("a\\u000Ab\\u202Ec.png", ResourceDiagnostics.Target("a\nb\u202Ec.png"));
    }

    [TestMethod]
    public void Target_OfNull_IsEmpty()
    {
        Assert.AreEqual(string.Empty, ResourceDiagnostics.Target(null));
        Assert.AreEqual("fallback", ResourceDiagnostics.Reason(null, "fallback"));
        Assert.AreEqual("fallback", ResourceDiagnostics.Reason(string.Empty, "fallback"));
        Assert.AreEqual("why", ResourceDiagnostics.Reason("why", "fallback"));
    }

    [TestMethod]
    public void Reason_IsTruncatedAndEscaped()
    {
        string shown = ResourceDiagnostics.Reason(new string('r', 90) + "\n", "fallback");

        Assert.AreEqual(MessageText.MaxValueLength + MessageText.Ellipsis.Length, shown.Length);
        Assert.DoesNotContain('\n', shown);
    }

    [TestMethod]
    public void ExceptionType_IsTheFullTypeNameOnly()
    {
        Assert.AreEqual("System.InvalidOperationException", ResourceDiagnostics.ExceptionType(LeakyException()));
    }

    // ------------------------------------------------------------------ every outcome, with credentials in the target

    [TestMethod]
    public async Task Denied_NamesTheRedactedTargetAndTheReasonOnly()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Denied("not on the allow-list")));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Diagnostic diagnostic = fixture.Sink.Only("PS0530");
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        Assert.AreEqual("not on the allow-list", Argument(diagnostic, "reason"));
        Assert.AreEqual(2, diagnostic.Arguments.Length);
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task NotFound_NamesTheRedactedTarget()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.NotFound()));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual(CredentialTargetShown, Argument(fixture.Sink.Only("PS0531"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task Denied_WithALongReason_IsTruncated()
    {
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Denied(new string('x', 500))));

        _ = await fixture.ResolveAsync("a.png");

        string reason = Argument(fixture.Sink.Only("PS0530"), "reason");
        Assert.AreEqual(MessageText.MaxValueLength + MessageText.Ellipsis.Length, reason.Length);
    }

    [TestMethod]
    public async Task UnacceptableMediaType_ReportsTheReasonWithoutTheContent()
    {
        using var fixture = new Fixture(FakeResolver.Returning(Provide(s_contentBytes, "text/plain")));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget, ResourceKind.Image, "image/png");

        Diagnostic diagnostic = fixture.Sink.Only("PS0531");
        Assert.AreEqual("type", Argument(diagnostic, "reason"));
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task TooLarge_WithADeclaredLength_ReportsTheLimitOnly()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(Provide(s_contentBytes)),
            ResourceLimits.Server with { MaxExternalResourceBytes = 8 });

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Diagnostic diagnostic = fixture.Sink.Only("PS0532");
        Assert.AreEqual("8", Argument(diagnostic, "maxBytes"));
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task TooLarge_FoundWhileReading_ReportsTheLimitOnly()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(Provide(s_contentBytes, declareLength: false)),
            ResourceLimits.Server with { MaxExternalResourceBytes = 8 });

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, outcome.Status);
        _ = fixture.Sink.Only("PS0532");
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task TimedOut_ReportsTheTimeoutOnly()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Provide(s_contentBytes);
        });
        using var fixture = new Fixture(resolver, configure: static options => options with { PerResourceTimeout = TimeSpan.FromSeconds(5) });

        Task<ResourceOutcome> pending = fixture.ResolveAsync(CredentialTarget);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.Advance(TimeSpan.FromSeconds(5));
        ResourceOutcome outcome = await pending.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.AreEqual(ResourceOutcomeStatus.TimedOut, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0533");
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        Assert.AreEqual("00:00:05", Argument(diagnostic, "timeout"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    [DataRow("https://alice:" + PasswordMarker + "@[bad?token=" + TokenMarker, "https://[bad?[redacted]")]
    [DataRow("   ", "   ")]
    public async Task InvalidTarget_NamesTheRedactedTarget(string target, string shown)
    {
        using var fixture = new Fixture(FakeResolver.Returning(Provide(s_contentBytes)));

        ResourceOutcome outcome = await fixture.ResolveAsync(target);

        Assert.AreEqual(ResourceOutcomeStatus.InvalidTarget, outcome.Status);
        Assert.AreEqual(shown, Argument(fixture.Sink.Only("PS0534"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task SchemeNotAllowed_NamesTheSchemeAndTheRedactedTarget()
    {
        using var fixture = new Fixture(FakeResolver.Returning(Provide(s_contentBytes)));

        ResourceOutcome outcome = await fixture.ResolveAsync(
            "ftp://alice:" + PasswordMarker + "@example.org/a.png?token=" + TokenMarker);

        Diagnostic diagnostic = fixture.Sink.Only("PS0535");
        Assert.AreEqual("ftp", Argument(diagnostic, "scheme"));
        Assert.AreEqual("ftp://example.org/a.png?[redacted]", Argument(diagnostic, "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ResolverThatThrows_ReportsTheTypeNameOnly()
    {
        using var fixture = new Fixture(FakeResolver.Throwing(LeakyException));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0536");
        Assert.AreEqual("System.InvalidOperationException", Argument(diagnostic, "exceptionType"));
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        Assert.AreEqual("System.InvalidOperationException", outcome.Detail);
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ResolverThatThrowsAsynchronously_ReportsTheTypeNameOnly()
    {
        using var fixture = new Fixture(new FakeResolver(async (_, _) =>
        {
            await Task.Yield();
            throw LeakyException();
        }));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual("System.InvalidOperationException", Argument(fixture.Sink.Only("PS0536"), "exceptionType"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ContentThatFailsToOpen_ReportsTheTypeNameOnly()
    {
        var content = new ResourceContent(_ => throw LeakyException(), null, "image/png", null);
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Provided(content)));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual("System.InvalidOperationException", Argument(fixture.Sink.Only("PS0536"), "exceptionType"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ContentThatFailsWhileReading_ReportsTheTypeNameOnly()
    {
        var content = new ResourceContent(_ => ValueTask.FromResult<Stream>(new ThrowingStream(LeakyException)), null, "image/png", null);
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Provided(content)));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual(ResourceOutcomeStatus.ResolverFailed, outcome.Status);
        Assert.AreEqual("System.InvalidOperationException", Argument(fixture.Sink.Only("PS0536"), "exceptionType"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ContentWithoutAStream_IsAFailureWithoutText()
    {
        var content = new ResourceContent(_ => ValueTask.FromResult<Stream>(null!), null, "image/png", null);
        using var fixture = new Fixture(FakeResolver.Returning(new ResourceResolution.Provided(content)));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        _ = fixture.Sink.Only("PS0536");
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task ResolverThatReturnsNull_IsAFailureWithoutText()
    {
        using var fixture = new Fixture(new FakeResolver((_, _) => ValueTask.FromResult<ResourceResolution>(null!)));

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        _ = fixture.Sink.Only("PS0536");
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task RedirectLimit_NamesTheRedactedTarget()
    {
        var resolver = FakeResolver.Returning(new ResourceResolution.Redirect(
            new Uri("https://bob:" + PasswordMarker + "@mirror.example/b.png?token=" + TokenMarker)));
        using var fixture = new Fixture(resolver, configure: static options => options with { MaxRedirects = 0 });

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Diagnostic diagnostic = fixture.Sink.Only("PS0537");
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        Assert.AreEqual("0", Argument(diagnostic, "maxRedirects"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task Substitution_NamesTheRedactedTargetAndTheRedactedSubstitute()
    {
        var resolver = new FakeResolver((request, _) => ValueTask.FromResult<ResourceResolution>(request.Target == CredentialTarget
            ? new ResourceResolution.Redirect(new Uri("https://bob:" + PasswordMarker + "@mirror.example/b.png?token=" + TokenMarker + "#" + FragmentMarker))
            : Provide(s_contentBytes)));
        using var fixture = new Fixture(resolver);

        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.IsTrue(outcome.IsResolved);
        Diagnostic diagnostic = fixture.Sink.Only("PS0538");
        Assert.AreEqual(CredentialTargetShown, Argument(diagnostic, "target"));
        Assert.AreEqual("https://mirror.example/b.png?[redacted]", Argument(diagnostic, "substitute"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task RedirectToAMalformedDataUri_KeepsNothingSecretInTheOutcome()
    {
        var resolver = FakeResolver.Returning(new ResourceResolution.Redirect(
            new Uri("data:text/plain;base64," + s_contentBase64 + "!", UriKind.Absolute)));
        using var fixture = new Fixture(resolver);

        ResourceOutcome outcome = await fixture.ResolveAsync("a.png");

        Assert.AreEqual(ResourceOutcomeStatus.InvalidTarget, outcome.Status);
        Assert.IsNull(outcome.Detail);
        Assert.AreEqual("a.png", Argument(fixture.Sink.Only("PS0534"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task Quota_NamesTheLimitOnly()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(Provide(s_contentBytes)),
            ResourceLimits.Server with { MaxExternalResources = 1 });

        Assert.IsTrue((await fixture.ResolveAsync("first.png")).IsResolved);
        ResourceOutcome outcome = await fixture.ResolveAsync(CredentialTarget);

        Assert.AreEqual(ResourceOutcomeStatus.QuotaReached, outcome.Status);
        Diagnostic diagnostic = fixture.Sink.Only("PS0540");
        Assert.AreEqual(1, diagnostic.Arguments.Length);
        Assert.AreEqual("1", Argument(diagnostic, "maxExternalResources"));
        AssertClean(fixture, outcome);
    }

    // ------------------------------------------------------------------ data URIs are content

    [TestMethod]
    public async Task DataUri_WithAnUnacceptableType_NamesTheHeaderWithoutThePayload()
    {
        using var fixture = new Fixture(FakeResolver.Returning(Provide(s_contentBytes)));

        ResourceOutcome outcome = await fixture.ResolveAsync("data:text/plain;base64," + s_contentBase64, ResourceKind.Image, "image/png");

        Assert.AreEqual(ResourceOutcomeStatus.UnacceptableMediaType, outcome.Status);
        Assert.AreEqual("data:text/plain;base64,[redacted]", Argument(fixture.Sink.Only("PS0531"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task DataUri_ThatIsTooLarge_NamesTheHeaderWithoutThePayload()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(Provide(s_contentBytes)),
            ResourceLimits.Server with { MaxExternalResourceBytes = 4 });

        ResourceOutcome outcome = await fixture.ResolveAsync("data:text/plain;base64," + s_contentBase64);

        Assert.AreEqual(ResourceOutcomeStatus.TooLarge, outcome.Status);
        Assert.AreEqual("data:text/plain;base64,[redacted]", Argument(fixture.Sink.Only("PS0532"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task DataUri_ThatIsMalformed_NamesTheHeaderWithoutThePayload()
    {
        using var fixture = new Fixture(FakeResolver.Returning(Provide(s_contentBytes)));

        ResourceOutcome outcome = await fixture.ResolveAsync("data:text/plain;base64," + ContentMarker + "***");

        Assert.AreEqual(ResourceOutcomeStatus.InvalidTarget, outcome.Status);
        Assert.AreEqual("data:text/plain;base64,[redacted]", Argument(fixture.Sink.Only("PS0534"), "target"));
        AssertClean(fixture, outcome);
    }

    [TestMethod]
    public async Task DataUri_PassedToTheResolver_NamesTheHeaderWithoutThePayload()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(new ResourceResolution.Denied("no data")),
            configure: static options => options with { DecodeDataUris = false });

        ResourceOutcome outcome = await fixture.ResolveAsync("data:text/plain;base64," + s_contentBase64);

        Assert.AreEqual("data:text/plain;base64,[redacted]", Argument(fixture.Sink.Only("PS0530"), "target"));
        AssertClean(fixture, outcome);
    }

    // ------------------------------------------------------------------ the exceptions that the service throws

    [TestMethod]
    public async Task MaxDuration_ThrowsWithoutTheTarget()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolver = new FakeResolver(async (_, token) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Provide(s_contentBytes);
        });
        using var fixture = new Fixture(resolver, ResourceLimits.Server with { MaxDuration = TimeSpan.FromSeconds(2) });

        Task<ResourceOutcome> pending = fixture.ResolveAsync(CredentialTarget);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        fixture.Clock.Advance(TimeSpan.FromSeconds(2));

        ResourceLimitExceededException exception = await Assert.ThrowsAsync<ResourceLimitExceededException>(() => pending.WaitAsync(TimeSpan.FromSeconds(10)));
        AssertClean(fixture, null, exception);
    }

    [TestMethod]
    public async Task Abort_ThrowsWithoutTheTarget()
    {
        using var fixture = new Fixture(
            FakeResolver.Returning(new ResourceResolution.Denied("no")),
            sinkResponse: DiagnosticAction.Abort);

        _ = await fixture.ResolveAsync(CredentialTarget);
        DiagnosticAbortedException exception = await Assert.ThrowsAsync<DiagnosticAbortedException>(() => fixture.ResolveAsync(CredentialTarget + "2"));

        AssertClean(fixture, null, exception);
    }

    [TestMethod]
    public async Task ResolverThatThrowsForTheCaller_DoesNotLeakIntoCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        var resolver = new FakeResolver(async (_, token) =>
        {
            await cancellation.CancelAsync();
            token.ThrowIfCancellationRequested();
            throw LeakyException();
        });
        using var fixture = new Fixture(resolver);
        var reference = new ResourceReference(ResourceKind.Image, ResourcePurpose.Render, CredentialTarget);

        OperationCanceledException exception = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await fixture.Service.ResolveAsync(reference, cancellation.Token));

        AssertClean(fixture, null, exception);
    }

    // ------------------------------------------------------------------ the file-system resolver: contents and absolute paths

    private sealed class FileFixture : IDisposable
    {
        public FileFixture(long resolverMaxBytes = FileSystemResolverOptions.DefaultMaxBytes, ResourceLimits? limits = null)
        {
            Root = TempDirectory();
            Parent = Path.GetDirectoryName(Root)!;
            Inner = new Fixture(
                ResourceResolvers.FileSystem(new FileSystemResolverOptions([Root]) { MaxBytes = resolverMaxBytes }),
                limits,
                static options => options with { BaseUri = null });
        }

        public string Root { get; }

        public string Parent { get; }

        public Fixture Inner { get; }

        public string Write(string name, byte[]? content = null, bool inParent = false)
        {
            string path = Path.Combine(inParent ? Parent : Root, name);
            File.WriteAllBytes(path, content ?? s_contentBytes);
            return path;
        }

        public void Dispose()
        {
            Inner.Dispose();
            DeleteTree(Root);
        }
    }

    [TestMethod]
    public async Task FileSystem_ReadableFile_IsStoredWithoutADiagnostic()
    {
        using var files = new FileFixture();
        _ = files.Write("a.png");

        ResourceOutcome outcome = await files.Inner.ResolveAsync("a.png");

        Assert.IsTrue(outcome.IsResolved);
        files.Inner.Sink.AssertNone();
    }

    [TestMethod]
    public async Task FileSystem_MissingFile_NamesTheTargetAsWritten()
    {
        using var files = new FileFixture();

        ResourceOutcome outcome = await files.Inner.ResolveAsync("missing/a.png");

        Diagnostic diagnostic = files.Inner.Sink.Only("PS0531");
        Assert.AreEqual("missing/a.png", Argument(diagnostic, "target"));
        Assert.AreEqual("The file does not exist.", Argument(diagnostic, "reason"));
        AssertClean(files.Inner, outcome);
    }

    [TestMethod]
    public async Task FileSystem_FileLargerThanTheResolverLimit_DoesNotShowContentOrPath()
    {
        using var files = new FileFixture(resolverMaxBytes: 4);
        _ = files.Write("big.png");

        ResourceOutcome outcome = await files.Inner.ResolveAsync("big.png");

        Diagnostic diagnostic = files.Inner.Sink.Only("PS0530");
        Assert.AreEqual("big.png", Argument(diagnostic, "target"));
        AssertClean(files.Inner, outcome);
    }

    [TestMethod]
    public async Task FileSystem_FileLargerThanTheOperationLimit_DoesNotShowContentOrPath()
    {
        using var files = new FileFixture(limits: ResourceLimits.Server with { MaxExternalResourceBytes = 8 });
        _ = files.Write("big.png");

        ResourceOutcome outcome = await files.Inner.ResolveAsync("big.png");

        Diagnostic diagnostic = files.Inner.Sink.Only("PS0532");
        Assert.AreEqual("big.png", Argument(diagnostic, "target"));
        Assert.AreEqual("8", Argument(diagnostic, "maxBytes"));
        AssertClean(files.Inner, outcome);
    }

    [TestMethod]
    public async Task FileSystem_FileOutsideTheRoots_DoesNotShowContentOrPath()
    {
        using var files = new FileFixture();
        _ = files.Write("outside.png", inParent: true);

        ResourceOutcome outcome = await files.Inner.ResolveAsync("../outside.png");

        Diagnostic diagnostic = files.Inner.Sink.Only("PS0530");
        Assert.AreEqual("../outside.png", Argument(diagnostic, "target"));
        AssertClean(files.Inner, outcome);
    }

    [TestMethod]
    public async Task FileSystem_Directory_DoesNotShowThePath()
    {
        using var files = new FileFixture();
        _ = Directory.CreateDirectory(Path.Combine(files.Root, "folder"));

        ResourceOutcome outcome = await files.Inner.ResolveAsync("folder");

        _ = files.Inner.Sink.Only("PS0530");
        AssertClean(files.Inner, outcome);
    }

    [TestMethod]
    public async Task FileSystem_FileThatCannotBeOpened_ReportsTheTypeNameNotTheMessageWithThePath()
    {
        using var files = new FileFixture();
        string path = files.Write("locked.png");

        // The exclusive lock makes the open fail with an IOException whose message names the absolute path.
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        ResourceOutcome outcome = await files.Inner.ResolveAsync("locked.png");

        if (outcome.Status == ResourceOutcomeStatus.Resolved)
        {
            Assert.Inconclusive("This file system allows a second reader on a locked file.");
        }

        AssertClean(files.Inner, outcome);
        Diagnostic diagnostic = files.Inner.Sink.Diagnostics.Single();
        Assert.AreEqual("locked.png", Argument(diagnostic, "target"));
        if (diagnostic.Code.Value == "PS0536")
        {
            Assert.AreEqual("System.IO.IOException", Argument(diagnostic, "exceptionType"));
        }
    }

    [TestMethod]
    public async Task FileSystem_AbsoluteFileUriOutsideTheRoots_ShowsOnlyTheTargetAsWritten()
    {
        using var files = new FileFixture();
        string outside = files.Write("outside.png", inParent: true);
        string target = new Uri(outside).AbsoluteUri;

        ResourceOutcome outcome = await files.Inner.ResolveAsync(target);

        Diagnostic diagnostic = files.Inner.Sink.Only("PS0530");

        // The target as written is the caller's own text; the content and the reason hold nothing more.
        Assert.AreEqual(MessageText.Sanitize(ResourceDiagnostics.Redact(target)), Argument(diagnostic, "target"));
        Assert.AreEqual("The path is outside the allowed roots.", Argument(diagnostic, "reason"));
        AssertNoMarkers(outcome.Detail ?? string.Empty, "The detail of the outcome");
        Assert.DoesNotContain(ContentMarker, Text(diagnostic), StringComparison.Ordinal);
        Assert.DoesNotContain(ExceptionMarker, Text(diagnostic), StringComparison.Ordinal);
    }
}
