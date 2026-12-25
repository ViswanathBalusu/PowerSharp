// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>A sheet of reference frames: a picture with a row for each slide and a column for each moment (corpus/animation/frames/manifest.json).</summary>
/// <param name="Deck">The ID of the deck in the corpus.</param>
/// <param name="DeckSha256">Its hash.</param>
/// <param name="Sheet">The ID of the picture in the corpus.</param>
/// <param name="SheetSha256">Its hash.</param>
/// <param name="FirstSlide">The number, from 1, of the slide of the first row.</param>
/// <param name="Rows">The number of rows.</param>
/// <param name="FirstFrame">How much of the effect or the transition the frame 0 shows, in milliseconds.</param>
internal sealed record FrameSheet(string Deck, string DeckSha256, string Sheet, string SheetSha256, int FirstSlide, int Rows, double FirstFrame);

/// <summary>The frames that were taken out of videos that PowerPoint exported (T20.28.01, docs/testing/animation-reference-frames.md).</summary>
internal static class ReferenceFrames
{
    public const int Width = 320;
    public const int Height = 180;

    private static readonly Lock s_gate = new();
    private static readonly Dictionary<string, RgbaImage[,]> s_cut = [];

    /// <summary>The length of each effect and transition of the decks.</summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(1.2);

    // A frame of 1/30 s as a part of the duration.
    private const double OneFrame = 1 / 30.0 / 1.2;

    private const int StepsPerFrame = 8;

