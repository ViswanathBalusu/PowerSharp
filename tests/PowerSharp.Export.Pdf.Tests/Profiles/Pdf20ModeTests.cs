// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Profiles;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Testing;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Profiles;

/// <summary>T27.17.01: what PDF 2.0 changes in a file, and what ISO 32000-2 deprecates and no file has.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Pdf20ModeTests
{
    // Keys and values that ISO 32000-2 deprecates or removes. CIDSet and CharSet are for the subset fonts of PDF/A-1 only.
    private static readonly string[] s_deprecated =
    [
        "/ProcSet", "/Compatible", "/CIDSet", "/CharSet", "/NeedAppearances", "/XFA", "/JS", "/JavaScript", "/Type/OPI", "/PS ", "/Subtype/PS", "/Subtype/Type1/",
        "/V 1/", "/V 2/", "/V 4/", "/Title", "/Author", "/Subject", "/Keywords", "/Creator", "/Producer",
    ];

    public static IEnumerable<string> Scenes()
    {
        return ConformanceScenes.All.Select(static scene => scene.Name);
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    [Requirement("FR-PDF-440")]
    public void EveryScene_HasNoDeprecatedConstruct(string name)
    {
        ConformanceScene scene = ConformanceScenes.Load(name);
        using var blobs = new BlobStore();
        foreach (ReadOnlyMemory<byte> asset in scene.Assets.Values)
        {
            _ = blobs.Add(asset.Span);
        }

        byte[] file = ExportedPdf.Export(
            [scene.List],
            ExportedPdf.PlainClassic with
            {
                MajorVersion = 2,
                MinorVersion = 0,
                Tagged = true,
                Information = Information(),
                Xmp = new XmpMetadata(),
                ImageMaterializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = blobs }),
            });

        ReachabilityCheck.AssertAllReachable(file);
        string text = ExportedPdf.Latin1(file);
        Assert.StartsWith("%PDF-2.0", text);
        string objects = Regex.Replace(text, "stream\r?\n.*?endstream", "stream endstream", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        foreach (string construct in s_deprecated)
        {
            Assert.DoesNotContain(construct, objects);
        }

        Assert.AreEqual("<</CreationDate(D:20260102030405Z)/ModDate(D:20260203040506+05'30)>>", Metadata.MetadataFiles.InfoBody(file));
    }

    [TestMethod]
    [DataRow(1, 4, 0, false)]
    [DataRow(1, 6, 0, true)]
    [DataRow(1, 4, 1, false)]
    [DataRow(1, 7, 2, true)]
    [DataRow(2, 0, 0, true)]
    [DataRow(2, 0, 4, true)]
    [Requirement("FR-PDF-440")]
    [Requirement("FR-PDF-235")]
    public void Mode_FollowsVersionAndProfile(int major, int minor, int part, bool quadPoints)
    {
        var mode = Pdf20Mode.Of(new PdfDocumentWriterSettings
        {
            MajorVersion = major,
            MinorVersion = minor,
            Xmp = part == 0 ? null : new XmpMetadata { Identification = new XmpIdentification { PdfAPart = part } },
        });

        bool pdf20 = major == 2;
        Assert.AreEqual(pdf20, mode.IsPdf20);
        Assert.AreEqual(pdf20 ? PdfDateForm.Pdf2 : PdfDateForm.Pdf1, mode.DateForm);
        Assert.AreEqual(pdf20, mode.HasStructureNamespaces);
        Assert.AreEqual(pdf20, mode.HasStructureDestinations);
        Assert.AreEqual(pdf20, mode.HasElementFiles);
        Assert.AreEqual(quadPoints, mode.HasQuadPoints);
        Assert.AreEqual(part != 4, mode.HasInformation);
        Assert.AreEqual(part == 4 ? PdfInformationKeys.ModificationDateOnly : pdf20 ? PdfInformationKeys.DatesOnly : PdfInformationKeys.All, mode.InformationKeys);
    }

    [TestMethod]
    [DataRow("pdf-2.0", "%PDF-2.0")]
    [DataRow("pdfa-4", "%PDF-2.0")]
    [DataRow("pdfa-4f", "%PDF-2.0")]
    [DataRow("pdfa-4e", "%PDF-2.0")]
    [DataRow("pdfua-2", "%PDF-2.0")]
    [DataRow("pdfua-2+wtpdf-reuse", "%PDF-2.0")]
    [DataRow("pdfa-4+pdfua-2", "%PDF-2.0")]
    [DataRow(null, "%PDF-1.7")]
    [Requirement("FR-PDF-443")]
    public void EveryProfileOfIso32000Part2_SelectsPdf20(string? compliance, string header)
    {
        PdfExportOptions options = compliance is null ? new PdfExportOptions() : new PdfExportOptions { Compliance = PdfCompliance.Parse(compliance) };
        PdfProfile profile = PdfExport.ResolveProfile(options);

        Assert.AreEqual(header, "%PDF-" + (profile.Compliance.Version == PdfVersion.Pdf20 ? "2.0" : "1.7"));
    }

    // ISO 32000-2 section 12.3.2.3 and ISO 14289-2 section 8.8: destinations in the document name the element of the slide.
    [TestMethod]
    [Requirement("FR-PDF-440")]
    [Requirement("FR-PDF-342")]
    public void Destinations_OfATaggedFile_AreStructureDestinations()
    {
        using Presentation deck = TestDeck.Create(3);
        deck.Slides[0].Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, TestDeck.Box(50, 60, 100, 40)).ClickAction = Hyperlink.ToSlide(deck.Slides[2]);
        PdfExportOptions options = TestDeck.Plain with { Compliance = PdfCompliance.Pdf20, Navigation = new PdfNavigationOptions { NamedDestinations = true } };

        byte[] file = TestDeck.Export(deck, options).File;

        ReachabilityCheck.AssertAllReachable(file);
        string text = TestDeck.ExportedPdfText(file);
        Assert.DoesNotContain("/Dest[", text);

        // The opening, three outline items and one link; three named destinations.
        MatchCollection actions = Regex.Matches(text, @"<</S/GoTo/D\[(\d+) 0 R/Fit\]/SD\[(\d+) 0 R/Fit\]>>", RegexOptions.CultureInvariant);
        MatchCollection all = Regex.Matches(text, @"/D\[(\d+) 0 R/Fit\]/SD\[(\d+) 0 R/Fit\]", RegexOptions.CultureInvariant);
        Assert.HasCount(5, actions);
        Assert.HasCount(8, all);
        foreach (Match match in all)
        {
            string section = ExportedPdf.ObjectBody(file, int.Parse(match.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
            Assert.Contains("/S/Sect/", section);
            Assert.IsTrue(Regex.IsMatch(ExportedPdf.ObjectBody(file, int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)), "/Type/Page/"));
        }

        // Without tags there is no element to name.
        string plain = TestDeck.ExportedPdfText(TestDeck.Export(deck, options with { Accessibility = new PdfAccessibilityOptions { Tagged = false } }).File);
        Assert.DoesNotContain("/SD[", plain);
        Assert.Contains("/OpenAction[", plain);
    }

    private static PdfInformation Information()
    {
        return new PdfInformation
        {
            Title = "T",
            Author = "A",
            Subject = "S",
            Keywords = "k",
            Creator = "C",
            Producer = "P",
            CreationDate = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
            ModificationDate = new DateTimeOffset(2026, 2, 3, 4, 5, 6, new TimeSpan(5, 30, 0)),
        };
    }
}
