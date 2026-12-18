// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

/// <summary>Tests of the export outputs and their path validation (T27.02.03, FR-PDF-008).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-008")]
public sealed class ExportOutputTests
{
    private static readonly byte[] s_hello = Encoding.UTF8.GetBytes("hello");

    // ------------------------------------------------------------------ path validation

    public static IEnumerable<object[]> RejectedPaths =>
    [
        ["", "empty"],
        ["/a.png", "rooted"],
        ["/", "rooted"],
        ["//server/share/a.png", "rooted"],
        ["a/../b.png", "dots"],
        ["../a.png", "dots"],
        ["a/..", "dots"],
        ["..", "dots"],
        [".", "dots"],
        ["a/./b.png", "dots"],
        ["...", "dots"],
        ["a//b.png", "empty segment"],
        ["a/", "empty segment"],
        ["a/b//", "empty segment"],
        ["a\\b.png", "backslash"],
        ["..\\a.png", "backslash"],
        ["C:/a.png", "colon"],
        ["a:b.png", "colon"],
        ["a.png:stream", "colon"],
        ["a\0b.png", "control"],
        ["a\nb.png", "control"],
        ["a\tb.png", "control"],
        ["a\u001Fb.png", "control"],
        ["a\u007Fb.png", "control"],
        ["a\u0085b.png", "control"],
        ["a\uD800b.png", "surrogate"],
        ["a\uDC00.png", "surrogate"],
        ["a.png.", "trailing dot"],
        ["a /b.png", "trailing space"],
        ["a/b.png ", "trailing space"],
        ["CON", "device"],
        ["con.txt", "device"],
        ["a/NUL.png", "device"],
        ["prn", "device"],
        ["AUX.svg", "device"],
        ["COM1", "device"],
        ["com0.txt", "device"],
        ["LPT9.png", "device"],
        ["lpt\u00B2.png", "device"],
        ["CONIN$", "device"],
        ["CONOUT$.txt", "device"],
        ["a<b.png", "windows character"],
        ["a>b.png", "windows character"],
        ["a\"b.png", "windows character"],
        ["a|b.png", "windows character"],
        ["a?b.png", "windows character"],
        ["a*b.png", "windows character"],
        [new string('a', 257) + ".png", "length"],
        [string.Join("/", Enumerable.Repeat("abcdefghi", 30)) + "/", "length"],
    ];

    public static IEnumerable<object[]> AcceptedPaths =>
    [
        ["a.png"],
        ["images/slide 1.png"],
        ["a/b/c/d.svg"],
        [".hidden"],
        ["a..b.png"],
        ["a.b.c"],
        ["CONSOLE.txt"],
        ["COM10.txt"],
        ["COM.txt"],
        ["LPT.txt"],
        ["NULL"],
        ["Straße/日本語.png"],
        ["emoji-\U0001F600.png"],
        ["a%20b.png"],
        ["a#b&c=d.png"],
        [new string('a', 256) + ".png"],
    ];

