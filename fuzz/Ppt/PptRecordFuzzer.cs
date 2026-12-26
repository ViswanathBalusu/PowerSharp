// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Pptx;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Fuzz.Ppt;

/// <summary>
/// The reader of PowerPoint 97-2003 files (T22.27.02, TR-PPT-007, FR-PPT-436): the input is a file, changed by <see cref="PptFileMutator"/>. The target loads it as
/// <see cref="Presentation.Load(Stream, LoadOptions?)"/> does, through <see cref="PptPresentationLoader"/>, and reads every picture to its end, because a compressed metafile is only inflated
/// when somebody asks for it. A reader that refuses the file or a picture through the error model ends or goes on; anything else that escapes is a finding.
/// </summary>
/// <remarks>Regression seeds are under <c>seeds/ppt-reader</c> next to this file, and <c>tests/PowerSharp.Tests/Formats/Ppt/FuzzRegressionTests.cs</c> replays them.</remarks>
internal sealed class PptReaderTarget : IFuzzTarget
{
    /// <summary>The label of a run in which a picture could not be read.</summary>
    public const string PictureError = "picture-error";

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(PptSeedFiles.Create);

    /// <inheritdoc />
    public string Name => "ppt-reader";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Ppt;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => ["\u0005SummaryInformation", "___PPT9", "___PPT10", "___PPT12", "P\0o\0w\0e\0r\0P\0o\0i\0n\0t\0", "https://"];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public int RequiredInputLength => PptSeedFiles.MaxLength;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            return Read(input, scope);
        }
        catch (PowerSharpException exception) when (!IsDocumented(exception))
        {
            // The oracle accepts every exception of the error model, and FR-PPT-436 only some.
            throw new InvalidOperationException("The reader refused the file with another exception than FR-PPT-436 lists: " + exception.GetType().Name + ".", exception);
        }
    }

    private static bool IsDocumented(PowerSharpException exception)
    {
        return exception is CorruptDocumentException or UnsupportedFormatException or EncryptedDocumentException or InvalidPasswordException or ResourceLimitExceededException;
    }

    private static FuzzRunResult Read(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using PowerSharp.Presentation presentation = PptPresentationLoader.Load(stream, DocumentFormat.Ppt, PptxReaderTarget.OptionsOf(scope), cancellationToken: scope.Cancellation);
        var digest = new StringBuilder();
        int elements = presentation.Slides.Count + presentation.Masters.Count;
        foreach (SlideBase page in presentation.Masters.Concat<SlideBase>(presentation.Slides))
        {
            foreach (Shape shape in page.Shapes.Descendants())
            {
                elements++;
                _ = digest.Append(CultureInfo.InvariantCulture, $"{shape.Kind}|{shape.Name}|{(shape as AutoShape)?.TextBody?.GetPlainText()}\n");
            }

            _ = digest.Append(CultureInfo.InvariantCulture, $"page|{page.Name}|{(page as Slide)?.Timing is not null}\n");
        }

        _ = digest.Append(CultureInfo.InvariantCulture, $"properties|{presentation.Properties.Core.Title}|{presentation.Properties.Core.Creator}|{presentation.Properties.Custom.Count}\n");
        string outcome = ReadPictures(presentation, digest) ? TextInput.Ok : PictureError;
        foreach (LoadRepair repair in presentation.LoadReport.Repairs)
        {
            _ = digest.Append(CultureInfo.InvariantCulture, $"repair|{repair.Code}|{repair.Occurrences}\n");
        }

        return new FuzzRunResult(elements, outcome, ZipFuzz.HashOf(digest.ToString()));
    }

    private static bool ReadPictures(PowerSharp.Presentation presentation, StringBuilder digest)
    {
        bool isRead = true;
        foreach (PresentationImage image in presentation.Images)
        {
            try
            {
                using Stream content = image.OpenRead();
                _ = digest.Append(CultureInfo.InvariantCulture, $"image|{image.Format}|{Convert.ToHexString(SHA256.HashData(content))}\n");
            }
            catch (PowerSharpException exception) when (IsDocumented(exception))
            {
                isRead = false;
                _ = digest.Append(CultureInfo.InvariantCulture, $"image|{exception.GetType().Name}\n");
            }
        }

        return isRead;
    }
}

/// <summary>The seed files of the PPT reader: decks that the writer of the library makes, so that each has the records that a file of PowerPoint has.</summary>
internal static class PptSeedFiles
{
    /// <summary>The longest file that a campaign makes. The seeds have 9 to 60 KB, more than the engine keeps by default.</summary>
    public const int MaxLength = 128 * 1024;

    private static readonly DateTimeOffset s_time = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

