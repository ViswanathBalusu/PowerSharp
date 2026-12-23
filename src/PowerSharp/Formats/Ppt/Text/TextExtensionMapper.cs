// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>A <c>TextCFException10</c> ([MS-PPT] section 2.9.16).</summary>
/// <param name="EastAsianFontRef">The East Asian font, or <see langword="null"/>.</param>
/// <param name="ComplexScriptFontRef">The font of complex scripts, or <see langword="null"/>.</param>
internal readonly record struct TextCFException10(ushort? EastAsianFontRef, ushort? ComplexScriptFontRef)
{
    private const uint EastAsianBit = 1u << 24;
    private const uint ComplexScriptBit = 1u << 25;
    private const uint ExtensionBit = 1u << 26;

    /// <summary>Reads the structure.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The values.</returns>
    internal static TextCFException10 Read(ref TextAtomCursor cursor)
    {
        uint masks = cursor.ReadUInt32();
        ushort? eastAsian = (masks & EastAsianBit) != 0 ? cursor.ReadUInt16() : null;
        ushort? complexScript = (masks & ComplexScriptBit) != 0 ? cursor.ReadUInt16() : null;
        if ((masks & ExtensionBit) != 0)
        {
            _ = cursor.ReadUInt32();
        }

        return new TextCFException10(eastAsian, complexScript);
    }

    /// <summary>Declares the typefaces.</summary>
    /// <param name="target">The run properties.</param>
    /// <param name="context">The context of the load.</param>
    internal void Apply(RunProperties target, TextMappingContext context)
    {
        if (EastAsianFontRef is { } eastAsian && context.GetTypeface10(eastAsian) is { } font)
        {
            target.EastAsian = font;
        }

        if (ComplexScriptFontRef is { } complexScript && context.GetTypeface10(complexScript) is { } scriptFont)
        {
            target.ComplexScript = scriptFont;
        }
    }
}

/// <summary>The properties that PP9 to PP11 added to a text.</summary>
internal sealed class TextExtensions
{
    /// <summary>Gets or sets the items of the <c>StyleTextProp9Atom</c>.</summary>
    internal IReadOnlyList<StyleTextProp9> Style9 { get; set; } = [];

    /// <summary>Gets or sets the items of the <c>StyleTextProp10Atom</c>.</summary>
    internal IReadOnlyList<TextCFException10> Style10 { get; set; } = [];

    /// <summary>Gets the body of the <c>StyleTextProp11Atom</c>, whose smart tags the model does not have, or <see langword="null"/>.</summary>
    internal byte[]? Style11 { get; set; }
}

/// <summary>
/// Reads the text properties that PP9, PP10 and PP11 keep in programmable tags: of a shape for its own text, and of the document for the text of the
/// outline, which they name by slide and text index (T22.07.03, FR-PPT-109).
/// </summary>
internal static class TextExtensionMapper
{
    /// <summary>The name of the preserved record that keeps a <c>StyleTextProp11Atom</c>.</summary>
    internal const string Style11RecordName = "StyleTextProp11Atom";

    private const string Tag9 = "___PPT9";
    private const string Tag10 = "___PPT10";
    private const string Tag11 = "___PPT11";

    /// <summary>Gets the names of the programmable tags that extend text.</summary>
    internal static IReadOnlyList<string> TagNames { get; } = [Tag9, Tag10, Tag11];

    /// <summary>Reads the properties of the text of a shape.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="clientData">The <c>OfficeArtClientData</c> of the shape.</param>
    /// <returns>The properties, or <see langword="null"/> when there are none.</returns>
    internal static TextExtensions? ReadShape(RecordReader reader, in RecordEntry clientData)
    {
        TextExtensions? result = null;
        foreach (RecordEntry tags in reader.Children(clientData))
        {
            if (tags.Header.Type != (ushort)RecordType.ProgTags)
            {
                continue;
            }

            foreach (RecordEntry record in ReadTags(reader, tags))
            {
                Add(reader, record, ref result);
            }
        }

        return result;
    }

