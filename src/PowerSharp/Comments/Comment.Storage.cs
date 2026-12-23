// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

// The state of a comment that only one storage uses, and the switch between the storages (spec 07 section 6.8, FR-DOM-170,
// FR-DOM-171, T07.04.06). The members are internal: the format readers fill them, the writers read them and
// CommentStorageConverter drives the switch.
public sealed partial class Comment
{
    private string? _richBodyXml;
    private string? _anchorXml;
    private Guid? _modernId;
    private uint? _legacyIdx;

    /// <summary>
    /// Gets or sets the XML of the rich <c>p188:txBody</c> of a modern comment as the file holds it, or <see langword="null"/> when
    /// the body is plain paragraphs of <see cref="Text"/> (FR-DOM-171). Setting <see cref="Text"/> to another value clears it; the
    /// storage conversion to legacy drops it. A format reader sets it only for a body that plain paragraphs would not reproduce.
    /// </summary>
    internal string? RichBodyXml
    {
        get => _richBodyXml;
        set
        {
            // Not versioned on its own: it changes as part of a change of the text or of the storage (FR-AIX-140).
            ModelJournal.UnversionedFieldChanging(this, ref _richBodyXml);
            _richBodyXml = value;
        }
    }

    /// <summary>
    /// Gets or sets the XML of the anchor element of a modern comment as the file holds it (<c>pc:sldMkLst</c>, <c>ac:deMkLst</c>, <c>ac:txMkLst</c> or
    /// <c>p188:unknownAnchor</c>), or <see langword="null"/> when the file had none. The writer writes it again while it still maps to <see cref="Anchor"/>, which keeps the
    /// kind of the drawing moniker, the monikers of groups, <c>ac:context</c> and the slide monikers (SR-DOM-054, T07.16.05); once the anchor is another one the writer makes
    /// the moniker from the anchor. The storage conversion to legacy drops it.
    /// </summary>
    internal string? AnchorXml
    {
        get => _anchorXml;
        set
        {
            // Not versioned on its own: it only describes how the anchor was written, and the anchor itself is versioned.
            ModelJournal.UnversionedFieldChanging(this, ref _anchorXml);
            _anchorXml = value;
        }
    }

    /// <summary>
    /// Gets or sets the GUID of a modern comment (<c>p188:cm@id</c>), or <see langword="null"/> while none is assigned: the comment
    /// was read from a legacy file or made in legacy storage, and the conversion to modern storage assigns one (spec 07 section 6.8).
    /// </summary>
    /// <remarks>Not versioned on its own: it is assigned as part of the conversion. A rollback that gives the GUID back also takes it from the comment.</remarks>
    internal Guid? ModernId
    {
        get => _modernId;
        set
        {
            ModelJournal.FindAllocators(this)?.IdAssigning(this, ref _modernId);
            _modernId = value;
        }
    }

    /// <summary>
    /// Gets or sets the legacy index of the comment (<c>p:cm@idx</c>, FR-DOM-169), or <see langword="null"/> while none is assigned:
    /// the comment was made in modern storage, and the conversion to legacy storage assigns one from the author's indexes.
    /// </summary>
    /// <remarks>Not versioned on its own: it is assigned as part of the conversion. A rollback that gives the index back also takes it from the comment.</remarks>
    internal uint? LegacyIdx
    {
        get => _legacyIdx;
        set
        {
            ModelJournal.FindAllocators(this)?.IdAssigning(this, ref _legacyIdx);
            _legacyIdx = value;
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// The replies take no part in the anchors of the comment's preserved content: a modern comment keeps them in an element of its own (<c>p188:replyLst</c>) next to the
    /// other children that the format mapper writes, so adding or removing a reply does not move that content (T07.16.04).
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return collection is CommentReplyCollection ? -1 : base.PreservedChildBase(collection);
    }

    /// <summary>
    /// Switches the comment to <see cref="CommentStorage.Modern"/>. Everything a legacy comment holds stays; the status is
    /// <see cref="CommentStatus.Active"/> and the anchor the slide, as for every legacy comment.
    /// </summary>
    internal void SwitchToModern()
    {
        if (Storage == CommentStorage.Modern)
        {
            return;
        }

        ModelJournal.FieldChanging(this, ref _storage);
        _storage = CommentStorage.Modern;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Switches the comment to <see cref="CommentStorage.Legacy"/>: drops what legacy storage cannot hold (the status, a shape or text
    /// range anchor, the rich body, the dates, the assignment, the completion and the title), writes the creation time in UTC and
    /// rounds the position to whole eighth points (FR-DOM-175).
    /// </summary>
    /// <returns><see langword="true"/> when data was dropped (<c>PS0721</c>); rounding and the UTC offset lose nothing and are not counted.</returns>
    internal bool SwitchToLegacy()
    {
        if (Storage == CommentStorage.Legacy)
        {
            return false;
        }

        bool lost = _status != CommentStatus.Active
            || _anchor is not null
            || RichBodyXml is not null
            || _startDate is not null
            || _dueDate is not null
            || _assignedTo is not null
            || _complete is not null
            || _title is not null;
        ModelJournal.UnversionedFieldChanging(this, ref _status);
        ModelJournal.UnversionedFieldChanging(this, ref _anchor);
        ModelJournal.UnversionedFieldChanging(this, ref _startDate);
        ModelJournal.UnversionedFieldChanging(this, ref _dueDate);
        ModelJournal.UnversionedFieldChanging(this, ref _assignedTo);
        ModelJournal.UnversionedFieldChanging(this, ref _complete);
        ModelJournal.UnversionedFieldChanging(this, ref _title);
        ModelJournal.UnversionedFieldChanging(this, ref _created);
        ModelJournal.UnversionedFieldChanging(this, ref _position);
        _status = CommentStatus.Active;
        _anchor = null;
        AnchorXml = null;
        RichBodyXml = null;
        _startDate = null;
        _dueDate = null;
        _assignedTo = null;
        _complete = null;
        _title = null;
        _created = _created?.ToUniversalTime();
        _position = _position is { } position ? ToEighthPoints(position) : null;
        ModelJournal.FieldChanging(this, ref _storage);
        _storage = CommentStorage.Legacy;
        OnChanged(ChangeKind.Property);
        return lost;
    }

    // The nearest eighth points, ties away from zero. A point whose rounded value no longer fits 64 bits of EMU is kept as it is.
    private static Point2D ToEighthPoints(Point2D point)
    {
        try
        {
            (long x, long y) = MasterUnits.FromPoint(point);
            return MasterUnits.ToPoint(x, y);
        }
        catch (OverflowException)
        {
            return point;
        }
    }
}
