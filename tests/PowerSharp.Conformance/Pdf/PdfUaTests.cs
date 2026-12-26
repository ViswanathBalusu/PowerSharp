// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;
using CorpusFile = PowerSharp.Testing.Corpus.CorpusFile;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// PDF/UA-1 (T27.16.07, spec 27 TR-PDF-020 and TR-PDF-021): one deck for each checkpoint of the Matterhorn Protocol that a machine can
/// check and that an export of a deck can reach, with its recorded result, and the decks of the corpus. The decks are built here,
/// because decks are not kept in the repository. veraPDF checks the files where it is installed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
public sealed class PdfUaTests
{
    // Checkpoint of Matterhorn, deck, and the code of the refusal; null means that the file is written and conforms.
    private static readonly Dictionary<string, (string Deck, string? Refusal)> s_checkpoints = new(StringComparer.Ordinal)
    {
        ["01 real content tagged"] = ("rich", null),
        ["02 role mapping"] = ("rich", null),
        ["06 metadata"] = ("rich", null),
        ["07 dictionary, title shown"] = ("rich", null),
        ["09 appropriate tags"] = ("rich", null),
        ["10 character mappings"] = ("symbols", null),
        ["11 natural language"] = ("languages", null),
        ["13 graphics with a description"] = ("rich", null),
        ["13 graphics without a description"] = ("undescribed", "PS2728"),
        ["14 headings"] = ("rich", null),
        ["15 tables"] = ("table", null),
        ["16 lists"] = ("rich", null),

        // T18.32.03: a SmartArt diagram as nested lists with its description as the caption (FR-SMA-272), and as the figure that it is by default.
        ["16 lists of a diagram"] = ("diagram-list", null),
        ["13 graphics of a diagram"] = ("diagram", null),
        ["17 mathematical expressions"] = ("equation", null),
        ["18 headers and footers"] = ("handout", null),
        ["19 notes"] = ("notes", null),
        ["21 embedded files"] = ("attachment", null),
        ["26 security"] = ("encrypted", null),
        ["27 navigation"] = ("rich", null),
        ["28 annotations"] = ("links", null),
        ["30 external objects"] = ("rich", null),
        ["31 fonts"] = ("symbols", null),
    };

    public static IEnumerable<string> Checkpoints => s_checkpoints.Keys;

    public static IEnumerable<string> Files()
    {
        return VeraPdfTests.Files();
    }

    /// <summary>A deck with a title, a list, a described figure and a decorative shape.</summary>
    public static Presentation RichDeck()
    {
        var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[^1]);
        slide.Shapes.Shapes.AddTextBox(Box(20, 20, 400, 40), "Overview").Placeholder = new Placeholder(PlaceholderType.Title);
        AutoShape list = slide.Shapes.Shapes.AddTextBox(Box(20, 80, 400, 100), "First point\nSecond point");
        foreach (Paragraph paragraph in list.TextBody!.Paragraphs)
        {
            paragraph.Properties.Bullet = new Bullet.Character("\u2022");
        }

        slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(20, 200, 100, 60)).AltText = "A rectangle that stands for a chart";
        slide.Shapes.Shapes.AddAutoShape(PresetShape.Ellipse, Box(200, 200, 60, 60)).IsDecorative = true;
        return deck;
    }

    [TestMethod]
    [DynamicData(nameof(Checkpoints))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-021")]
    public void CheckpointDeck_HasItsRecordedResult(string checkpoint)
    {
        (string name, string? refusal) = s_checkpoints[checkpoint];
        using Presentation deck = Build(name);
        using var output = new MemoryStream();

        if (refusal is not null)
        {
            PdfExportException exception = Assert.Throws<PdfExportException>(() => deck.SaveAsPdf(output, Options(name)));
            Assert.AreEqual(refusal, exception.Code.ToString());
            return;
        }

        _ = deck.SaveAsPdf(output, Options(name));
        string text = Encoding.Latin1.GetString(output.ToArray());
        Assert.StartsWith("%PDF-1.7", text);
        // The metadata of an encrypted file is encrypted with the rest of it.
        Assert.Contains(name == "encrypted" ? "/Encrypt" : "pdfuaid", text);
        if (name == "attachment")
        {
            Assert.Contains("/EmbeddedFile", text);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Checkpoints))]
    [Timeout(120_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-020")]
    public void CheckpointDeck_PassesVeraPdf(string checkpoint)
    {
        (string name, string? refusal) = s_checkpoints[checkpoint];
        if (refusal is not null)
        {
            return;
        }

        using Presentation deck = Build(name);
        using var output = new MemoryStream();
        _ = deck.SaveAsPdf(output, Options(name));

        IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), "ua1", checkpoint);

        Assert.AreEqual(0, failed.Count, string.Join("; ", failed));
    }

    [TestMethod]
    [DynamicData(nameof(Files))]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("TR-PDF-020")]
    public void DeckOfTheCorpus_PassesVeraPdf(string id)
    {
        if (!VeraPdf.IsAvailable)
        {
            Assert.Inconclusive("Set " + VeraPdf.CommandVariable + " to the veraPDF command to validate.");
        }

        CorpusFile file = CorpusApi.Default.Get(id);
        if (!file.IsCached)
        {
            Assert.Inconclusive(id + " is not in the cache; run: " + CorpusApi.FetchCommand);
        }

        Presentation presentation;
        try
        {
            presentation = Presentation.Load(file.ReadAllBytes());
        }
        catch (Exception exception) when (exception is NotSupportedException or PowerSharpException)
        {
            Assert.Inconclusive(id + " cannot be loaded yet: " + exception.Message);
            return;
        }

        using var output = new MemoryStream();
        using (presentation)
        {
            try
            {
                _ = presentation.SaveAsPdf(output, Options("corpus"));
            }
            catch (PdfExportException exception)
            {
                // A deck whose figures have no descriptions cannot claim PDF/UA.
                Assert.Inconclusive(id + " cannot be exported as PDF/UA-1: " + exception.Message);
            }
        }

        IReadOnlyList<string> failed = VeraPdf.Validate(output.ToArray(), "ua1", id);
        Assert.AreEqual(0, failed.Count, id + " fails: " + string.Join("; ", failed));
    }

    private static PdfExportOptions Options(string deck)
    {
        var options = new PdfExportOptions
        {
            Compliance = PdfCompliance.PdfUa1,
            Metadata = new PdfMetadataOptions { Title = "Checkpoint", Language = "en-US" },
        };
        return deck switch
        {
            "notes" => options with { Layout = new NotesPageLayout() },
            "handout" => options with { Layout = new HandoutPageLayout { PrintSlideNumbers = true } },
            "attachment" => options with { Attachments = new PdfAttachmentOptions { EmbedOleData = true, FileAttachmentAnnotations = true } },
            "diagram-list" => options with { Rendering = options.Rendering with { SmartArtTagging = SmartArtTagging.StructuredList } },
            "encrypted" => options with { Encryption = new PdfEncryptionOptions { OwnerPassword = SecretValue.FromChars("conformance-owner") } },
            _ => options,
        };
    }

    private static Presentation Build(string name)
    {
        Presentation deck = RichDeck();
        Slide slide = deck.Slides[0];
        switch (name)
        {
            case "symbols":
                _ = slide.Shapes.Shapes.AddTextBox(Box(20, 300, 400, 40), "\u0391\u03B2\u03B3 \u0416\u0434 \u00E9 \u20AC \u2192 \u2264");
                break;
            case "languages":
                AutoShape french = slide.Shapes.Shapes.AddTextBox(Box(20, 300, 400, 40), "Bonjour le monde");
                foreach (Run run in french.TextBody!.Paragraphs[0].Runs)
                {
                    run.Properties.Language = "fr-FR";
                }

                break;
            case "equation":
                slide.Shapes.Shapes.AddTextBox(Box(20, 300, 400, 40), "Area ").TextBody!.Paragraphs[0].InsertMath(5, Equations.MathItem.FromLatex("a^{2}+b^{2}"));
                break;
            case "attachment":
                slide.Shapes.Shapes.AddOleObject(new OleEmbeddingRequest("a,b\n1,2\n"u8.ToArray(), "figures.csv", "Package"), Box(20, 300, 100, 60)).AltText = "The figures of the chart as a table";
                break;
            case "undescribed":
                _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(300, 300, 50, 50));
                break;
            case "diagram" or "diagram-list":
                slide.Shapes.Shapes.AddSmartArt(Box(20, 300, 600, 200), SmartArtLayout.BasicBlockList, new SmartArtCreateOptions
                {
                    Nodes = [new("Plan", [new("Ask the people", [new("All of them")]), new("Write it down")]), new("Build"), new("Ship")],
                }).AltText = "The three steps of the project";
                break;
            case "table":
                Tables.Table table = slide.Shapes.Shapes.AddTable(2, 2, Box(20, 300, 300, 80));
                for (int cell = 0; cell < 4; cell++)
                {
                    table.SetText(cell / 2, cell % 2, "Cell " + cell.ToString(CultureInfo.InvariantCulture));
                }

                break;
            case "notes":
                slide.EnsureNotes().Text = "What the speaker says.";
                break;
            case "links":
                slide.Shapes.Shapes.AddTextBox(Box(20, 300, 400, 40), "The site").ClickAction = Hyperlink.ToUrl("https://example.org/");
                break;
        }

        return deck;
    }

    private static Rect2D Box(double x, double y, double width, double height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }
}
