// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// The shared strings that a written workbook names (<c>x:sst</c>, spec 16 SR-CHM-125, section 5.13.6): the entries of the source part in their
/// order, rich runs included, then the new strings in order of first use, and the number of cells that name an entry.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order of first use.</b> The worksheet writers call <see cref="Add(string, int)"/> for every text constant they write, worksheets in workbook
/// order, then rows, then columns, so a new string gets the next index the first time it is met (FR-CHM-282). A text that equals a plain source entry
/// (one without runs or phonetic text) reuses it; a cell whose text still comes from the entry it was read from keeps that entry, runs and all. An
/// inline string that is written as a shared string (SR-CHM-123) keeps its runs.
/// </para>
/// <para>
/// <b>Writing.</b> A new workbook, and an edited one without a shared-strings part, gets a part written from the entries (<see cref="Write"/>).
/// An edited workbook with a part gets it rewritten (<see cref="Rewrite"/>): the source entries and everything else of the part are copied as they
/// are, the new entries are appended after the last <c>x:si</c>, and <c>count</c> and <c>uniqueCount</c> are written again. Each <c>x:t</c> carries
/// <c>xml:space="preserve"</c> when the text has leading or trailing white space or a line break, and characters that XML 1.0 does not allow, and
/// <c>_x</c> sequences that would read as escapes, are written as <c>_xHHHH_</c> escapes (ECMA-376-1:2016, simple type <c>ST_Xstring</c>).
/// </para>
/// </remarks>
internal sealed class SharedStringsWriter
{
    private readonly Dictionary<string, int> _indexes = new(StringComparer.Ordinal);
    private readonly List<NewEntry> _newEntries = [];
    private readonly IReadOnlyList<SharedStringEntry> _sourceEntries;
    private int _references;

    /// <summary>Initializes the shared strings of a workbook without a source part.</summary>
    internal SharedStringsWriter()
        : this(SharedStringTable.Empty)
    {
    }

    /// <summary>Initializes the shared strings of an edited workbook.</summary>
    /// <param name="source">The entries of the source part, which keep their indexes.</param>
    internal SharedStringsWriter(SharedStringTable source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _sourceEntries = source.Entries;
        for (int i = 0; i < _sourceEntries.Count; i++)
        {
            SharedStringEntry entry = _sourceEntries[i];
            if (!entry.IsRich && entry.PhoneticXml is null)
            {
                _ = _indexes.TryAdd(entry.Text, i);
            }
        }
    }

    /// <summary>Gets the number of entries that were appended.</summary>
    internal int NewCount => _newEntries.Count;

    /// <summary>Gets the number of cell references counted so far: the <c>count</c> of the part.</summary>
    internal int References => _references;

    /// <summary>Gets the number of entries: the <c>uniqueCount</c> of the part.</summary>
    internal int UniqueCount => _sourceEntries.Count + _newEntries.Count;

    /// <summary>Adds a reference to a text and returns the index of its entry, which is new for a text that no entry holds yet.</summary>
    /// <param name="text">The text.</param>
    /// <param name="sourceIndexPlusOne">One more than the index of the source entry that the cell's text was read from, or 0.</param>
    /// <returns>The zero-based index of the entry.</returns>
    internal int Add(string text, int sourceIndexPlusOne = 0)
    {
        ArgumentNullException.ThrowIfNull(text);
        _references++;
        int sourceIndex = sourceIndexPlusOne - 1;
        if (sourceIndex >= 0 && sourceIndex < _sourceEntries.Count && string.Equals(_sourceEntries[sourceIndex].Text, text, StringComparison.Ordinal))
        {
            return sourceIndex;
        }

        if (_indexes.TryGetValue(text, out int index))
        {
            return index;
        }

        index = UniqueCount;
        _newEntries.Add(new NewEntry(text, null));
        _indexes.Add(text, index);
        return index;
    }

    /// <summary>
    /// Adds a reference to an inline string (<c>x:is</c>) that is written as a shared string (SR-CHM-123). A plain one is a text like any other; one
    /// with runs or phonetic text becomes an entry of its own whose children are those of <paramref name="inline"/>.
    /// </summary>
    /// <param name="inline">The <c>x:is</c> element, in Transitional namespaces.</param>
    /// <param name="text">The text of the item.</param>
    /// <returns>The zero-based index of the entry.</returns>
    internal int AddInline(XElement inline, string text)
    {
        ArgumentNullException.ThrowIfNull(inline);
        ArgumentNullException.ThrowIfNull(text);
        bool plain = true;
        foreach (XElement child in inline.Elements())
        {
            if (child.Name != XName.Get("t", SpreadsheetXml.Main))
            {
                plain = false;
                break;
            }
        }

        if (plain)
        {
            return Add(text);
        }

        _references++;
        _newEntries.Add(new NewEntry(text, inline));
        return UniqueCount - 1;
    }

