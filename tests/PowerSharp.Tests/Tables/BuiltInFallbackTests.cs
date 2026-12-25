// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Tables;

/// <summary>Built-in styles that the table styles part does not define (FR-TBL-062) and their definitions in a saved file (FR-TBL-064).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-062")]
[Requirement("FR-TBL-064")]
public sealed class BuiltInFallbackTests
{
    [TestMethod]
    public void AMissingDefinition_ComesFromTheCatalog_AndIsReportedOnce()
    {
        using Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        Table table = TableEditFixtures.Add(presentation, 2, 2);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1);

        Assert.AreSame(BuiltInTableStyleCatalog.Get(BuiltInTableStyle.DarkStyle1), TableStyleResolver.Resolve(table));
        _ = TableStyleResolver.Resolve(table);
        Assert.AreEqual(1, sink.Diagnostics.Count(static diagnostic => diagnostic.Code.ToString() == "PS1305"));
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString() == "PS1303"));
    }

    [TestMethod]
    public void TheDefinitionOfThePart_ComesFirst()
    {
        using Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        TableStyle own = presentation.TableStyles.EnsureBuiltIn(BuiltInTableStyle.DarkStyle1);
        Table table = TableEditFixtures.Add(presentation, 2, 2);
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.DarkStyle1);

        Assert.AreSame(own, TableStyleResolver.Resolve(table));
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void ASave_WritesEachUsedStyleOnce_AndLeavesTheModelAlone()
    {
        using Presentation presentation = NewPresentation();
        TableEditFixtures.Add(presentation, 2, 2).Style = new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle1);
        TableEditFixtures.Add(presentation, 2, 2).Style = new TableStyleIdReference(BuiltInTableStyleIds.IdOf(BuiltInTableStyle.MediumStyle2Accent1));
        TableEditFixtures.Add(presentation, 2, 2).Style = new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle1);
        int count = presentation.TableStyles.Count;
        long version = presentation.Version;

        XElement[] styles = [.. TableStylesHarness.Write(presentation).Elements()];

        Assert.HasCount(count + 2, styles);
        TableStylesHarness.AssertSame(PowerPointTableXml.LightStyle1, styles[^2]);
        TableStylesHarness.AssertSame(PowerPointTableXml.MediumStyle2Accent1, styles[^1]);
        Assert.HasCount(count, presentation.TableStyles);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ALoadedDeck_GetsTheDefinition_WhenATableUsesTheStyle()
    {
        byte[] package = MinimalPptx.CreateBuilder(MinimalPptxVariant.Transitional).Build();
        using var presentation = Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Assert.IsEmpty(Styles(Save(presentation)).Elements());

        Table table = presentation.Slides[0].Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.LightStyle1);
        byte[] saved = Save(presentation);

        TableStylesHarness.AssertSame(PowerPointTableXml.LightStyle1, Styles(saved).Elements().Single());
        Assert.IsEmpty(presentation.TableStyles);
        using var again = Presentation.Load(new MemoryStream(saved, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        Table read = again.Slides[0].Shapes.Shapes.OfType<Table>().Single();
        Assert.AreEqual(table.Style, read.Style);
        Assert.AreSame(again.TableStyles.Single(), TableStyleResolver.Resolve(read));
    }

    [TestMethod]
    public void ALoadedTable_WhoseStyleTheFileDoesNotDefine_AddsNoDefinition()
    {
        byte[] package = DeckWithoutDefinition();
        using Presentation presentation = Load(package);
        Table table = presentation.Slides[0].Shapes.Shapes.OfType<Table>().Single();

        Assert.AreSame(BuiltInTableStyleCatalog.Get(BuiltInTableStyle.LightStyle1), TableStyleResolver.Resolve(table));
        Assert.IsNotNull(table.GetEffectiveCellFormat(0, 0).BorderTop.Value);
        Assert.IsEmpty(Styles(Save(presentation)).Elements());

        // Nor does another edit, or giving the table the style that it has.
        table.SetText(0, 0, "edited");
        table.Style = new BuiltInTableStyleReference(BuiltInTableStyle.LightStyle1);
        Assert.IsEmpty(Styles(Save(presentation)).Elements());
        Assert.IsEmpty(TableStylesHarness.Write(presentation).Elements());
    }

    [TestMethod]
    public void RestylingOrCopyingALoadedTable_AddsTheDefinition()
    {
        byte[] package = DeckWithoutDefinition();
        using (Presentation restyled = Load(package))
        {
            restyled.Slides[0].Shapes.Shapes.OfType<Table>().Single().Style = new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1);
            TableStylesHarness.AssertSame(PowerPointTableXml.MediumStyle2Accent1, Styles(Save(restyled)).Elements().Single());
        }

        using Presentation copied = Load(package);
        _ = copied.Slides.AddClone(copied.Slides[0]);
        TableStylesHarness.AssertSame(PowerPointTableXml.LightStyle1, Styles(Save(copied)).Elements().Single());
    }

    // A deck with a table of Light Style 1 and a table styles part without any style.
    private static byte[] DeckWithoutDefinition()
    {
        using Presentation presentation = Load(MinimalPptx.CreateBuilder(MinimalPptxVariant.Transitional).Build());
        _ = presentation.Slides[0].Shapes.Shapes.AddTable(2, 2, BuiltInTableStyle.LightStyle1);
        using var package = new MemoryStream();
        presentation.Save(package, DocumentFormat.Pptx);
        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            string name = MinimalPptx.TableStylesPartName.TrimStart('/');
            XElement root = Styles(package.ToArray());
            root.RemoveNodes();
            zip.GetEntry(name)!.Delete();
            using Stream part = zip.CreateEntry(name).Open();
            root.Save(part);
        }

        return package.ToArray();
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

    private static XElement Styles(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream part = zip.GetEntry(MinimalPptx.TableStylesPartName.TrimStart('/'))!.Open();
        return XElement.Load(part);
    }
}
