// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// One request to an <see cref="IResourceResolver"/> (spec 05 section 3.5, FR-DIA-232): what external content is wanted, for
/// which purpose, where the reference came from and how much the library is willing to accept. The resolution service builds it;
/// a caller builds one only to test a resolver.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable and safe to share between threads. Equality compares the members one by one; the accepted media
/// types are compared as the list instance, not by their items.
/// </para>
/// <para>
/// The request carries the target as it is written in the document (<see cref="Target"/>), and the absolute URI that the service
/// derived from it (<see cref="ResolvedUri"/>). A resolver that answers only absolute URIs uses the latter; it is
/// <see langword="null"/> when the target is relative and no base URI is known, and only a resolver that accepts relative targets
/// can then answer.
/// </para>
/// </remarks>
/// <param name="Kind">The kind of content that is expected.</param>
/// <param name="Purpose">Why the content is needed: rendering, export, embedding, import, an operation or a lint check.</param>
/// <param name="Target">The reference exactly as the document or the caller wrote it; never <see langword="null"/>.</param>
/// <param name="ResolvedUri">The absolute URI of the target after resolution against <paramref name="BaseUri"/>, or <see langword="null"/>.</param>
/// <param name="BaseUri">The base URI against which a relative target was resolved, or <see langword="null"/> when there is none.</param>
/// <param name="SourcePartName">The name of the package part that holds the reference, or <see langword="null"/> when there is none.</param>
/// <param name="RelationshipId">The relationship ID of the reference in that part, or <see langword="null"/>.</param>
/// <param name="OwnerRef">The reference of the model element that owns the resource (a picture, a media shape), or <see langword="null"/>.</param>
/// <param name="AcceptedMediaTypes">
/// The media types the library can use for this request; an empty list accepts any. A resolver may use it to choose a
/// representation. Never <see langword="null"/>.
/// </param>
/// <param name="MaxBytes">
/// The most bytes of content the library will read for this request. It is not negative. Larger content is discarded and reported
/// (FR-DIA-237).
/// </param>
public sealed record ResourceRequest(
    ResourceKind Kind,
    ResourcePurpose Purpose,
    string Target,
    Uri? ResolvedUri,
    Uri? BaseUri,
    string? SourcePartName,
    string? RelationshipId,
    string? OwnerRef,
    IReadOnlyList<string> AcceptedMediaTypes,
    long MaxBytes)
{
    /// <summary>Gets the reference exactly as it is written; never <see langword="null"/>, and it may be a relative reference.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string Target { get; init; } = Target ?? throw new ArgumentNullException(nameof(Target));

    /// <summary>Gets the media types the library can use; empty accepts any. Never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public IReadOnlyList<string> AcceptedMediaTypes { get; init; } = AcceptedMediaTypes ?? throw new ArgumentNullException(nameof(AcceptedMediaTypes));

    /// <summary>Gets the most bytes of content the library will read; it is not negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public long MaxBytes { get; init; } = MaxBytes >= 0 ? MaxBytes : throw new ArgumentOutOfRangeException(nameof(MaxBytes), MaxBytes, "The value must not be negative.");
}

/// <summary>The kind of content that a <see cref="ResourceRequest"/> asks for (spec 05 section 3.5).</summary>
public enum ResourceKind
{
    /// <summary>A raster or vector picture.</summary>
    Image,

    /// <summary>An audio file.</summary>
    Audio,

    /// <summary>A video file.</summary>
    Video,

    /// <summary>A linked or embedded OLE object.</summary>
    OleObject,

    /// <summary>A workbook, such as the source of a chart.</summary>
    Workbook,

    /// <summary>An SVG picture, which may itself refer to further resources.</summary>
    SvgImage,

    /// <summary>A style sheet.</summary>
    Stylesheet,

    /// <summary>Any other document, such as an HTML or Markdown file that an import refers to.</summary>
    Document,

    /// <summary>Content of no other kind.</summary>
    Other,
}

/// <summary>Why a <see cref="ResourceRequest"/> asks for content (spec 05 section 3.5).</summary>
public enum ResourcePurpose
{
    /// <summary>The content is needed to render the presentation.</summary>
    Render,

    /// <summary>The content is needed to export the presentation.</summary>
    Export,

    /// <summary>The content is to be embedded in the presentation.</summary>
    Embed,

    /// <summary>The content is needed to import another document into a presentation.</summary>
    Import,

    /// <summary>The content is needed by an operation that the caller applies.</summary>
    Operation,

    /// <summary>The content is fetched by a lint check that verifies links.</summary>
    Lint,
}
