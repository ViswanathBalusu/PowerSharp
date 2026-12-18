// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Color;

/// <summary>
/// Tests of the ICCBased and Indexed color spaces (T27.04.02, spec 27 FR-PDF-082, FR-PDF-083, FR-PDF-085, FR-PDF-086): the objects of a
/// profile or palette are written once however often it is asked for, <c>/N</c> and <c>/Alternate</c> follow the component count, and a profile
/// that fails the checks is dropped with <c>PS2709</c>. The test profiles are assembled here byte by byte from ICC.1 (header, tag table, 20-byte
/// <c>XYZ </c> tags), and the written objects are read back with regular expressions and the framework's inflater, so that no expected value
/// comes from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorSpaceRegistryTests
{
    private const int TagDataLength = 20;

    private static readonly string[] s_rgbTags = ["rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"];

    // A profile of ICC.1: the 128-byte header, the tag count, the table of (signature, offset, size) and one 20-byte XYZ element per tag.
    private static byte[] BuildProfile(
        string dataSpace = "RGB ",
        string[]? tags = null,
        string profileClass = "mntr",
        string connection = "XYZ ",
        byte majorVersion = 2,
        uint intent = 0,
        int trailing = 0)
    {
        tags ??= s_rgbTags;
        int tableLength = 4 + (tags.Length * 12);
        int total = 128 + tableLength + (tags.Length * TagDataLength);
        byte[] bytes = new byte[total + trailing];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)total);
        bytes[8] = majorVersion;
        bytes[9] = 0x10;
        Encoding.ASCII.GetBytes(profileClass, bytes.AsSpan(12, 4));
        Encoding.ASCII.GetBytes(dataSpace, bytes.AsSpan(16, 4));
        Encoding.ASCII.GetBytes(connection, bytes.AsSpan(20, 4));
        Encoding.ASCII.GetBytes("acsp", bytes.AsSpan(36, 4));
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(64), intent);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(128), (uint)tags.Length);
        for (int index = 0; index < tags.Length; index++)
        {
            int entry = 132 + (index * 12);
            int offset = 128 + tableLength + (index * TagDataLength);
            Encoding.ASCII.GetBytes(tags[index], bytes.AsSpan(entry, 4));
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(entry + 4), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(entry + 8), TagDataLength);
            Encoding.ASCII.GetBytes("XYZ ", bytes.AsSpan(offset, 4));
            bytes[offset + 8 + index] = (byte)(index + 1);
        }

        return bytes;
    }

    private static byte[] GrayProfile()
    {
        return BuildProfile("GRAY", ["kTRC"]);
    }

    private static byte[] CmykProfile()
    {
        return BuildProfile("CMYK", ["A2B0"], "prtr", "Lab ");
    }

    private static byte[] Inflate(byte[] zlib)
    {
        using MemoryStream source = new(zlib);
        using ZLibStream stream = new(source, CompressionMode.Decompress);
        using MemoryStream result = new();
        stream.CopyTo(result);
        return result.ToArray();
    }

    private static string Flat(string text)
    {
        return Regex.Replace(Regex.Replace(text, @"\s+", " ").Trim(), @" ?([\[\]<>/]) ?", "$1");
    }

    // The text between "n 0 obj" and "endobj" of a non-stream object, or the dictionary and the data of a stream object.
    private static (string Dictionary, byte[] Data) ReadObject(byte[] file, int number)
    {
        string text = Encoding.Latin1.GetString(file);
        Match header = Regex.Match(text, @"(?:^|\n)" + number + @" 0 obj\n");
        Assert.IsTrue(header.Success, "Object " + number + " was not written.");
        int bodyStart = header.Index + header.Length;
        int streamAt = text.IndexOf("\nstream\n", bodyStart, StringComparison.Ordinal);
        int endAt = text.IndexOf("\nendobj\n", bodyStart, StringComparison.Ordinal);
        if (streamAt < 0 || streamAt > endAt)
        {
            return (text[bodyStart..endAt], []);
        }

        string dictionary = text[bodyStart..streamAt];
        int length = int.Parse(Regex.Match(dictionary, @"/Length (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        int dataStart = streamAt + "\nstream\n".Length;
        return (dictionary, file[dataStart..(dataStart + length)]);
    }

    private static int ObjectCount(byte[] file)
    {
        return Regex.Count(Encoding.Latin1.GetString(file), @"(?:^|\n)\d+ 0 obj\n");
    }

    private sealed class Harness : IDisposable
    {
        private readonly MemoryStream _memory = new();
        private readonly CountingOutput _output;
        private readonly PdfStreamWriter _streams;

        public Harness(bool report = true, PdfStreamFilter lookupFilter = PdfStreamFilter.Flate, int maxProfileBytes = ColorSpaceRegistry.DefaultMaxProfileBytes)
        {
            _output = new CountingOutput(_memory);
            Objects = new PdfObjectWriter(_output);
            _streams = new PdfStreamWriter(Objects);
            Sink = new CollectingDiagnosticsSink();
            Registry = new ColorSpaceRegistry(Objects, _streams, report ? new DiagnosticsReporter(Sink) : null, lookupFilter, maxProfileBytes);
        }

        public PdfObjectWriter Objects { get; }

        public CollectingDiagnosticsSink Sink { get; }

        public ColorSpaceRegistry Registry { get; }

        public byte[] Bytes()
        {
            _output.Flush();
            return _memory.ToArray();
        }

        public void Dispose()
        {
            _streams.Dispose();
            _output.Dispose();
        }
    }

    [TestMethod]
    public void RgbProfileIsWrittenAsICCBasedStreamAndArray()
    {
        byte[] profile = SrgbBytes();
        using Harness harness = new();

        PdfColorSpace space = harness.Registry.GetIccBased(profile, 3);

        // The array is numbered first (3) and refers to the stream (4).
        Assert.AreEqual(new PdfColorSpace(PdfColorSpaceKind.IccBased, 3, 3, 4), space);
        byte[] file = harness.Bytes();
        (string dictionary, byte[] data) = ReadObject(file, 4);
        StringAssert.Matches(Flat(dictionary), new Regex(@"^<</N 3/Alternate/DeviceRGB/Filter/FlateDecode/Length \d+>>$"));
        CollectionAssert.AreEqual(profile, Inflate(data));
        StringAssert.Matches(Flat(ReadObject(file, 3).Dictionary), new Regex(@"^\[/ICCBased 4 0 R\]$"));
        Assert.AreEqual(2, ObjectCount(file));
        Assert.AreEqual(1, harness.Registry.IccProfileCount);
        Assert.AreEqual(0, harness.Sink.Count);
    }

    [TestMethod]
    public void ComponentCountSelectsNAndAlternate()
    {
        (byte[] Profile, int Count, string Alternate)[] cases =
        [
            (GrayProfile(), 1, "DeviceGray"),
            (BuildProfile(), 3, "DeviceRGB"),
            (CmykProfile(), 4, "DeviceCMYK"),
        ];
        foreach ((byte[] profile, int count, string alternate) in cases)
        {
            using Harness harness = new();

            PdfColorSpace space = harness.Registry.GetIccBased(profile, count);

            Assert.AreEqual(PdfColorSpaceKind.IccBased, space.Kind);
            Assert.AreEqual(count, space.ComponentCount);
            (string dictionary, byte[] data) = ReadObject(harness.Bytes(), space.DataObjectNumber);
            StringAssert.Matches(Flat(dictionary), new Regex("^<</N " + count + "/Alternate/" + alternate + @"/Filter/FlateDecode/Length \d+>>$"));
            CollectionAssert.AreEqual(profile, Inflate(data));
        }
    }

    [TestMethod]
    public void EqualProfilesShareTheirObjects()
    {
        using Harness harness = new();
        byte[] first = BuildProfile();
        byte[] copy = [.. first];
        byte[] other = BuildProfile(tags: [.. s_rgbTags, "wtpt"]);

        PdfColorSpace a = harness.Registry.GetIccBased(first, 3);
        PdfColorSpace b = harness.Registry.GetIccBased(copy, 3);
        PdfColorSpace c = harness.Registry.GetIccBased(other, 3);
        PdfColorSpace d = harness.Registry.GetIccBased(first, 3);

        Assert.AreEqual(a, b);
        Assert.AreEqual(a, d);
        Assert.AreNotEqual(a, c);
        Assert.AreNotEqual(a.DataObjectNumber, c.DataObjectNumber);
        Assert.AreEqual(2, harness.Registry.IccProfileCount);
        Assert.AreEqual(4, ObjectCount(harness.Bytes()));
    }

    [TestMethod]
    public void BytesBeyondTheDeclaredSizeAreNotWritten()
    {
        using Harness harness = new();
        byte[] exact = BuildProfile();
        byte[] padded = BuildProfile(trailing: 11);

        PdfColorSpace space = harness.Registry.GetIccBased(padded, 3);

        Assert.AreEqual(PdfColorSpaceKind.IccBased, space.Kind);
        CollectionAssert.AreEqual(exact, Inflate(ReadObject(harness.Bytes(), space.DataObjectNumber).Data));
        Assert.AreEqual(0, harness.Sink.Count);
    }

    [TestMethod]
    public void TheGeneratedSrgbProfileIsAccepted()
    {
        using Harness harness = new();

        PdfColorSpace space = harness.Registry.GetIccBased(SrgbBytes(), 3);

        Assert.AreEqual(PdfColorSpaceKind.IccBased, space.Kind);
        Assert.AreEqual(0, harness.Sink.Count);
    }

    private static byte[] SrgbBytes()
    {
        return SrgbProfileGenerator.Profile.ToArray();
    }

    public static IEnumerable<object[]> InvalidProfiles()
    {
        static object[] Case(string name, byte[] profile)
        {
            return [name, profile];
        }

        yield return Case("empty", []);
        yield return Case("shorter than the header", BuildProfile()[..100]);
        yield return Case("shorter than the declared size", BuildProfile()[..^1]);
        yield return Case("declared size below the tag table start", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile, 64)));
        yield return Case("no acsp", Mutate(profile => profile[38] = (byte)'x'));
        yield return Case("version 3", BuildProfile(majorVersion: 3));
        yield return Case("device link class", BuildProfile(profileClass: "link"));
        yield return Case("abstract class", BuildProfile(profileClass: "abst"));
        yield return Case("Lab data space", BuildProfile("Lab ", s_rgbTags));
        yield return Case("connection space RGB", BuildProfile(connection: "RGB "));
        yield return Case("rendering intent 4", BuildProfile(intent: 4));
        yield return Case("no tags", BuildProfile(tags: []));
        yield return Case("tag count beyond the profile", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(128), 100000)));
        yield return Case("tag behind the end", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(132 + 8), 1000)));
        yield return Case("tag offset inside the table", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(132 + 4), 130)));
        yield return Case("tag offset overflowing 32 bits", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(132 + 4), uint.MaxValue)));
        yield return Case("tag smaller than 8 bytes", Mutate(profile => BinaryPrimitives.WriteUInt32BigEndian(profile.AsSpan(132 + 8), 7)));
        yield return Case("RGB without a curve", BuildProfile(tags: ["rXYZ", "gXYZ", "bXYZ", "rTRC", "gTRC"]));
        yield return Case("RGB without a colorant", BuildProfile(tags: ["gXYZ", "bXYZ", "rTRC", "gTRC", "bTRC"]));
    }

    private static byte[] Mutate(Action<byte[]> change)
    {
        byte[] profile = BuildProfile();
        change(profile);
        return profile;
    }

    [TestMethod]
    [DynamicData(nameof(InvalidProfiles))]
    public void InvalidProfileIsDroppedWithPS2709(string name, byte[] profile)
    {
        using Harness harness = new();

        PdfColorSpace space = harness.Registry.GetIccBased(profile, 3, new DiagnosticLocation(PageIndex: 4));

        Assert.AreEqual(PdfColorSpace.DeviceRgb, space, name);
        Assert.AreEqual(0, ObjectCount(harness.Bytes()), name);
        Assert.AreEqual(0, harness.Registry.IccProfileCount, name);
        Diagnostic reported = harness.Sink.Diagnostics.Single();
        Assert.AreEqual("PS2709", reported.Code.ToString(), name);
        Assert.AreEqual(DiagnosticSeverity.Warning, reported.Severity, name);
        Assert.AreEqual(4, reported.Location?.PageIndex, name);
    }

    [TestMethod]
    public void InvalidProfileGivesTheDeviceSpaceOfTheComponentCount()
    {
        byte[] broken = BuildProfile(majorVersion: 9);
        using Harness harness = new();

        Assert.AreEqual(PdfColorSpace.DeviceGray, harness.Registry.GetIccBased(broken, 1));
        Assert.AreEqual(PdfColorSpace.DeviceRgb, harness.Registry.GetIccBased(broken, 3));
        Assert.AreEqual(PdfColorSpace.DeviceCmyk, harness.Registry.GetIccBased(broken, 4));
        Assert.AreEqual(3, harness.Registry.DroppedProfileCount);
    }

    [TestMethod]
    public void ARepeatedDropIsReportedOnce()
    {
        byte[] broken = BuildProfile(profileClass: "link");
        using Harness harness = new();

        for (int index = 0; index < 5; index++)
        {
            Assert.AreEqual(PdfColorSpace.DeviceRgb, harness.Registry.GetIccBased(broken, 3));
        }

        Assert.AreEqual(1, harness.Sink.Count);
        Assert.AreEqual(1, harness.Registry.DroppedProfileCount);
    }

    [TestMethod]
    public void ProfileWithAnotherComponentCountIsDroppedWithoutBeingWritten()
    {
        byte[] gray = GrayProfile();
        using Harness harness = new();

        Assert.AreEqual(PdfColorSpace.DeviceRgb, harness.Registry.GetIccBased(gray, 3));
        Assert.AreEqual(0, ObjectCount(harness.Bytes()));
        Assert.AreEqual("PS2709", harness.Sink.Diagnostics.Single().Code.ToString());

        // The same profile is fine for a gray image.
        PdfColorSpace space = harness.Registry.GetIccBased(gray, 1);
        Assert.AreEqual(PdfColorSpaceKind.IccBased, space.Kind);
        Assert.AreEqual(2, ObjectCount(harness.Bytes()));
    }

    [TestMethod]
    public void ProfileAboveTheLimitIsDropped()
    {
        byte[] profile = BuildProfile();
        using Harness harness = new(maxProfileBytes: profile.Length - 1);

        Assert.AreEqual(PdfColorSpace.DeviceRgb, harness.Registry.GetIccBased(profile, 3));
        Assert.AreEqual("PS2709", harness.Sink.Diagnostics.Single().Code.ToString());

        using Harness exact = new(maxProfileBytes: profile.Length);
        Assert.AreEqual(PdfColorSpaceKind.IccBased, exact.Registry.GetIccBased(profile, 3).Kind);
    }

    [TestMethod]
    public void DroppingWithoutAReporterStillFallsBack()
    {
        using Harness harness = new(report: false);

        Assert.AreEqual(PdfColorSpace.DeviceCmyk, harness.Registry.GetIccBased([1, 2, 3], 4));
        Assert.AreEqual(1, harness.Registry.DroppedProfileCount);
        Assert.AreEqual(0, harness.Sink.Count);
    }

    [TestMethod]
    public void ComponentCountOtherThanOneThreeOrFourIsRejected()
    {
        using Harness harness = new();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => harness.Registry.GetIccBased(BuildProfile(), 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfColorSpace.ForComponents(0));
    }

    [TestMethod]
    public void PaletteIsWrittenAsIndexedWithALookupStream()
    {
        byte[] palette = [255, 0, 0, 0, 255, 0, 1, 2, 3];
        using Harness harness = new();

        PdfColorSpace space = harness.Registry.GetIndexedRgb(palette);

        Assert.AreEqual(new PdfColorSpace(PdfColorSpaceKind.Indexed, 1, 3, 4), space);
        byte[] file = harness.Bytes();
        StringAssert.Matches(Flat(ReadObject(file, 3).Dictionary), new Regex(@"^\[/Indexed/DeviceRGB 2 4 0 R\]$"));
        (string dictionary, byte[] data) = ReadObject(file, 4);
        StringAssert.Matches(Flat(dictionary), new Regex(@"^<</Filter/FlateDecode/Length \d+>>$"));
        CollectionAssert.AreEqual(palette, Inflate(data));
        Assert.AreEqual(1, harness.Registry.IndexedCount);
    }

    [TestMethod]
    public void LookupWithoutAFilterIsWrittenAsGiven()
    {
        byte[] palette = [9, 8, 7];
        using Harness harness = new(lookupFilter: PdfStreamFilter.None);

        PdfColorSpace space = harness.Registry.GetIndexedRgb(palette);

        (string dictionary, byte[] data) = ReadObject(harness.Bytes(), space.DataObjectNumber);
        StringAssert.Matches(Flat(dictionary), new Regex(@"^<</Length 3>>$"));
        CollectionAssert.AreEqual(palette, data);
    }

    [TestMethod]
    public void EqualPalettesShareTheirObjects()
    {
        using Harness harness = new();

        PdfColorSpace a = harness.Registry.GetIndexedRgb([1, 2, 3, 4, 5, 6]);
        PdfColorSpace b = harness.Registry.GetIndexedRgb([1, 2, 3, 4, 5, 6]);
        PdfColorSpace c = harness.Registry.GetIndexedRgb([1, 2, 3, 4, 5, 7]);
        PdfColorSpace d = harness.Registry.GetIndexed(PdfColorSpace.DeviceGray, [1, 2, 3, 4, 5, 6]);

        Assert.AreEqual(a, b);
        Assert.AreNotEqual(a, c);
        Assert.AreNotEqual(a.ObjectNumber, d.ObjectNumber);
        Assert.AreEqual(3, harness.Registry.IndexedCount);
        Assert.AreEqual(6, ObjectCount(harness.Bytes()));
    }

    [TestMethod]
    public void IndexedCanBeBuiltOverAnICCBasedSpace()
    {
        using Harness harness = new();
        PdfColorSpace icc = harness.Registry.GetIccBased(GrayProfile(), 1);

        PdfColorSpace space = harness.Registry.GetIndexed(icc, [0, 128, 255]);

        string array = Regex.Replace(ReadObject(harness.Bytes(), space.ObjectNumber).Dictionary, @"\s+", string.Empty);
        Assert.AreEqual("[/Indexed[/ICCBased" + icc.DataObjectNumber + "0R]2" + space.DataObjectNumber + "0R]", array);
    }

    [TestMethod]
    public void IndexedLimitsAreEnforced()
    {
        using Harness harness = new();

        PdfColorSpace full = harness.Registry.GetIndexedRgb(new byte[256 * 3]);
        StringAssert.Matches(Flat(ReadObject(harness.Bytes(), full.ObjectNumber).Dictionary), new Regex(@"^\[/Indexed/DeviceRGB 255 \d+ 0 R\]$"));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => harness.Registry.GetIndexedRgb(new byte[257 * 3]));
        Assert.ThrowsExactly<ArgumentException>(() => harness.Registry.GetIndexedRgb(new byte[7]));
        Assert.ThrowsExactly<ArgumentException>(() => harness.Registry.GetIndexedRgb([]));
        Assert.ThrowsExactly<ArgumentException>(() => harness.Registry.GetIndexed(full, [0]));
        Assert.ThrowsExactly<ArgumentException>(() => harness.Registry.GetIndexed(default, [0]));
    }

    [TestMethod]
    public void ColorSpacesAreListedInTheResourcesOnce()
    {
        using Harness harness = new();
        PdfColorSpace icc = harness.Registry.GetIccBased(BuildProfile(), 3);
        PdfColorSpace indexed = harness.Registry.GetIndexedRgb([1, 2, 3]);
        PdfResourceScope scope = new();

        Assert.AreEqual("DeviceRGB", PdfColorSpace.DeviceRgb.GetResourceName(scope));
        Assert.AreEqual("DeviceGray", PdfColorSpace.DeviceGray.GetResourceName(scope));
        Assert.AreEqual("DeviceCMYK", PdfColorSpace.DeviceCmyk.GetResourceName(scope));
        Assert.IsTrue(scope.IsEmpty);

        Assert.AreEqual("CS1", icc.GetResourceName(scope));
        Assert.AreEqual("CS2", indexed.GetResourceName(scope));
        Assert.AreEqual("CS1", icc.GetResourceName(scope));
        Assert.AreEqual(2, scope.GetCount(PdfResourceKind.ColorSpace));

        ArrayBufferWriter<byte> buffer = new();
        scope.Write(new PdfValueWriter(buffer));
        string written = Regex.Replace(Encoding.ASCII.GetString(buffer.WrittenSpan), @"\s+", string.Empty);
        Assert.AreEqual("<</ColorSpace<</CS1" + icc.ObjectNumber + "0R/CS2" + indexed.ObjectNumber + "0R>>>>", written);
    }

    [TestMethod]
    public void ValueOfAnImageColorSpaceIsANameOrAReference()
    {
        using Harness harness = new();
        PdfColorSpace icc = harness.Registry.GetIccBased(GrayProfile(), 1);

        Assert.AreEqual("/DeviceGray", ValueText(PdfColorSpace.DeviceGray));
        Assert.AreEqual("/DeviceRGB", ValueText(PdfColorSpace.DeviceRgb));
        Assert.AreEqual("/DeviceCMYK", ValueText(PdfColorSpace.DeviceCmyk));
        Assert.AreEqual(icc.ObjectNumber + "0R", ValueText(icc));
    }

    private static string ValueText(PdfColorSpace space)
    {
        ArrayBufferWriter<byte> buffer = new();
        space.WriteValue(new PdfValueWriter(buffer));
        return Regex.Replace(Encoding.ASCII.GetString(buffer.WrittenSpan), @"\s+", string.Empty);
    }

    [TestMethod]
    public void NothingIsWrittenWhileAnotherObjectIsOpen()
    {
        using Harness harness = new();
        int number = harness.Objects.AllocateObjectNumber();
        _ = harness.Objects.BeginObject(number);
        int before = harness.Objects.ObjectCount;

        Assert.ThrowsExactly<InvalidOperationException>(() => harness.Registry.GetIccBased(BuildProfile(), 3));
        Assert.ThrowsExactly<InvalidOperationException>(() => harness.Registry.GetIndexedRgb([1, 2, 3]));

        Assert.AreEqual(before, harness.Objects.ObjectCount);
    }

    [TestMethod]
    public void TheOutputIsDeterministic()
    {
        byte[] Run()
        {
            using Harness harness = new();
            _ = harness.Registry.GetIccBased(BuildProfile(), 3);
            _ = harness.Registry.GetIndexedRgb([5, 6, 7, 8, 9, 10]);
            _ = harness.Registry.GetIccBased(GrayProfile(), 1);
            return harness.Bytes();
        }

        CollectionAssert.AreEqual(Run(), Run());
    }
}
