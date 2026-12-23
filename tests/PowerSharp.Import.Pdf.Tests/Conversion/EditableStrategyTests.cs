// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Tests.Text;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="EditableStrategy"/> and <see cref="GroupConverter"/> (T31.16.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class EditableStrategyTests
{
    private const string Groups = "/XObject << /F 5 0 R >> /ExtGState << /M << /BM /Multiply >> /H << /ca 0.5 >> /S << /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >> >>";

    private static readonly (string, byte[]?)[] s_forms =
    [
        ("<< /Type /XObject /Subtype /Form /BBox [0 0 200 100] /Group << /S /Transparency >> >>", "1 0 0 rg 20 20 40 40 re f 0 0 1 rg 100 20 40 40 re f"u8.ToArray()),
        ("<< /Type /XObject /Subtype /Form /BBox [0 0 200 100] /Group << /S /Transparency /CS /DeviceGray >> >>", "1 g 0 0 200 40 re f"u8.ToArray()),
    ];

    private static EditableRun Open(string content, bool hasRasterizer = true)
    {
        return new EditableRun(content, Groups, hasRasterizer, objects: s_forms);
    }

    [TestMethod]
    [Requirement("FR-IMP-300")]
    public void AGroup_BecomesItsShapes()
    {
        using EditableRun run = Open("0 1 0 rg 10 10 60 60 re f /F Do 0 g 0 0 10 10 re f");
        Assert.AreEqual("Rectangle|Rectangle|Rectangle|Rectangle", run.Kinds);
        run.Run.AssertReported();
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-300")]
    public void ATranslucentGroup_GivesItsOpacityToItsShapes()
    {
        using EditableRun run = Open("/H gs /F Do");
        Assert.IsTrue(run.Xml().All(static xml => xml.Contains("<alpha val=\"50000\" />", System.StringComparison.Ordinal)));
        Assert.HasCount(2, run.Shapes);
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-300")]
    [DataRow("/M gs /F Do", 1, DisplayName = "a blend mode")]
    [DataRow("/S gs /F Do", 0, DisplayName = "a soft mask of a group")]
    [DataRow("/S gs 1 0 0 rg 20 20 40 40 re f", 0, DisplayName = "a soft mask of a path")]
    public void AnEffect_IsDrawnIntoAPicture(string content, int reported)
    {
        using EditableRun run = Open(content);
        Assert.AreEqual("Picture", run.Kinds);
        run.Run.AssertReported(reported == 0 ? [] : [("PS3112", reported)]);
        run.AssertLooksLikePage(0.98, 2);
    }

    [TestMethod]
    [Requirement("FR-IMP-300")]
    [DataRow("/M gs /F Do", "Rectangle|Rectangle")]
    [DataRow("/S gs /F Do", "Rectangle|Rectangle")]
    [DataRow("/S gs 1 0 0 rg 20 20 40 40 re f", "Rectangle")]
    public void AnEffect_WithoutARasterizer_IsDropped(string content, string expected)
    {
        using EditableRun run = Open(content, hasRasterizer: false);
        Assert.AreEqual(expected, run.Kinds);
        run.Run.AssertReported(("PS3112", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-301")]
    public void TextAndGraphics_KeepThePaintingOrder()
    {
        using PdfContentRun page = TextRun.Open("1 0 0 rg 10 10 20 20 re f BT /F 10 Tf 15 15 Td (AB) Tj ET 0 0 1 rg 40 10 20 20 re f 0 g 0 0 200 1 re f");
        using var run = new EditableRun(page, text: static (marks, _, _) => new PlannedTexts(
            [new PlannedText(1, static shapes => new NamedShape(new AutoShape { DeclaredGeometry = PresetGeometry.Create(PresetShape.Rectangle) }, "TextBox").AddTo(shapes))],
            new HashSet<PageMark>([marks[^1]], ReferenceEqualityComparer.Instance)));
        Assert.AreEqual("Rectangle|TextBox|Rectangle", run.Kinds);
        Assert.AreEqual(new EditableCounts(3, 1, 0), run.Counts);
    }

    [TestMethod]
    [Requirement("FR-IMP-301")]
    public void MoreShapesThanTheLimit_AreLeftOut()
    {
        using var page = new PdfContentRun("1 0 0 rg 0 0 10 10 re f 0 1 0 rg 20 0 10 10 re f 0 0 1 rg 40 0 10 10 re f");
        using var run = new EditableRun(page, most: 2);
        Assert.AreEqual(3, run.Plan.Count);
        Assert.AreEqual(new EditableCounts(2, 0, 0), run.Counts);
        Assert.HasCount(2, run.Shapes);
        page.AssertReported(("PS3119", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-300")]
    public void InvisibleMarks_AreDropped()
    {
        using var run = new EditableRun("/Z gs 0 0 10 10 re f 5 5 m 50 50 l S 10 10 m f", "/ExtGState << /Z << /ca 0 /CA 0 >> >>");
        Assert.IsEmpty(run.Shapes);
    }
}
