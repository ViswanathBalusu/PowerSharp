// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the reachability check (T27.01.05, FR-PDF-045). Files are produced two ways: by the writer, for the realistic case of an
/// object that was written and never attached, and by hand from object bodies in this file, for the corners of the syntax (strings,
/// comments, streams with an indirect length, dangling references and damaged files), so the expected answers do not depend on the writer.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ReachabilityCheckTests
{
    private static readonly byte[] s_identifier = new byte[16];

    // Writes a file with the real writer: the catalog (1), the page tree root (2), a page (3), its content stream (4) and, when asked, an
    // object that nothing refers to (5). The content stream's data contains text that looks like a reference and like "endstream".
    private static byte[] BuildWithWriter(bool orphan, bool compressedContent = false)
    {
        MemoryStream memory = new();
        using CountingOutput output = new(memory);
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);
        PdfFileStructure.WriteHeader(output, 1, 7);
        int page = objects.AllocateObjectNumber();
        int content = objects.AllocateObjectNumber();
        int info = objects.AllocateObjectNumber();
        int unused = orphan ? objects.AllocateObjectNumber() : 0;

        PdfValueWriter values = objects.BeginObject(1);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Catalog"u8);
        values.WriteName("Pages"u8);
        values.WriteReference(2);
        values.EndDictionary();
        objects.EndObject();

        values = objects.BeginObject(2);
        values.BeginDictionary();
        values.WriteName("Kids"u8);
        values.BeginArray();
        values.WriteReference(page);
        values.EndArray();
        values.WriteName("Count"u8);
        values.WriteInteger(1);
        values.EndDictionary();
        objects.EndObject();

        values = objects.BeginObject(page);
        values.BeginDictionary();
        values.WriteName("Parent"u8);
        values.WriteReference(2);
        values.WriteName("Contents"u8);
        values.WriteReference(content);
        values.EndDictionary();
        objects.EndObject();

        _ = streams.Write(content, "(99 0 R) endstream\n8 0 R endobj\n"u8, compressedContent ? PdfStreamFilter.Flate : PdfStreamFilter.None);

        values = objects.BeginObject(info);
        values.BeginDictionary();
        values.WriteName("Producer"u8);
        values.WriteLiteralString("PowerSharp 7 0 R"u8);
        values.EndDictionary();
        objects.EndObject();

        if (orphan)
        {
            values = objects.BeginObject(unused);
            values.BeginDictionary();
            values.WriteName("Orphan"u8);
            values.WriteName("Yes"u8);
            values.EndDictionary();
            objects.EndObject();
        }

        _ = PdfFileStructure.WriteTrailer(objects, s_identifier, infoObjectNumber: info);
        output.Flush();
        return memory.ToArray();
    }

    // Assembles a classic file from raw object bodies (object n is bodies[n - 1]) and a trailer dictionary, with correct offsets.
    private static byte[] Assemble(string[] bodies, string trailerEntries = "/Root 1 0 R")
    {
        StringBuilder text = new("%PDF-1.7\n");
        List<int> offsets = [];
        for (int index = 0; index < bodies.Length; index++)
        {
            offsets.Add(text.Length);
            _ = text.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{bodies[index]}\nendobj\n");
        }

        int table = text.Length;
        _ = text.Append(CultureInfo.InvariantCulture, $"xref\n0 {bodies.Length + 1}\n0000000000 65535 f \n");
        foreach (int offset in offsets)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        _ = text.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size {bodies.Length + 1} {trailerEntries}>>\nstartxref\n{table}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    private static void AssertNumbers(IReadOnlyList<int> actual, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // The writer's files -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-045")]
    [DataRow(false)]
    [DataRow(true)]
    public void Analyze_WriterFileWhereEveryObjectIsAttached_IsClean(bool compressed)
    {
        ReachabilityReport report = ReachabilityCheck.Analyze(BuildWithWriter(orphan: false, compressed));

        Assert.AreEqual(5, report.ObjectCount, "catalog, tree, page, content, info");
        Assert.IsEmpty(report.Unreachable);
        Assert.IsEmpty(report.Missing);
        Assert.IsTrue(report.IsClean);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_WriterFileWithAnInjectedOrphan_ReportsExactlyTheOrphan()
    {
        // The objects are 1 catalog, 2 tree, 3 page, 4 content, 5 info and 6 the orphan.
        ReachabilityReport report = ReachabilityCheck.Analyze(BuildWithWriter(orphan: true));

        Assert.AreEqual(6, report.ObjectCount);
        AssertNumbers(report.Unreachable, 6);
        Assert.IsEmpty(report.Missing);
        Assert.IsFalse(report.IsClean);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void AssertAllReachable_InDebugBuilds_ThrowsForAnOrphanAndInReleaseBuildsDoesNothing()
    {
        byte[] file = BuildWithWriter(orphan: true);

#if DEBUG
        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.AssertAllReachable(file));
        StringAssert.Contains(error.Message, "Unreachable objects: 6;", StringComparison.Ordinal);
#else
        ReachabilityCheck.AssertAllReachable(file);
        Assert.IsFalse(ReachabilityCheck.Analyze(file).IsClean, "The conditional call must not change the file.");
#endif
    }

    // Hand-made files --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_ReferencesThroughArraysNestedDictionariesAndTheTrailer_AreFollowed()
    {
        byte[] file = Assemble(
            [
                "<</Pages 2 0 R>>",
                "<</Kids[3 0 R 4 0 R]/Count 2>>",
                "<</Extra<</Deep[<</Leaf 5 0 R>>]>>>>",
                "<</Next 3 0 R>>",
                "<</Name /Leaf>>",
                "<</Info true>>",
                "<</Lonely 6 0 R>>",
            ],
            "/Root 1 0 R/Info 6 0 R");

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        // 6 is reached from the trailer; 7 refers to 6 but nothing refers to 7.
        AssertNumbers(report.Unreachable, 7);
        Assert.IsEmpty(report.Missing);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_ReferenceCycles_AreReachableFromTheirEntryAndUnreachableTogetherOtherwise()
    {
        byte[] file = Assemble(["<</A 2 0 R>>", "<</B 1 0 R>>", "<</C 4 0 R>>", "<</D 3 0 R>>"]);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        AssertNumbers(report.Unreachable, 3, 4);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_TextThatLooksLikeAReference_InStringsNamesAndCommentsIsNotOne()
    {
        byte[] file = Assemble(
            [
                "<</S(2 0 R (3 0 R) \\) 2 0 R)/H<3020 5220>/N/2#200#20R/M(4 0 R)>>% 5 0 R\r\n",
                "<<>>",
                "<<>>",
                "<<>>",
                "<<>>",
            ]);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        AssertNumbers(report.Unreachable, 2, 3, 4, 5);
        Assert.IsEmpty(report.Missing);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_StreamData_IsSkippedByItsDirectLength_EvenWhenItContainsEndstreamAndReferences()
    {
        // The data is 31 bytes: it holds "endstream", "endobj" and references.
        const string Data = "2 0 R\nendstream\nendobj\n3 0 R  x";
        Assert.AreEqual(31, Data.Length);
        byte[] file = Assemble(["<</Contents 4 0 R>>", "<<>>", "<<>>", "<</Length 31>>\nstream\n" + Data + "\nendstream"]);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        AssertNumbers(report.Unreachable, 2, 3);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_StreamWithAnIndirectLength_IsSkippedUpToEndstreamAndTheLengthObjectIsReached()
    {
        byte[] file = Assemble(["<</Contents 2 0 R>>", "<</Length 3 0 R>>\nstream\n7 0 R\nendstream", "12", "<<>>"]);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        AssertNumbers(report.Unreachable, 4);
        Assert.IsEmpty(report.Missing);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_ReferencesToObjectsThatDoNotExist_AreReportedAsMissing()
    {
        byte[] file = Assemble(["<</A 9 0 R/B 0 0 R/C 9 0 R>>"], "/Root 1 0 R/Info 12 0 R");

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        AssertNumbers(report.Missing, 0, 9, 12);
        Assert.IsEmpty(report.Unreachable);
        Assert.IsFalse(report.IsClean);
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_NumbersThatAreNotReferences_AreIgnored()
    {
        byte[] file = Assemble(["<</Box[0 0 612 792]/N 5 0 /R 7 0 R/X 3 R /Y 1.5 2 R>>", "<<>>", "<<>>"]);

        ReachabilityReport report = ReachabilityCheck.Analyze(file);

        // Only "7 0 R" is a reference (to a missing object); "3 R" and "1.5 2 R" are not.
        AssertNumbers(report.Missing, 7);
        AssertNumbers(report.Unreachable, 2, 3);
    }

    // Damaged input ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_FileWithoutAClassicTable_IsRefused()
    {
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze("%PDF-1.7\n"u8));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze("startxref\n5\n%%EOF\n"u8));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze("startxref\nabc\n%%EOF\n"u8));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze("startxref\n99999999999999\n%%EOF\n"u8));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze(default));
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_ObjectStream_IsRefusedBecauseItsMembersCannotBeSeen()
    {
        byte[] file = Assemble(["<</Pages 2 0 R>>", "<</Type/ObjStm/N 1/First 4/Length 10>>\nstream\n3 0 <<>>  \nendstream"]);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_ObjectWithoutEndobjOrAtTheWrongOffset_IsRefused()
    {
        string text = Encoding.Latin1.GetString(Assemble(["<<>>", "<<>>"]));
        string noEndobj = text.Replace("endobj", "endob_", StringComparison.Ordinal);
        string shifted = text.Replace("2 0 obj", "3 0 obj", StringComparison.Ordinal);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze(Encoding.Latin1.GetBytes(noEndobj)));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => ReachabilityCheck.Analyze(Encoding.Latin1.GetBytes(shifted)));
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_EveryTruncationOfAFile_ThrowsOnlyInvalidOperationException()
    {
        byte[] file = BuildWithWriter(orphan: true);

        for (int length = 0; length < file.Length; length++)
        {
            try
            {
                _ = ReachabilityCheck.Analyze(file.AsSpan(0, length));
            }
            catch (InvalidOperationException)
            {
                // Expected for a damaged file; any other exception type would mean a read past the buffer.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void Analyze_EverySingleByteCorruption_ThrowsOnlyInvalidOperationException()
    {
        byte[] file = BuildWithWriter(orphan: false);
        Random random = new(11);

        for (int round = 0; round < 3000; round++)
        {
            byte[] damaged = (byte[])file.Clone();
            damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
            if (round % 3 == 0)
            {
                damaged[random.Next(damaged.Length)] = (byte)"()<>[]/%0123456789 R\n"[random.Next(21)];
            }

            try
            {
                _ = ReachabilityCheck.Analyze(damaged);
            }
            catch (InvalidOperationException)
            {
                // Expected for a damaged file.
            }
        }
    }

    // The graph walk ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-045")]
    public void FindUnreachable_ChainsCyclesAndRootsOutsideTheGraph_AreHandled()
    {
        Dictionary<int, IReadOnlyList<int>> graph = new()
        {
            [1] = [2],
            [2] = [3, 1],
            [3] = [],
            [4] = [5],
            [5] = [4],
            [6] = [3],
        };

        IReadOnlyList<int> unreachable = ReachabilityCheck.FindUnreachable(graph, [1, 99]);

        AssertNumbers(unreachable, 4, 5, 6);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ReachabilityCheck.FindUnreachable(null!, [1]));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => ReachabilityCheck.FindUnreachable(graph, null!));
    }
}
