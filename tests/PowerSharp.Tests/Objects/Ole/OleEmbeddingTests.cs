// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects.Ole;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-094")]
[Requirement("FR-MED-095")]
[Requirement("FR-MED-096")]
[Requirement("FR-MED-114")]
[Requirement("FR-MED-115")]
public sealed class OleEmbeddingTests
{
    private static readonly Rect2D s_bounds = new(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(2));

    private static byte[] Native(OleObjectFrame frame)
    {
        using Stream stream = ((EmbeddedOle)frame.Source).Data.OpenNativeData();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static Presentation SaveAndLoad(Presentation presentation)
    {
        var saved = new MemoryStream();
        presentation.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        return Presentation.Load(saved);
    }

    [TestMethod]
    public void PackageObjectWriter_SameInput_SameBytes()
    {
        CollectionAssert.AreEqual(PackageObjectWriter.Write("a.txt", [1, 2]), PackageObjectWriter.Write("a.txt", [1, 2]));
    }

    [TestMethod]
    public void AddOleObject_AnyFile_IsAPackageThatReadsBack()
    {
        using var presentation = Presentation.Create();
        byte[] file = [.. Enumerable.Range(0, 6000).Select(static i => (byte)i)];
        OleObjectFrame added = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(file, @"C:\secret\notes.txt"), s_bounds);

        Assert.AreEqual(("Package", "notes.txt", true), (added.ProgId, added.ObjectName, added.DisplayAsIcon));
        Assert.IsNotNull(added.Preview);

        using Presentation loaded = SaveAndLoad(presentation);
        OleObjectFrame frame = loaded.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        OleEmbeddedData data = ((EmbeddedOle)frame.Source).Data;

        Assert.AreEqual((OleDataKind.CompoundFile, "Package", "Package", "notes.txt"), (data.Kind, frame.ProgId, data.UserType, data.FileName));
        Assert.AreEqual(new OlePackageInfo("notes.txt", "notes.txt", "notes.txt", 6000), data.Package);
        CollectionAssert.AreEqual(file, Native(frame));
    }

    [TestMethod]
    [DataRow("a.docx", "Word.Document.12")]
    [DataRow("a.docm", "Word.DocumentMacroEnabled.12")]
    [DataRow("a.xlsx", "Excel.Sheet.12")]
    [DataRow("a.xlsm", "Excel.SheetMacroEnabled.12")]
    [DataRow("a.pptx", "PowerPoint.Show.12")]
    [DataRow("a.pptm", "PowerPoint.ShowMacroEnabled.12")]
    public void AddOleObject_Ooxml_IsAPackagePartWithItsProgId(string fileName, string progId)
    {
        using var presentation = Presentation.Create();
        byte[] file = "PK\u0003\u0004content"u8.ToArray();
        _ = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(file, fileName), s_bounds);

        using Presentation loaded = SaveAndLoad(presentation);
        OleObjectFrame frame = loaded.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        OleEmbeddedData data = ((EmbeddedOle)frame.Source).Data;

        Assert.AreEqual((OleDataKind.OoxmlPackage, progId, fileName), (data.Kind, frame.ProgId, data.FileName));
        CollectionAssert.AreEqual(file, Native(frame));
    }

    [TestMethod]
    public void AddOleObject_Link_KeepsTargetAndProgId()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddOleObject(new Uri("book.xlsx", UriKind.Relative), "Excel.Sheet.12", s_bounds, updateAutomatically: true);

        using Presentation loaded = SaveAndLoad(presentation);
        OleObjectFrame frame = loaded.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();

        Assert.AreEqual(new LinkedOle(new Uri("book.xlsx", UriKind.Relative), true), frame.Source);
        Assert.AreEqual("Excel.Sheet.12", frame.ProgId);
    }

    [TestMethod]
    public void AddOleObject_OtherProgIdForAPackage_Throws()
    {
        using var presentation = Presentation.Create();
        ShapeCollection shapes = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes;

        _ = Assert.ThrowsExactly<ArgumentException>(() => shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1 }, "a.txt", "Excel.Sheet.12"), s_bounds));
    }

    [TestMethod]
    [DataRow(OlePreviewPolicy.Keep)]
    [DataRow(OlePreviewPolicy.Replace)]
    public void ReplaceData_OnALoadedObject_WritesTheNewFileAndKeepsTheFrame(OlePreviewPolicy policy)
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(new byte[] { 1 }, "old.txt"), s_bounds);
        using Presentation loaded = SaveAndLoad(presentation);
        OleObjectFrame frame = loaded.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
        DeclaredTransform? transform = frame.DeclaredTransform;
        PictureFill? preview = frame.Preview;

        frame.ReplaceData(new OleEmbeddingRequest("PK\u0003\u0004new"u8.ToArray(), "new.xlsx"), policy);

        Assert.AreEqual(policy == OlePreviewPolicy.Keep, frame.IsPreviewStale);
        if (policy == OlePreviewPolicy.Keep)
        {
            Assert.AreEqual(preview, frame.Preview);
        }

        using Presentation again = SaveAndLoad(loaded);
        OleObjectFrame replaced = again.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();

        Assert.AreEqual(("Excel.Sheet.12", transform), (replaced.ProgId, replaced.DeclaredTransform));
        CollectionAssert.AreEqual("PK\u0003\u0004new"u8.ToArray(), Native(replaced));
    }
}
