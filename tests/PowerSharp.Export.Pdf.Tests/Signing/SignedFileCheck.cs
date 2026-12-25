// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Tests.Signing;

/// <summary>Reads a signed file with the importer, which follows the chain of cross-reference sections and shares no code with the writer.</summary>
internal static class SignedFileCheck
{
    public static void AssertReadable(byte[] file, int pages)
    {
        var sink = new CollectingDiagnosticsSink();
        using var stream = new MemoryStream(file, writable: false);
        PdfSourceInfo info = PdfImporter.Inspect(stream, new PdfInspectOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.IsFalse(info.Repaired);
        Assert.AreEqual(pages, info.PageCount);
        Assert.IsEmpty(sink.Diagnostics.Where(static item => item.Severity >= DiagnosticSeverity.Warning));
    }
}
