// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// Tests of <see cref="ExternalObjectIndex"/> and <see cref="SoundCollection"/> (T22.03.04, FR-PPT-047, FR-PPT-230): the external objects of
/// every kind are found by <c>exObjId</c> with <c>exObjIdSeed</c>, and the sounds of the sound collection are found by sound ID and registered
/// in the blob store as ranges of the stream without reading them. The records are written field by field; record type numbers, identifiers
/// and expected digests are literals of the test or computed with <see cref="SHA256"/> over the bytes the test wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-047")]
[Requirement("FR-PPT-230")]
public sealed class ExternalObjectIndexTests
{
    private const ushort ExObjListType = 0x0409;
    private const ushort ExObjListAtomType = 0x040A;
    private const ushort HyperlinkType = 0x0FD7;
    private const ushort HyperlinkAtomType = 0x0FD3;
    private const ushort OleEmbedType = 0x0FCC;
    private const ushort OleEmbedAtomType = 0x0FCD;
    private const ushort OleLinkType = 0x0FCE;
    private const ushort OleLinkAtomType = 0x0FD1;
    private const ushort OleObjAtomType = 0x0FC3;
    private const ushort ControlType = 0x0FEE;
    private const ushort ControlAtomType = 0x0FFB;
    private const ushort MediaAtomType = 0x1004;
    private const ushort VideoType = 0x1005;
    private const ushort AviMovieType = 0x1006;
    private const ushort MciMovieType = 0x1007;
    private const ushort MidiAudioType = 0x100D;
    private const ushort CdAudioType = 0x100E;
    private const ushort WavEmbeddedType = 0x100F;
    private const ushort WavLinkType = 0x1010;
    private const ushort CdAudioAtomType = 0x1012;
    private const ushort WavEmbeddedAtomType = 0x1013;
    private const ushort SoundCollectionType = 0x07E4;
    private const ushort SoundCollectionAtomType = 0x07E5;
    private const ushort SoundType = 0x07E6;
    private const ushort SoundDataBlobType = 0x07E7;

    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2206 = ["PS2206"];
    private static readonly uint[] s_hyperlinkIds = [4u, 2u, 8u];
    private static readonly byte[] s_damage = [0x00, 0xFF];

    // ---- Writers ----

    private static byte[] ExObjListAtom(uint seed)
    {
        return PptRecords.Atom(ExObjListAtomType, PptRecords.U32(seed));
    }

    private static byte[] MediaAtom(uint exObjId)
    {
        // exObjId, then the flags (fLoop, fRewind, fNarration) and two unused bytes.
        return PptRecords.Atom(MediaAtomType, PptRecords.U32(exObjId, 0));
    }

    private static byte[] OleObjAtom(uint drawAspect, uint type, uint exObjId, uint subType, uint persistIdRef)
    {
        return PptRecords.Atom(OleObjAtomType, PptRecords.U32(drawAspect, type, exObjId, subType, persistIdRef, 0));
    }

    private static byte[] Hyperlink(uint id)
    {
        return PptRecords.Container(
            HyperlinkType,
            0,
            PptRecords.Atom(HyperlinkAtomType, PptRecords.U32(id)),
            PptRecords.CString(0, "friendly"),
            PptRecords.CString(1, "https://example.test/"));
    }

    private static byte[] ExObjList(params byte[][] children)
    {
        return PptRecords.Container(ExObjListType, 0, children);
    }

    private static PptDocumentFile WithChildren(params byte[][] children)
    {
        return new PptDocumentFile(PptRecords.Container(PptRecords.DocumentType, 0, children));
    }

