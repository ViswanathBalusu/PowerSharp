// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>
/// Shapes of .ppt files compared with the .pptx files that PowerPoint made of them. The team rewrote the property tables of the shapes that take part in
/// files that PowerPoint had saved, because PowerPoint adds the DrawingML of a shape to its own .ppt files and takes that when it opens them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class DrawingPairTests
{
    private static readonly HashSet<string> s_storedAsPicture = ["V3", "V4", "V5", "V6", "V33", "V38"];

    [TestMethod]
    [Requirement("TR-PPT-006")]
    [DataRow("ppt-shape-types", 600)]
    [DataRow("ppt-shape-formats", 300)]
    [DataRow("ppt-shape-custom-geometry", 300)]
    [DataRow("ppt-shape-word-art", 30)]
    public void Shapes_AreTheOnesOfPowerPoint(string name, int atLeast)
    {
        // The No Smoking sign and the two circular arrows are the same outlines, cut into other curves.
        const string CutInOtherCurves = @"^slide (9 'S(8|9|10)'|15 'S1[4-9]') path ";
        using var deck = PptDeck.Load(Read(name, "ppt"));
        var expected = Presentation.Load(new MemoryStream(Read(name + "-converted", "pptx"), false));

        List<string> differences = PptDeck.Compare(deck.Presentation, expected, out int count, name == "ppt-shape-word-art" ? IsWordArt : PptDeck.IsRewritten);
        if (name == "ppt-shape-types")
        {
            Assert.AreEqual(9, differences.RemoveAll(static line => Regex.IsMatch(line, CutInOtherCurves)));
        }

        Assert.IsGreaterThanOrEqualTo(atLeast, count);
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(20)));
    }

    // PowerPoint itself made the letters of this deck; it has no DrawingML for the ones that it does not store as a picture.
    private static bool IsWordArt(Shape shape)
    {
        return shape.Name.StartsWith('V') && !s_storedAsPicture.Contains(shape.Name);
    }

    private static byte[] Read(string name, string format)
    {
        string id = "team-authored/" + name;
        CorpusFile? file = Corpus.Query("format:" + format + " and not malformed").FirstOrDefault(candidate => candidate.Id == id);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck " + id + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return file.ReadAllBytes();
    }
}
