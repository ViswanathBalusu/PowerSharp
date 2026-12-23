// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Drawing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>The BLIP store and the Pictures stream (T22.11.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlipStoreReaderTests
{
    // Behind the headers of three containers and the block of 32 bytes.
    private const long StoreOffset = (3 * 8) + 32;

    private static readonly byte[] s_image = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

    [TestMethod]
    [Requirement("FR-PPT-172")]
    [Requirement("FR-PPT-171")]
    [DataRow(0xF01D, 0x46A, "image/jpeg")]
    [DataRow(0xF01D, 0x46B, "image/jpeg")]
    [DataRow(0xF01D, 0x6E2, "image/jpeg")]
    [DataRow(0xF01D, 0x6E3, "image/jpeg")]
    [DataRow(0xF02A, 0x46A, "image/jpeg")]
    [DataRow(0xF01E, 0x6E0, "image/png")]
    [DataRow(0xF01E, 0x6E1, "image/png")]
    [DataRow(0xF029, 0x6E4, "image/tiff")]
    [DataRow(0xF029, 0x6E5, "image/tiff")]
    public void BitmapTypes_WithOneAndTwoIdentifiers_GiveTheirBytes(int recordType, int instance, string contentType)
    {
        byte[] blip = BlipRecords.Bitmap((ushort)recordType, (ushort)instance, s_image);
        DrawingFixture embedded = Load([BlipRecords.Entry(5, blip)]);
        DrawingFixture delayed = Load([BlipRecords.Entry(5, null, 3)], [9, 9, 9, .. blip]);

        foreach (DrawingFixture fixture in (DrawingFixture[])[embedded, delayed])
        {
            ImageReference image = fixture.Group.Blips.GetImage(1)!.Value;
            Assert.AreEqual(contentType, image.ContentType);
            CollectionAssert.AreEqual(s_image, Bytes(fixture, image));
            Assert.IsEmpty(fixture.Codes);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-170")]
    public void EntryFields_AreRead()
    {
        BlipEntry entry = Load([BlipRecords.Entry(6, null, 1234, "Photo", 7)]).Group.Blips.Entries.Single();

        Assert.AreEqual("Photo", entry.Name);
        Assert.AreEqual(1234u, entry.DelayOffset);
        Assert.AreEqual(7u, entry.ReferenceCount);
        Assert.IsNull(entry.Embedded);
    }

    [TestMethod]
    [Requirement("FR-PPT-170")]
    public void NamedEntry_WithAnEmbeddedBlip_AndABlipWithoutAnEntry()
    {
        DrawingFixture fixture = Load([BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, s_image), name: "a.png"), BlipRecords.Bitmap(0xF01D, 0x46A, [5])]);

        CollectionAssert.AreEqual(s_image, Bytes(fixture, fixture.Group.Blips.GetImage(1)!.Value));
        CollectionAssert.AreEqual(new byte[] { 5 }, Bytes(fixture, fixture.Group.Blips.GetImage(2)!.Value));
    }

    [TestMethod]
    [Requirement("FR-PPT-171")]
    public void DelayedBlip_WithAWrongHeader_IsMissing()
    {
        byte[] blip = BlipRecords.Bitmap(0xF01E, 0x6E0, s_image);
        byte[] longer = [.. blip];
        longer[4] = 0xFF;

        foreach ((uint offset, byte[] pictures) in ((uint, byte[])[])[(1, blip), (5000, blip), (0, longer), (0, PptRecords.Atom(0xF00B, s_image)), (0, [])])
        {
            DrawingFixture fixture = Load([BlipRecords.Entry(6, null, offset)], pictures);
            Assert.IsNull(fixture.Group.Blips.GetImage(1));
            Assert.AreEqual("PS2209", string.Join(' ', fixture.Codes));
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-170")]
    public void MoreEntriesThanTheLimit_AreRefused()
    {
        byte[][] entries = [BlipRecords.Entry(6, null), BlipRecords.Entry(6, null), BlipRecords.Entry(6, null)];
        DrawingFixture fixture = Load(entries);
        BlipSources sources = fixture.Group.Sources with { Limits = PptLimits.Default with { MaxBlipEntries = 2 } };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            foreach (RecordEntry store in fixture.File.Reader.Walk(StoreOffset, fixture.File.Reader.Length))
            {
                _ = BlipStoreReader.Read(fixture.File.Reader, store, sources);
                break;
            }
        });
    }

    internal static DrawingFixture Load(byte[][] entries, byte[]? pictures = null, params byte[][] shapes)
    {
        return F.LoadWith(PptRecords.Join(F.DrawingGroupAtom(), PptRecords.Container(0xF001, (ushort)entries.Length, entries)), F.Drawing(shapes), null, pictures);
    }

    internal static byte[] Bytes(DrawingFixture fixture, ImageReference image)
    {
        using Stream stream = fixture.Presentation.Images.Find(image)!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
