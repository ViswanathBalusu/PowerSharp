// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.15.02: the output intent with the sRGB profile.</summary>
[TestClass]
public sealed class OutputIntentWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-300")]
    [Requirement("SR-PDF-007")]
    public void PdfA_HasOneIntentWithTheSrgbProfile()
    {
        byte[] file = Export(new XmpIdentification { PdfAPart = 2, PdfAConformance = "B" });
        string text = ExportedPdf.Latin1(file);

        Assert.AreEqual(1, text.Split("/Type/OutputIntent").Length - 1);
        Assert.Contains(
            "<</Type/OutputIntent/S/GTS_PDFA1/OutputConditionIdentifier(sRGB IEC61966-2.1)/Info(sRGB IEC61966-2.1)/RegistryName(http://www.color.org)/DestOutputProfile ",
            text);
        (_, string dictionary, byte[] profile) = ExportedPdf.TopLevelStreams(file).Single(static stream => stream.Dictionary.Contains("/N 3", StringComparison.Ordinal));
        Assert.DoesNotContain("/Alternate", dictionary);

        // ICC.1:2001-04 section 6.1: the size, the version, the class, the color space and the signature of the header.
        Assert.AreEqual(profile.Length, BinaryPrimitives.ReadInt32BigEndian(profile));
        Assert.AreEqual(2, profile[8]);
        CollectionAssert.AreEqual("mntrRGB XYZ "u8.ToArray(), profile[12..24]);
        CollectionAssert.AreEqual("acsp"u8.ToArray(), profile[36..40]);
    }

    [TestMethod]
    [Requirement("FR-PDF-300")]
    public void OtherFiles_HaveNone()
    {
        Assert.DoesNotContain("OutputIntent", ExportedPdf.Latin1(Export(null)));
        Assert.DoesNotContain("OutputIntent", ExportedPdf.Latin1(Export(new XmpIdentification { PdfUaPart = 1 })));
    }

    private static byte[] Export(XmpIdentification? identification)
    {
        return ExportedPdf.Export([MetadataFiles.Scene()], ExportedPdf.PlainClassic with { Xmp = new XmpMetadata { Identification = identification } });
    }
}
