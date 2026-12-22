// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// One part as a save plans it, before <see cref="PartPlan"/> decides what is copied: its name, its relationships and where its content comes from (spec 21 section 3.3 step 1).
/// </summary>
/// <remarks>
/// A draft without content of its own stands for the part it was read from: <see cref="PptxPresentationSaver"/> copies those bytes, also when the relationships or the content type of the
/// part change. A draft with <see cref="Write"/> or <see cref="Blob"/> is new or written from the model.
/// </remarks>
internal sealed class PartDraft
{
    /// <summary>Initializes a draft.</summary>
    /// <param name="name">The name of the part in the package that is written.</param>
    /// <param name="kind">The kind of the part.</param>
    /// <param name="contentType">The content type.</param>
    /// <param name="relationships">The relationships.</param>
    public PartDraft(PartName name, PartKind kind, string contentType, ImmutableArray<Relationship> relationships)
    {
        Name = name;
        Kind = kind;
        ContentType = contentType;
        Relationships = relationships;
    }

    /// <summary>Gets the name of the part.</summary>
    public PartName Name { get; }

    /// <summary>Gets the kind of the part.</summary>
    public PartKind Kind { get; }

    /// <summary>Gets or sets the content type.</summary>
    public string ContentType { get; set; }

    /// <summary>Gets or sets the relationships.</summary>
    public ImmutableArray<Relationship> Relationships { get; set; }

    /// <summary>Gets the source part, or <see langword="null"/> for a new part.</summary>
    public PartName? Source { get; init; }

    /// <summary>Gets what writes the content, or <see langword="null"/>.</summary>
    public Action<Stream>? Write { get; init; }

    /// <summary>Gets the content as bytes that are ready, or <see langword="null"/>.</summary>
    public IBlobSource? Blob { get; init; }

    /// <summary>Gets the identity of the content of a part that came with a shape from another presentation and that other shapes with the same content can share, or <see langword="null"/>.</summary>
    public BlobId? ImportedContent { get; init; }

    /// <summary>Gets a value indicating whether the content is that of the source part.</summary>
    public bool IsSourceContent => Write is null && Blob is null;

    /// <summary>
    /// Gets or sets whether <c>p14:media</c> names the part. PowerPoint 16.0 does not open a file in which such a part is also the sound of <c>a:wavAudioFile</c> or of a hyperlink, so a sound with
    /// the same bytes gets a part of its own.
    /// </summary>
    public bool IsMedia { get; set; }

    /// <summary>Gives the same part another name and the relationships that fit it.</summary>
    /// <param name="name">The new name.</param>
    /// <param name="relationships">The relationships.</param>
    /// <returns>The copy.</returns>
    public PartDraft Rename(PartName name, ImmutableArray<Relationship> relationships)
    {
        return new PartDraft(name, Kind, ContentType, relationships) { Source = Source, Write = Write, Blob = Blob, IsMedia = IsMedia };
    }

    /// <summary>Gives the draft as a candidate of the part plan.</summary>
    /// <returns>The candidate.</returns>
    public PartPlanEntry ToEntry()
    {
        return new PartPlanEntry(new PlannedPart(Name, ContentType, Relationships) { Source = Source, ContentChanged = Source is not null && !IsSourceContent }, Kind);
    }
}
