// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jpx;

/// <summary>Tests of <see cref="MqDecoder"/> (T31.10.02) with the test sequence of ITU-T T.88 section H.2, and of the encoder that the other tests use.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
public sealed class MqDecoderTests
{
    private const string Decisions = "00020051000000C0035287 2AAAAAAAAA82C02000FCD79EF6BF7FED904F46A3BF";
    private const string Encoded = "84C73BFCE1A1430402200000410DBB86F4317FFF88FF37471ADB6ADFFFAC";

    private static int[] Bits(string hex)
    {
        return [.. Convert.FromHexString(hex.Replace(" ", string.Empty, StringComparison.Ordinal)).SelectMany(static b => Enumerable.Range(0, 8).Select(i => (b >> (7 - i)) & 1))];
    }

    [TestMethod]
    public void Decode_SequenceOfTheStandard()
    {
        var decoder = new MqDecoder(Convert.FromHexString(Encoded));
        byte context = 0;
        int[] expected = Bits(Decisions);

        List<int> actual = [];
        foreach (int _ in expected)
        {
            actual.Add(decoder.Decode(ref context));
        }

        Assert.AreSequenceEqual(expected, actual);
    }

    [TestMethod]
    public void Encoder_SequenceOfTheStandard()
    {
        var encoder = new MqEncoder();
        var context = new MqContext();
        foreach (int bit in Bits(Decisions))
        {
            encoder.Encode(context, bit);
        }

        Assert.AreEqual(Encoded, Convert.ToHexString(encoder.Finish()));
    }

    [TestMethod]
    public void Decode_PastTheEnd_GoesOn()
    {
        foreach (byte[] data in new byte[][] { [], [0xFF], [0xFF, 0x00], [0x12] })
        {
            var decoder = new MqDecoder(data);
            byte context = MqDecoder.Context(46);
            for (int i = 0; i < 1000; i++)
            {
                Assert.IsInRange(0, 1, decoder.Decode(ref context));
            }
        }
    }
}
