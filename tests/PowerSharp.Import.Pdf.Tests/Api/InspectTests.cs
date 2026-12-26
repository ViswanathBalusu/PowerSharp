// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Api;

/// <summary>Tests of <see cref="PdfImporter.Inspect"/> (T31.06.06): every field, the JSON text, passwords, limits, and that no image is decoded.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-111")]
[Requirement("FR-IMP-478")]
public sealed class InspectTests
{
    private const string Scan = "q 200 0 0 100 0 0 cm /Im Do Q";

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    // The image has a JPEG filter over bytes that are not one, so that decoding it would be noticed.
    private static byte[] File()
    {
        return PdfTestDocument.File(
            ("<< /Type /Catalog /Version /1.9 /Pages 2 0 R /Lang (de-CH) /MarkInfo << /Marked true >> /StructTreeRoot << >> /Metadata 13 0 R >>", null),
            ("<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /MediaBox [0 0 200 100] /Resources 6 0 R >>", null),
            ("<< /Type /Page /Contents 7 0 R /Rotate 90 /UserUnit 2 /Annots [<< /Subtype /Link >> 99 0 R << >>] >>", null),
            ("<< /Type /Page /Contents 8 0 R >>", null),
            ("<< /Type /Page /Resources << /Font << /F1 9 0 R /F3 12 0 R >> /XObject << /Fm 10 0 R >> >> /Contents 11 0 R >>", null),
            ("<< /XObject << /Im 14 0 R /Fm 10 0 R >> /Font << /F1 9 0 R >> >>", null),
            ("<< >>", Bytes("BT /F1 12 Tf (Hello) Tj ET /Fm Do")),
            ("<< >>", Bytes(Scan)),
            ("<< /Type /Font /Subtype /TrueType /BaseFont /ABCDEF+Arial /FontDescriptor << /FontFile2 15 0 R >> /ToUnicode 15 0 R >>", null),
            ("<< /Type /XObject /Subtype /Form /Matrix [0.5 0 0 0.5 0 0] /Resources << /XObject << /Im 14 0 R /Fm 10 0 R >> /Font << /F2 << /Subtype /Type0 /BaseFont /Song /DescendantFonts [<< >>] >> >> >> >>", Bytes("/Im Do /Fm Do")),
            ("<< >>", Bytes("[()] TJ /Fm Do BI /W 1 /H 1 /BPC 8 /CS /G ID x EI 5 frob")),
            ("<< /Type /Font /Subtype /Type3 >>", null),
            ("<< /Type /Metadata >>", Bytes("<r:RDF xmlns:r='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><r:Description xmlns:d='http://purl.org/dc/elements/1.1/' d:title='T\u202E&lt;/x>'/></r:RDF>".Replace("\u202E", "&#x202E;", StringComparison.Ordinal))),
            ("<< /Type /XObject /Subtype /Image /Width 10 /Height 10 /Filter /DCTDecode /ColorSpace /DeviceRGB /BitsPerComponent 8 >>", Bytes("not a jpeg")),
            ("<< >>", Bytes("font")));
    }

    private static PdfSourceInfo Inspect(byte[] file, PdfInspectOptions? options = null)
    {
        using var stream = new MemoryStream(file);
        return PdfImporter.Inspect(stream, options);
    }