    public static string ManifestPath => Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "animation", "frames", "manifest.json");

    public static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
    }

    public static IReadOnlyList<FrameSheet> Sheets()
    {
        using JsonDocument document = ReadManifest();
        return
        [
            .. document.RootElement.GetProperty("sheets").EnumerateArray().Select(static sheet => new FrameSheet(
                sheet.GetProperty("deck").GetString()!,
                sheet.GetProperty("deckSha256").GetString()!,
                sheet.GetProperty("sheet").GetString()!,
                sheet.GetProperty("sheetSha256").GetString()!,
                sheet.GetProperty("firstSlide").GetInt32(),
                sheet.GetProperty("rows").GetInt32(),
                sheet.GetProperty("firstFrameMilliseconds").GetDouble())),
        ];
    }

    /// <summary>Gets how far the effect or the transition is in each column: the video plays 33 ms of the show in each of its frames.</summary>
    /// <remarks>An effect stands still in the frame 0. A transition has already begun in its first frame: the front of a wipe, which moves evenly, is one frame ahead in every frame, and so are all other kinds.</remarks>
    public static double[] Moments(FrameSheet sheet)
    {
        using JsonDocument document = ReadManifest();
        double step = document.RootElement.GetProperty("millisecondsPerFrame").GetDouble();
        return [.. document.RootElement.GetProperty("frames").EnumerateArray().Select(frame => ((frame.GetInt32() * step) + sheet.FirstFrame) / Duration.TotalMilliseconds)];
    }

    /// <summary>Reads a file of the corpus; the test is inconclusive without it.</summary>
    public static byte[] Read(string id)
    {
        CorpusFile? file = Corpus.Default.Files.FirstOrDefault(file => file.Id == id);
        if (file is not { IsCached: true })
        {
            Assert.Inconclusive(id + (file is null ? " is not in the corpus yet." : " is not in the cache; run: " + Corpus.FetchCommand));
        }

        return file.ReadAllBytes();
    }

    /// <summary>Lists parts of the sheets of a kind of deck, each small enough for one test.</summary>
    public static IEnumerable<object[]> Parts(string kind, int rows)
    {
        return Sheets().Where(sheet => sheet.Deck.Contains(kind, StringComparison.Ordinal)).SelectMany(sheet => Enumerable.Range(0, (sheet.Rows + rows - 1) / rows).Select(part => (object[])[sheet.Deck, part * rows, Math.Min(rows, sheet.Rows - (part * rows))]));
    }

    /// <summary>Gets the frames of a sheet, by row and column.</summary>
    public static RgbaImage[,] Frames(FrameSheet sheet, int columns)
    {
        lock (s_gate)
        {
            if (!s_cut.TryGetValue(sheet.Sheet, out RgbaImage[,]? frames))
            {
                s_cut.Add(sheet.Sheet, frames = Cut(sheet, columns));
            }

            return frames;
        }
    }

    private static RgbaImage[,] Cut(FrameSheet sheet, int columns)
    {
        using var picture = RasterImage.Decode(Read(sheet.Sheet));
        Assert.AreEqual((columns * Width, sheet.Rows * Height, PixelFormat.Rgb24), (picture.Width, picture.Height, picture.PixelFormat), sheet.Sheet);
        var frames = new RgbaImage[sheet.Rows, columns];
        for (int row = 0; row < sheet.Rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                frames[row, column] = Crop(picture, column * Width, row * Height);
            }
        }

        return frames;
    }

    /// <summary>Appends the scores of a row to the file that <c>POWERSHARP_FRAME_SCORES</c> names, from which the table of docs/testing/animation-reference-frames.md is made.</summary>
    public static void Record(string sheet, string name, IEnumerable<double> scores, IEnumerable<double>? others = null)
    {
        if (Environment.GetEnvironmentVariable("POWERSHARP_FRAME_SCORES") is { Length: > 0 } path)
        {
            lock (s_gate)
            {
                File.AppendAllText(path, string.Join('\t', [sheet, name, .. scores.Concat(others ?? []).Select(static score => score.ToString("F3", CultureInfo.InvariantCulture))]) + "\n");
            }
        }
    }

    /// <summary>
    /// Compares a frame with what is drawn at its moment. The start of a slide in a video is known to a frame, and a fast front moves half a pixel in a millisecond, so where the score at the moment itself is below <paramref name="enough"/> the best
    /// score of the moments within one frame counts.
    /// </summary>
    public static double Score(RgbaImage frame, double moment, double enough, Func<double, RgbaImage> draw)
    {
        double best = Compare(frame, draw(moment));
        for (int step = 1; step <= StepsPerFrame && best < enough; step++)
        {
            double shift = step * (OneFrame / StepsPerFrame);
            best = Math.Max(best, Math.Max(Compare(frame, draw(moment - shift)), Compare(frame, draw(moment + shift))));
        }

        return best;
    }

    // The structure of a black picture is the noise of the video encoder. There the darkness is compared: 1 less the largest difference of a channel.
    private static double Compare(RgbaImage expected, RgbaImage actual)
    {
        const int Black = 16;
        int brightest = 0;
        int difference = 0;
        for (int i = 0; i < expected.Pixels.Length; i++)
        {
            if (i % 4 != 3)
            {
                brightest = Math.Max(brightest, expected.Pixels[i]);
                difference = Math.Max(difference, Math.Abs(expected.Pixels[i] - actual.Pixels[i]));
            }
        }

        return brightest < Black ? 1 - (difference / 255.0) : Ssim.Compute(expected, actual);
    }

    /// <summary>Draws a list as large as a reference frame, over the background of its page.</summary>
    public static RgbaImage Draw(DisplayList list)
    {
        using RasterImage image = new ManagedRasterBackend().Rasterize(list, new PixelSize(Width, Height), CancellationToken.None);
        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            image.GetRowSpan(y)[..(Width * 4)].CopyTo(pixels.AsSpan(y * Width * 4));
        }

        var drawn = RgbaImage.FromPremultiplied(Width, Height, pixels);
        return Over(drawn, list.Background ?? new ColorF(1, 1, 1, 1));
    }

    private static RgbaImage Over(RgbaImage image, ColorF background)
    {
        float[] below = [background.R * 255, background.G * 255, background.B * 255];
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            float alpha = image.Pixels[i + 3] / 255f;
            for (int channel = 0; channel < 3; channel++)
            {
                image.Pixels[i + channel] = (byte)MathF.Round((image.Pixels[i + channel] * alpha) + (below[channel] * (1 - alpha)));
            }

            image.Pixels[i + 3] = byte.MaxValue;
        }

        return image;
    }

    private static RgbaImage Crop(RasterImage picture, int left, int top)
    {
        byte[] pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        {
            ReadOnlySpan<byte> row = picture.GetRowSpan(top + y);
            for (int x = 0; x < Width; x++)
            {
                row.Slice((left + x) * 3, 3).CopyTo(pixels.AsSpan(((y * Width) + x) * 4));
                pixels[(((y * Width) + x) * 4) + 3] = byte.MaxValue;
            }
        }

        return new RgbaImage(Width, Height, pixels);
    }
}
