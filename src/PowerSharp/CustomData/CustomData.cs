// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PowerSharp;

/// <summary>
/// The customer data of a presentation, a page or a shape: the custom XML parts it refers to, in order, and its tags
/// (<c>p:custDataLst</c> with its <c>p:custData</c> entries and <c>p:tags</c> entry, ECMA-376 Part 1 section 19.2.1.9; spec 07
/// section 4.11, FR-DOM-203, FR-DOM-206, INV-DOM-8, SR-DOM-010, SR-DOM-072).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PowerSharp.Presentation.CustomData"/> and <c>SlideBase.CustomData</c> give the customer data of the presentation and of every
/// page kind, <see cref="Shapes.Shape.CustomData"/> those of a shape. Each owner has exactly one, which it creates when it is first read and keeps
/// for its whole life, so reading the customer data of an owner never returns <see langword="null"/> and an owner that nobody asks
/// costs nothing.
/// </para>
/// <para>
/// <see cref="Parts"/> does not own the parts: they belong to <see cref="PowerSharp.Presentation.CustomXmlParts"/>, and the customer data of
/// several owners may refer to the same part, which stays one part (FR-DOM-206). <see cref="RemovePart"/> drops one reference and
/// leaves the part in the presentation, also when it was the last reference; <see cref="CustomXmlPart.Remove"/> removes the part
/// from the presentation and from every list that refers to it (FR-DOM-204).
/// </para>
/// <para>
/// Customer data with no parts and no tags is written as nothing at all (SR-DOM-072).
/// </para>
/// </remarks>
public sealed class CustomData : ModelNode, ICustomXmlReferrer
{
    private readonly List<CustomXmlPart> _parts = [];
    private readonly ReadOnlyCollection<CustomXmlPart> _partsView;

    /// <summary>Initializes empty customer data.</summary>
    /// <param name="home">The presentation the owner belongs to, whose custom XML parts the list may refer to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="home"/> is <see langword="null"/>.</exception>
    internal CustomData(Presentation home)
        : this()
    {
        ArgumentNullException.ThrowIfNull(home);
        HomePresentation = home;
    }

    /// <summary>Initializes empty customer data of a shape that is in no presentation yet; <see cref="Join"/> names the presentation.</summary>
    internal CustomData()
    {
        _partsView = new ReadOnlyCollection<CustomXmlPart>(_parts);
        Tags = Adopt(new TagCollection());
    }

    /// <summary>
    /// Gets the tags of the owner (FR-DOM-205). Never <see langword="null"/>; the customer data own the collection for their whole life.
    /// </summary>
    public TagCollection Tags { get; }

    /// <summary>
    /// Gets the custom XML parts the owner refers to, in order (FR-DOM-203). The list is a live view: it shows later changes, and
    /// enumerating it while it changes throws <see cref="InvalidOperationException"/>. A part appears at most once.
    /// </summary>
    public IReadOnlyList<CustomXmlPart> Parts => _partsView;

    /// <summary>Gets the presentation whose custom XML parts this list may refer to, or <see langword="null"/> for a shape that was never in one.</summary>
    internal Presentation? HomePresentation { get; private set; }

    /// <summary>Gets a value indicating whether the customer data hold no part reference and no tag, so that nothing is written (SR-DOM-072).</summary>
    internal bool IsEmpty => _parts.Count == 0 && Tags.Count == 0;

    /// <summary>Gets the name of the owner for messages: the page or shape, or the presentation.</summary>
    internal string OwnerName => Parent?.DiagnosticName ?? "the presentation";

    /// <inheritdoc/>
    internal override string DiagnosticName => "the customer data of " + OwnerName;

