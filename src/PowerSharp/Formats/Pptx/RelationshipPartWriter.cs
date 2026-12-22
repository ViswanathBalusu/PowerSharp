// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Writes a relationships part of a PPTX-family package (spec 21 section 4.3, FR-PPTX-070, FR-PPTX-071, SR-PPTX-003): the relationships in
/// ascending order of their numeric identifier suffix, internal targets relative to the folder of the source part, external targets as they were
/// read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order (SR-PPTX-003).</b> <see cref="Compare"/> orders identifiers by the number of their suffix, ascending, and identifiers with the same
/// number (<c>rId1</c> and <c>rId01</c>) by their text, ordinally. The numeric suffix is that of <see cref="RelationshipIdAllocator"/>: <c>rId</c> and
/// decimal digits only; a suffix of any length is compared as a number. An identifier without a numeric suffix comes after every identifier that
/// has one, and such identifiers are ordered by their text. The chapter does not say where they go; PowerPoint writes none.
/// </para>
/// <para>
/// <b>Targets (FR-PPTX-070, FR-PPTX-071).</b> An external relationship is written with <c>TargetMode="External"</c> and its target string unchanged.
/// An internal relationship whose target resolved (<see cref="Relationship.ResolvedTarget"/>) is written as the relative reference from the folder of
/// the source part, <c>slides/slide1.xml</c> from <c>/ppt/presentation.xml</c> and <c>../media/image1.png</c> from a slide, and for the package
/// relationships (no source) as the part name without its leading slash, <c>ppt/presentation.xml</c> (SR-PKG-005); the fragment is kept. Because the
/// reference is computed from the resolved part, a part that was renamed is written under its new name whatever text the relationship had. An
/// internal relationship that did not resolve keeps its target text; the planner drops such relationships (PS2104, PS2107) before it writes.
/// </para>
/// <para>
/// The XML is that of <see cref="SafeXml.CreateWriter(Stream, SafeXmlWriterOptions)"/>, the same as <see cref="RelationshipsWriter"/> writes:
/// the declaration followed by CR LF, UTF-8 without a byte order mark, no indentation, attributes in the order <c>Id</c>, <c>Type</c>, <c>Target</c>,
/// <c>TargetMode</c>. The types are written as they are; the translation of a Strict package's types is the concern of the layer that owns the
/// conformance class (SR-PPTX-004).
/// </para>
/// </remarks>
internal static class RelationshipPartWriter
{
    private const string PackageRelationshipsItemName = "_rels/.rels";

    // Any part in the root folder: the package relationships resolve against the package root, and the folder is all that matters.
    private static readonly PartName s_packageRoot = PartName.Parse("/x");

