// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats;

#pragma warning disable CA1859 // The tests exercise the interface contract, not the concrete fakes.

/// <summary>Tests of the format-neutral reader and writer contracts and of <see cref="DocumentFormat"/> (T01.09.01, IR-ARC-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-007")]
public sealed class FormatInterfaceTests
{
    // ---- DocumentFormat ----

    [TestMethod]
    public void DocumentFormat_Default_IsUnknown()
    {
        DocumentFormat value = default;

        Assert.AreEqual(nameof(DocumentFormat.Unknown), value.ToString());
    }

    [TestMethod]
    public void DocumentFormat_Members_CoverTheNativeFormatsOfSpec00()
    {
        string[] expected =
        [
            "Unknown", "Pptx", "Pptm", "Ppsx", "Ppsm", "Potx", "Potm", "PptxFlatXml",
            "Ppt", "Pps", "Pot", "Ppt95", "Odp", "Otp", "Fodp",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<DocumentFormat>());
    }

    [TestMethod]
    public void DocumentFormat_Values_AreDistinct()
    {
        DocumentFormat[] values = Enum.GetValues<DocumentFormat>();

        Assert.AreEqual(values.Length, values.Distinct().Count());
    }

    // ---- Interface shape ----

    [TestMethod]
    [DataRow(typeof(IPresentationReader))]
    [DataRow(typeof(IPresentationWriter))]
    public void Interfaces_AreAdvancedInEditors(Type type)
    {
        EditorBrowsableAttribute? attribute = type.GetCustomAttribute<EditorBrowsableAttribute>();

        Assert.IsNotNull(attribute);
        Assert.AreEqual(EditorBrowsableState.Advanced, attribute.State);
        Assert.AreEqual("PowerSharp.Formats", type.Namespace);
        Assert.IsTrue(type.IsPublic);
    }

    // ---- Fake reader ----

    [TestMethod]
    public void FakeReader_Read_RecordsCallAndReturnsPresentation()
    {
        var reader = new FakePresentationReader(DocumentFormat.Pptx, DocumentFormat.Pptm);
        IPresentationReader contract = reader;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("payload"));
        var options = new LoadOptions();

        Presentation presentation = contract.Read(stream, DocumentFormat.Pptm, options);

        Assert.AreSame(reader.LastResult, presentation);
        Assert.AreEqual(1, reader.Calls.Count);
        Assert.AreEqual(DocumentFormat.Pptm, reader.Calls[0].Format);
        Assert.AreSame(options, reader.Calls[0].Options);
        Assert.AreEqual("payload", reader.Calls[0].Content);
        Assert.IsFalse(reader.Calls[0].IsAsync);
        Assert.IsTrue(stream.CanRead, "A reader does not close the stream.");
    }

    [TestMethod]
    public async Task FakeReader_ReadAsync_RecordsCallAndReturnsPresentation()
    {
        var reader = new FakePresentationReader(DocumentFormat.Odp);
        IPresentationReader contract = reader;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("odp"));

        Presentation presentation = await contract.ReadAsync(stream, DocumentFormat.Odp, new LoadOptions(), CancellationToken.None);

        Assert.AreSame(reader.LastResult, presentation);
        Assert.IsTrue(reader.Calls[0].IsAsync);
        Assert.AreEqual("odp", reader.Calls[0].Content);
    }

    [TestMethod]
    public void FakeReader_Read_FormatOutsideFormats_ThrowsArgumentException()
    {
        IPresentationReader reader = new FakePresentationReader(DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot);
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => reader.Read(stream, DocumentFormat.Odp, new LoadOptions()));
    }

    // ---- Fake writer ----

    [TestMethod]
    public void FakeWriter_Write_RecordsCallAndWritesBytes()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Pptx);
        IPresentationWriter contract = writer;
        var presentation = new Presentation();
        using var stream = new MemoryStream();
        var options = new SaveOptions();

        contract.Write(presentation, stream, DocumentFormat.Pptx, options);

        Assert.AreEqual("fake:Pptx", Encoding.UTF8.GetString(stream.ToArray()));
        Assert.AreEqual(1, writer.Calls.Count);
        Assert.AreSame(presentation, writer.Calls[0].Presentation);
        Assert.AreEqual(DocumentFormat.Pptx, writer.Calls[0].Format);
        Assert.AreSame(options, writer.Calls[0].Options);
        Assert.IsTrue(stream.CanWrite, "A writer does not close the stream.");
    }

    [TestMethod]
    public async Task FakeWriter_WriteAsync_WritesBytesAndHonoursCancellation()
    {
        IPresentationWriter writer = new FakePresentationWriter(DocumentFormat.Fodp);
        var presentation = new Presentation();
        using var stream = new MemoryStream();

        await writer.WriteAsync(presentation, stream, DocumentFormat.Fodp, new SaveOptions(), CancellationToken.None);

        Assert.AreEqual("fake:Fodp", Encoding.UTF8.GetString(stream.ToArray()));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(async () =>
            await writer.WriteAsync(presentation, stream, DocumentFormat.Fodp, new SaveOptions(), cancelled.Token));
    }

    [TestMethod]
    public void FakeWriter_Write_FormatOutsideFormats_ThrowsArgumentException()
    {
        IPresentationWriter writer = new FakePresentationWriter(DocumentFormat.Pptx);
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => writer.Write(new Presentation(), stream, DocumentFormat.Odp, new SaveOptions()));
    }

    [TestMethod]
    public void Fakes_Formats_NeverContainUnknown()
    {
        IPresentationReader reader = new FakePresentationReader(DocumentFormat.Pptx);
        IPresentationWriter writer = new FakePresentationWriter(DocumentFormat.Pptx);

        Assert.IsFalse(reader.Formats.Contains(DocumentFormat.Unknown));
        Assert.IsFalse(writer.Formats.Contains(DocumentFormat.Unknown));
    }
}
