// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Persist;

/// <summary>
/// Tests of <see cref="CurrentUserAtom"/> (T22.02.01, FR-PPT-002): the layout of [MS-PPT] 2.3.2 for a PowerPoint 2003 style stream, an
/// encrypted one, a stream without the Unicode name and an oversize <c>lenUserName</c>, the typed error of every rejected stream and the
/// diagnostics of the values that are accepted although unexpected. The first stream is written as literal bytes with the offset of every
/// field worked out in its comments; the others are built field by field at those same offsets.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-002")]
public sealed class CurrentUserAtomTests
{
    // RT_CurrentUserAtom for the user "Alice", offsetToCurrentEdit 0x00012B4C:
    //   0..8   rh: recVer 0, recInstance 0, recType 0x0FF6, recLen 0x27 (20 fixed + 5 name + 4 relVersion + 10 Unicode name = 39)
    //   8..12  size 0x14        12..16 headerToken 0xE391C05F      16..20 offsetToCurrentEdit
    //   20..22 lenUserName 5    22..24 docFinalVersion 0x03F4      24 majorVersion 3, 25 minorVersion 0, 26..28 unused
    //   28..33 "Alice"          33..37 relVersion 8                37..47 "Alice" in UTF-16LE
    private static readonly byte[] s_powerPoint2003 =
    [
        0x00, 0x00, 0xF6, 0x0F, 0x27, 0x00, 0x00, 0x00,
        0x14, 0x00, 0x00, 0x00,
        0x5F, 0xC0, 0x91, 0xE3,
        0x4C, 0x2B, 0x01, 0x00,
        0x05, 0x00,
        0xF4, 0x03,
        0x03, 0x00, 0x00, 0x00,
        0x41, 0x6C, 0x69, 0x63, 0x65,
        0x08, 0x00, 0x00, 0x00,
        0x41, 0x00, 0x6C, 0x00, 0x69, 0x00, 0x63, 0x00, 0x65, 0x00,
    ];

    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_fiveUnexpected = ["PS2206", "PS2206", "PS2206", "PS2206", "PS2206"];

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(byte[] memory, long runningIndex)
        {
            Memory = memory;
            RunningIndex = runningIndex;
        }

