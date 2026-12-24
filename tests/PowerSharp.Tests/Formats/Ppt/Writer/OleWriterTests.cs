// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Ole;
using PowerSharp.Tests.Pictures;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Tests of <see cref="OleWriter"/> (T22.20.05, FR-PPT-330, FR-PPT-331, FR-PPT-334). The storages are made here or by PowerPoint; none is ever opened by an application or run.</summary>
[TestClass]
public sealed class OleWriterTests
{
    private const string Code = "Attribute VB_Name = \"Module1\"\r\nSub Hello()\r\nEnd Sub\r\n";

    private static readonly Guid s_commandButton = new("D7053240-CE69-11CD-A777-00DD01143C57");
    private static readonly Guid s_worksheet = new("00020830-0000-0000-C000-000000000046");
    private static readonly byte[] s_control = [0, 2, 0x18, 0, 0x28, 0, 0, 0, 5, 0, 0, 0x80, .. "Click"u8];

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Write_Workbook_IsInThePackageStreamOfAStorage(bool isCompressed)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] workbook = CreateZip();
        _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(workbook, "book.xlsx"), Box);

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { CompressEmbeddedStorages = isCompressed });

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        WrittenRecord storage = written.Records.Single(static record => record.Type == RecordType.ExternalOleObjectStg);
        Assert.AreEqual(isCompressed ? 1 : 0, storage.Instance);
        OleObjectFrame frame = written.Presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        Assert.AreEqual("Excel.Sheet.12", frame.ProgId);
        Assert.IsTrue(frame.DisplayAsIcon);
        Assert.IsNotNull(frame.Preview);
        Assert.AreEqual(PptOleObjectKind.ExcelWorksheet, OleObjectMapper.GetKind(frame));
        using CompoundFile file = Open(DataOf(frame));
        Assert.AreEqual(s_worksheet, file.Root.ClassId);
        CollectionAssert.AreEqual(workbook, ObjectRecords.ReadAll(file.Root.GetStream("Package")!.OpenRead()));
        Assert.AreEqual("Microsoft Excel Worksheet", ((EmbeddedOle)frame.Source).Data.UserType);
    }

    [TestMethod]
    public void Write_PackageOfAnUnknownApplication_BecomesAPackageObject()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] content = CreateZip();
        BlobId blob = presentation.Blobs.Add(content);
        slide.Shapes.Shapes.Add(new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(blob, OleDataKind.OoxmlPackage) { Home = presentation, ObjectName = "drawing" }))
        {
            ProgId = "Vendor.Drawing.7",
            DeclaredTransform = new DeclaredTransform(new Point2D(Length.Zero, Length.Zero), new Size2D(Length.FromInches(1), Length.FromInches(1)), default, false, false),
        });

        var written = WrittenPpt.Write(presentation);

        OleObjectFrame frame = written.Presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        Assert.IsNull(frame.Preview);
        using CompoundFile file = Open(DataOf(frame));
        Assert.AreEqual(PackageObjectWriter.PackageClassId, file.Root.ClassId);
        CollectionAssert.AreEqual(content, ObjectRecords.ReadAll(((EmbeddedOle)frame.Source).Data.OpenNativeData()));
    }

    [TestMethod]
    [DataRow("file:///C:\\Data\\book.xlsx!Sheet1!R1C1:R4C3", true)]
    [DataRow("file:///C:\\Data\\book.xlsx", false)]
    [DataRow("file:///C:\\D\u00e4ta\\\u8868.xlsx", false)]
    [DataRow("file:///\\\\server\\share\\book.xlsx", true)]
    [DataRow("https://example.org/book.xlsx", true)]
    [DataRow("book.xlsx", false)]
    public void Write_Link_HasTheMonikerOfItsSource(string target, bool isAutomatic)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddOleObject(new Uri(target, UriKind.RelativeOrAbsolute), "Excel.Sheet.12", Box, isAutomatic);

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        var link = (LinkedOle)written.Presentation.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single().Source;
        Assert.AreEqual(isAutomatic, link.UpdateAutomatically);
        Assert.AreEqual(ActionWriter.ToPath(target), link.Target.OriginalString);
    }

    [TestMethod]
    public void Write_ObjectsOfPowerPoint_AreTheSame()
    {
        using Presentation presentation = PptCorpus.Load("ppt-ole");

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));

        // The numbers of the objects and storages are those of the file; everything else in the list is the same.
        WrittenRecord source = WrittenPpt.ReadCorpus("ppt-ole")[0][RecordType.ExternalObjectList];
        WrittenRecord actual = written.Document[RecordType.ExternalObjectList];
        CollectionAssert.AreEqual(DescribeList(source), DescribeList(actual));
        OleObjectFrame[] before = Frames(presentation);
        OleObjectFrame[] after = Frames(written.Presentation);
        Assert.HasCount(before.Length, after);
        for (int i = 0; i < before.Length; i++)
        {
            Assert.AreEqual(before[i].Source.GetType(), after[i].Source.GetType());
            if (before[i].Source is EmbeddedOle)
            {
                CollectionAssert.AreEqual(DataOf(before[i]), DataOf(after[i]));
            }
            else
            {
                Assert.AreEqual(before[i].Source, after[i].Source);
            }
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Write_ObjectWithoutUsableData_StaysAsItsPicture(bool isEmpty)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        OleObjectFrame frame = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(CreateZip(), "book.xlsx"), Box);
        BlobId blob = presentation.Blobs.Add(isEmpty ? [] : [1, 2, 3, 4]);
        frame.SetImported(new EmbeddedOle(new OleEmbeddedData(blob, OleDataKind.Unknown) { Home = presentation }), frame.Preview);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS0102");
        Assert.IsFalse(written.Document.Has(RecordType.ExternalObjectList));
        _ = Assert.IsInstanceOfType<PictureFrame>(written.Presentation.Slides[0].Shapes.Shapes.Single());
    }

    [TestMethod]
    [DataRow(ActiveXPersistence.Storage)]
    [DataRow(ActiveXPersistence.StreamInit)]
    public void Write_Control_IsReadBack(ActiveXPersistence persistence)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        byte[] data = persistence == ActiveXPersistence.Storage ? ObjectRecords.Cfb(s_commandButton, ("contents", s_control)) : [.. s_commandButton.ToByteArray(), .. s_control];
        AddControl(presentation, slide, persistence, data);

        var written = WrittenPpt.Write(presentation);

        Assert.IsEmpty(written.WriteCodes);
        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        WrittenRecord container = written.Document[RecordType.ExternalObjectList][RecordType.ExternalOleControl];
        Assert.AreEqual(written.Document.All.Where(static record => record.Type == RecordType.SlidePersistAtom).Last().Number(12), container[RecordType.ExternalOleControlAtom].Number(0));
        ActiveXControl control = written.Presentation.Slides[0].Controls.Single();
        Assert.AreEqual("Button", control.Name);
        Assert.AreEqual(s_commandButton, control.ClassId);
        Assert.AreEqual(slide.Controls[0].Frame, control.Frame);
        using CompoundFile file = Open(ObjectRecords.ReadAll(written.Presentation.Blobs.Get(control.BinaryData!.Value).OpenRead()));
        Assert.AreEqual(s_commandButton, file.Root.ClassId);
        CollectionAssert.AreEqual(s_control, ObjectRecords.ReadAll(file.Root.GetStream("contents")!.OpenRead()));
    }

    [TestMethod]
    public void Write_ControlWithAPropertyBag_IsReported()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        AddControl(presentation, slide, ActiveXPersistence.PropertyBag, null);

        var written = WrittenPpt.Write(presentation);

        WrittenRecord.AreEqual(written.WriteCodes, "PS0102");
        Assert.IsEmpty(written.Presentation.Slides[0].Controls);
        Assert.IsEmpty(written.Presentation.Slides[0].Shapes.Shapes);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Write_VbaProject_IsAStorageOfItsOwn(bool isCompressed)
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(CreateZip(), "book.xlsx"), Box);
        presentation.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = Code;

        var written = WrittenPpt.Write(presentation, new PptSaveOptions { CompressEmbeddedStorages = isCompressed });

        Assert.IsEmpty(written.ReadCodes, string.Join('\n', written.ReadMessages));
        Assert.AreEqual(1u, written.Document.All.Single(static record => record.Type == RecordType.VbaInfoAtom).Number(4));
        Assert.HasCount(2, written.Records.Where(static record => record.Type == RecordType.ExternalOleObjectStg).ToArray());
        Assert.IsTrue(VbaStorageLocator.HasMacros(written.Presentation));
        VbaModule module = written.Presentation.VbaProject!.Modules.Single();
        Assert.AreEqual("Module1", module.Name);
        Assert.AreEqual(Code, module.SourceCode);
    }

    [TestMethod]
    public void Write_ObjectsTwice_GivesTheSameBytes()
    {
        using Presentation presentation = CreateSlide(out Slide slide);
        _ = slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(CreateZip(), "book.xlsx"), Box);
        _ = slide.Shapes.Shapes.AddOleObject(new Uri("https://example.org/book.xlsx"), "Excel.Sheet.12", Box);
        AddControl(presentation, slide, ActiveXPersistence.StreamInit, s_control);
        presentation.EnsureVbaProject().Modules.AddStandardModule("Module1").SourceCode = Code;

        CollectionAssert.AreEqual(WrittenPpt.Write(presentation).File, WrittenPpt.Write(presentation).File);
    }

    private static Rect2D Box => PictureDeck.Box(914_400, 914_400, 1_828_800, 914_400);

    private static Presentation CreateSlide(out Slide slide)
    {
        var presentation = Presentation.Create();
        slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Shapes.Shapes.Clear();
        return presentation;
    }

    private static void AddControl(Presentation presentation, Slide slide, ActiveXPersistence persistence, byte[]? data)
    {
        var frame = new ShapeFrame(Length.FromInches(1), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1), Angle.Zero, false, false);
        Func<BlobId>? content = data is null ? null : () => presentation.Blobs.Add(data);
        slide.Controls.Add(new ActiveXControl("Button", s_commandButton, persistence, frame, null, content));
    }

    // Only the signature is looked at, so any ZIP archive stands for a package.
    private static byte[] CreateZip()
    {
        using var output = new MemoryStream();
        using (var archive = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true))
        {
            System.IO.Compression.ZipArchiveEntry entry = archive.CreateEntry("content.txt");
            entry.LastWriteTime = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using Stream stream = entry.Open();
            stream.Write("content"u8);
        }

        return output.ToArray();
    }

    private static CompoundFile Open(byte[] content)
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return CompoundFile.Open(new MemoryStream(content, writable: false), scope);
    }

    private static OleObjectFrame[] Frames(Presentation presentation)
    {
        return [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes).OfType<OleObjectFrame>()];
    }

    private static byte[] DataOf(OleObjectFrame frame)
    {
        return ObjectRecords.ReadAll(frame.Presentation!.Blobs.Get(((EmbeddedOle)frame.Source).Data.Data).OpenRead());
    }

    private static string[] DescribeList(WrittenRecord list)
    {
        var lines = new List<string>();
        foreach (WrittenRecord item in list.Children.Where(static item => item.Type != RecordType.ExternalObjectListAtom))
        {
            lines.Add(item.Type + ": " + string.Join(", ", item.Children.Select(static child => child.Type switch
            {
                RecordType.CString => child.Instance + "=" + Encoding.Unicode.GetString(child.Body),
                RecordType.ExternalOleObjectAtom => FormattableString.Invariant($"aspect {child.Number(0)} type {child.Number(4)} kind {child.Number(12)} v{child.Version}"),

                // PowerPoint leaves bytes that nothing defines in the last field.
                _ => child.Type + " " + Convert.ToHexString(child.Body.AsSpan(0, 8)),
            })));
        }

        return [.. lines];
    }
}
