// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Tags;
using PowerSharp.Rendering.Tests.Equations;
using PowerSharp.Rendering.Tests.Scene.Frames;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Tagging;

/// <summary>The MathML of equations on their <c>Formula</c> elements (T24.15.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-411")]
public sealed class FormulaTaggingTests
{
    private const string Fraction = @"\frac{a}{b}";
    private const string Matrix = @"\begin{matrix}1 & 0 \\ 0 & 1\end{matrix}";

    private static readonly RenderOptions s_tagged = new() { Structure = StructureMode.Tagged };

    [TestMethod]
    public void TheMathMLOfTheRenderer_IsOnItsFormula_AndTheSameInTwoBuilds()
    {
        using TestSceneEnvironment scene = MathScene.New(TestFonts.Provider);
        MathItem fraction = MathScene.Add(scene, MathConverter.ParseLatex(Fraction, display: true));
        MathItem matrix = MathScene.Add(scene, MathConverter.ParseLatex(Matrix, display: true));
        RenderOptions options = s_tagged with { Contributors = SceneContributors.Default with { Math = new Renderer(static math => "<math><!--" + MathPlainText.GetAccessibleText(math).Length + "--></math>") } };

        ScenePage page = scene.BuildSlide(0, options);

        StructureTag[] tags = Formulas(page);
        Assert.HasCount(2, tags);
        AssertTag(fraction, tags[0]);
        AssertTag(matrix, tags[1]);
        Assert.AreNotEqual(GetMathML(tags[0]), GetMathML(tags[1]));
        string dump = StructureDump.Of(page.DisplayList);
        Assert.Contains("application/mathml+xml=\"sha256:" + Convert.ToHexStringLower(SHA256.HashData(tags[1].AssociatedContent[0].Bytes.Span)) + "\"", dump);
        Assert.AreEqual(dump, StructureDump.Of(scene.BuildSlide(0, options).DisplayList));

        static void AssertTag(MathItem item, StructureTag tag)
        {
            string text = MathPlainText.GetAccessibleText(item.Content);
            Assert.AreEqual(text, tag.AlternateText);
            Assert.AreEqual("application/mathml+xml", tag.AssociatedContent[0].MediaType);
            Assert.AreEqual("<math><!--" + text.Length + "--></math>", GetMathML(tag));
        }
    }

    [TestMethod]
    public void TheBuiltInRenderer_GivesMathMLCore()
    {
        using TestSceneEnvironment scene = MathScene.New(TestFonts.Provider);
        MathItem fraction = MathScene.Add(scene, MathConverter.ParseLatex(Fraction, display: true));

        StructureTag tag = Assert.ContainsSingle(Formulas(scene.BuildSlide(0, s_tagged)));

        Assert.AreEqual(MathConverter.ToMathML(fraction.Content, new MathMLWriteOptions(MathMLProfile.Core)), GetMathML(tag));
        Assert.Contains("<mfrac", GetMathML(tag));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARendererWithoutMathML_GivesAnAlternateTextOnly(bool throws)
    {
        using TestSceneEnvironment scene = MathScene.New(TestFonts.Provider);
        _ = MathScene.Add(scene, MathConverter.ParseLatex(Fraction, display: true));
        var renderer = new Renderer(_ => throws ? throw new InvalidOperationException() : null);

        StructureTag tag = Assert.ContainsSingle(Formulas(scene.BuildSlide(0, s_tagged with { Contributors = SceneContributors.Default with { Math = renderer } })));

        Assert.IsFalse(string.IsNullOrEmpty(tag.AlternateText));
        Assert.IsTrue(tag.AssociatedContent.IsEmpty);
    }

    [TestMethod]
    public void APictureInPlaceOfTheEquation_HasAnAlternateTextOnly()
    {
        using Presentation loaded = InlineMathTests.Load(withPicture: true, string.Empty);
        using var session = RenderSession.Create(loaded, s_tagged with { Contributors = SceneContributors.Default with { Math = null } }, TestFonts.Provider);

        ScenePage page = session.BuildPage(session.GetPages(PageSelection.AllSlides).Single());

        StructureTag tag = Assert.ContainsSingle(Formulas(page));
        Assert.AreEqual("x", tag.AlternateText);
        Assert.IsTrue(tag.AssociatedContent.IsEmpty);
        Command[] commands = page.DisplayList.Commands.ToArray();
        int picture = Array.FindIndex(commands, static command => command.Opcode == Opcode.DrawImage);
        int formula = Array.FindIndex(commands, command => command.Opcode == Opcode.BeginTag && ReferenceEquals(page.DisplayList.Resources[command.AsBeginTag().Tag], tag));
        Assert.IsTrue(formula >= 0 && picture > formula, FrameScene.Order(page));
    }

    private static string GetMathML(StructureTag tag)
    {
        return Encoding.UTF8.GetString(tag.AssociatedContent[0].Bytes.Span);
    }

    private static StructureTag[] Formulas(ScenePage page)
    {
        return
        [
            .. page.Commands(Opcode.BeginTag).Select(command => (StructureTag)page.DisplayList.Resources[command.AsBeginTag().Tag]).Where(static tag => tag.Role == StructureRole.Formula),
        ];
    }

    private sealed class Renderer(Func<MathContent, string?> mathml) : IInlineMathRenderer
    {
        public bool CanRender(MathContent math)
        {
            return true;
        }

        public void Render(MathContent math, SceneContext context, DisplayListBuilder builder)
        {
        }

        public string? GetMathML(MathContent math)
        {
            return mathml(math);
        }
    }
}
