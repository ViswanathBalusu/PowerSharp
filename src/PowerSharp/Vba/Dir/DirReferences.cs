// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Vba.Dir;

/// <summary>The record form a <see cref="DirReference"/> was stored in ([MS-OVBA] 2.3.4.2.2).</summary>
internal enum DirReferenceKind
{
    /// <summary><c>REFERENCEREGISTERED</c>: a registered Automation type library.</summary>
    Registered,

    /// <summary><c>REFERENCEPROJECT</c>: another VBA project.</summary>
    Project,

    /// <summary><c>REFERENCECONTROL</c>: an OLE control library, with an optional <c>REFERENCEORIGINAL</c> in front of it.</summary>
    Control,

    /// <summary>A <c>REFERENCEORIGINAL</c> that no <c>REFERENCECONTROL</c> follows: the original type library on its own.</summary>
    Original,
}

/// <summary>
/// One reference of the <c>dir</c> stream with the stored details that the public <see cref="VbaReference"/> model does not carry and
/// that a writer needs to put the reference back (FR-VBA-022, FR-VBA-025).
/// </summary>
internal sealed class DirReference
{
    /// <summary>Initializes a reference entry.</summary>
    /// <param name="reference">The model object.</param>
    /// <param name="kind">The record form it was read from.</param>
    /// <param name="offset">The offset in the decompressed stream of the record that holds the reference's libid.</param>
    internal DirReference(VbaReference reference, DirReferenceKind kind, int offset)
    {
        Reference = reference;
        Kind = kind;
        Offset = offset;
    }

    /// <summary>Gets the reference: a <see cref="VbaRegisteredReference"/>, <see cref="VbaProjectReference"/> or <see cref="VbaControlReference"/>.</summary>
    internal VbaReference Reference { get; }

    /// <summary>Gets the record form the reference was read from. <see cref="DirReferenceKind.Original"/> is a <see cref="VbaRegisteredReference"/>.</summary>
    internal DirReferenceKind Kind { get; }

    /// <summary>Gets the offset of the main record of the reference (the one with its libid) in the decompressed stream.</summary>
    internal int Offset { get; }

    /// <summary>
    /// Gets <c>LibidOriginal</c> of the <c>REFERENCEORIGINAL</c> record of a control reference, or the libid of an original-type-lib
    /// reference; <see langword="null"/> for the other kinds and for a control reference without that record.
    /// </summary>
    internal string? LibIdOriginal { get; init; }

    /// <summary>
    /// Gets the name of the second <c>REFERENCENAME</c> record inside a <c>REFERENCECONTROL</c> (<c>NameRecordExtended</c>), or
    /// <see langword="null"/> when the record is absent.
    /// </summary>
    internal string? ExtendedName { get; init; }

    /// <summary>Gets <c>MajorVersion</c> of a <c>REFERENCEPROJECT</c>, or <see langword="null"/> for the other kinds and a cut-short record.</summary>
    internal uint? ProjectMajorVersion { get; init; }

    /// <summary>Gets <c>MinorVersion</c> of a <c>REFERENCEPROJECT</c>, or <see langword="null"/> for the other kinds and a cut-short record.</summary>
    internal ushort? ProjectMinorVersion { get; init; }
}

/// <summary>The references of a <c>dir</c> stream, in stream order, and the records of the section that were not recognised.</summary>
internal sealed class DirReferences
{
    /// <summary>Initializes the result.</summary>
    /// <param name="items">The references.</param>
    /// <param name="unknownRecords">The unrecognised records.</param>
    internal DirReferences(IReadOnlyList<DirReference> items, IReadOnlyList<DirRecord> unknownRecords)
    {
        Items = items;
        UnknownRecords = unknownRecords;
    }

    /// <summary>Gets the references in stream order.</summary>
    internal IReadOnlyList<DirReference> Items { get; }

    /// <summary>
    /// Gets the records between the first reference and the modules that belong to no reference: an unknown id, a name that no
    /// reference follows, a stray companion record, or the pieces of a <c>REFERENCECONTROL</c> that lacks its extended record. They are
    /// owned copies, in stream order, and keep their <see cref="DirRecord.PrecededBy"/> so that a writer can put them back (FR-VBA-025).
    /// </summary>
    internal IReadOnlyList<DirRecord> UnknownRecords { get; }
}
