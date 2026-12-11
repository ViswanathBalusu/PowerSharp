// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Vba;
using PowerSharp.Vba.Dir;

namespace PowerSharp.Tests.Vba.Dir;

/// <summary>
/// Tests of <see cref="ReferenceReader"/> (T33.01.03, FR-VBA-022, FR-VBA-025, FR-VBA-180). The streams are laid out here byte by byte
/// from the record grammar of [MS-OVBA] 2.3.4.2.2: REFERENCENAME 0x0016 with its Unicode companion 0x003E, REFERENCEORIGINAL 0x0033,
/// REFERENCECONTROL 0x002F with its extended half 0x0030, REFERENCEREGISTERED 0x000D and REFERENCEPROJECT 0x000E.
/// </summary>
[TestClass]
public sealed class ReferenceReaderTests
{
    private const ushort NameId = 0x0016;
    private const ushort NameUnicodeId = 0x003E;
    private const ushort OriginalId = 0x0033;
    private const ushort ControlId = 0x002F;
    private const ushort ControlExtendedId = 0x0030;
    private const ushort RegisteredId = 0x000D;
    private const ushort ProjectId = 0x000E;
    private const ushort ModulesId = 0x000F;
    private const ushort TerminatorId = 0x0010;

    private const string OleAutomation = "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\System32\\stdole2.tlb#OLE Automation";
    private const string Office = "*\\G{2DF8D04C-5BFA-101B-BDE5-00AA0044DE52}#2.8#0#C:\\Program Files\\Common Files\\Microsoft Shared\\OFFICE16\\MSO.DLL#Microsoft Office 16.0 Object Library";
    private const string Twiddled = "*\\G{00000000-0000-0000-0000-000000000000}#0.0#0#C:\\Windows\\System32\\MSCOMCTL.OCX#Microsoft Windows Common Controls 6.0";
    private const string Extended = "*\\G{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.2#0#C:\\Windows\\System32\\MSCOMCTL.OCX#Microsoft Windows Common Controls 6.0 (SP6)";

    private static readonly string[] s_allKindsNames = ["stdole", "Office", "Other", "Ctl"];

    private static readonly Type[] s_allKindsTypes = [typeof(VbaRegisteredReference), typeof(VbaRegisteredReference), typeof(VbaProjectReference), typeof(VbaControlReference)];

    private static readonly byte[] s_unknownPayload = [9, 8, 7];

    private static readonly byte[][] s_tooShortProjectData = [B(), B(1, 0, 0), Cat(U32(0), B(1, 0))];

