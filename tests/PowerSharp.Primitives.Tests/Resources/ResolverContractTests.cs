// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of the resolver contracts (T05.04.01, spec 05 section 3.5, FR-DIA-230, FR-DIA-232): the value semantics of
/// <see cref="ResourceRequest"/> and <see cref="ResourceResolution"/>, the content of <see cref="ResourceContent.FromBytes"/>,
/// the defaults and validation of <see cref="ResourceResolutionOptions"/>, and the deny-all default.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ResolverContractTests
{
    private static readonly string[] s_pngOnly = ["image/png"];
    private static readonly string[] s_kindNames = ["Image", "Audio", "Video", "OleObject", "Workbook", "SvgImage", "Stylesheet", "Document", "Other"];
    private static readonly string[] s_purposeNames = ["Render", "Export", "Embed", "Import", "Operation", "Lint"];
    private static readonly string[] s_caseNames = ["provided", "redirect", "denied", "notfound", "skip", "usedefault"];

    private static ResourceRequest Request(string target = "logo.png", IReadOnlyList<string>? accepted = null)
    {
        return new ResourceRequest(
            ResourceKind.Image,
            ResourcePurpose.Render,
            target,
            new Uri("file:///deck/logo.png"),
            new Uri("file:///deck/"),
            "/ppt/slides/slide1.xml",
            "rId2",
            "slide[1]/shape[3]",
            accepted ?? s_pngOnly,
            1024);
    }

    private static async Task<byte[]> ReadAllAsync(ResourceContent content)
    {
        await using Stream stream = await content.OpenAsync(CancellationToken.None);
        using MemoryStream copy = new();
        await stream.CopyToAsync(copy);
        return copy.ToArray();
    }

    // ------------------------------------------------------------------ ResourceRequest

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_CarriesEveryMemberOfTheRequest()
    {
        ResourceRequest request = Request();

        Assert.AreEqual(ResourceKind.Image, request.Kind);
        Assert.AreEqual(ResourcePurpose.Render, request.Purpose);
        Assert.AreEqual("logo.png", request.Target);
        Assert.AreEqual(new Uri("file:///deck/logo.png"), request.ResolvedUri);
        Assert.AreEqual(new Uri("file:///deck/"), request.BaseUri);
        Assert.AreEqual("/ppt/slides/slide1.xml", request.SourcePartName);
        Assert.AreEqual("rId2", request.RelationshipId);
        Assert.AreEqual("slide[1]/shape[3]", request.OwnerRef);
        Assert.AreSame(s_pngOnly, request.AcceptedMediaTypes);
        Assert.AreEqual(1024, request.MaxBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_EqualMembers_AreEqualAndHashAlike()
    {
        ResourceRequest first = Request();
        ResourceRequest second = Request();

        Assert.AreEqual(first, second);
        Assert.IsTrue(first == second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_WithExpression_ChangesOnlyTheNamedMember()
    {
        ResourceRequest request = Request();

        ResourceRequest changed = request with { Target = "other.png" };

        Assert.AreNotEqual(request, changed);
        Assert.AreEqual("other.png", changed.Target);
        Assert.AreEqual(request.ResolvedUri, changed.ResolvedUri);
        Assert.AreEqual("logo.png", request.Target, "The original is not changed.");
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_AcceptedMediaTypes_AreComparedAsTheListInstance()
    {
        ResourceRequest request = Request(accepted: new List<string> { "image/png" });
        ResourceRequest sameItemsOtherList = Request(accepted: new List<string> { "image/png" });

        Assert.AreNotEqual(request, sameItemsOtherList);
        Assert.AreEqual(request, request with { });
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_OptionalMembersMayBeNull()
    {
        ResourceRequest request = new(ResourceKind.Other, ResourcePurpose.Lint, "x", null, null, null, null, null, [], 0);

        Assert.IsNull(request.ResolvedUri);
        Assert.IsNull(request.BaseUri);
        Assert.IsNull(request.SourcePartName);
        Assert.IsNull(request.RelationshipId);
        Assert.IsNull(request.OwnerRef);
        Assert.IsEmpty(request.AcceptedMediaTypes);
        Assert.AreEqual(0, request.MaxBytes);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceRequest_NullTargetOrMediaTypesOrNegativeLimit_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Request(target: null!));
        Assert.Throws<ArgumentNullException>(() => new ResourceRequest(ResourceKind.Image, ResourcePurpose.Embed, "a", null, null, null, null, null, null!, 1));

        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(
            () => new ResourceRequest(ResourceKind.Image, ResourcePurpose.Embed, "a", null, null, null, null, null, [], -1));
        Assert.AreEqual("MaxBytes", negative.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceKindAndPurpose_HaveTheValuesOfTheSpecInOrder()
    {
        CollectionAssert.AreEqual(s_kindNames, Enum.GetNames<ResourceKind>());
        CollectionAssert.AreEqual(s_purposeNames, Enum.GetNames<ResourcePurpose>());
    }

    // ------------------------------------------------------------------ ResourceResolution

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public void ResourceResolution_CasesWithEqualMembers_AreEqual()
    {
        Assert.AreEqual(new ResourceResolution.Denied("no"), new ResourceResolution.Denied("no"));
        Assert.AreNotEqual(new ResourceResolution.Denied("no"), new ResourceResolution.Denied("never"));
        Assert.AreEqual(new ResourceResolution.NotFound(), new ResourceResolution.NotFound(null));
        Assert.AreNotEqual(new ResourceResolution.NotFound(), new ResourceResolution.NotFound("gone"));
        Assert.AreEqual(new ResourceResolution.Redirect(new Uri("https://a.example/x")), new ResourceResolution.Redirect(new Uri("https://a.example/x")));
        Assert.AreEqual(new ResourceResolution.Skip(), new ResourceResolution.Skip());
        Assert.AreEqual(new ResourceResolution.UseDefault(), new ResourceResolution.UseDefault());
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public void ResourceResolution_DifferentCases_AreNeverEqual()
    {
        ResourceResolution[] cases =
        [
            new ResourceResolution.Provided(ResourceContent.FromBytes(new byte[] { 1 }, null)),
            new ResourceResolution.Redirect(new Uri("https://a.example/x")),
            new ResourceResolution.Denied("no"),
            new ResourceResolution.NotFound("no"),
            new ResourceResolution.Skip(),
            new ResourceResolution.UseDefault(),
        ];

        for (int i = 0; i < cases.Length; i++)
        {
            for (int j = 0; j < cases.Length; j++)
            {
                Assert.AreEqual(i == j, cases[i].Equals(cases[j]), $"{cases[i].GetType().Name} versus {cases[j].GetType().Name}");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public void ResourceResolution_Provided_EqualsOnTheSameContentInstance()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1, 2 }, "image/png");

        Assert.AreEqual(new ResourceResolution.Provided(content), new ResourceResolution.Provided(content));
        Assert.AreSame(content, new ResourceResolution.Provided(content).Content);
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public void ResourceResolution_AllCasesAreMatchedByATypeSwitch()
    {
        ResourceResolution[] cases =
        [
            new ResourceResolution.Provided(ResourceContent.FromBytes(default, null)),
            new ResourceResolution.Redirect(new Uri("https://a.example/x")),
            new ResourceResolution.Denied("no"),
            new ResourceResolution.NotFound(),
            new ResourceResolution.Skip(),
            new ResourceResolution.UseDefault(),
        ];

        string[] names =
        [
            .. cases.Select(static resolution => resolution switch
            {
                ResourceResolution.Provided => "provided",
                ResourceResolution.Redirect => "redirect",
                ResourceResolution.Denied => "denied",
                ResourceResolution.NotFound => "notfound",
                ResourceResolution.Skip => "skip",
                ResourceResolution.UseDefault => "usedefault",
                _ => "other",
            }),
        ];

        CollectionAssert.AreEqual(s_caseNames, names);
    }

    [TestMethod]
    [Requirement("FR-DIA-233")]
    public void ResourceResolution_NullMembers_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new ResourceResolution.Provided(null!));
        Assert.Throws<ArgumentNullException>(() => new ResourceResolution.Redirect(null!));
        Assert.Throws<ArgumentNullException>(() => new ResourceResolution.Denied(null!));
    }

    // ------------------------------------------------------------------ ResourceContent

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_ReturnsTheBytesLengthAndMediaType()
    {
        byte[] bytes = [0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF];

        var content = ResourceContent.FromBytes(bytes, "image/png");

        Assert.AreEqual(6L, content.Length);
        Assert.AreEqual("image/png", content.MediaType);
        Assert.IsNull(content.CacheKey);
        CollectionAssert.AreEqual(bytes, await ReadAllAsync(content));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_EmptyAndNullMediaType_AreAllowed()
    {
        var content = ResourceContent.FromBytes(ReadOnlyMemory<byte>.Empty, null);

        Assert.AreEqual(0L, content.Length);
        Assert.IsNull(content.MediaType);
        Assert.IsEmpty(await ReadAllAsync(content));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_EveryOpen_ReturnsAnIndependentReadOnlySeekableStream()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1, 2, 3, 4 }, null);

        await using Stream first = await content.OpenAsync(CancellationToken.None);
        await using Stream second = await content.OpenAsync(CancellationToken.None);

        Assert.AreNotSame(first, second);
        Assert.IsTrue(first.CanRead);
        Assert.IsTrue(first.CanSeek);
        Assert.IsFalse(first.CanWrite);
        Assert.AreEqual(4, first.Length);
        Assert.AreEqual(0, first.Position);
        Assert.AreEqual(1, first.ReadByte());
        Assert.AreEqual(2, first.ReadByte());
        Assert.AreEqual(0, second.Position, "The streams do not share a position.");
        Assert.AreEqual(1, second.ReadByte());
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_DisposingAStream_DoesNotAffectLaterOpens()
    {
        var content = ResourceContent.FromBytes(new byte[] { 7, 8 }, null);

        Stream first = await content.OpenAsync(CancellationToken.None);
        await first.DisposeAsync();

        CollectionAssert.AreEqual(new byte[] { 7, 8 }, await ReadAllAsync(content));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_CopiesTheBytes_SoLaterChangesOfTheBufferAreNotSeen()
    {
        byte[] buffer = [1, 2, 3];
        var content = ResourceContent.FromBytes(buffer, null);

        buffer[0] = 99;

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, await ReadAllAsync(content));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public async Task FromBytes_WithACanceledToken_ThrowsOperationCanceled()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1 }, null);
        using CancellationTokenSource source = new();
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await content.OpenAsync(source.Token));
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceContent_NullOpenOrNegativeLength_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ResourceContent(null!, 1, null));

        ArgumentOutOfRangeException negative = Assert.Throws<ArgumentOutOfRangeException>(
            () => new ResourceContent(static _ => new ValueTask<Stream>(Stream.Null), -1, null));
        Assert.AreEqual("Length", negative.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceContent_UnknownLengthAndCacheKey_AreCarried()
    {
        Uri key = new("https://cache.example/a");

        ResourceContent content = new(static _ => new ValueTask<Stream>(Stream.Null), null, "text/plain", key);

        Assert.IsNull(content.Length);
        Assert.AreEqual("text/plain", content.MediaType);
        Assert.AreEqual(key, content.CacheKey);
    }

    [TestMethod]
    [Requirement("FR-DIA-232")]
    public void ResourceContent_EqualityComparesTheDelegateByReference()
    {
        Func<CancellationToken, ValueTask<Stream>> open = static _ => new ValueTask<Stream>(Stream.Null);

        Assert.AreEqual(new ResourceContent(open, 1, "a/b"), new ResourceContent(open, 1, "a/b"));
        Assert.AreNotEqual(new ResourceContent(open, 1, "a/b"), new ResourceContent(open, 2, "a/b"));
        Assert.AreNotEqual(ResourceContent.FromBytes(new byte[] { 1 }, null), ResourceContent.FromBytes(new byte[] { 1 }, null));
    }

    // ------------------------------------------------------------------ ResourceResolutionOptions

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public void Options_Defaults_MatchTheSpec()
    {
        ResourceResolutionOptions options = new();

        Assert.IsNull(options.BaseUri);
        Assert.IsTrue(options.DecodeDataUris);
        Assert.AreEqual(TimeSpan.FromSeconds(30), options.PerResourceTimeout);
        Assert.IsTrue(options.CacheResults);
        Assert.AreEqual(5, options.MaxRedirects);
        Assert.HasCount(4, options.AllowedSchemes);
        foreach (string scheme in new[] { "file", "data", "http", "https" })
        {
            Assert.Contains(scheme, options.AllowedSchemes);
        }

        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-260")]
    public void Options_DefaultSchemes_AreMatchedWithoutRegardToCase()
    {
        ResourceResolutionOptions options = new();

        Assert.Contains("HTTPS", options.AllowedSchemes);
        Assert.Contains("Data", options.AllowedSchemes);
        Assert.DoesNotContain("ftp", options.AllowedSchemes);
        Assert.DoesNotContain("javascript", options.AllowedSchemes);
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public async Task Options_DefaultResolver_DeniesEveryRequestWithoutTouchingAnything()
    {
        ResourceResolutionOptions options = new();

        ResourceResolution first = await options.Resolver.ResolveAsync(Request(), CancellationToken.None);
        ResourceResolution second = await options.Resolver.ResolveAsync(Request("https://a.example/x.png"), CancellationToken.None);

        ResourceResolution.Denied denied = Assert.IsInstanceOfType<ResourceResolution.Denied>(first);
        Assert.AreNotEqual(string.Empty, denied.Reason);
        Assert.AreEqual(first, second);
        Assert.AreSame(options.Resolver, new ResourceResolutionOptions().Resolver, "The default resolver is one shared instance.");
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public void Options_EqualDefaults_AreEqual()
    {
        Assert.AreEqual(new ResourceResolutionOptions(), new ResourceResolutionOptions());
        Assert.AreNotEqual(new ResourceResolutionOptions(), new ResourceResolutionOptions { MaxRedirects = 0 });
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public void Options_WithExpression_ReplacesTheResolver()
    {
        IResourceResolver other = new DenyAllCounter();

        ResourceResolutionOptions options = new ResourceResolutionOptions() with { Resolver = other };

        Assert.AreSame(other, options.Resolver);
        options.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public void Validate_AcceptsBoundaryValues()
    {
        new ResourceResolutionOptions
        {
            MaxRedirects = 0,
            PerResourceTimeout = TimeSpan.FromMilliseconds(1),
            AllowedSchemes = new HashSet<string>(),
            BaseUri = new Uri("https://a.example/dir/"),
        }.Validate();

        new ResourceResolutionOptions { PerResourceTimeout = TimeSpan.FromMilliseconds(int.MaxValue), AllowedSchemes = new HashSet<string> { "x-custom+v1.2" } }.Validate();
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    [DataRow(nameof(ResourceResolutionOptions.Resolver))]
    [DataRow(nameof(ResourceResolutionOptions.AllowedSchemes))]
    [DataRow(nameof(ResourceResolutionOptions.BaseUri))]
    [DataRow(nameof(ResourceResolutionOptions.PerResourceTimeout))]
    [DataRow(nameof(ResourceResolutionOptions.MaxRedirects))]
    public void Validate_InvalidMember_ThrowsNamingTheProperty(string property)
    {
        ResourceResolutionOptions options = property switch
        {
            nameof(ResourceResolutionOptions.Resolver) => new() { Resolver = null! },
            nameof(ResourceResolutionOptions.AllowedSchemes) => new() { AllowedSchemes = null! },
            nameof(ResourceResolutionOptions.BaseUri) => new() { BaseUri = new Uri("relative/dir/", UriKind.Relative) },
            nameof(ResourceResolutionOptions.PerResourceTimeout) => new() { PerResourceTimeout = TimeSpan.Zero },
            _ => new() { MaxRedirects = -1 },
        };

        ArgumentException exception = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual(property, exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    [DataRow("")]
    [DataRow("1http")]
    [DataRow("ht tp")]
    [DataRow("http:")]
    [DataRow("hé")]
    public void Validate_InvalidSchemeName_Throws(string scheme)
    {
        ResourceResolutionOptions options = new() { AllowedSchemes = new HashSet<string> { scheme } };

        ArgumentException exception = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual(nameof(ResourceResolutionOptions.AllowedSchemes), exception.ParamName);
    }

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public void Validate_TimeoutBeyondTheLimitOrNegative_Throws()
    {
        Assert.Throws<ArgumentException>(new ResourceResolutionOptions { PerResourceTimeout = TimeSpan.FromMilliseconds(-1) }.Validate);
        Assert.Throws<ArgumentException>(new ResourceResolutionOptions { PerResourceTimeout = TimeSpan.FromMilliseconds((double)int.MaxValue + 1) }.Validate);
        Assert.Throws<ArgumentException>(new ResourceResolutionOptions { PerResourceTimeout = Timeout.InfiniteTimeSpan }.Validate);
    }

    // ------------------------------------------------------------------ the interface is implementable by a caller

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public async Task IResourceResolver_ACallerImplementation_AnswersWithProvidedContent()
    {
        DenyAllCounter resolver = new(ResourceContent.FromBytes(new byte[] { 5 }, "application/octet-stream"));

        ResourceResolution answer = await resolver.ResolveAsync(Request(), CancellationToken.None);

        ResourceResolution.Provided provided = Assert.IsInstanceOfType<ResourceResolution.Provided>(answer);
        CollectionAssert.AreEqual(new byte[] { 5 }, await ReadAllAsync(provided.Content));
        Assert.AreEqual(1, resolver.Calls);
    }

    private sealed class DenyAllCounter(ResourceContent? content = null) : IResourceResolver
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            ResourceResolution answer = content is null ? new ResourceResolution.Denied("test") : new ResourceResolution.Provided(content);
            return new ValueTask<ResourceResolution>(answer);
        }
    }
}
