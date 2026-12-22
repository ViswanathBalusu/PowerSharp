// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>What a test of a filter needs: a guard that counts diagnostics, dictionaries from PDF text, and bytes from hexadecimal or binary digits.</summary>
internal sealed class FilterTestContext
{
    public FilterTestContext(PdfImportLimits? limits = null)
    {
        Limits = limits ?? PdfImportLimits.Default;
        Sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(Sink);
        Aggregator = new ImportDiagnosticAggregator(reporter, "test");
        Guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = Aggregator };
        Pipeline = new FilterPipeline(Guard, Limits);
    }

    public PdfImportLimits Limits { get; }

    public CollectingDiagnosticsSink Sink { get; }

    public ImportDiagnosticAggregator Aggregator { get; }

    public LimitGuard Guard { get; }

    public FilterPipeline Pipeline { get; }

    public int Count(string code)
    {
        return Aggregator.GetCount(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture));
    }

    public PdfDictionary Dictionary(string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        var parser = new PdfObjectParser(bytes, new PdfNameTable(), Guard, PdfImportLimits.Default, 0, null);
        PdfDictionary? dictionary = parser.ReadObject().AsDictionary();
        Assert.IsNotNull(dictionary);
        return dictionary;
    }

    public PdfDecodedData Decode(string dictionary, byte[] encoded, bool inline = false)
    {
        return Pipeline.Decode(Dictionary(dictionary), encoded, inline);
    }

    /// <summary>Decodes with one filter and checks what it reports; returns the data as hexadecimal digits.</summary>
    public static string Hex(string dictionary, byte[] encoded, bool damaged = false)
    {
        var context = new FilterTestContext();
        PdfDecodedData result = context.Decode(dictionary, encoded);
        Assert.AreEqual(damaged ? 1 : 0, context.Count("PS3106"));
        Assert.AreEqual(damaged ? PdfDecodeStatus.Partial : PdfDecodeStatus.Complete, result.Status);
        return Convert.ToHexString(result.Data.Span);
    }

    public static byte[] Bits(string digits)
    {
        List<byte> bytes = [];
        int value = 0;
        int count = 0;
        foreach (char digit in digits)
        {
            if (digit is not ('0' or '1'))
            {
                continue;
            }

            value = (value << 1) | (digit - '0');
            if (++count == 8)
            {
                bytes.Add((byte)value);
                value = 0;
                count = 0;
            }
        }

        if (count > 0)
        {
            bytes.Add((byte)(value << (8 - count)));
        }

        return [.. bytes];
    }

    public static byte[] Zlib(ReadOnlySpan<byte> data)
    {
        using var target = new MemoryStream();
        using (var zlib = new ZLibStream(target, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return target.ToArray();
    }

    /// <summary>Bytes that do not compress to nothing: a linear congruential sequence over a small alphabet.</summary>
    public static byte[] Sample(int length)
    {
        byte[] data = new byte[length];
        uint state = 12345;
        for (int i = 0; i < data.Length; i++)
        {
            state = (state * 1103515245) + 12345;
            data[i] = (byte)('a' + ((state >> 16) % 20));
        }

        return data;
    }
}
