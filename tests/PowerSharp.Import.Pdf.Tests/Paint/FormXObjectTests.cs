// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Paint;

/// <summary>Tests of <see cref="PdfFormXObject"/> and of the group marks of <see cref="ContentInterpreter"/> (T31.14.04). The form F is object 5 and the form G object 6.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-244")]
[Requirement("FR-IMP-245")]
public sealed class FormXObjectTests
{
    private const string Resources = "/XObject << /F 5 0 R /G 6 0 R >> /ExtGState << /S << /ca 0.5 /CA 0.25 /BM /Multiply >> >>";

    private static (string, byte[]?) Form(string entries, string content)
    {
        return ($"<< /Subtype /Form {entries} >>", Encoding.ASCII.GetBytes(content));
    }

    [TestMethod]
    public void NestedForms_ApplyTheirMatricesAndBoxes()
    {
        using var run = new PdfContentRun(
            "2 0 0 2 0 0 cm /F Do", Resources, null, Form("/Matrix [1 0 0 1 10 0] /BBox [0 0 20 20]", "/G Do"), Form("/Matrix [0 1 -1 0 0 0] /BBox [0 -5 5 0]", "0 0 1 1 re f"));

        Assert.AreEqual("M 20,0 L 20,2 L 18,2 L 18,0 Z", PdfContentRun.Text(run.Path.Path));
        Assert.AreEqual(2, run.Path.Clip!.Count);
        Assert.AreEqual(new PdfRectangle(20, 0, 30, 10), run.Path.Clip.Bounds);
        run.AssertReported();
    }

    [TestMethod]
    public void AGroup_TakesTheTransparencyOfTheState()
    {
        using var run = new PdfContentRun(
            "/S gs /F Do 0 0 1 1 re f", Resources, null, Form("/BBox [0 0 9 9] /Group << /S /Transparency /I true >>", "0 0 1 1 re B /S gs 0 0 1 1 re f"));
        var group = (GroupMark)run.Page.Marks[0];

        Assert.AreEqual((0.5, PdfBlendMode.Multiply, true), (group.Alpha, group.BlendMode, group.IsIsolated));
        Assert.IsNull(group.Clip, "The box clips what is in the group.");
        var first = (PathMark)group.Marks[0];
        Assert.AreEqual((1d, 1d, PdfBlendMode.Normal), (first.Alpha, first.Stroke!.Alpha, first.BlendMode));
        Assert.AreEqual((0.5, PdfBlendMode.Multiply), (group.Marks[1].Alpha, group.Marks[1].BlendMode));
        Assert.AreEqual(0.5, run.Page.Marks[1].Alpha, "The state is as it was after the form.");
        run.AssertReported();
    }

    [TestMethod]
    public void AFormWithoutAGroup_LeavesTheTransparencyToItsMarks()
    {
        using var run = new PdfContentRun("/S gs /F Do", Resources, null, Form("/Group << /S /Other >>", "0 0 1 1 re f 0 0 2 2 re f"));

        Assert.HasCount(2, run.Page.Marks);
        Assert.IsTrue(run.Page.Marks.All(static mark => mark is PathMark { Alpha: 0.5, BlendMode: PdfBlendMode.Multiply }));
    }

    [TestMethod]
    public void KnockoutGroups_AreReported()
    {
        using var run = new PdfContentRun("/F Do", Resources, null, Form("/Group << /S /Transparency /K true >>", "0 0 1 1 re f /M MP"));

        Assert.HasCount(1, ((GroupMark)run.Page.Marks.Single()).Marks);
        Assert.AreEqual(0, run.Page.Points.Single().MarkIndex, "A point in a group is at the place of the group.");
        run.AssertReported(("PS3112", 1));
    }

    [TestMethod]
    public void AnEmptyGroup_IsNotAMark()
    {
        using var run = new PdfContentRun("/F Do", Resources, null, Form("/Group << /S /Transparency >>", "q Q"));
        Assert.IsEmpty(run.Page.Marks);
    }

    [TestMethod]
    public void Resources_FallBackToThoseOfTheParent()
    {
        using var run = new PdfContentRun("/F Do", Resources, null, Form(string.Empty, "/S gs 0 0 1 1 re f"), Form(string.Empty, "0 0 1 1 re f"));
        Assert.AreEqual(0.5, run.Path.Alpha);

        using var own = new PdfContentRun("/F Do", Resources, null, Form("/Resources << >>", "/S gs 0 0 1 1 re f"));
        Assert.AreEqual(1d, own.Path.Alpha);
        own.AssertReported(("PS3107", 1));
    }

    [TestMethod]
    public void ReferenceXObjects_ShowTheirProxy()
    {
        using var run = new PdfContentRun("/F Do", Resources, null, Form("/Ref << /F (other.pdf) /Page 0 >>", "0 0 3 3 re f"));
        Assert.AreEqual(3d, run.Path.Path.Bounds.X1);
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void Recursion_IsBounded()
    {
        using var loop = new PdfContentRun(
            "/F Do", Resources, null, Form("/Group << /S /Transparency >>", "0 0 1 1 re f /G Do"), Form("/Group << /S /Transparency >>", "0 0 2 2 re f /F Do"));
        var outer = (GroupMark)loop.Page.Marks.Single();
        Assert.HasCount(1, ((GroupMark)outer.Marks[1]).Marks);
        loop.AssertReported(("PS3104", 1));

        using var deep = new PdfContentRun("/F Do", Resources, new PdfImportLimits { MaxFormDepth = 1 }, Form(string.Empty, "0 0 1 1 re f /G Do"), Form(string.Empty, "0 0 2 2 re f"));
        Assert.AreEqual(1d, deep.Path.Path.Bounds.X1);
        deep.AssertReported(("PS3119", 1));
    }
}
