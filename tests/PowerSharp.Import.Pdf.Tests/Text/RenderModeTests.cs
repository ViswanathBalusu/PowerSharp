// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Import.Pdf.Text;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Text;

/// <summary>Tests of <see cref="RenderModes"/> (T31.13.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-223")]
public sealed class RenderModeTests
{
    [TestMethod]
    [DataRow(0, true, false, 0)]
    [DataRow(1, false, true, 0)]
    [DataRow(2, true, true, 0)]
    [DataRow(3, false, false, 0)]
    [DataRow(4, true, false, 1)]
    [DataRow(5, false, true, 1)]
    [DataRow(6, true, true, 1)]
    [DataRow(7, false, false, 1)]
    public void EachMode_SaysWhatIsPainted(int mode, bool fills, bool strokes, int clips)
    {
        using PdfContentRun run = TextRun.Open($"BT /F 10 Tf {mode} Tr (A) Tj ET 0 0 1 1 re f");
        TextMark mark = run.Mark();
        Assert.AreEqual((mode, fills, strokes, !fills && !strokes), (mark.Mode, mark.Fill is not null, mark.Stroke is not null, mark.IsInvisible));
        Assert.AreEqual(clips, run.Document.Count("PS3111"));
        Assert.IsNull(run.Page.Marks[1].Clip, "The clip of the text is left out.");
    }
}