    /// <summary>Writes the relationships part of a part or of the package, or nothing when there are no relationships.</summary>
    /// <param name="relationships">The relationships to write, in any order; they are written in the order of <see cref="Compare"/>.</param>
    /// <param name="source">The part that owns the relationships, or <see langword="null"/> for the package relationships.</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <param name="conformance">The conformance class of the package; it decides the form of the Office relationship types (SR-PPTX-004).</param>
    /// <returns><see langword="true"/> when a part was written; <see langword="false"/> when there are no relationships, so the part is not to be written (FR-PKG-161).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, or <paramref name="relationships"/> holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written, or a value has a character that XML forbids.</exception>
    public static bool Write(IEnumerable<Relationship> relationships, PartName? source, Stream output, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(output);
        ImmutableArray<Relationship> sorted = Sort(relationships);
        if (sorted.IsEmpty)
        {
            return false;
        }

        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("Relationships", RelationshipsReader.Namespace);
        foreach (Relationship relationship in sorted)
        {
            writer.WriteStartElement("Relationship", RelationshipsReader.Namespace);
            writer.WriteAttributeString("Id", relationship.Id);
            writer.WriteAttributeString("Type", conformance == OoxmlConformance.Strict ? OoxmlNamespaces.ToStrictRelationshipType(relationship.Type) : OoxmlNamespaces.ToTransitionalRelationshipType(relationship.Type));
            writer.WriteAttributeString("Target", GetTarget(relationship, source));
            if (relationship.TargetMode == TargetMode.External)
            {
                writer.WriteAttributeString("TargetMode", "External");
            }

            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        writer.Flush();
        return true;
    }

    /// <summary>Puts relationships in the order that SR-PPTX-003 requires: ascending numeric suffix of the identifier, then the identifier ordinally.</summary>
    /// <param name="relationships">The relationships.</param>
    /// <returns>The relationships in written order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>, or holds <see langword="null"/>.</exception>
    public static ImmutableArray<Relationship> Sort(IEnumerable<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        var items = new List<(Relationship Relationship, int Index)>();
        foreach (Relationship relationship in relationships)
        {
            ArgumentNullException.ThrowIfNull(relationship);
            items.Add((relationship, items.Count));
        }

        // The index is the last key, so two relationships with one identifier (not valid) still come out in a fixed order.
        items.Sort(static (left, right) =>
        {
            int result = Compare(left.Relationship.Id, right.Relationship.Id);
            return result != 0 ? result : left.Index.CompareTo(right.Index);
        });

        ImmutableArray<Relationship>.Builder sorted = ImmutableArray.CreateBuilder<Relationship>(items.Count);
        foreach ((Relationship relationship, int _) in items)
        {
            sorted.Add(relationship);
        }

        return sorted.MoveToImmutable();
    }

    /// <summary>Compares two relationship identifiers in the order of SR-PPTX-003.</summary>
    /// <param name="left">The first identifier.</param>
    /// <param name="right">The second identifier.</param>
    /// <returns>A negative number when <paramref name="left"/> is written first, zero when the identifiers are equal, a positive number otherwise.</returns>
    /// <exception cref="ArgumentNullException">An identifier is <see langword="null"/>.</exception>
    public static int Compare(string left, string right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        bool leftNumeric = TryGetSuffixDigits(left, out ReadOnlySpan<char> leftDigits);
        bool rightNumeric = TryGetSuffixDigits(right, out ReadOnlySpan<char> rightDigits);
        if (leftNumeric != rightNumeric)
        {
            return leftNumeric ? -1 : 1;
        }

        if (leftNumeric)
        {
            // Digits without leading zeros compare as numbers: the longer is the larger, and equal lengths compare as text.
            int result = leftDigits.Length.CompareTo(rightDigits.Length);
            if (result == 0)
            {
                result = leftDigits.SequenceCompareTo(rightDigits);
            }

            if (result != 0)
            {
                return result;
            }
        }

        return string.CompareOrdinal(left, right);
    }

    /// <summary>Gets the name of the ZIP item that holds the relationships of a part or of the package.</summary>
    /// <param name="source">The part that owns the relationships, or <see langword="null"/> for the package relationships.</param>
    /// <returns><c>_rels/.rels</c>, or <c>folder/_rels/name.rels</c> without a leading slash.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> is <c>default</c>, or its relationships part would have a name that is too long.</exception>
    public static string GetItemName(PartName? source)
    {
        return GetPartName(source).ToZipItemName();
    }

    /// <summary>Gets the name of the relationships part of a part or of the package.</summary>
    /// <param name="source">The part that owns the relationships, or <see langword="null"/> for the package relationships.</param>
    /// <returns><c>/_rels/.rels</c>, or <c>/folder/_rels/name.rels</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="source"/> is <c>default</c>, or its relationships part would have a name that is too long.</exception>
    public static PartName GetPartName(PartName? source)
    {
        if (source is not { } part)
        {
            return PartName.Parse("/" + PackageRelationshipsItemName);
        }

        if (!part.TryGetRelationshipsPartName(out PartName name))
        {
            throw new ArgumentException("The part has no relationships part: its name is default or too long.", nameof(source));
        }

        return name;
    }

    /// <summary>Gets the text that is written as the target of a relationship (FR-PPTX-070, FR-PPTX-071).</summary>
    /// <param name="relationship">The relationship.</param>
    /// <param name="source">The part that owns the relationship, or <see langword="null"/> for a package relationship.</param>
    /// <returns>The target string as written, with the fragment of an internal target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationship"/> is <see langword="null"/>.</exception>
    public static string GetTarget(Relationship relationship, PartName? source)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        if (relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } target || target == default)
        {
            return relationship.Target;
        }

        string path = (source ?? s_packageRoot).MakeRelative(target);
        return relationship.Fragment is null ? path : string.Concat(path, "#", relationship.Fragment);
    }

    // "rId" followed by one or more decimal digits and nothing else; the digits are returned without their leading zeros.
    private static bool TryGetSuffixDigits(string id, out ReadOnlySpan<char> digits)
    {
        digits = default;
        ReadOnlySpan<char> text = id.AsSpan();
        if (!text.StartsWith("rId", StringComparison.Ordinal) || text.Length == 3)
        {
            return false;
        }

        text = text[3..];
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        digits = text.TrimStart('0');
        return true;
    }
}
