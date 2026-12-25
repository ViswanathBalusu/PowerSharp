// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfHeader"/> and <see cref="PdfVersion"/> (T31.02.06, FR-IMP-032): the header within the first 1,024 bytes (ISO 32000-2 section 7.5.2)
/// and the catalog's <c>/Version</c>, which overrides it when later (section 7.7.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-032")]
public sealed class PdfHeaderTests
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
    private static readonly PdfNameTable s_names = new();

    private static byte[] Latin1(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private static ImportDiagnosticAggregator NewAggregator()
    {
        return new ImportDiagnosticAggregator(new DiagnosticsReporter(new CollectingDiagnosticsSink()), "test");
    }

    [TestMethod]
    public void Header_AtTheStart_GivesTheVersion()
    {
        Assert.IsTrue(PdfHeader.TryFind(Latin1("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n1 0 obj"), out PdfHeader header, out bool recovered));

        Assert.AreEqual(0, header.Offset);
        Assert.AreEqual(new PdfVersion(1, 7), header.Version);
        Assert.IsFalse(recovered);
        Assert.AreEqual(new PdfVersion(2, 0), PdfHeader.Find(Latin1("%PDF-2.0\r"), null)!.Value.Version);
    }

    [TestMethod]
    public void Header_AfterLeadingBytes_GivesItsOffset()
    {
        byte[] file = Latin1(new string('x', 100) + "%PDF-1.4\n");

        Assert.IsTrue(PdfHeader.TryFind(file, out PdfHeader header, out _));
        Assert.AreEqual(100, header.Offset);
        Assert.AreEqual(new PdfVersion(1, 4), header.Version);
    }

    [TestMethod]
    public void Header_MustStartWithinTheFirst1024Bytes()
    {
        Assert.IsTrue(PdfHeader.TryFind(Latin1(new string(' ', 1023) + "%PDF-1.5\n"), out PdfHeader last, out _));
        Assert.AreEqual(1023, last.Offset);
        Assert.AreEqual(new PdfVersion(1, 5), last.Version);

        Assert.IsFalse(PdfHeader.TryFind(Latin1(new string(' ', 1024) + "%PDF-1.5\n"), out _, out _));
        Assert.IsNull(PdfHeader.Find(Latin1(new string(' ', 1024) + "%PDF-1.5\n"), null));
    }

    [TestMethod]
    public void NoHeader_IsNotFound()
    {
        Assert.IsFalse(PdfHeader.TryFind([], out _, out bool recovered));
        Assert.IsFalse(recovered);
        Assert.IsFalse(PdfHeader.TryFind(Latin1("%PDF"), out _, out _));
        Assert.IsFalse(PdfHeader.TryFind(Latin1("1 0 obj << >> endobj"), out _, out _));
    }

    [TestMethod]
    [DataRow("%PDF-1")]
    [DataRow("%PDF-1.")]
    [DataRow("%PDF-x.y")]
    [DataRow("%PDF-")]
    [DataRow("%PDF-1.12345")]
    public void Header_WithoutAReadableVersion_IsFoundWithPS3104(string text)
    {
        ImportDiagnosticAggregator aggregator = NewAggregator();
        PdfHeader? header = PdfHeader.Find(Latin1(text), aggregator);

        Assert.IsNotNull(header, text);
        Assert.AreEqual(0, header.Value.Offset);
        Assert.IsNull(header.Value.Version, text);
        Assert.AreEqual(1, aggregator.GetCount(s_ps3104), text);
    }

    [TestMethod]
    public void Version_ParsesAndOrders()
    {
        Assert.IsTrue(PdfVersion.TryParse("1.10"u8, out PdfVersion ten));
        Assert.AreEqual(new PdfVersion(1, 10), ten);
        Assert.IsTrue(ten > new PdfVersion(1, 9));
        Assert.IsTrue(new PdfVersion(2, 0) > ten);
        Assert.IsTrue(new PdfVersion(1, 7) <= new PdfVersion(1, 7));
        Assert.IsTrue(new PdfVersion(1, 3) < new PdfVersion(1, 4));
        Assert.IsTrue(new PdfVersion(1, 4) >= new PdfVersion(1, 3));
        Assert.AreEqual("1.7", new PdfVersion(1, 7).ToString());
        Assert.IsFalse(PdfVersion.TryParse("1.7 "u8, out _));
        Assert.IsFalse(PdfVersion.TryParse("17"u8, out _));
        Assert.IsFalse(PdfVersion.TryParse(".7"u8, out _));
        Assert.IsFalse(PdfVersion.TryParse(""u8, out _));
    }

    [TestMethod]
    public void CatalogVersion_OverridesTheHeaderWhenLater()
    {
        var v14 = new PdfVersion(1, 4);
        var v20 = new PdfVersion(2, 0);
        PdfName catalog17 = s_names.InternDecoded("1.7"u8);

        Assert.AreEqual(new PdfVersion(1, 7), PdfHeader.ResolveVersion(v14, catalog17));
        Assert.AreEqual(v20, PdfHeader.ResolveVersion(v20, catalog17));
        Assert.AreEqual(new PdfVersion(1, 7), PdfHeader.ResolveVersion(null, catalog17));
        Assert.AreEqual(v14, PdfHeader.ResolveVersion(v14, null));
        Assert.IsNull(PdfHeader.ResolveVersion(null, null));
    }

    // The object store resolves an entry that is absent to the null object, so this is every file without a /Version.
    [TestMethod]
    public void CatalogVersion_ThatIsNull_IsAbsent()
    {
        ImportDiagnosticAggregator aggregator = NewAggregator();
        var v14 = new PdfVersion(1, 4);

        Assert.AreEqual(v14, PdfHeader.ResolveVersion(v14, PdfNull.Instance, aggregator));
        Assert.AreEqual(0, aggregator.GetCount(s_ps3104));
    }

    [TestMethod]
    public void CatalogVersion_ThatIsNotAVersionName_IsIgnoredWithPS3104()
    {
        ImportDiagnosticAggregator aggregator = NewAggregator();
        var v14 = new PdfVersion(1, 4);

        Assert.AreEqual(v14, PdfHeader.ResolveVersion(v14, s_names.InternDecoded("abc"u8), aggregator));
        Assert.AreEqual(v14, PdfHeader.ResolveVersion(v14, new PdfReal(1.7), aggregator));
        Assert.AreEqual(v14, PdfHeader.ResolveVersion(v14, PdfString.Create("1.7"u8, isHex: false), aggregator));
        Assert.AreEqual(3, aggregator.GetCount(s_ps3104));
    }
}
