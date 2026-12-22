// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Rendering.Tests.Text;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Tests.Agent.Views;

/// <summary>The capacity of placeholders from text layout (T38.07.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-120")]
public sealed class CapacityEstimatorTests
{
    /// <summary>On a slide of the layout, 85 percent of the estimated characters fit and 115 percent do not, for a wide and a narrow font.</summary>
    [TestMethod]
    [DataRow((ushort)500)]
    [DataRow((ushort)400)]
    public void Estimates_AreWithin15PercentOfWhatFits(ushort advance)
    {
        using var presentation = Presentation.Create();
        using FontProvider fonts = CreateFonts(presentation, advance);
        var options = new MeasureOptions { Fonts = fonts };
        TemplateView view = presentation.DescribeTemplate(new LayoutCapacityEstimator(options));
        int measured = 0;
        for (int i = 0; i < view.Layouts.Count; i++)
        {
            foreach (TemplatePlaceholder placeholder in view.Layouts[i].Placeholders.Where(static p => p is { Role: PlaceholderType.Body or PlaceholderType.Object, CapacityLines: > 3 }))
            {
                Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[i]);
                TextBody body = ((AutoShape)slide.Shapes.Shapes.First(shape => shape.Placeholder?.EffectiveIndex == placeholder.Index)).TextBody!;
                body.Properties.Autofit = new Autofit.None();
                Assert.IsTrue(Fits(body, placeholder.CapacityCharacters!.Value * 85 / 100, placeholder.FontSizePoints!.Value, options), $"{view.Layouts[i].Name} {placeholder}");
                Assert.IsFalse(Fits(body, placeholder.CapacityCharacters.Value * 115 / 100, placeholder.FontSizePoints!.Value, options), $"{view.Layouts[i].Name} {placeholder}");
                measured++;
            }
        }

        Assert.IsGreaterThan(5, measured);
    }

    [TestMethod]
    public void WithoutFonts_TheHeuristicIsNearATypicalFont()
    {
        using var presentation = Presentation.Create();
        using FontProvider fonts = CreateFonts(presentation, 500);

        TemplatePlaceholder laidOut = presentation.DescribeTemplate(new LayoutCapacityEstimator(new MeasureOptions { Fonts = fonts })).Layouts[1].Placeholders[1];
        TemplatePlaceholder estimated = presentation.DescribeTemplate().Layouts[1].Placeholders[1];

        Assert.IsTrue(estimated.CapacityCharacters >= laidOut.CapacityCharacters * 0.75 && estimated.CapacityCharacters <= laidOut.CapacityCharacters * 1.25, $"{estimated} and {laidOut}");
    }

    private static bool Fits(TextBody body, int characters, double size, MeasureOptions options)
    {
        string text = string.Concat(Enumerable.Repeat("Some plain words of a usual length follow here. ", (characters / 48) + 1))[..characters];
        body.SetText(text);
        return body.FindMaxFontSize(new FitOptions { Fonts = options.Fonts }).ToPoints() >= size;
    }

    private static FontProvider CreateFonts(Presentation presentation, ushort advance)
    {
        string[] families = [presentation.Masters[0].Theme.Fonts.Major.Latin.Typeface, presentation.Masters[0].Theme.Fonts.Minor.Latin.Typeface];
        var options = new FontOptions();
        return FontProvider.Create(options with
        {
            Sources = options.Sources with { MemoryFonts = [.. families.Distinct().Select(family => (ReadOnlyMemory<byte>)FitTestDeck.CreateFont(family, advance))], IncludeSystemFonts = false },
        });
    }
}
