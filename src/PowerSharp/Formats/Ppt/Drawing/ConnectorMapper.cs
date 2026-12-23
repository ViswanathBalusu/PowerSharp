// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>Glues the connectors of a drawing by the rules of its solver container (FR-PPT-136, T22.08.05).</summary>
internal static class ConnectorMapper
{
    private const int ConnectorRuleLength = 24;
    private const uint NoSite = uint.MaxValue;

    /// <summary>
    /// Reads the rules of an <c>OfficeArtSolverContainer</c>. Every <c>OfficeArtFConnectorRule</c> sets the ends of its connector: <c>spidA</c>
    /// with <c>cptiA</c> is the start, <c>spidB</c> with <c>cptiB</c> the end. Arc rules, callout rules and unknown records are preserved on the
    /// tree of the page.
    /// </summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="solver">The container.</param>
    /// <param name="shapes">The shapes of the drawing by the identifier in the file.</param>
    /// <param name="tree">The tree that keeps the other rules.</param>
    /// <param name="reporter">Receives PS0908-class reports about ends whose shape does not exist.</param>
    internal static void Apply(RecordReader reader, in RecordEntry solver, IReadOnlyDictionary<uint, Shape> shapes, ShapeTree tree, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(shapes);
        ArgumentNullException.ThrowIfNull(tree);
        Span<byte> bytes = stackalloc byte[ConnectorRuleLength];
        foreach (RecordEntry rule in reader.Children(solver))
        {
            if ((RecordType)rule.Header.Type != RecordType.OfficeArtFConnectorRule)
            {
                PreservedRecords.Add(tree, reader, rule);
                continue;
            }

            if (!reader.TryGetBody(rule, ConnectorRuleLength, out ReadOnlySequence<byte> body))
            {
                continue;
            }

            body.Slice(0, ConnectorRuleLength).CopyTo(bytes);
            if (!shapes.TryGetValue(Field(bytes, 3), out Shape? shape) || shape is not Connector connector)
            {
                continue;
            }

            connector.SetEndsAsRead(
                GetEnd(Field(bytes, 1), Field(bytes, 4), shapes, rule, reporter),
                GetEnd(Field(bytes, 2), Field(bytes, 5), shapes, rule, reporter));
        }
    }

    // An end without a shape is free. An end whose shape is not in the drawing is freed too, and reported.
    private static ConnectionEnd? GetEnd(uint shapeId, uint site, IReadOnlyDictionary<uint, Shape> shapes, in RecordEntry rule, DiagnosticsReporter reporter)
    {
        if (shapeId == 0 || site == NoSite)
        {
            return null;
        }

        if (site > int.MaxValue || !shapes.TryGetValue(shapeId, out Shape? target))
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.ConnectorEndReferencesMissingShape, rule.Offset, "OfficeArtFConnectorRule");
            return null;
        }

        return new ConnectionEnd(target.Id, (int)site);
    }

    private static uint Field(ReadOnlySpan<byte> bytes, int index)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(bytes[(index * sizeof(uint))..]);
    }
}

/// <summary>Keeps records of the drawing that the model has no place for as preserved PPT data (FR-PPT-149, FR-PPT-154).</summary>
internal static class PreservedRecords
{
    /// <summary>The name of the payload that holds the properties of a shape that the model does not hold.</summary>
    internal const string UnmappedPropertiesName = "OfficeArtFOPT.unmapped";

    /// <summary>Adds a record with its header to the preserved content of a node.</summary>
    /// <param name="node">The node that the record belongs to.</param>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="record">The record; a length that overran the parent is clamped to the bytes that exist.</param>
    internal static void Add(ModelNode node, RecordReader reader, in RecordEntry record)
    {
        byte[] bytes = new byte[RecordHeader.Size + (int)record.BodyLength];
        reader.Tail(record.Offset).Slice(0, bytes.Length).CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)record.BodyLength);
        string name = RecordTypeTable.TryGet(record.Header.Type, out RecordTypeInfo info)
            ? info.GetName()
            : "RT_Unknown_" + record.Header.Type.ToString("X4", System.Globalization.CultureInfo.InvariantCulture);
        node.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, name, bytes));
    }

    /// <summary>Adds the properties of a shape that the model does not hold (FR-PPT-154).</summary>
    /// <param name="node">The shape.</param>
    /// <param name="properties">The properties of the shape.</param>
    internal static void AddUnmapped(ModelNode node, OfficeArtProperties properties)
    {
        byte[] bytes = properties.EncodeUnmapped();
        if (bytes.Length > 0)
        {
            node.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, UnmappedPropertiesName, bytes));
        }
    }
}
