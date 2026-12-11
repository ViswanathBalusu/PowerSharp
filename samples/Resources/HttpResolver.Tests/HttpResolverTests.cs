// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using HttpResolver;
using PowerSharp.Primitives.Resources;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests.Http;

/// <summary>
/// Tests of the HTTP resolver sample (T05.04.07, FR-DIA-266). No test reaches the network. The checks that run before and after the connection
/// are tested with a fake handler; the connect callback, which is the defense against DNS rebinding, is tested against a server on the
/// loopback interface with a fake name lookup, and only where the test sets <see cref="HttpResolverOptions.AllowLoopback"/> itself.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DIA-266")]
public sealed class HttpResolverTests
{
    private static readonly byte[] s_png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
    private static readonly string[] s_noMediaTypes = [];
    private static readonly int[] s_defaultPorts = [80, 443];
    private static readonly string[] s_redirectLookups = ["files.example.test", "metadata.example.test"];

    private static ResourceRequest Request(string uri, long maxBytes = 1024 * 1024, string[]? accepted = null)
    {
        return new ResourceRequest(ResourceKind.Image, ResourcePurpose.Render, uri, new Uri(uri), null, null, null, null, accepted ?? s_noMediaTypes, maxBytes);
    }

    private static HttpResponseMessage Png(byte[]? body = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body ?? s_png) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return response;
    }

    private static HttpResponseMessage Redirect(string location, HttpStatusCode status = HttpStatusCode.Found)
    {
        var response = new HttpResponseMessage(status);
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        return response;
    }

    private static HttpResourceResolver WithHandler(HttpResolverOptions options, FakeHandler handler)
    {
        return new HttpResourceResolver(options, static (_, _) => throw new InvalidOperationException("A test with a fake handler must not look up a name."), handler);
    }

    private static HttpResourceResolver WithLookup(HttpResolverOptions options, Func<string, IPAddress[]> lookup)
    {
        return new HttpResourceResolver(options, (host, _) => new ValueTask<IPAddress[]>(lookup(host)), handler: null);
    }

    private static readonly HttpResolverOptions s_loopbackServer = new() { AllowInsecureHttp = true, AllowLoopback = true, AllowedPorts = null, Timeout = TimeSpan.FromSeconds(8) };

    private static string DeniedReason(ResourceResolution resolution)
    {
        return Assert.IsInstanceOfType<ResourceResolution.Denied>(resolution).Reason;
    }

    private static byte[] Read(ResourceResolution resolution, out string? mediaType)
    {
        ResourceContent content = Assert.IsInstanceOfType<ResourceResolution.Provided>(resolution).Content;
        mediaType = content.MediaType;
        using Stream stream = content.OpenAsync(CancellationToken.None).AsTask().GetAwaiter().GetResult();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ------------------------------------------------------------------ What the resolver serves

    [TestMethod]
    [DataRow("file:///deck/logo.png")]
    [DataRow("data:image/png;base64,AAAA")]
    [DataRow("ftp://example.com/logo.png")]
    [DataRow("javascript:alert(1)")]
    [DataRow("mailto:someone@example.com")]
    public async Task ResolveAsync_NotAWebAddress_AnswersUseDefaultWithoutTouchingTheNetwork(string uri)
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request(uri), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(result);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_RequestWithoutResolvedUri_AnswersUseDefault()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);
        ResourceRequest request = Request("https://example.com/a.png") with { ResolvedUri = null };

        ResourceResolution result = await resolver.ResolveAsync(request, CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.UseDefault>(result);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_Https_ReturnsTheBytesAndTheMediaType()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/logo.png"), CancellationToken.None);

        CollectionAssert.AreEqual(s_png, Read(result, out string? mediaType));
        Assert.AreEqual("image/png", mediaType);
        Assert.AreEqual(1, handler.Seen.Count);
        Assert.AreEqual(HttpMethod.Get, handler.Seen[0].Method);
    }

    [TestMethod]
    public async Task ResolveAsync_Http_IsDeniedByDefaultAndNeverSent()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("http://images.example.com/logo.png"), CancellationToken.None);

        Assert.Contains("https", DeniedReason(result), StringComparison.Ordinal);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_HttpWhenAllowed_IsServed()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { AllowInsecureHttp = true }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("http://images.example.com/logo.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
    }

    [TestMethod]
    public async Task ResolveAsync_UserInfoInTheUri_IsDeniedNotSent()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://user:secret@images.example.com/logo.png"), CancellationToken.None);

        string reason = DeniedReason(result);
        Assert.DoesNotContain("secret", reason, StringComparison.Ordinal);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    [DataRow("https://images.example.com:8443/logo.png")]
    [DataRow("https://images.example.com:22/logo.png")]
    [DataRow("https://images.example.com:80/logo.png")] // https on the http port is not the standard https port
    public async Task ResolveAsync_PortOutsideTheAllowedSet_IsDenied(string uri)
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { AllowedPorts = new HashSet<int> { 443 } }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request(uri), CancellationToken.None);

        Assert.Contains("port", DeniedReason(result), StringComparison.Ordinal);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_AnyPortWhenTheSetIsNull_IsServed()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { AllowedPorts = null }, FakeHandler.Returning(() => Png()));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com:8443/logo.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
    }

    [TestMethod]
    [DataRow("https://images.example.com/a.png", true)]
    [DataRow("https://IMAGES.example.com/a.png", true)]
    [DataRow("https://cdn.assets.example.org/a.png", true)]
    [DataRow("https://assets.example.org/a.png", false)] // *.assets.example.org does not match the parent
    [DataRow("https://evil-images.example.com/a.png", false)]
    [DataRow("https://images.example.com.evil.test/a.png", false)]
    [DataRow("https://93.184.216.34/a.png", false)]
    public async Task ResolveAsync_HostAllowList_IsEnforced(string uri, bool served)
    {
        var handler = FakeHandler.Returning(() => Png());
        var options = new HttpResolverOptions { AllowedHosts = ["images.example.com", "*.assets.example.org"] };
        using HttpResourceResolver resolver = WithHandler(options, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request(uri), CancellationToken.None);

        if (served)
        {
            Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
        }
        else
        {
            Assert.Contains("allow-list", DeniedReason(result), StringComparison.Ordinal);
            Assert.IsEmpty(handler.Seen);
        }
    }

    // ------------------------------------------------------------------ Addresses written in the URI

    [TestMethod]
    [DataRow("https://127.0.0.1/a.png", "loopback")]
    [DataRow("https://127.1/a.png", "loopback")]
    [DataRow("https://0x7f.0.0.1/a.png", "loopback")]
    [DataRow("https://2130706433/a.png", "loopback")]
    [DataRow("https://[::1]/a.png", "loopback")]
    [DataRow("https://[::ffff:127.0.0.1]/a.png", "loopback")]
    [DataRow("https://0.0.0.0/a.png", "unspecified")]
    [DataRow("https://[::]/a.png", "unspecified")]
    [DataRow("https://169.254.169.254/latest/meta-data/", "link-local")]
    [DataRow("https://[fe80::1]/a.png", "link-local")]
    [DataRow("https://[::ffff:169.254.169.254]/a.png", "link-local")]
    [DataRow("https://[64:ff9b::a9fe:a9fe]/a.png", "link-local")]
    [DataRow("https://10.0.0.1/a.png", "private")]
    [DataRow("https://172.16.0.1/a.png", "private")]
    [DataRow("https://192.168.1.1/a.png", "private")]
    [DataRow("https://[fd00::1]/a.png", "private")]
    [DataRow("https://[2002:a00:1::]/a.png", "private")]
    [DataRow("https://100.64.0.1/a.png", "carrier-grade")]
    [DataRow("https://224.0.0.1/a.png", "multicast")]
    [DataRow("https://[ff02::1]/a.png", "multicast")]
    [DataRow("https://255.255.255.255/a.png", "broadcast")]
    [DataRow("https://192.0.2.1/a.png", "documentation")]
    [DataRow("https://198.18.0.1/a.png", "benchmarking")]
    [DataRow("https://240.0.0.1/a.png", "reserved")]
    [DataRow("https://[2001::1]/a.png", "reserved")]
    public async Task ResolveAsync_AddressLiteralThatIsNotPublic_IsDeniedBeforeAnythingIsSent(string uri, string kind)
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { AllowedPorts = null }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request(uri), CancellationToken.None);

        Assert.Contains(kind, DeniedReason(result), StringComparison.Ordinal);
        Assert.IsEmpty(handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_LoopbackLiteral_IsServedOnlyWhenAllowedAndStillNotLinkLocal()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { AllowLoopback = true, AllowPrivateNetworks = true }, handler);

        ResourceResolution loopback = await resolver.ResolveAsync(Request("https://127.0.0.1/a.png"), CancellationToken.None);
        ResourceResolution privateNetwork = await resolver.ResolveAsync(Request("https://10.0.0.1/a.png"), CancellationToken.None);
        ResourceResolution metadata = await resolver.ResolveAsync(Request("https://169.254.169.254/latest/meta-data/"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Provided>(loopback);
        Assert.IsInstanceOfType<ResourceResolution.Provided>(privateNetwork);
        Assert.Contains("link-local", DeniedReason(metadata), StringComparison.Ordinal);
        Assert.HasCount(2, handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_PublicAddressLiteral_IsServed()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => Png()));

        ResourceResolution v4 = await resolver.ResolveAsync(Request("https://93.184.216.34/a.png"), CancellationToken.None);
        ResourceResolution v6 = await resolver.ResolveAsync(Request("https://[2606:4700:4700::1111]/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Provided>(v4);
        Assert.IsInstanceOfType<ResourceResolution.Provided>(v6);
    }

    // ------------------------------------------------------------------ The request that is sent

    [TestMethod]
    public async Task ResolveAsync_Request_CarriesNoCredentialsCookiesOrReferer()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        await resolver.ResolveAsync(Request("https://images.example.com/logo.png?token=abc"), CancellationToken.None);

        string headers = handler.Seen.Single().Headers;
        Assert.DoesNotContain("Authorization", headers, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cookie", headers, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Referer", headers, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("User-Agent: PowerSharp-HttpResolver-Sample", headers, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_AcceptHeader_ListsTheRequestedTypesOrTheAllowedOnes()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        await resolver.ResolveAsync(Request("https://images.example.com/a.png", accepted: ["image/png", "image/jpeg"]), CancellationToken.None);
        await resolver.ResolveAsync(Request("https://images.example.com/b.png"), CancellationToken.None);

        Assert.Contains("Accept: image/png,image/jpeg", handler.Seen[0].Headers, StringComparison.Ordinal);
        Assert.Contains("image/svg+xml", handler.Seen[1].Headers, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ Status codes

    [TestMethod]
    [DataRow(HttpStatusCode.NotFound)]
    [DataRow(HttpStatusCode.Gone)]
    [DataRow(HttpStatusCode.InternalServerError)]
    [DataRow(HttpStatusCode.ServiceUnavailable)]
    [DataRow(HttpStatusCode.NoContent)]
    [DataRow(HttpStatusCode.NotModified)]
    public async Task ResolveAsync_OtherStatus_IsNotFound(HttpStatusCode status)
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => new HttpResponseMessage(status)));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.Unauthorized)]
    [DataRow(HttpStatusCode.Forbidden)]
    [DataRow(HttpStatusCode.ProxyAuthenticationRequired)]
    public async Task ResolveAsync_AuthenticationRequired_IsDeniedBecauseNoCredentialsAreSent(HttpStatusCode status)
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => new HttpResponseMessage(status)));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("credentials", DeniedReason(result), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_TransportFailure_IsNotFoundAndNeverRepeatsTheExceptionText()
    {
        var handler = new FakeHandler((_, _) => throw new HttpRequestException("secret-marker from the transport"));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        ResourceResolution.NotFound notFound = Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
        Assert.DoesNotContain("secret-marker", notFound.Reason ?? string.Empty, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ Content type

    [TestMethod]
    [DataRow("text/html")]
    [DataRow("application/octet-stream")]
    [DataRow("application/javascript")]
    [DataRow("application/x-msdownload")]
    [DataRow("image")]
    [DataRow("text/plain")]
    public async Task ResolveAsync_ContentTypeNotOnTheAllowList_IsDenied(string mediaType)
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(s_png) };
            response.Content.Headers.TryAddWithoutValidation("Content-Type", mediaType);
            return response;
        }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("content type", DeniedReason(result), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_MissingContentType_IsDenied()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(s_png) }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("content type", DeniedReason(result), StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("IMAGE/PNG", "image/png")]
    [DataRow("image/png; charset=binary", "image/png")]
    [DataRow("Image/SVG+XML", "image/svg+xml")]
    public async Task ResolveAsync_ContentTypeIsMatchedWithoutCaseAndParameters(string header, string expected)
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(s_png) };
            response.Content.Headers.TryAddWithoutValidation("Content-Type", header);
            return response;
        }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Read(result, out string? mediaType);
        Assert.AreEqual(expected, mediaType);
    }

    [TestMethod]
    public async Task ResolveAsync_RequestAcceptsOnlySomeTypes_NarrowsTheAllowList()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => Png()));

        ResourceResolution refused = await resolver.ResolveAsync(Request("https://images.example.com/a.png", accepted: ["image/jpeg"]), CancellationToken.None);
        ResourceResolution wildcard = await resolver.ResolveAsync(Request("https://images.example.com/a.png", accepted: ["image/*"]), CancellationToken.None);
        ResourceResolution exact = await resolver.ResolveAsync(Request("https://images.example.com/a.png", accepted: ["image/png"]), CancellationToken.None);

        Assert.Contains("content type", DeniedReason(refused), StringComparison.Ordinal);
        Assert.IsInstanceOfType<ResourceResolution.Provided>(wildcard);
        Assert.IsInstanceOfType<ResourceResolution.Provided>(exact);
    }

    [TestMethod]
    public async Task ResolveAsync_RequestCannotWidenTheAllowList()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(s_png) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
            return response;
        }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png", accepted: ["*/*", "text/html"]), CancellationToken.None);

        Assert.Contains("content type", DeniedReason(result), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ Size

    [TestMethod]
    public async Task ResolveAsync_ContentLengthOverTheLimit_IsDeniedWithoutReadingTheBody()
    {
        var stream = new ThrowingStream();
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxResponseBytes = 1000 }, FakeHandler.Returning(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(stream) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            response.Content.Headers.ContentLength = 5000;
            return response;
        }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("larger", DeniedReason(result), StringComparison.Ordinal);
        Assert.IsFalse(stream.WasRead);
    }

    [TestMethod]
    public async Task ResolveAsync_BodyWithoutContentLengthOverTheLimit_IsDenied()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxResponseBytes = 1000 }, FakeHandler.Returning(() =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(new byte[5000], "image/png") }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("larger", DeniedReason(result), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_BodyExactlyAtTheLimit_IsServed()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxResponseBytes = 5000 }, FakeHandler.Returning(() =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new UnknownLengthContent(new byte[5000], "image/png") }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.HasCount(5000, Read(result, out _));
    }

    [TestMethod]
    public async Task ResolveAsync_RequestLimitSmallerThanTheOptionLimit_Wins()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => Png(new byte[200])));

        ResourceResolution small = await resolver.ResolveAsync(Request("https://images.example.com/a.png", maxBytes: 199), CancellationToken.None);
        ResourceResolution enough = await resolver.ResolveAsync(Request("https://images.example.com/a.png", maxBytes: 200), CancellationToken.None);
        ResourceResolution none = await resolver.ResolveAsync(Request("https://images.example.com/a.png", maxBytes: 0), CancellationToken.None);

        Assert.Contains("larger", DeniedReason(small), StringComparison.Ordinal);
        Assert.IsInstanceOfType<ResourceResolution.Provided>(enough);
        Assert.Contains("larger", DeniedReason(none), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_OptionLimitSmallerThanTheRequestLimit_Wins()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxResponseBytes = 100 }, FakeHandler.Returning(() => Png(new byte[200])));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png", maxBytes: 1_000_000), CancellationToken.None);

        Assert.Contains("larger", DeniedReason(result), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ Redirects

    [TestMethod]
    public async Task ResolveAsync_Redirect_IsFollowedWithANewRequestThatCarriesNothingFromTheFirst()
    {
        var handler = new FakeHandler((request, _) => Task.FromResult(request.RequestUri!.AbsolutePath == "/old.png" ? Redirect("/new/logo.png") : Png()));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/old.png"), CancellationToken.None);

        CollectionAssert.AreEqual(s_png, Read(result, out _));
        Assert.HasCount(2, handler.Seen);
        Assert.AreEqual("https://images.example.com/new/logo.png", handler.Seen[1].Uri.AbsoluteUri);
        Assert.DoesNotContain("Referer", handler.Seen[1].Headers, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Authorization", handler.Seen[1].Headers, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    [DataRow(HttpStatusCode.MovedPermanently)]
    [DataRow(HttpStatusCode.Found)]
    [DataRow(HttpStatusCode.SeeOther)]
    [DataRow(HttpStatusCode.TemporaryRedirect)]
    [DataRow(HttpStatusCode.PermanentRedirect)]
    public async Task ResolveAsync_EveryRedirectStatus_IsFollowed(HttpStatusCode status)
    {
        var handler = new FakeHandler((request, _) => Task.FromResult(request.RequestUri!.AbsolutePath == "/a.png" ? Redirect("https://cdn.example.com/b.png", status) : Png()));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Provided>(result);
        Assert.AreEqual("cdn.example.com", handler.Seen[1].Uri.Host);
    }

    [TestMethod]
    public async Task ResolveAsync_MoreRedirectsThanTheLimit_IsDenied()
    {
        var handler = new FakeHandler((request, _) => Task.FromResult(Redirect("/next" + Guid.NewGuid().ToString("N"))));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxRedirects = 2 }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("redirects", DeniedReason(result), StringComparison.Ordinal);
        Assert.HasCount(3, handler.Seen); // the request and two redirects; the third redirect is not followed
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectLimitZero_FollowsNone()
    {
        var handler = new FakeHandler((_, _) => Task.FromResult(Redirect("/b.png")));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { MaxRedirects = 0 }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains("redirects", DeniedReason(result), StringComparison.Ordinal);
        Assert.HasCount(1, handler.Seen);
    }

    [TestMethod]
    [DataRow("http://images.example.com/b.png", "https")] // downgrade
    [DataRow("ftp://images.example.com/b.png", "http and https")]
    [DataRow("file:///etc/passwd", "http and https")]
    [DataRow("https://127.0.0.1/b.png", "loopback")]
    [DataRow("https://169.254.169.254/latest/meta-data/", "link-local")]
    [DataRow("https://[::ffff:10.0.0.1]/b.png", "private")]
    [DataRow("https://user:pass@images.example.com/b.png", "user name")]
    [DataRow("https://images.example.com:6379/b.png", "port")]
    public async Task ResolveAsync_RedirectToATargetThatIsNotAllowed_IsDeniedAndNotSent(string location, string reasonPart)
    {
        var handler = new FakeHandler((request, _) => Task.FromResult(request.RequestUri!.AbsolutePath == "/a.png" ? Redirect(location) : Png()));
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.Contains(reasonPart, DeniedReason(result), StringComparison.Ordinal);
        Assert.HasCount(1, handler.Seen);
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectWithoutLocation_IsNotFound()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), FakeHandler.Returning(() => new HttpResponseMessage(HttpStatusCode.Found)));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    // ------------------------------------------------------------------ Time and cancellation

    [TestMethod]
    public async Task ResolveAsync_ServerThatNeverAnswers_TimesOutAsNotFound()
    {
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Png();
        });
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { Timeout = TimeSpan.FromMilliseconds(100) }, handler);

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        ResourceResolution.NotFound notFound = Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
        Assert.Contains("timed out", notFound.Reason ?? string.Empty, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_BodyThatNeverEnds_TimesOutAsNotFound()
    {
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions { Timeout = TimeSpan.FromMilliseconds(200) }, FakeHandler.Returning(() =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new StallingStream()) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return response;
        }));

        ResourceResolution result = await resolver.ResolveAsync(Request("https://images.example.com/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    [TestMethod]
    public async Task ResolveAsync_CallerCancellation_Propagates()
    {
        var handler = new FakeHandler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return Png();
        });
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);
        using var cancellation = new CancellationTokenSource();
        cancellation.CancelAfter(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await resolver.ResolveAsync(Request("https://images.example.com/a.png"), cancellation.Token));
    }

    [TestMethod]
    public async Task ResolveAsync_AlreadyCanceled_ThrowsBeforeAnyRequest()
    {
        var handler = FakeHandler.Returning(() => Png());
        using HttpResourceResolver resolver = WithHandler(new HttpResolverOptions(), handler);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await resolver.ResolveAsync(Request("https://images.example.com/a.png"), cancellation.Token));
        Assert.IsEmpty(handler.Seen);
    }

    // ------------------------------------------------------------------ Options and lifetime

    [TestMethod]
    public void Constructor_InvalidOptions_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new HttpResourceResolver(null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HttpResourceResolver(new HttpResolverOptions { MaxRedirects = -1 }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HttpResourceResolver(new HttpResolverOptions { Timeout = TimeSpan.Zero }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HttpResourceResolver(new HttpResolverOptions { ConnectTimeout = TimeSpan.FromSeconds(-1) }));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HttpResourceResolver(new HttpResolverOptions { MaxResponseBytes = -1 }));
        Assert.ThrowsExactly<ArgumentException>(() => new HttpResourceResolver(new HttpResolverOptions { AllowedHosts = [" "] }));
        Assert.ThrowsExactly<ArgumentException>(() => new HttpResourceResolver(new HttpResolverOptions { UserAgent = "" }));
    }

    [TestMethod]
    public void Options_Defaults_AreTheStrictOnes()
    {
        var options = new HttpResolverOptions();

        Assert.IsFalse(options.AllowInsecureHttp);
        Assert.IsFalse(options.AllowLoopback);
        Assert.IsFalse(options.AllowPrivateNetworks);
        CollectionAssert.AreEquivalent(s_defaultPorts, options.AllowedPorts!.ToArray());
        Assert.IsEmpty(options.AllowedHosts);
        Assert.AreEqual(3, options.MaxRedirects);
        Assert.AreEqual(TimeSpan.FromSeconds(20), options.Timeout);
        Assert.AreEqual(32L * 1024 * 1024, options.MaxResponseBytes);
        Assert.IsFalse(options.AllowedMediaTypes.Any(static type => type.Contains("html", StringComparison.Ordinal) || type.Contains("script", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        var resolver = new HttpResourceResolver();

        resolver.Dispose();
        resolver.Dispose();
    }

    [TestMethod]
    public async Task ResolveAsync_InAChainWithDenyAll_PassesOtherSchemesOnAndDeniesAtTheEnd()
    {
        using var http = new HttpResourceResolver();
        IResourceResolver chain = ResourceResolvers.Chain(http, ResourceResolvers.DenyAll);

        ResourceResolution file = await chain.ResolveAsync(Request("file:///deck/a.png"), CancellationToken.None);
        ResourceResolution loopback = await chain.ResolveAsync(Request("https://127.0.0.1/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.Denied>(file); // UseDefault from the HTTP resolver, then DenyAll
        Assert.Contains("loopback", DeniedReason(loopback), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ The connect callback, through a socket on the loopback interface

    [TestMethod]
    public async Task ResolveAsync_LoopbackServerWithTheStrictDefaults_IsRefusedAndNeverConnectedTo()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/png", s_png));
        using var resolver = new HttpResourceResolver(new HttpResolverOptions { AllowInsecureHttp = true, AllowedPorts = null });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("loopback", DeniedReason(result), StringComparison.Ordinal);
        Assert.AreEqual(0, server.Connections);
    }

    [TestMethod]
    public async Task ResolveAsync_NameThatResolvesToLoopback_IsRefusedByTheConnectCallbackAndNeverConnectedTo()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/png", s_png));
        using HttpResourceResolver resolver = WithLookup(new HttpResolverOptions { AllowInsecureHttp = true, AllowedPorts = null }, _ => [IPAddress.Loopback]);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://rebinding.example.test:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("resolves to a loopback", DeniedReason(result), StringComparison.Ordinal);
        Assert.AreEqual(0, server.Connections);
    }

    [TestMethod]
    [DataRow("::1", "loopback")]
    [DataRow("169.254.169.254", "link-local")]
    [DataRow("10.1.2.3", "private")]
    [DataRow("100.64.1.1", "carrier-grade")]
    [DataRow("::ffff:127.0.0.1", "loopback")]
    [DataRow("224.0.0.251", "multicast")]
    [DataRow("0.0.0.0", "unspecified")]
    public async Task ResolveAsync_NameThatResolvesToAnAddressThatIsNotAllowed_IsRefused(string address, string kind)
    {
        using HttpResourceResolver resolver = WithLookup(new HttpResolverOptions { AllowInsecureHttp = true, AllowedPorts = null }, _ => [IPAddress.Parse(address)]);

        ResourceResolution result = await resolver.ResolveAsync(Request("http://internal.example.test:9/a.png"), CancellationToken.None);

        string reason = DeniedReason(result);
        Assert.Contains("resolves to", reason, StringComparison.Ordinal);
        Assert.Contains(kind, reason, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_NameWithOneAllowedAndOneRefusedAddress_IsRefusedWithoutConnecting()
    {
        // A name that mixes a public and an internal address is refused as a whole: no connection is made to the public one either.
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/png", s_png));
        IPAddress[] answer = [IPAddress.Parse("93.184.216.34"), IPAddress.Loopback];
        using HttpResourceResolver resolver = WithLookup(new HttpResolverOptions { AllowInsecureHttp = true, AllowedPorts = null }, _ => answer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://mixed.example.test:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("loopback", DeniedReason(result), StringComparison.Ordinal);
        Assert.AreEqual(0, server.Connections);
    }

    [TestMethod]
    public async Task ResolveAsync_NameThatDoesNotResolve_IsNotFound()
    {
        using HttpResourceResolver resolver = WithLookup(new HttpResolverOptions { AllowInsecureHttp = true, AllowedPorts = null }, _ => []);

        ResourceResolution result = await resolver.ResolveAsync(Request("http://missing.example.test/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    [TestMethod]
    public async Task ResolveAsync_AllowedLoopback_ConnectsToTheAddressThatWasCheckedAfterOneLookup()
    {
        string? requestHead = null;
        using var server = new LoopbackServer(head =>
        {
            requestHead = head;
            return LoopbackServer.Response(200, "image/png", s_png);
        });
        int lookups = 0;
        using HttpResourceResolver resolver = WithLookup(s_loopbackServer, host =>
        {
            Interlocked.Increment(ref lookups);
            Assert.AreEqual("files.example.test", host);
            return [IPAddress.Loopback];
        });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://files.example.test:{server.Port}/logo.png?x=1"), CancellationToken.None);

        CollectionAssert.AreEqual(s_png, Read(result, out string? mediaType));
        Assert.AreEqual("image/png", mediaType);
        Assert.AreEqual(1, lookups, "The name is resolved once; the connection goes to the address that was checked.");
        Assert.AreEqual(1, server.Connections);
        Assert.IsNotNull(requestHead);
        Assert.StartsWith("GET /logo.png?x=1 HTTP/1.1", requestHead, StringComparison.Ordinal);
        Assert.Contains($"Host: files.example.test:{server.Port}", requestHead, StringComparison.Ordinal);
        Assert.DoesNotContain("Authorization", requestHead, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Cookie", requestHead, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Referer", requestHead, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public async Task ResolveAsync_AllowedLoopbackLiteral_IsServedThroughASocket()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/png", s_png));
        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        CollectionAssert.AreEqual(s_png, Read(result, out _));
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectToALinkLocalLiteral_IsRefusedAndOnlyTheFirstServerIsContacted()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Redirect("http://169.254.169.254/latest/meta-data/"));
        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("link-local", DeniedReason(result), StringComparison.Ordinal);
        Assert.AreEqual(1, server.Connections);
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectToANameThatResolvesToLinkLocal_IsRefusedByTheConnectCallback()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Redirect("http://metadata.example.test/latest/meta-data/"));
        var lookedUp = new List<string>();
        using HttpResourceResolver resolver = WithLookup(s_loopbackServer, host =>
        {
            lock (lookedUp)
            {
                lookedUp.Add(host);
            }

            return host == "files.example.test" ? [IPAddress.Loopback] : [IPAddress.Parse("169.254.169.254")];
        });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://files.example.test:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("resolves to a link-local", DeniedReason(result), StringComparison.Ordinal);
        CollectionAssert.AreEqual(s_redirectLookups, lookedUp);
        Assert.AreEqual(1, server.Connections);
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectLoopThroughASocket_StopsAtTheLimit()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Redirect("/again"));
        using var resolver = new HttpResourceResolver(s_loopbackServer with { MaxRedirects = 2 });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("redirects", DeniedReason(result), StringComparison.Ordinal);
        Assert.HasCount(3, server.Requests);
    }

    [TestMethod]
    public async Task ResolveAsync_RedirectThroughASocket_FollowsARelativeLocation()
    {
        using var server = new LoopbackServer(head => head.StartsWith("GET /a.png ", StringComparison.Ordinal)
            ? LoopbackServer.Redirect("/b/c.png")
            : LoopbackServer.Response(200, "image/png", s_png));
        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        CollectionAssert.AreEqual(s_png, Read(result, out _));
        Assert.HasCount(2, server.Requests);
        Assert.StartsWith("GET /b/c.png ", server.Requests[1], StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_ServerThatNeverAnswers_TimesOutThroughASocket()
    {
        using var server = new LoopbackServer(_ => null);
        using var resolver = new HttpResourceResolver(s_loopbackServer with { Timeout = TimeSpan.FromMilliseconds(300) });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        ResourceResolution.NotFound notFound = Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
        Assert.Contains("timed out", notFound.Reason ?? string.Empty, StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_ServerThatClosesWithoutAnswer_IsNotFound()
    {
        using var server = new LoopbackServer(_ => []);
        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    [TestMethod]
    public async Task ResolveAsync_ConnectionRefused_IsNotFound()
    {
        int port;
        using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            port = ((IPEndPoint)probe.LocalEndpoint).Port;
        } // closed again: nothing listens on the port

        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{port}/a.png"), CancellationToken.None);

        Assert.IsInstanceOfType<ResourceResolution.NotFound>(result);
    }

    [TestMethod]
    public async Task ResolveAsync_OversizedBodyThroughASocket_IsDenied()
    {
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/png", new byte[10_000]));
        using var resolver = new HttpResourceResolver(s_loopbackServer with { MaxResponseBytes = 4096 });

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.png"), CancellationToken.None);

        Assert.Contains("larger", DeniedReason(result), StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task ResolveAsync_AnswerWithAUtf8Body_IsNotInterpretedAsText()
    {
        byte[] body = Encoding.UTF8.GetBytes("äöü");
        using var server = new LoopbackServer(_ => LoopbackServer.Response(200, "image/svg+xml; charset=utf-8", body));
        using var resolver = new HttpResourceResolver(s_loopbackServer);

        ResourceResolution result = await resolver.ResolveAsync(Request($"http://127.0.0.1:{server.Port}/a.svg"), CancellationToken.None);

        CollectionAssert.AreEqual(body, Read(result, out string? mediaType));
        Assert.AreEqual("image/svg+xml", mediaType);
    }

    // ------------------------------------------------------------------ Streams for the tests above

    private sealed class ThrowingStream : Stream
    {
        public bool WasRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            WasRead = true;
            throw new InvalidOperationException("The body must not be read.");
        }

        public override void Flush()
        {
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

    private sealed class StallingStream : Stream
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

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("Only the asynchronous read is used.");
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override void Flush()
        {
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
