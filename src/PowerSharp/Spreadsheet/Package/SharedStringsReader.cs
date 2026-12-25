// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>One run of a rich string: its text, with <c>_xHHHH_</c> decoded, and its run properties as XML.</summary>
/// <param name="Text">The text of the run.</param>
/// <param name="PropertiesXml">The <c>x:rPr</c> element as XML text (Transitional namespaces), or <see langword="null"/> when the run has none; kept for the writer (SR-CHM-125).</param>
internal sealed record SharedStringRun(string Text, string? PropertiesXml);

/// <summary>
/// One <c>x:si</c> of the shared strings, or the <c>x:is</c> of an inline string (spec 16 section 5.13.6): the text that the cell shows and, for a
/// rich string, the runs that make it, so that an unchanged string is written back as it was read.
/// </summary>
internal sealed class SharedStringEntry
{
    /// <summary>Initializes a plain entry.</summary>
    /// <param name="text">The text.</param>
    internal SharedStringEntry(string text)
        : this(text, null, null)
    {
    }

    /// <summary>Initializes an entry.</summary>
    /// <param name="text">The text, which is the concatenated text of the runs for a rich string.</param>
    /// <param name="runs">The runs, or <see langword="null"/> for a plain string.</param>
    /// <param name="phoneticXml">The <c>x:rPh</c> and <c>x:phoneticPr</c> elements as XML text, or <see langword="null"/> when there are none; they are not part of the value.</param>
    internal SharedStringEntry(string text, IReadOnlyList<SharedStringRun>? runs, IReadOnlyList<string>? phoneticXml)
    {
        Text = text;
        Runs = runs;
        PhoneticXml = phoneticXml;
    }

    /// <summary>Gets the text that the cell holds.</summary>
    internal string Text { get; }

    /// <summary>Gets the runs of a rich string in order, or <see langword="null"/> for a string that has no <c>x:r</c> element.</summary>
    internal IReadOnlyList<SharedStringRun>? Runs { get; }

    /// <summary>Gets the phonetic elements as XML text in order, or <see langword="null"/>. They are preserved and never part of the value.</summary>
    internal IReadOnlyList<string>? PhoneticXml { get; }

    /// <summary>Gets a value that tells whether the string has runs.</summary>
    internal bool IsRich => Runs is not null;
}

/// <summary>The shared strings of a workbook in the order of the part, so that a cell can name an entry by its index.</summary>
internal sealed class SharedStringTable
{
    private readonly List<SharedStringEntry> _entries;

    /// <summary>Initializes a table.</summary>
    /// <param name="entries">The entries in order.</param>
    internal SharedStringTable(List<SharedStringEntry> entries)
    {
        _entries = entries;
        Entries = new ReadOnlyCollection<SharedStringEntry>(entries);
    }

    /// <summary>Gets the empty table of a workbook that has no shared-strings part.</summary>
    internal static SharedStringTable Empty => new([]);

    /// <summary>Gets the entries in the order of the part.</summary>
    internal IReadOnlyList<SharedStringEntry> Entries { get; }

    /// <summary>Gets the number of entries.</summary>
    internal int Count => _entries.Count;
}

/// <summary>
/// Reads the shared strings (<c>x:sst</c>, ECMA-376-1:2016 section 18.4) with a forward-only reader (spec 16 FR-CHM-272, section 5.13.6) and the
/// text items that inline strings share with them. The part is read when a cell first names a shared string.
/// </summary>
/// <remarks>
/// The text of an item is its <c>x:t</c>, or the concatenated <c>x:t</c> of its runs; phonetic runs (<c>x:rPh</c>) are never part of it.
/// <c>xml:space="preserve"</c> is honoured and <c>_xHHHH_</c> is decoded. A part that is not well-formed or has the wrong root is reported with
/// PS1607 and reads as empty, so that the cells that name its entries load as empty cells.
/// </remarks>
internal static class SharedStringsReader
{
    private const string SharedStringsType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "sharedStrings";
    private const string RootPath = "/x:sst";

