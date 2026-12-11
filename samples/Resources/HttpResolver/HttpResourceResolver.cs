// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Primitives.Resources;

namespace HttpResolver;

/// <summary>Finds the addresses of a host name; the resolver asks it once for each connection it opens.</summary>
/// <param name="host">The host name or address literal from the request URI, without brackets.</param>
/// <param name="cancellationToken">A token that is canceled on timeout or by the caller.</param>
/// <returns>The addresses; an empty array means the name does not exist.</returns>
internal delegate ValueTask<IPAddress[]> HostLookup(string host, CancellationToken cancellationToken);

/// <summary>
/// An <see cref="IResourceResolver"/> that fetches <c>https</c> (and, when allowed, <c>http</c>) resources with <see cref="HttpClient"/> and
/// protects the server that runs it against server-side request forgery (SSRF): an attacker who controls a link in a deck must not be
/// able to make your server read its own machine, its network or a cloud metadata service (FR-DIA-266).
/// </summary>
/// <remarks>
/// <para>
/// <b>The defenses, in the order a request meets them.</b>
/// </para>
/// <list type="number">
/// <item>The scheme must be <c>https</c> (<see cref="HttpResolverOptions.AllowInsecureHttp"/>), the URI must carry no user name or password, the port must
/// be allowed, and the host must be on the allow-list when there is one. Other schemes get <see cref="ResourceResolution.UseDefault"/>.</item>
/// <item>A host written as an IP address (including <c>::ffff:10.0.0.1</c>, <c>0x7f.1</c> and <c>2130706433</c>, which <see cref="Uri"/> and
/// <see cref="IPAddress"/> normalize) is classified before anything is sent (<see cref="AddressClassifier"/>).</item>
/// <item><b>The connect callback.</b> The connection is made by <see cref="SocketsHttpHandler.ConnectCallback"/>, which resolves the name once, classifies
/// every address that came back, refuses the connection when any is not allowed, and connects to one of the addresses that it checked. The
/// operating system never resolves the name a second time, so a DNS server that answers <c>93.184.216.34</c> to the check and <c>127.0.0.1</c> to the
/// connection ("DNS rebinding") has nothing to rebind. The callback runs for every new connection, so redirects are checked too.</item>
/// <item>Redirects are followed by the resolver itself, at most <see cref="HttpResolverOptions.MaxRedirects"/> times, and each hop starts at step 1
/// with a request that carries nothing from the previous one.</item>
/// <item>The whole request, with its redirects and body, is bounded by <see cref="HttpResolverOptions.Timeout"/>, and the body by
/// <see cref="HttpResolverOptions.MaxResponseBytes"/> and the request's own byte limit; <c>Content-Type</c> must be on the allow-list.</item>
/// </list>
/// <para>
/// <b>No credentials.</b> The handler has no credentials, no cookie container, no proxy and no automatic redirect or decompression; the
/// resolver sends <c>Accept</c> and <c>User-Agent</c> only, and server certificates are validated by the platform with no override.
/// A proxy is off on purpose: with one, the connect callback would connect to the proxy and the address check would say nothing about the
/// target. If your network requires a proxy, put the allow-list in the proxy.
/// </para>
/// <para>
/// <b>Results.</b> A refusal is <see cref="ResourceResolution.Denied"/> with a short reason that holds no address, header or body; a failed or
/// timed-out request is <see cref="ResourceResolution.NotFound"/> with a generic reason, never the text of an exception (FR-DIA-267).
/// The caller's cancellation propagates.
/// </para>
/// <para>
/// <b>Thread safety.</b> Instances are thread-safe and meant to be shared: they own one connection pool. Dispose the resolver after the last operation.
/// </para>
/// </remarks>
public sealed class HttpResourceResolver : IResourceResolver, IDisposable
{
    private static readonly ResourceResolution s_useDefault = new ResourceResolution.UseDefault();

    private readonly HttpResolverOptions _options;
    private readonly HostLookup _lookup;
    private readonly HttpClient _client;

    /// <summary>Creates a resolver with the strict default options.</summary>
    public HttpResourceResolver()
        : this(new HttpResolverOptions())
    {
    }

    /// <summary>Creates a resolver.</summary>
    /// <param name="options">The policy.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid (see <see cref="HttpResolverOptions.Validate"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit of the options is out of range.</exception>
    public HttpResourceResolver(HttpResolverOptions options)
        : this(options, SystemLookupAsync, handler: null)
    {
    }

    /// <summary>Creates a resolver with another name lookup, and optionally another handler that replaces the real connection (tests).</summary>
    internal HttpResourceResolver(HttpResolverOptions options, HostLookup lookup, HttpMessageHandler? handler)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(lookup);
        options.Validate();