    [TestMethod]
    public void EveryField_IsFilled()
    {
        var sink = new CollectingDiagnosticsSink();
        PdfSourceInfo info = Inspect(File(), new PdfInspectOptions { Diagnostics = DiagnosticsOptions.Default with { Sink = sink } });

        Assert.AreEqual("1.9", info.PdfVersion);
        Assert.AreEqual(3, info.PageCount);
        Assert.IsFalse(info.Encrypted);
        Assert.IsNull(info.Encryption);
        Assert.AreEqual(PdfPermissions.All, info.Permissions);
        Assert.IsTrue(info.Tagged);
        Assert.AreEqual("de-CH", info.Language);
        Assert.AreEqual("T\u202E</x>", info.Info.Title);
        Assert.IsTrue(info.Repaired);

        // The form paints one image and, in a loop, itself.
        Assert.AreEqual(new PdfPageInfo(1, new SizeF(200, 400), 90, true, false, 1, 2, 7), info.Pages[0]);
        Assert.AreEqual(new PdfPageInfo(2, new SizeF(200, 100), 0, false, true, 1, 0, 4), info.Pages[1]);
        Assert.AreEqual(new PdfPageInfo(3, new SizeF(200, 100), 0, false, false, 2, 0, 5), info.Pages[2], "An empty string is no text, and the images are small.");

        string[] fonts = [.. info.Fonts.Select(static font => $"{font.Name}|{font.Subtype}|{font.Embedded}|{font.HasToUnicode}|{string.Join(',', font.Pages)}")];
        Assert.AreEqual("|Type3|True|False|3;Arial|TrueType|True|True|1,2,3;Song|Type0|False|False|1,2,3", string.Join(';', fonts));

        // Nothing was decoded: a broken image would give PS3106 or PS3113.
        string[] codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).Order()];
        Assert.AreEqual("PS3101 PS3103 PS3107", string.Join(' ', codes));
    }

    [TestMethod]
    public void Json_IsDeterministicAndEscaped()
    {
        string json = Inspect(File()).ToJson();

        Assert.AreEqual(json, Inspect(File()).ToJson());
        Assert.StartsWith("{\"pdfVersion\":\"1.9\",\"pageCount\":3,\"encrypted\":false,\"encryption\":null,\"permissions\":\"all\",\"tagged\":true,\"language\":\"de-CH\",", json);
        Assert.Contains("\"title\":\"T\\u202E\\u003C/x\\u003E\"", json);
        Assert.Contains("{\"number\":1,\"sizePoints\":{\"width\":200,\"height\":400}", json);
        Assert.EndsWith("\"repaired\":true}", json);
    }

    [TestMethod]
    public void EncryptedFiles_TellTheirPermissions()
    {
        (string encryption, string cipher) = EmptyPasswordFile.Create("owner");
        byte[] file = Bytes(
            "%PDF-1.4\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj 2 0 obj << /Type /Pages /Kids [] >> endobj "
            + $"7 2 obj << /Title <{cipher}> >> endobj trailer << /Root 1 0 R /Info 7 2 R /Encrypt {encryption} /ID [<{EncryptionVector.FileId}>] >>");

        PdfSourceInfo user = Inspect(file);
        Assert.AreEqual(new PdfEncryptionInfo("RC4", 40, 2, false), user.Encryption);
        Assert.AreEqual((PdfPermissions)EncryptionVector.Permissions & PdfPermissions.All, user.Permissions);
        Assert.AreEqual(EncryptionVector.Text, user.Info.Title);

        using var password = SecretValue.FromChars("owner");
        PdfSourceInfo owner = Inspect(file, new PdfInspectOptions { Password = password });
        Assert.IsTrue(owner.Encryption!.OpenedAsOwner);
        Assert.AreEqual(PdfPermissions.All, owner.Permissions);
    }

    [TestMethod]
    public void Options_DoNotShowThePassword()
    {
        using var secret = SecretValue.FromChars("secret");
        Assert.DoesNotContain("secret", new PdfInspectOptions { Password = secret }.ToString());
        Assert.AreEqual(PdfInspectOptions.Default.ToString(), new PdfInspectOptions().ToString());
    }

    [TestMethod]
    public void BadInput_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PdfImporter.Inspect(null!));
        var closed = new MemoryStream();
        closed.Dispose();
        _ = Assert.ThrowsExactly<ArgumentException>(() => PdfImporter.Inspect(closed));
        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => Inspect([1, 2, 3]));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Inspect(File(), new PdfInspectOptions { Limits = new PdfImportLimits { MaxFileBytes = 100 } }));

        using var source = new CancellationTokenSource();
        source.Cancel();
        using var stream = new MemoryStream(File());
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => PdfImporter.Inspect(stream, null, source.Token));
    }

    [TestMethod]
    public void FormsAndOperators_AreBounded()
    {
        // Twenty forms that each paint the next one twice: a million operators, counted without reading a form twice.
        const int Forms = 20;
        (string, byte[]?)[] forms = [.. Enumerable.Range(5, Forms).Select(static number =>
            ($"<< /Subtype /Form /Resources << /XObject << /A {number + 1} 0 R >> >> >>", (byte[]?)Bytes("/A Do /A Do")))];
        PdfSourceInfo info = Inspect(PdfTestDocument.File(PdfTestDocument.PageObjects(Bytes("/A Do"), "/XObject << /A 5 0 R >>", forms)));
        Assert.AreEqual((1 << (Forms + 1)) - 1, info.Pages.Single().ApproximateOperatorCount);

        var limits = new PdfImportLimits { MaxOperatorsPerPage = 5 };
        info = Inspect(PdfTestDocument.File(PdfTestDocument.PageObjects(Bytes("q q q q q q q"), string.Empty)), new PdfInspectOptions { Limits = limits });
        Assert.AreEqual(5, info.Pages.Single().ApproximateOperatorCount);
    }
}
