// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>A cell of another workbook as the external-link part caches it.</summary>
internal readonly record struct ExternalCell(int SheetIndex, string Reference, string? Type, string? Value);

/// <summary>What an external-link part says about another workbook (ECMA-376 Part 1 section 18.14). The workbook itself is never opened.</summary>
internal sealed class ExternalLink
{
    /// <summary>Gets a value indicating whether the link is a DDE or OLE link, which no formula can be evaluated against.</summary>
    public bool IsUnsupported { get; set; }

    public List<string> SheetNames { get; } = [];

    /// <summary>Gets the defined names with what they refer to; a name of one sheet has its index.</summary>
    public List<(string Name, string RefersTo, int? Sheet)> Names { get; } = [];

    /// <summary>Gets the sheets that have cached data.</summary>
    public HashSet<int> CachedSheets { get; } = [];

    public List<ExternalCell> Cells { get; } = [];
}

/// <summary>Reads the external-link parts of a workbook (FR-CHM-346). The parts stay as they are in the package.</summary>
internal static class ExternalLinkReader
{
    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true, IgnoreWhitespace = true };

    /// <summary>Reads the link of an index of <c>x:externalReferences</c>.</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <param name="index">The index, from 1.</param>
    /// <param name="maxCells">The most cached cells that are read.</param>
    /// <returns>The link, or <see langword="null"/> when there is none or it cannot be read.</returns>
    public static ExternalLink? Read(WorkbookPackageSource source, int index, int maxCells)
    {
        if (source.Package is not { } package || source.WorkbookPart is not { } workbook || index < 1)
        {
            return null;
        }

        try
        {
            if (FindRelationshipId(workbook, index) is not { } id
                || workbook.Relationships.GetById(id) is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } target }
                || package.GetPart(target) is not { } part)
            {
                return null;
            }

            using Stream stream = part.OpenRead();
            using var reader = XmlReader.Create(stream, s_settings);
            var link = new ExternalLink();
            int sheet = -1;
            while (reader.Read())
            {
                source.Scope.Cancellation.ThrowIfCancellationRequested();
                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "ddeLink" or "oleLink":
                        link.IsUnsupported = true;
                        return link;
                    case "sheetName" when reader.GetAttribute("val") is { } name:
                        link.SheetNames.Add(name);
                        break;
                    case "definedName" when reader.GetAttribute("name") is { } name && reader.GetAttribute("refersTo") is { } refersTo:
                        link.Names.Add((name, refersTo, ReadIndex(reader.GetAttribute("sheetId"))));
                        break;
                    case "sheetData" when ReadIndex(reader.GetAttribute("sheetId")) is { } of:
                        sheet = of;
                        _ = link.CachedSheets.Add(of);
                        break;
                    case "cell" when sheet >= 0 && reader.GetAttribute("r") is { } cell:
                        if (link.Cells.Count >= maxCells)
                        {
                            return null;
                        }

                        link.Cells.Add(new ExternalCell(sheet, cell, reader.GetAttribute("t"), ReadValue(reader)));
                        break;
                }
            }

            return link;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static int? ReadIndex(string? text)
    {
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private static string? ReadValue(XmlReader cell)
    {
        if (cell.IsEmptyElement)
        {
            return null;
        }

        using XmlReader inside = cell.ReadSubtree();
        while (inside.Read())
        {
            if (inside.NodeType == XmlNodeType.Element && inside.LocalName == "v")
            {
                return inside.ReadElementContentAsString();
            }
        }

        return null;
    }

    private static string? FindRelationshipId(OpcPart workbook, int index)
    {
        using Stream stream = workbook.OpenRead();
        using var reader = XmlReader.Create(stream, s_settings);
        int found = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "externalReference" && ++found == index)
            {
                for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
                {
                    if (reader.LocalName == "id" && reader.NamespaceURI.Length > 0)
                    {
                        return reader.Value;
                    }
                }

                return null;
            }
        }

        return null;
    }
}
