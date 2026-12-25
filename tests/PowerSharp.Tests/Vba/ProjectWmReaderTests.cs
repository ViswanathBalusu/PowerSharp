// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Tests of <see cref="ProjectWmReader"/> (T33.01.06, FR-VBA-063, FR-VBA-181, FR-VBA-184). The streams are laid out byte by byte
/// from [MS-OVBA] 2.3.3: a null-terminated name in the project code page, the same name in UTF-16 with a null character, and a pair
/// of empty names at the end.
/// </summary>
[TestClass]
public sealed class ProjectWmReaderTests
{
    // Module1 and Class1, then the terminating empty pair.
    private static readonly byte[] s_twoModules =
    [
        0x4D, 0x6F, 0x64, 0x75, 0x6C, 0x65, 0x31, 0x00, 0x4D, 0x00, 0x6F, 0x00, 0x64, 0x00, 0x75, 0x00, 0x6C, 0x00, 0x65, 0x00, 0x31, 0x00, 0x00, 0x00,
        0x43, 0x6C, 0x61, 0x73, 0x73, 0x31, 0x00, 0x43, 0x00, 0x6C, 0x00, 0x61, 0x00, 0x73, 0x00, 0x73, 0x00, 0x31, 0x00, 0x00, 0x00,
        0x00, 0x00, 0x00,
    ];

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_ReadsTheNamePairsUpToTheTerminatingPairOfEmptyNames()
    {
        ProjectWmData data = ProjectWmReader.Parse(s_twoModules, Encoding.ASCII);

        Assert.IsTrue(data.IsComplete);
        Assert.HasCount(2, data.Entries);
        Assert.AreEqual(new ProjectWmEntry("Module1", "Module1"), data.Entries[0]);
        Assert.AreEqual(new ProjectWmEntry("Class1", "Class1"), data.Entries[1]);
        Assert.IsTrue(data.Entries[0].IsConsistent);
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_AcceptsATerminatorOfTwoZeroBytesAsWellAsThree()
    {
        // The last Unicode name's own null character, then either one zero byte (an empty MBCS name) or two (a null character).
        byte[] oneName = [0x41, 0x00, 0x41, 0x00, 0x00, 0x00];

        ProjectWmData twoBytes = ProjectWmReader.Parse([.. oneName, 0x00, 0x00], Encoding.ASCII);
        ProjectWmData oneByte = ProjectWmReader.Parse([.. oneName, 0x00], Encoding.ASCII);
        ProjectWmData none = ProjectWmReader.Parse(oneName, Encoding.ASCII);

        foreach (ProjectWmData data in new[] { twoBytes, oneByte })
        {
            Assert.IsTrue(data.IsComplete);
            Assert.AreEqual(new ProjectWmEntry("A", "A"), data.Entries.Single());
        }

        Assert.IsFalse(none.IsComplete, "No terminator.");
        Assert.AreEqual(new ProjectWmEntry("A", "A"), none.Entries.Single());
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_OfAnEmptyStreamOrJustTheTerminatorHasNoEntries()
    {
        ProjectWmData empty = ProjectWmReader.Parse([], Encoding.ASCII);
        ProjectWmData terminator = ProjectWmReader.Parse([0x00, 0x00, 0x00], Encoding.ASCII);

        Assert.IsEmpty(empty.Entries);
        Assert.IsFalse(empty.IsComplete);
        Assert.IsEmpty(terminator.Entries);
        Assert.IsTrue(terminator.IsComplete);
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_DecodesTheMbcsNameWithTheCodePageAndTheOtherNameAsUtf16()
    {
        // Windows-1251: 0xC6 is the Cyrillic capital zhe (U+0416), written in UTF-16 as 0x16 0x04.
        byte[] stream = [0xC6, 0x31, 0x00, 0x16, 0x04, 0x31, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

        ProjectWmData cyrillic = ProjectWmReader.Parse(stream, CodePagesEncodingProvider.Instance.GetEncoding(1251)!);
        ProjectWmData western = ProjectWmReader.Parse(stream, CodePagesEncodingProvider.Instance.GetEncoding(1252)!);

        Assert.AreEqual(new ProjectWmEntry("Ж1", "Ж1"), cyrillic.Entries.Single());
        Assert.IsTrue(cyrillic.Entries[0].IsConsistent);

        // The same bytes under a code page that lacks the character: the Unicode name still tells the module name.
        Assert.AreEqual("Æ1", western.Entries.Single().MbcsName);
        Assert.AreEqual("Ж1", western.Entries.Single().UnicodeName);
        Assert.IsFalse(western.Entries[0].IsConsistent);
        Assert.IsTrue(western.Confirms("Ж1"));
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Confirms_MatchesEitherSpellingIgnoringCaseAndFindUnconfirmedReportsTheRest()
    {
        ProjectWmData data = ProjectWmReader.Parse(s_twoModules, Encoding.ASCII);

        Assert.IsTrue(data.Confirms("Module1"));
        Assert.IsTrue(data.Confirms("MODULE1"));
        Assert.IsTrue(data.Confirms("class1"));
        Assert.IsFalse(data.Confirms("Module2"));
        Assert.IsFalse(data.Confirms(string.Empty));
        Assert.IsTrue(data.TryFind("class1", out ProjectWmEntry entry));
        Assert.AreEqual("Class1", entry.MbcsName);
        Assert.AreEqual("Other|Module9", string.Join('|', data.FindUnconfirmed(["Module1", "Other", "Class1", "Module9"])));
        Assert.IsEmpty(data.FindUnconfirmed([]));
        Assert.ThrowsExactly<ArgumentNullException>(() => data.Confirms(null!));
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_OfACutStreamKeepsTheCompleteEntriesAndDropsTheRest()
    {
        // Cut inside the second entry, inside its Unicode name, and with an odd trailing byte of a UTF-16 name.
        byte[] cutInsideMbcs = s_twoModules[..(24 + 4)];
        byte[] cutInsideUnicode = s_twoModules[..(24 + 7 + 1 + 3)];
        byte[] oddByte = s_twoModules[..(24 + 7 + 1 + 3 + 1)];

        foreach (byte[] stream in new[] { cutInsideMbcs, cutInsideUnicode, oddByte })
        {
            ProjectWmData data = ProjectWmReader.Parse(stream, Encoding.ASCII);

            Assert.IsFalse(data.IsComplete);
            Assert.AreEqual(new ProjectWmEntry("Module1", "Module1"), data.Entries.Single());
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Parse_OfAnEntryWithAnEmptyUnicodeNameOrBytesAfterTheTerminatorReadsToTheTerminator()
    {
        byte[] stream = [0x41, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x42, 0x00, 0x42, 0x00, 0x00, 0x00];

        ProjectWmData data = ProjectWmReader.Parse(stream, Encoding.ASCII);

        Assert.IsTrue(data.IsComplete);
        Assert.AreEqual(new ProjectWmEntry("A", string.Empty), data.Entries.Single());
        Assert.IsFalse(data.Entries[0].IsConsistent);
    }

    [TestMethod]
    [Requirement("FR-VBA-063")]
    public void Read_ReadsTheStreamOfAnOpenedProjectAndGivesNothingWhenThereIsNone()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var file = CompoundFile.Create();
        CfbStreamEntry entry = file.Root.AddStream("PROJECTwm");
        entry.SetContent(s_twoModules);

        ProjectWmData data = ProjectWmReader.Read(entry, Encoding.ASCII, scope)!;

        Assert.HasCount(2, data.Entries);
        Assert.IsNull(ProjectWmReader.Read(null, Encoding.ASCII, scope));
        sink.AssertNone();
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Read_RefusesAStreamLongerThanTheLimitBeforeItAllocatesIt()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var file = CompoundFile.Create();
        CfbStreamEntry entry = file.Root.AddStream("PROJECTwm");
        entry.SetContent(s_twoModules);
        long length = s_twoModules.Length;

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => ProjectWmReader.Read(entry, Encoding.ASCII, scope, length - 1));

        Assert.AreEqual(VbaLimits.ProjectWmStreamBytesName, exception.LimitId.Name);
        Assert.AreEqual(length - 1, exception.ConfiguredValue);
        Assert.AreEqual(length, exception.ObservedValue);
        sink.Only("PS0511");
        Assert.IsNotNull(ProjectWmReader.Read(entry, Encoding.ASCII, scope, length));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProjectWmReader.Read(entry, Encoding.ASCII, scope, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ProjectWmReader.Read(entry, Encoding.ASCII, scope, VbaLimits.MaxProjectTextStreamBytes + 1));
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void Parse_OfDamagedBytesNeverThrowsAndNeverReadsPastTheBuffer()
    {
        for (int length = 0; length <= s_twoModules.Length; length++)
        {
            Assert.IsNotNull(ProjectWmReader.Parse(s_twoModules.AsSpan(0, length), Encoding.ASCII).Entries);
        }

        Encoding shiftJis = CodePagesEncodingProvider.Instance.GetEncoding(932)!;
        for (int position = 0; position < s_twoModules.Length; position++)
        {
            byte[] damaged = (byte[])s_twoModules.Clone();
            damaged[position] ^= 0xFF;
            Assert.IsNotNull(ProjectWmReader.Parse(damaged, shiftJis).Entries);
            damaged[position] = 0;
            Assert.IsNotNull(ProjectWmReader.Parse(damaged, Encoding.ASCII).Entries);
        }

        // Nothing but non-zero bytes: no name ever ends.
        Assert.IsEmpty(ProjectWmReader.Parse(new byte[1000].Select(static _ => (byte)0x41).ToArray(), Encoding.ASCII).Entries);
    }
}
