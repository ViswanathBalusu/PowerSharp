// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MergeOutputTests
{
    [TestMethod]
    [Requirement("FR-LOW-045")]
    [Requirement("FR-LOW-046")]
    [DataRow("report.pptx", "PK")]
    [DataRow("report.pdf", "%PDF")]
    public void TheSameSources_GiveTheSameBytesInEveryFormat(string name, string start)
    {
        using var folder = new TestTempDirectory();
        string[] inputs = Inputs(folder.Path);
        string output = Path.Combine(folder.Path, name);

        MergeResult result = PresentationMerger.Merge(inputs, output);
        byte[] first = File.ReadAllBytes(output);
        _ = PresentationMerger.Merge(inputs, output, new MergeOptions { Output = new ConvertOptions { Overwrite = true } });

        Assert.AreEqual(start, System.Text.Encoding.ASCII.GetString(first, 0, start.Length));
        CollectionAssert.AreEqual(first, File.ReadAllBytes(output));
        Assert.AreEqual(output, result.Output.Outputs.Single());
        Assert.AreEqual(4, result.Output.PageCount);

        using var stream = new MemoryStream();
        _ = PresentationMerger.Merge([.. inputs.Select(static path => new MergeSource(path))], stream, new MergeOptions { OutputFormat = ExportFormats.FromExtension(Path.GetExtension(name)) });
        CollectionAssert.AreEqual(first, stream.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-045")]
    public void Images_OfAMerge_ComeOnePerSlide()
    {
        using var folder = new TestTempDirectory();

        MergeResult result = PresentationMerger.Merge(Inputs(folder.Path), Path.Combine(folder.Path, "all.png"));

        Assert.AreSequenceEqual(["all_001.png", "all_002.png", "all_003.png", "all_004.png"], result.Output.Outputs.Select(Path.GetFileName));
    }

    [TestMethod]
    [Requirement("FR-LOW-047")]
    public void TheResult_CountsWhatEachSourceGave()
    {
        using Presentation a = MergeDecks.Deck("A", 2).WithOwnMaster("red");
        using Presentation b = MergeDecks.Deck("B", 3).WithOwnMaster("blue");
        using var output = new MemoryStream();
        var sink = new CollectingDiagnosticsSink();

        MergeResult result = PresentationMerger.Merge(
            [new MergeSource(Presentation: a, SectionName: "First"), new MergeSource(Presentation: b, Slides: SlideSelection.Parse("2-")), new MergeSource(Presentation: b)],
            output,
            new MergeOptions { Output = new ConvertOptions { Diagnostics = sink } });

        Assert.AreEqual(new MergeSourceResult("First", 2, 1, 0, 1, 0, false), result.Sources[0]);
        Assert.AreEqual(new MergeSourceResult("Source 2", 2, 0, 1, 0, 1, false), result.Sources[1]);
        Assert.AreEqual(new MergeSourceResult("Source 3", 3, 1, 0, 1, 0, false), result.Sources[2]);
        Assert.AreEqual(7, result.Output.PageCount);
        Assert.IsTrue(result.Warnings.All(sink.Diagnostics.Contains));
    }

    [TestMethod]
    [Requirement("FR-LOW-045")]
    public void AnOutputThatExists_EndsTheMergeBeforeTheSourcesAreRead()
    {
        using var folder = new TestTempDirectory();
        string output = Path.Combine(folder.Path, "there.pptx");
        File.WriteAllText(output, "mine");

        _ = Assert.ThrowsExactly<IOException>(() => PresentationMerger.Merge([Path.Combine(folder.Path, "missing.pptx")], output));

        Assert.AreEqual("mine", File.ReadAllText(output));
        Assert.HasCount(1, Directory.GetFileSystemEntries(folder.Path));
    }

    private static string[] Inputs(string folder)
    {
        string[] paths = [Path.Combine(folder, "one.pptx"), Path.Combine(folder, "two.pptx")];
        using Presentation one = MergeDecks.Deck("One", 2).WithOwnMaster("red");
        using Presentation two = MergeDecks.Deck("Two", 2).WithOwnMaster("blue");
        one.Save(paths[0]);
        two.Save(paths[1]);
        return paths;
    }
}
