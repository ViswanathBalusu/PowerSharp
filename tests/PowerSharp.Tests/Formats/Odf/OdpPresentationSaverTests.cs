// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf;

/// <summary>
/// Tests of <see cref="OdpPresentationSaver"/> and <see cref="PowerSharp.Formats.Odf.Writer.OdfConversionPlanner"/> through the public entry points
/// (IR-ODP-002, IR-ODP-003, FR-ODP-400, FR-ODP-394): what is saved is loaded again, what is lost is reported, and nothing is written when a loss is refused.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-400")]
public sealed class OdpPresentationSaverTests
{
    private static Rect2D Bounds(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromCentimeters(x), Length.FromCentimeters(y), Length.FromCentimeters(width), Length.FromCentimeters(height));
    }

    private static Presentation Deck()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        slide.Name = "Intro";
        AutoShape box = slide.Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, Bounds(2, 3, 6, 4), "Hello world");
        box.Name = "Box";
        box.Format.Fill = new SolidFill(ColorSpec.FromSrgb(0x33, 0x66, 0x99));
        return presentation;
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format, SaveOptions? options = null)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, format, options);
        return stream.ToArray();
    }

    private static void AssertValid(byte[] bytes, DocumentFormat format)
    {
        IReadOnlyList<string> findings = format == DocumentFormat.Fodp ? OdfPackageValidator.ValidateFlat(bytes) : OdfPackageValidator.Validate(bytes);
        Assert.IsEmpty(findings, string.Join("; ", findings));
        OdfSchemaValidation.AssertValidWhenCached(bytes);
    }

    private static Presentation Reload(byte[] bytes)
    {
        return Presentation.Load(new MemoryStream(bytes));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    [DataRow(DocumentFormat.Fodp)]
    [Requirement("IR-ODP-002")]
    public void Save_EachFormat_IsLoadedAgain(DocumentFormat format)
    {
        using Presentation presentation = Deck();
        long version = presentation.Version;

        byte[] bytes = Save(presentation, format);
        AssertValid(bytes, format);
        using Presentation loaded = Reload(bytes);

        Assert.AreEqual(version, presentation.Version, "a save does not change the presentation");
        Assert.AreEqual(format, loaded.SourceFormat);
        Assert.HasCount(1, loaded.Slides);
        Assert.AreEqual("Intro", loaded.Slides[0].Name);
        AutoShape box = loaded.Slides[0].Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Name == "Box");
        Assert.AreEqual("Hello world", box.TextBody!.GetPlainText());
        Assert.AreEqual(ColorSpec.FromSrgb(0x33, 0x66, 0x99), Assert.IsInstanceOfType<SolidFill>(box.Format.Fill).Color);
        ShapeFrame frame = box.GetEffectiveFrame().Value;
        Assert.AreEqual(2.0, frame.X.ToCentimeters(), 0.01);
        Assert.AreEqual(3.0, frame.Y.ToCentimeters(), 0.01);
        Assert.AreEqual(6.0, frame.Width.ToCentimeters(), 0.01);
        Assert.AreEqual(4.0, frame.Height.ToCentimeters(), 0.01);
    }

    [TestMethod]
    [Requirement("FR-ODP-394")]
    public void Save_Twice_GivesTheSameBytes()
    {
        using Presentation presentation = Deck();

        CollectionAssert.AreEqual(Save(presentation, DocumentFormat.Odp), Save(presentation, DocumentFormat.Odp));
        CollectionAssert.AreEqual(Save(presentation, DocumentFormat.Fodp), Save(presentation, DocumentFormat.Fodp));
    }

    [TestMethod]
    [Requirement("FR-ODP-501")]
    [Requirement("IR-ODP-003")]
    public void Preview_WithSaveOptions_GivesTheReportOfThatSave()
    {
        using Presentation presentation = Deck();
        _ = presentation.Sections.Add("Part one", presentation.Slides[0]);
        var collector = new ConversionReportCollector();
        var options = new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.None, ReportCollector = collector } };

        ConversionReport preview = PptConversion.Preview(presentation, options, DocumentFormat.Odp, CancellationToken.None);

        Assert.IsNull(collector.Report, "a preview does not call the collector of the save");
        ConversionReport standard = PptConversion.Preview(presentation, DocumentFormat.Odp);
        Assert.AreNotEqual(standard.ToJson(), preview.ToJson(), "without the extensions more is lost");
        _ = Save(presentation, DocumentFormat.Odp, options);
        Assert.AreEqual(collector.Report!.ToJson(), preview.ToJson());
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptConversion.Preview(presentation, null!, DocumentFormat.Odp, CancellationToken.None));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PptConversion.Preview(presentation, new SaveOptions(), DocumentFormat.Pptx, CancellationToken.None));
        Assert.AreEqual(PptConversion.Preview(presentation, DocumentFormat.Ppt).ToJson(), PptConversion.Preview(presentation, options, DocumentFormat.Ppt, CancellationToken.None).ToJson());
    }

    [TestMethod]
    public void Save_FailPolicyWithLoss_WritesNothing()
    {
        using Presentation presentation = Deck();
        _ = presentation.Sections.Add("Part one", presentation.Slides[0]);
        using var stream = new MemoryStream();

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => presentation.Save(stream, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { LossPolicy = ConversionLossPolicy.Fail, Extensions = OdfExtensions.LibreOffice } }));

        Assert.AreEqual(0, stream.Length);
        Assert.Contains("sections", exception.Message);
        Assert.AreEqual("PS2352", exception.Code.Value);
    }

    [TestMethod]
    [Requirement("IR-ODP-003")]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Preview_AndSave_GiveTheSameReport(DocumentFormat format)
    {
        using Presentation presentation = Deck();
        ((AutoShape)presentation.Slides[0].Shapes.Shapes[^1]).Format.Effects = new EffectList(Reflection: Reflection.Default);
        presentation.Slides[0].Shapes.Shapes.AddTable(2, 2, Bounds(2, 9, 10, 3));
        var collector = new ConversionReportCollector();

        ConversionReport preview = PptConversion.Preview(presentation, format);
        _ = Save(presentation, format, new SaveOptions { Odp = new OdpSaveOptions { ReportCollector = collector } });

        Assert.AreEqual(format, preview.TargetFormat);
        Assert.IsTrue(preview.Losses.Any(static loss => loss.Code == "PS2342"));
        Assert.AreEqual(preview.ToJson(), collector.Report!.ToJson());
    }

    [TestMethod]
    [Requirement("FR-ODP-346")]
    public void Save_WithPassword_IsEncrypted()
    {
        using Presentation presentation = Deck();
        presentation.Security.SetPassword(SecretValue.FromChars("open sesame"));

        byte[] bytes = Save(presentation, DocumentFormat.Odp);

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Reload(bytes));
        using var loaded = Presentation.Load(new MemoryStream(bytes), new LoadOptions { Password = SecretValue.FromChars("open sesame") });
        Assert.AreEqual("Intro", loaded.Slides[0].Name);
    }

    [TestMethod]
    public void Save_FlatWithPassword_IsRefused()
    {
        using Presentation presentation = Deck();
        presentation.Security.SetPassword(SecretValue.FromChars("open sesame"));
        using var stream = new MemoryStream();

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(stream, DocumentFormat.Fodp));

        Assert.AreEqual(0, stream.Length);
    }

    [TestMethod]
    public void Save_SelectedSlides_LeavesTheOthersOut()
    {
        using Presentation presentation = Deck();
        Slide second = presentation.Slides.Add(presentation.Masters[0].Layouts[1]);
        second.Name = "Second";

        using Presentation loaded = Reload(Save(presentation, DocumentFormat.Odp, new SaveOptions { Slides = [second] }));

        Assert.HasCount(1, loaded.Slides);
        Assert.AreEqual("Second", loaded.Slides[0].Name);
        Assert.HasCount(2, presentation.Slides);
    }

    [TestMethod]
    [Requirement("FR-ODP-382")]
    public void Save_Table_KeepsCellsAndSpans()
    {
        using Presentation presentation = Deck();
        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(3, 2, Bounds(2, 9, 10, 3));
        table[0, 0].TextBody!.SetText("A1");
        table[2, 1].TextBody!.SetText("B3");

        using Presentation loaded = Reload(Save(presentation, DocumentFormat.Odp));

        Table read = loaded.Slides[0].Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual(3, read.Rows.Count);
        Assert.AreEqual(2, read.Columns.Count);
        Assert.AreEqual("A1", read[0, 0].TextBody!.GetPlainText());
        Assert.AreEqual("B3", read[2, 1].TextBody!.GetPlainText());
    }

    [TestMethod]
    [Requirement("FR-ODP-387")]
    public void Save_Notes_AreLoadedAgain()
    {
        using Presentation presentation = Deck();
        presentation.Slides[0].EnsureNotes().NotesText!.SetText("Say hello");

        using Presentation loaded = Reload(Save(presentation, DocumentFormat.Odp));

        Assert.AreEqual("Say hello", loaded.Slides[0].Notes!.NotesText!.GetPlainText());
    }

    [TestMethod]
    [Requirement("FR-ODP-393")]
    public void Save_LoadedDocument_KeepsItsFiles()
    {
        byte[] source = OdpPresentationLoaderTests.Package(files: ("Extra/data.bin", [1, 2, 3], "application/octet-stream"));
        using Presentation presentation = Reload(source);

        using Presentation loaded = Reload(Save(presentation, DocumentFormat.Odp));

        OdfKeptFile file = loaded.OdfSource!.Files.Single(static kept => kept.Path == "Extra/data.bin");
        using Stream content = loaded.Blobs.Get(file.Id).OpenRead();
        byte[] bytes = new byte[3];
        content.ReadExactly(bytes);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, bytes);
    }

    /// <summary>A damaged manifest names directories that no package can have, and an archive can have two files whose names differ only in case. The save leaves those out and does not fail.</summary>
    [TestMethod]
    [Requirement("FR-ODP-393")]
    [Requirement("NFR-NFR-153")]
    public void Save_KeptFilesThatNoPackageCanHave_AreLeftOut()
    {
        byte[] source = OdpPresentationLoaderTests.Package(files: [("Extra/data.bin", [1], "application/octet-stream"), ("extra/DATA.bin", [2], "application/octet-stream")]);
        using Presentation presentation = Reload(source);
        presentation.OdfSource = presentation.OdfSource! with { Directories = [("Extra//", string.Empty), ("../", string.Empty), ("Extra/", string.Empty)] };

        using Presentation loaded = Reload(Save(presentation, DocumentFormat.Odp));

        Assert.HasCount(1, loaded.OdfSource!.Files.Where(static kept => kept.Path.Equals("Extra/data.bin", StringComparison.OrdinalIgnoreCase)));
        using Presentation flat = Reload(Save(presentation, DocumentFormat.Fodp));
        Assert.HasCount(1, flat.Slides);
    }

    /// <summary>A preset that nobody knows is written as it is drawn: the shape as a rectangle, the pattern as its background.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    public void Save_UnknownPresets_AreWrittenAsTheyAreDrawn()
    {
        using var stream = new MemoryStream();
        using (var deck = Presentation.Create())
        {
            AutoShape shape = deck.Slides.Add(deck.Masters[0].Layouts[0]).Shapes.Shapes.AddAutoShape(PresetShape.RoundRectangle, Bounds(2, 3, 6, 4));
            shape.Format.Fill = Fill.Pattern(PresetPattern.Percent5, ColorSpec.FromSrgb(0, 0, 0), ColorSpec.FromSrgb(0x12, 0x34, 0x56));
            deck.Save(stream, DocumentFormat.Pptx);
        }

        using (var zip = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Update, leaveOpen: true))
        {
            System.IO.Compression.ZipArchiveEntry part = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(part.Open()))
            {
                xml = reader.ReadToEnd();
            }

            Assert.Contains("\"roundRect\"", xml);
            Assert.Contains("\"pct5\"", xml);
            using Stream changed = part.Open();
            changed.SetLength(0);
            changed.Write(System.Text.Encoding.UTF8.GetBytes(xml.Replace("\"roundRect\"", "\"future\"", StringComparison.Ordinal).Replace("\"pct5\"", "\"future\"", StringComparison.Ordinal)));
        }

        using var loaded = Presentation.Load(stream.ToArray());
        using var saved = new MemoryStream();
        loaded.Save(saved, DocumentFormat.Fodp);
        string text = System.Text.Encoding.UTF8.GetString(saved.ToArray());
        Assert.Contains("ooxml-rect\"", text);
        Assert.Contains("#123456", text);
    }

    /// <summary>A spreadsheet that is embedded in an ODF presentation is a document in the document again, with its files and the kind of the documents inside.</summary>
    [TestMethod]
    [Requirement("FR-ODP-255")]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Fodp)]
    public void Save_EmbeddedOpenDocument_ComesBack(DocumentFormat format)
    {
        const string Type = "application/vnd.oasis.opendocument.";
        const string Sheet = "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" office:version=\"1.3\"><office:body><office:spreadsheet><draw:object xlink:href=\"./Object 2\"/></office:spreadsheet></office:body></office:document-content>";
        byte[] source = OdpPresentationLoaderTests.Package(
            OdfPackageRun.Frame("<draw:object xlink:href=\"./Object 1\"/>"),
            files:
            [
                ("Object 1/", [], Type + "spreadsheet"),
                ("Object 1/content.xml", System.Text.Encoding.UTF8.GetBytes(Sheet), "text/xml"),
                ("Object 1/Object 2/", [], Type + "chart"),
                ("Object 1/Object 2/content.xml", System.Text.Encoding.UTF8.GetBytes(Sheet.Replace("<office:spreadsheet><draw:object xlink:href=\"./Object 2\"/></office:spreadsheet>", "<office:chart/>", StringComparison.Ordinal)), "text/xml"),
            ]);
        using Presentation presentation = Reload(source);

        using Presentation loaded = Reload(Save(presentation, format));

        OleEmbeddedData data = ((EmbeddedOle)((OleObjectFrame)loaded.Slides[0].Shapes.Shapes.Single()).Source).Data;
        Assert.AreEqual(Type + "spreadsheet", data.ContentType);
        using var zip = new System.IO.Compression.ZipArchive(loaded.Blobs.Get(data.Data).OpenRead());
        using var content = new StreamReader(zip.GetEntry("content.xml")!.Open());
        Assert.Contains("spreadsheet", content.ReadToEnd());
        using var manifest = new StreamReader(zip.GetEntry("META-INF/manifest.xml")!.Open());
        Assert.Contains(Type + "chart", manifest.ReadToEnd());

        // A flat document has no names for the documents in it, so they get new numbers.
        Assert.IsNotNull(zip.GetEntry(format == DocumentFormat.Odp ? "Object 2/content.xml" : "Object 1/content.xml"));
    }
}
