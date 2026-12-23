// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using static PowerSharp.Rendering.Tests.DocumentModel.PowerPointReference;

namespace PowerSharp.Rendering.Tests.Objects;

/// <summary>
/// Posters, previews and zoom frames of decks that PowerPoint saved, against the pictures that PowerPoint exported of them (T15.22.03, TR-MED-009,
/// RR-MED-018). The decks and the pictures are corpus files; without them a test is inconclusive.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class MediaOleZoomVisualTests
{
    private const double MinimumSsim = 0.98;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("RR-MED-018")]
    [DataRow("powerpoint-media-embedded", 1)]
    [DataRow("ole-embedded", 1)]
    [DataRow("summary-zoom", 3)]
    [DataRow("zoom-slide-section", 4)]
    [DataRow("powerpoint-model3d", 1)]
    [DataRow("model3d-views", 1)]
    public void ADeckOfPowerPoint_LooksAsInPowerPoint(string name, int slides)
    {
        CorpusFile? file = Corpus.Query("format:pptx").FirstOrDefault(item => item.Id == "team-authored/" + name);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive("The corpus deck " + name + " is not in the cache.");
        }

        using var deck = Presentation.Load(new MemoryStream(file.ReadAllBytes()));
        RasterImage[] actual = Render(deck, name);
        Assert.HasCount(slides, actual);
        RasterImage[] expected = Load(name, slides, "fixture-media-objects");
        var low = new List<string>();
        for (int i = 0; i < slides; i++)
        {
            double ssim = Ssim(expected[i], actual[i]);
            TestContext.WriteLine(FormattableString.Invariant($"{name} slide {i + 1}: SSIM {ssim:0.0000}"));
            if (ssim < MinimumSsim)
            {
                low.Add(FormattableString.Invariant($"slide {i + 1}: {ssim:0.0000}"));
            }
        }

        Assert.AreEqual(string.Empty, string.Join(", ", low), name);
    }
}
