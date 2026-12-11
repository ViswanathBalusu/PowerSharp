// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Resources;

/// <summary>
/// Tests of the built-in resolvers (T05.04.02, spec 05 section 3.5, FR-DIA-230, FR-DIA-234, FR-DIA-235): the deny-all result, the
/// normalized keys of the in-memory resolver, the callback and the order of a chain.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BuiltInResolverTests
{
    private static readonly string[] s_noMediaTypes = [];

    private static ResourceRequest Request(string resolved)
    {
        return Request(new Uri(resolved));
    }

    private static ResourceRequest Request(Uri? resolved)
    {
        return new ResourceRequest(
            ResourceKind.Image,
            ResourcePurpose.Render,
            resolved?.OriginalString ?? "logo.png",
            resolved,
            null,
            null,
            null,
            null,
            s_noMediaTypes,
            1024);
    }

    private static ValueTask<ResourceResolution> Answer(ResourceResolution resolution)
    {
        return new ValueTask<ResourceResolution>(resolution);
    }

    private static IResourceResolver Counting(ResourceResolution answer, int[] calls)
    {
        return ResourceResolvers.Callback(
            (_, _) =>
            {
                calls[0]++;
                return Answer(answer);
            });
    }

    // ------------------------------------------------------------------ DenyAll

    [TestMethod]
    [Requirement("FR-DIA-230")]
    public async Task DenyAll_DeniesEveryRequestAndIsTheDefaultResolver()
    {
        IResourceResolver resolver = ResourceResolvers.DenyAll;

        ResourceResolution first = await resolver.ResolveAsync(Request("file:///deck/a.png"), CancellationToken.None);
        ResourceResolution second = await resolver.ResolveAsync(Request("https://example.com/b.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Denied>(first);
        Assert.IsInstanceOfType<ResourceResolution.Denied>(second);
        Assert.AreSame(resolver, ResourceResolvers.DenyAll);
        Assert.AreSame(resolver, new ResourceResolutionOptions().Resolver);
    }

    // ------------------------------------------------------------------ InMemory

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task InMemory_ServesContentByResolvedUri()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1, 2, 3 }, "image/png");
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("https://example.com/img/logo.png")] = content });

        ResourceResolution result = await resolver.ResolveAsync(Request("https://example.com/img/logo.png"), CancellationToken.None);

        ResourceResolution.Provided provided = Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
        Assert.AreSame(content, provided.Content);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    [DataRow("https://example.com/~user/logo.png", "https://example.com/%7Euser/logo.png")]
    [DataRow("https://example.com/%7euser/logo.png", "https://example.com/~user/logo.png")]
    [DataRow("HTTPS://EXAMPLE.com/a.png", "https://example.com/a.png")]
    [DataRow("https://example.com/a.png", "HTTPS://Example.COM:443/a.png")]
    [DataRow("https://example.com/a/b/../c.png", "https://example.com/a/./c.png")]
    [DataRow("https://example.com/a%2fb.png", "https://example.com/a%2Fb.png")]
    [DataRow("https://example.com", "https://example.com/")]
    [DataRow("https://example.com/a.png?x=1", "https://example.com/a.png?x=1#part")]
    public async Task InMemory_MatchesAfterRfc3986Normalization(string key, string requested)
    {
        var content = ResourceContent.FromBytes(new byte[] { 9 }, null);
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri(key)] = content });

        ResourceResolution result = await resolver.ResolveAsync(Request(requested), CancellationToken.None);

        ResourceResolution.Provided provided = Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
        Assert.AreSame(content, provided.Content);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    [DataRow("https://example.com/a.png", "https://example.com/b.png")]
    [DataRow("https://example.com/a.png", "http://example.com/a.png")]
    [DataRow("https://example.com/a.png", "https://example.com:8443/a.png")]
    [DataRow("https://example.com/a.png", "https://example.com/A.png")]
    [DataRow("https://example.com/a.png", "https://example.com/a.png?x=1")]
    [DataRow("https://example.com/a%2Fb.png", "https://example.com/a/b.png")]
    public async Task InMemory_DoesNotMatchADifferentUri_AndAnswersUseDefault(string key, string requested)
    {
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri(key)] = ResourceContent.FromBytes(new byte[] { 9 }, null) });

        ResourceResolution result = await resolver.ResolveAsync(Request(requested), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(result);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task InMemory_RequestWithoutResolvedUri_AnswersUseDefault()
    {
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("file:///deck/logo.png")] = ResourceContent.FromBytes(new byte[] { 9 }, null) });

        ResourceResolution result = await resolver.ResolveAsync(Request((Uri?)null), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(result);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task InMemory_CopiesTheDictionary()
    {
        Dictionary<Uri, ResourceContent> resources = new() { [new Uri("file:///deck/a.png")] = ResourceContent.FromBytes(new byte[] { 1 }, null) };
        IResourceResolver resolver = ResourceResolvers.InMemory(resources);

        resources[new Uri("file:///deck/b.png")] = ResourceContent.FromBytes(new byte[] { 2 }, null);
        _ = resources.Remove(new Uri("file:///deck/a.png"));

        Assert.IsInstanceOfType<ResourceResolution.Provided>(await resolver.ResolveAsync(Request("file:///deck/a.png"), CancellationToken.None));
        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(await resolver.ResolveAsync(Request("file:///deck/b.png"), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public void InMemory_InvalidDictionary_Throws()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1 }, null);

        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceResolvers.InMemory(null!));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("logo.png", UriKind.Relative)] = content }));
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("file:///a.png")] = null! }));

        // Equal after normalization: a scheme and host in another case, and an escaped unreserved character.
        // (The dictionary compares keys by reference, because Uri equality already merges most equivalent forms.)
        Dictionary<Uri, ResourceContent> duplicates = new(ReferenceEqualityComparer.Instance)
        {
            [new Uri("https://example.com/~a.png")] = content,
            [new Uri("HTTPS://EXAMPLE.com/%7Ea.png")] = content,
        };
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.InMemory(duplicates));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task InMemory_CanceledToken_Throws()
    {
        IResourceResolver resolver = ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent>());
        using CancellationTokenSource source = new();
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await resolver.ResolveAsync(Request("file:///a.png"), source.Token));
    }

    // ------------------------------------------------------------------ Callback

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task Callback_DelegatesWithTheRequestAndTheToken()
    {
        ResourceRequest request = Request("file:///deck/a.png");
        using CancellationTokenSource source = new();
        ResourceRequest? seenRequest = null;
        CancellationToken seenToken = default;
        ResourceResolution answer = new ResourceResolution.Redirect(new Uri("file:///deck/b.png"));
        IResourceResolver resolver = ResourceResolvers.Callback(
            (r, t) =>
            {
                seenRequest = r;
                seenToken = t;
                return Answer(answer);
            });

        ResourceResolution result = await resolver.ResolveAsync(request, source.Token);

        Assert.AreSame(answer, result);
        Assert.AreSame(request, seenRequest);
        Assert.AreEqual(source.Token, seenToken);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task Callback_AwaitsAnAsynchronousAnswer()
    {
        ResourceResolution answer = new ResourceResolution.NotFound("gone");
        IResourceResolver resolver = ResourceResolvers.Callback(
            async (_, _) =>
            {
                await Task.Yield();
                return answer;
            });

        ResourceResolution result = await resolver.ResolveAsync(Request("file:///deck/a.png"), CancellationToken.None);

        Assert.AreSame(answer, result);
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task Callback_Exception_Propagates()
    {
        IResourceResolver sync = ResourceResolvers.Callback((_, _) => throw new InvalidDataException("sync"));
        IResourceResolver async = ResourceResolvers.Callback(
            async (_, _) =>
            {
                await Task.Yield();
                throw new InvalidDataException("async");
            });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await sync.ResolveAsync(Request("file:///a"), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await async.ResolveAsync(Request("file:///a"), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public async Task Callback_NullAnswer_IsAnInvalidOperation()
    {
        IResourceResolver sync = ResourceResolvers.Callback((_, _) => Answer(null!));
        IResourceResolver async = ResourceResolvers.Callback(
            async (_, _) =>
            {
                await Task.Yield();
                return null!;
            });

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await sync.ResolveAsync(Request("file:///a"), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await async.ResolveAsync(Request("file:///a"), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-DIA-235")]
    public void Callback_NullCallback_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceResolvers.Callback(null!));
    }

    // ------------------------------------------------------------------ Chain

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_ReturnsTheFirstAnswerOtherThanUseDefault_AndAsksNoFurther()
    {
        int[] first = [0];
        int[] second = [0];
        int[] third = [0];
        ResourceResolution notFound = new ResourceResolution.NotFound();
        IResourceResolver chain = ResourceResolvers.Chain(
            Counting(new ResourceResolution.UseDefault(), first),
            Counting(notFound, second),
            Counting(new ResourceResolution.Denied("late"), third));

        ResourceResolution result = await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None);

        Assert.AreSame(notFound, result);
        Assert.AreEqual(1, first[0]);
        Assert.AreEqual(1, second[0]);
        Assert.AreEqual(0, third[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    [DataRow("provided")]
    [DataRow("redirect")]
    [DataRow("denied")]
    [DataRow("notfound")]
    [DataRow("skip")]
    public async Task Chain_EveryAnswerOtherThanUseDefaultEndsTheChain(string name)
    {
        ResourceResolution answer = name switch
        {
            "provided" => new ResourceResolution.Provided(ResourceContent.FromBytes(new byte[] { 1 }, null)),
            "redirect" => new ResourceResolution.Redirect(new Uri("file:///b.png")),
            "denied" => new ResourceResolution.Denied("no"),
            "notfound" => new ResourceResolution.NotFound(),
            _ => new ResourceResolution.Skip(),
        };
        int[] later = [0];
        IResourceResolver chain = ResourceResolvers.Chain(Counting(answer, [0]), Counting(new ResourceResolution.Denied("late"), later));

        ResourceResolution result = await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None);

        Assert.AreSame(answer, result);
        Assert.AreEqual(0, later[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_WhenEveryResolverAnswersUseDefault_AnswersUseDefault()
    {
        IResourceResolver chain = ResourceResolvers.Chain(
            Counting(new ResourceResolution.UseDefault(), [0]),
            Counting(new ResourceResolution.UseDefault(), [0]));
        IResourceResolver empty = ResourceResolvers.Chain();

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None));
        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(await empty.ResolveAsync(Request("file:///a.png"), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    [Requirement("FR-DIA-235")]
    public async Task Chain_InMemoryThenDenyAll_ServesKnownUrisAndDeniesTheRest()
    {
        var content = ResourceContent.FromBytes(new byte[] { 1, 2 }, "image/png");
        IResourceResolver chain = ResourceResolvers.Chain(
            ResourceResolvers.InMemory(new Dictionary<Uri, ResourceContent> { [new Uri("file:///deck/a.png")] = content }),
            ResourceResolvers.DenyAll);

        ResourceResolution known = await chain.ResolveAsync(Request("file:///deck/a.png"), CancellationToken.None);
        ResourceResolution unknown = await chain.ResolveAsync(Request("file:///deck/b.png"), CancellationToken.None);

        Assert.AreSame(content, Assert.IsInstanceOfType<ResourceResolution.Provided>(known).Content);
        Assert.IsInstanceOfType<ResourceResolution.Denied>(unknown);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_Nests()
    {
        ResourceResolution answer = new ResourceResolution.Skip();
        IResourceResolver inner = ResourceResolvers.Chain(Counting(new ResourceResolution.UseDefault(), [0]), Counting(new ResourceResolution.UseDefault(), [0]));
        IResourceResolver outer = ResourceResolvers.Chain(inner, Counting(answer, [0]));

        ResourceResolution result = await outer.ResolveAsync(Request("file:///a.png"), CancellationToken.None);

        Assert.AreSame(answer, result);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_CopiesTheArray()
    {
        int[] original = [0];
        int[] replacement = [0];
        IResourceResolver[] resolvers = [Counting(new ResourceResolution.Skip(), original)];
        IResourceResolver chain = ResourceResolvers.Chain(resolvers);

        resolvers[0] = Counting(new ResourceResolution.Skip(), replacement);
        _ = await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None);

        Assert.AreEqual(1, original[0]);
        Assert.AreEqual(0, replacement[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public void Chain_NullArrayOrElement_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ResourceResolvers.Chain(null!));
        Assert.ThrowsExactly<ArgumentException>(() => ResourceResolvers.Chain(ResourceResolvers.DenyAll, null!));
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_CanceledToken_ThrowsBeforeAskingAResolver()
    {
        int[] calls = [0];
        IResourceResolver chain = ResourceResolvers.Chain(Counting(new ResourceResolution.Skip(), calls));
        using CancellationTokenSource source = new();
        await source.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await chain.ResolveAsync(Request("file:///a.png"), source.Token));

        Assert.AreEqual(0, calls[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_ResolverException_Propagates_AndLaterResolversAreNotAsked()
    {
        int[] later = [0];
        IResourceResolver chain = ResourceResolvers.Chain(
            ResourceResolvers.Callback((_, _) => throw new InvalidDataException("boom")),
            Counting(new ResourceResolution.Skip(), later));

        await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None));

        Assert.AreEqual(0, later[0]);
    }

    [TestMethod]
    [Requirement("FR-DIA-234")]
    public async Task Chain_ResolverReturningNull_IsAnInvalidOperation()
    {
        IResourceResolver broken = new NullResolver();
        IResourceResolver chain = ResourceResolvers.Chain(broken);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await chain.ResolveAsync(Request("file:///a.png"), CancellationToken.None));
    }

    private sealed class NullResolver : IResourceResolver
    {
        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            return Answer(null!);
        }
    }
}
