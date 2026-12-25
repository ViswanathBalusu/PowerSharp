// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Sanitization;
using PowerSharp.Security;
using PowerSharp.Security.Risk;
using PowerSharp.SecurityScanning;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Sanitizing;

namespace PowerSharp.Tests.SecurityScanning;

/// <summary>T40.38.06: the scan of a loaded file reads the first bytes of an embedded object and not all of them, and finds what it found before.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-ENH-008")]
[Requirement("FR-SEC-212")]
public sealed class LoadedObjectScanTests
{
    [TestMethod]
    public void ALargeObject_IsNotReadAsAWhole()
    {
        byte[] data = Noise(1_000_000);
        byte[] file = SaveWith(new OleEmbeddingRequest(data, "data.bin"));
        using var source = new CountingSource(file);
        using var deck = Presentation.Load(source);
        long before = source.Total;

        SecurityScanReport report = deck.ScanSecurity();

        // The scan reads other parts of the file too, none of which is large.
        Assert.IsLessThan(200_000L, source.Total - before);
        Assert.IsFalse(Data(deck).IsInStore);
        Assert.IsEmpty(report.Findings.Where(static finding => finding.Check == SecurityCheck.EmbeddedObjects));
        Assert.HasCount(1, report.Gaps.Where(static gap => gap.Check == SecurityCheck.EmbeddedObjects), "The scan says that it did not see everything.");
    }

    [TestMethod]
    [DataRow("run.exe", 300_000)]
    [DataRow("run.vbs", 300_000)]
    [DataRow("run.exe", 100)]
    [DataRow("data.txt", 300_000)]
    [DataRow("data.txt", 100)]
    public void ALoadedObject_HasTheFlagsOfItsBytes(string name, int size)
    {
        using Presentation created = ScanDecks.WithFile(Noise(size), name);
        OleRiskFlags expected = Frame(created).RiskFlags;
        using var loaded = Presentation.Load(new MemoryStream(Save(created)));

        // Behind the first 64 KiB of a large object are its directory and its second names.
        Assert.AreEqual(size > 65_536 ? expected | OleRiskFlags.NotFullyChecked : expected, Frame(loaded).RiskFlags);
        Assert.AreEqual(expected & (OleRiskFlags.Executable | OleRiskFlags.Script), Frame(loaded).FindRiskFlagsOfWholeData() & (OleRiskFlags.Executable | OleRiskFlags.Script));
        Assert.AreEqual(name.StartsWith("run", StringComparison.Ordinal), (expected & (OleRiskFlags.Executable | OleRiskFlags.Script)) != 0);
        Assert.AreSequenceEqual(created.Rules(SecurityCheck.EmbeddedObjects), loaded.Rules(SecurityCheck.EmbeddedObjects));
    }

    [TestMethod]
    public void ACloneOfAnObject_IsFoundOnceAndItsPartNotAgain()
    {
        using Presentation created = ScanDecks.WithFile("MZ"u8.ToArray(), "run.exe");
        using var deck = Presentation.Load(new MemoryStream(Save(created)));
        _ = deck.Slides.AddClone(deck.Slides[0]);

        Assert.HasCount(2, deck.Rules(SecurityCheck.EmbeddedObjects));
    }

    [TestMethod]
    [DataRow("a/vbaProject.bin", false, OleRiskFlags.MacroEnabledDocument)]
    [DataRow("a/other.bin", true, OleRiskFlags.MacroEnabledDocument)]
    [DataRow("a/other.bin", false, OleRiskFlags.None)]
    public void ALargeDocument_ShowsItsMacrosInItsFirstBytes(string name, bool hasMacroType, OleRiskFlags expected)
    {
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            string type = hasMacroType ? "application/vnd.ms-office.vbaProject" : "application/octet-stream";
            Add(archive, "[Content_Types].xml", Encoding.UTF8.GetBytes($"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"bin\" ContentType=\"{type}\"/></Types>"));
            Add(archive, "_rels/.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>"u8.ToArray());
            Add(archive, name, [1]);
            Add(archive, "a/large.bin", Noise(200_000));
        }