        public Segment Append(byte[] memory)
        {
            var next = new Segment(memory, RunningIndex + Memory.Length);
            Next = next;
            return next;
        }
    }

    private sealed class Run
    {
        public Run(ReadOnlySequence<byte> stream)
        {
            Sink = new CollectingDiagnosticsSink();
            Succeeded = CurrentUserAtom.TryParse(stream, new DiagnosticsReporter(Sink), out CurrentUserAtom? atom, out CurrentUserParseError error);
            Atom = atom;
            Error = error;
        }

        public Run(byte[] stream)
            : this(new ReadOnlySequence<byte>(stream))
        {
        }

        public CollectingDiagnosticsSink Sink { get; }

        public bool Succeeded { get; }

        public CurrentUserAtom? Atom { get; }

        public CurrentUserParseError Error { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // Builds a stream field by field at the offsets of the layout above. lenUserName is written as given, which may differ from the
    // length of the names, so that damaged streams can be made.
    private static byte[] Build(
        uint size = 0x14,
        uint headerToken = 0xE391C05F,
        uint offsetToCurrentEdit = 0x00012B4C,
        int? lenUserName = null,
        ushort docFinalVersion = 0x03F4,
        byte major = 3,
        byte minor = 0,
        byte[]? ansiName = null,
        uint? relVersion = 8,
        byte[]? unicodeName = null,
        ushort recType = 0x0FF6,
        ushort verAndInstance = 0,
        uint? recLen = null)
    {
        ansiName ??= [];
        byte[] versionBytes = new byte[relVersion is null ? 0 : 4];
        if (relVersion is uint version)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(versionBytes, version);
        }

        byte[] bytes = [.. new byte[28], .. ansiName, .. versionBytes, .. unicodeName ?? []];
        Span<byte> span = bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(span, verAndInstance);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], recType);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], recLen ?? (uint)(bytes.Length - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], size);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], headerToken);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], offsetToCurrentEdit);
        BinaryPrimitives.WriteUInt16LittleEndian(span[20..], (ushort)(lenUserName ?? ansiName.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(span[22..], docFinalVersion);
        span[24] = major;
        span[25] = minor;
        return bytes;
    }

    private static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    private static byte[] Utf16(string text)
    {
        return Encoding.Unicode.GetBytes(text);
    }

    [TestMethod]
    public void TryParse_PowerPoint2003Sample_ReadsEveryField()
    {
        var run = new Run(s_powerPoint2003);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(CurrentUserParseError.None, run.Error);
        CurrentUserAtom atom = run.Atom!;
        Assert.AreEqual(0xE391C05Fu, atom.HeaderToken);
        Assert.IsFalse(atom.IsEncrypted);
        Assert.AreEqual(0x00012B4Cu, atom.OffsetToCurrentEdit);
        Assert.AreEqual("Alice", atom.AnsiUserName);
        Assert.AreEqual("Alice", atom.UnicodeUserName);
        Assert.AreEqual("Alice", atom.UserName);
        Assert.AreEqual((ushort)0x03F4, atom.DocFinalVersion);
        Assert.AreEqual((byte)3, atom.MajorVersion);
        Assert.AreEqual((byte)0, atom.MinorVersion);
        Assert.AreEqual(8u, atom.RelVersion);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void TryParse_BuilderReproducesTheLiteralSample()
    {
        // The builder used by the other tests writes the same bytes as the literal sample, so the two cannot drift apart.
        byte[] built = Build(ansiName: Ascii("Alice"), unicodeName: Utf16("Alice"));

        CollectionAssert.AreEqual(s_powerPoint2003, built);
    }

    [TestMethod]
    public void TryParse_EncryptedSample_ReportsTheEncryptedToken()
    {
        // An encrypted file written by PowerPoint 2003 has an empty user name and relVersion 9 here; only the token matters.
        byte[] stream = Build(headerToken: 0xF3D1C4DF, offsetToCurrentEdit: 0x0000A000, relVersion: 9);

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(0xF3D1C4DFu, run.Atom!.HeaderToken);
        Assert.IsTrue(run.Atom.IsEncrypted);
        Assert.AreEqual(0x0000A000u, run.Atom.OffsetToCurrentEdit);
        Assert.AreEqual(string.Empty, run.Atom.AnsiUserName);
        Assert.IsNull(run.Atom.UnicodeUserName);
        Assert.AreEqual(9u, run.Atom.RelVersion);
        Assert.AreEqual(32, stream.Length);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void TryParse_MissingUnicodeName_IsAcceptedWithTheAnsiName()
    {
        // The literal sample cut after relVersion (37 bytes): recLen then reaches 10 bytes beyond the stream, which is the only diagnostic.
        byte[] cut = s_powerPoint2003[..37];
        byte[] exact = Build(ansiName: Ascii("Alice"));

        var cutRun = new Run(cut);
        var exactRun = new Run(exact);

        Assert.IsTrue(cutRun.Succeeded);
        Assert.AreEqual("Alice", cutRun.Atom!.AnsiUserName);
        Assert.IsNull(cutRun.Atom.UnicodeUserName);
        Assert.AreEqual("Alice", cutRun.Atom.UserName);
        CollectionAssert.AreEqual(s_ps2204, cutRun.Codes);
        Assert.IsTrue(exactRun.Succeeded);
        Assert.IsNull(exactRun.Atom!.UnicodeUserName);
        Assert.AreEqual(0, exactRun.Sink.Count);
    }

    [TestMethod]
    public void TryParse_PartialUnicodeName_IsDroppedWithPS2204()
    {
        // lenUserName 5 needs 10 Unicode bytes; only 6 are present.
        byte[] stream = Build(ansiName: Ascii("Alice"), unicodeName: Utf16("Ali"));

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual("Alice", run.Atom!.AnsiUserName);
        Assert.IsNull(run.Atom.UnicodeUserName);
        CollectionAssert.AreEqual(s_ps2204, run.Codes);
    }

    [TestMethod]
    public void TryParse_UserNameOf255_IsTheLargestAccepted()
    {
        string name = new('x', 255);
        byte[] stream = Build(ansiName: Ascii(name), unicodeName: Utf16(name));

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(name, run.Atom!.AnsiUserName);
        Assert.AreEqual(name, run.Atom.UnicodeUserName);
        Assert.AreEqual(28 + 255 + 4 + 510, stream.Length);
    }

    [TestMethod]
    public void TryParse_OversizeUserNameLength_IsRejected()
    {
        // lenUserName 256 is one above the limit, and 0xFFFF is what a damaged field typically holds; the names that follow are irrelevant.
        byte[] just = Build(lenUserName: 256, ansiName: Ascii(new string('x', 256)), unicodeName: Utf16(new string('x', 256)));
        byte[] huge = Build(lenUserName: 0xFFFF, ansiName: Ascii("Alice"));

        var justRun = new Run(just);
        var hugeRun = new Run(huge);

        Assert.IsFalse(justRun.Succeeded);
        Assert.IsNull(justRun.Atom);
        Assert.AreEqual(CurrentUserParseError.UserNameTooLong, justRun.Error);
        Assert.IsFalse(hugeRun.Succeeded);
        Assert.AreEqual(CurrentUserParseError.UserNameTooLong, hugeRun.Error);
    }

    [TestMethod]
    public void TryParse_StreamEndingInsideTheAnsiName_IsRejected()
    {
        // lenUserName 255 with only 5 name bytes.
        byte[] stream = Build(lenUserName: 255, ansiName: Ascii("Alice"), relVersion: null);

        var run = new Run(stream);

        Assert.IsFalse(run.Succeeded);
        Assert.AreEqual(CurrentUserParseError.TruncatedUserName, run.Error);
    }

    [TestMethod]
    public void TryParse_StreamEndingBeforeRelVersion_IsRejected()
    {
        byte[] noVersion = Build(ansiName: Ascii("Alice"), relVersion: null);
        byte[] halfVersion = Build(ansiName: Ascii("Alice"))[..35];

        var noRun = new Run(noVersion);
        var halfRun = new Run(halfVersion);

        Assert.AreEqual(CurrentUserParseError.TruncatedVersion, noRun.Error);
        Assert.AreEqual(CurrentUserParseError.TruncatedVersion, halfRun.Error);
        Assert.IsFalse(noRun.Succeeded || halfRun.Succeeded);
    }

    [TestMethod]
    public void TryParse_TooShortStream_IsRejectedWithoutReadingFurther()
    {
        var empty = new Run([]);
        var shortRun = new Run(s_powerPoint2003[..27]);
        var exactlyFixed = new Run(s_powerPoint2003[..28]);

        Assert.AreEqual(CurrentUserParseError.TooShort, empty.Error);
        Assert.AreEqual(CurrentUserParseError.TooShort, shortRun.Error);
        // 28 bytes hold the fixed part but no relVersion; lenUserName 5 then announces a name beyond the stream.
        Assert.AreEqual(CurrentUserParseError.TruncatedUserName, exactlyFixed.Error);
        Assert.AreEqual(0, empty.Sink.Count);
    }

    [TestMethod]
    public void TryParse_WrongRecordType_IsRejected()
    {
        // 0x0FF5 is RT_UserEditAtom: a Current User stream that starts with another record is not an atom.
        var run = new Run(Build(recType: 0x0FF5));

        Assert.IsFalse(run.Succeeded);
        Assert.AreEqual(CurrentUserParseError.NotCurrentUserAtom, run.Error);
    }

    [TestMethod]
    public void TryParse_SizeOtherThan0x14_IsRejected()
    {
        var run = new Run(Build(size: 0x18));

        Assert.IsFalse(run.Succeeded);
        Assert.AreEqual(CurrentUserParseError.InvalidSize, run.Error);
    }

    [TestMethod]
    public void TryParse_UnknownHeaderToken_IsRejected()
    {
        // The two tokens are 0xE391C05F and 0xF3D1C4DF; one flipped bit of either is neither, and nor is zero.
        foreach (uint token in new uint[] { 0xE391C05E, 0xF3D1C4DE, 0x00000000, 0xFFFFFFFF })
        {
            var run = new Run(Build(headerToken: token));

            Assert.IsFalse(run.Succeeded, $"token 0x{token:X8}");
            Assert.AreEqual(CurrentUserParseError.UnknownHeaderToken, run.Error, $"token 0x{token:X8}");
        }
    }

    [TestMethod]
    public void TryParse_UnexpectedVersionValues_AreAcceptedAndReportedOncePerField()
    {
        // recVer 1 with recInstance 2 (word 0x0021), docFinalVersion 0x03F5, major 4, minor 1 and relVersion 10 each differ from [MS-PPT].
        byte[] stream = Build(
            docFinalVersion: 0x03F5,
            major: 4,
            minor: 1,
            ansiName: Ascii("Bo"),
            relVersion: 10,
            verAndInstance: 0x0021);

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual((ushort)0x03F5, run.Atom!.DocFinalVersion);
        Assert.AreEqual((byte)4, run.Atom.MajorVersion);
        Assert.AreEqual((byte)1, run.Atom.MinorVersion);
        Assert.AreEqual(10u, run.Atom.RelVersion);
        Assert.AreEqual("Bo", run.Atom.AnsiUserName);
        CollectionAssert.AreEqual(s_fiveUnexpected, run.Codes);
    }

    [TestMethod]
    public void TryParse_RelVersion8And9_AreExpected()
    {
        foreach (uint version in new uint[] { 8, 9 })
        {
            var run = new Run(Build(relVersion: version));

            Assert.IsTrue(run.Succeeded);
            Assert.AreEqual(version, run.Atom!.RelVersion);
            Assert.AreEqual(0, run.Sink.Count);
        }
    }

    [TestMethod]
    public void TryParse_RecLenBeyondTheStream_IsClampedWithPS2204AndStillParsed()
    {
        byte[] stream = Build(ansiName: Ascii("Alice"), unicodeName: Utf16("Alice"), recLen: 0x00FFFFFF);

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual("Alice", run.Atom!.UnicodeUserName);
        CollectionAssert.AreEqual(s_ps2204, run.Codes);
    }

    [TestMethod]
    public void TryParse_RecLenShorterThanTheFields_DoesNotHideTheOffset()
    {
        // A producer that states recLen 0x14 (the fixed part only) still gets its offsetToCurrentEdit and names read.
        byte[] stream = Build(ansiName: Ascii("Alice"), unicodeName: Utf16("Alice"), recLen: 0x14);

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual(0x00012B4Cu, run.Atom!.OffsetToCurrentEdit);
        Assert.AreEqual("Alice", run.Atom.UnicodeUserName);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void TryParse_AnsiNameIsCodePage1252AndUnicodeNameWinsForDisplay()
    {
        // 0xE9 is e-acute and 0x80 the euro sign in code page 1252 (not in ISO 8859-1); the Unicode copy is Japanese text of 2 characters
        // whose ANSI form, as the writer of SR-PPT-009 produces it, is "??".
        byte[] stream = Build(ansiName: [0xE9, 0x80], unicodeName: Utf16("日本"));
        byte[] question = Build(ansiName: Ascii("??"), unicodeName: Utf16("日本"));

        var run = new Run(stream);
        var questionRun = new Run(question);

        Assert.AreEqual("é€", run.Atom!.AnsiUserName);
        Assert.AreEqual("日本", run.Atom.UnicodeUserName);
        Assert.AreEqual("日本", run.Atom.UserName);
        Assert.AreEqual("??", questionRun.Atom!.AnsiUserName);
        Assert.AreEqual("日本", questionRun.Atom.UserName);
    }

    [TestMethod]
    public void TryParse_StreamSplitOverSegments_ParsesLikeContiguous()
    {
        // Split inside the record header, inside the ANSI name and inside the Unicode name.
        var first = new Segment(s_powerPoint2003[..5], 0);
        Segment second = first.Append(s_powerPoint2003[5..30]);
        Segment last = second.Append(s_powerPoint2003[30..41]);
        Segment end = last.Append(s_powerPoint2003[41..]);
        var sequence = new ReadOnlySequence<byte>(first, 0, end, end.Memory.Length);

        var split = new Run(sequence);
        var whole = new Run(s_powerPoint2003);

        Assert.IsFalse(sequence.IsSingleSegment);
        Assert.IsTrue(split.Succeeded);
        Assert.AreEqual(whole.Atom, split.Atom);
        Assert.AreEqual(0, split.Sink.Count);
    }

    [TestMethod]
    public void TryParse_EveryTruncationAndFlippedByte_NeverThrows()
    {
        // Damaged input must end in a typed error or an atom, never in an exception or a read beyond the stream.
        for (int length = 0; length <= s_powerPoint2003.Length; length++)
        {
            var run = new Run(s_powerPoint2003[..length]);

            Assert.AreEqual(run.Succeeded, run.Atom is not null);
            Assert.AreEqual(run.Succeeded, run.Error == CurrentUserParseError.None);
        }

        for (int index = 0; index < s_powerPoint2003.Length; index++)
        {
            byte[] damaged = [.. s_powerPoint2003];
            damaged[index] ^= 0xFF;

            var run = new Run(damaged);

            Assert.AreEqual(run.Succeeded, run.Atom is not null);
        }
    }

    [TestMethod]
    public void TryParse_StreamLargerThanTheAtom_IgnoresTheTail()
    {
        byte[] stream = [.. s_powerPoint2003, .. new byte[5000]];

        var run = new Run(stream);

        Assert.IsTrue(run.Succeeded);
        Assert.AreEqual("Alice", run.Atom!.UnicodeUserName);
    }

    [TestMethod]
    public void TryParse_NullReporter_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(
            () => CurrentUserAtom.TryParse(new ReadOnlySequence<byte>(s_powerPoint2003), null!, out _, out _));
    }
}
