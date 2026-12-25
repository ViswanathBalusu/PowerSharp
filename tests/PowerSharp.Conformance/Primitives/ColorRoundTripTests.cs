// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Conformance.DocumentModel;
using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

// Not "Primitives": the tests of this project name PowerSharp.Primitives by its last part.
namespace PowerSharp.Conformance.SimpleValues;

/// <summary>
/// The color elements of the slides in <c>Primitives/Fixtures/colors-*.xml</c> are read into the model and written back from it without a semantic difference
/// (T04.12.02, TR-CORE-010): every kind of transform, alias tokens, tokens of no schema, children and attributes that no schema has, and the syntax of the Strict class.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-CORE-010")]
public sealed class ColorRoundTripTests
{
    private static readonly string[] s_unknownTokens = ["notAColor", "AliceBlue", "accent7", "Accent1", "futureColor"];

    // Before the first transform, after it and after the second one.
    private static readonly int[] s_places = [0, 1, 2];

    // Every color gets into a new fill, so that no writer can copy the element that was read.
    private static readonly IRoundTripSubject s_subject = RoundTripSubject.Create(
        "pptx",
        FixtureRoundTrip.Load,
        static (presentation, output) =>
        {
            foreach (AutoShape shape in Shapes(presentation))
            {
                shape.Format.Fill = new SolidFill(ColorOf(shape));
            }

            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Statistics = StatisticsPolicy.Preserve, Pptx = new PptxSaveOptions { ForceRewrite = true } });
        });

    [TestMethod]
    [DataRow("transforms", MinimalPptxVariant.Transitional)]
    [DataRow("tokens", MinimalPptxVariant.Transitional)]
    [DataRow("opaque", MinimalPptxVariant.Transitional)]
    [DataRow("strict", MinimalPptxVariant.Strict)]
    public void ColorsOfTheFixture_WrittenFromTheModel_HaveNoSemanticDifference(string name, MinimalPptxVariant variant)
    {
        byte[] package = Package(name, variant);

        RoundTripFileResult result = new RoundTripHarness(s_subject, PptxNormalizations.Profile).RunFile("colors-" + name, package);

        Assert.AreEqual(RoundTripOutcome.Passed, result.Outcome, result.SkipReason + string.Join('\n', result.Failures.Take(20)));
        using Presentation presentation = FixtureRoundTrip.Load(package);
        Assert.HasCount(Colors(name).Length, Shapes(presentation));
    }

    // The harness would report a change of any color of the fixtures: this one changes the first.
    [TestMethod]
    public void ChangedColor_IsReported()
    {
        IRoundTripSubject changes = RoundTripSubject.Create(
            "pptx",
            FixtureRoundTrip.Load,
            static (presentation, output) =>
            {
                AutoShape first = Shapes(presentation)[0];
                first.Format.Fill = new SolidFill(ColorOf(first).AddTransform(new ColorTransform(ColorTransformKind.Tint, 1)));
                presentation.Save(output, DocumentFormat.Pptx);
            });

        RoundTripFileResult result = new RoundTripHarness(changes, PptxNormalizations.Profile).RunFile("colors-opaque", Package("opaque", MinimalPptxVariant.Transitional));

        Assert.IsTrue(result.Failures.Any(static failure => failure.Path?.Contains("srgbClr", StringComparison.Ordinal) == true), string.Join('\n', result.Failures));
    }

    [TestMethod]
    [DataRow("transforms", MinimalPptxVariant.Transitional)]
    [DataRow("strict", MinimalPptxVariant.Strict)]
    public void Fixture_HasEveryTransformOnTheModel(string name, MinimalPptxVariant variant)
    {
        ColorSpec[] colors = Read(name, variant);

        CollectionAssert.AreEquivalent(Enum.GetValues<ColorTransformKind>(), colors.SelectMany(static color => color.Transforms).Select(static transform => transform.Kind).Distinct().ToArray());
        CollectionAssert.IsSubsetOf(
            new[] { ColorKind.Srgb, ColorKind.ScRgb, ColorKind.Hsl, ColorKind.System, ColorKind.Scheme, ColorKind.Preset },
            colors.Where(static color => color.Transforms.Count > 0).Select(static color => color.Kind).Distinct().ToArray());
    }

    [TestMethod]
    [DataRow("tokens", MinimalPptxVariant.Transitional)]
    [DataRow("strict", MinimalPptxVariant.Strict)]
    public void Fixture_HasEveryAliasAndTokensOfNoSchema(string name, MinimalPptxVariant variant)
    {
        ColorSpec[] colors = Read(name, variant);
        PresetColor[] presets = [.. colors.Where(static color => color.Kind == ColorKind.Preset).Select(static color => color.Preset)];
        SchemeColor[] schemes = [.. colors.Where(static color => color.Kind == ColorKind.Scheme).Select(static color => color.Scheme)];

        PresetColor[] aliases = [.. Enum.GetValues<PresetColor>().Where(static color => color != PresetColor.Unknown && PresetColors.GetCanonical(color) != color)];
        CollectionAssert.IsSubsetOf(aliases, presets);
        CollectionAssert.IsSubsetOf(Enum.GetValues<SchemeColor>(), schemes);
        CollectionAssert.IsSubsetOf(s_unknownTokens, colors.Select(static color => color.UnknownToken).ToArray());
    }

    [TestMethod]
    [DataRow("opaque", MinimalPptxVariant.Transitional)]
    [DataRow("strict", MinimalPptxVariant.Strict)]
    public void Fixture_HasOpaqueContentOnColorsAndTransforms(string name, MinimalPptxVariant variant)
    {
        ColorSpec[] colors = Read(name, variant);
        OpaqueAttribute[] attributes = [.. colors.SelectMany(static color => color.OpaqueAttributes)];

        CollectionAssert.IsSubsetOf(s_places, colors.SelectMany(static color => color.OpaqueChildren).Select(static child => child.Index).ToArray());
        Assert.IsTrue(attributes.Any(static attribute => attribute.TransformIndex == OpaqueAttribute.OnColorElement));
        Assert.IsTrue(attributes.Any(static attribute => attribute.TransformIndex > 0));
    }

    private static AutoShape[] Shapes(Presentation presentation)
    {
        return [.. presentation.Slides[0].Shapes.Shapes.Cast<AutoShape>()];
    }

    private static ColorSpec ColorOf(AutoShape shape)
    {
        return ((SolidFill)shape.Format.Fill!).Color;
    }

    private static ColorSpec[] Read(string name, MinimalPptxVariant variant)
    {
        using Presentation presentation = FixtureRoundTrip.Load(Package(name, variant));
        return [.. Shapes(presentation).Select(ColorOf)];
    }

    private static byte[] Package(string name, MinimalPptxVariant variant)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder(variant);
        string slide = MinimalPptx.GetPartXml(variant, MinimalPptx.SlidePartName);
        _ = FixtureRoundTrip.Replace(builder, MinimalPptx.SlidePartName, slide, Fixture(name));
        if (variant == MinimalPptxVariant.Strict)
        {
            // The writer states the class in the root of the presentation; the builder leaves the attribute out.
            _ = FixtureRoundTrip.Replace(builder, "/ppt/presentation.xml", "<p:presentation ", "<p:presentation conformance=\"strict\" ");
        }

        return builder.Build();
    }

    private static XElement[] Colors(string name)
    {
        return [.. XDocument.Parse(Fixture(name)).Descendants().Where(static element => element.Name.LocalName == "solidFill")];
    }

    private static string Fixture(string name)
    {
        using var reader = new StreamReader(typeof(ColorRoundTripTests).Assembly.GetManifestResourceStream("Colors/colors-" + name + ".xml")!);
        return reader.ReadToEnd();
    }
}
