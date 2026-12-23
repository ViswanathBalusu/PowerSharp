// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>The records of programmable tags ([MS-PPT] 2.11.27 to 2.11.31), written byte by byte.</summary>
internal static class ProgTags
{
    internal static byte[] String(string name, string? value)
    {
        return PptRecords.Container(0x1389, 0, value is null ? [PptRecords.CString(0, name)] : [PptRecords.CString(0, name), PptRecords.CString(1, value)]);
    }

    internal static byte[] Binary(string name, params byte[][] content)
    {
        return PptRecords.Container(0x138A, 0, PptRecords.CString(0, name), PptRecords.Atom(0x138B, PptRecords.Join(content)));
    }

    internal static byte[] Container(params byte[][] tags)
    {
        return PptRecords.Container(0x1388, 0, tags);
    }

    /// <summary>The container with one binary tag that holds the records of an extension.</summary>
    internal static byte[] Extension(string name, params byte[][] records)
    {
        return Container(Binary(name, records));
    }
}

/// <summary>The programmable tags and smart tags of a .ppt file (T22.16.03, FR-PPT-255, FR-PPT-256).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ProgTagMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-255")]
    public void StringTags_AreReadAtThreeLevels()
    {
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Container(ProgTags.String("DECKTAG", "deck value"), ProgTags.String("EMPTY", null)));
        byte[] shape = D.Shape(2050, 100, 100, 200, 200, clientData: ProgTags.Container(ProgTags.String("SHAPETAG", "shape ä€")));
        deck.AddSlide(256, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing(shape), ProgTags.Container(ProgTags.String("SLIDETAG", "slide value")));

        Presentation presentation = deck.Load();

        Assert.AreEqual("deck value", presentation.CustomData.Tags["DECKTAG"]);
        Assert.AreEqual(string.Empty, presentation.CustomData.Tags["EMPTY"]);
        Assert.HasCount(2, presentation.CustomData.Tags);
        Assert.AreEqual("slide value", presentation.Slides[0].CustomData.Tags["SLIDETAG"]);
        Assert.AreEqual("shape ä€", presentation.Slides[0].Shapes.Shapes.Single().CustomData.Tags["SHAPETAG"]);
    }

    [TestMethod]
    [Requirement("FR-PPT-255")]
    public void ForeignBinaryTags_KeepTheirBytesAtThreeLevels()
    {
        byte[] onDeck = ProgTags.Binary("Vendor", [1, 2, 3]);
        byte[] onSlide = ProgTags.Binary("Vendor", [4, 5]);
        byte[] onShape = ProgTags.Binary("Vendor", [6]);
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Container(onDeck));
        deck.AddSlide(
            256,
            D.SlideAtom(7, D.MasterId, 7),
            null,
            D.Drawing(D.Shape(2050, 100, 100, 200, 200, clientData: ProgTags.Container(onShape))),
            ProgTags.Container(onSlide));

        Presentation presentation = deck.Load();
        Shape shape = presentation.Slides[0].Shapes.Shapes.Single();

        Assert.IsTrue(Keeps(presentation.Settings, onDeck));
        Assert.IsTrue(Keeps(presentation.Slides[0], onSlide));
        Assert.IsTrue(Keeps(shape, onShape));
    }

    [TestMethod]
    [Requirement("FR-PPT-255")]
    public void ExtensionTags_AreNotKeptAsForeign()
    {
        byte[] extension = ProgTags.Binary("___PPT10", PptRecords.Atom(0x040D, PptRecords.U32(0xC000, 0xC000)));
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Container(extension));

        Assert.IsFalse(Keeps(deck.Load().Settings, extension));
    }

    [TestMethod]
    [Requirement("FR-PPT-256")]
    [Requirement("FR-PPT-263")]
    public void SmartTagsPhotoAlbumAndToolbars_AreKept()
    {
        byte[] smartTags = PptRecords.Container(0x36B3, 0, PptRecords.Atom(0x36B4, Encoding.Unicode.GetBytes("urn:example")));
        byte[] album = PptRecords.Atom(0x36B2, [1, 0, 2, 0, 3, 0]);
        byte[] toolbars = PptRecords.Atom(0x36B1, [1]);
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Container(ProgTags.Binary("___PPT10", album, toolbars), ProgTags.Binary("___PPT11", smartTags)));

        PresentationSettings settings = deck.Load().Settings;

        Assert.IsTrue(Keeps(settings, smartTags));
        Assert.IsTrue(Keeps(settings, album));
        Assert.IsTrue(Keeps(settings, toolbars));
    }

    [TestMethod]
    [Requirement("FR-PPT-256")]
    public void SmartTags_AreDroppedFromPptxWithADiagnostic()
    {
        byte[] smartTags = PptRecords.Container(0x36B3, 0, PptRecords.Atom(0x36B4, Encoding.Unicode.GetBytes("urn:example")));

        // The other reports are about records of the smallest deck; each kind of record is reported once.
        string[] without = Drops(ProgTags.Extension("___PPT11"));
        string[] with = Drops(ProgTags.Extension("___PPT11", smartTags, smartTags));
        Assert.AreEqual("Record RT_SmartTagStore11Container", with.Except(without).Single());
        Assert.HasCount(without.Length + 1, with);
    }

    private static string[] Drops(byte[] tags)
    {
        var deck = new D();
        deck.DocumentRecords.Add(tags);
        deck.AddSlide(256, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing());
        var sink = new Primitives.Diagnostics.CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        deck.Load().Save(output, DocumentFormat.Pptx, new SaveOptions { Diagnostics = new Primitives.Diagnostics.DiagnosticsOptions { Sink = sink } });
        return [.. sink.Diagnostics.Where(static d => d.Code.Value == "PS0102").Select(static d => string.Join(' ', d.Arguments.Select(static argument => argument.Value)))];
    }

    [TestMethod]
    [Requirement("FR-PPT-255")]
    public void KeptRecordsOfAllLevels_AreInTheInventory()
    {
        var deck = new D();
        deck.DocumentRecords.Add(ProgTags.Container(ProgTags.Binary("Vendor", [1])));
        deck.AddSlide(
            256,
            D.SlideAtom(7, D.MasterId, 7),
            null,
            D.Drawing(D.Shape(2050, 100, 100, 200, 200, clientData: ProgTags.Container(ProgTags.Binary("Vendor", [2])))),
            ProgTags.Container(ProgTags.Binary("Vendor", [3])));

        Presentation presentation = deck.Load();

        Assert.IsTrue(presentation.IsPreservedHolder(presentation.Settings));
        Assert.IsTrue(presentation.IsPreservedHolder(presentation.Slides[0]));
        Assert.IsTrue(presentation.IsPreservedHolder(presentation.Slides[0].Shapes.Shapes.Single()));
    }

    private static bool Keeps(ModelNode node, byte[] record)
    {
        return node.Preserved.Any(p => p.IsBinary && p.Data.Span.SequenceEqual(record));
    }
}
