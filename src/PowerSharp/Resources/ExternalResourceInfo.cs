// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Resources;

namespace PowerSharp;

/// <summary>
/// One external target that a presentation refers to: what kind of content it is, which element owns the reference, where the
/// reference points and which relationship carries it (spec 05 section 4.12, FR-DIA-244). <see cref="Presentation.GetExternalResources"/>
/// lists them; nothing is fetched to produce the list.
/// </summary>
/// <remarks>
/// The record is immutable and safe to share between threads. It holds the same facts as the matching members of
/// <see cref="ResourceRequest"/> (<see cref="ResourceRequest.Kind"/>, <see cref="ResourceRequest.OwnerRef"/>,
/// <see cref="ResourceRequest.Target"/> and <see cref="ResourceRequest.RelationshipId"/>), so that a caller that decides to
/// resolve an item can build the request from it. Hyperlinks are not external resources: PowerSharp never fetches them
/// (spec 05 section 1), and <see cref="Presentation.Hyperlinks"/> lists them.
/// </remarks>
/// <param name="Kind">The kind of content the target is expected to be.</param>
/// <param name="OwnerRef">
/// The canonical element reference of the model element that owns the reference, such as a picture or a media shape (spec 38
/// section 4.1), or <see langword="null"/> when the owner has no address yet.
/// </param>
/// <param name="Target">The target exactly as the document writes it, a URI reference or a path; never <see langword="null"/>.</param>
/// <param name="RelationshipId">The ID of the relationship that holds the target, or <see langword="null"/> when the format has none.</param>
public sealed record ExternalResourceInfo(ResourceKind Kind, string? OwnerRef, string Target, string? RelationshipId)
{
    // The constructor and a with-expression both go through the checks: the positional values reach the backing fields through the
    // initializers, a changed value through the init accessors.
    private readonly ResourceKind _kind = CheckKind(Kind, nameof(Kind));

    private readonly string _target = CheckTarget(Target, nameof(Target));

    /// <summary>Gets the kind of content the target is expected to be.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="ResourceKind"/>.</exception>
    public ResourceKind Kind
    {
        get => _kind;
        init => _kind = CheckKind(value, nameof(Kind));
    }

    /// <summary>Gets the target as the document writes it; never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Target
    {
        get => _target;
        init => _target = CheckTarget(value, nameof(Target));
    }

    private static ResourceKind CheckKind(ResourceKind value, string paramName)
    {
        return Enum.IsDefined(value) ? value : throw new ArgumentOutOfRangeException(paramName, value, "The value is not a member of ResourceKind.");
    }

    private static string CheckTarget(string value, string paramName)
    {
        return value ?? throw new ArgumentNullException(paramName);
    }
}
