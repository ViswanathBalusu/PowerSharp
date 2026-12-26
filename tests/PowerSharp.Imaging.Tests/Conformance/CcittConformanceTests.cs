// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Conformance;

/// <summary>
/// The CCITT streams of <c>tests/fixtures/imaging/ccitt/manifest.json</c> (T14.26.04, TR-IMG-025): every combination of the parameters of the filter of a PDF
/// file, written by Ghostscript, and TIFF files of libtiff in both fill orders. The pictures are known without a decoder: <c>generate.py</c> beside
/// the manifest computes them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-025")]
public sealed class CcittConformanceTests
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<Manifest> s_manifest = new(Load);

    public static IEnumerable<object[]> Streams => Enumerable.Range(0, s_manifest.Value.Streams.Length).Select(static index => new object[] { index, s_manifest.Value.Streams[index].ToString() });

    public static IEnumerable<object[]> TiffFiles => s_manifest.Value.Tiff.Select(static file => new object[] { file.Picture, file.Compression, file.FillOrder });

    [TestMethod]
    public void TheCorpus_HasEveryCombinationOfTheParameters()
    {
        var found = s_manifest.Value.Streams.Where(static stream => stream.Picture == "shapes")
            .Select(static stream => (stream.K, stream.EncodedByteAlign, stream.EndOfLine, stream.EndOfBlock, stream.BlackIs1)).ToHashSet();

        Assert.HasCount(4 * 16, found);
        Assert.IsTrue(new[] { -1, 0, 1, 4 }.All(k => found.Count(item => item.K == k) == 16));
    }

    [TestMethod]
    [DynamicData(nameof(Streams))]
    public void Decode_GivesThePicture_WithAndWithoutTheNumberOfRows(int index, string parameters)
    {
        StreamEntry stream = s_manifest.Value.Streams[index];
        Picture picture = Find(stream.Picture);
        byte[] black = Convert.FromBase64String(picture.Black);
        byte[] data = Convert.FromBase64String(stream.Data);

        foreach (int rows in new[] { 0, picture.Rows })
        {
            Bitonal decoded = CcittFax.Decode(data, stream.Parameters(picture.Columns, rows));

            Assert.AreEqual(picture.Rows, decoded.Height, parameters);
            Assert.AreEqual(0, decoded.DamagedRows, parameters);
            CollectionAssert.AreEqual(black, decoded.Rows.ToArray(), parameters);

            byte[] samples = new byte[black.Length];
            decoded.CopyRows(samples, stream.BlackIs1);
            Assert.AreEqual(stream.BlackIs1 ? black[^1] : (byte)(~black[^1] & (0xFF << (-picture.Columns & 7))), samples[^1], parameters);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Streams))]
    public void Encode_WithTheSameParameters_DecodesToThePicture(int index, string parameters)
    {
        StreamEntry stream = s_manifest.Value.Streams[index];
        Picture picture = Find(stream.Picture);
        byte[] black = Convert.FromBase64String(picture.Black);
        CcittFaxParameters settings = stream.Parameters(picture.Columns, picture.Rows);

        byte[] encoded = CcittEncoder.Encode(black, picture.Rows, new CcittDecoderOptions(settings.K, settings.Columns, settings.Rows, settings.EncodedByteAlign, settings.EndOfLine, settings.EndOfBlock));

        CollectionAssert.AreEqual(black, CcittFax.Decode(encoded, settings).Rows.ToArray(), parameters);
        CollectionAssert.AreEqual(black, CcittFax.Decode(encoded, settings with { Rows = 0 }).Rows.ToArray(), parameters);
    }

    [TestMethod]
    [DynamicData(nameof(TiffFiles))]
    public void TiffFile_GivesThePicture(string name, string compression, string fillOrder)
    {
        Picture picture = Find(name);
        byte[] black = Convert.FromBase64String(picture.Black);
        TiffEntry file = s_manifest.Value.Tiff.Single(entry => entry.Picture == name && entry.Compression == compression && entry.FillOrder == fillOrder);

        using var image = RasterImage.Decode(Convert.FromBase64String(file.Data), new DecodeOptions { PreferredFormat = PixelFormat.Gray8 });

        Assert.AreEqual((picture.Columns, picture.Rows, PixelFormat.Gray8), (image.Width, image.Height, image.PixelFormat));
        int stride = (picture.Columns + 7) / 8;
        for (int y = 0; y < picture.Rows; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < picture.Columns; x++)
            {
                bool dark = (black[(y * stride) + (x >> 3)] & (0x80 >> (x & 7))) != 0;
                Assert.AreEqual(dark ? (byte)0 : (byte)255, row[x], $"{name}, {compression}, {fillOrder}: {x}, {y}");
            }
        }
    }

    private static Picture Find(string name)
    {
        return s_manifest.Value.Pictures.Single(picture => picture.Name == name);
    }

    private static Manifest Load()
    {
        string path = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "fixtures", "imaging", "ccitt", "manifest.json");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path), s_json)!;
    }

    private sealed record Manifest(Picture[] Pictures, StreamEntry[] Streams, TiffEntry[] Tiff);

    private sealed record Picture(string Name, int Columns, int Rows, string Black);

    private sealed record StreamEntry(string Picture, int K, bool EncodedByteAlign, bool EndOfLine, bool EndOfBlock, bool BlackIs1, string Data)
    {
        public CcittFaxParameters Parameters(int columns, int rows)
        {
            return new CcittFaxParameters(K, columns, rows, EncodedByteAlign, BlackIs1, EndOfBlock, EndOfLine);
        }

        public override string ToString()
        {
            return $"{Picture} K={K} align={EncodedByteAlign} eol={EndOfLine} eob={EndOfBlock} black={BlackIs1}";
        }
    }

    private sealed record TiffEntry(string Picture, string Compression, string FillOrder, string Data);
}
