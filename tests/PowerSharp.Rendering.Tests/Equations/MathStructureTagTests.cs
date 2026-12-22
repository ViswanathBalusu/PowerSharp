// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Equations;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Equations;

/// <summary>Tests of the <c>Formula</c> structure element of an equation on a tagged page (T19.17.02, FR-MTH-211, RR-MTH-010).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-211")]
[Requirement("RR-MTH-010")]
public sealed class MathStructureTagTests
{
    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    private static TestSceneEnvironment Scene(out MathItem item)
    {
        FontFace face = MathRunLayoutTests.TestFont.Load(1000, MathTestFont.Table(), new Dictionary<int, ushort> { [0x1D465] = 4 });
        TestSceneEnvironment scene = MathScene.New(new MathScene.OneFace(face));
        item = MathScene.Add(scene, MathBuilder.Zone(MathBuilder.Text("x")));
        return scene;
    }

    private static StructureTag[] Formulas(ScenePage page)
    {
        var formulas = new List<StructureTag>();
        foreach (Command command in page.DisplayList.Commands.ToArray())
        {
            if (command.Opcode == Opcode.BeginTag && (StructureTag)page.DisplayList.Resources[command.AsBeginTag().Tag] is { Role: StructureRole.Formula } tag)
            {
                formulas.Add(tag);
            }
        }

        return [.. formulas];
    }

    [TestMethod]
    public void TaggedPage_WrapsTheEquationInAFormulaWithTextAndMathML()
    {
        using TestSceneEnvironment scene = Scene(out MathItem item);

        ScenePage page = scene.BuildSlide(0, s_tagged);

        StructureTag tag = Assert.ContainsSingle(Formulas(page));
        Assert.AreEqual("x", tag.AlternateText);

        // The equation is all that its line has.
        RectangleF line = page.Metrics.Elements.Single(static element => element.Text is not null).Text!.ContentBounds;
        RectangleF box = tag.BoundingBox!.Value;
        Assert.IsGreaterThan(0, box.Width);
        Assert.AreEqual(line.X, box.X, 0.01f);
        Assert.AreEqual(line.Width, box.Width, 0.01f);
        Assert.IsTrue(box.Top >= line.Top - 0.01f && box.Bottom <= line.Bottom + 0.01f, box.ToString());

        AssociatedContent mathml = Assert.ContainsSingle(tag.AssociatedContent.ToArray());
        Assert.AreEqual("application/mathml+xml", mathml.MediaType);
        string text = Encoding.UTF8.GetString(mathml.Bytes.Span);
        Assert.StartsWith("<math", text);
        Assert.Contains("<mi>x</mi>", text);
        Assert.IsFalse(item.IsDisplay);
    }

    [TestMethod]
    public void UntaggedPage_HasNoFormula()
    {
        using TestSceneEnvironment scene = Scene(out _);

        Assert.IsEmpty(Formulas(scene.BuildSlide(0)));
    }
}
