// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The policy for external resources of one operation (spec 05 section 3.5, FR-DIA-230 to FR-DIA-242): which resolver answers,
/// the base for relative targets, which URI schemes are allowed, and how long, how often and how far the library follows a
/// request. The options that start an operation (<c>LoadOptions</c>, the render and export options) compose it.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. The defaults are the safe ones: the resolver is
/// <see cref="ResourceResolvers.DenyAll"/>, so nothing external is ever fetched until the caller supplies a resolver.
/// </para>
/// <para>
/// <see cref="AllowedSchemes"/> only narrows what the resolver is asked: the schemes <c>javascript</c>, <c>vbscript</c>,
/// <c>mhtml</c>, <c>jar</c> and <c>smb</c> are always denied (FR-DIA-260), and a scheme in the set is still denied unless the
/// resolver serves it. The number of requests and the size of one resource are limited by <c>ResourceLimits</c>
/// (<c>MaxExternalResources</c>, <c>MaxExternalResourceBytes</c>).
/// </para>
/// </remarks>
public sealed record ResourceResolutionOptions
{
    private const int MaxTimeoutMilliseconds = int.MaxValue;

    private static readonly FrozenSet<string> s_defaultSchemes =
        FrozenSet.ToFrozenSet(["file", "data", "http", "https"], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the resolver that answers requests. The default is <see cref="ResourceResolvers.DenyAll"/>, which denies every request.
    /// It must be thread-safe (<see cref="IResourceResolver"/>) and must not be <see langword="null"/>.
    /// </summary>
    public IResourceResolver Resolver { get; init; } = DenyAllResourceResolver.Instance;

    /// <summary>
    /// Gets the base URI against which relative targets are resolved (RFC 3986 section 5), or <see langword="null"/> (the default)
    /// to use the directory of the source file when the presentation is loaded from a path, and no base otherwise. It must be absolute.
    /// </summary>
    public Uri? BaseUri { get; init; }

    /// <summary>
    /// Gets the URI schemes that are passed to the resolver; a request with another scheme is denied before any resolver runs
    /// (FR-DIA-260). The default is <c>file</c>, <c>data</c>, <c>http</c> and <c>https</c>, matched without regard to case, and a
    /// request in one of them is still denied unless the resolver serves it. A set that the caller supplies is matched, without regard
    /// to case, by the library; each member must be a valid scheme name (RFC 3986 section 3.1).
    /// </summary>
    public IReadOnlySet<string> AllowedSchemes { get; init; } = s_defaultSchemes;

    /// <summary>
    /// Gets a value that tells whether <c>data:</c> URIs are decoded by the library without calling a resolver (FR-DIA-236). The
    /// default is <see langword="true"/>. When it is <see langword="false"/>, a <c>data:</c> URI is passed to the resolver like any other.
    /// </summary>
    public bool DecodeDataUris { get; init; } = true;

    /// <summary>
    /// Gets the longest time one request may take, including its redirects' resolver calls (FR-DIA-238). The default is 30 seconds.
    /// It must be greater than zero and at most <see cref="int.MaxValue"/> milliseconds; a request that takes longer is reported
    /// as PS0533 and treated as not found.
    /// </summary>
    public TimeSpan PerResourceTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Gets a value that tells whether results are cached per presentation by resolved URI and kind, so that a resource that
    /// is used several times is requested once (FR-DIA-239). The default is <see langword="true"/>.
    /// </summary>
    public bool CacheResults { get; init; } = true;

    /// <summary>
    /// Gets the most redirects that one request follows (FR-DIA-233); the next one is reported as PS0537. The default is 5; zero
    /// follows none. It must not be negative.
    /// </summary>
    public int MaxRedirects { get; init; } = 5;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// A member has an invalid value: <see cref="Resolver"/> or <see cref="AllowedSchemes"/> is <see langword="null"/>, a scheme is
    /// not a valid scheme name, <see cref="BaseUri"/> is not absolute, <see cref="PerResourceTimeout"/> is not in the allowed range,
    /// or <see cref="MaxRedirects"/> is negative; <see cref="ArgumentException.ParamName"/> is the name of the property.
    /// </exception>
    public void Validate()
    {
        if (Resolver is null)
        {
            throw new ArgumentException("The value must not be null; use ResourceResolvers.DenyAll to deny every request.", nameof(Resolver));
        }

        if (BaseUri is { IsAbsoluteUri: false })
        {
            throw new ArgumentException("The value must be an absolute URI.", nameof(BaseUri));
        }

        if (AllowedSchemes is null)
        {
            throw new ArgumentException("The value must not be null; use an empty set to allow no scheme.", nameof(AllowedSchemes));
        }

        foreach (string scheme in AllowedSchemes)
        {
            if (!IsSchemeName(scheme))
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"The value contains \"{scheme}\", which is not a valid URI scheme name."),
                    nameof(AllowedSchemes));
            }
        }

        if (PerResourceTimeout <= TimeSpan.Zero || PerResourceTimeout.TotalMilliseconds > MaxTimeoutMilliseconds)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must be greater than zero and at most {MaxTimeoutMilliseconds} milliseconds, but is {PerResourceTimeout.TotalMilliseconds} milliseconds."),
                nameof(PerResourceTimeout));
        }

        if (MaxRedirects < 0)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must not be negative, but is {MaxRedirects}."),
                nameof(MaxRedirects));
        }
    }

    private static bool IsSchemeName(string? scheme)
    {
        // scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." ) (RFC 3986 section 3.1), ASCII only.
        if (string.IsNullOrEmpty(scheme) || !char.IsAsciiLetter(scheme[0]))
        {
            return false;
        }

        foreach (char c in scheme.AsSpan(1))
        {
            if (!char.IsAsciiLetterOrDigit(c) && c != '+' && c != '-' && c != '.')
            {
                return false;
            }
        }

        return true;
    }
}