    private static DocumentContainerInfo Read(PptDocumentFile file)
    {
        Assert.IsTrue(DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info));
        return info!;
    }

    private static byte[] AllKinds()
    {
        return ExObjList(
            ExObjListAtom(15),
            Hyperlink(1),
            PptRecords.Container(OleEmbedType, 0, PptRecords.Atom(OleEmbedAtomType, PptRecords.U32(0, 0)), OleObjAtom(1, 1, 2, 3, 9), PptRecords.CString(0, "menu")),
            PptRecords.Container(OleLinkType, 0, PptRecords.Atom(OleLinkAtomType, PptRecords.U32(0, 0, 0, 0)), OleObjAtom(4, 2, 3, 7, 0)),
            PptRecords.Container(ControlType, 0, PptRecords.Atom(ControlAtomType, PptRecords.U32(0)), OleObjAtom(1, 3, 4, 12, 11)),
            PptRecords.Container(AviMovieType, 0, PptRecords.Container(VideoType, 0, MediaAtom(5))),
            PptRecords.Container(MciMovieType, 0, PptRecords.Container(VideoType, 0, MediaAtom(6))),
            PptRecords.Container(WavEmbeddedType, 0, MediaAtom(7), PptRecords.Atom(WavEmbeddedAtomType, PptRecords.U32(42)), PptRecords.CString(0, "clap")),
            PptRecords.Container(WavLinkType, 0, MediaAtom(8), PptRecords.CString(0, "C:\\sounds\\x.wav")),
            PptRecords.Container(MidiAudioType, 0, MediaAtom(9)),
            PptRecords.Container(CdAudioType, 0, MediaAtom(10), PptRecords.Atom(CdAudioAtomType, PptRecords.U32(1, 2))));
    }

    // ---- External objects (FR-PPT-047) ----

    [TestMethod]
    public void Read_IndexesEveryKindOfExternalObjectByItsId()
    {
        PptDocumentFile file = WithChildren(AllKinds());

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(10, index.Count);
        (uint Id, ExternalObjectKind Kind)[] expected =
        [
            (1, ExternalObjectKind.Hyperlink),
            (2, ExternalObjectKind.OleEmbed),
            (3, ExternalObjectKind.OleLink),
            (4, ExternalObjectKind.Control),
            (5, ExternalObjectKind.AviMovie),
            (6, ExternalObjectKind.MciMovie),
            (7, ExternalObjectKind.WavAudioEmbedded),
            (8, ExternalObjectKind.WavAudioLink),
            (9, ExternalObjectKind.MidiAudio),
            (10, ExternalObjectKind.CdAudio),
        ];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.IsTrue(index.TryGet(expected[i].Id, out ExternalObjectEntry? entry), "id " + expected[i].Id);
            Assert.AreEqual(expected[i].Kind, entry.Kind, "id " + expected[i].Id);
            Assert.AreEqual(i, entry.Ordinal);
            Assert.AreSame(index.Entries[i], entry);
            Assert.IsTrue(index.TryGet(expected[i].Id, expected[i].Kind, out _));
            Assert.IsFalse(index.TryGet(expected[i].Id, ExternalObjectKind.CdAudio == expected[i].Kind ? ExternalObjectKind.Hyperlink : ExternalObjectKind.CdAudio, out _));
        }

        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_RecordsTheExObjIdSeed()
    {
        ExternalObjectIndex index = Read(WithChildren(AllKinds())).ExternalObjects;

        Assert.AreEqual(15u, index.ExObjIdSeed);
        Assert.IsTrue(index.HasSeed);
    }

    [TestMethod]
    public void Read_KeepsTheOleFieldsOfAnOleObjectAndTheSoundIdOfAnEmbeddedSound()
    {
        ExternalObjectIndex index = Read(WithChildren(AllKinds())).ExternalObjects;

        Assert.IsTrue(index.TryGet(2, out ExternalObjectEntry? embedded));
        Assert.AreEqual(new ExternalOleObjectInfo(1, 1, 3, 9), embedded.Ole);
        Assert.IsTrue(index.TryGet(3, out ExternalObjectEntry? linked));
        Assert.AreEqual(new ExternalOleObjectInfo(4, 2, 7, 0), linked.Ole);
        Assert.IsTrue(index.TryGet(4, out ExternalObjectEntry? control));
        Assert.AreEqual(new ExternalOleObjectInfo(1, 3, 12, 11), control.Ole);
        Assert.IsTrue(index.TryGet(7, out ExternalObjectEntry? wav));
        Assert.AreEqual(42u, wav.SoundIdRef);
        Assert.IsNull(wav.Ole);
        Assert.IsTrue(index.TryGet(1, out ExternalObjectEntry? link));
        Assert.IsNull(link.Ole);
        Assert.IsNull(link.SoundIdRef);
    }

    [TestMethod]
    public void Read_TheRecordOfAnEntryIsTheContainerThatALaterMapperWalks()
    {
        PptDocumentFile file = WithChildren(AllKinds());
        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.IsTrue(index.TryGet(1, out ExternalObjectEntry? hyperlink));

        var types = new List<ushort>();
        foreach (RecordEntry child in file.Reader.Children(hyperlink.Record))
        {
            types.Add(child.Header.Type);
        }

        CollectionAssert.AreEqual(new[] { HyperlinkAtomType, PptRecords.CStringType, PptRecords.CStringType }, types);
        Assert.AreEqual(HyperlinkType, hyperlink.Record.Header.Type);
    }

    [TestMethod]
    public void Read_OfKindListsTheObjectsOfAKindInTheOrderOfTheList()
    {
        PptDocumentFile file = WithChildren(ExObjList(ExObjListAtom(9), Hyperlink(4), Hyperlink(2), PptRecords.Container(MidiAudioType, 0, MediaAtom(3)), Hyperlink(8)));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        CollectionAssert.AreEqual(s_hyperlinkIds, index.OfKind(ExternalObjectKind.Hyperlink).Select(static e => e.ExObjId).ToArray());
        Assert.AreEqual(0, index.OfKind(ExternalObjectKind.CdAudio).Count());
    }

    [TestMethod]
    public void Read_ADocumentWithoutAnExternalObjectListHasAnEmptyIndex()
    {
        ExternalObjectIndex index = Read(WithChildren()).ExternalObjects;

        Assert.AreEqual(0, index.Count);
        Assert.AreEqual(0u, index.ExObjIdSeed);
        Assert.IsFalse(index.HasSeed);
        Assert.IsFalse(index.TryGet(0, out _));
    }

    [TestMethod]
    public void Read_ARepeatedIdKeepsTheFirstObjectForLookupAndReportsIt()
    {
        PptDocumentFile file = WithChildren(ExObjList(ExObjListAtom(5), Hyperlink(3), PptRecords.Container(MidiAudioType, 0, MediaAtom(3))));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(2, index.Count);
        Assert.IsTrue(index.TryGet(3, out ExternalObjectEntry? entry));
        Assert.AreEqual(ExternalObjectKind.Hyperlink, entry.Kind);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_AnObjectWithoutAnIdentifierAtomIsSkippedAndReported()
    {
        PptDocumentFile file = WithChildren(ExObjList(
            ExObjListAtom(5),
            PptRecords.Container(HyperlinkType, 0, PptRecords.CString(0, "no id")),
            PptRecords.Container(OleEmbedType, 0, OleObjAtom(1, 1, 2, 0, 0)),
            PptRecords.Container(AviMovieType, 0, MediaAtom(8))));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(1, index.Count, "The movie has its media atom outside an ExVideoContainer, so it has no identifier either.");
        Assert.IsTrue(index.TryGet(2, out _));
        Assert.AreEqual(2, file.Codes.Count(static c => c == "PS2204"));
    }

    [TestMethod]
    public void Read_AnAtomShorterThanItsFieldsIsSkippedAndReported()
    {
        PptDocumentFile file = WithChildren(ExObjList(
            ExObjListAtom(1),
            PptRecords.Container(HyperlinkType, 0, PptRecords.Atom(HyperlinkAtomType, [1, 2])),
            PptRecords.Container(OleLinkType, 0, PptRecords.Atom(OleObjAtomType, new byte[23]))));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(0, index.Count);
        Assert.IsTrue(file.Codes.Length >= 2);
        Assert.IsTrue(file.Codes.All(static c => c == "PS2204"));
    }

    [TestMethod]
    public void Read_ASeedAtomThatIsTooShortLeavesNoSeed()
    {
        PptDocumentFile file = WithChildren(ExObjList(PptRecords.Atom(ExObjListAtomType, [1, 2]), Hyperlink(1)));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.IsFalse(index.HasSeed);
        Assert.AreEqual(1, index.Count);
        CollectionAssert.AreEqual(s_ps2204, file.Codes);
    }

    [TestMethod]
    public void Read_ASecondExternalObjectListIsIgnoredAndReported()
    {
        PptDocumentFile file = WithChildren(ExObjList(ExObjListAtom(1), Hyperlink(1)), ExObjList(ExObjListAtom(2), Hyperlink(2)));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(1, index.Count);
        Assert.AreEqual(1u, index.ExObjIdSeed);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_ChildrenThatAreNoExternalObjectAreLeftToTheCaller()
    {
        PptDocumentFile file = WithChildren(ExObjList(ExObjListAtom(1), PptRecords.Atom(0x0F00, [1]), PptRecords.Container(0x0F01, 0), Hyperlink(7)));

        ExternalObjectIndex index = Read(file).ExternalObjects;

        Assert.AreEqual(1, index.Count);
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheExternalObjectList()
    {
        byte[] document = PptRecords.Container(PptRecords.DocumentType, 0, AllKinds());

        for (int i = 8; i < document.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])document.Clone();
                copy[i] = value;
                var file = new PptDocumentFile(copy);
                if (DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info))
                {
                    Assert.IsTrue(info!.ExternalObjects.Count <= 10);
                }
            }
        }
    }

    // ---- Sounds (FR-PPT-230) ----

    private static byte[] Sound(string name, string extension, string id, byte[] data, ushort instance = 0)
    {
        return PptRecords.Container(
            SoundType,
            instance,
            PptRecords.CString(0, name),
            PptRecords.CString(1, extension),
            PptRecords.CString(2, id),
            PptRecords.Atom(SoundDataBlobType, data));
    }

    private static byte[] SoundList(uint seed, params byte[][] sounds)
    {
        return PptRecords.Container(SoundCollectionType, 0, [PptRecords.Atom(SoundCollectionAtomType, PptRecords.U32(seed)), .. sounds]);
    }

    private static byte[] Payload(int length, int salt)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < length; i++)
        {
            bytes[i] = (byte)((i * 31) + salt);
        }

        return bytes;
    }

    [TestMethod]
    public void Read_TheSoundsAreFoundBySoundIdWithTheirNameAndExtension()
    {
        byte[] applause = Payload(300, 1);
        byte[] chime = Payload(40, 9);
        PptDocumentFile file = WithChildren(SoundList(7, Sound("applause", ".wav", "3", applause), Sound("chime", ".mid", "6", chime)));

        SoundCollection sounds = Read(file).Sounds;

        Assert.AreEqual(2, sounds.Count);
        Assert.AreEqual(7u, sounds.SoundIdSeed);
        Assert.IsTrue(sounds.HasSeed);
        Assert.IsTrue(sounds.TryGet(3, out SoundEntry? first));
        Assert.AreEqual("applause", first.Name);
        Assert.AreEqual(".wav", first.Extension);
        Assert.AreEqual(0, first.Ordinal);
        Assert.AreEqual(300L, first.Data.Length);
        CollectionAssert.AreEqual(applause, file.Stream.AsSpan((int)first.Data.Offset, 300).ToArray(), "The data is a range of the stream.");
        Assert.IsTrue(sounds.TryGet(6, out SoundEntry? second));
        Assert.AreEqual("chime", second.Name);
        Assert.AreEqual(1, second.Ordinal);
        Assert.IsFalse(sounds.TryGet(4, out _));
        Assert.AreEqual(0, file.Sink.Count);
    }

    [TestMethod]
    public void RegisterBlobs_AddsTheSoundsAsRangesOfTheStreamWithoutCopyingThem()
    {
        byte[] applause = Payload(70_000, 1);
        byte[] chime = Payload(40, 9);
        PptDocumentFile file = WithChildren(SoundList(7, Sound("applause", ".wav", "3", applause), Sound("chime", ".mid", "6", chime)));
        SoundCollection sounds = Read(file).Sounds;
        using var store = new BlobStore();

        IReadOnlyList<RegisteredSound> registered = sounds.RegisterBlobs(store, file.Open);

        Assert.AreEqual(2, registered.Count);
        Assert.AreEqual(3u, registered[0].SoundId);
        Assert.AreEqual(new BlobId(SHA256.HashData(applause)), registered[0].Blob);
        Assert.AreEqual(6u, registered[1].SoundId);
        Assert.AreEqual(new BlobId(SHA256.HashData(chime)), registered[1].Blob);
        Assert.AreEqual(0L, store.MemoryBytes, "The sounds stay in the PowerPoint Document stream.");
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.IsTrue(store.TryGetBackingKind(registered[0].Blob, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual(70_000L, store.Get(registered[0].Blob).Length);
        using Stream read = store.Get(registered[1].Blob).OpenRead();
        byte[] back = new byte[chime.Length];
        read.ReadExactly(back);
        CollectionAssert.AreEqual(chime, back);
    }

    [TestMethod]
    public void Register_WithAKnownIdReadsNoByteOfTheSound()
    {
        byte[] data = Payload(500, 3);
        PptDocumentFile file = WithChildren(SoundList(2, Sound("x", ".wav", "1", data)));
        SoundEntry sound = Read(file).Sounds.Entries.Single();
        var id = new BlobId(SHA256.HashData(data));
        using var store = new BlobStore();
        int opened = 0;

        BlobId registered = sound.Register(store, id, () =>
        {
            opened++;
            return file.Open();
        });

        Assert.AreEqual(id, registered);
        Assert.AreEqual(0, opened, "The stream is not opened to register a blob whose id is known.");
        Assert.AreEqual(0L, store.Metrics.TotalBytesRead);
        Assert.AreEqual(0L, store.Metrics.TotalReadOperations);
        Assert.AreEqual(500L, store.Get(id).Length);
    }

    [TestMethod]
    public void RegisterBlobs_SoundsWithEqualContentShareOneBlob()
    {
        byte[] data = Payload(64, 5);
        PptDocumentFile file = WithChildren(SoundList(3, Sound("a", ".wav", "1", data), Sound("b", ".wav", "2", data)));
        SoundCollection sounds = Read(file).Sounds;
        using var store = new BlobStore();

        IReadOnlyList<RegisteredSound> registered = sounds.RegisterBlobs(store, file.Open);

        Assert.AreEqual(2, registered.Count);
        Assert.AreEqual(registered[0].Blob, registered[1].Blob);
        Assert.AreEqual(1, store.Count);
    }

    [TestMethod]
    public void Read_ASoundWhoseIdAtomIsMissingTakesItsIdFromTheRecordInstanceAndReportsIt()
    {
        byte[] data = [1, 2, 3];
        byte[] noId = PptRecords.Container(SoundType, 5, PptRecords.CString(0, "n"), PptRecords.CString(1, ".wav"), PptRecords.Atom(SoundDataBlobType, data));
        PptDocumentFile file = WithChildren(SoundList(9, noId));

        SoundCollection sounds = Read(file).Sounds;

        Assert.IsTrue(sounds.TryGet(5, out SoundEntry? sound));
        Assert.AreEqual("n", sound.Name);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_ASoundThatHasNoUsableIdOrNoDataIsSkippedAndReported()
    {
        byte[] data = [1, 2, 3];
        PptDocumentFile file = WithChildren(SoundList(
            9,
            Sound("badId", ".wav", "abc", data),
            PptRecords.Container(SoundType, 0, PptRecords.CString(0, "noData"), PptRecords.CString(1, ".wav"), PptRecords.CString(2, "4")),
            Sound("empty", ".wav", "5", []),
            Sound("ok", ".wav", "6", data)));

        SoundCollection sounds = Read(file).Sounds;

        Assert.AreEqual(1, sounds.Count);
        Assert.IsTrue(sounds.TryGet(6, out _));
        Assert.AreEqual(3, file.Codes.Count(static c => c == "PS2204"));
    }

    [TestMethod]
    public void Read_ARepeatedSoundIdKeepsTheFirstSoundAndRegistersOnlyIt()
    {
        byte[] first = Payload(10, 1);
        byte[] second = Payload(10, 2);
        PptDocumentFile file = WithChildren(SoundList(9, Sound("one", ".wav", "2", first), Sound("two", ".wav", "2", second)));
        SoundCollection sounds = Read(file).Sounds;
        using var store = new BlobStore();

        IReadOnlyList<RegisteredSound> registered = sounds.RegisterBlobs(store, file.Open);

        Assert.AreEqual(2, sounds.Count);
        Assert.IsTrue(sounds.TryGet(2, out SoundEntry? sound));
        Assert.AreEqual("one", sound.Name);
        Assert.AreEqual(1, registered.Count);
        Assert.AreEqual(new BlobId(SHA256.HashData(first)), registered[0].Blob);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_ADocumentWithoutASoundCollectionHasAnEmptyCollection()
    {
        SoundCollection sounds = Read(WithChildren()).Sounds;

        Assert.AreEqual(0, sounds.Count);
        Assert.IsFalse(sounds.HasSeed);
        Assert.IsFalse(sounds.TryGet(1, out _));
    }

    [TestMethod]
    public void Read_ASecondSoundCollectionIsIgnoredAndReported()
    {
        byte[] data = [1];
        PptDocumentFile file = WithChildren(SoundList(1, Sound("a", ".wav", "1", data)), SoundList(2, Sound("b", ".wav", "2", data)));

        SoundCollection sounds = Read(file).Sounds;

        Assert.AreEqual(1, sounds.Count);
        CollectionAssert.AreEqual(s_ps2206, file.Codes);
    }

    [TestMethod]
    public void Read_NeverFailsOnAnyDamagedByteOfTheSoundCollection()
    {
        byte[] document = PptRecords.Container(PptRecords.DocumentType, 0, SoundList(4, Sound("applause", ".wav", "3", Payload(50, 1)), Sound("chime", ".mid", "6", Payload(20, 2))));

        for (int i = 8; i < document.Length; i++)
        {
            foreach (byte value in s_damage)
            {
                byte[] copy = (byte[])document.Clone();
                copy[i] = value;
                var file = new PptDocumentFile(copy);
                if (DocumentContainerReader.TryRead(file.Store, file.Reporter, out DocumentContainerInfo? info))
                {
                    foreach (SoundEntry sound in info!.Sounds.Entries)
                    {
                        Assert.IsTrue(sound.Data.Offset >= 0 && sound.Data.EndOffset <= file.Stream.Length, "A range never leaves the stream.");
                    }
                }
            }
        }
    }
}
