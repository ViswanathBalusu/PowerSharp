// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Pptx.Tables;

/// <summary>The table styles part through a load and a save of a deck (SR-TBL-030, SR-TBL-039, FR-TBL-065).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TBL-030")]
[Requirement("SR-TBL-039")]
[Requirement("FR-TBL-065")]
public sealed class TableStylesSaveTests
{
    private const string Foreign = "<a:extLst><a:ext uri=\"{33333333-0000-0000-0000-000000000000}\"><x:kept xmlns:x=\"urn:test:x\" /></a:ext></a:extLst>";

    private const string Region = "<a:wholeTbl><a:tcTxStyle b=\"on\">" + Foreign + "</a:tcTxStyle><a:tcStyle><a:tcBdr />" + Foreign + "</a:tcStyle></a:wholeTbl>";

    private static readonly string s_name = MinimalPptx.TableStylesPartName.TrimStart('/');

    // The minimal deck with a table styles part of its own.
    private static byte[] Deck(MinimalPptxVariant variant = MinimalPptxVariant.Transitional, bool picture = false)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder(variant);
        OpcPart part = builder.Parts.Single(static item => item.PartName == MinimalPptx.TableStylesPartName);
        string drawing = MinimalPptx.GetDrawingMlNamespace(variant);
        string region = picture
            ? "<a:wholeTbl><a:tcStyle><a:fill><a:blipFill><a:blip r:embed=\"rId1\" /><a:stretch /></a:blipFill></a:fill></a:tcStyle></a:wholeTbl>"
            : Region;
        string xml = "<a:tblStyleLst xmlns:a=\"" + drawing + "\" xmlns:r=\"" + MinimalPptx.GetRelationshipBase(variant) + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\">"
            + TableStylesHarness.StyleXml(region, "First")
            + TableStylesHarness.StyleXml(region, "Second", "{44444444-0000-0000-0000-000000000000}")
            + "</a:tblStyleLst>";
        var replacement = new OpcPart(part.PartName, part.ContentType, xml);
        if (picture)
        {
            _ = replacement.AddRelationship(MinimalPptx.GetRelationshipBase(variant) + "/image", "media/image1.png", id: "rId1");
            _ = builder.AddPart("/ppt/media/image1.png", "image/png", [137, 80, 78, 71, 13, 10, 26, 10]);
        }

        _ = builder.Parts.Remove(part);
        _ = builder.AddPart(replacement);
        return builder.Build();
    }

    private static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    private static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static byte[] Entry(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = zip.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static TableStylePart WithFill(TableStylePart part)
    {
        var fill = new DirectStyledFill(Fill.Solid(ColorSpec.FromSrgb(1, 2, 3)));
        return part with { Cell = part.Cell! with { Fill = fill } };
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void AnUneditedPart_IsCopiedByteForByte(MinimalPptxVariant variant)
    {
        byte[] package = Deck(variant);
        using Presentation presentation = Load(package);

        Assert.HasCount(2, presentation.TableStyles);
        CollectionAssert.AreEqual(Entry(package, s_name), Entry(Save(presentation), s_name));
    }

    [TestMethod]
    public void AnEditedStyle_IsSaved_AndFoundAfterReload_WithUnknownContent()
    {
        using Presentation presentation = Load(Deck());
        TableStyle style = presentation.TableStyles.Find(new Guid(TableStylesHarness.Style))!;
        style.Name = "Edited";
        style[TableRegion.WholeTable] = WithFill(style[TableRegion.WholeTable]!);

        byte[] saved = Save(presentation);
        using Presentation again = Load(saved);
        TableStyle reread = again.TableStyles.Find(new Guid(TableStylesHarness.Style))!;

        Assert.AreEqual("Edited", reread.Name);
        Assert.AreEqual(style[TableRegion.WholeTable]!.Cell!.Fill, reread[TableRegion.WholeTable]!.Cell!.Fill);
        Assert.AreEqual(OnOffStyle.On, reread[TableRegion.WholeTable]!.Text!.Bold);

        // Both extension lists of the edited style, and the two of the other, are there.
        string xml = Encoding.UTF8.GetString(Entry(saved, s_name));
        Assert.AreEqual(4, xml.Split("kept", StringSplitOptions.None).Length - 1, xml);
        Assert.IsEmpty(presentation.TableStyles.ExtraXml);
    }

    [TestMethod]
    public void RemovingARegionThatHoldsUnknownContent_IsReported()
    {
        using Presentation presentation = Load(Deck());
        TableStyle style = presentation.TableStyles[0];
        style[TableRegion.WholeTable] = null;
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();

        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        Assert.Contains("PS2112", sink.Diagnostics.Select(static d => d.Code.Value));
    }

    [TestMethod]
    public void ANewStyle_AndANewDefault_AreSaved()
    {
        using Presentation presentation = Load(Deck());
        TableStyle added = presentation.TableStyles.AddCustom("Added", presentation.TableStyles[0]);
        presentation.TableStyles.DefaultStyleId = added.StyleId;

        using Presentation again = Load(Save(presentation));

        Assert.HasCount(3, again.TableStyles);
        Assert.AreEqual(added.StyleId, again.TableStyles.DefaultStyleId);
        Assert.AreEqual("Added", again.TableStyles.Find(added.StyleId)!.Name);
        Assert.IsNotNull(again.TableStyles.Find(added.StyleId)![TableRegion.WholeTable]);
    }

    [TestMethod]
    public void APartWithAPictureFill_IsKeptAsItIs_AndALostStyleIsReported()
    {
        byte[] package = Deck(picture: true);
        using Presentation presentation = Load(package);
        Assert.IsEmpty(presentation.TableStyles);

        byte[] unedited = Save(presentation);
        _ = presentation.TableStyles.AddCustom("Lost");
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        foreach (byte[] saved in new[] { unedited, output.ToArray() })
        {
            CollectionAssert.AreEqual(Entry(package, s_name), Entry(saved, s_name));
            CollectionAssert.AreEqual(Entry(package, "ppt/media/image1.png"), Entry(saved, "ppt/media/image1.png"));
            _ = Entry(saved, "ppt/_rels/tableStyles.xml.rels");
        }

        Assert.Contains("PS2112", sink.Diagnostics.Select(static d => d.Code.Value));
    }
}
