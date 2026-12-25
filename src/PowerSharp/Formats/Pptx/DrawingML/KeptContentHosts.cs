// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// The relationships of the elements that the readers of fills, lines, effects and 3D keep as raw XML (spec 14 SR-IMG-017, spec 10 SR-FMT-038): the readers record what each identifier led to, and the
/// writers bind the elements to the part that is written, so that an element gets its identifiers at the moment it is written and one that is left out adds no relationship.
/// </summary>
internal static class KeptElements
{
    /// <summary>Records what the relationships of kept elements lead to.</summary>
    /// <param name="elements">The elements as read, or <see langword="null"/> when there are none.</param>
    /// <param name="host">The part that is read, or <see langword="null"/> when the caller has none: the text is then written back as it is.</param>
    /// <returns>The elements.</returns>
    public static ImmutableArray<FillPreservedElement> Capture(IReadOnlyList<FillPreservedElement>? elements, IBlipReadHost? host)
    {
        if (elements is null)
        {
            return [];
        }

        ImmutableArray<FillPreservedElement>.Builder captured = ImmutableArray.CreateBuilder<FillPreservedElement>(elements.Count);
        foreach (FillPreservedElement element in elements)
        {
            captured.Add(host is not null && RawXmlRelationships.Capture(element.Xml, host) is { IsEmpty: false } found ? element with { Relationships = found } : element);
        }

        return captured.MoveToImmutable();
    }

    /// <summary>Binds kept elements to the part that is written.</summary>
    /// <param name="elements">The elements as read.</param>
    /// <param name="host">The part that is written, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The elements; <paramref name="elements"/> itself when none of them names a relationship.</returns>
    public static ImmutableArray<FillPreservedElement> Bind(ImmutableArray<FillPreservedElement> elements, IBlipWriteHost? host)
    {
        if (host is null)
        {
            return elements;
        }

        ImmutableArray<FillPreservedElement>.Builder? bound = null;
        for (int i = 0; i < elements.Length; i++)
        {
            if (!elements[i].Relationships.IsDefaultOrEmpty)
            {
                bound ??= elements.ToBuilder();
                bound[i] = elements[i] with { Host = host };
            }
        }

        return bound?.ToImmutable() ?? elements;
    }
}

/// <summary>
/// The part that is read, with a list of the images that only kept content refers to: <see cref="RecordFor"/> records them for the node that keeps the content, which may be known only when its element was
/// read (spec 14 FR-IMG-047).
/// </summary>
internal sealed class KeptImageReadHost : IBlipReadHost
{
    private readonly IBlipReadHost _part;
    private readonly List<(ImageReference Image, string RelationshipId)> _found = [];

    /// <summary>Initializes the host.</summary>
    /// <param name="part">The part that is read.</param>
    public KeptImageReadHost(IBlipReadHost part)
    {
        _part = part;
    }

    /// <inheritdoc/>
    public DiagnosticDescriptor MissingImageDescriptor => _part.MissingImageDescriptor;

    /// <inheritdoc/>
    public bool HasRelationships => _part.HasRelationships;

    /// <inheritdoc/>
    public Relationship? GetRelationship(string id)
    {
        return _part.GetRelationship(id);
    }

    /// <inheritdoc/>
    public bool TryGetImage(Relationship relationship, out ImageReference image)
    {
        return _part.TryGetImage(relationship, out image);
    }

    /// <inheritdoc/>
    public void RecordPreservedImage(ImageReference image, ModelNode owner, string relationshipId)
    {
        _part.RecordPreservedImage(image, owner, relationshipId);
    }

    /// <inheritdoc/>
    public void OnKeptImage(ImageReference image, string relationshipId)
    {
        _found.Add((image, relationshipId));
    }

    /// <summary>Records the images found since the last call.</summary>
    /// <param name="owner">The node that keeps the content.</param>
    public void RecordFor(ModelNode owner)
    {
        foreach ((ImageReference image, string relationshipId) in _found)
        {
            _part.RecordPreservedImage(image, owner, relationshipId);
        }

        _found.Clear();
    }
}

/// <summary>A part that is written, seen from other code: every member goes to that part unless a derived host changes it.</summary>
internal abstract class ForwardingBlipWriteHost : IBlipWriteHost
{
    private protected ForwardingBlipWriteHost(IBlipWriteHost part)
    {
        ArgumentNullException.ThrowIfNull(part);
        Part = part;
    }

