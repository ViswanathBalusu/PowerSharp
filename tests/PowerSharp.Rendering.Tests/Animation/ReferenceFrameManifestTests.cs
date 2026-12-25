// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>The reference frames say where they come from (T20.28.01, TR-ANI-008).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-008")]
public sealed class ReferenceFrameManifestTests
{
    public static IEnumerable<string> Decks()
    {
        return ReferenceFrames.Sheets().Select(static sheet => sheet.Deck);
    }

    [TestMethod]
    public void TheManifest_NamesProgramScriptAndLicense()
    {
        using JsonDocument document = ReferenceFrames.ReadManifest();
        JsonElement root = document.RootElement;

        Assert.StartsWith("PowerPoint 16.0 build ", root.GetProperty("application").GetString()!);
        Assert.IsTrue(DateOnly.TryParseExact(root.GetProperty("date").GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));
        Assert.AreEqual(("PowerSharp team", "MIT"), (root.GetProperty("author").GetString(), root.GetProperty("license").GetString()));
        foreach (string path in new[] { "script", "tool" })
        {
            Assert.IsTrue(File.Exists(Path.Combine(Corpus.Default.RepositoryRoot, root.GetProperty(path).GetString()!)), path);
        }

        Assert.AreEqual((ReferenceFrames.Width, ReferenceFrames.Height), (root.GetProperty("frameWidth").GetInt32(), root.GetProperty("frameHeight").GetInt32()));
        Assert.AreEqual(ReferenceFrames.Duration.TotalMilliseconds, root.GetProperty("durationMilliseconds").GetDouble());

        // A quarter, a half and three quarters, to within a frame of the video.
        foreach (FrameSheet sheet in ReferenceFrames.Sheets())
        {
            double[] moments = ReferenceFrames.Moments(sheet);
            Assert.HasCount(3, moments);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(0.25 * (i + 1), moments[i], 33 / 1200.0, sheet.Deck);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    public void ADeckAndItsFrames_AreThoseOfTheCorpus(string deck)
    {
        FrameSheet sheet = ReferenceFrames.Sheets().Single(sheet => sheet.Deck == deck);
        CorpusFile[] files = [.. Corpus.Default.Files.Where(file => file.Id == sheet.Deck || file.Id == sheet.Sheet)];
        if (files.Length < 2)
        {
            Assert.Inconclusive(deck + " or its frames are not in the corpus yet.");
        }

        Assert.AreEqual((sheet.DeckSha256, sheet.SheetSha256), (files.Single(file => file.Id == sheet.Deck).Sha256, files.Single(file => file.Id == sheet.Sheet).Sha256));
        using var presentation = Presentation.Load(ReferenceFrames.Read(deck));
        Assert.HasCount(sheet.FirstSlide - 1 + sheet.Rows, presentation.Slides);
        double[] moments = ReferenceFrames.Moments(sheet);
        Assert.HasCount(sheet.Rows * moments.Length, ReferenceFrames.Frames(sheet, moments.Length).Cast<object>());
    }
}
