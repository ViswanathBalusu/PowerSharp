// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Annotations;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Annotations;

/// <summary>Tests of <see cref="AppearanceFlattener"/> (T31.14.07). Appearance 5 fills its box of 10 by 20 units, and appearance 6 is that box turned by 90 degrees.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-263")]
[Requirement("FR-IMP-264")]
public sealed class AppearanceFlattenerTests
{
    private const PdfAnnotationPolicy Printable = PdfAnnotationPolicy.LinksAndPrintableAppearances;

    private static IReadOnlyList<PageMark> Interpret(string annotations, PdfAnnotationPolicy policy = Printable, string content = "", Action<PdfTestDocument>? check = null, PdfImportLimits? limits = null)
    {
        (string, byte[]?)[] objects = PdfTestDocument.PageObjects(
            Encoding.ASCII.GetBytes(content), string.Empty,
            ("<< /Subtype /Form /BBox [0 0 10 20] >>", "0 0 10 20 re f"u8.ToArray()),
            ("<< /Subtype /Form /BBox [0 0 10 20] /Matrix [0 1 -1 0 0 0] >>", "0 0 10 20 re f"u8.ToArray()),
            ("<< /Type /OCG >>", null));
        objects[0] = ("<< /Type /Catalog /Pages 2 0 R /OCProperties << /D << /OFF [7 0 R] >> >> >>", null);
        objects[2] = (objects[2].Item1.Replace("/Contents", $"/Annots [{annotations}] /Contents", StringComparison.Ordinal), null);
        using var document = PdfTestDocument.Open(limits, objects);
        PageContent page = new ContentInterpreter(document.Document).Interpret(document.Document.Pages.Pages.Single(), policy);
        check?.Invoke(document);
        return page.Marks;
    }

    private static string Stamp(string entries, string subtype = "Stamp")
    {
        return $"<< /Subtype /{subtype} /Rect [100 50 120 60] {entries} >>";
    }

    [TestMethod]
    public void AnAppearance_FillsTheRectangle()
    {
        var mark = (PathMark)Interpret(Stamp("/F 4 /AP << /N 5 0 R >>"), content: "q 5 0 0 5 0 0 cm 0 0 1 1 re W n").Single();
        Assert.AreEqual("M 100,50 L 120,50 L 120,60 L 100,60 Z", PdfContentRun.Text(mark.Path), "The state that the page left behind does not count.");
        Assert.AreEqual(new PdfRectangle(100, 50, 120, 60), mark.Clip!.Bounds);
        Assert.AreEqual(1, mark.Clip.Count);
    }

    [TestMethod]
    public void ATurnedAppearance_FillsTheRectangleToo()
    {
        var mark = (PathMark)Interpret(Stamp("/F 4 /AP << /N 6 0 R >>")).Single();
        Assert.AreEqual("M 120,50 L 120,60 L 100,60 L 100,50 Z", PdfContentRun.Text(mark.Path), "The box is 20 by 10 after its matrix, and lies left of the origin.");
    }

    [TestMethod]
    [DataRow("/F 4", 0, 0, 1, 1, DisplayName = "Printed")]
    [DataRow("", 0, 0, 0, 1, DisplayName = "On the screen only")]
    [DataRow("/F 6", 0, 0, 0, 0, DisplayName = "Hidden")]
    [DataRow("/F 36", 0, 0, 0, 0, DisplayName = "Printed, but not on the screen")]
    public void ThePolicy_SaysWhatIsPainted(string flags, int none, int links, int printable, int all)
    {
        int[] expected = [none, links, printable, all];
        foreach (PdfAnnotationPolicy policy in Enum.GetValues<PdfAnnotationPolicy>())
        {
            Assert.HasCount(expected[(int)policy], Interpret(Stamp(flags + " /AP << /N 5 0 R >>"), policy), policy.ToString());
        }
    }

    [TestMethod]
    [DataRow("Widget", 1)]
    [DataRow("FreeText", 1)]
    [DataRow("Link", 0)]
    [DataRow("Popup", 0)]
    public void Subtypes_ArePaintedButForLinksAndPopups(string subtype, int count)
    {
        Assert.HasCount(count, Interpret(Stamp("/F 4 /AP << /N 5 0 R >>", subtype)));
    }

    [TestMethod]
    [DataRow("/AS /On", 1)]
    [DataRow("/AS /Off", 0)]
    [DataRow("", 0)]
    public void States_AreChosenByTheirName(string state, int count)
    {
        Assert.HasCount(count, Interpret(Stamp($"/F 4 /AP << /N << /On 5 0 R >> >> {state}", "Widget")));
    }

    [TestMethod]
    public void HiddenOptionalContent_IsNotPainted()
    {
        Assert.IsEmpty(Interpret(Stamp("/F 4 /OC 7 0 R /AP << /N 5 0 R >>"), check: static document => Assert.AreEqual(1, document.Count("PS3116"))));
    }

    [TestMethod]
    [DataRow("/Rect [0 0 0 9]")]
    [DataRow("/Rect [0 0]")]
    [DataRow("/AP << >>")]
    [DataRow("/AP 3")]
    public void DamagedAnnotations_AreLeftOut(string entries)
    {
        string rest = (entries.Contains("Rect", StringComparison.Ordinal) ? string.Empty : "/Rect [0 0 9 9] ") + (entries.Contains("AP", StringComparison.Ordinal) ? string.Empty : "/AP << /N 5 0 R >>");
        Assert.IsEmpty(Interpret($"<< /Subtype /Stamp /F 4 {entries} {rest} >>"));
    }

    [TestMethod]
    public void APageThatWasCutOff_HasNoAppearances()
    {
        IReadOnlyList<PageMark> marks = Interpret(Stamp("/F 4 /AP << /N 5 0 R >>"), content: "0 0 1 1 re f q Q", limits: new PdfImportLimits { MaxOperatorsPerPage = 3 });
        Assert.HasCount(1, marks);
    }
}
