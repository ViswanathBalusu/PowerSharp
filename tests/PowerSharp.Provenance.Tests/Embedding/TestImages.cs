// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Embedding;

/// <summary>Images of the library's own encoders, and what the tests read out of a store.</summary>
internal static class TestImages
{
    public static byte[] Png { get; } = Encode(new PngEncoderOptions());

    public static byte[] Jpeg { get; } = Encode(new JpegEncoderOptions());

    /// <summary>Gives the pixels of an image as the decoder sees them.</summary>
    public static byte[] Pixels(ReadOnlySpan<byte> file)
    {
        using var image = RasterImage.Decode(file);
        var pixels = new List<byte>();
        for (int y = 0; y < image.Height; y++)
        {
            pixels.AddRange(image.GetRowSpan(y));
        }

        return [.. pixels];
    }

    /// <summary>Gives the content of an assertion of the active manifest.</summary>
    public static CborValue Assertion(ReadOnlyMemory<byte> store, string label)
    {
        JumbfBox active = JumbfReader.ReadSingle(store).Children[^1];
        Assert.IsTrue(active.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsTrue(assertions.TryGetChildByLabel(label, out JumbfBox box), label);
        return CborCodec.Decode(box.Children[0].Payload);
    }

    public static string Text(CborValue map, string key)
    {
        Assert.IsTrue(map.TryGetValue(key, out CborValue? value), key);
        return value.TextValue;
    }

    /// <summary>Gives the names of the actions of the active manifest.</summary>
    public static string Actions(ReadOnlyMemory<byte> store)
    {
        Assert.IsTrue(Assertion(store, ActionsAssertion.AssertionLabel).TryGetValue("actions", out CborValue? actions));
        return string.Join(',', actions.Items.Select(static action => Text(action, "action")));
    }

    private static byte[] Encode(EncoderOptions options)
    {
        using var image = RasterImage.Create(24, 16, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = x % 4 == 3 ? (byte)255 : (byte)((x * 3) + (y * 11));
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, options);
        return output.ToArray();
    }
}