        _options = options;
        _lookup = lookup;
        _client = new HttpClient(handler ?? CreateHandler(options, ConnectAsync), disposeHandler: true)
        {
            // The resolver bounds the request itself (HttpResolverOptions.Timeout), including the body.
            Timeout = System.Threading.Timeout.InfiniteTimeSpan,
        };
    }

    /// <inheritdoc />
    public async ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (request.ResolvedUri is not { IsAbsoluteUri: true } start || !IsWebScheme(start))
        {
            return s_useDefault; // not a web address: another resolver of a chain may serve it
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(_options.Timeout);
        try
        {
            return await FetchAsync(request, start, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new ResourceResolution.NotFound("the request timed out");
        }
    }

    /// <summary>Releases the connection pool.</summary>
    public void Dispose()
    {
        _client.Dispose();
    }

    private static bool IsWebScheme(Uri uri)
    {
        return uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp;
    }

    private static SocketsHttpHandler CreateHandler(HttpResolverOptions options, Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> connect)
    {
        return new SocketsHttpHandler
        {
            ConnectCallback = connect,
            ConnectTimeout = options.ConnectTimeout,
            AllowAutoRedirect = false, // the resolver follows redirects and checks each hop
            UseProxy = false, // a proxy would receive the connection and make the address check meaningless
            UseCookies = false,
            Credentials = null,
            PreAuthenticate = false,
            AutomaticDecompression = DecompressionMethods.None, // no decompression bomb: the bytes read are the bytes counted
            MaxResponseHeadersLength = 16, // KB
            MaxConnectionsPerServer = 8,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), // a pooled connection is not trusted forever: the name is resolved and checked again
        };
    }

    private static async ValueTask<IPAddress[]> SystemLookupAsync(string host, CancellationToken cancellationToken)
    {
        return await Dns.GetHostAddressesAsync(host, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        string host = TrimBrackets(context.DnsEndPoint.Host);
        IPAddress[] addresses = IPAddress.TryParse(host, out IPAddress? literal)
            ? [literal]
            : await _lookup(host, cancellationToken).ConfigureAwait(false);

        if (addresses.Length == 0)
        {
            throw new HttpRequestException("The host name does not resolve.");
        }

        // Every answer must be allowed, not only the one that is used: a name that mixes a public and an internal address is an attack or a
        // misconfiguration, and either way it is not served.
        foreach (IPAddress address in addresses)
        {
            AddressClass addressClass = AddressClassifier.Classify(address);
            if (!_options.Allows(addressClass))
            {
                throw new BlockedAddressException(Refusal(addressClass, literal: literal is not null));
            }
        }

        // Connect to an address that was checked, never to the name.
        Exception? failure = null;
        foreach (IPAddress address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException exception)
            {
                socket.Dispose();
                failure = exception;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw new HttpRequestException("No address of the host accepted the connection.", failure);
    }

    private async ValueTask<ResourceResolution> FetchAsync(ResourceRequest request, Uri start, CancellationToken cancellationToken)
    {
        long limit = Math.Min(_options.MaxResponseBytes, request.MaxBytes);
        Uri current = start;

        for (int redirects = 0; ; redirects++)
        {
            if (CheckTarget(current) is { } refusal)
            {
                return new ResourceResolution.Denied(refusal);
            }

            using var message = new HttpRequestMessage(HttpMethod.Get, current);
            message.Headers.TryAddWithoutValidation("Accept", string.Join(", ", AcceptedTypes(request)));
            message.Headers.TryAddWithoutValidation("User-Agent", _options.UserAgent);

            HttpResponseMessage response;
            try
            {
                response = await _client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception)
            {
                return FindBlocked(exception) is { } blocked
                    ? new ResourceResolution.Denied(blocked.Message)
                    : new ResourceResolution.NotFound("the request failed");
            }

            using (response)
            {
                int status = (int)response.StatusCode;
                if (status is 301 or 302 or 303 or 307 or 308)
                {
                    if (response.Headers.Location is not { } location)
                    {
                        return new ResourceResolution.NotFound("the redirect has no location");
                    }

                    if (redirects >= _options.MaxRedirects)
                    {
                        return new ResourceResolution.Denied("too many redirects");
                    }

                    if (!Uri.TryCreate(current, location, out Uri? next))
                    {
                        return new ResourceResolution.NotFound("the redirect location is not a URI");
                    }

                    current = next; // the loop checks the new target like the first one
                    continue;
                }

                return await ReadAsync(response, request.AcceptedMediaTypes, limit, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async ValueTask<ResourceResolution> ReadAsync(HttpResponseMessage response, IReadOnlyList<string> requested, long limit, CancellationToken cancellationToken)
    {
        int status = (int)response.StatusCode;
        if (status is 401 or 403 or 407)
        {
            return new ResourceResolution.Denied("the server refused access; the resolver sends no credentials");
        }

        if (status != 200)
        {
            return new ResourceResolution.NotFound("the server did not return the resource");
        }

        string? mediaType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (mediaType is null || !IsAllowedMediaType(mediaType, requested))
        {
            return new ResourceResolution.Denied("the content type is not allowed");
        }

        long? declared = response.Content.Headers.ContentLength;
        if (declared > limit)
        {
            return new ResourceResolution.Denied("the response is larger than the limit");
        }

        try
        {
            await using Stream body = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream((int)Math.Min(declared ?? 0, 1 << 20));
            byte[] chunk = new byte[16 * 1024];
            long total = 0;
            int read;
            while ((read = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > limit)
                {
                    return new ResourceResolution.Denied("the response is larger than the limit"); // chunked or lying Content-Length
                }

                buffer.Write(chunk, 0, read);
            }

            return new ResourceResolution.Provided(ResourceContent.FromBytes(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), mediaType));
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException)
        {
            return new ResourceResolution.NotFound("the response could not be read");
        }
    }

    /// <summary>Checks what can be decided from the URI alone; returns the reason for a refusal, or <see langword="null"/>.</summary>
    private string? CheckTarget(Uri uri)
    {
        if (!IsWebScheme(uri))
        {
            return "only http and https are served"; // a redirect to another scheme, such as file: or ftp:
        }

        if (uri.Scheme == Uri.UriSchemeHttp && !_options.AllowInsecureHttp)
        {
            return "only https is allowed";
        }

        if (uri.UserInfo.Length > 0)
        {
            return "a user name or password in the URI is not allowed";
        }

        if (_options.AllowedPorts is { } ports && !ports.Contains(uri.Port))
        {
            return "the port is not allowed";
        }

        string host = TrimBrackets(uri.IdnHost);
        if (host.Length == 0)
        {
            return "the URI has no host";
        }

        bool isAddress = IPAddress.TryParse(host, out IPAddress? address);
        if (_options.AllowedHosts.Count > 0 && (isAddress || !IsAllowedHost(host)))
        {
            return "the host is not on the allow-list";
        }

        if (isAddress)
        {
            AddressClass addressClass = AddressClassifier.Classify(address!);
            if (!_options.Allows(addressClass))
            {
                return Refusal(addressClass, literal: true);
            }
        }
        else if (host.Contains(':', StringComparison.Ordinal))
        {
            return "the host is not a valid address";
        }

        return null;
    }

    private bool IsAllowedHost(string host)
    {
        foreach (string entry in _options.AllowedHosts)
        {
            if (entry.StartsWith("*.", StringComparison.Ordinal)
                ? host.EndsWith(entry.AsSpan(1), StringComparison.OrdinalIgnoreCase)
                : string.Equals(host, entry, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private IEnumerable<string> AcceptedTypes(ResourceRequest request)
    {
        IEnumerable<string> types = request.AcceptedMediaTypes.Count > 0 ? request.AcceptedMediaTypes : _options.AllowedMediaTypes;
        return types.Where(static type => type.Length > 0);
    }

    private bool IsAllowedMediaType(string mediaType, IReadOnlyList<string> requested)
    {
        return _options.AllowedMediaTypes.Any(pattern => MatchesMediaType(pattern, mediaType))
            && (requested.Count == 0 || requested.Any(pattern => MatchesMediaType(pattern, mediaType)));
    }

    private static bool MatchesMediaType(string pattern, string mediaType)
    {
        int parameters = pattern.IndexOf(';', StringComparison.Ordinal);
        ReadOnlySpan<char> name = (parameters < 0 ? pattern.AsSpan() : pattern.AsSpan(0, parameters)).Trim();
        if (name.EndsWith("/*", StringComparison.Ordinal))
        {
            return mediaType.AsSpan().StartsWith(name[..^1], StringComparison.OrdinalIgnoreCase);
        }

        return name.Equals(mediaType, StringComparison.OrdinalIgnoreCase);
    }

    private static string TrimBrackets(string host)
    {
        return host.Length > 1 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;
    }

    private static BlockedAddressException? FindBlocked(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is BlockedAddressException blocked)
            {
                return blocked;
            }
        }

        return null;
    }

    private static string Refusal(AddressClass addressClass, bool literal)
    {
        string kind = addressClass switch
        {
            AddressClass.Unspecified => "an unspecified address",
            AddressClass.Loopback => "a loopback address",
            AddressClass.LinkLocal => "a link-local address",
            AddressClass.Private => "a private network address",
            AddressClass.SharedAddressSpace => "a carrier-grade NAT address",
            AddressClass.Multicast => "a multicast address",
            AddressClass.Broadcast => "a broadcast address",
            AddressClass.Documentation => "a documentation address",
            AddressClass.Benchmarking => "a benchmarking address",
            _ => "a reserved address",
        };

        return string.Create(CultureInfo.InvariantCulture, $"the host {(literal ? "is" : "resolves to")} {kind}");
    }

    /// <summary>Thrown by the connect callback for an address that the policy refuses; the resolver turns it into <see cref="ResourceResolution.Denied"/>.</summary>
    private sealed class BlockedAddressException(string reason) : Exception(reason);
}
