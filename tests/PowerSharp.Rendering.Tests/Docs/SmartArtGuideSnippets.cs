// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Rendering.Tests.Docs;

/// <summary>Compiles and runs the code of <c>docs/user/smartart.md</c> (T18.30.01) and checks that the relative links of the article lead to files.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
public sealed partial class SmartArtGuideSnippets
{
    [TestMethod]
    public void TheCodeOfTheGuide_IsTheCodeThatRunsHere_AndItsLinksLeadToFiles()
    {
        string guide = File.ReadAllText(RepositoryFiles.Path("docs/user/smartart.md"));
        var compiled = File.ReadAllLines(RepositoryFiles.Path("tests/PowerSharp.Rendering.Tests/Docs/SmartArtGuideSnippets.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] lines = [.. CodeBlock().Matches(guide).SelectMany(static match => match.Groups[1].Value.Split('\n')).Select(static line => line.Trim())];

        Assert.AreNotEqual(0, lines.Length);
        foreach (string line in lines)
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }

        foreach (string target in Link().Matches(guide).Select(static match => match.Groups[1].Value).Where(static target => !target.Contains("://", StringComparison.Ordinal)))
        {
            Assert.IsTrue(File.Exists(Path.Combine(RepositoryFiles.Path("docs/user"), target.Split('#')[0])), target);
        }
    }

    [TestMethod]
    public void TheProgramOfTheGuide_Runs()
    {
        // Create a diagram.
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(100), Length.FromPoints(640), Length.FromPoints(360));
        var options = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Plan"), new SmartArtNodeSpec("Build"), new SmartArtNodeSpec("Ship")] };
        SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicProcess, options);
        SmartArtDiagram diagram = frame.Diagram;

        // The node model.
        SmartArtNode test = diagram.InsertNode(2, "Test");
        SmartArtNode unit = test.AddChild("Unit tests");
        unit.SetText("Unit and fuzz tests");
        _ = test.MoveUp();
        test.Remove(NodeRemoval.PromoteChildren);

        // Layouts and styles.
        diagram.SetLayout(SmartArtLayout.BasicChevronProcess);
        diagram.SetColorStyle(SmartArtColorStyle.ColorfulAccentColors);
        diagram.SetQuickStyle(SmartArtQuickStyle.IntenseEffect);
        diagram.SetReversed(true);

        // The drawing.
        diagram.RefreshDrawing(RenderingLayoutServices.Default.SmartArt!);
        Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        Assert.HasCount(4, diagram.Nodes);

        // Convert to shapes.
        GroupShape group = frame.ConvertToShapes(RenderingLayoutServices.Default.SmartArt);
        Assert.IsNotNull(group);
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)#][^)]*)\)")]
    private static partial Regex Link();
}
