// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Objects;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Drawing;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Ole;

/// <summary>
/// The ActiveX controls of a .ppt file (T22.15.04, FR-PPT-237). The storage is synthetic: PowerPoint is not asked to make a control, and none is ever
/// created or run here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-237")]
public sealed class ControlMapperTests
{
    // The class of the command button in [MS-OFORMS] 2.2.
    private static readonly Guid s_commandButton = new("D7053240-CE69-11CD-A777-00DD01143C57");
    private static readonly Guid s_other = new("12345678-1234-1234-1234-123456789ABC");
    private static readonly byte[] s_storage = ObjectRecords.Cfb(s_commandButton, ("contents", [0, 2, 0x18, 0, 0x28, 0, 0, 0, 5, 0, 0, 0x80, .. "Click"u8]));

    private static D Deck(string progId, byte[] storage)
    {
        var deck = new D();
        ObjectRecords.AddPictures(deck);
        uint persistId = deck.AddObject(storage);
        byte[] control = PptRecords.Container(
            0x0FEE,
            0,
            PptRecords.Atom(0x0FFB, PptRecords.U32(256)),
            ObjectRecords.ObjectAtom(1, persistId, 1, 2),
            PptRecords.CString(1, "Button"),
            PptRecords.CString(2, progId));
        deck.DocumentRecords.Add(ObjectRecords.List(control));
        ObjectRecords.AddSlide(deck, ObjectRecords.HostControl, DrawingFixture.OleFlag, 256, ObjectRecords.Reference(1));
        return deck;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CommandButton_HasItsClassAndTheBytesOfItsStorage(bool isCompressed)
    {
        D deck = Deck("Forms.CommandButton.1", isCompressed ? ObjectRecords.Compressed(s_storage) : ObjectRecords.Stored(s_storage));

        Presentation presentation = deck.Load();
        ActiveXControl control = presentation.Slides[0].Controls.Single();

        Assert.IsEmpty(presentation.Slides[0].Shapes.Shapes);
        Assert.AreEqual("Thing", control.Name);
        Assert.AreEqual(s_commandButton, control.ClassId);
        Assert.AreEqual(ActiveXPersistence.Storage, control.Persistence);
        Assert.IsNotNull(control.Fallback);
        CollectionAssert.AreEqual(s_storage, ObjectRecords.ReadAll(presentation.Blobs.Get(control.BinaryData!.Value).OpenRead()));
    }

    [TestMethod]
    public void Find_TellsTheProgId()
    {
        D deck = Deck("Forms.CommandButton.1", ObjectRecords.Stored(s_storage));
        PptControl? control = Find(deck, 1);

        Assert.AreEqual("Forms.CommandButton.1", control?.ProgId);
        Assert.AreEqual(s_commandButton, control?.ClassId);
        CollectionAssert.AreEqual(s_storage, ObjectRecords.ReadAll(control!.Storage!.OpenRead()));
        Assert.IsNull(Find(deck, 2));
    }

    [TestMethod]
    public void UnknownProgId_TakesTheClassOfTheStorage()
    {
        D deck = Deck("Vendor.Gauge.1", ObjectRecords.Compressed(ObjectRecords.Cfb(s_other, ("contents", [1]))));

        Assert.AreEqual(s_other, deck.Load().Slides[0].Controls.Single().ClassId);
    }

    [TestMethod]
    public void UnknownProgIdWithADamagedStorage_StaysAnObjectWithItsBytes()
    {
        Slide slide = Deck("Vendor.Gauge.1", ObjectRecords.Stored([1, 2, 3])).Load().Slides[0];

        Assert.IsEmpty(slide.Controls);
        var frame = (OleObjectFrame)slide.Shapes.Shapes.Single();
        Assert.AreEqual("Vendor.Gauge.1", frame.ProgId);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, ObjectRecords.ReadAll(slide.Presentation!.Blobs.Get(((EmbeddedOle)frame.Source).Data.Data).OpenRead()));
    }

    private static PptControl? Find(D deck, uint id)
    {
        using var presentation = Presentation.Create();
        return ObjectRecords.Open(
            deck,
            (ppt, document, info, reporter) => new ControlMapper(document.Reader, info.ExternalObjects, ppt.Store, presentation, ppt.Limits, reporter).Find(id));
    }
}