    [TestMethod]
    [DynamicData(nameof(RejectedPaths))]
    public void Validate_RejectedPath_ThrowsArgumentExceptionWithoutEchoingIt(string path, string rule)
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => ExportPathValidator.Validate(path));

        Assert.AreEqual("relativePath", exception.ParamName);
        Assert.IsFalse(ExportPathValidator.TryValidate(path, out string? problem));
        Assert.IsFalse(string.IsNullOrEmpty(problem));
        Assert.DoesNotContain("\0", exception.Message);
    }

    [TestMethod]
    [DynamicData(nameof(AcceptedPaths))]
    public void Validate_AcceptedPath_ReturnsAndTryValidateReportsNoProblem(string path)
    {
        ExportPathValidator.Validate(path);

        Assert.IsTrue(ExportPathValidator.TryValidate(path, out string? problem));
        Assert.IsNull(problem);
    }

    [TestMethod]
    public void Validate_LengthLimit_Is260Utf16CodeUnits()
    {
        string exactly = new string('a', 256) + ".png";
        string over = new string('a', 257) + ".png";
        // Four UTF-16 code units for two supplementary characters: 256 + 4 = 260 is accepted, one more is not.
        string surrogates = new string('a', 256) + "\U0001F600\U0001F600";

        Assert.AreEqual(260, exactly.Length);
        Assert.AreEqual(260, ExportPathValidator.MaxPathLength);
        Assert.IsTrue(ExportPathValidator.TryValidate(exactly, out _));
        Assert.IsFalse(ExportPathValidator.TryValidate(over, out _));
        Assert.AreEqual(260, surrogates.Length);
        Assert.IsTrue(ExportPathValidator.TryValidate(surrogates, out _));
        Assert.IsFalse(ExportPathValidator.TryValidate(surrogates + "a", out _));
    }

    [TestMethod]
    public void Validate_NullPath_ThrowsArgumentNullExceptionAndTryValidateReturnsFalse()
    {
        ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => ExportPathValidator.Validate(null!, "name"));

        Assert.AreEqual("name", exception.ParamName);
        Assert.IsFalse(ExportPathValidator.TryValidate(null, out string? problem));
        Assert.IsNotNull(problem);
    }

    [TestMethod]
    public void Validate_ParamName_IsReported()
    {
        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => ExportPathValidator.Validate("/x", "path"));

        Assert.AreEqual("path", exception.ParamName);
    }

    // ------------------------------------------------------------------ every output validates first

    [TestMethod]
    [DynamicData(nameof(RejectedPaths))]
    public void EveryOutput_RejectedPath_ThrowsAndWritesNothing(string path, string rule)
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        var directoryOutput = new DirectoryExportOutput(root);
        var memoryOutput = new MemoryExportOutput();
        using var zipBytes = new MemoryStream();
        using var zipOutput = new ZipExportOutput(zipBytes, leaveOpen: true);

        foreach (IExportOutput output in new IExportOutput[] { directoryOutput, memoryOutput, zipOutput })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => output.CreateFile(path, "text/plain"), output.GetType().Name);
            _ = Assert.ThrowsExactly<ArgumentException>(() => output.Exists(path), output.GetType().Name);
        }

        Assert.IsFalse(Directory.Exists(root), "A rejected path must not create the root.");
        Assert.IsEmpty(memoryOutput.Files);
        Assert.AreEqual(0, zipBytes.Length, "A rejected path must not write to the archive.");
    }

    [TestMethod]
    public void EveryOutput_NullArguments_ThrowArgumentNullException()
    {
        using var directory = new TestTempDirectory();
        using var zipBytes = new MemoryStream();
        using var zipOutput = new ZipExportOutput(zipBytes, leaveOpen: true);

        foreach (IExportOutput output in new IExportOutput[] { new DirectoryExportOutput(directory.Path), new MemoryExportOutput(), zipOutput })
        {
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.CreateFile(null!, "text/plain"), output.GetType().Name);
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.CreateFile("a.txt", null!), output.GetType().Name);
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => output.Exists(null!), output.GetType().Name);
        }
    }

    // ------------------------------------------------------------------ DirectoryExportOutput

    [TestMethod]
    public void Directory_CreateFile_WritesBytesAndCreatesRootAndFolders()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out", "deck");
        var output = new DirectoryExportOutput(root);

        Assert.IsFalse(output.Exists("images/a.png"));
        using (Stream stream = output.CreateFile("images/a.png", "image/png"))
        {
            Assert.IsTrue(stream.CanWrite);
            Assert.IsFalse(stream.CanRead);
            stream.Write(s_hello);
        }

        Assert.IsTrue(output.Exists("images/a.png"));
        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(Path.Combine(root, "images", "a.png")));
    }

    [TestMethod]
    public async Task Directory_CreateFile_StreamSupportsAsyncWrites()
    {
        using var directory = new TestTempDirectory();
        var output = new DirectoryExportOutput(directory.Path);

        await using (Stream stream = output.CreateFile("a.txt", "text/plain"))
        {
            await stream.WriteAsync(s_hello, CancellationToken.None);
        }

        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(directory.GetPath("a.txt")));
    }

    [TestMethod]
    public void Directory_Exists_DoesNotCreateTheRoot()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        var output = new DirectoryExportOutput(root);

        Assert.IsFalse(output.Exists("a.txt"));
        Assert.IsFalse(Directory.Exists(root));
    }

    [TestMethod]
    public void Directory_ExistingFile_IsRefusedAndKeptUnlessOverwrite()
    {
        using var directory = new TestTempDirectory();
        _ = directory.WriteAllText("a.txt", "original content");
        var keep = new DirectoryExportOutput(directory.Path);

        Assert.IsTrue(keep.Exists("a.txt"));
        _ = Assert.ThrowsExactly<IOException>(() => keep.CreateFile("a.txt", "text/plain"));
        Assert.AreEqual("original content", File.ReadAllText(directory.GetPath("a.txt")));

        var replace = new DirectoryExportOutput(directory.Path, overwrite: true);
        using (Stream stream = replace.CreateFile("a.txt", "text/plain"))
        {
            stream.Write(s_hello);
        }

        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(directory.GetPath("a.txt")));
    }

    [TestMethod]
    public void Directory_SecondCreateOfTheSamePath_IsRefusedWithoutOverwrite()
    {
        using var directory = new TestTempDirectory();
        var output = new DirectoryExportOutput(directory.Path);

        using (Stream first = output.CreateFile("a.txt", "text/plain"))
        {
            first.Write(s_hello);
        }

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a.txt", "text/plain"));
        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(directory.GetPath("a.txt")));
    }

    [TestMethod]
    public void Directory_DirectoryAtThePath_IsRefusedEvenWithOverwrite()
    {
        using var directory = new TestTempDirectory();
        _ = Directory.CreateDirectory(directory.GetPath("images"));
        var output = new DirectoryExportOutput(directory.Path, overwrite: true);

        Assert.IsTrue(output.Exists("images"));
        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("images", "text/plain"));
    }

    [TestMethod]
    public void Directory_FileWhereAFolderIsNeeded_Fails()
    {
        using var directory = new TestTempDirectory();
        _ = directory.WriteAllText("a", "file");
        var output = new DirectoryExportOutput(directory.Path);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a/b.txt", "text/plain"));
        Assert.IsFalse(output.Exists("a/b.txt"));
    }

    [TestMethod]
    public void Directory_RootThatIsAFile_Fails()
    {
        using var directory = new TestTempDirectory();
        string file = directory.WriteAllText("root", "file");
        var output = new DirectoryExportOutput(file);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a.txt", "text/plain"));
    }

    [TestMethod]
    public void Directory_Constructor_RejectsMissingRoot()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DirectoryExportOutput(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DirectoryExportOutput(string.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DirectoryExportOutput("  "));
    }

    [TestMethod]
    public void Directory_SiblingWithTheSamePrefix_IsNotInsideTheRoot()
    {
        // A link to "<root>-evil" must not pass for a link to a place inside "<root>": the test is on a separator boundary.
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string sibling = directory.GetPath("out-evil");
        _ = Directory.CreateDirectory(root);
        _ = Directory.CreateDirectory(sibling);
        CreateDirectoryLink(Path.Combine(root, "link"), sibling);
        var output = new DirectoryExportOutput(root);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("link/x.txt", "text/plain"));
        Assert.IsFalse(File.Exists(Path.Combine(sibling, "x.txt")));
    }

    [TestMethod]
    public void Directory_FolderLinkOutOfTheRoot_IsRefused()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string outside = directory.GetPath("outside");
        _ = Directory.CreateDirectory(root);
        _ = Directory.CreateDirectory(outside);
        CreateDirectoryLink(Path.Combine(root, "link"), outside);
        var output = new DirectoryExportOutput(root);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("link/x.txt", "text/plain"));
        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("link/deeper/x.txt", "text/plain"));
        _ = Assert.ThrowsExactly<IOException>(() => output.Exists("link/x.txt"));
        Assert.IsEmpty(Directory.GetFileSystemEntries(outside), "Nothing may be written or created outside the root.");
    }

    [TestMethod]
    public void Directory_FolderLinkWithRelativeTargetOutOfTheRoot_IsRefused()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string outside = directory.GetPath("outside");
        _ = Directory.CreateDirectory(root);
        _ = Directory.CreateDirectory(outside);
        CreateDirectoryLink(Path.Combine(root, "link"), Path.Combine("..", "outside"));
        var output = new DirectoryExportOutput(root);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("link/x.txt", "text/plain"));
        Assert.IsEmpty(Directory.GetFileSystemEntries(outside));
    }

    [TestMethod]
    public void Directory_FileLinkOutOfTheRoot_IsRefusedAndTheTargetUntouched()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        _ = Directory.CreateDirectory(root);
        string outsideFile = directory.WriteAllText("outside.txt", "precious");
        CreateFileLink(Path.Combine(root, "leaf.txt"), outsideFile);

        foreach (bool overwrite in new[] { false, true })
        {
            var output = new DirectoryExportOutput(root, overwrite);

            _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("leaf.txt", "text/plain"));
        }

        Assert.AreEqual("precious", File.ReadAllText(outsideFile));
    }

    [TestMethod]
    public void Directory_DanglingFileLinkOutOfTheRoot_IsRefusedAndCreatesNothing()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        _ = Directory.CreateDirectory(root);
        string missing = directory.GetPath("missing.txt");
        CreateFileLink(Path.Combine(root, "leaf.txt"), missing);
        var output = new DirectoryExportOutput(root, overwrite: true);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("leaf.txt", "text/plain"));
        Assert.IsFalse(File.Exists(missing));
    }

    [TestMethod]
    public void Directory_ChainOfLinksThatEndsOutside_IsRefused()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string outside = directory.GetPath("outside");
        _ = Directory.CreateDirectory(Path.Combine(root, "real"));
        _ = Directory.CreateDirectory(outside);
        CreateDirectoryLink(Path.Combine(root, "second"), outside);
        CreateDirectoryLink(Path.Combine(root, "first"), Path.Combine(root, "second"));
        var output = new DirectoryExportOutput(root);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("first/x.txt", "text/plain"));
        Assert.IsEmpty(Directory.GetFileSystemEntries(outside));
    }

    [TestMethod]
    public void Directory_LinkThatLeavesAndComesBack_ResolvesByTheRealLocation()
    {
        // outside/back is a link to <root>/inside and root/via is a link to outside/back: the path leaves the root and comes back. The real
        // place of "via/x.txt" is decided by walking the links, so the file lands where the file system says it is, inside the root.
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string outside = directory.GetPath("outside");
        _ = Directory.CreateDirectory(Path.Combine(root, "inside"));
        _ = Directory.CreateDirectory(outside);
        CreateDirectoryLink(Path.Combine(outside, "back"), Path.Combine(root, "inside"));
        CreateDirectoryLink(Path.Combine(root, "via"), Path.Combine(outside, "back"));
        var output = new DirectoryExportOutput(root);

        using (Stream stream = output.CreateFile("via/x.txt", "text/plain"))
        {
            stream.Write(s_hello);
        }

        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(Path.Combine(root, "inside", "x.txt")));
        Assert.IsTrue(output.Exists("via/x.txt"));
        Assert.IsFalse(File.Exists(Path.Combine(outside, "x.txt")));
    }

    [TestMethod]
    public void Directory_FolderLinkInsideTheRoot_IsFollowed()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        string real = Path.Combine(root, "real");
        _ = Directory.CreateDirectory(real);
        CreateDirectoryLink(Path.Combine(root, "alias"), real);
        var output = new DirectoryExportOutput(root);

        using (Stream stream = output.CreateFile("alias/f.txt", "text/plain"))
        {
            stream.Write(s_hello);
        }

        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(Path.Combine(real, "f.txt")));
        Assert.IsTrue(output.Exists("real/f.txt"));
    }

    [TestMethod]
    public void Directory_RootThatIsALink_WritesIntoItsTarget()
    {
        using var directory = new TestTempDirectory();
        string real = directory.GetPath("real");
        string link = directory.GetPath("link");
        _ = Directory.CreateDirectory(real);
        CreateDirectoryLink(link, real);
        var output = new DirectoryExportOutput(link);

        using (Stream stream = output.CreateFile("sub/f.txt", "text/plain"))
        {
            stream.Write(s_hello);
        }

        CollectionAssert.AreEqual(s_hello, File.ReadAllBytes(Path.Combine(real, "sub", "f.txt")));
    }

    [TestMethod]
    public void Directory_LinkLoop_IsRefused()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("out");
        _ = Directory.CreateDirectory(root);
        CreateDirectoryLink(Path.Combine(root, "a"), Path.Combine(root, "b"));
        CreateDirectoryLink(Path.Combine(root, "b"), Path.Combine(root, "a"));
        var output = new DirectoryExportOutput(root);

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a/x.txt", "text/plain"));
    }

    // ------------------------------------------------------------------ MemoryExportOutput

    [TestMethod]
    public void Memory_Files_AppearWhenTheStreamIsDisposedInThatOrder()
    {
        var output = new MemoryExportOutput();

        Stream first = output.CreateFile("b/two.txt", "text/plain");
        first.Write(s_hello);
        Assert.IsEmpty(output.Files, "A file is listed only when its stream is disposed.");
        Assert.IsTrue(output.Exists("b/two.txt"), "A file that was created is reported at once.");
        first.Dispose();
        using (Stream second = output.CreateFile("a/one.bin", "application/octet-stream"))
        {
            second.Write([1, 2, 3]);
        }

        Assert.IsFalse(output.Exists("c.txt"));
        Assert.AreEqual("b/two.txt|a/one.bin", string.Join('|', output.Files.Keys));
        CollectionAssert.AreEqual(s_hello, output.Files["b/two.txt"].ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, output.Files["a/one.bin"].ToArray());
    }

    [TestMethod]
    public void Memory_EmptyFile_IsListedWithEmptyContent()
    {
        var output = new MemoryExportOutput();

        output.CreateFile("empty.txt", string.Empty).Dispose();

        Assert.AreEqual(0, output.Files["empty.txt"].Length);
    }

    [TestMethod]
    public void Memory_SamePathTwice_IsRefusedWhetherOrNotTheFirstIsFinished()
    {
        var output = new MemoryExportOutput();
        using Stream first = output.CreateFile("a.txt", "text/plain");

        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a.txt", "text/plain"));
        first.Write(s_hello);
        first.Dispose();
        _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a.txt", "text/plain"));
        CollectionAssert.AreEqual(s_hello, output.Files["a.txt"].ToArray());
    }

    [TestMethod]
    public void Memory_DisposingTwice_ListsTheFileOnce()
    {
        var output = new MemoryExportOutput();
        Stream stream = output.CreateFile("a.txt", "text/plain");
        stream.Write(s_hello);

        stream.Dispose();
        stream.Dispose();

        Assert.HasCount(1, output.Files);
    }

    [TestMethod]
    public void Memory_Files_CannotBeModifiedThroughTheView()
    {
        var output = new MemoryExportOutput();

        Assert.IsTrue(output.Files is not IDictionary<string, ReadOnlyMemory<byte>> writable || writable.IsReadOnly);
        Assert.IsFalse(output.Files is IList<KeyValuePair<string, ReadOnlyMemory<byte>>> list && !list.IsReadOnly);
    }

    // ------------------------------------------------------------------ ZipExportOutput

    [TestMethod]
    public void Zip_Entries_AreInCreationOrderWithFixedTimestamps()
    {
        byte[] text = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("The quick brown fox. ", 200)));
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9];
        using var bytes = new MemoryStream();
        using (var output = new ZipExportOutput(bytes, leaveOpen: true))
        {
            Write(output, "z/last-alphabetically-first.html", "text/html", text);
            Write(output, "a/image.png", "image/png", png);
            Write(output, "m.txt", string.Empty, s_hello);
            Write(output, "empty.txt", "text/plain", []);
        }

        List<ZipItem> items = ReadZip(bytes.ToArray());

        Assert.AreEqual("z/last-alphabetically-first.html|a/image.png|m.txt|empty.txt", string.Join('|', items.Select(static item => item.Name)));
        foreach (ZipItem item in items)
        {
            Assert.AreEqual((ushort)0x0000, item.DosTime, item.Name);
            Assert.AreEqual((ushort)0x0021, item.DosDate, item.Name); // 1980-01-01: year 0, month 1, day 1.
        }

        CollectionAssert.AreEqual(text, items[0].Content);
        CollectionAssert.AreEqual(png, items[1].Content);
        CollectionAssert.AreEqual(s_hello, items[2].Content);
        Assert.AreEqual(0, items[3].Content.Length);
        Assert.AreEqual(8, items[0].Method, "Compressible text is deflated.");
        Assert.AreEqual(0, items[1].Method, "A PNG is stored.");
        Assert.AreEqual(0, items[3].Method, "An empty entry is stored.");
    }

    [TestMethod]
    public void Zip_SameContent_GivesSameBytesWhateverTheTime()
    {
        byte[] first = BuildArchive();
        Thread.Sleep(2100); // The DOS time has two-second resolution; a clock leaking in would show here.
        byte[] second = BuildArchive();

        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual(3, ReadZip(first).Count);

        static byte[] BuildArchive()
        {
            using var bytes = new MemoryStream();
            using (var output = new ZipExportOutput(bytes, leaveOpen: true))
            {
                Write(output, "index.html", "text/html", Encoding.UTF8.GetBytes("<html><body>hello</body></html>"));
                Write(output, "css/site.css", "text/css", Encoding.UTF8.GetBytes("body{margin:0}"));
                Write(output, "images/a.png", "image/png", [0x89, 0x50, 0x4E, 0x47, 1, 2, 3]);
            }

            return bytes.ToArray();
        }
    }

    [TestMethod]
    public void Zip_EmptyOutput_WritesAnEmptyArchive()
    {
        using var bytes = new MemoryStream();

        new ZipExportOutput(bytes, leaveOpen: true).Dispose();

        // The end-of-central-directory record alone: signature PK 05 06 and nothing else.
        byte[] expected = new byte[22];
        expected[0] = 0x50;
        expected[1] = 0x4B;
        expected[2] = 0x05;
        expected[3] = 0x06;
        CollectionAssert.AreEqual(expected, bytes.ToArray());
    }

    [TestMethod]
    public void Zip_Dispose_ClosesTheTargetUnlessLeaveOpen()
    {
        var closed = new MemoryStream();
        new ZipExportOutput(closed).Dispose();
        var open = new MemoryStream();
        new ZipExportOutput(open, leaveOpen: true).Dispose();

        Assert.IsFalse(closed.CanWrite);
        Assert.IsTrue(open.CanWrite);
        open.Dispose();
    }

    [TestMethod]
    public void Zip_Dispose_EndsAnOpenEntryAndFinishesTheArchive()
    {
        using var bytes = new MemoryStream();
        var output = new ZipExportOutput(bytes, leaveOpen: true);
        Stream stream = output.CreateFile("a.txt", "text/plain");
        stream.Write(s_hello);

        output.Dispose();
        output.Dispose();

        List<ZipItem> items = ReadZip(bytes.ToArray());
        Assert.HasCount(1, items);
        CollectionAssert.AreEqual(s_hello, items[0].Content);
    }

    [TestMethod]
    public void Zip_WorksOnANonSeekableTarget()
    {
        using var bytes = new MemoryStream();
        using (var output = new ZipExportOutput(TestStreams.NonSeekable(bytes), leaveOpen: true))
        {
            Write(output, "a.txt", "text/plain", s_hello);
        }

        CollectionAssert.AreEqual(s_hello, ReadZip(bytes.ToArray()).Single().Content);
    }

    [TestMethod]
    public void Zip_PathWrittenTwice_IsRefusedAndTheFirstEntryKept()
    {
        using var bytes = new MemoryStream();
        using (var output = new ZipExportOutput(bytes, leaveOpen: true))
        {
            Write(output, "a.txt", "text/plain", s_hello);

            Assert.IsTrue(output.Exists("a.txt"));
            Assert.IsFalse(output.Exists("b.txt"));
            _ = Assert.ThrowsExactly<IOException>(() => output.CreateFile("a.txt", "text/plain"));
            _ = Assert.ThrowsExactly<ArgumentException>(() => output.CreateFile("A.TXT", "text/plain"));
            Write(output, "b.txt", "text/plain", s_hello);
        }

        Assert.AreEqual("a.txt|b.txt", string.Join('|', ReadZip(bytes.ToArray()).Select(static item => item.Name)));
    }

    [TestMethod]
    public void Zip_SecondFileWhileTheFirstIsOpen_Throws()
    {
        using var bytes = new MemoryStream();
        using var output = new ZipExportOutput(bytes, leaveOpen: true);
        using Stream first = output.CreateFile("a.txt", "text/plain");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => output.CreateFile("b.txt", "text/plain"));
    }

    [TestMethod]
    public void Zip_AfterDispose_CreateFileThrows()
    {
        var output = new ZipExportOutput(new MemoryStream());
        output.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => output.CreateFile("a.txt", "text/plain"));
    }

    [TestMethod]
    public void Zip_Constructor_RejectsNullAndReadOnlyStreams()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new ZipExportOutput(null!));
        using var readOnly = new MemoryStream([], writable: false);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ZipExportOutput(readOnly));
    }

    [TestMethod]
    public void Zip_ArchiveOpensWithTheFrameworkReader()
    {
        // Independent check of the whole format: the framework's own reader must accept what the writer produced.
        using var bytes = new MemoryStream();
        using (var output = new ZipExportOutput(bytes, leaveOpen: true))
        {
            Write(output, "dir/a.txt", "text/plain", s_hello);
        }

        bytes.Position = 0;
        using var archive = new ZipArchive(bytes, ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry("dir/a.txt")!;
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        Assert.AreEqual("hello", reader.ReadToEnd());
    }

    // ------------------------------------------------------------------ helpers

    private static void Write(ZipExportOutput output, string path, string contentType, byte[] content)
    {
        using Stream stream = output.CreateFile(path, contentType);
        stream.Write(content);
    }

    /// <summary>One entry of an archive, read straight from the bytes (PKWARE APPNOTE 4.3.7 and 4.3.12).</summary>
    private sealed record ZipItem(string Name, ushort Method, ushort DosTime, ushort DosDate, byte[] Content);

    private static List<ZipItem> ReadZip(byte[] zip)
    {
        // No archive comment: the end record is the last 22 bytes.
        int end = zip.Length - 22;
        Assert.AreEqual(0x06054B50u, BitConverter.ToUInt32(zip, end), "End of central directory signature.");
        int count = BitConverter.ToUInt16(zip, end + 10);
        int directory = (int)BitConverter.ToUInt32(zip, end + 16);
        var items = new List<ZipItem>();
        int position = directory;
        for (int i = 0; i < count; i++)
        {
            Assert.AreEqual(0x02014B50u, BitConverter.ToUInt32(zip, position), "Central directory header signature.");
            ushort method = BitConverter.ToUInt16(zip, position + 10);
            ushort time = BitConverter.ToUInt16(zip, position + 12);
            ushort date = BitConverter.ToUInt16(zip, position + 14);
            int compressed = (int)BitConverter.ToUInt32(zip, position + 20);
            int uncompressed = (int)BitConverter.ToUInt32(zip, position + 24);
            int nameLength = BitConverter.ToUInt16(zip, position + 28);
            int extraLength = BitConverter.ToUInt16(zip, position + 30);
            int commentLength = BitConverter.ToUInt16(zip, position + 32);
            int local = (int)BitConverter.ToUInt32(zip, position + 42);
            string name = Encoding.UTF8.GetString(zip, position + 46, nameLength);
            position += 46 + nameLength + extraLength + commentLength;

            Assert.AreEqual(0x04034B50u, BitConverter.ToUInt32(zip, local), "Local header signature.");
            Assert.AreEqual(time, BitConverter.ToUInt16(zip, local + 10), "Local time equals central time.");
            Assert.AreEqual(date, BitConverter.ToUInt16(zip, local + 12), "Local date equals central date.");
            int dataStart = local + 30 + BitConverter.ToUInt16(zip, local + 26) + BitConverter.ToUInt16(zip, local + 28);
            byte[] content;
            if (method == 0)
            {
                content = zip.AsSpan(dataStart, compressed).ToArray();
            }
            else
            {
                using var deflate = new DeflateStream(new MemoryStream(zip, dataStart, compressed), CompressionMode.Decompress);
                using var result = new MemoryStream();
                deflate.CopyTo(result);
                content = result.ToArray();
            }

            Assert.AreEqual(uncompressed, content.Length, name);
            items.Add(new ZipItem(name, method, time, date, content));
        }

        Assert.AreEqual(position, end, "The central directory ends where the end record starts.");
        return items;
    }

    private static void CreateDirectoryLink(string link, string target)
    {
        try
        {
            _ = Directory.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Assert.Inconclusive("This machine does not allow the test to create symbolic links (" + exception.GetType().Name + "): " + exception.Message);
        }
    }

    private static void CreateFileLink(string link, string target)
    {
        try
        {
            _ = File.CreateSymbolicLink(link, target);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            Assert.Inconclusive("This machine does not allow the test to create symbolic links (" + exception.GetType().Name + "): " + exception.Message);
        }
    }
}
