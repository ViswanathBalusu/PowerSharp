// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Packaging;

/// <summary>The entry of the child process of <see cref="LargePackageMemoryTests"/>; without a job it does nothing.</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
public sealed class LargePackageMemoryChildTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Child_LoadsAndSavesThePackage()
    {
        if (Environment.GetEnvironmentVariable(LargePackageMemoryTests.JobVariable) is { Length: > 0 } folder)
        {
            LargePackageMemoryTests.RunJob(folder);
        }
    }
}

/// <summary>
/// A deck of 2 GB with media parts of 100 MB each: loading and saving it stays under 256 MB of working set (T06.14.04, NFR-PKG-011), and several threads read its parts at the
/// same time (NFR-PKG-010). The memory is that of a child process, which does nothing else.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Slow)]
public sealed class LargePackageMemoryTests
{
    internal const string JobVariable = "POWERSHARP_LARGE_PACKAGE_JOB";

    private const int Media = 20;
    private const int MediaBytes = 100_000_000;
    private const int BlockBytes = 1_000_000;
    private const long Budget = 256L * 1024 * 1024;

    private static DirectoryInfo? s_folder;

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static void Create(TestContext context)
    {
        s_folder = Directory.CreateTempSubdirectory("powersharp-large-");
        CreatePackage(Path.Combine(s_folder.FullName, "in.pptx"));
    }

    [ClassCleanup]
    public static void Delete()
    {
        s_folder?.Delete(recursive: true);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-PKG-011")]
    [Requirement("TR-PKG-018")]
    public void LoadAndSave_StayWithinTheWorkingSet()
    {
        Assert.IsGreaterThan(2_000_000_000L, new FileInfo(Path.Combine(s_folder!.FullName, "in.pptx")).Length);
        (long peak, string output) = RunInChild(s_folder.FullName);
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"peak working set {peak / 1048576.0:F0} MB"));
        string saved = Path.Combine(s_folder.FullName, "out.pptx");
        Assert.IsTrue(File.Exists(saved), output);
        Assert.IsGreaterThan(0L, peak, "The working set was not read.");
        Assert.IsLessThan(Budget, peak);

