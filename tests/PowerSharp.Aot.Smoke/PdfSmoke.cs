// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>
/// The PDF step of the NativeAOT smoke app (T27.25.04, NFR-PDF-008): a deck is exported, plainly and encrypted. What the export adds to the size of an app is measured by
/// tools/aot/PdfSize.cs.
/// </summary>
internal static class PdfSmoke
{
    public static bool Run(ISmokeHost host)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        var box = new Rect2D(Length.FromPoints(40), Length.FromPoints(40), Length.FromPoints(300), Length.FromPoints(60));
        _ = slide.Shapes.Shapes.AddTextBox(box, "PDF from a NativeAOT app");
        using var password = SecretValue.FromChars("smoke");
        foreach (PdfEncryptionOptions? encryption in (PdfEncryptionOptions?[])[null, new PdfEncryptionOptions { UserPassword = password }])
        {
            using var output = new MemoryStream();
            PdfExportResult result = presentation.SaveAsPdf(output, new PdfExportOptions { Encryption = encryption });
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"pdf {(encryption is null ? "plain" : "encrypted")}: {result.Summary.PageCount} page, {output.Length} bytes"));
            if (result.Summary.PageCount != 1 || !output.GetBuffer().AsSpan(0, 5).SequenceEqual("%PDF-"u8))
            {
                return false;
            }
        }

        return true;
    }
}
