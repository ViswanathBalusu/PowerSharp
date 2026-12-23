// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.DocumentModel.PowerPointReference;

namespace PowerSharp.Rendering.Tests.DocumentModel;

/// <summary>Layering, header and footer and slide size pictures against PowerPoint (T07.25.01 to 03).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class DocumentModelVisualTests
{
    private const double MinimumSsim = 0.97;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("RR-DOM-001")]
    [Requirement("RR-DOM-002")]
    [Requirement("RR-DOM-003")]
    public void Layering_LooksAsInPowerPoint()
    {
        using Presentation deck = DocumentModelDecks.Layering();
        Compare(deck, "docmodel-layering");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("RR-DOM-005")]
    [Requirement("RR-DOM-006")]
    public void HeadersAndFooters_LookAsInPowerPoint()
    {
        using Presentation deck = DocumentModelDecks.HeaderFooter();
        Compare(deck, "docmodel-headerfooter");
    }

    // The pictures are those of the decks after PowerPoint changed their slide size.
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-DOM-009")]
    [DataRow(SlideSizePreset.Screen4x3, SlideSizePreset.Widescreen, SlideSizeScaling.EnsureFit, "docmodel-4x3-to-16x9")]
    [DataRow(SlideSizePreset.Widescreen, SlideSizePreset.Screen4x3, SlideSizeScaling.EnsureFit, "docmodel-16x9-to-4x3")]
    public void SlideSizeConversion_LooksAsInPowerPoint(SlideSizePreset from, SlideSizePreset to, SlideSizeScaling scaling, string reference)
    {
        using Presentation deck = DocumentModelDecks.Sized(from);
        _ = Render(deck, reference + "-source");
        deck.SetSlideSize(SlideSize.FromPreset(to), scaling);
        Compare(deck, reference);
    }

    private void Compare(Presentation deck, string name)
    {
        RasterImage[] actual = Render(deck, name);
        RasterImage[] expected = Load(name, actual.Length);
        var low = new List<string>();
        for (int i = 0; i < actual.Length; i++)
        {
            double ssim = Ssim(expected[i], actual[i]);
            TestContext.WriteLine(FormattableString.Invariant($"{name} slide {i + 1}: SSIM {ssim:0.0000}"));
            if (ssim < MinimumSsim)
            {
                low.Add(FormattableString.Invariant($"slide {i + 1}: {ssim:0.0000}"));
            }
        }

        Assert.AreEqual(string.Empty, string.Join(", ", low));
    }
}