        // Nothing was left out to stay small: the saved deck has every media file, and the change. The archive is closed before the file is deleted, which Windows asks for.
        using (ZipArchive archive = ZipFile.OpenRead(saved))
        {
            ZipArchiveEntry[] media = [.. archive.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal))];
            Assert.HasCount(Media, media);
            Assert.IsTrue(media.All(static entry => entry.Length == MediaBytes));
            using Stream first = media[0].Open();
            CheckContent(first, IndexOf(media[0].FullName));
        }

        File.Delete(saved);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("NFR-PKG-010")]
    public void EightThreads_ReadDistinctParts()
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using FileStream file = File.OpenRead(Path.Combine(s_folder!.FullName, "in.pptx"));
        using var package = OpcPackage.Open(file, new PackageReadOptions(), scope);
        OpcPart[] parts = [.. package.Parts.Where(static part => part.Name.Value.StartsWith("/ppt/media/", StringComparison.Ordinal))];
        Assert.HasCount(Media, parts);
        var errors = new List<Exception>();
        using var together = new Barrier(8);
        Thread[] threads =
        [
            .. Enumerable.Range(0, together.ParticipantCount).Select(index => new Thread(() =>
            {
                try
                {
                    _ = together.SignalAndWait(TimeSpan.FromMinutes(1));
                    for (int i = index; i < parts.Length; i += together.ParticipantCount)
                    {
                        using Stream content = parts[i].OpenRead();
                        CheckContent(content, IndexOf(parts[i].Name.Value));
                    }
                }
                catch (Exception exception)
                {
                    lock (errors)
                    {
                        errors.Add(exception);
                    }
                }
            })),
        ];
        Array.ForEach(threads, static thread => thread.Start());
        Array.ForEach(threads, static thread => thread.Join());
        Assert.IsEmpty(errors, errors.FirstOrDefault()?.ToString() ?? string.Empty);
    }

    /// <summary>Does the job of the child: loads the deck, changes it and saves it.</summary>
    internal static void RunJob(string folder)
    {
        using var presentation = Presentation.Load(Path.Combine(folder, "in.pptx"), new LoadOptions { Limits = ResourceLimits.TrustedDesktop });
        presentation.Slides[0].Name = "Changed";
        presentation.Save(Path.Combine(folder, "out.pptx"), new SaveOptions { Limits = ResourceLimits.TrustedDesktop });
    }

    // A small deck whose first slide is related to the media files. They are stored, as programs store films, and each block of them says which file it is of.
    private static void CreatePackage(string path)
    {
        using var small = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            presentation.Save(small, DocumentFormat.Pptx);
        }

        using var source = new ZipArchive(small, ZipArchiveMode.Read);
        using var target = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            string text = reader.ReadToEnd();
            if (entry.FullName == "[Content_Types].xml")
            {
                text = Insert(text, "</Types>", "<Default Extension=\"mp4\" ContentType=\"video/mp4\"/>");
            }
            else if (entry.FullName == "ppt/slides/_rels/slide1.xml.rels")
            {
                text = Insert(text, "</Relationships>", string.Concat(Enumerable.Range(1, Media).Select(static i => string.Create(
                    CultureInfo.InvariantCulture, $"<Relationship Id=\"rIdMedia{i}\" Type=\"http://schemas.microsoft.com/office/2007/relationships/media\" Target=\"../media/media{i}.mp4\"/>"))));
            }

            using var writer = new StreamWriter(target.CreateEntry(entry.FullName).Open());
            writer.Write(text);
        }

        byte[] block = new byte[BlockBytes];
        for (int i = 1; i <= Media; i++)
        {
            using Stream media = target.CreateEntry(string.Create(CultureInfo.InvariantCulture, $"ppt/media/media{i}.mp4"), CompressionLevel.NoCompression).Open();
            for (int at = 0; at < MediaBytes; at += BlockBytes)
            {
                FillBlock(block, i, at);
                media.Write(block);
            }
        }
    }

    private static string Insert(string text, string end, string added)
    {
        int at = text.LastIndexOf(end, StringComparison.Ordinal);
        Assert.IsGreaterThan(0, at);
        return text.Insert(at, added);
    }

    private static void FillBlock(Span<byte> block, int index, int at)
    {
        block.Fill((byte)(index + (at / BlockBytes)));
        BinaryPrimitives.WriteInt32LittleEndian(block, index);
        BinaryPrimitives.WriteInt32LittleEndian(block[4..], at);
    }

    private static int IndexOf(string name)
    {
        return int.Parse(Path.GetFileNameWithoutExtension(name)["media".Length..], CultureInfo.InvariantCulture);
    }

    private static void CheckContent(Stream content, int index)
    {
        byte[] expected = new byte[BlockBytes];
        byte[] block = new byte[BlockBytes];
        for (int at = 0; at < MediaBytes; at += BlockBytes)
        {
            content.ReadExactly(block);
            FillBlock(expected, index, at);
            Assert.IsTrue(expected.AsSpan().SequenceEqual(block), "The content differs.");
        }

        Assert.AreEqual(-1, content.ReadByte());
    }

    // Runs LargePackageMemoryChildTests of this assembly and returns the most working set that was seen while it ran.
    private static (long Peak, string Output) RunInChild(string folder)
    {
        string assembly = typeof(LargePackageMemoryTests).Assembly.Location;
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = folder,
        };
        foreach (string argument in new[]
        {
            assembly, "--filter", "FullyQualifiedName~LargePackageMemoryChildTests", "--results-directory", Path.Combine(folder, "results"), "--progress", "off",
        })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[JobVariable] = folder;
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        var clock = Stopwatch.StartNew();
        long peak = 0;
        while (!child.WaitForExit(20))
        {
            try
            {
                child.Refresh();
                peak = Math.Max(peak, Math.Max(child.WorkingSet64, child.PeakWorkingSet64));
            }
            catch (InvalidOperationException)
            {
                // It ended meanwhile.
                break;
            }

            if (clock.Elapsed > TimeSpan.FromMinutes(5))
            {
                child.Kill(entireProcessTree: true);
                Assert.Fail("The child process did not end.");
            }
        }

        child.WaitForExit();
        string text = output.GetAwaiter().GetResult() + error.GetAwaiter().GetResult();
        Assert.AreEqual(0, child.ExitCode, text);
        return (peak, text);
    }
}
