// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>Writes the structures of text atoms byte by byte for the tests of the text mappers; record types are literals of the tests.</summary>
internal sealed class ByteWriter
{
    private readonly List<byte> _bytes = [];

    internal byte[] ToArray()
    {
        return [.. _bytes];
    }

    internal ByteWriter U8(params int[] values)
    {
        _bytes.AddRange(values.Select(static v => (byte)v));
        return this;
    }

    internal ByteWriter U16(params int[] values)
    {
        foreach (int value in values)
        {
            _bytes.Add((byte)value);
            _bytes.Add((byte)(value >> 8));
        }

        return this;
    }

    internal ByteWriter U32(params uint[] values)
    {
        foreach (uint value in values)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            _bytes.AddRange(bytes);
        }

        return this;
    }
}

/// <summary>One text box, read and filled the way the loader does it.</summary>
internal sealed class PptText
{
    internal const ushort TextboxType = 0xF00D;
    internal const ushort HeaderType = 0x0F9F;
    internal const ushort CharsType = 0x0FA0;
    internal const ushort StyleType = 0x0FA1;
    internal const ushort MasterLevelsType = 0x0FA2;
    internal const ushort RulerType = 0x0FA6;
    internal const ushort BytesType = 0x0FA8;
    internal const ushort SpecialInfoType = 0x0FAA;

    internal PptText(params byte[][] children)
        : this(PptRecords.Container(TextboxType, 0, children), [])
    {
    }

    internal PptText(byte[] textbox, IReadOnlyList<OutlineTextBlock> outline, byte[]? outlineStream = null)
    {
        Reporter = new DiagnosticsReporter(Sink);
        Reader = new RecordReader(new ReadOnlySequence<byte>(textbox), Reporter, PptStreamSet.PowerPointDocumentName);
        RecordReader? outlineReader = outlineStream is null ? null : new RecordReader(new ReadOnlySequence<byte>(outlineStream), Reporter, PptStreamSet.PowerPointDocumentName);
        foreach (RecordEntry record in Reader.Root())
        {
            Source = TextSourceResolver.Resolve(Reader, record, outlineReader, outline, Reporter);
        }
    }

    internal CollectingDiagnosticsSink Sink { get; } = new();

    internal DiagnosticsReporter Reporter { get; }

    internal RecordReader Reader { get; }

    internal TextSource? Source { get; }

    internal FontTable? Fonts { get; set; }

    internal HeadersFooters HeadersFooters { get; set; } = HeadersFooters.None;

    internal TextStyleTable Styles { get; } = new();

    internal TextInteractiveMapper? Links { get; set; }

    internal string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    internal static void AssertSequence<T>(IReadOnlyList<T> actual, params T[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    internal static byte[] Header(uint type)
    {
        return PptRecords.Atom(HeaderType, PptRecords.U32(type));
    }

    internal static byte[] Chars(string text)
    {
        byte[] bytes = new byte[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(System.MemoryExtensions.AsSpan(bytes, i * 2), text[i]);
        }

        return PptRecords.Atom(CharsType, bytes);
    }

    internal static byte[] Bytes(string text)
    {
        return PptRecords.Atom(BytesType, Encoding.Latin1.GetBytes(text));
    }

    internal static TextMappingContext Context(out CollectingDiagnosticsSink sink, FontTable? fonts = null, PptLoadReportBuilder? report = null)
    {
        sink = new CollectingDiagnosticsSink();
        return new TextMappingContext(fonts, new DiagnosticsReporter(sink), report);
    }

    internal static FontTable FontsOf(params string[] names)
    {
        return FontsOf(0x07D5, names);
    }

    /// <summary>The fonts of a <c>FontCollection10Container</c>.</summary>
    internal static FontTable FontsOf10(params string[] names)
    {
        return FontsOf(0x07D6, names);
    }

    private static FontTable FontsOf(ushort collection, string[] names)
    {
        byte[][] entities = [.. names.Select((name, i) =>
        {
            byte[] body = new byte[68];
            _ = Encoding.Unicode.GetBytes(name, 0, name.Length, body, 0);
            return PptRecords.Atom(0x0FB7, body, (ushort)i);
        })];
        byte[] stream = PptRecords.Container(0x03F2, 0, PptRecords.Container(collection, 0, entities));
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var reader = new RecordReader(new ReadOnlySequence<byte>(stream), reporter, PptStreamSet.PowerPointDocumentName);
        foreach (RecordEntry environment in reader.Root())
        {
            var table = FontTable.Read(reader, environment, reporter);
            Assert.AreEqual(names.Length, table.Count);
            return table;
        }

        throw new AssertFailedException("No environment.");
    }

    internal TextBody Fill(TextExtensions? extensions = null, string number = "7")
    {
        Assert.IsNotNull(Source);
        var body = new TextBody();
        var filler = new TextBodyFiller(new TextMappingContext(Fonts, Reporter), PptLimits.Default, Links);
        filler.Fill(body, Source, new TextPageContext(HeadersFooters, number, new System.DateTime(2026, 5, 4, 15, 6, 7)), Styles, extensions);
        return body;
    }
}
