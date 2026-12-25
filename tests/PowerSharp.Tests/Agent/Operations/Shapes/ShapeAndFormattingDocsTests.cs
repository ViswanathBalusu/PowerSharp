// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Agent.Operations.Shapes;

/// <summary>
/// <c>docs/agents/operations/shapes.md</c> and <c>formatting.md</c> have a section for every operation and a row for every error code and lint rule, and
/// their examples apply (T09.27.04, T10.25.04, FR-AIX-092).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-092")]
public sealed partial class ShapeAndFormattingDocsTests
{
    [TestMethod]
    [DataRow("shapes.md", "Shapes", "09", 18, 10)]
    [DataRow("formatting.md", "Formatting", "10", 15, 10)]
    public void EveryOperationCodeAndRule_HasItsText(string page, string group, string area, int codes, int rules)
    {
        string text = Page(page);
        string[] operations = [.. OperationRegistry.Core.Operations.Where(operation => operation.Group == group).Select(static operation => operation.Name)];

        CollectionAssert.AreEquivalent(operations, Heading().Matches(text).Select(static match => match.Groups[1].Value).Where(static name => char.IsLower(name[0])).ToArray());
        for (int code = 1; code <= codes; code++)
        {
            StringAssert.Contains(text, FormattableString.Invariant($"| `PSA{area}{code:00}` |"));
        }

        for (int rule = 1; rule <= rules; rule++)
        {
            StringAssert.Contains(text, FormattableString.Invariant($"| `PSL{area}{rule:00}` |"));
        }
    }

    [TestMethod]
    [DataRow("shapes.md", 24)]
    [DataRow("formatting.md", 7)]
    public void EveryExample_Applies(string page, int count)
    {
        string[] examples = [.. Example().Matches(Page(page)).Select(static match => match.Groups[1].Value)];
        Assert.HasCount(count, examples);
        foreach (string example in examples)
        {
            using var deck = Presentation.Create();
            Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[0]);
            slide.Shapes.Shapes.Clear();
            AutoShape a = Box(slide, 1);
            AutoShape b = Box(slide, 4);
            AutoShape c = Box(slide, 7);
            GroupShape group = slide.Shapes.Group([Box(slide, 2), Box(slide, 3)]);
            Connector connector = slide.Shapes.Shapes.AddLine(new Point2D(Length.FromInches(1), Length.FromInches(5)), new Point2D(Length.FromInches(3), Length.FromInches(5)));
            string json = example.Replace("@slide", Ref(slide), StringComparison.Ordinal)
                .Replace("@group", Ref(group), StringComparison.Ordinal)
                .Replace("@connector", Ref(connector), StringComparison.Ordinal)
                .Replace("@a", Ref(a), StringComparison.Ordinal)
                .Replace("@b", Ref(b), StringComparison.Ordinal)
                .Replace("@c", Ref(c), StringComparison.Ordinal);
            if (json.Contains("@picture", StringComparison.Ordinal))
            {
                PictureFrame picture = slide.Shapes.Shapes.AddPicture(deck.Images.Add(TestPng.Write(new RgbaImage(4, 4))).Reference);
                json = json.Replace("@picture", Ref(picture), StringComparison.Ordinal);
            }

            ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(deck, "{ \"ops\": [ " + json + " ] }");

            Assert.AreEqual(ApplyStatus.Applied, result.Status, example + " " + string.Join("; ", result.Errors));
        }
    }

    private static string Page(string name)
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/agents/operations/" + name)).ReplaceLineEndings("\n");
    }

    private static AutoShape Box(Slide slide, int column)
    {
        return slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(column), Length.FromInches(2), Length.FromInches(0.8), Length.FromInches(0.8)));
    }

    private static string Ref(object element)
    {
        Assert.IsTrue(ElementRef.TryOf(element, out ElementRef? found));
        return found!.ToString();
    }

    [GeneratedRegex("^## (\\S+)$", RegexOptions.Multiline)]
    private static partial Regex Heading();

    [GeneratedRegex("^```json\n(.+?)\n```$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Example();
}
