// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace HttpResolver;

/// <summary>
/// The policy of an <see cref="HttpResourceResolver"/>. The defaults are the strict ones: https only, public addresses only, the standard
/// ports, a few redirects, a time and a size limit, and a list of media types that excludes everything a picture or a media link does not need.
/// Every relaxation is an explicit property, so a code review sees it.
/// </summary>
public sealed record HttpResolverOptions
{
    private static readonly FrozenSet<int> s_defaultPorts = FrozenSet.ToFrozenSet([80, 443]);

    private static readonly string[] s_defaultMediaTypes =
    [
        "image/png",
        "image/jpeg",
        "image/gif",
        "image/bmp",
        "image/tiff",
        "image/webp",
        "image/avif",
        "image/svg+xml",
        "image/emf",
        "image/x-emf",
        "image/wmf",
        "image/x-wmf",
        "audio/mpeg",
        "audio/mp4",
        "audio/wav",
        "audio/x-wav",
        "audio/ogg",
        "video/mp4",
        "video/mpeg",
        "video/webm",
    ];

    /// <summary>
    /// Gets a value that tells whether <c>http</c> is served. The default is <see langword="false"/>: only <c>https</c> is, and a redirect from
    /// <c>https</c> to <c>http</c> is refused, so a network observer cannot read or change a fetched resource.
    /// </summary>
    public bool AllowInsecureHttp { get; init; }

    /// <summary>
    /// Gets a value that tells whether loopback addresses are allowed (<see cref="AddressClass.Loopback"/>). The default is
    /// <see langword="false"/>. Set it for a test against a local server and nowhere else.
    /// </summary>
    public bool AllowLoopback { get; init; }

    /// <summary>
    /// Gets a value that tells whether private networks and the carrier-grade NAT range are allowed (<see cref="AddressClass.Private"/>,
    /// <see cref="AddressClass.SharedAddressSpace"/>). The default is <see langword="false"/>. Set it only when the resources really live
    /// on your intranet, and combine it with <see cref="AllowedHosts"/>. Link-local (cloud metadata), multicast and every other special
    /// range are never allowed.
    /// </summary>
    public bool AllowPrivateNetworks { get; init; }

    /// <summary>
    /// Gets the ports that may be requested, or <see langword="null"/> for any. The default is 80 and 443; a request for another port is
    /// refused, which keeps the resolver from probing the services of a host.
    /// </summary>
    public IReadOnlySet<int>? AllowedPorts { get; init; } = s_defaultPorts;

    /// <summary>
    /// Gets the host names that may be requested, or an empty list (the default) for any host that passes the address checks. An entry is
    /// a host name, matched without regard to case, or <c>*.example.com</c>, which matches every host below <c>example.com</c> but not
    /// <c>example.com</c> itself. A literal IP address never matches a name.
    /// </summary>
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];

    /// <summary>Gets the most redirects that one request follows; every hop is checked like the first request. The default is 3. It must not be negative.</summary>
    public int MaxRedirects { get; init; } = 3;

    /// <summary>
    /// Gets the longest time one request may take, from the first connection to the last byte of the body, with all its redirects. The default
    /// is 20 seconds. It must be greater than zero.
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>Gets the longest time that opening one connection (DNS lookup and TCP connect) may take. The default is 10 seconds. It must be greater than zero.</summary>
    public TimeSpan ConnectTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets the most bytes of a response body that the resolver reads. The smaller of this and <see cref="PowerSharp.Primitives.Resources.ResourceRequest.MaxBytes"/>
    /// applies. A longer body is refused, not truncated. The default is 32 MiB. It must not be negative.
    /// </summary>
    public long MaxResponseBytes { get; init; } = 32L * 1024 * 1024;

    /// <summary>
    /// Gets the media types that a response may declare in its <c>Content-Type</c> header, without parameters and without regard to case. A
    /// response with another type, or with none, is refused. The default is the common picture, audio and video types. The media types of
    /// the request (<see cref="PowerSharp.Primitives.Resources.ResourceRequest.AcceptedMediaTypes"/>) narrow the list further.
    /// </summary>
    public IReadOnlyList<string> AllowedMediaTypes { get; init; } = s_defaultMediaTypes;

    /// <summary>Gets the <c>User-Agent</c> header value. It is the only identifying header that the resolver sends. The default names the sample.</summary>
    public string UserAgent { get; init; } = "PowerSharp-HttpResolver-Sample/1.0";

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">A list or the user agent is <see langword="null"/> or has an empty entry.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    public void Validate()
    {
        if (MaxRedirects < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxRedirects), MaxRedirects, "The value must not be negative.");
        }

        if (Timeout <= TimeSpan.Zero || Timeout.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(Timeout), Timeout, "The value must be greater than zero and at most int.MaxValue milliseconds.");
        }

        if (ConnectTimeout <= TimeSpan.Zero || ConnectTimeout.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(ConnectTimeout), ConnectTimeout, "The value must be greater than zero and at most int.MaxValue milliseconds.");
        }

        if (MaxResponseBytes < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxResponseBytes), MaxResponseBytes, "The value must not be negative.");
        }

        ArgumentNullException.ThrowIfNull(AllowedHosts);
        ArgumentNullException.ThrowIfNull(AllowedMediaTypes);
        ArgumentException.ThrowIfNullOrWhiteSpace(UserAgent);
        foreach (string host in AllowedHosts)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(host, nameof(AllowedHosts));
        }

        foreach (string mediaType in AllowedMediaTypes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(mediaType, nameof(AllowedMediaTypes));
        }
    }

    /// <summary>Gets whether this policy lets the resolver connect to an address of the given class.</summary>
    /// <param name="addressClass">The class from <see cref="AddressClassifier.Classify"/>.</param>
    /// <returns>
    /// <see langword="true"/> for <see cref="AddressClass.Public"/>, for loopback when <see cref="AllowLoopback"/> is set and for private networks when
    /// <see cref="AllowPrivateNetworks"/> is set; <see langword="false"/> for every other class.
    /// </returns>
    public bool Allows(AddressClass addressClass)
    {
        return addressClass switch
        {
            AddressClass.Public => true,
            AddressClass.Loopback => AllowLoopback,
            AddressClass.Private or AddressClass.SharedAddressSpace => AllowPrivateNetworks,
            _ => false,
        };
    }
}
