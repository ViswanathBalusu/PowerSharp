// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Writes a <see cref="RelationshipCollection"/> as a relationships part (ECMA-376-2:2021 clause 9.3, FR-PKG-160, FR-PKG-161, SR-PKG-004).
/// </summary>
/// <remarks>
/// The output is the deterministic XML of <see cref="SafeXml.CreateWriter(Stream, SafeXmlWriterOptions)"/>: UTF-8 without a byte order mark, the
/// standalone declaration, no indentation. The relationships are written in collection order; each is a <c>Relationship</c> element with the
/// attributes <c>Id</c>, <c>Type</c>, <c>Target</c> and, for an external target only, <c>TargetMode="External"</c>. Targets and types are
/// written exactly as the collection holds them, so a part that was read and not changed keeps its targets, dangling ones included. The order
/// that a format wants (for example ascending identifiers, SR-PPTX-003) is the order of the collection; the writer does not sort.
/// </remarks>
public static class RelationshipsWriter
{
    /// <summary>
    /// Writes the relationships part of a collection, or nothing when the collection is empty: a part without relationships has no
    /// relationships part (FR-PKG-161). The caller writes the part <c>/_rels/.rels</c> for a package that has package relationships, and the
    /// part named by <see cref="PartName.GetRelationshipsPartName"/> for each part that has relationships.
    /// </summary>
    /// <param name="relationships">The relationships to write.</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <returns><see langword="true"/> when a part was written; <see langword="false"/> when the collection is empty and the part is not to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written, or a value has a character that XML forbids.</exception>
    public static bool Write(RelationshipCollection relationships, Stream output)
    {
        return Write(relationships, output, ConformanceClass.Transitional);
    }

    /// <summary>
    /// Writes the relationships part of a collection in a conformance class (FR-PKG-304): for <see cref="ConformanceClass.Strict"/>, each
    /// relationship type of the Office document vocabulary is written as its Strict counterpart (<see cref="OoxmlNamespaces.ToStrictRelationshipType"/>);
    /// the types of the OPC itself, targets and everything else are written as the collection holds them (FR-PKG-302). With
    /// <see cref="ConformanceClass.Transitional"/> the types are written as they are, as <see cref="Write(RelationshipCollection, Stream)"/> does.
    /// </summary>
    /// <param name="relationships">The relationships to write.</param>
    /// <param name="output">The stream that receives the part. The method does not close it.</param>
    /// <param name="conformance">The conformance class to write.</param>
    /// <returns><see langword="true"/> when a part was written; <see langword="false"/> when the collection is empty and the part is not to be written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> or <paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written, or a value has a character that XML forbids.</exception>
    public static bool Write(RelationshipCollection relationships, Stream output, ConformanceClass conformance)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ArgumentNullException.ThrowIfNull(output);
        _ = ConformanceDetector.GetValueSyntax(conformance);
        bool strict = conformance == ConformanceClass.Strict;
        if (relationships.Count == 0)
        {
            return false;
        }

        using XmlWriter writer = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        writer.WriteStartElement("Relationships", RelationshipsReader.Namespace);
        foreach (Relationship relationship in relationships)
        {
            writer.WriteStartElement("Relationship", RelationshipsReader.Namespace);
            writer.WriteAttributeString("Id", relationship.Id);
            writer.WriteAttributeString("Type", strict ? OoxmlNamespaces.ToStrictRelationshipType(relationship.Type) : relationship.Type);
            writer.WriteAttributeString("Target", relationship.Target);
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
}
