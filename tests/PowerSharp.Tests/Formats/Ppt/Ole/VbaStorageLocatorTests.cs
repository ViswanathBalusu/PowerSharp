// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Vba.Compression;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Ole;

/// <summary>
/// The VBA project of a .ppt file (T22.15.05, FR-PPT-239). The project is synthetic, laid out after [MS-OVBA] 2.2 and 2.3.4.2 with one module; no macro is
/// run and no setting of Office is changed for it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-239")]
public sealed class VbaStorageLocatorTests
{
    private const string Code = "Attribute VB_Name = \"Module1\"\r\n";
    private static readonly byte[] s_project = Project();

    private static D Deck(byte[] storage, uint hasMacros = 1)
    {
        var deck = new D();
        uint persistId = deck.AddObject(storage);
        byte[] atom = PptRecords.Record(0x0400, 2, 0, PptRecords.U32(persistId, hasMacros, 2));
        deck.DocumentRecords.Add(PptRecords.Container(0x07D0, 0, PptRecords.Container(0x03FF, 1, atom)));
        deck.AddSlide(256, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing());
        return deck;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Project_IsTheSourceOfTheVbaProject(bool isCompressed)
    {
        D deck = Deck(isCompressed ? ObjectRecords.Compressed(s_project) : ObjectRecords.Stored(s_project));

        using Presentation presentation = deck.Load();

        Assert.AreEqual("Module1", presentation.VbaProject!.Modules.Single().Name);
        CollectionAssert.AreEqual(
            s_project,
            ObjectRecords.Open(
                deck, static (ppt, _, info, reporter) => ObjectRecords.ReadAll(VbaStorageLocator.Find(info.DocInfo, ppt.Store, ppt.Limits, reporter)!.Storage.OpenRead())));
    }

    [TestMethod]
    [DataRow(1u, true)]
    [DataRow(0u, false)]
    public void HasMacros_IsRecorded(uint value, bool expected)
    {
        using Presentation presentation = Deck(ObjectRecords.Stored(s_project), value).Load();
        using Presentation other = new D().Load();

        Assert.AreEqual(expected, VbaStorageLocator.HasMacros(presentation));
        Assert.IsNull(VbaStorageLocator.HasMacros(other));
    }

    [TestMethod]
    public void Load_DoesNotDecompressTheStorage()
    {
        D deck = Deck(PptRecords.Atom(0x1011, [.. PptRecords.U32(5000), 0x78, 0x9C, 0xFF, 0xFF, 0xFF, 0xFF], 1));

        using Presentation presentation = deck.Load();

        CollectionAssert.DoesNotContain(deck.Codes, "PS2210");
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => presentation.VbaProject);
        CollectionAssert.Contains(deck.Codes, "PS2210");
    }

    [TestMethod]
    public void OversizedStorage_IsStoppedByTheLimits()
    {
        using Presentation presentation = Deck(ObjectRecords.Compressed(s_project, uint.MaxValue)).Load();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.VbaProject);
    }

    [TestMethod]
    public void DropEmbeddedBinaries_LeavesTheMacrosOut()
    {
        using Presentation presentation = Deck(ObjectRecords.Stored(s_project)).Load(new LoadOptions { DropEmbeddedBinaries = true });

        Assert.IsNull(presentation.VbaProject);
    }

    private static byte[] Project()
    {
        byte[] name = "Module1"u8.ToArray();
        byte[] dir =
        [
            .. Record(0x0001, [3, 0, 0, 0]),
            .. Record(0x0003, [0xE4, 0x04]),
            .. Record(0x0004, "VBAProject"u8.ToArray()),
            .. Record(0x000F, [1, 0]),
            .. Record(0x0013, [0xFF, 0xFF]),
            .. Record(0x0019, name),
            .. Record(0x001A, name),
            .. Record(0x0031, [0, 0, 0, 0]),
            .. Record(0x0021, []),
            .. Record(0x002B, []),
            .. Record(0x0010, []),
        ];
        using var file = CompoundFile.Create();
        CfbStorage vba = file.Root.AddStorage("VBA");
        vba.AddStream("dir").SetContent(VbaCompressor.Compress(dir));
        vba.AddStream("Module1").SetContent(VbaCompressor.Compress(Encoding.Latin1.GetBytes(Code)));
        return ObjectRecords.Save(file);
    }

    private static byte[] Record(ushort id, byte[] data)
    {
        return [(byte)id, (byte)(id >> 8), .. PptRecords.U32((uint)data.Length), .. data];
    }
}