        Assert.AreEqual(expected | OleRiskFlags.NotFullyChecked, ClassifyAsPart(file.ToArray()));
    }

    [TestMethod]
    public void ALargeArchive_IsAnArchive()
    {
        using var file = new MemoryStream();
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "a.bin", Noise(200_000));
        }

        Assert.AreEqual(OleRiskFlags.Archive | OleRiskFlags.NotFullyChecked, ClassifyAsPart(file.ToArray()));
    }

    [TestMethod]
    public void Sanitize_RemovesAProgramWhoseNameIsBehindTheFirstBytes()
    {
        // The name of the stream is changed in the header, so that only the trailer behind the data has the extension of a program.
        byte[] file = PackageObjectWriter.Write("run.exe", Noise(300_000));
        byte[] name = "run.exe"u8.ToArray();
        for (int at = file.AsSpan().IndexOf(name); at >= 0; at = file.AsSpan().IndexOf(name))
        {
            file[at + 4] = (byte)'t';
        }

        using var deck = Presentation.Load(new MemoryStream(WithObject(SaveWith(new OleEmbeddingRequest(new byte[10], "a.bin")), file)));

        Assert.AreEqual(OleRiskFlags.NotFullyChecked, Frame(deck).RiskFlags);
        Assert.AreEqual(OleRiskFlags.Executable, Frame(deck).FindRiskFlagsOfWholeData() & OleRiskFlags.Executable);

        _ = deck.Sanitize(SanitizeCategory.OleExecutables);

        Assert.IsEmpty(deck.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>());
    }

    [TestMethod]
    public void HeadStream_GivesTheFirstBytesInAnyOrder_AndNoMore()
    {
        byte[] data = Noise(5000);
        using var inner = new MemoryStream(data);
        using var head = new RiskHeadStream(inner, data.Length, 1000);
        byte[] buffer = new byte[100];

        head.Position = 800;
        head.ReadExactly(buffer);
        Assert.AreSequenceEqual(data[800..900], buffer);
        head.Position = 10;
        head.ReadExactly(buffer);
        Assert.AreSequenceEqual(data[10..110], buffer);
        Assert.AreEqual(900, inner.Position);
        Assert.IsFalse(head.IsExceeded);

        head.Position = 950;
        _ = Assert.ThrowsExactly<RiskReadBudgetException>(() => head.Read(buffer, 0, buffer.Length));
        Assert.IsTrue(head.IsExceeded);
        Assert.AreEqual(900, inner.Position);
    }

    [TestMethod]
    public void HeadStream_OfAPartThatIsShorterThanItSays_Ends()
    {
        using var inner = new MemoryStream(new byte[10]);
        using var head = new RiskHeadStream(inner, 100, 1000);

        _ = Assert.ThrowsExactly<EndOfStreamException>(() => head.ReadExactly(new byte[20]));
    }

    private static OleRiskFlags ClassifyAsPart(byte[] file)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var content = new MemoryStream(file);
        return OleRiskClassifier.ClassifyHead(content, file.Length, scope);
    }

    private static void Add(ZipArchive archive, string name, byte[] data)
    {
        using Stream entry = archive.CreateEntry(name).Open();
        entry.Write(data);
    }

    // Puts other bytes into the only embedded part of a file.
    private static byte[] WithObject(byte[] file, byte[] data)
    {
        using var output = new MemoryStream();
        output.Write(file);
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry old = archive.Entries.Single(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal));
            string name = old.FullName;
            old.Delete();
            Add(archive, name, data);
        }

        return output.ToArray();
    }

    // Bytes without a pattern, the same in every run, that no compression makes smaller.
    private static byte[] Noise(int size)
    {
        byte[] data = new byte[size];
        uint state = 7;
        for (int i = 1; i < data.Length; i++)
        {
            state = (state * 1_664_525) + 1_013_904_223;
            data[i] = (byte)(state >> 24);
        }

        return data;
    }

    private static byte[] SaveWith(OleEmbeddingRequest request)
    {
        using Presentation deck = ScanDecks.Create();
        _ = deck.Slides[0].Shapes.Shapes.AddOleObject(request, ScanDecks.Box);
        return Save(deck);
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static OleObjectFrame Frame(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<OleObjectFrame>().Single();
    }

    private static OleEmbeddedData Data(Presentation deck)
    {
        return ((EmbeddedOle)Frame(deck).Source).Data;
    }

    /// <summary>A file in memory that counts what is read of it.</summary>
    private sealed class CountingSource(byte[] file) : MemoryStream(file, writable: false)
    {
        private long _total;

        public long Total => Interlocked.Read(ref _total);

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            _ = Interlocked.Add(ref _total, read);
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            // A derived memory stream reads into a span through the other overload, which counts.
            return base.Read(buffer);
        }
    }
}
