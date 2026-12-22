// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Docs;

/// <summary>
/// Compiles and runs the code of <c>docs/user/pptx-io.md</c> (T21.20.01), checks that the article and the copy of its program here are in step, and checks that the
/// relative links of the article lead to files. The blocks of the article are one program; the expected behaviour is what the article says, written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PptxIoGuideTests
{
    [TestMethod]
    public void GuideProgram_RunsAndBehavesAsTheGuideSays()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-guide-");
        try
        {
            RunGuideProgram(directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [TestMethod]
    public void GuideCode_IsTheCodeThatThisTestCompiles()
    {
        string root = RepositoryRoot();
        var compiled = File.ReadAllLines(Path.Combine(root, "tests", "PowerSharp.Tests", "Docs", "PptxIoGuideTests.cs")).Select(static line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        string[] blocks = [.. CodeBlock().Matches(Guide(root)).Select(static match => match.Groups[1].Value)];

        Assert.AreNotEqual(0, blocks.Length);
        foreach (string line in blocks.SelectMany(static block => block.Split('\n')).Select(static line => line.Trim()))
        {
            Assert.IsTrue(line.Length == 0 || compiled.Contains(line), "The guide has a line that the test does not compile: " + line);
        }
    }

    [TestMethod]
    public void GuideLinks_LeadToFiles()
    {
        string root = RepositoryRoot();
        string folder = Path.Combine(root, "docs", "user");
        string[] targets = [.. Link().Matches(Guide(root)).Select(static match => match.Groups[1].Value).Where(static target => !target.Contains("://", StringComparison.Ordinal))];

        Assert.AreNotEqual(0, targets.Length);
        foreach (string target in targets)
        {
            string path = Path.GetFullPath(Path.Combine(folder, target.Split('#')[0]));
            Assert.IsTrue(File.Exists(path) || Directory.Exists(path), target);
        }
    }

    [GeneratedRegex("```csharp\r?\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"\]\(([^)#][^)]*)\)")]
    private static partial Regex Link();

    private static string Guide(string root)
    {
        return File.ReadAllText(Path.Combine(root, "docs", "user", "pptx-io.md"));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "The repository root was not found.");
        return directory.FullName;
    }

    // The program of the article, block by block. Keep it in step with docs/user/pptx-io.md.
    private static void RunGuideProgram(string folder)
    {
        // Loading and saving.
        using var created = Presentation.Create();
        _ = created.Slides.Add(created.Masters[0].Layouts[0]);
        string path = Path.Combine(folder, "deck.pptx");
        created.Save(path);

        using var deck = Presentation.Load(path);
        deck.Save(Path.Combine(folder, "deck.ppsx"));
        using var buffer = new MemoryStream();
        deck.Save(buffer, DocumentFormat.PptxFlatXml);

        Assert.AreEqual(DocumentFormat.Pptx, deck.SourceFormat);
        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => deck.Save(Path.Combine(folder, "deck.abc")));

        // Conformance class.
        var strict = new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } };
        deck.Save(Path.Combine(folder, "strict.pptx"), strict);
        using var loadedStrict = Presentation.Load(Path.Combine(folder, "strict.pptx"));
        OoxmlConformance? conformance = loadedStrict.SourceConformance;

        Assert.AreEqual(OoxmlConformance.Strict, conformance);

        // What the load repaired and what it keeps as it was.
        foreach (LoadRepair repair in deck.LoadReport.Repairs)
        {
            Console.WriteLine($"{repair.Code} {repair.PartName}: {repair.Description}");
        }

        foreach (PreservedPartInfo part in deck.PreservedContent.Parts)
        {
            Console.WriteLine(part.PartName);
        }

        var failOnRepair = new LoadOptions { Repair = RepairPolicy.Strict };

        // Verbatim copy, and how to switch it off.
        var rewrite = new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } };
        deck.Save(Path.Combine(folder, "rewritten.pptx"), rewrite);

        // Thumbnails.
        var noThumbnail = new SaveOptions { Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Remove } };
        var mustRender = new SaveOptions { Pptx = new PptxSaveOptions { Thumbnail = ThumbnailPolicy.Regenerate } };

        deck.Save(Path.Combine(folder, "bare.pptx"), noThumbnail);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Save(Path.Combine(folder, "thumbnail.pptx"), mustRender));

        // Macros.
        var keepMacrosOrFail = new SaveOptions { Pptx = new PptxSaveOptions { Macros = MacroPolicy.Fail } };
        deck.Save(Path.Combine(folder, "checked.pptx"), keepMacrosOrFail);

        // Part names.
        var renumber = new SaveOptions { Pptx = new PptxSaveOptions { PartNaming = PartNamingPolicy.Normalize } };
        deck.Save(Path.Combine(folder, "renumbered.pptx"), renumber);

        // Determinism.
        var stamped = new SaveOptions { Pptx = new PptxSaveOptions { ZipTimestamp = new DateTime(2026, 1, 1) } };
        using var first = new MemoryStream();
        using var second = new MemoryStream();
        deck.Save(first, DocumentFormat.Pptx, stamped);
        deck.Save(second, DocumentFormat.Pptx, stamped);

        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());

        // Inspecting, loading the properties alone, and changing them.
        PresentationInfo info = Presentation.Inspect(path);
        using var properties = Presentation.Load(path, new LoadOptions { Scope = LoadScope.PropertiesOnly });
        using (FileStream input = File.OpenRead(path))
        using (FileStream output = File.Create(Path.Combine(folder, "titled.pptx")))
        {
            Presentation.UpdateProperties(input, output, static values => values.Core.Title = "Quarterly report");
        }

        Assert.AreEqual(1, info.SlideCount);
        Assert.AreEqual(1, properties.Slides.Count);
        Assert.AreEqual("Quarterly report", Presentation.Inspect(Path.Combine(folder, "titled.pptx")).ReadProperties().Core.Title);
        Assert.AreEqual(RepairPolicy.Strict, failOnRepair.Repair);
    }
}
