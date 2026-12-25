// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>What a test needs to open a PDF file: a guard with an aggregator whose counts it can ask for, and the comparison of objects with the text of the builder.</summary>
internal sealed class PdfOpenContext
{
    public PdfOpenContext(PdfImportLimits? limits = null, CancellationToken cancellationToken = default)
    {
        Limits = limits ?? PdfImportLimits.Default;
        Sink = new CollectingDiagnosticsSink();
        Reporter = new DiagnosticsReporter(Sink);
        Aggregator = new ImportDiagnosticAggregator(Reporter, "test");
        Guard = new LimitGuard(Reporter, cancellationToken) { Aggregator = Aggregator };
        Names = new PdfNameTable(Limits, Guard);
    }

    public PdfImportLimits Limits { get; }

    public CollectingDiagnosticsSink Sink { get; }

    public DiagnosticsReporter Reporter { get; }

    public ImportDiagnosticAggregator Aggregator { get; }

    public LimitGuard Guard { get; }

    public PdfNameTable Names { get; }

    public int Count(string code)
    {
        return Aggregator.GetCount(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture));
    }

    public DocumentOpenResult Open(ReadOnlyMemory<byte> file, string? password = null)
    {
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password);
        return DocumentOpener.Open(file, secret, Reporter, Guard, Limits);
    }

    public PdfObject Parse(string text)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(text);
        var parser = new PdfObjectParser(bytes, Names, Guard, Limits);
        return parser.ReadObject();
    }

    public PdfDictionary Dictionary(string text)
    {
        return Parse(text).AsDictionary()!;
    }

    /// <summary>Resolves every object that a file must have and compares it with what the builder wrote.</summary>
    public void AssertObjects(PdfTestFile file, PdfObjectStore store)
    {
        foreach (PdfExpectedObject expected in file.Objects.Values.Where(entry => entry.Number > 0))
        {
            string label = "object " + expected.Number.ToString(CultureInfo.InvariantCulture);
            PdfObject actual = store.Resolve(new PdfReference(expected.Number, expected.Generation));
            if (expected.Kind == PdfEntryKind.Free)
            {
                Assert.IsTrue(actual.IsNull, label);
                continue;
            }

            Assert.AreEqual(Text(Parse(expected.Body!)), Text(actual), label);
            if (expected.StreamData is { } data)
            {
                Assert.AreEqual(Convert.ToHexString(data), Convert.ToHexString(store.GetEncodedData(actual.AsStream()!).Span), label);
            }
        }
    }

    /// <summary>Writes an object in one form; a stream is written as its dictionary.</summary>
    public static string Text(PdfObject value)
    {
        return value switch
        {
            PdfArray array => "[" + string.Join(' ', array.Items.ToArray().Select(Text)) + "]",
            PdfDictionary dictionary => "<<" + string.Join(' ', dictionary.Keys.ToArray().Select((key, i) => "/" + key.Text + " " + Text(dictionary.Values[i]))) + ">>",
            PdfStream stream => Text(stream.Dictionary),
            PdfString text => "<" + Convert.ToHexString(text.Bytes) + ">",
            PdfName name => "/" + name.Text,
            _ => value.ToString()!,
        };
    }
}