    // ---- Each kind of reference (FR-VBA-022) ----

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_RegisteredReference_BecomesAVbaRegisteredReferenceWithItsName()
    {
        byte[] stream = Cat(Header(), Name("stdole"), Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual(DirReferenceKind.Registered, item.Kind);
        VbaRegisteredReference registered = Assert.IsInstanceOfType<VbaRegisteredReference>(item.Reference);
        Assert.AreEqual("stdole", registered.Name);
        Assert.AreEqual(OleAutomation, registered.LibId);
        Assert.AreEqual(2u, registered.MajorVersion);
        Assert.AreEqual(0u, registered.MinorVersion);
        Assert.AreEqual(0u, registered.Lcid);
        Assert.AreEqual(Header().Length + Name("stdole").Length, item.Offset);
        Assert.IsNull(item.LibIdOriginal);
        Assert.IsEmpty(references.UnknownRecords);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_ProjectReference_BecomesAVbaProjectReferenceWithBothLibIdsAndTheVersion()
    {
        byte[] stream = Cat(Header(), Name("Other"), Project("*\\CC:\\Docs\\Other.pptm", "*\\COther.pptm", 0x0102_0304, 0x0A0B));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual(DirReferenceKind.Project, item.Kind);
        VbaProjectReference project = Assert.IsInstanceOfType<VbaProjectReference>(item.Reference);
        Assert.AreEqual("Other", project.Name);
        Assert.AreEqual("*\\CC:\\Docs\\Other.pptm", project.LibIdAbsolute);
        Assert.AreEqual("*\\COther.pptm", project.LibIdRelative);
        Assert.AreEqual(0x0102_0304u, item.ProjectMajorVersion);
        Assert.AreEqual((ushort)0x0A0B, item.ProjectMinorVersion);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_ControlReference_ReadsTwiddledExtendedOriginalTypeLibAndCookie()
    {
        // Name, REFERENCEORIGINAL, then the control: twiddled half, second name, extended half.
        byte[] stream = Cat(
            Header(),
            Name("MSComctlLib"),
            Original(Extended),
            ControlTwiddled(Twiddled),
            Name("MSComctlLib"),
            ControlExtended(Extended, s_guidBytes, 0x8765_4321));

        DirReferences references = ReadAll(stream, out DirStreamReader reader);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual(DirReferenceKind.Control, item.Kind);
        VbaControlReference control = Assert.IsInstanceOfType<VbaControlReference>(item.Reference);
        Assert.AreEqual("MSComctlLib", control.Name);
        Assert.AreEqual(Twiddled, control.LibIdTwiddled);
        Assert.AreEqual(Extended, control.LibIdExtended);
        Assert.AreEqual(Guid.Parse("01020304-0506-0708-090a-0b0c0d0e0f10"), control.OriginalTypeLib);
        Assert.AreEqual(0x8765_4321u, control.Cookie);
        Assert.AreEqual(Extended, item.LibIdOriginal);
        Assert.AreEqual("MSComctlLib", item.ExtendedName);
        Assert.IsEmpty(references.UnknownRecords);
        Assert.IsTrue(reader.AtEnd);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_ControlReferenceWithoutOriginalOrSecondName_IsStillAControl()
    {
        byte[] stream = Cat(Header(), Name("Ctl"), ControlTwiddled(Twiddled), ControlExtended(Extended, s_guidBytes, 7));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual(DirReferenceKind.Control, item.Kind);
        Assert.IsNull(item.LibIdOriginal);
        Assert.IsNull(item.ExtendedName);
        Assert.AreEqual(7u, Assert.IsInstanceOfType<VbaControlReference>(item.Reference).Cookie);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_OriginalTypeLibReferenceWithoutAControl_BecomesARegisteredReferenceOfKindOriginal()
    {
        byte[] stream = Cat(Header(), Name("Orig"), Original(OleAutomation), Registered(Office));

        DirReferences references = ReadAll(stream, out _);

        Assert.HasCount(2, references.Items);
        DirReference original = references.Items[0];
        Assert.AreEqual(DirReferenceKind.Original, original.Kind);
        VbaRegisteredReference registered = Assert.IsInstanceOfType<VbaRegisteredReference>(original.Reference);
        Assert.AreEqual("Orig", registered.Name);
        Assert.AreEqual(OleAutomation, registered.LibId);
        Assert.AreEqual(OleAutomation, original.LibIdOriginal);

        // The name belonged to the original: the registered reference after it has none.
        Assert.AreEqual(DirReferenceKind.Registered, references.Items[1].Kind);
        Assert.AreEqual(string.Empty, references.Items[1].Reference.Name);
        Assert.AreEqual(Office, Assert.IsInstanceOfType<VbaRegisteredReference>(references.Items[1].Reference).LibId);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_AllKindsInOrder_StopsInFrontOfTheModulesRecord()
    {
        byte[] references = Cat(
            Name("stdole"),
            Registered(OleAutomation),
            Name("Office"),
            Registered(Office),
            Name("Other"),
            Project("*\\CC:\\Docs\\Other.pptm", "*\\COther.pptm", 1, 2),
            Name("Ctl"),
            Original(Extended),
            ControlTwiddled(Twiddled),
            ControlExtended(Extended, s_guidBytes, 1));
        byte[] stream = Cat(Header(), references, Rec(ModulesId, U16(0)), Rec(TerminatorId, []));

        DirReferences result = ReadAll(stream, out DirStreamReader reader);

        CollectionAssert.AreEqual(s_allKindsNames, result.Items.Select(static item => item.Reference.Name).ToArray());
        CollectionAssert.AreEqual(s_allKindsTypes, result.Items.Select(static item => item.Reference.GetType()).ToArray());
        Assert.AreEqual(Header().Length + references.Length, reader.Position);
        Assert.IsTrue(reader.TryPeekId(out ushort next));
        Assert.AreEqual(ModulesId, next);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_WithNoReferences_ReturnsNothingAndLeavesTheCursorAtTheModules()
    {
        byte[] stream = Cat(Header(), Rec(ModulesId, U16(0)));

        DirReferences references = ReadAll(stream, out DirStreamReader reader);

        Assert.IsEmpty(references.Items);
        Assert.IsEmpty(references.UnknownRecords);
        Assert.AreEqual(Header().Length, reader.Position);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_StopsAtTheTerminatorAndAtTheEndOfTheStream()
    {
        byte[] withTerminator = Cat(Header(), Registered(OleAutomation), Rec(TerminatorId, []));
        DirReferences first = ReadAll(withTerminator, out DirStreamReader firstReader);
        Assert.ContainsSingle(first.Items);
        Assert.IsTrue(firstReader.TryPeekId(out ushort id));
        Assert.AreEqual(TerminatorId, id);

        DirReferences second = ReadAll(Cat(Header(), Registered(OleAutomation)), out DirStreamReader secondReader);
        Assert.ContainsSingle(second.Items);
        Assert.IsTrue(secondReader.AtEnd);
    }

    // ---- Names ----

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_ReferenceWithoutANameRecord_HasTheEmptyName()
    {
        DirReferences references = ReadAll(Cat(Header(), Registered(OleAutomation)), out _);

        Assert.AreEqual(string.Empty, Assert.ContainsSingle(references.Items).Reference.Name);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_NameWithAUnicodeCompanion_PrefersTheUnicodeName()
    {
        // The MBCS bytes are the 1252 spelling "Fuer"; the Unicode companion holds the real name.
        byte[] stream = Cat(Header(), Rec(NameId, Ascii("Fuer")), Rec(NameUnicodeId, Utf16("F\u00FCr \u4E2D")), Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        Assert.AreEqual("F\u00FCr \u4E2D", Assert.ContainsSingle(references.Items).Reference.Name);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_NameWithAnEmptyUnicodeCompanion_KeepsTheMbcsName()
    {
        byte[] stream = Cat(Header(), Rec(NameId, Ascii("Plain")), Rec(NameUnicodeId, []), Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        Assert.AreEqual("Plain", Assert.ContainsSingle(references.Items).Reference.Name);
    }

    [TestMethod]
    [Requirement("FR-VBA-021")]
    public void Read_MbcsNameAndLibId_AreDecodedWithTheProjectCodePage()
    {
        // 0xCF 0xF0 0xEE is "Pro" in Cyrillic under Windows-1251, 0xCF 0xF0 0xEE 0xE5 0xEA 0xF2 is "Proekt".
        byte[] stream = Cat(
            Rec(0x0003, U16(1251)),
            Rec(NameId, B(0xCF, 0xF0, 0xEE)),
            Rec(RegisteredId, Cat(U32(6), B(0xCF, 0xF0, 0xEE, 0xE5, 0xEA, 0xF2), U32(0), U16(0))));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual("\u041F\u0440\u043E", item.Reference.Name);
        Assert.AreEqual("\u041F\u0440\u043E\u0435\u043A\u0442", Assert.IsInstanceOfType<VbaRegisteredReference>(item.Reference).LibId);
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_NameWithANulCharacter_IsCutThere()
    {
        byte[] stream = Cat(Header(), Rec(NameId, B(0x41, 0x42, 0x00, 0x43)), Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        Assert.AreEqual("AB", Assert.ContainsSingle(references.Items).Reference.Name);
    }

    // ---- Records that fit no reference (FR-VBA-025) ----

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_UnknownRecordsBetweenReferences_AreKeptWithTheirPlace()
    {
        byte[] stream = Cat(
            Header(),
            Registered(OleAutomation),
            Rec(0x7001, B(1, 2, 3)),
            Name("Office"),
            Registered(Office),
            Rec(0x7002, []));

        DirReferences references = ReadAll(stream, out _);

        Assert.HasCount(2, references.Items);
        Assert.AreEqual("Office", references.Items[1].Reference.Name);
        Assert.HasCount(2, references.UnknownRecords);
        Assert.AreEqual(0x7001, references.UnknownRecords[0].Id);
        Assert.AreEqual(RegisteredId, references.UnknownRecords[0].PrecededBy);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, references.UnknownRecords[0].Data.ToArray());
        Assert.AreEqual(0x7002, references.UnknownRecords[1].Id);
        Assert.AreEqual(RegisteredId, references.UnknownRecords[1].PrecededBy);
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_ANameThatNoReferenceFollows_IsKeptAsUnknownRecords()
    {
        // The first name belongs to the registered reference after it; the second is followed by the modules, so it belongs to none.
        byte[] stream = Cat(Header(), Name("Lost"), Registered(OleAutomation), Name("Alone"), Rec(ModulesId, U16(0)));

        DirReferences references = ReadAll(stream, out DirStreamReader reader);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual("Lost", item.Reference.Name);
        Assert.HasCount(2, references.UnknownRecords);
        Assert.AreEqual(NameId, references.UnknownRecords[0].Id);
        Assert.AreEqual(NameUnicodeId, references.UnknownRecords[1].Id);
        CollectionAssert.AreEqual(Ascii("Alone"), references.UnknownRecords[0].Data.ToArray());
        Assert.IsTrue(reader.TryPeekId(out ushort next));
        Assert.AreEqual(ModulesId, next);
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_TwoNamesInARow_KeepTheFirstAsUnknown()
    {
        byte[] stream = Cat(Header(), Name("First"), Name("Second"), Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        Assert.AreEqual("Second", Assert.ContainsSingle(references.Items).Reference.Name);
        Assert.HasCount(2, references.UnknownRecords);
        CollectionAssert.AreEqual(Ascii("First"), references.UnknownRecords[0].Data.ToArray());
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_ControlWithoutItsExtendedRecord_IsKeptAsUnknownRecordsAndTheNextReferenceIsRead()
    {
        byte[] twiddled = ControlTwiddled(Twiddled);
        byte[] stream = Cat(Header(), Name("Broken"), Original(Extended), twiddled, Registered(OleAutomation));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual(DirReferenceKind.Registered, item.Kind);
        Assert.AreEqual(string.Empty, item.Reference.Name);
        CollectionAssert.AreEqual(
            new ushort[] { NameId, NameUnicodeId, OriginalId, ControlId },
            references.UnknownRecords.Select(static record => record.Id).ToArray());
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_UnknownRecords_DoNotDependOnTheBufferTheyWereReadFrom()
    {
        byte[] stream = Cat(Header(), Registered(OleAutomation), Rec(0x7001, B(9, 8, 7)));
        DirReferences references = ReadAll(stream, out _);

        Array.Clear(stream);

        CollectionAssert.AreEqual(s_unknownPayload, references.UnknownRecords[0].Data.ToArray());
    }

    // ---- Damaged input (FR-VBA-025, FR-VBA-181, FR-VBA-184) ----

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Read_LibIdLongerThanItsRecord_FailsWithPS3303AtTheRecord()
    {
        // The libid claims 100 bytes where 3 follow in a record of 3+4 bytes.
        byte[] record = Rec(RegisteredId, Cat(U32(100), Ascii("abc")));
        byte[] stream = Cat(Header(), Name("x"), record);
        int offset = Header().Length + Name("x").Length;

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailing<CorruptDocumentException>(stream);

        Assert.AreEqual("PS3303", exception.Code.ToString());
        Assert.AreEqual((long)offset, exception.Offset);
        Assert.AreEqual("VBA/dir", exception.PartName);
        Assert.AreEqual((long)offset, sink.Only("PS3303").Location!.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-VBA-181")]
    public void Read_HugeLibIdSize_FailsWithPS3303WithoutAllocating()
    {
        byte[] stream = Cat(Header(), Rec(ProjectId, Cat(U32(0xFFFF_FFFF), Ascii("abc"))));

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailing<CorruptDocumentException>(stream);

        Assert.AreEqual("PS3303", exception.Code.ToString());
        sink.Only("PS3303");
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_RecordTooShortForItsStringSize_FailsWithPS3303()
    {
        foreach (byte[] data in s_tooShortProjectData)
        {
            // The project record needs two size fields: none, three bytes, or one empty string and a cut-short second size field.
            byte[] stream = Cat(Header(), Rec(ProjectId, data));
            (CorruptDocumentException exception, _) = ReadFailing<CorruptDocumentException>(stream);
            Assert.AreEqual("PS3303", exception.Code.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_ControlExtendedRecordWithoutGuidAndCookie_FailsWithPS3303()
    {
        // 4 + 3 + (4 + 2) bytes: the libid fits, the original type library GUID and the cookie are missing.
        byte[] stream = Cat(Header(), ControlTwiddled(Twiddled), Rec(ControlExtendedId, Cat(U32(3), Ascii("abc"), U32(0), U16(0))));

        (CorruptDocumentException exception, RecordingDiagnosticsSink sink) = ReadFailing<CorruptDocumentException>(stream);

        Assert.AreEqual("PS3303", exception.Code.ToString());
        sink.Only("PS3303");
    }

    [TestMethod]
    [Requirement("FR-VBA-025")]
    public void Read_ProjectRecordWithoutVersion_StillReadsTheLibIds()
    {
        byte[] stream = Cat(Header(), Rec(ProjectId, Cat(U32(1), Ascii("a"), U32(1), Ascii("b"))));

        DirReferences references = ReadAll(stream, out _);

        DirReference item = Assert.ContainsSingle(references.Items);
        Assert.AreEqual("a", Assert.IsInstanceOfType<VbaProjectReference>(item.Reference).LibIdAbsolute);
        Assert.IsNull(item.ProjectMajorVersion);
        Assert.IsNull(item.ProjectMinorVersion);
    }

    [TestMethod]
    [Requirement("FR-VBA-184")]
    public void Read_OnEveryPrefixOfAStreamEitherSucceedsOrFailsWithPS3303()
    {
        byte[] whole = Cat(
            Header(),
            Name("stdole"),
            Registered(OleAutomation),
            Name("Other"),
            Project("*\\CC:\\Docs\\Other.pptm", "*\\COther.pptm", 1, 2),
            Name("Ctl"),
            Original(Extended),
            ControlTwiddled(Twiddled),
            Name("Ctl"),
            ControlExtended(Extended, s_guidBytes, 1),
            Rec(0x7001, B(1)));
        int failures = 0;
        for (int length = Header().Length; length <= whole.Length; length++)
        {
            (OperationScope scope, _) = NewScope();
            using (scope)
            {
                using var reader = new DirStreamReader(whole.AsMemory(0, length), scope);
                try
                {
                    reader.ReadProjectInformation();
                    ReferenceReader.Read(reader);
                }
                catch (CorruptDocumentException exception)
                {
                    failures++;
                    Assert.AreEqual("PS3303", exception.Code.ToString(), $"prefix {length}");
                    Assert.IsTrue(exception.Offset <= length, $"prefix {length}: the offset lies inside the input");
                }
            }
        }

        Assert.IsTrue(failures > 0, "Some prefixes cut a record.");
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void Read_AcceptsTenThousandReferences()
    {
        DirReferences references = ReadAll(Cat(Header(), Repeat(Registered(string.Empty), ReferenceReader.MaxReferences)), out _);

        Assert.HasCount(10_000, references.Items);
    }

    [TestMethod]
    [Requirement("FR-VBA-180")]
    public void Read_RejectsMoreThanTenThousandReferencesWithPS0511()
    {
        byte[] stream = Cat(Header(), Repeat(Registered(string.Empty), ReferenceReader.MaxReferences + 1));

        (ResourceLimitExceededException exception, RecordingDiagnosticsSink sink) = ReadFailing<ResourceLimitExceededException>(stream);

        Assert.AreEqual("PS0511", exception.Code.ToString());
        Assert.AreEqual(10_000L, exception.ConfiguredValue);
        Assert.AreEqual(10_001L, exception.ObservedValue);
        sink.Only("PS0511");
    }

    [TestMethod]
    [Requirement("FR-VBA-022")]
    public void Read_BeforeTheProjectInformation_Throws()
    {
        (OperationScope scope, _) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(Registered(OleAutomation), scope);

            Assert.ThrowsExactly<InvalidOperationException>(() => ReferenceReader.Read(reader));
            Assert.ThrowsExactly<ArgumentNullException>(() => ReferenceReader.Read(null!));
        }
    }

    // ---- Helpers ----

    // 01 02 03 04 | 05 06 | 07 08 | 09 .. 10 as the GUID structure stores it: the first three fields little-endian.
    private static readonly byte[] s_guidBytes = B(0x04, 0x03, 0x02, 0x01, 0x06, 0x05, 0x08, 0x07, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10);

    private static DirReferences ReadAll(byte[] stream, out DirStreamReader reader)
    {
        (OperationScope scope, _) = NewScope();
        reader = new DirStreamReader(stream, scope);
        reader.ReadProjectInformation();
        return ReferenceReader.Read(reader);
    }

    private static (TException Exception, RecordingDiagnosticsSink Sink) ReadFailing<TException>(byte[] stream)
        where TException : Exception
    {
        (OperationScope scope, RecordingDiagnosticsSink sink) = NewScope();
        using (scope)
        {
            using var reader = new DirStreamReader(stream, scope);
            reader.ReadProjectInformation();
            TException exception = Assert.ThrowsExactly<TException>(() => ReferenceReader.Read(reader));
            return (exception, sink);
        }
    }

    private static (OperationScope Scope, RecordingDiagnosticsSink Sink) NewScope()
    {
        var sink = new RecordingDiagnosticsSink();
        return (new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink)), sink);
    }

    // The project information the reader needs before the references: the code page.
    private static byte[] Header()
    {
        return Rec(0x0003, U16(1252));
    }

    // REFERENCENAME with its Unicode companion.
    private static byte[] Name(string name)
    {
        return Cat(Rec(NameId, Ascii(name)), Rec(NameUnicodeId, Utf16(name)));
    }

    private static byte[] Registered(string libId)
    {
        return Rec(RegisteredId, Cat(U32((uint)libId.Length), Ascii(libId), U32(0), U16(0)));
    }

    private static byte[] Project(string absolute, string relative, uint major, ushort minor)
    {
        return Rec(
            ProjectId,
            Cat(U32((uint)absolute.Length), Ascii(absolute), U32((uint)relative.Length), Ascii(relative), U32(major), U16(minor)));
    }

    private static byte[] Original(string libId)
    {
        return Rec(OriginalId, Ascii(libId));
    }

    private static byte[] ControlTwiddled(string libId)
    {
        return Rec(ControlId, Cat(U32((uint)libId.Length), Ascii(libId), U32(0), U16(0)));
    }

    private static byte[] ControlExtended(string libId, byte[] guid, uint cookie)
    {
        return Rec(ControlExtendedId, Cat(U32((uint)libId.Length), Ascii(libId), U32(0), U16(0), guid, U32(cookie)));
    }

    private static byte[] Repeat(byte[] part, int count)
    {
        byte[] result = new byte[part.Length * count];
        for (int i = 0; i < count; i++)
        {
            part.CopyTo(result, i * part.Length);
        }

        return result;
    }

    private static byte[] B(params byte[] bytes)
    {
        return bytes;
    }

    private static byte[] U16(ushort value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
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

    private static byte[] Cat(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    private static byte[] Rec(ushort id, byte[] data)
    {
        return Cat(U16(id), U32((uint)data.Length), data);
    }
}
