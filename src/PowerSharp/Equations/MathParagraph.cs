// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// Display math: one or more zones, each laid out as a line, and a justification (<c>m:oMathPara</c>, <c>CT_OMathPara</c> of
/// ECMA-376-1 section 22.1.2.78; spec 19 section 3.3, FR-MTH-001, FR-MTH-002).
/// </summary>
/// <remarks>
/// <para>
/// A paragraph always holds at least one zone: a new paragraph has one empty zone, and removing the last zone leaves a new empty one
/// in its place (FR-MTH-002). Zones follow single ownership (FR-MTH-009); every call that changes the paragraph records one change
/// and marks the text body that holds it layout-dirty (FR-MTH-010).
/// </para>
/// <para>
/// <see cref="Justification"/> is declared or <see langword="null"/>; the effective value is
/// <see cref="MathJustification.CenterGroup"/> (spec 19 section 6.1).
/// </para>
/// </remarks>
public sealed class MathParagraph : MathContent
{
    private readonly ZoneList _zones;
    private MathEnumSlot<MathJustification>? _justification;

    /// <summary>Initializes a detached paragraph with one empty zone that declares no justification.</summary>
    public MathParagraph()
        : this(withEmptyZone: true)
    {
    }

    private MathParagraph(bool withEmptyZone)
    {
        _zones = new ZoneList(this);
        if (withEmptyZone)
        {
            _zones.AttachLast(new MathZone());
        }
    }

    /// <summary>
    /// Gets or sets the declared justification (<c>m:oMathParaPr/m:jc</c>), or <see langword="null"/> when none is declared. A value
    /// that a file holds and the schema does not define reads as <see cref="MathJustification.Unknown"/> and is written back as it
    /// was read; <see cref="MathJustification.Unknown"/> can be assigned only while the property holds such a value.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathJustification"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathJustification.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathJustification? Justification
    {
        get => _justification?.Value;
        set
        {
            MathEnumSlot<MathJustification>? slot = MathEnumSlot<MathJustification>.FromValue(MathTokens.Justifications, value, _justification, nameof(value));
            _ = ModelProperty.Set(this, ref _justification, slot);
        }
    }

    /// <summary>
    /// Gets <see cref="Justification"/> when declared with a schema member, otherwise the default
    /// <see cref="MathJustification.CenterGroup"/> (spec 19 section 6.1). A declared <see cref="MathJustification.Unknown"/> reads as the default.
    /// </summary>
    public MathJustification EffectiveJustification => MathProperties.Resolve(MathTokens.Justifications, _justification, MathDefaults.Justification);

    /// <summary>Gets the zones in document order. There is always at least one.</summary>
    public IReadOnlyList<MathZone> Zones => _zones;

    /// <summary>Gets the attribute value of <see cref="Justification"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? JustificationToken => _justification?.ToToken(MathTokens.Justifications);

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathParagraph";

    /// <summary>Appends a detached zone.</summary>
    /// <param name="zone">The zone; it must have no owner.</param>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="zone"/> already has an owner; the message names it. Nothing changes.</exception>
    public void AddZone(MathZone zone)
    {
        InsertZone(_zones.Count, zone);
    }

    /// <summary>Inserts a detached zone at <paramref name="index"/>; the zones from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to the number of zones inclusive.</param>
    /// <param name="zone">The zone; it must have no owner.</param>
    /// <exception cref="ArgumentNullException"><paramref name="zone"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of zones.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="zone"/> already has an owner; the message names it. Nothing changes.</exception>
    public void InsertZone(int index, MathZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _zones.Count);
        zone.ThrowIfCannotAttachTo(this);
        MathNodeCount.Reserve(this, MathNodeCount.Of(zone));
        TextBody.MarkLayoutDirty(this);
        _zones.AttachAt(index, zone);
    }

    /// <summary>
    /// Removes the zone at <paramref name="index"/>; it is detached and keeps its nodes. When it is the only zone it is replaced by an
    /// empty zone, so that the paragraph keeps one (FR-MTH-002).
    /// </summary>
    /// <param name="index">The position of the zone.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of zones.</exception>
    public void RemoveZoneAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _zones.Count);
        TextBody.MarkLayoutDirty(this);
        if (_zones.Count == 1)
        {
            _ = _zones.ReplaceAt(0, new MathZone());
            return;
        }

        _ = _zones.DetachAt(index);
    }

    /// <summary>Creates a detached deep copy: the justification, a clone of every zone and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathParagraph Clone()
    {
        var copy = new MathParagraph(withEmptyZone: false) { _justification = _justification };
        foreach (MathZone zone in _zones)
        {
            copy._zones.AttachLast(zone.Clone());
        }

        copy.NodeBound = MathNodeCount.Of(copy);
        MathCloning.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>
    /// Sets the justification from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as
    /// <see cref="MathJustification.Unknown"/> and written back as read. For readers.
    /// </summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetJustificationFromToken(string token)
    {
        _ = ModelProperty.Set(this, ref _justification, (MathEnumSlot<MathJustification>?)MathEnumSlot<MathJustification>.FromToken(MathTokens.Justifications, token, nameof(token)));
    }

    // The zones are the only collection of the paragraph, so the anchors of its preserved content count them from position 0.
    private sealed class ZoneList : ModelCollection<MathZone>
    {
        internal ZoneList(MathParagraph owner)
            : base(owner)
        {
        }
    }
}
