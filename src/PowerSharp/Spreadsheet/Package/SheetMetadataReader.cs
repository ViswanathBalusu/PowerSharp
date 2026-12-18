// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Which cell-metadata blocks of <c>/xl/metadata.xml</c> mark the anchor of a dynamic array (spec 16 section 5.13.9, SR-CHM-128): the blocks whose
/// record points at a block of the <c>XLDAPR</c> future metadata that holds <c>xda:dynamicArrayProperties@fDynamic="1"</c>.
/// </summary>
internal sealed class DynamicArrayMetadata
{
    private readonly HashSet<int> _dynamicBlocks;

    internal DynamicArrayMetadata(HashSet<int> dynamicBlocks)
    {
        _dynamicBlocks = dynamicBlocks;
    }

    /// <summary>Gets the metadata of a workbook that has no metadata part: no cell is the anchor of a dynamic array.</summary>
    internal static DynamicArrayMetadata None => new([]);

    /// <summary>Tells whether a <c>c@cm</c> value names dynamic-array metadata.</summary>
    /// <param name="cellMetadataIndex">The one-based index into <c>x:cellMetadata</c>.</param>
    /// <returns><see langword="true"/> when the block is a dynamic-array block.</returns>
    internal bool IsDynamicArray(int cellMetadataIndex)
    {
        return _dynamicBlocks.Contains(cellMetadataIndex);
    }
}

/// <summary>
/// Reads the sheet metadata part (<c>x:metadata</c>, [MS-XLSX]) for the one fact that the cell reader needs: which <c>c@cm</c> values are
/// dynamic-array anchors. Everything else in the part is preserved by the writer from the original and is not read here. A part that cannot be
/// read leaves no cell a dynamic-array anchor; the array formulas that name it stay legacy arrays with their <c>cm</c> kept.
/// </summary>
internal static class SheetMetadataReader
{
    private const string SheetMetadataType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "sheetMetadata";
    private const string DynamicArrayNamespace = "http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray";
    private const string DynamicArrayTypeName = "XLDAPR";

    /// <summary>Finds and reads the metadata part of a workbook.</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <returns>The metadata; <see cref="DynamicArrayMetadata.None"/> when the workbook has no part or it cannot be read.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is longer than the XML limit.</exception>
    internal static DynamicArrayMetadata Load(WorkbookPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        OpcPart? part = FindPart(source);
        if (part is null)
        {
            return DynamicArrayMetadata.None;
        }

        string partName = part.Name.Value;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, partName));
            return Read(reader);
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(source.Scope.Diagnostics, partName, null, "/x:metadata", "metadata");
            return DynamicArrayMetadata.None;
        }
    }

    /// <summary>Reads the metadata part.</summary>
    /// <param name="reader">The reader, positioned before the first node and presenting Transitional namespaces.</param>
    /// <returns>The metadata.</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static DynamicArrayMetadata Read(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var dynamicBlocks = new HashSet<int>();
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "metadata" || reader.NamespaceURI != SpreadsheetXml.Main || reader.IsEmptyElement)
        {
            return new DynamicArrayMetadata(dynamicBlocks);
        }

        var typeNames = new List<string>();
        var futureBlocks = new Dictionary<string, List<bool>>(StringComparer.Ordinal);
        var cellBlocks = new List<(int Type, int Value)?>();
        int rootDepth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, rootDepth))
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != SpreadsheetXml.Main)
            {
                if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    reader.Read();
                }

                continue;
            }

            switch (reader.LocalName)
            {
                case "metadataTypes":
                    ReadTypes(reader, typeNames);
                    break;
                case "futureMetadata":
                    ReadFutureMetadata(reader, futureBlocks);
                    break;
                case "cellMetadata":
                    ReadCellMetadata(reader, cellBlocks);
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        for (int i = 0; i < cellBlocks.Count; i++)
        {
            if (cellBlocks[i] is not { } record)
            {
                continue;
            }

            // The type of the record is a one-based index into the metadata types; its value is a zero-based index into the future-metadata blocks of that type.
            if (record.Type >= 1
                && record.Type <= typeNames.Count
                && string.Equals(typeNames[record.Type - 1], DynamicArrayTypeName, StringComparison.Ordinal)
                && futureBlocks.TryGetValue(DynamicArrayTypeName, out List<bool>? blocks)
                && record.Value >= 0
                && record.Value < blocks.Count
                && blocks[record.Value])
            {
                dynamicBlocks.Add(i + 1);
            }
        }

        return new DynamicArrayMetadata(dynamicBlocks);
    }

    private static void ReadTypes(XmlReader reader, List<string> names)
    {
        ForEachChild(reader, "metadataType", () => names.Add(reader.GetAttribute("name") ?? string.Empty));
    }

    private static void ReadFutureMetadata(XmlReader reader, Dictionary<string, List<bool>> futureBlocks)
    {
        string name = reader.GetAttribute("name") ?? string.Empty;
        var blocks = new List<bool>();
        if (!futureBlocks.TryAdd(name, blocks))
        {
            blocks = futureBlocks[name];
        }

        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "bk")
            {
                blocks.Add(ReadFutureBlock(reader));
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
    }

    // One x:bk of a future-metadata type: dynamic when any element inside it is xda:dynamicArrayProperties with fDynamic true.
    private static bool ReadFutureBlock(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return false;
        }

        bool dynamic = false;
        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.NamespaceURI == DynamicArrayNamespace
                && reader.LocalName == "dynamicArrayProperties")
            {
                string? flag = reader.GetAttribute("fDynamic");
                dynamic |= flag is "1" or "true";
            }

            // Descend: the properties sit in x:extLst/x:ext.
            reader.Read();
        }

        reader.Read();
        return dynamic;
    }

    private static void ReadCellMetadata(XmlReader reader, List<(int Type, int Value)?> blocks)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "bk")
            {
                blocks.Add(ReadCellBlock(reader));
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
    }

    // One x:bk of x:cellMetadata: the first x:rc that has numeric t and v.
    private static (int Type, int Value)? ReadCellBlock(XmlReader reader)
    {
        (int Type, int Value)? first = null;
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return first;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "rc")
            {
                if (first is null
                    && int.TryParse(reader.GetAttribute("t"), NumberStyles.None, CultureInfo.InvariantCulture, out int type)
                    && int.TryParse(reader.GetAttribute("v"), NumberStyles.None, CultureInfo.InvariantCulture, out int value))
                {
                    first = (type, value);
                }

                reader.Skip();
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
        return first;
    }

    private static void ForEachChild(XmlReader reader, string localName, Action action)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return;
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == localName)
            {
                action();
                reader.Skip();
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                reader.Skip();
            }
            else
            {
                reader.Read();
            }
        }

        reader.Read();
    }

    private static OpcPart? FindPart(WorkbookPackageSource source)
    {
        if (source.Package is null || source.WorkbookPart is null)
        {
            return null;
        }

        foreach (Relationship relationship in source.WorkbookPart.Relationships.GetByType(SheetMetadataType))
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
            {
                return source.Package.GetPart(target);
            }
        }

        return null;
    }
}
