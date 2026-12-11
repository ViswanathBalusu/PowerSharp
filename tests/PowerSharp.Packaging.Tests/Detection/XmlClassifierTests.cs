// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Detection;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Detection;

/// <summary>
/// Tests of the XML classifier of <see cref="FormatDetector"/> (T06.06.04, FR-PKG-407, FR-PKG-408): flat OPC after BOM and encoding
/// detection, flat OpenDocument, HTML, SVG as an image, the Word and Excel kinds, and the cases that must stay unrecognized.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-407")]
[Requirement("FR-PKG-408")]
public sealed class XmlClassifierTests
{
    private const string PresentationMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string SlideShowMain = "application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml";
    private const string WordMain = "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
    private const string ExcelMain = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";
    private const string OdfOffice = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string OdpMime = "application/vnd.oasis.opendocument.presentation";
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private static string FlatOpc(string mainType = PresentationMain, string? progId = "PowerPoint.Show", string partName = "/ppt/presentation.xml")
    {
        var builder = new FlatOpcBuilder { ApplicationProgId = progId };
        builder.AddPart(partName, mainType, "<main xmlns=\"urn:test\"/>");
        return Encoding.UTF8.GetString(builder.Build());
    }

    private static byte[] Encode(string text, Encoding encoding, bool byteOrderMark)
    {
        byte[] body = encoding.GetBytes(text);
        return byteOrderMark ? [.. encoding.GetPreamble(), .. body] : body;
    }

