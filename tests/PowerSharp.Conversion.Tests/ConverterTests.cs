// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ConverterTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Requirement("FR-LOW-020")]
    [Requirement("FR-LOW-021")]
    [Requirement("FR-LOW-030")]
    public void EveryOverload_WritesTheSameBytes()
    {
        string folder = NewFolder();
        string input = Input(folder, slides: 2);
        foreach (string extension in new[] { ".pdf", ".xps", ".txt", ".tiff", ".html", ".pptx" })
        {
            string output = Path.Combine(folder, "out" + extension);
            ExportFormat format = ExportFormats.FromExtension(extension);

            ConversionResult result = Converter.Convert(input, output);

            Assert.AreEqual(Path.GetFullPath(output), result.Outputs.Single());
            Assert.AreEqual(2, result.PageCount);
            Assert.IsGreaterThan(TimeSpan.Zero, result.Elapsed);
            byte[] expected = File.ReadAllBytes(output);

            using var stream = new MemoryStream();
            using (FileStream source = File.OpenRead(input))
            {
                Assert.AreEqual("stream", Converter.Convert(source, stream, format).Outputs.Single());
            }

            Assert.IsTrue(stream.CanWrite);
            CollectionAssert.AreEqual(expected, stream.ToArray(), extension);

            using var presentation = Presentation.Load(input);
            using var loaded = new MemoryStream();
            _ = Converter.Convert(presentation, loaded, format);
            CollectionAssert.AreEqual(expected, loaded.ToArray(), extension);

            string again = Path.Combine(folder, "again" + extension);
            _ = Converter.Convert(presentation, again);
            CollectionAssert.AreEqual(expected, File.ReadAllBytes(again), extension);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-020")]
    public void TheFormatOfTheOptions_GoesBeforeTheExtension()
    {
        string folder = NewFolder();
        string output = Path.Combine(folder, "deck.dat");

        _ = Converter.Convert(Input(folder, slides: 1), output, new ConvertOptions { Format = ExportFormat.Pdf });

        Assert.AreEqual("%PDF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(output), 0, 4));
        _ = Assert.ThrowsExactly<UnsupportedFormatException>(() => Converter.Convert(Path.Combine(folder, "deck.pptx"), Path.Combine(folder, "b.dat")));
    }

    [TestMethod]
    [Requirement("FR-LOW-031")]
    public void TheFormatOfTheInput_KeepsItsPartsVerbatim()
    {
        string folder = NewFolder();
        string input = Input(folder, slides: 2);
        string output = Path.Combine(folder, "copy.pptx");

        _ = Converter.Convert(input, output);

        using System.IO.Compression.ZipArchive before = System.IO.Compression.ZipFile.OpenRead(input);
        using System.IO.Compression.ZipArchive after = System.IO.Compression.ZipFile.OpenRead(output);
        foreach (System.IO.Compression.ZipArchiveEntry entry in before.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal)))
        {
            Assert.AreEqual(entry.Crc32, after.GetEntry(entry.FullName)!.Crc32, entry.FullName);
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-023")]
    public void ASelection_LeavesTheOtherSlidesOutOfADocument()
    {
        string folder = NewFolder();
        string output = Path.Combine(folder, "part.pptx");

        ConversionResult result = Converter.Convert(Input(folder, slides: 3), output, new ConvertOptions { Slides = SlideSelection.Parse("3,1") });

        Assert.AreEqual(2, result.PageCount);
        using var part = Presentation.Load(output);
        Assert.AreEqual("text of slide 1|text of slide 3", string.Join('|', PresentationText.Extract(part).Slides.Select(static slide => slide.Text)));
    }

    [TestMethod]
    [Requirement("FR-LOW-027")]
    public void AnEncryptedInput_NeedsItsPassword()
    {
        string folder = NewFolder();
        string input = Path.Combine(folder, "secret.pptx");
        using (Presentation presentation = FormatDispatchTests.Deck(slides: 1))
        {
            presentation.Security.SetPassword(PowerSharp.Security.SecretValue.FromChars("open sesame"));
            presentation.Save(input);
        }

        string output = Path.Combine(folder, "secret.txt");
        _ = Assert.Throws<PowerSharpException>(() => Converter.Convert(input, output));
        Assert.IsFalse(File.Exists(output));
        _ = Converter.Convert(input, output, new ConvertOptions { Load = new LoadOptions { Password = PowerSharp.Security.SecretValue.FromChars("open sesame") } });
        Assert.Contains("text of slide 1", File.ReadAllText(output));
    }

    [TestMethod]
    [Requirement("FR-LOW-025")]
    public void AnOutputThatExists_IsKeptUnlessItMayBeReplaced()
    {
        string folder = NewFolder();
        string input = Input(folder, slides: 2);
        string output = Path.Combine(folder, "a.pdf");
        File.WriteAllText(output, "mine");
        File.WriteAllText(Path.Combine(folder, "deck_002.svg"), "mine");

        _ = Assert.ThrowsExactly<IOException>(() => Converter.Convert(input, output));
        _ = Assert.ThrowsExactly<IOException>(() => Converter.Convert(input, Path.Combine(folder, "a.svg")));

        Assert.AreEqual("mine", File.ReadAllText(output));
        Assert.IsFalse(File.Exists(Path.Combine(folder, "deck_001.svg")));
        ConversionResult replaced = Converter.Convert(input, Path.Combine(folder, "a.svg"), new ConvertOptions { Overwrite = true });
        Assert.AreEqual("deck_001.svg deck_002.svg", string.Join(' ', replaced.Outputs.Select(Path.GetFileName)));
        Assert.Contains("<svg", File.ReadAllText(Path.Combine(folder, "deck_002.svg")));
        Assert.AreEqual("a.pdf deck.pptx deck_001.svg deck_002.svg", Names(folder));
    }

    [TestMethod]
    [Requirement("FR-LOW-033")]
    public void ABadNameOfTheLastSlide_LeavesNothing()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 3);
        string folder = Path.Combine(NewFolder(), "new", "folder");
        int asked = 0;

        _ = Assert.ThrowsExactly<ArgumentException>(() => Converter.ConvertPerSlide(
            presentation, ExportFormat.Svg, folder, context => ++asked == 3 ? "../x.svg" : context.Number + ".svg"));
        Assert.IsFalse(Directory.Exists(folder));

        using var set = new AtomicOutputSet(folder, overwrite: false);
        set.CreateFile("a.txt", "text/plain").Dispose();
        set.CreateFile("sub/b.txt", "text/plain").Dispose();
        set.Dispose();
        Assert.IsFalse(Directory.Exists(Path.GetDirectoryName(folder)));
    }

    [TestMethod]
    [Requirement("FR-LOW-033")]
    public void WhenOneFileCannotBeMoved_TheOthersGoBack()
    {
        string folder = NewFolder();
        File.WriteAllText(Path.Combine(folder, "a.txt"), "old");
        using (var set = new AtomicOutputSet(folder, overwrite: true))
        {
            Write(set, "a.txt", "new");
            Write(set, "b.txt", "new");
            Write(set, "c.txt", "new");

            // Something else takes the third name before the files are moved.
            _ = Directory.CreateDirectory(Path.Combine(folder, "c.txt"));
            _ = Assert.Throws<IOException>(set.Commit);
        }

        Assert.AreEqual("old", File.ReadAllText(Path.Combine(folder, "a.txt")));
        Assert.AreEqual("a.txt", Names(folder));
    }

    [TestMethod]
    [Requirement("FR-LOW-021")]
    public void AStream_TakesOneFile()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 2);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Converter.Convert(presentation, new MemoryStream(), ExportFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Converter.Convert(presentation, new MemoryStream(), ExportFormat.Png, new ConvertOptions { Format = ExportFormat.Pdf }));
        ConversionResult one = Converter.Convert(presentation, new MemoryStream(), ExportFormat.Png, new ConvertOptions { Slides = SlideSelection.Numbers(2) });
        Assert.AreEqual(1, one.PageCount);
    }

    [TestMethod]
    [Requirement("FR-LOW-029")]
    public async Task ConvertAsync_ReportsEachPage_AndGivesTheSameBytes()
    {
        string folder = NewFolder();
        string input = Input(folder, slides: 3);
        var pages = new List<ProgressInfo>();
        using var output = new MemoryStream();
        using FileStream source = File.OpenRead(input);

        _ = await Converter.ConvertAsync(source, output, ExportFormat.Pdf, progress: new Collect(pages), ct: TestContext.CancellationToken);

        Assert.IsTrue(pages.Exists(static page => page is { Completed: 1, Total: 3, Unit: ProgressUnit.Pages }));
        Assert.AreEqual(3, pages[^1].Completed);
        using var expected = new MemoryStream();
        using var presentation = Presentation.Load(input);
        _ = Converter.Convert(presentation, expected, ExportFormat.Pdf);
        CollectionAssert.AreEqual(expected.ToArray(), output.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LOW-029")]
    public async Task ConvertAsync_ThatIsCancelledHalfway_LeavesNoOutput()
    {
        string folder = NewFolder();
        string input = Input(folder, slides: 3);
        foreach (string name in new[] { "a.pdf", "a.svg", "a.png" })
        {
            using var stop = new CancellationTokenSource();
            var progress = new Collect([], _ => stop.Cancel());

            _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await Converter.ConvertAsync(input, Path.Combine(folder, name), progress: progress, ct: stop.Token));

            Assert.AreEqual("deck.pptx", Names(folder), name);
        }

        using var cancelled = new CancellationTokenSource();
        using var output = new MemoryStream();
        using FileStream source = File.OpenRead(input);
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await Converter.ConvertAsync(source, output, ExportFormat.Pdf, progress: new Collect([], _ => cancelled.Cancel()), ct: cancelled.Token));
        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-LOW-028")]
    public void DrawingAhead_GivesTheSameImages()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 6);
        string one = NewFolder();
        string four = NewFolder();

        _ = Converter.Convert(presentation, Path.Combine(one, "s.png"));
        ConversionResult parallel = Converter.Convert(presentation, Path.Combine(four, "s.png"), new ConvertOptions { MaxDegreeOfParallelism = 4 });

        Assert.HasCount(6, parallel.Outputs);
        foreach (string path in parallel.Outputs)
        {
            CollectionAssert.AreEqual(File.ReadAllBytes(Path.Combine(one, Path.GetFileName(path))), File.ReadAllBytes(path));
        }
    }

    [TestMethod]
    [Requirement("FR-LOW-026")]
    public void TheOptionsOfTheFormat_AreUsed()
    {
        using Presentation presentation = FormatDispatchTests.Deck(slides: 1);
        using var output = new MemoryStream();

        _ = Converter.Convert(presentation, output, ExportFormat.Pdf, new ConvertOptions { Pdf = new PdfExportOptions { Compliance = PdfCompliance.Pdf20 } });

        Assert.AreEqual("%PDF-2.0", System.Text.Encoding.ASCII.GetString(output.ToArray(), 0, 8));
    }

    private static void Write(AtomicOutputSet set, string name, string text)
    {
        using var writer = new StreamWriter(set.CreateFile(name, "text/plain"));
        writer.Write(text);
    }

    private static string Names(string folder)
    {
        return string.Join(' ', Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    private static string Input(string folder, int slides)
    {
        string path = Path.Combine(folder, "deck.pptx");
        using Presentation presentation = FormatDispatchTests.Deck(slides);
        presentation.Save(path);
        return path;
    }

    private string NewFolder()
    {
        return Directory.CreateDirectory(Path.Combine(TestContext.TestRunDirectory ?? Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
    }

    private sealed class Collect(List<ProgressInfo> into, Action<ProgressInfo>? then = null) : IProgress<ProgressInfo>
    {
        public void Report(ProgressInfo value)
        {
            into.Add(value);
            then?.Invoke(value);
        }
    }
}
