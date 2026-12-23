// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Paint;

/// <summary>Tests of <see cref="Transparency"/> and of what marks say about transparency (T31.14.03). The group of a mask is object 5.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-243")]
public sealed class TransparencyTests
{
    private const string Group = "<< /Subtype /Form /BBox [0 0 9 9] /Matrix [1 0 0 1 1 0] /Group << /S /Transparency /CS /DeviceRGB >> >>";

    private static PdfContentRun Run(string state, string content = "/G gs 0 0 1 1 re f", params (string, byte[]?)[] objects)
    {
        return new PdfContentRun(content, $"/ExtGState << /G << {state} >> /N << /SMask /None >> >>", null, objects.Length == 0 ? [(Group, Encoding.ASCII.GetBytes("1 g 2 2 3 3 re f"))] : objects);
    }

    [TestMethod]
    public void EachBlendMode_IsOnTheMark()
    {
        foreach (PdfBlendMode mode in Enum.GetValues<PdfBlendMode>())
        {
            using PdfContentRun run = Run($"/BM /{mode} /ca 0.25 /CA 0.75", "/G gs 0 0 1 1 re B");
            Assert.AreEqual(mode, run.Path.BlendMode);
            Assert.AreEqual((0.25, 0.75), (run.Path.Alpha, run.Path.Stroke!.Alpha));
        }

        using PdfContentRun compatible = Run("/BM /Compatible");
        Assert.AreEqual(PdfBlendMode.Normal, compatible.Path.BlendMode);
        using PdfContentRun list = Run("/BM [/Unknown /Screen /Multiply]");
        Assert.AreEqual(PdfBlendMode.Screen, list.Path.BlendMode);
    }

    [TestMethod]
    public void LuminosityMasks_HaveAGroupAndABackdrop()
    {
        using PdfContentRun run = Run("/SMask << /S /Luminosity /G 5 0 R /BC [1 0 0] >>", "2 0 0 2 0 0 cm /G gs 3 0 0 3 0 0 cm 0 0 1 1 re f");
        PdfMaskContent mask = run.Path.SoftMask!.Content!;

        Assert.AreEqual((true, new PdfRgb(255, 0, 0)), (mask.IsLuminosity, mask.Backdrop));
        var mark = (PathMark)mask.Content.Marks.Single();
        Assert.AreEqual(new PdfRectangle(6, 4, 12, 10), mark.Path.Bounds, "The matrix of the form, then the one in force when the mask was set.");
        Assert.AreEqual(new PdfRectangle(2, 0, 20, 18), mark.Clip!.Bounds);
        run.AssertReported();
    }

    [TestMethod]
    public void AlphaMasks_HaveNoBackdrop()
    {
        using PdfContentRun run = Run("/SMask << /S /Alpha /G 5 0 R /BC [1 1 1] >>");
        Assert.AreEqual((false, PdfRgb.Black), (run.Path.SoftMask!.Content!.IsLuminosity, run.Path.SoftMask.Content.Backdrop));
    }

    [TestMethod]
    public void AMask_IsInterpretedOnceAndCanBeRemoved()
    {
        using PdfContentRun run = Run("/SMask << /S /Alpha /G 5 0 R >>", "/G gs 0 0 1 1 re f /G gs 0 0 1 1 re f /N gs 0 0 1 1 re f");

        Assert.AreSame(run.Page.Marks[0].SoftMask!.Content, run.Page.Marks[1].SoftMask!.Content);
        Assert.IsNull(run.Page.Marks[2].SoftMask);
        Assert.AreEqual(12, run.Page.OperatorCount, "Nine of the page and three of the group.");
    }

    [TestMethod]
    public void AMaskThatNoMarkUses_IsNotInterpreted()
    {
        using PdfContentRun run = Run("/SMask << /S /Alpha /G 5 0 R >>", "/G gs");
        Assert.AreEqual(1, run.Page.OperatorCount);
    }

    [TestMethod]
    [DataRow("/TR /Identity", 0, null)]
    [DataRow("/TR << /FunctionType 2 /Domain [0 1] /N 2 >>", 0, "0 64 255")]
    [DataRow("/TR << /FunctionType 2 /Domain [0 1] /C0 [1] /C1 [0] /N 1 >>", 0, "255 127 0")]
    [DataRow("/TR << /FunctionType 2 /Domain [0 1] /C0 [0 0] /C1 [1 1] /N 1 >>", 1, null)]
    [DataRow("/TR (x)", 1, null)]
    public void TransferFunctions_BecomeTables(string entry, int reported, string? table)
    {
        using PdfContentRun run = Run($"/SMask << /S /Alpha /G 5 0 R {entry} >>");
        byte[]? actual = run.Path.SoftMask!.Content!.Transfer;
        Assert.AreEqual(table, actual is null ? null : $"{actual[0]} {actual[128]} {actual[255]}");
        Assert.AreEqual(reported, run.Document.Count("PS3112"));
    }

    [TestMethod]
    [DataRow("<< /S /Alpha >>")]
    [DataRow("<< /S /Unknown /G 5 0 R >>")]
    public void UnusableMasks_AreLeftOut(string mask)
    {
        using PdfContentRun run = Run($"/SMask {mask}");
        Assert.IsNull(run.Path.SoftMask);
        run.AssertReported(("PS3104", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-503")]
    public void AMaskThatUsesItself_IsBounded()
    {
        const string State = "/ExtGState << /G << /SMask << /S /Alpha /G 5 0 R >> >> >>";
        using PdfContentRun run = Run(
            "/SMask << /S /Alpha /G 5 0 R >>", objects: ($"<< /Subtype /Form /BBox [0 0 9 9] /Resources << {State} >> >>", Encoding.ASCII.GetBytes("/G gs 0 0 1 1 re f")));

        Assert.IsNull(run.Path.SoftMask!.Content!.Content.Marks.Single().SoftMask);
        run.AssertReported(("PS3104", 1));
    }
}
