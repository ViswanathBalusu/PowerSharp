// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>T27.17.05: the MathML of formulas as associated files of their elements (ISO 32000-2 section 14.13.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MathMlAssociatedFilesTests
{
    private const string First = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mi>x</mi></math>";
    private const string Second = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><mn>2</mn></math>";

    [TestMethod]
    [Requirement("FR-PDF-344")]
    [Requirement("FR-PDF-442")]
    public void EveryFormula_HasThePayloadOfItsTag()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = Export(2, null, sink, First, null, Second);

        List<string> formulas = TaggedPdf.Elements(file, "Formula");
        Assert.HasCount(3, formulas);
        Assert.AreEqual(First, GetFile(file, formulas[0], "formula-1.mml"));
        Assert.DoesNotContain("/AF", formulas[1]);
        Assert.AreEqual(Second, GetFile(file, formulas[2], "formula-3.mml"));

        // The files belong to the elements, not to the document as a whole.
        Assert.DoesNotContain("/AF[", ExportedPdf.ObjectBody(file, 1));
        Assert.Contains("/EmbeddedFiles ", ExportedPdf.ObjectBody(file, 1));
        Diagnostic missing = sink.Diagnostics.Single(static item => item.Code.ToString() == "PS2727");
        Assert.AreEqual(0, missing.Location?.PageIndex);
    }

    [TestMethod]
    [Requirement("FR-PDF-344")]
    public void Pdf1_HasTheAlternateTextOnly()
    {
        var sink = new CollectingDiagnosticsSink();
        byte[] file = Export(1, null, sink, First, null);

        Assert.DoesNotContain("/EmbeddedFile", ExportedPdf.Latin1(file));
        Assert.Contains("/Alt(formula)", TaggedPdf.Elements(file, "Formula")[0]);
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ISO 19005-4 allows files that are not PDF/A only in PDF/A-4f.
    [TestMethod]
    [DataRow(null, false)]
    [DataRow("E", false)]
    [DataRow("F", true)]
    [Requirement("FR-PDF-296")]
    [Requirement("FR-PDF-344")]
    public void PdfA4_HasTheFilesOnlyAsPdfA4f(string? conformance, bool expected)
    {
        var sink = new CollectingDiagnosticsSink();
        var identification = new XmpIdentification { PdfAPart = 4, PdfAConformance = conformance, PdfARevision = 2020 };
        byte[] file = Export(2, identification, sink, First, Second);

        Assert.AreEqual(expected, ExportedPdf.Latin1(file).Contains("/EmbeddedFile", StringComparison.Ordinal));
        Assert.HasCount(expected ? 0 : 1, sink.Diagnostics.Where(static item => item.Code.ToString() == "PS2702"));
    }

    [TestMethod]
    [Requirement("FR-PDF-344")]
    public void AnEquationOfADeck_IsEmbeddedUnlessTheOptionIsOff()
    {
        using Presentation deck = TestDeck.Create(1);
        var math = MathItem.FromLatex("x^2", display: true);
        _ = deck.Slides[0].Shapes.Shapes.AddTextBox(TestDeck.Box(10, 200, 300, 80), "").TextBody!.InsertMathParagraph(0, math);
        PdfExportOptions options = TestDeck.Plain with { Compliance = PdfCompliance.Pdf20 };

        (byte[] file, PdfExportResult result) = TestDeck.Export(deck, options);

        ReachabilityCheck.AssertAllReachable(file);
        string payload = GetFile(file, TaggedPdf.Elements(file, "Formula").Single(), "formula-1.mml");
        Assert.StartsWith("<math", payload);
        Assert.Contains("msup", payload);
        Assert.AreEqual(1, result.Statistics.EmbeddedFiles);

        // PDF/A-4f keeps its level because of the formula.
        (byte[] archive, PdfExportResult archived) = TestDeck.Export(deck, options with { Compliance = PdfCompliance.PdfA4f });
        Assert.AreEqual(PdfAPart.A4f, archived.Compliance.PdfA);
        Assert.AreEqual(payload, GetFile(archive, TaggedPdf.Elements(archive, "Formula").Single(), "formula-1.mml"));

        byte[] without = TestDeck.Export(deck, options with { Accessibility = new PdfAccessibilityOptions { MathMLForFormulas = false } }).File;
        Assert.DoesNotContain("/EmbeddedFile", ExportedPdf.Latin1(without));
    }

    // One formula per text, without MathML for null.
    private static byte[] Export(int major, XmpIdentification? identification, CollectingDiagnosticsSink sink, params string?[] formulas)
    {
        return TaggedPdf.Export(
            TaggedPdf.Settings with
            {
                MajorVersion = major,
                MinorVersion = major == 2 ? 0 : 7,
                Xmp = identification is null ? null : new XmpMetadata { Identification = identification },
                Diagnostics = new DiagnosticsReporter(sink),
            },
            page =>
            {
                foreach (string? formula in formulas)
                {
                    AssociatedContent[] content = formula is null ? [] : [AssociatedContent.Create(AssociatedContent.MathMlMediaType, Encoding.UTF8.GetBytes(formula))];
                    TaggedPdf.Tag(page, new StructureTag(StructureRole.Formula, "formula", associatedContent: content), () => TaggedPdf.Rect(page, 10));
                }
            });
    }

    private static string GetFile(byte[] file, string element, string name)
    {
        System.Text.RegularExpressions.Match list = System.Text.RegularExpressions.Regex.Match(element, @"/AF\[(\d+) 0 R\]");
        Assert.IsTrue(list.Success, element);
        string specification = ExportedPdf.ObjectBody(file, int.Parse(list.Groups[1].Value, CultureInfo.InvariantCulture));
        Assert.Contains("/F(" + name + ")/UF(" + name + ")/Desc(MathML of formula ", specification);
        Assert.Contains("/AFRelationship/Supplement/EF<<", specification);
        int stream = TaggedPdf.Reference(specification, "F");
        (int _, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(item => item.Number == stream);
        Assert.Contains("/Subtype/application#2Fmathml+xml", dictionary);
        return Encoding.UTF8.GetString(data);
    }
}