    /// <summary>Lists the records in the PP9, PP10 and PP11 tags of a container.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="tags">The <c>ProgTags</c> container.</param>
    /// <returns>The records in file order.</returns>
    internal static List<RecordEntry> ReadTags(RecordReader reader, in RecordEntry tags)
    {
        var records = new List<RecordEntry>();
        foreach (RecordEntry tag in reader.Children(tags))
        {
            if (tag.Header.Type == (ushort)RecordType.ProgBinaryTag && FindData(reader, tag) is { } data)
            {
                foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
                {
                    records.Add(record);
                }
            }
        }

        return records;
    }

    /// <summary>Reads the properties of the outline texts.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The document information list, or <see langword="null"/>.</param>
    /// <returns>The properties by slide identifier and text index.</returns>
    internal static Dictionary<(uint SlideId, int Index), TextExtensions> ReadOutline(RecordReader reader, DocInfoList? info)
    {
        var result = new Dictionary<(uint, int), TextExtensions>();
        if (info is null)
        {
            return result;
        }

        foreach (string name in TagNames)
        {
            if (info.FindTag(name)?.Data is not { } data)
            {
                continue;
            }

            foreach (RecordEntry record in reader.Walk(data.BodyOffset, data.EndOffset))
            {
                if (record.Header.Type is (ushort)RecordType.OutlineTextProps9 or (ushort)RecordType.OutlineTextProps10 or (ushort)RecordType.OutlineTextProps11)
                {
                    ReadEntries(reader, record, result);
                }
            }
        }

        return result;
    }

    private static void ReadEntries(RecordReader reader, in RecordEntry container, Dictionary<(uint SlideId, int Index), TextExtensions> result)
    {
        (uint SlideId, int Index)? key = null;
        foreach (RecordEntry record in reader.Children(container))
        {
            if (record.Header.Type == (ushort)RecordType.OutlineTextPropsHeader9Atom)
            {
                key = reader.TryGetBody(record, 8, out ReadOnlySequence<byte> body)
                    ? (DocumentReports.ReadUInt32(body, 0), record.Header.Instance)
                    : null;
            }
            else if (key is { } text)
            {
                _ = result.TryGetValue(text, out TextExtensions? extensions);
                Add(reader, record, ref extensions);
                if (extensions is not null)
                {
                    result[text] = extensions;
                }
            }
        }
    }

    private static RecordEntry? FindData(RecordReader reader, in RecordEntry tag)
    {
        bool known = false;
        foreach (RecordEntry child in reader.Children(tag))
        {
            if (child.Header.Type == (ushort)RecordType.CString)
            {
                known = CStringAtom.Read(reader, child, out _) is Tag9 or Tag10 or Tag11;
            }
            else if (known && child.Header.Type == (ushort)RecordType.BinaryTagDataBlob)
            {
                return child;
            }
        }

        return null;
    }

    private static void Add(RecordReader reader, in RecordEntry record, ref TextExtensions? target)
    {
        switch (record.Header.Type)
        {
            case (ushort)RecordType.StyleTextProp9Atom:
                target ??= new TextExtensions();
                target.Style9 = StyleTextProp9Mapper.Read(TextAtomCursor.ToSpan(reader.Body(record)));
                break;
            case (ushort)RecordType.StyleTextProp10Atom:
                target ??= new TextExtensions();
                target.Style10 = ReadStyle10(TextAtomCursor.ToSpan(reader.Body(record)));
                break;
            case (ushort)RecordType.StyleTextProp11Atom:
                target ??= new TextExtensions();
                target.Style11 = reader.Body(record).ToArray();
                break;
            default:
                break;
        }
    }

    private static List<TextCFException10> ReadStyle10(ReadOnlySpan<byte> data)
    {
        var items = new List<TextCFException10>();
        var cursor = new TextAtomCursor(data);
        while (cursor.Remaining > 0)
        {
            var item = TextCFException10.Read(ref cursor);
            if (cursor.IsTruncated)
            {
                break;
            }

            items.Add(item);
        }

        return items;
    }
}
