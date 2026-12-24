// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formatting;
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
}