    /// <summary>Counts a reference to an entry that a copied cell names by index.</summary>
    internal void CountReference()
    {
        _references++;
    }

    /// <summary>Counts the references of a worksheet that is not rewritten.</summary>
    /// <param name="count">The number of its cells with <c>t="s"</c>.</param>
    internal void CountReferences(int count)
    {
        _references += count;
    }

    /// <summary>
    /// Writes the part of a workbook that has no source part: <c>count</c> and <c>uniqueCount</c>, then one <c>x:si</c> for each entry in order.
    /// </summary>
    /// <param name="writer">The writer, at the start of the document.</param>
    internal void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        WorkbookPackageWriter.StartRoot(writer, "sst", withRelationships: false);
        writer.WriteAttributeString("count", Text(_references));
        writer.WriteAttributeString("uniqueCount", Text(UniqueCount));
        foreach (SharedStringEntry entry in _sourceEntries)
        {
            writer.WriteStartElement("si", SpreadsheetXml.Main);
            WriteText(writer, entry.Text);
            writer.WriteEndElement();
        }

        AppendNew(writer);
        writer.WriteEndElement();
    }

    /// <summary>
    /// Rewrites the source part: everything is copied as it is, except the <c>count</c> and <c>uniqueCount</c> of the root, which are written
    /// again, and the new entries, which follow the last <c>x:si</c> (before <c>x:extLst</c>).
    /// </summary>
    /// <param name="original">The bytes of the source part.</param>
    /// <param name="writer">The writer of the new part, at the start of the document.</param>
    /// <param name="scope">The operation, whose XML limits apply to the read.</param>
    /// <param name="partName">The part name, for the location of a limit failure.</param>
    /// <exception cref="XmlException">The source part is not well-formed.</exception>
    internal void Rewrite(Stream original, XmlWriter writer, OperationScope scope, string partName)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(writer);
        using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(original, SafeXmlReaderOptions.Default, scope, partName));
        _ = reader.MoveToContent();
        XmlCopy.WriteStartElement(writer, reader, static name => name is "count" or "uniqueCount");
        writer.WriteAttributeString("count", Text(_references));
        writer.WriteAttributeString("uniqueCount", Text(UniqueCount));
        bool appended = false;
        XmlCopy.CopyChildren(reader, writer, () =>
        {
            if (!appended && XmlCopy.IsMain(reader, "extLst"))
            {
                AppendNew(writer);
                appended = true;
            }

            return false;
        });

        if (!appended)
        {
            AppendNew(writer);
        }

        writer.WriteEndElement();
    }

    /// <summary>Reads the <c>count</c> of a source part.</summary>
    /// <param name="original">The bytes of the source part.</param>
    /// <param name="scope">The operation, whose XML limits apply to the read.</param>
    /// <param name="partName">The part name.</param>
    /// <returns>The count as written, or <see langword="null"/> when it is missing or not a number.</returns>
    /// <exception cref="XmlException">The source part is not well-formed.</exception>
    internal static int? ReadCount(Stream original, OperationScope scope, string partName)
    {
        using XmlReader reader = SafeXml.CreateReader(original, SafeXmlReaderOptions.Default, scope, partName);
        _ = reader.MoveToContent();
        return int.TryParse(reader.GetAttribute("count"), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ? count : null;
    }

    private static void WriteText(XmlWriter writer, string text)
    {
        writer.WriteStartElement("t", SpreadsheetXml.Main);
        if (NeedsPreserve(text))
        {
            writer.WriteAttributeString("xml", "space", null, "preserve");
        }

        writer.WriteString(OoxmlValues.EncodeXstring(text));
        writer.WriteEndElement();
    }

    // Leading or trailing white space, or a line break, would be lost without xml:space="preserve".
    private static bool NeedsPreserve(string text)
    {
        return text.Length > 0
            && (IsXmlSpace(text[0]) || IsXmlSpace(text[^1]) || text.AsSpan().IndexOfAny('\n', '\r') >= 0);
    }

    private static bool IsXmlSpace(char c)
    {
        return c is ' ' or '\t' or '\n' or '\r';
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private void AppendNew(XmlWriter writer)
    {
        foreach (NewEntry entry in _newEntries)
        {
            writer.WriteStartElement("si", SpreadsheetXml.Main);
            if (entry.Inline is { } inline)
            {
                foreach (XNode node in inline.Nodes())
                {
                    node.WriteTo(writer);
                }
            }
            else
            {
                WriteText(writer, entry.Text);
            }

            writer.WriteEndElement();
        }
    }

    /// <summary>A new entry: a plain text, or an inline string whose children are copied.</summary>
    private readonly record struct NewEntry(string Text, XElement? Inline);
}