    /// <summary>Finds and reads the shared-strings part of a workbook.</summary>
    /// <param name="source">The package of the workbook.</param>
    /// <returns>The table; empty when the workbook has no such part or the part is damaged (PS1607).</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is longer than the XML limit.</exception>
    internal static SharedStringTable Load(WorkbookPackageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        OpcPart? part = FindPart(source);
        if (part is null)
        {
            return SharedStringTable.Empty;
        }

        string partName = part.Name.Value;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, source.Scope, partName));
            SharedStringTable? table = Read(reader, count => CheckCount(source, count, partName));
            if (table is not null)
            {
                return table;
            }
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            // Reported below.
        }

        SpreadsheetXml.Corrupt(source.Scope.Diagnostics, partName, null, RootPath, "sst");
        return SharedStringTable.Empty;
    }

    /// <summary>Reads the shared-strings part.</summary>
    /// <param name="reader">The reader, positioned before the first node and presenting Transitional namespaces.</param>
    /// <param name="counted">Is told the number of entries after each one, to end the read at a limit; <see langword="null"/> for none.</param>
    /// <returns>The table, or <see langword="null"/> when the root element is not <c>x:sst</c>.</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static SharedStringTable? Read(XmlReader reader, Action<int>? counted = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "sst" || reader.NamespaceURI != SpreadsheetXml.Main)
        {
            return null;
        }

        var entries = new List<SharedStringEntry>();
        if (reader.IsEmptyElement)
        {
            return new SharedStringTable(entries);
        }

        int depth = reader.Depth;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "si")
            {
                entries.Add(ReadItem(reader));
                counted?.Invoke(entries.Count);
            }
            else
            {
                reader.Skip();
            }
        }

        return new SharedStringTable(entries);
    }

    /// <summary>Reads one text item, an <c>x:si</c> or an <c>x:is</c>, and consumes its end tag.</summary>
    /// <param name="reader">The reader, on the element.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="XmlException">The part is not well-formed XML.</exception>
    internal static SharedStringEntry ReadItem(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return new SharedStringEntry(string.Empty);
        }

        int depth = reader.Depth;
        string? plain = null;
        List<SharedStringRun>? runs = null;
        List<string>? phonetic = null;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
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
                case "t":
                    plain = SpreadsheetXml.DecodeEscapes(SpreadsheetXml.ReadText(reader));
                    break;
                case "r":
                    runs ??= [];
                    runs.Add(ReadRun(reader));
                    break;
                case "rPh":
                case "phoneticPr":
                    phonetic ??= [];
                    phonetic.Add(reader.ReadOuterXml());
                    break;
                default:
                    reader.Skip();
                    break;
            }
        }

        reader.Read();
        if (runs is null)
        {
            return new SharedStringEntry(plain ?? string.Empty, null, phonetic);
        }

        var text = new StringBuilder();
        foreach (SharedStringRun run in runs)
        {
            text.Append(run.Text);
        }

        return new SharedStringEntry(text.ToString(), runs, phonetic);
    }

    private static SharedStringRun ReadRun(XmlReader reader)
    {
        if (reader.IsEmptyElement)
        {
            reader.Read();
            return new SharedStringRun(string.Empty, null);
        }

        int depth = reader.Depth;
        string text = string.Empty;
        string? properties = null;
        reader.Read();
        while (!SpreadsheetXml.AtEnd(reader, depth))
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "t")
            {
                text = SpreadsheetXml.DecodeEscapes(SpreadsheetXml.ReadText(reader));
            }
            else if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "rPr")
            {
                properties = reader.ReadOuterXml();
            }
            else
            {
                reader.Skip();
            }
        }

        reader.Read();
        return new SharedStringRun(text, properties);
    }

    private static void CheckCount(WorkbookPackageSource source, int count, string partName)
    {
        if (source.SharedStringLimit is { } limit && count > limit.Value)
        {
            source.Scope.Diagnostics.ThrowLimitExceeded(limit.Id, limit.Value, count, new DiagnosticLocation(PartName: partName));
        }
    }

    private static OpcPart? FindPart(WorkbookPackageSource source)
    {
        if (source.Package is null || source.WorkbookPart is null)
        {
            return null;
        }

        foreach (Relationship relationship in source.WorkbookPart.Relationships.GetByType(SharedStringsType))
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target)
            {
                return source.Package.GetPart(target);
            }
        }

        return null;
    }
}
