// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Imaging.Processing;
using PowerSharp.Imaging.Tests.Codecs.Jpeg;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Concurrency;

/// <summary>Codecs on many threads at once (T14.28.04): they have no state, so every result is that of one thread.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-IMG-012")]
public sealed class ParallelDecodeTests
{
    private const int Threads = 16;
    private const int Rounds = 4;

    [TestMethod]
    public void DecodeProcessAndEncode_OnSixteenThreads_GivesTheSequentialResults()
    {
        byte[][] files = Files();
        string[] expected = [.. files.Select(Work)];

        // All threads start together, each with another file, and go through all of them.
        using var start = new Barrier(Threads);
        string[][] actual = new string[Threads][];
        var failures = new Exception?[Threads];
        Thread[] threads = [.. Enumerable.Range(0, Threads).Select(index => new Thread(() =>
        {
            try
            {
                start.SignalAndWait();
                string[] results = new string[files.Length];
                for (int i = 0; i < files.Length * Rounds; i++)
                {
                    int at = (index + i) % files.Length;
                    string result = Work(files[at]);
                    results[at] = results[at] is null || results[at] == result ? result : "the rounds differ";
                }

                actual[index] = results;
            }
            catch (Exception exception)
            {
                failures[index] = exception;
            }
        }))];
        foreach (Thread thread in threads)
        {
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.IsTrue(failures.All(static failure => failure is null), failures.FirstOrDefault(static failure => failure is not null)?.ToString());
        foreach (string[] results in actual)
        {
            CollectionAssert.AreEqual(expected, results);
        }
    }

    // Decodes a file, resizes it, encodes it in every format, and gives a hash of all of that.
    private static string Work(byte[] file)
    {
        using var image = RasterImage.Decode(file, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });
        using RasterImage small = Resampler.Resample(image, Math.Max(1, image.Width / 2), Math.Max(1, image.Height / 2), ResampleFilter.Lanczos3);
        using var output = new MemoryStream();
        for (int y = 0; y < image.Height; y++)
        {
            output.Write(image.GetRowSpan(y)[..(image.Width * 4)]);
        }

        foreach (EncoderOptions options in Formats())
        {
            small.Encode(output, options);
        }

        return Convert.ToHexString(SHA256.HashData(output.ToArray()));
    }

    private static EncoderOptions[] Formats()
    {
        return
        [
            new PngEncoderOptions(),
            new GifEncoderOptions(),
            new BmpEncoderOptions(),
            new TiffEncoderOptions(),
            new WebPEncoderOptions(),
            new WebPEncoderOptions { Lossless = false },
            new JpegEncoderOptions(Quality: 80),
            new JpegEncoderOptions(Quality: 80) { Progressive = true },
        ];
    }

    // One picture per format and size, and the arithmetic-coded files of the fixtures.
    private static byte[][] Files()
    {
        var files = new List<byte[]>();
        foreach (EncoderOptions options in Formats())
        {
            using var image = RasterImage.Create(90 + (files.Count * 7), 70, PixelFormat.Rgb24);
            for (int y = 0; y < image.Height; y++)
            {
                Span<byte> row = image.GetRowSpan(y);
                for (int i = 0; i < image.Width * 3; i++)
                {
                    row[i] = (byte)((i * (2 + files.Count)) + (y * 3) + (i % 3 * 40));
                }
            }

            using var file = new MemoryStream();
            image.Encode(file, options);
            files.Add(file.ToArray());
        }

        files.Add(Convert.FromBase64String(JpegArithmeticFixtures.Arithmetic));
        files.Add(Convert.FromBase64String(JpegArithmeticFixtures.ArithmeticProgressiveRestarts));
        return [.. files];
    }
}
