// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MergeOptionsTests
{
    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void ASource_HasOneOfPathStreamAndPresentation()
    {
        using Presentation deck = MergeDecks.Deck("A", 1);
        using var stream = new MemoryStream();
        using var password = Security.SecretValue.FromChars("x");

        new MergeSource("a.pptx", Password: password).Validate();
        new MergeSource(Stream: stream).Validate();
        new MergeSource(Presentation: deck).Validate();
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeSource().Validate);
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeSource(string.Empty).Validate);
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeSource("a.pptx", stream).Validate);
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeSource(Presentation: deck, Password: password).Validate);
        stream.Dispose();
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeSource(Stream: stream).Validate);
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void TheTextOfASource_DoesNotShowThePassword()
    {
        using var password = Security.SecretValue.FromChars("tulip-42");

        string text = new MergeSource("a.pptx", Password: password).ToString();

        Assert.DoesNotContain("tulip", text);
        Assert.Contains("Password = yes", text);
    }

    [TestMethod]
    [Requirement("FR-LOW-041")]
    public void Options_ThatContradictEachOther_AreRefused()
    {
        new MergeOptions().Validate();
        new MergeOptions { Formatting = MergeFormatting.UseTemplate, TemplatePath = "t.potx" }.Validate();
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeOptions { Formatting = MergeFormatting.UseTemplate }.Validate);
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeOptions { TemplatePath = "t.potx" }.Validate);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(new MergeOptions { Formatting = (MergeFormatting)9 }.Validate);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(new MergeOptions { Scaling = (SlideSizeScaling)9 }.Validate);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(new MergeOptions { OutputFormat = (ExportFormat)999 }.Validate);
        _ = Assert.ThrowsExactly<ArgumentException>(new MergeOptions { OutputFormat = ExportFormat.Pdf, Output = new ConvertOptions { Format = ExportFormat.Xps } }.Validate);
        _ = Assert.Throws<ArgumentException>(new MergeOptions { Output = new ConvertOptions { MaxDegreeOfParallelism = 0 } }.Validate);
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    public void TheNumberOfSources_IsLimited()
    {
        using var output = new MemoryStream();
        MergeSource source = new("a.pptx");

        _ = Assert.ThrowsExactly<ArgumentException>(() => PresentationMerger.Merge(Array.Empty<MergeSource>(), output));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PresentationMerger.Merge(Enumerable.Repeat(source, PresentationMerger.MaxMergeSources + 1).ToArray(), output));
        Assert.AreEqual(1000, PresentationMerger.MaxMergeSources);
    }

    [TestMethod]
    [Requirement("FR-LOW-040")]
    [Requirement("FR-LOW-041")]
    public void Sources_CanBePathsStreamsAndPresentations_WithPasswordsAndSelections()
    {
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "locked.pptx");
        using var password = Security.SecretValue.FromChars("tulip-42");
        using (Presentation locked = MergeDecks.Deck("Locked", 2))
        {
            locked.Security.SetPassword(password);
            locked.Save(path);
        }

        using Presentation stream = MergeDecks.Deck("Stream", 3);
        using Presentation loaded = MergeDecks.Deck("Loaded", 3);
        using var bytes = new MemoryStream(MergeDecks.Save(stream));

        using Presentation merged = PresentationMerger.MergeToPresentation(
        [
            new MergeSource(Presentation: loaded, Slides: SlideSelection.Parse("2-")),
            new MergeSource(path, Password: password),
            new MergeSource(Stream: bytes, Slides: SlideSelection.Numbers(3, 1)),
        ]);

        Assert.AreSequenceEqual(["Loaded 2", "Loaded 3", "Locked 1", "Locked 2", "Stream 1", "Stream 3"], MergeDecks.Texts(merged));
        Assert.IsTrue(bytes.CanRead, "The stream of a source stays open.");
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => PresentationMerger.MergeToPresentation([new MergeSource(Presentation: loaded), new MergeSource(Presentation: stream, Slides: SlideSelection.Numbers(4))]));
    }
}
