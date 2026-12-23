// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Editable;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="FillRuleNormalizer"/> (T31.16.03). Shapes fill with the even-odd rule, and other programs with the nonzero one, so the result must not depend on it.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FillRuleNormalizerTests
{
    private const string Star = "50 95 m 78 9 l 5 62 l 95 62 l 22 9 l h ";

    [TestMethod]
    [Requirement("FR-IMP-292")]
    [DataRow("10 10 80 80 re 30 30 40 40 re f*", DisplayName = "a donut of squares in the same direction, even-odd")]
    [DataRow("10 10 80 80 re 30 30 40 40 re f", DisplayName = "a filled donut, nonzero")]
    [DataRow("10 10 80 80 re 30 30 m 30 70 l 70 70 l 70 30 l h f", DisplayName = "a donut of squares in opposite directions, nonzero")]
    [DataRow("10 10 80 80 re 30 30 m 30 70 l 70 70 l 70 30 l h f*", DisplayName = "a donut of squares in opposite directions, even-odd")]
    [DataRow("10 10 80 80 re 20 20 60 60 re 40 40 20 20 re f*", DisplayName = "an island in a donut")]
    [DataRow("10 10 50 50 re 40 40 50 50 re f", DisplayName = "overlapping squares, nonzero")]
    [DataRow("10 10 50 50 re 40 40 50 50 re f*", DisplayName = "overlapping squares, even-odd")]
    [DataRow(Star + "f", DisplayName = "a star, nonzero")]

    [DataRow("10 10 20 20 re 50 10 20 20 re f", DisplayName = "separate squares")]
    public void AnArea_IsTheSameUnderBothRules(string content)
    {
        using var run = new EditableRun("0 0.3 0.6 rg " + content);
        Assert.HasCount(1, run.Shapes);
        run.AssertLooksLikePage(0.995, 0.5);

        // The result drawn under the other rule is the same as well.
        var item = (PathItem)run.Plan.Graphics[0];
        PdfPath path = PathConverter.Transform(item.Path, ListRun.ToList);
        foreach (string rule in new[] { "f", "f*" })
        {
            using var page = new ListRun("0 0.3 0.6 rg " + ToContent(path) + rule);
            using var original = new ListRun(run.Run);
            (int, int)[] points = [(15, 15), (25, 25), (35, 35), (50, 50), (45, 45), (55, 25), (65, 65), (85, 85), (50, 40), (40, 55), (60, 20)];
            Assert.AreEqual(original.Pixels(points), page.Pixels(points), rule);
        }
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    public void AStarUnderTheEvenOddRule_KeepsItsPath()
    {
        // One subpath cannot be turned against itself, and shapes fill with the even-odd rule.
        using var run = new EditableRun(Star + "f*");
        run.AssertLooksLikePage(0.995, 0.5);
        run.Run.AssertReported(("PS3122", 1));
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    public void ALineAroundOverlappingAreas_KeepsItsPath()
    {
        using var run = new EditableRun("1 0 0 rg 0 0 1 RG 3 w 10 10 50 50 re 40 40 50 50 re B");
        Assert.AreEqual("Freeform|Freeform", run.Kinds);
        run.AssertLooksLikePage();
    }

    [TestMethod]
    [Requirement("FR-IMP-292")]
    public void AnAreaThatTakesTooManySteps_IsReported()
    {
        using var run = new PdfContentRun("10 10 50 50 re 40 40 50 50 re f", limits: null);
        using var editable = new EditableRun(run, limits: new PdfImportLimits { MaxPathStepsPerPage = 1 });
        Assert.HasCount(1, editable.Shapes);
        run.AssertReported(("PS3119", 1));
    }

    private static string ToContent(PdfPath path)
    {
        var text = new System.Text.StringBuilder();
        int next = 0;
        foreach (PdfPathVerb verb in path.Verbs)
        {
            int count = verb switch { PdfPathVerb.Close => 0, PdfPathVerb.Cubic => 3, _ => 1 };
            for (int i = 0; i < count; i++)
            {
                _ = text.Append(System.Globalization.CultureInfo.InvariantCulture, $"{path.Points[next].X:0.####} {path.Points[next++].Y:0.####} ");
            }

            _ = text.Append(verb switch { PdfPathVerb.Move => "m ", PdfPathVerb.Line => "l ", PdfPathVerb.Cubic => "c ", _ => "h " });
        }

        return text.ToString();
    }
}
