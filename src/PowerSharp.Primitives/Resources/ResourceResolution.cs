// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The answer of an <see cref="IResourceResolver"/> to a <see cref="ResourceRequest"/> (spec 05 section 3.5, FR-DIA-233). It is
/// one of <see cref="Provided"/>, <see cref="Redirect"/>, <see cref="Denied"/>, <see cref="NotFound"/>, <see cref="Skip"/> and
/// <see cref="UseDefault"/>; the set is closed, so callers can switch over it exhaustively. Resolutions are immutable values: two
/// of the same case with equal members are equal.
/// </summary>
/// <remarks>
/// How the library treats each case: <see cref="Provided"/> uses the content; <see cref="Redirect"/> resolves the new target
/// again, at most <c>MaxRedirects</c> times (PS0537); <see cref="Denied"/> is reported as PS0530 and <see cref="NotFound"/> as
/// PS0531; <see cref="Skip"/> is silent; <see cref="UseDefault"/> passes the request to the next resolver of a chain, and the
/// end of a chain denies.
/// </remarks>
[ModelHierarchy]
public abstract record ResourceResolution
{
    // The derived types are the six nested in this record, so a switch over a resolution is exhaustive. The constructor is closed
    // to other assemblies; the copy constructor of a record that is not sealed cannot be.
    private protected ResourceResolution()
    {
    }

    /// <summary>The resolver has the content; the library reads it through <see cref="ResourceContent.OpenAsync"/>.</summary>
    /// <param name="Content">The content; never <see langword="null"/>.</param>
    public sealed record Provided(ResourceContent Content) : ResourceResolution
    {
        /// <summary>Gets the content; never <see langword="null"/>.</summary>
        /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
        public ResourceContent Content { get; init; } = Content ?? throw new ArgumentNullException(nameof(Content));
    }

    /// <summary>The content lives at another location; the library asks again for <paramref name="Target"/>.</summary>
    /// <param name="Target">The new target, a URI reference; a relative one is resolved against the URI that was asked for. Never <see langword="null"/>.</param>
    public sealed record Redirect(Uri Target) : ResourceResolution
    {
        /// <summary>Gets the new target; never <see langword="null"/>.</summary>
        /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
        public Uri Target { get; init; } = Target ?? throw new ArgumentNullException(nameof(Target));
    }

    /// <summary>The resolver refuses to serve the request; the library reports PS0530.</summary>
    /// <param name="Reason">A short reason for the report; never <see langword="null"/>. It must not contain content of the resource.</param>
    public sealed record Denied(string Reason) : ResourceResolution
    {
        /// <summary>Gets the reason; never <see langword="null"/>.</summary>
        /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
        public string Reason { get; init; } = Reason ?? throw new ArgumentNullException(nameof(Reason));
    }

    /// <summary>The resolver is responsible for the target, but there is no content at it; the library reports PS0531.</summary>
    /// <param name="Reason">A short reason for the report, or <see langword="null"/> for none.</param>
    public sealed record NotFound(string? Reason = null) : ResourceResolution;

    /// <summary>The resource is intentionally absent: the library treats it as missing without reporting a diagnostic.</summary>
    public sealed record Skip : ResourceResolution;

    /// <summary>The resolver does not handle the request; the library asks the next resolver of the chain.</summary>
    public sealed record UseDefault : ResourceResolution;
}
