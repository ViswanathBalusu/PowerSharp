// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>
/// Reads the eleven attributes of <c>a:picLocks</c> (<c>CT_PictureLocking</c>) into <see cref="PictureLocks"/> (spec 14 section 5.1, SR-IMG-004, FR-IMG-020).
/// </summary>
/// <remarks>
/// <para>
/// The attributes are <c>xsd:boolean</c> and default to false, so a missing or false one leaves its member false and an invalid one reads as false with PS0410
/// (<see cref="PptxValueReader"/>). The mapping of the attribute names to members is the one that <see cref="LockReader"/> keeps for <see cref="ShapeLockFlags"/>, so the frame in a
/// shape tree and a picture read on its own agree.
/// </para>
/// <para>
/// A picture frame of a shape tree does not use this class: its <c>a:picLocks</c> goes through <see cref="NonVisualPropertiesReader"/> and <see cref="LockReader"/>, which also keep the
/// element's extension list and unknown attributes, and <see cref="PictureFrame.Locks"/> is the view of the result. This reader serves the picture elements that no shape tree holds (the
/// pictures of chart user shapes and of diagram drawings, chapters 16 and 18), which have their own <c>a:picLocks</c> and no model node to keep its remainder on.
/// </para>
/// </remarks>
internal static class PicLocksReader
{
    private const string LocalName = "picLocks";

    /// <summary>Tells whether the reader is on the start tag of <c>a:picLocks</c>.</summary>
    /// <param name="reader">The reader.</param>
    /// <returns><see langword="true"/> for the element <c>a:picLocks</c> of DrawingML.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public static bool IsPicLocks(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        return reader.NodeType == XmlNodeType.Element
            && string.Equals(reader.NamespaceURI, PptxNames.DrawingMl, StringComparison.Ordinal)
            && string.Equals(reader.LocalName, LocalName, StringComparison.Ordinal);
    }

    /// <summary>Reads the attributes of the <c>a:picLocks</c> element that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:picLocks</c>. It does not move.</param>
    /// <returns>The locks; every member is false for an element without attributes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of <c>a:picLocks</c>.</exception>
    public static PictureLocks Read(PptxReadContext context, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (!IsPicLocks(reader))
        {
            throw new ArgumentException("The reader must be on the start tag of a:picLocks.", nameof(reader));
        }

        return PictureLocks.FromFlags(LockReader.ReadFlags(context, reader, ShapeElementKind.Pic));
    }
}
