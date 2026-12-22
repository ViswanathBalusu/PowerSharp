// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Metadata;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.15.04: every construct that a part of ISO 19005 forbids is found while it is written.</summary>
[TestClass]
public sealed class PdfAConstraintCheckerTests
{
    // The parts for which the object is forbidden, and the object in a notation that Write turns into calls of the value writer.
    public static IEnumerable<object[]> Forbidden()
    {
        string[] all =
        [
            "<< /Type /Catalog /AA << /WC 5 >> >>",
            "<< /S /JavaScript /JS 5 >>",
            "<< /S /Launch >>",
            "<< /S /Sound >>",
            "<< /S /Movie >>",
            "<< /S /ResetForm >>",
            "<< /S /ImportData >>",
            "<< /S /Hide >>",
            "<< /Type /Action /S /Named /N /Print >>",
            "<< /Filter /LZWDecode >>",
            "<< /Filter [ /FlateDecode /LZWDecode ] >>",
            "<< /Length 1 /FFilter /FlateDecode >>",
            "<< /Type /XObject /Subtype /Image /Alternates [ 5 ] >>",
            "<< /Type /XObject /Subtype /Form /OPI 5 >>",
            "<< /Type /XObject /Subtype /PS >>",
            "<< /Type /XObject /Subtype /Form /Subtype2 /PS >>",
            "<< /Type /XObject /Subtype /Image /Interpolate true >>",
            "<< /Type /XObject /Subtype /Image /ColorSpace /DeviceCMYK >>",
            "<< /Type /ExtGState /TR 5 >>",
            "<< /Type /ExtGState /TR2 /Default >>",
            "<< /Type /ExtGState /HT 5 >>",
            "<< /Type /Annot /Subtype /Link >>",
            "<< /Type /Annot /Subtype /Link /F 6 >>",
            "<< /Type /Annot /Subtype /Link /F 5 >>",
            "<< /Type /Annot /Subtype /Link /F 36 >>",
            "<< /Type /Annot /Subtype /Link /F 260 >>",
            "<< /Type /Annot /Subtype /Movie /F 4 >>",
            "<< /Type /Page /PresSteps 5 >>",
            "<< /Encrypt 5 >>",
            "<< /Type /FontDescriptor /FontName /A >>",
            "<< /Type /Font /Subtype /TrueType /BaseFont /Helvetica >>",
            "<< /Type /Font /Subtype /CIDFontType2 /FontDescriptor 5 >>",
        ];
        foreach (string text in all)
        {
            yield return [1, text];
            yield return [2, text];
            yield return [3, text];
        }

        yield return [1, "<< /Type /Filespec /EF << /F 5 >> >>"];
        yield return [2, "<< /Type /Filespec /EF << /F 5 >> >>"];
        yield return [3, "<< /Type /Filespec /F (a) /UF (a) /EF << /F 5 >> >>"];
        yield return [3, "<< /Type /EmbeddedFile /Length 5 >>"];
        foreach (string text in (string[])
        [
            "<< /Type /ExtGState /SMask << /S /Luminosity >> >>",
            "<< /Type /XObject /SMask 5 >>",
            "<< /Type /ExtGState /CA 0.5 >>",
            "<< /Type /ExtGState /ca 0.5 >>",
            "<< /Type /ExtGState /BM /Multiply >>",
            "<< /Group << /S /Transparency /CS /DeviceRGB >> >>",
            "<< /Type /ObjStm /N 5 >>",
            "<< /Type /XRef >>",
            "<< /Type /Catalog /OCProperties 5 >>",
            "<< /Type /Annot /Subtype /Link /F 4 /QuadPoints [ 1 2 ] >>",
            "<< /Filter /JPXDecode >>",
            "<< /Type /Page /UserUnit 2 >>",
            "<< /V 32768.5 >>",
        ])
        {
            yield return [1, text];
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-291")]
    [Requirement("FR-PDF-302")]
    [Requirement("FR-PDF-303")]
    [Requirement("FR-PDF-304")]
    [DynamicData(nameof(Forbidden))]
    public void AForbiddenConstruct_FailsTheExport(int part, string text)
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => Write(part, "B", text));

        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.Contains("PDF/A-" + (char)('0' + part) + "b", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-302")]
    [DataRow(1, "<< /Type /ExtGState /SMask /None /CA 1 /ca 1.0 /BM /Normal >>")]
    [DataRow(1, "<< /Type /Annot /Subtype /Link /F 4 /A << /S /URI /URI (a) >> >>")]
    [DataRow(1, "<< /S /Named /N /NextPage >>")]
    [DataRow(1, "<< /V 32767 /W 100000 >>")]
    [DataRow(2, "<< /Type /ExtGState /SMask << /S /Luminosity >> /CA 0.5 /BM /Multiply >>")]
    [DataRow(2, "<< /Type /Page /UserUnit 2 /Group << /S /Transparency >> >>")]
    [DataRow(2, "<< /Type /Font /Subtype /Type0 >>")]
    [DataRow(3, "<< /Type /Filespec /F (a) /UF (a) /AFRelationship /Data /EF << /F 5 >> >>")]
    public void AnAllowedConstruct_Passes(int part, string text)
    {
        Assert.IsGreaterThan(0, Write(part, "B", text));
    }

    [TestMethod]
    [Requirement("FR-PDF-302")]
    [DataRow("A")]
    [DataRow("U")]
    public void AFontWithoutUnicode_FailsAtTheLevelsThatNeedText(string conformance)
    {
        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => Write(2, conformance, "<< /Type /Font /Subtype /Type0 >>"));
        Assert.Contains("Unicode", exception.Message);
        Assert.IsGreaterThan(0, Write(2, conformance, "<< /Type /Font /Subtype /Type0 /ToUnicode 5 >>"));
    }

    [TestMethod]
    [Requirement("FR-PDF-043")]
    public void TheLimitsOfEachPart_AreThoseOfTheStandard()
    {
        // ISO 19005-1 section 6.1.12 by ISO 32000-1 Table C.1; ISO 19005-2 section 6.1.13.
        AssertLimit(1, 65_535, static (values, count) => values.WriteLiteralString(new byte[count]));
        AssertLimit(2, 32_767, static (values, count) => values.WriteLiteralString(new byte[count]));
        AssertLimit(3, 32_767, static (values, count) => values.WriteHexString(new byte[count]));
        AssertLimit(1, 8_191, static (values, count) =>
        {
            values.BeginArray();
            for (int i = 0; i < count; i++)
            {
                values.WriteNull();
            }

            values.EndArray();
        });
        AssertLimit(1, 4_095, static (values, count) =>
        {
            values.BeginDictionary();
            for (int i = 0; i < count; i++)
            {
                values.WriteName("K" + i);
                values.WriteNull();
            }

            values.EndDictionary();
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-300")]
    [DataRow(1, 2, true)]
    [DataRow(1, 4, false)]
    [DataRow(2, 4, true)]
    [DataRow(3, 5, false)]
    public void AnIccProfile_IsOfTheVersionThatThePartKnows(int part, int version, bool allowed)
    {
        byte[] profile = new byte[128];
        profile[8] = (byte)version;
        "acsp"u8.CopyTo(profile.AsSpan(36));
        var checker = new PdfAConstraintChecker(part, "B", null);
        Feed(new PdfValueWriter(new ArrayBufferWriter<byte>()) { Observer = checker }, "<< /N 3 /Length 128 >>");

        if (allowed)
        {
            checker.OnStream(profile);
        }
        else
        {
            _ = Assert.ThrowsExactly<PdfExportException>(() => checker.OnStream(profile));
        }

        _ = Assert.ThrowsExactly<PdfExportException>(() => checker.OnStream(new byte[20]));
    }

    [TestMethod]
    [Requirement("FR-PDF-305")]
    public void Finish_WithoutWhatEveryFileNeeds_Fails()
    {
        var checker = new PdfAConstraintChecker(2, "A", null);
        var values = new PdfValueWriter(new ArrayBufferWriter<byte>()) { Observer = checker };
        Assert.Contains("XMP", Assert.ThrowsExactly<PdfExportException>(() => checker.Finish(10)).Message);
        Feed(values, "<< /Type /Catalog /Metadata 5 >>");
        Assert.Contains("output intent", Assert.ThrowsExactly<PdfExportException>(() => checker.Finish(10)).Message);
        Feed(values, "<< /Type /Catalog /Metadata 5 /OutputIntents [ 5 ] >>");
        Assert.Contains("structure tree", Assert.ThrowsExactly<PdfExportException>(() => checker.Finish(10)).Message);
        Feed(values, "<< /Type /Catalog /StructTreeRoot 5 /MarkInfo << /Marked true >> /Lang (en) >>");
        checker.Finish(8_388_607);
        Assert.Contains("8,388,607", Assert.ThrowsExactly<PdfExportException>(() => checker.Finish(8_388_608)).Message);
    }

    [TestMethod]
    [Requirement("FR-PDF-305")]
    public void ADocumentThatClaimsALevelItDoesNotMeet_IsNotFinished()
    {
        PdfDocumentWriterSettings settings = ExportedPdf.PlainClassic with
        {
            Xmp = new XmpMetadata { Identification = new XmpIdentification { PdfAPart = 2, PdfAConformance = "A" } },
            Language = "en",
        };

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(() => ExportedPdf.Export([MetadataFiles.Scene()], settings));

        Assert.Contains("PDF/A-2a", exception.Message);
        Assert.Contains("structure tree", exception.Message);
        Assert.IsGreaterThan(0, ExportedPdf.Export([MetadataFiles.Scene()], settings with { Tagged = true }).Length);
    }

    private static void AssertLimit(int part, int limit, Action<PdfValueWriter, int> write)
    {
        write(Writer(part, "B"), limit);
        _ = Assert.ThrowsExactly<PdfExportException>(() => write(Writer(part, "B"), limit + 1));
    }

    private static PdfValueWriter Writer(int part, string conformance)
    {
        return new PdfValueWriter(new ArrayBufferWriter<byte>()) { Observer = new PdfAConstraintChecker(part, conformance, null) };
    }

    private static int Write(int part, string conformance, string text)
    {
        return Feed(Writer(part, conformance), text);
    }

    private static int Feed(PdfValueWriter values, string text)
    {
        string[] tokens = text.Split(' ');
        foreach (string token in tokens)
        {
            switch (token)
            {
                case "<<":
                    values.BeginDictionary();
                    break;
                case ">>":
                    values.EndDictionary();
                    break;
                case "[":
                    values.BeginArray();
                    break;
                case "]":
                    values.EndArray();
                    break;
                case "true":
                    values.WriteBoolean(true);
                    break;
                case ['/', .. string name]:
                    values.WriteName(name);
                    break;
                case ['(', .. string content, ')']:
                    values.WriteLiteralString(Encoding.ASCII.GetBytes(content));
                    break;
                default:
                    if (token.Contains('.', StringComparison.Ordinal))
                    {
                        values.WriteReal(double.Parse(token, System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        values.WriteInteger(long.Parse(token, System.Globalization.CultureInfo.InvariantCulture));
                    }

                    break;
            }
        }

        return tokens.Length;
    }
}