    /// <summary>Creates the files.</summary>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Create()
    {
        ReadOnlyMemory<byte>[] seeds = [Save(Text(), roundTrip: false), Save(Pictures(), roundTrip: false), Save(Objects(), roundTrip: false), Save(Text(), roundTrip: true)];
        return seeds.All(static seed => seed.Length <= MaxLength)
            ? seeds
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A PPT seed is too long: {string.Join(", ", seeds.Select(static seed => seed.Length))} bytes."));
    }

    // Two slides with formatted text, a list, a link, notes, a table, a group, an animation and the properties of the document.
    private static PowerSharp.Presentation Text()
    {
        PowerSharp.Presentation deck = NewDeck();
        ShapeCollection shapes = deck.Slides[0].Shapes.Shapes;
        AutoShape list = shapes.AddTextBox(Box(1, 1, 5, 2), "One\nTwo\nThree");
        list.TextBody!.Paragraphs[0].Runs.First().Properties.Bold = true;
        list.TextBody.Paragraphs[1].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod, 3);
        list.TextBody.Paragraphs[2].AppendRun("link").Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/");
        AutoShape star = shapes.AddAutoShape(PresetShape.Star5, Box(1, 4, 1, 1));
        AutoShape arrow = shapes.AddAutoShape(PresetShape.RightArrow, Box(3, 4, 1, 1));
        _ = deck.Slides[0].Shapes.Group([star, arrow]);
        _ = deck.Slides[0].GetOrCreateTiming().MainSequence.AddEffect(list, new EffectPresetKey(EffectClass.Entrance, 22, 1), EffectTrigger.OnClick);
        deck.Slides[0].EnsureNotes().Text = "Notes";
        deck.Slides[1].Shapes.Shapes.AddTable(2, 2, Box(1, 1, 4, 2)).Rows[0].Cells[0].EnsureTextBody().SetText("Cell");
        _ = deck.Slides[1].Comments.Add(deck.CommentAuthors.Add("Ada", "A"), "Why?", new CommentOptions { Created = s_time });
        deck.Properties.Core.Title = "Seed";
        deck.Properties.Core.Creator = "Ada";
        _ = deck.Properties.Custom.Set("Number", PropertyValue.From(7));
        _ = deck.Properties.Custom.Set("Text", PropertyValue.From("x"));
        return deck;
    }

    // A bitmap and the two kinds of metafiles, which are compressed.
    private static PowerSharp.Presentation Pictures()
    {
        PowerSharp.Presentation deck = NewDeck();
        using var bitmap = RasterImage.Create(3, 2, PixelFormat.Rgba32);
        using var png = new MemoryStream();
        bitmap.Encode(png, new PngEncoderOptions());
        byte[][] files = [png.ToArray(), MetafileTarget.CreateEmf([[0x2B, 10, 10, 90, 90]]), MetafileTarget.CreateWmf()];
        for (int i = 0; i < files.Length; i++)
        {
            _ = deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(files[i]).Reference, Box(1 + (2 * i), 1, 1, 1), PictureFit.Stretch);
        }

        return deck;
    }

    // An embedded file, whose storage is compressed, and a sound.
    private static PowerSharp.Presentation Objects()
    {
        PowerSharp.Presentation deck = NewDeck();
        using var package = new MemoryStream();
        using (var archive = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.CreateEntry("content.txt");
            entry.LastWriteTime = s_time;
            using Stream content = entry.Open();
            content.Write("content"u8);
        }

        _ = deck.Slides[0].Shapes.Shapes.AddOleObject(new OleEmbeddingRequest(package.ToArray(), "book.xlsx"), Box(1, 1, 2, 2));
        _ = deck.Slides[1].Shapes.Shapes.AddAudio(new byte[] { 0x52, 0x49, 0x46, 0x46, 4, 0, 0, 0, 0x57, 0x41, 0x56, 0x45 }, Box(2, 2, 1, 1), "audio/wav");
        return deck;
    }

    private static PowerSharp.Presentation NewDeck()
    {
        var deck = PowerSharp.Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            deck.Slides.Add(deck.Layouts[^1]).Shapes.Shapes.Clear();
        }

        // Each layout is a package in the records of PowerPoint 2007.
        _ = deck.Masters[0].Layouts.RemoveUnused();

        return deck;
    }

    private static byte[] Save(PowerSharp.Presentation deck, bool roundTrip)
    {
        using (deck)
        using (var output = new MemoryStream())
        {
            deck.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { WriteRoundTripRecords = roundTrip, WriteThumbnail = false } });
            return output.ToArray();
        }
    }

    private static Rect2D Box(double left, double top, double width, double height)
    {
        return new Rect2D(Length.FromInches(left), Length.FromInches(top), Length.FromInches(width), Length.FromInches(height));
    }
}