    /// <inheritdoc/>
    public bool WritesImageLayers => Part.WritesImageLayers;

    /// <summary>Gets the part.</summary>
    protected IBlipWriteHost Part { get; }

    /// <inheritdoc/>
    public string? AddImageRelationship(ImageReference image, BlipImageRole role)
    {
        return Part.AddImageRelationship(image, role);
    }

    /// <inheritdoc/>
    public string AddLinkRelationship(Uri link)
    {
        return Part.AddLinkRelationship(link);
    }

    /// <inheritdoc/>
    public virtual string? KeepUnresolvedRelationship(string id)
    {
        return Part.KeepUnresolvedRelationship(id);
    }

    /// <inheritdoc/>
    public virtual string? KeepOtherRelationship(Relationship relationship)
    {
        return Part.KeepOtherRelationship(relationship);
    }

    /// <inheritdoc/>
    public string? CarryRelationship(Relationship relationship)
    {
        return Part.CarryRelationship(relationship);
    }

    /// <inheritdoc/>
    public BlipCompression? GetCompression(ImageReference image)
    {
        return Part.GetCompression(image);
    }

    /// <inheritdoc/>
    public PictureFill? GetReplacement(PictureFrame frame)
    {
        return Part.GetReplacement(frame);
    }

    /// <inheritdoc/>
    public virtual ImageReference GetKeptImage(string relationshipId, ImageReference read)
    {
        return Part.GetKeptImage(relationshipId, read);
    }
}

/// <summary>The part that is written for the content of one node: the images of the kept content are those that <see cref="ImageCollection.ReplaceEverywhere"/> left there (spec 14 FR-IMG-049).</summary>
internal sealed class KeptImageWriteHost : ForwardingBlipWriteHost
{
    private readonly ModelNode _owner;
    private readonly ImageCollection _images;

    private KeptImageWriteHost(IBlipWriteHost part, ModelNode owner, ImageCollection images)
        : base(part)
    {
        _owner = owner;
        _images = images;
    }

    /// <summary>Gives the host for the content of a node.</summary>
    /// <param name="part">The part that is written.</param>
    /// <param name="owner">The node that keeps the content.</param>
    /// <returns>The host; <paramref name="part"/> for a node outside a presentation.</returns>
    public static IBlipWriteHost For(IBlipWriteHost part, ModelNode owner)
    {
        return owner.Presentation is { } presentation ? new KeptImageWriteHost(part, owner, presentation.Images) : part;
    }

    /// <inheritdoc/>
    public override ImageReference GetKeptImage(string relationshipId, ImageReference read)
    {
        return _images.GetPreservedImage(_owner, relationshipId, read);
    }
}

/// <summary>
/// The part that is written for a page whose shapes can be clones or come from another page (<see cref="Shapes.CarriedShape"/>): while such a shape is written, an identifier belongs to the part that the shape was
/// read from, so it is never looked up in the part that is written.
/// </summary>
internal sealed class CarryingBlipWriteHost : ForwardingBlipWriteHost
{
    /// <summary>Initializes the host.</summary>
    /// <param name="part">The part that is written.</param>
    public CarryingBlipWriteHost(IBlipWriteHost part)
        : base(part)
    {
    }

    /// <summary>Gets or sets the emitter of the write, which knows the shape that is written (<see cref="PreservedXmlEmitter.MapRelationship"/>).</summary>
    public PreservedXmlEmitter? Emitter { get; set; }

    /// <inheritdoc/>
    public override string? KeepUnresolvedRelationship(string id)
    {
        return id.Length == 0 || Emitter?.MapRelationship is not { } map || string.Equals(map(id), id, StringComparison.Ordinal) ? Part.KeepUnresolvedRelationship(id) : null;
    }

    /// <inheritdoc/>
    public override string? KeepOtherRelationship(Relationship relationship)
    {
        if (Emitter?.MapRelationship is not { } map)
        {
            return Part.KeepOtherRelationship(relationship);
        }

        // By its identifier and not by its target: the part of a shape that was imported from another presentation has another name here, which only the map knows.
        return map(relationship.Id) is { } id && Part.KeepUnresolvedRelationship(id) is not null ? id : null;
    }
}
