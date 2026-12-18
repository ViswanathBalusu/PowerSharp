// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Writes the sheet metadata of dynamic arrays (<c>/xl/metadata.xml</c>, [MS-XLSX] 2.6, spec 16 SR-CHM-128, section 5.13.9): the <c>XLDAPR</c>
/// metadata type, a future-metadata block with <c>xda:dynamicArrayProperties@fDynamic="1"</c> and one cell-metadata block that names them, whose
/// one-based index each dynamic-array anchor carries as <c>c@cm</c>.
/// </summary>
/// <remarks>
/// <para>
/// A part that holds such a cell-metadata block already is used as it is. A part without one gets the missing pieces added in schema order, and
/// everything else of the part (value metadata, other metadata types, MDX metadata, extensions) stays. A workbook without the part gets a new one.
/// The writer works on the part as a tree in Transitional namespaces; the caller writes the tree, in Strict form for a Strict workbook.
/// </para>
/// </remarks>
internal sealed class MetadataWriter
{
    /// <summary>The name of the dynamic-array metadata type.</summary>
    internal const string DynamicArrayType = "XLDAPR";

    /// <summary>The namespace of <c>xda:dynamicArrayProperties</c>.</summary>
    internal const string DynamicArrayNamespace = "http://schemas.microsoft.com/office/spreadsheetml/2017/dynamicarray";

    /// <summary>The URI of the extension that holds the dynamic-array properties.</summary>
    internal const string DynamicArrayExtensionUri = "{bdbb8cdc-fa1e-496e-a857-3c3f30c029c3}";

    private static readonly string[] s_typeFlags =
        ["copy", "pasteAll", "pasteValues", "merge", "splitFirst", "rowColShift", "clearFormats", "clearComments", "assign", "coerce", "cellMeta"];

    // The children of x:metadata in schema order (ECMA-376-1:2016 §18.9, CT_Metadata).
    private static readonly string[] s_order = ["metadataTypes", "metadataStrings", "mdxMetadata", "futureMetadata", "cellMetadata", "valueMetadata", "extLst"];

    private readonly XElement _root;
    private int? _blockIndex;

    /// <summary>Initializes a writer over a loaded part, or over a new part when <paramref name="root"/> is <see langword="null"/>.</summary>
    /// <param name="root">The <c>x:metadata</c> element of the part, in Transitional namespaces, or <see langword="null"/>.</param>
    internal MetadataWriter(XElement? root)
    {
        IsNew = root is null;
        _root = root ?? new XElement(
            Name("metadata"),
            new XAttribute("xmlns", SpreadsheetXml.Main),
            new XAttribute(XNamespace.Xmlns + "xda", DynamicArrayNamespace));
    }

    /// <summary>Gets a value indicating whether the part is new.</summary>
    internal bool IsNew { get; }

    /// <summary>Gets a value indicating whether the part changed and must be written.</summary>
    internal bool IsChanged { get; private set; }

    /// <summary>Gets the <c>x:metadata</c> element.</summary>
    internal XElement Root => _root;

    /// <summary>Gets the one-based index of the cell-metadata block that marks a dynamic-array anchor, adding the block when there is none.</summary>
    /// <returns>The value of <c>c@cm</c> for an anchor.</returns>
    internal int GetDynamicArrayBlock()
    {
        return _blockIndex ??= FindOrAddBlock();
    }

    private static XName Name(string localName)
    {
        return XName.Get(localName, SpreadsheetXml.Main);
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static bool IsDynamicBlock(XElement block)
    {
        return block.Descendants(XName.Get("dynamicArrayProperties", DynamicArrayNamespace))
            .Any(properties => (string?)properties.Attribute("fDynamic") is "1" or "true");
    }

    private int FindOrAddBlock()
    {
        // The metadata type, by its one-based position.
        XElement types = Child("metadataTypes");
        XElement[] typeList = [.. types.Elements(Name("metadataType"))];
        int typeIndex = Array.FindIndex(typeList, type => (string?)type.Attribute("name") == DynamicArrayType) + 1;
        if (typeIndex == 0)
        {
            var type = new XElement(Name("metadataType"), new XAttribute("name", DynamicArrayType), new XAttribute("minSupportedVersion", "120000"));
            foreach (string flag in s_typeFlags)
            {
                type.Add(new XAttribute(flag, "1"));
            }

            types.Add(type);
            types.SetAttributeValue("count", Text(typeList.Length + 1));
            typeIndex = typeList.Length + 1;
            IsChanged = true;
        }

        // The future-metadata block with fDynamic="1", by its zero-based position among the blocks of the type.
        XElement? future = _root.Elements(Name("futureMetadata")).FirstOrDefault(element => (string?)element.Attribute("name") == DynamicArrayType);
        if (future is null)
        {
            future = new XElement(Name("futureMetadata"), new XAttribute("name", DynamicArrayType), new XAttribute("count", "0"));
            Insert(future);
        }

        XElement[] blocks = [.. future.Elements(Name("bk"))];
        int futureIndex = Array.FindIndex(blocks, IsDynamicBlock);
        if (futureIndex < 0)
        {
            XNamespace xda = DynamicArrayNamespace;
            var block = new XElement(
                Name("bk"),
                new XElement(
                    Name("extLst"),
                    new XElement(
                        Name("ext"),
                        new XAttribute("uri", DynamicArrayExtensionUri),
                        new XAttribute(XNamespace.Xmlns + "xda", DynamicArrayNamespace),
                        new XElement(xda + "dynamicArrayProperties", new XAttribute("fDynamic", "1"), new XAttribute("fCollapsed", "0")))));
            if (blocks.Length > 0)
            {
                blocks[^1].AddAfterSelf(block);
            }
            else
            {
                future.AddFirst(block);
            }

            futureIndex = blocks.Length;
            future.SetAttributeValue("count", Text(blocks.Length + 1));
            IsChanged = true;
        }

        // The cell-metadata block that names the type and the future block.
        XElement cells = Child("cellMetadata");
        XElement[] cellBlocks = [.. cells.Elements(Name("bk"))];
        for (int i = 0; i < cellBlocks.Length; i++)
        {
            XElement[] records = [.. cellBlocks[i].Elements(Name("rc"))];
            if (records.Length == 1 && (string?)records[0].Attribute("t") == Text(typeIndex) && (string?)records[0].Attribute("v") == Text(futureIndex))
            {
                return i + 1;
            }
        }

        cells.Add(new XElement(Name("bk"), new XElement(Name("rc"), new XAttribute("t", Text(typeIndex)), new XAttribute("v", Text(futureIndex)))));
        cells.SetAttributeValue("count", Text(cellBlocks.Length + 1));
        IsChanged = true;
        return cellBlocks.Length + 1;
    }

    // The first child with the name, added in schema order when there is none.
    private XElement Child(string localName)
    {
        if (_root.Element(Name(localName)) is { } existing)
        {
            return existing;
        }

        var child = new XElement(Name(localName), new XAttribute("count", "0"));
        Insert(child);
        IsChanged = true;
        return child;
    }

    // Inserts a child before the first child that comes after it in schema order; children that are not in the schema stay where they are.
    private void Insert(XElement child)
    {
        int rank = Array.IndexOf(s_order, child.Name.LocalName);
        foreach (XElement existing in _root.Elements())
        {
            int other = existing.Name.Namespace == SpreadsheetXml.Main ? Array.IndexOf(s_order, existing.Name.LocalName) : -1;
            if (other > rank)
            {
                existing.AddBeforeSelf(child);
                return;
            }
        }

        _root.Add(child);
    }
}
