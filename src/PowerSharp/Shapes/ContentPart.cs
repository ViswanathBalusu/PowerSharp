// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// The base of the shapes whose content lives in a separate part of the package (ECMA-376 Part 1, <c>p:contentPart</c>, and
/// its Office form <c>p14:contentPart</c>; spec 09 section 3.3, SR-SHP-007): ink and ink actions, whose target is InkML
/// (chapter 15), and content parts with any other target (<see cref="UnknownContentPart"/>).
/// </summary>
/// <remarks>
/// The non-visual properties, locks and frame of a content part are those of every shape; <see cref="Target"/> names the
/// part that holds its content.
/// </remarks>
[ModelHierarchy]
public abstract class ContentPart : Shape
{
    /// <summary>Initializes a detached content part whose content is in <paramref name="target"/>.</summary>
    /// <param name="target">The part referenced by the element's <c>r:id</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    private protected ContentPart(PartReference target)
    {
        ArgumentNullException.ThrowIfNull(target);
        Target = target;
    }

    /// <summary>Gets the part that holds the content, reached through the relationship of the element's <c>r:id</c>.</summary>
    public PartReference Target { get; private protected set; }
}

/// <summary>
/// A content part whose target is not InkML (spec 09 section 3.3, FR-SHP-006). Its non-visual properties, locks and frame
/// stay editable; its element is kept verbatim in <see cref="Element"/>, and its relationship and target part are kept so
/// that the content part is written back unchanged.
/// </summary>
/// <remarks>A <c>p:contentPart</c> (ECMA-376 Part 1, PresentationML) of which the model reads the frame and keeps the rest.</remarks>
public sealed class UnknownContentPart : ContentPart
{
    private PreservedPayload _element;

    /// <summary>Initializes a detached content part that keeps <paramref name="element"/>.</summary>
    /// <param name="target">The part referenced by the element's <c>r:id</c>.</param>
    /// <param name="element">The <c>p:contentPart</c> or <c>p14:contentPart</c> element as read.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal UnknownContentPart(PartReference target, PreservedPayload element)
        : base(target)
    {
        ArgumentNullException.ThrowIfNull(element);
        _element = element;
    }

    /// <summary>Gets <see cref="ShapeKind.UnknownContentPart"/>.</summary>
    public override ShapeKind Kind => ShapeKind.UnknownContentPart;

    /// <summary>
    /// Gets the <c>p:contentPart</c> or <c>p14:contentPart</c> element exactly as read; its <c>r:id</c> is recorded as a
    /// relationship reference of the payload, so copies remap it (FR-SHP-006).
    /// </summary>
    public PreservedPayload Element => _element;

    /// <summary>Replaces the element by the one with the ID that the shape got as a clone or on another page (T09.08.06, T09.08.08).</summary>
    /// <param name="element">The element.</param>
    internal void ReplaceElement(PreservedPayload element)
    {
        ModelProperty.Set(this, ref _element, element);
    }
}

/// <summary>
/// A reference from a part of the package to another part through one relationship (ECMA-376 Part 2, Open Packaging
/// Conventions): the relationship ID used in the source part, the relationship type, and the name and content type of the
/// target part. Immutable.
/// </summary>
public sealed class PartReference
{
    /// <summary>Initializes a reference.</summary>
    /// <param name="relationshipId">The relationship ID in the source part, for example <c>rId3</c>.</param>
    /// <param name="relationshipType">The relationship type URI.</param>
    /// <param name="partName">The absolute name of the target part, for example <c>/ppt/ink/ink1.xml</c>.</param>
    /// <param name="contentType">The content type of the target part, for example <c>application/inkml+xml</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An argument is empty, or <paramref name="partName"/> does not start with <c>/</c>.</exception>
    internal PartReference(string relationshipId, string relationshipType, string partName, string contentType)
    {
        ArgumentException.ThrowIfNullOrEmpty(relationshipId);
        ArgumentException.ThrowIfNullOrEmpty(relationshipType);
        ArgumentException.ThrowIfNullOrEmpty(partName);
        ArgumentException.ThrowIfNullOrEmpty(contentType);
        if (partName[0] != '/')
        {
            throw new ArgumentException("A part name is absolute and starts with '/'.", nameof(partName));
        }

        RelationshipId = relationshipId;
        RelationshipType = relationshipType;
        PartName = partName;
        ContentType = contentType;
    }

    /// <summary>Gets the relationship ID that the source part uses for the target, for example <c>rId3</c>.</summary>
    public string RelationshipId { get; }

    /// <summary>Gets the relationship type URI.</summary>
    public string RelationshipType { get; }

    /// <summary>Gets the absolute name of the target part, for example <c>/ppt/ink/ink1.xml</c>.</summary>
    public string PartName { get; }

    /// <summary>Gets the content type of the target part.</summary>
    public string ContentType { get; }

    /// <summary>Returns a text such as <c>rId3 -&gt; /ppt/ink/ink1.xml (application/inkml+xml)</c> for messages and tests.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return RelationshipId + " -> " + PartName + " (" + ContentType + ")";
    }
}
