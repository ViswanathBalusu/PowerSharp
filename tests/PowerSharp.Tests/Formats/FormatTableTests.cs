// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats;

/// <summary>
/// Tests of the registration of the PPTX family in the static format table (T21.09.05; spec 21 IR-PPTX-002, spec 01 IR-ARC-007): the six variants and flat
/// OPC XML are served by one reader and one writer that the table names directly, and the entry points report that the presentation-level stages of
/// chapter 21 have not landed. The expected formats are the seven of spec 21 section 5.1 (FR-PPTX-001, FR-PPTX-003) typed here, not read from the table.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-PPTX-002")]
public sealed class FormatTableTests
{
    private static readonly DocumentFormat[] s_family =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm,
        DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
    ];

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Ppsm)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Potm)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    public void TheBuiltInTableServesEveryFormatOfThePptxFamilyWithOneReaderAndWriter(DocumentFormat format)
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(format);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(format);

        CollectionAssert.AreEquivalent(s_family, reader.Formats.ToArray());
        CollectionAssert.AreEquivalent(s_family, writer.Formats.ToArray());
        Assert.AreSame((object)reader, writer, "One class reads and writes the family.");
        Assert.AreSame(FormatTable.BuiltIn.GetReader(DocumentFormat.Pptx), reader);
    }

    [TestMethod]
    public void ThePptxEntriesAreNotTheStubOfAnotherEpic()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Pptx);

        Assert.AreSame(PptxFormat.Instance, reader);
        Assert.AreNotSame(reader, FormatTable.BuiltIn.GetReader(DocumentFormat.Ppt));
        Assert.AreNotSame(reader, FormatTable.BuiltIn.GetReader(DocumentFormat.Odp));
        Assert.AreNotSame(reader, FormatTable.BuiltIn.GetReader(DocumentFormat.Fodp));
        Assert.AreNotSame((object)reader, FormatTable.BuiltIn.GetWriter(DocumentFormat.Odp));
    }

    [TestMethod]
    public void TheFormatsOfTheFamily_AreListedOnceAndNeverUnknown()
    {
        IReadOnlyList<DocumentFormat> formats = PptxFormat.Instance.Formats;

        Assert.HasCount(7, formats);
        Assert.AreEqual(formats.Count, formats.Distinct().Count());
        Assert.DoesNotContain(DocumentFormat.Unknown, formats);
        Assert.DoesNotContain(DocumentFormat.Ppt95, formats);
        foreach (DocumentFormat format in formats)
        {
            Assert.IsTrue(PptxVariants.IsPptxFamily(format), format.ToString());
        }
    }

    [TestMethod]
    public void NoFormatIsServedByTwoReadersOrTwoWriters()
    {
        foreach (DocumentFormat format in Enum.GetValues<DocumentFormat>())
        {
            Assert.IsLessThanOrEqualTo(1, FormatTable.BuiltIn.Readers.Count(reader => reader.Formats.Contains(format)), format.ToString());
            Assert.IsLessThanOrEqualTo(1, FormatTable.BuiltIn.Writers.Count(writer => writer.Formats.Contains(format)), format.ToString());
        }
    }

    [TestMethod]
    [DataRow("deck.pptx", DocumentFormat.Pptx)]
    [DataRow("macros.PPTM", DocumentFormat.Pptm)]
    [DataRow("show.ppsx", DocumentFormat.Ppsx)]
    [DataRow("show.ppsm", DocumentFormat.Ppsm)]
    [DataRow("template.potx", DocumentFormat.Potx)]
    [DataRow("C:\\work\\template.Potm", DocumentFormat.Potm)]
    [DataRow("flat.xml", DocumentFormat.PptxFlatXml)]
    public void TheExtensionsOfTheFamilyAreMappedToTheRegisteredReader(string path, DocumentFormat expected)
    {
        DocumentFormat format = FormatTable.FromExtension(path);

        Assert.AreEqual(expected, format);
        Assert.AreSame(PptxFormat.Instance, FormatTable.BuiltIn.GetReader(format));
        Assert.AreSame(PptxFormat.Instance, FormatTable.BuiltIn.GetWriter(format));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Pptm)]
    [DataRow(DocumentFormat.Ppsx)]
    [DataRow(DocumentFormat.Ppsm)]
    [DataRow(DocumentFormat.Potx)]
    [DataRow(DocumentFormat.Potm)]
    [DataRow(DocumentFormat.PptxFlatXml)]
    public void ReadingAndWritingThroughTheEntryPointsReportThatTheStagesHaveNotLanded(DocumentFormat format)
    {
        using var input = new MemoryStream([0x00]);
        FeatureNotSupportedException read = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => Presentation.Load(input, new LoadOptions { Format = format }));
        StringAssert.Contains(read.Message, format.ToString(), StringComparison.Ordinal);
        StringAssert.Contains(read.Message, "E21", StringComparison.Ordinal);

        using var presentation = Presentation.Create();
        using var output = new MemoryStream();
        FeatureNotSupportedException write = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, format));
        StringAssert.Contains(write.Message, format.ToString(), StringComparison.Ordinal);
        Assert.AreEqual(0L, output.Length, "Nothing is written before the failure.");
    }

    [TestMethod]
    public async Task TheAsynchronousEntryPointsFailWithTheSameExceptionAndHonourCancellation()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Potx);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Potx);
        using var input = new MemoryStream([0x00]);
        using var output = new MemoryStream();
        using var presentation = Presentation.Create();

        await Assert.ThrowsExactlyAsync<FeatureNotSupportedException>(
            async () => await reader.ReadAsync(input, DocumentFormat.Potx, new LoadOptions(), CancellationToken.None));
        await Assert.ThrowsExactlyAsync<FeatureNotSupportedException>(
            async () => await writer.WriteAsync(presentation, output, DocumentFormat.Potx, new SaveOptions(), CancellationToken.None));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await reader.ReadAsync(input, DocumentFormat.Potx, new LoadOptions(), cancelled.Token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(
            async () => await writer.WriteAsync(presentation, output, DocumentFormat.Potx, new SaveOptions(), cancelled.Token));
    }

    [TestMethod]
    public void TheReaderAndWriterRejectAFormatOfAnotherFamily()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Pptx);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Pptx);
        using var input = new MemoryStream([0x00]);
        using var output = new MemoryStream();
        using var presentation = Presentation.Create();

        ArgumentException read = Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Ppt, new LoadOptions()));
        ArgumentException write = Assert.ThrowsExactly<ArgumentException>(() => writer.Write(presentation, output, DocumentFormat.Odp, new SaveOptions()));

        Assert.AreEqual("format", read.ParamName);
        Assert.AreEqual("format", write.ParamName);
        Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Unknown, new LoadOptions()));
        Assert.ThrowsExactly<ArgumentException>(() => reader.Read(input, DocumentFormat.Ppt95, new LoadOptions()));
    }

    [TestMethod]
    public void TheReaderAndWriterRejectMissingArguments()
    {
        IPresentationReader reader = FormatTable.BuiltIn.GetReader(DocumentFormat.Pptx);
        IPresentationWriter writer = FormatTable.BuiltIn.GetWriter(DocumentFormat.Pptx);
        using var stream = new MemoryStream();
        using var presentation = Presentation.Create();

        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Read(null!, DocumentFormat.Pptx, new LoadOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Read(stream, DocumentFormat.Pptx, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(null!, stream, DocumentFormat.Pptx, new SaveOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(presentation, null!, DocumentFormat.Pptx, new SaveOptions()));
        Assert.ThrowsExactly<ArgumentNullException>(() => writer.Write(presentation, stream, DocumentFormat.Pptx, null!));
    }
}