    /// <summary>
    /// Appends a reference to <paramref name="part"/> (FR-DOM-203, FR-DOM-206). The part must be in
    /// <see cref="PowerSharp.Presentation.CustomXmlParts"/> of the presentation the owner belongs to; a part may be referred to by any number of
    /// owners, and adding one the list refers to already changes nothing.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="part"/> is not in the custom XML parts of the presentation of this owner: it was removed, or it belongs to
    /// another presentation. Nothing changes.
    /// </exception>
    public void AddPart(CustomXmlPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (HomePresentation is null || !ReferenceEquals(part.Presentation, HomePresentation))
        {
            throw new ArgumentException(
                "The custom XML part is not in the custom XML parts of the presentation that " + OwnerName
                + " belongs to. Add the part to Presentation.CustomXmlParts first; a part of another presentation cannot be referred to.",
                nameof(part));
        }

        if (_parts.Contains(part))
        {
            return;
        }

        _ = part.AddReference(this);
        ModelJournal.ListChanging(this, _parts);
        _parts.Add(part);
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Drops the reference to <paramref name="part"/> (FR-DOM-206). The part itself stays in <see cref="PowerSharp.Presentation.CustomXmlParts"/>
    /// and keeps the references of other owners, also when this was the last one; use <see cref="CustomXmlPart.Remove"/> to remove it.
    /// The other parts keep their order.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <returns><see langword="true"/> when the list referred to the part; <see langword="false"/> when it did not.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="part"/> is <see langword="null"/>.</exception>
    public bool RemovePart(CustomXmlPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (!_parts.Contains(part))
        {
            return false;
        }

        _ = part.ReleaseReference(this);
        ModelJournal.ListChanging(this, _parts);
        _ = _parts.Remove(part);
        OnChanged(ChangeKind.Property);
        return true;
    }

    /// <summary>
    /// Forgets a part that was removed from the presentation (FR-DOM-204). The part has already cleared its references, so the
    /// reference is not released again.
    /// </summary>
    /// <param name="part">The removed part.</param>
    void ICustomXmlReferrer.OnCustomXmlPartRemoved(CustomXmlPart part)
    {
        if (_parts.Contains(part))
        {
            ModelJournal.ListChanging(this, _parts);
            _ = _parts.Remove(part);
            OnChanged(ChangeKind.Property);
        }
    }

    /// <summary>Takes over the tags and the part references of the customer data of a shape for a copy of it that is in no tree yet; <see cref="Join"/> registers the references.</summary>
    /// <param name="source">The customer data of the original.</param>
    /// <param name="map">Gives the part to refer to for one of the original, when the copy is for another presentation.</param>
    internal void CopyFrom(CustomData source, Func<CustomXmlPart, CustomXmlPart>? map = null)
    {
        foreach (Tag tag in source.Tags)
        {
            _ = Tags.AddLoaded(tag.Name, tag.Value, null);
        }

        foreach (CustomXmlPart part in source._parts)
        {
            CustomXmlPart own = map is null ? part : map(part);
            _parts.Add(own);
            HomePresentation = own.Presentation;
        }

        HomePresentation ??= source.HomePresentation;
    }

    /// <summary>
    /// Registers the part references of a shape that joined a presentation, and drops those to parts that the presentation does not hold: it is another one, or they were removed while the shape was out
    /// of its tree.
    /// </summary>
    /// <param name="home">The presentation.</param>
    internal void Join(Presentation home)
    {
        HomePresentation = home;
        if (_parts.Exists(part => !ReferenceEquals(part.Presentation, home)))
        {
            ModelJournal.ListChanging(this, _parts, recorded: false);
            _ = _parts.RemoveAll(part => !ReferenceEquals(part.Presentation, home));
        }

        foreach (CustomXmlPart part in _parts)
        {
            _ = part.AddReference(this);
        }
    }

    /// <summary>Releases the part references of a shape that left its tree (FR-DOM-206). The list stays, so that the shape has it again when it comes back.</summary>
    internal void Leave()
    {
        foreach (CustomXmlPart part in _parts)
        {
            _ = part.ReleaseReference(this);
        }
    }
}