    private static byte[] Utf8Bom(string text)
    {
        return Encode(text, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), byteOrderMark: true);
    }

    private static string Fodp(string mimeType, string body = "<office:body><office:presentation/></office:body>")
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<office:document xmlns:office=\"" + OdfOffice + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\""
            + (mimeType.Length == 0 ? string.Empty : " office:mimetype=\"" + mimeType + "\"") + ">" + body + "</office:document>";
    }

    private static bool HasEvidence(DetectionResult result, string part)
    {
        return result.Evidence.Any(fact => fact.Contains(part, StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------ flat OPC and encodings

    [TestMethod]
    public void Detect_FlatOpcInUtf8_IsAFlatOpcPresentation()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(FlatOpc()), "deck.xml");

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(ContainerKind.Xml, result.Container);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsFalse(result.IsEncrypted);
        Assert.AreEqual(PresentationMain, result.MainPartContentType);
        Assert.IsTrue(HasEvidence(result, "mso-application"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    [DataRow("utf-8-bom")]
    [DataRow("utf-16-le-bom")]
    [DataRow("utf-16-be-bom")]
    [DataRow("utf-16-le")]
    [DataRow("utf-16-be")]
    [DataRow("utf-32-le-bom")]
    [DataRow("utf-32-be-bom")]
    [DataRow("utf-32-le")]
    [DataRow("utf-32-be")]
    public void Detect_FlatOpcInEveryUnicodeEncoding_IsAFlatOpcPresentation(string kind)
    {
        string xml = FlatOpc();
        byte[] bytes = kind switch
        {
            "utf-8-bom" => Utf8Bom(xml),
            "utf-16-le-bom" => Encode(xml, new UnicodeEncoding(false, true), true),
            "utf-16-be-bom" => Encode(xml, new UnicodeEncoding(true, true), true),
            "utf-16-le" => Encode(xml, new UnicodeEncoding(false, false), false),
            "utf-16-be" => Encode(xml, new UnicodeEncoding(true, false), false),
            "utf-32-le-bom" => Encode(xml, new UTF32Encoding(false, true), true),
            "utf-32-be-bom" => Encode(xml, new UTF32Encoding(true, true), true),
            "utf-32-le" => Encode(xml, new UTF32Encoding(false, false), false),
            _ => Encode(xml, new UTF32Encoding(true, false), false),
        };

        DetectionResult result = FormatDetector.Detect(bytes);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format, kind + ": " + string.Join("; ", result.Evidence));
        Assert.AreEqual(ContainerKind.Xml, result.Container);
        Assert.AreEqual(PresentationMain, result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_FlatOpcWithADeclaredSingleByteEncoding_IsRead()
    {
        byte[] head = Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?>\n<pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\"><!-- ");
        byte[] tail = Encoding.ASCII.GetBytes(" --></pkg:package>");
        byte[] bytes = [.. head, 0xE9, 0x80, .. tail];

        DetectionResult result = FormatDetector.Detect(bytes);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format, string.Join("; ", result.Evidence));
        Assert.IsTrue(HasEvidence(result, "windows-1252"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_FlatOpcWithAnotherPrefix_IsRecognizedByItsNamespace()
    {
        string xml = "<?xml version=\"1.0\"?><p:package xmlns:p=\"http://schemas.microsoft.com/office/2006/xmlPackage\"><p:part p:name=\"/ppt/presentation.xml\" p:contentType=\"" + PresentationMain + "\"/></p:package>";

        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(xml));

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.AreEqual(PresentationMain, result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_FlatOpcWithoutTheInstruction_IsRecognizedByTheRootAndTheMainPart()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(FlatOpc(SlideShowMain, progId: null)));

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(SlideShowMain, result.MainPartContentType);
        Assert.IsFalse(HasEvidence(result, "mso-application"), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    public void Detect_FlatOpcWithNoMainPartInThePrefix_IsStillAPresentationWithHighConfidence()
    {
        string xml = "<?xml version=\"1.0\"?><pkg:package xmlns:pkg=\"http://schemas.microsoft.com/office/2006/xmlPackage\"><pkg:part pkg:name=\"/x.bin\" pkg:contentType=\"application/octet-stream\"/></pkg:package>";

        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(xml));

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsNull(result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_InstructionBeforeAnEndedPrefix_IsEnoughForAPresentation()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" standalone=\"yes\"?>\n<?mso-application progid=\"PowerPoint.Show\"?>\n<!-- cut off");

        DetectionResult result = FormatDetector.Detect(bytes);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    [DataRow("Word.Document", WordMain, DetectedFormat.Docx)]
    [DataRow("Excel.Sheet", ExcelMain, DetectedFormat.Xlsx)]
    public void Detect_FlatOpcOfWordAndExcel_IsNotAPresentation(string progId, string mainType, DetectedFormat expected)
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(FlatOpc(mainType, progId, "/main.xml")));

        Assert.AreEqual(expected, result.Format);
        Assert.AreEqual(ContainerKind.Xml, result.Container);
        Assert.AreEqual(mainType, result.MainPartContentType);
    }

    [TestMethod]
    [DataRow(WordMain, DetectedFormat.Docx)]
    [DataRow(ExcelMain, DetectedFormat.Xlsx)]
    public void Detect_FlatOpcOfWordAndExcelWithoutTheInstruction_IsToldByTheMainPart(string mainType, DetectedFormat expected)
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(FlatOpc(mainType, progId: null, "/main.xml")));

        Assert.AreEqual(expected, result.Format);
        Assert.AreEqual(mainType, result.MainPartContentType);
    }

    [TestMethod]
    public void Detect_FlatOpcOfAnotherApplication_IsAnotherOoxmlPackage()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(FlatOpc("application/vnd.ms-visio.drawing.main+xml", "Visio.Drawing", "/visio/document.xml")));

        Assert.AreEqual(DetectedFormat.OtherOoxml, result.Format);
    }

    [TestMethod]
    public void Detect_PackageRootInAnotherNamespace_IsNotFlatOpc()
    {
        var builder = new FlatOpcBuilder { ApplicationProgId = null, NamespaceOverride = "urn:somebody-else" };

        DetectionResult result = FormatDetector.Detect(builder.Build());

        Assert.AreEqual(DetectedFormat.Unknown, result.Format);
    }

    [TestMethod]
    public void Detect_FlatOpcTruncatedAtEveryLength_NeverThrowsAndNeverMisclassifies()
    {
        byte[] full = Encoding.UTF8.GetBytes(FlatOpc());

        for (int length = 0; length <= full.Length; length++)
        {
            DetectionResult result = FormatDetector.Detect(full.AsSpan(0, length));

            Assert.IsTrue(result.Format is DetectedFormat.Unknown or DetectedFormat.FlatOpcPresentation, length + ": " + result.Format);
        }

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, FormatDetector.Detect(full).Format);
    }

    // ------------------------------------------------------------------ flat OpenDocument

    [TestMethod]
    public void Detect_FlatOpenDocumentPresentation_IsFodp()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(Fodp(OdpMime)), "deck.fodp");

        Assert.AreEqual(DetectedFormat.Fodp, result.Format);
        Assert.AreEqual(ContainerKind.Xml, result.Container);
        Assert.AreEqual(DetectionConfidence.Certain, result.Confidence);
        Assert.IsTrue(HasEvidence(result, OdpMime), string.Join("; ", result.Evidence));
    }

    [TestMethod]
    [DataRow("utf-8-bom")]
    [DataRow("utf-16-le-bom")]
    [DataRow("utf-16-be-bom")]
    [DataRow("utf-16-le")]
    public void Detect_FlatOpenDocumentInUnicodeEncodings_IsFodp(string kind)
    {
        string xml = Fodp(OdpMime);
        byte[] bytes = kind switch
        {
            "utf-8-bom" => Utf8Bom(xml),
            "utf-16-le-bom" => Encode(xml, new UnicodeEncoding(false, true), true),
            "utf-16-be-bom" => Encode(xml, new UnicodeEncoding(true, true), true),
            _ => Encode(xml, new UnicodeEncoding(false, false), false),
        };

        Assert.AreEqual(DetectedFormat.Fodp, FormatDetector.Detect(bytes).Format, kind);
    }

    [TestMethod]
    public void Detect_FlatOpenDocumentPresentationTemplate_IsFodp()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(Fodp(OdpMime + "-template")));

        Assert.AreEqual(DetectedFormat.Fodp, result.Format);
    }

    [TestMethod]
    [DataRow("application/vnd.oasis.opendocument.text")]
    [DataRow("application/vnd.oasis.opendocument.spreadsheet")]
    [DataRow("application/vnd.oasis.opendocument.graphics")]
    public void Detect_FlatOpenDocumentOfAnotherType_IsOtherOdf(string mimeType)
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(Fodp(mimeType, "<office:body><office:text/></office:body>")));

        Assert.AreEqual(DetectedFormat.OtherOdf, result.Format);
        Assert.AreEqual(ContainerKind.Xml, result.Container);
    }

    [TestMethod]
    public void Detect_FlatOpenDocumentWithoutAMimeTypeButAPresentationBody_IsFodpWithHighConfidence()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(Fodp(string.Empty)));

        Assert.AreEqual(DetectedFormat.Fodp, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
    }

    [TestMethod]
    public void Detect_FlatOpenDocumentWithoutAMimeTypeOrABody_IsOtherOdfWithLowConfidence()
    {
        DetectionResult result = FormatDetector.Detect(Encoding.UTF8.GetBytes(Fodp(string.Empty, "<office:body><office:text/></office:body>")));

        Assert.AreEqual(DetectedFormat.OtherOdf, result.Format);
        Assert.AreEqual(DetectionConfidence.Low, result.Confidence);
    }

    [TestMethod]
    public void Detect_DocumentRootOfAnotherNamespace_IsNotOpenDocument()
    {
        string xml = "<office:document xmlns:office=\"urn:not-odf\" office:mimetype=\"" + OdpMime + "\"/>";

        Assert.AreEqual(DetectedFormat.Unknown, FormatDetector.Detect(Encoding.UTF8.GetBytes(xml)).Format);
    }

    [TestMethod]
    public void Detect_FlatOpenDocumentWithADocumentType_StillIsFodp()
    {
        string fodp = Fodp(OdpMime);
        string xml = string.Concat("<?xml version=\"1.0\"?>\n<!DOCTYPE office:document [<!ENTITY nbsp \"&#160;\">]>\n", fodp.AsSpan(fodp.IndexOf('\n', StringComparison.Ordinal) + 1));

        Assert.AreEqual(DetectedFormat.Fodp, FormatDetector.Detect(Encoding.UTF8.GetBytes(xml)).Format);
    }

    // ------------------------------------------------------------------ SVG

    [TestMethod]
    [DataRow("utf-8")]
    [DataRow("utf-8-bom")]
    [DataRow("utf-16-le-bom")]
    [DataRow("utf-16-be-bom")]
    public void Detect_SvgDocument_IsAnImage(string kind)
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- made by hand -->\n<svg xmlns=\"" + SvgNamespace + "\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>";
        byte[] bytes = kind switch
        {
            "utf-8" => Encoding.UTF8.GetBytes(xml),
            "utf-8-bom" => Utf8Bom(xml),
            "utf-16-le-bom" => Encode(xml.Replace("UTF-8", "UTF-16", StringComparison.Ordinal), new UnicodeEncoding(false, true), true),
            _ => Encode(xml.Replace("UTF-8", "UTF-16", StringComparison.Ordinal), new UnicodeEncoding(true, true), true),
        };

        DetectionResult result = FormatDetector.Detect(bytes, "logo.svg");

        Assert.AreEqual(DetectedFormat.Image, result.Format, kind + ": " + string.Join("; ", result.Evidence));
        Assert.AreEqual(ContainerKind.Image, result.Container);
        Assert.AreEqual("image/svg+xml", result.MediaType);
    }

    [TestMethod]
    public void Detect_SvgWithAPrefixAndADocumentType_IsAnImage()
    {
        string xml = "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">\n<s:svg xmlns:s=\"" + SvgNamespace + "\"/>";

        DetectionResult result = FormatDetector.Detect(Utf8Bom(xml));

        Assert.AreEqual(DetectedFormat.Image, result.Format);
        Assert.AreEqual("image/svg+xml", result.MediaType);
    }

    [TestMethod]
    public void Detect_SvgRootInAnotherNamespaceWithAByteOrderMark_IsNotSvgForTheXmlClassifier()
    {
        // The classifier wants the SVG namespace (spec 06 section 6.13); the sniffer's looser scan may still find the image, so the
        // classifier is looked at directly.
        byte[] bytes = Utf8Bom("<svg xmlns=\"urn:other\"/>");
        var context = new DetectionContext(bytes, bytes.Length, null, 0, null, null);

        Assert.IsNull(new XmlClassifier().Classify(context));
    }

    // ------------------------------------------------------------------ HTML

    [TestMethod]
    [DataRow("<!DOCTYPE html>\n<html lang=\"en\"><head><title>t</title></head><body/></html>", DetectionConfidence.Certain)]
    [DataRow("<HTML><BODY>text</BODY></HTML>", DetectionConfidence.High)]
    [DataRow("<html>", DetectionConfidence.High)]
    [DataRow("  \r\n\t<!-- generated -->\n<html lang=en>", DetectionConfidence.High)]
    [DataRow("<!doctype html><body>text</body>", DetectionConfidence.Certain)]
    [DataRow("<!DOCTYPE HTML PUBLIC \"-//W3C//DTD HTML 4.01//EN\" \"http://www.w3.org/TR/html4/strict.dtd\"><head></head>", DetectionConfidence.Certain)]
    public void Detect_HtmlWithAByteOrderMark_IsHtml(string markup, DetectionConfidence confidence)
    {
        DetectionResult result = FormatDetector.Detect(Utf8Bom(markup), "page.htm");

        Assert.AreEqual(DetectedFormat.Html, result.Format, string.Join("; ", result.Evidence));
        Assert.AreEqual(ContainerKind.Xml, result.Container);
        Assert.AreEqual(confidence, result.Confidence);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE html><html>")]
    [DataRow("\n   <html>")]
    public void Detect_HtmlWithoutAByteOrderMark_IsHtml(string markup)
    {
        Assert.AreEqual(DetectedFormat.Html, FormatDetector.Detect(Encoding.UTF8.GetBytes(markup)).Format);
    }

    [TestMethod]
    public void Detect_HtmlInUtf16WithAByteOrderMark_IsHtmlNotAnAudioFrame()
    {
        // FF FE followed by a space: the bytes of an MPEG frame header, which the byte order mark settles.
        byte[] bytes = Encode("<!DOCTYPE html><html><body>x</body></html>", new UnicodeEncoding(false, true), true);

        Assert.AreEqual(DetectedFormat.Html, FormatDetector.Detect(bytes).Format);
    }

    [TestMethod]
    public void Detect_XhtmlWithADeclarationAndANamespace_IsHtml()
    {
        string plain = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><html xmlns=\"http://www.w3.org/1999/xhtml\"><body/></html>";
        string prefixed = "<?xml version=\"1.0\"?><h:html xmlns:h=\"http://www.w3.org/1999/xhtml\"/>";

        Assert.AreEqual(DetectedFormat.Html, FormatDetector.Detect(Utf8Bom(plain)).Format);
        Assert.AreEqual(DetectedFormat.Html, FormatDetector.Detect(Utf8Bom(prefixed)).Format);
    }

    [TestMethod]
    public void Detect_HtmlTagInsideAnotherDocument_IsNotHtml()
    {
        Assert.AreEqual(DetectedFormat.Unknown, FormatDetector.Detect(Utf8Bom("<notes>write <html> here</notes>")).Format);
    }

    // ------------------------------------------------------------------ PDF, RTF and what stays unknown

    [TestMethod]
    public void Detect_PdfAndRtf_AreToldBySignatureNotByTheXmlClassifier()
    {
        Assert.AreEqual(DetectedFormat.Pdf, FormatDetector.Detect("%PDF-1.7\n<html>"u8).Format);
        Assert.AreEqual(DetectedFormat.Rtf, FormatDetector.Detect("{\\rtf1\\ansi <html>"u8).Format);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   \r\n  ")]
    [DataRow("just some plain text")]
    [DataRow("{\"json\": true}")]
    [DataRow("<notes>an XML document of another kind</notes>")]
    [DataRow("<?xml version=\"1.0\"?><package/>")]
    [DataRow("<!-- only a comment -->")]
    [DataRow("<</>>")]
    [DataRow("<")]
    public void Detect_TextThatIsNoKnownFormat_IsUnknownWithEvidence(string text)
    {
        foreach (byte[] bytes in new[] { Encoding.UTF8.GetBytes(text), Utf8Bom(text) })
        {
            DetectionResult result = FormatDetector.Detect(bytes);

            Assert.AreEqual(DetectedFormat.Unknown, result.Format, text);
            Assert.IsNotEmpty(result.Evidence);
        }
    }

    [TestMethod]
    public void Detect_RandomBytesAndRandomMarkup_NeverThrowsAndNeverClaimsAFormat()
    {
        Random random = TestRandom.Create();
        byte[] buffer = new byte[600];
        for (int round = 0; round < 500; round++)
        {
            random.NextBytes(buffer);
            if (round % 3 == 0)
            {
                buffer[0] = (byte)'<';
            }

            if (round % 3 == 1)
            {
                "﻿<?xml version=\"1.0\"?>"u8.CopyTo(buffer);
            }

            DetectionResult result = FormatDetector.Detect(buffer);

            Assert.IsTrue(result.Format is DetectedFormat.Unknown or DetectedFormat.Image or DetectedFormat.OtherZip or DetectedFormat.OtherCfb or DetectedFormat.Pdf or DetectedFormat.Rtf, round + ": " + result.Format);
        }
    }

    [TestMethod]
    public void Detect_ProloguesThatNeverEnd_AreBoundedAndUnknown()
    {
        string comments = string.Concat(Enumerable.Repeat("<!--c-->", 5000));
        string instructions = string.Concat(Enumerable.Repeat("<?a b?>", 5000));
        string attributes = "<root " + string.Concat(Enumerable.Repeat("a=\"1\" ", 20_000));

        Assert.AreEqual(DetectedFormat.Unknown, FormatDetector.Detect(Encoding.UTF8.GetBytes(comments)).Format);
        Assert.AreEqual(DetectedFormat.Unknown, FormatDetector.Detect(Encoding.UTF8.GetBytes(instructions)).Format);
        Assert.AreEqual(DetectedFormat.Unknown, FormatDetector.Detect(Encoding.UTF8.GetBytes(attributes)).Format);
    }

    // ------------------------------------------------------------------ the detector around the classifier

    [TestMethod]
    public void Detect_NonSeekableFlatOpc_ReplaysTheWholeInput()
    {
        byte[] bytes = Encode(FlatOpc(), new UnicodeEncoding(false, true), true);
        using Stream stream = TestStreams.NonSeekable(new MemoryStream(bytes));

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.IsNotNull(result.Replay);
        using var copy = new MemoryStream();
        result.Replay.CopyTo(copy);
        CollectionAssert.AreEqual(bytes, copy.ToArray());
    }

    [TestMethod]
    public void Detect_SeekableFlatOpc_LooksOnlyAtThe64KiBPrefix()
    {
        // The presentation part comes after more than 64 KiB of another part: only the prefix is looked at, so the main part is not seen.
        var builder = new FlatOpcBuilder { ApplicationProgId = null };
        builder.AddPart("/media/big.bin", "application/octet-stream", new byte[100_000]);
        builder.AddPart("/ppt/presentation.xml", PresentationMain, "<main xmlns=\"urn:test\"/>");
        using var stream = new MemoryStream(builder.Build());
        stream.Position = 0;

        DetectionResult result = FormatDetector.Detect(stream);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual(DetectionConfidence.High, result.Confidence);
        Assert.IsNull(result.MainPartContentType);
        Assert.AreEqual(0, stream.Position);
    }

    [TestMethod]
    public void Detect_FlatOpcUnderTheWrongExtension_ReportsPS0680AndTheContentWins()
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(FlatOpc()));

        DetectionResult result = FormatDetector.Detect(stream, "deck.pptx", scope);

        Assert.AreEqual(DetectedFormat.FlatOpcPresentation, result.Format);
        Assert.AreEqual("PS0680", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    public void Detect_FlatOpcAndFodpUnderTheirOwnExtensions_ReportNothing()
    {
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));

        _ = FormatDetector.Detect(new MemoryStream(Encoding.UTF8.GetBytes(Fodp(OdpMime))), "deck.fodp", scope);
        _ = FormatDetector.Detect(new MemoryStream(Encoding.UTF8.GetBytes(FlatOpc())), "deck.xml", scope);

        Assert.IsEmpty(sink.Diagnostics);
    }
}
