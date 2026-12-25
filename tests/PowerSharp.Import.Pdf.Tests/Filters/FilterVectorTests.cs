// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Import.Pdf.Tests.Filters;

/// <summary>Every stream filter over the vectors of corpus/pdf/filters/manifest.json, which come from public standards and from encoders that are not PowerSharp's (T31.04.08, TR-IMP-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-003")]
public sealed class FilterVectorTests
{
    private static readonly Lazy<Dictionary<string, Vector>> s_vectors = new(Load);

    public static IEnumerable<string> Vectors()
    {
        return s_vectors.Value.Keys;
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void Decode_GivesTheDataOfTheVector(string id)
    {
        Vector vector = s_vectors.Value[id];
        var context = new FilterTestContext();
        string dictionary = $"<< /Filter /{vector.Filter} /DecodeParms << {vector.Parameters} >> >>";
        byte[] actual;
        if (vector.Filter is "JPXDecode" or "JBIG2Decode")
        {
            PdfDecodedData input = context.Pipeline.DecodeImageData(context.Dictionary(dictionary), vector.Encoded);
            PdfImageSamples? samples = context.Pipeline.DecodeSamples(input, context.Dictionary("<< >>"));
            Assert.IsNotNull(samples);
            actual = samples.Data.ToArray();
        }
        else
        {
            PdfDecodedData result = context.Decode(dictionary, vector.Encoded);
            Assert.AreEqual(PdfDecodeStatus.Complete, result.Status);
            actual = result.Data.ToArray();
        }

        foreach (string code in (string[])["PS3105", "PS3106", "PS3119"])
        {
            Assert.AreEqual(0, context.Count(code), code);
        }

        if (vector.Tolerance == 0)
        {
            Assert.AreEqual(Convert.ToHexString(vector.Decoded), Convert.ToHexString(actual));
            return;
        }

        Assert.HasCount(vector.Decoded.Length, actual);
        Assert.IsLessThanOrEqualTo(vector.Tolerance, vector.Decoded.Zip(actual, static (expected, sample) => Math.Abs(expected - sample)).Max());
    }

    // Crypt is left out: its only form without a security handler is Identity, which CryptFilterTests has.
    [TestMethod]
    public void TheVectors_CoverEveryFilterPredictorAndCodingOfAFax()
    {
        Vector[] vectors = [.. s_vectors.Value.Values];
        string[] filters = ["ASCII85Decode", "ASCIIHexDecode", "CCITTFaxDecode", "DCTDecode", "FlateDecode", "JBIG2Decode", "JPXDecode", "LZWDecode", "RunLengthDecode"];

        Assert.AreSequenceEqual(filters, [.. vectors.Select(static vector => vector.Filter).Distinct().Order(StringComparer.Ordinal)]);
        Assert.IsTrue(vectors.Any(static vector => vector.Parameters.StartsWith("/Predictor 2 ", StringComparison.Ordinal)), "TIFF predictor 2");
        Assert.AreSequenceEqual(new byte[] { 0, 1, 2, 3, 4 }, [.. vectors.Where(static vector => vector.Filter == "FlateDecode" && vector.Parameters.StartsWith("/Predictor 1", StringComparison.Ordinal)).SelectMany(PngRowTypes).Distinct().Order()]);
        foreach (string coding in (string[])["/K -1 ", "/K 0 ", "/K 4 "])
        {
            Assert.IsTrue(vectors.Any(vector => vector.Filter == "CCITTFaxDecode" && vector.Parameters.StartsWith(coding, StringComparison.Ordinal)), coding);
        }

        Assert.IsTrue(vectors.All(static vector => vector.License.Length > 0 && vector.Origin.Length > 0));
    }

    private static IEnumerable<byte> PngRowTypes(Vector vector)
    {
        using var zlib = new ZLibStream(new MemoryStream(vector.Encoded), CompressionMode.Decompress);
        using var data = new MemoryStream();
        zlib.CopyTo(data);
        int row = (32 * (vector.Parameters.Contains("/Colors 3", StringComparison.Ordinal) ? 3 : 1)) + 1;
        return data.ToArray().Where((_, i) => i % row == 0);
    }

    private static Dictionary<string, Vector> Load()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "pdf", "filters", "manifest.json")));
        return manifest.RootElement.GetProperty("vectors").EnumerateArray().ToDictionary(
            static vector => vector.GetProperty("id").GetString()!,
            static vector => new Vector(
                vector.GetProperty("filter").GetString()!,
                Text(vector, "parameters"),
                Text(vector, "source") + Text(vector, "encoder"),
                Text(vector, "license"),
                vector.TryGetProperty("tolerance", out JsonElement tolerance) ? tolerance.GetInt32() : 0,
                vector.GetProperty("encoded").GetBytesFromBase64(),
                vector.GetProperty("decoded").GetBytesFromBase64()),
            StringComparer.Ordinal);
    }

    private static string Text(JsonElement vector, string name)
    {
        return vector.TryGetProperty(name, out JsonElement value) ? value.GetString()! : string.Empty;
    }

    private sealed record Vector(string Filter, string Parameters, string Origin, string License, int Tolerance, byte[] Encoded, byte[] Decoded);
}
