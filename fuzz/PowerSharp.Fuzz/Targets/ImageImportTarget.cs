// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The image part of the cross-presentation importer (spec 14 FR-IMG-052, T14.10.03): <see cref="ImageImporter"/>. The input describes the bytes of up to four images of a source
/// presentation (any bytes, so damaged images too) and then the values that are imported: single handles, picture fills with SVG images, layers and overlays, effect lists,
/// backgrounds, preserved uses, and stale and default handles. After each step the oracle checks that the copy refers to images of the target with the same bytes, that a stale or
/// default handle stays as it was, and at the end that the target holds each imported image once.
/// </summary>
internal sealed class ImageImportTarget : IFuzzTarget
{
    private const int MaxImages = 4;
    private const int MaxImageBytes = 255;
    private const int MaxSteps = 64;

    public string Name => "image-import";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        new byte[] { 1, 3, 1, 2, 3, 0, 0, 1, 0, 0, 2, 0, 0, 0 },
        new byte[] { 2, 4, 0x89, 0x50, 0x4E, 0x47, 4, 0x47, 0x49, 0x46, 0x38, 1, 0, 1, 2, 1, 0, 1, 2, 3, 1, 0, 0, 4, 0, 1, 1 },
        new byte[] { 4, 0, 1, 7, 1, 7, 2, 8, 9, 5, 0, 0, 0, 5, 1, 1, 1, 1, 2, 3, 4, 3, 5, 5, 5 },
    ];

    public IReadOnlyList<string> Dictionary { get; } = [];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        using var source = new Presentation();
        using var target = new Presentation();
        int at = 0;

        // The handles that the steps draw from: the images of the source, then a default handle and a stale one.
        var handles = new List<ImageReference>();
        int count = 1 + (Next(input, ref at) % MaxImages);
        var options = new AddImageOptions(ValidateHeader: false);
        for (int i = 0; i < count; i++)
        {
            int length = Math.Min(Next(input, ref at) % (MaxImageBytes + 1), input.Length - at);
            handles.Add(source.Images.Add(input.Slice(at, length).ToArray(), options).Reference);
            at += length;
        }

        handles.Add(default);
        handles.Add(new ImageReference(new BlobId(new byte[32])));

        var importer = new ImageImporter(source, target);
        var imported = new HashSet<BlobId>();
        var digest = new StringBuilder();
        int steps = 0;
        for (; steps < MaxSteps && at < input.Length; steps++)
        {
            int kind = Next(input, ref at) % 6;
            ImageReference first = handles[Next(input, ref at) % handles.Count];
            ImageReference second = handles[Next(input, ref at) % handles.Count];
            var blip = new Blip(first, svgImage: second);
            var overlaid = new PictureFill(new Blip(first, effects: [new FillOverlayImageEffect(new PictureFill(new Blip(second)), BlendMode.Over)]));
            switch (kind)
            {
                case 0:
                    Check(first, importer.Map(first));
                    break;
                case 1:
                    Blip copy = importer.Map(blip);
                    Check(first, copy.Image!.Value);
                    Check(second, copy.SvgImage!.Value);
                    break;
                case 2:
                    var fill = (PictureFill)importer.Map((Fill)overlaid);
                    Check(first, fill.Blip.Image!.Value);
                    Check(second, ((PictureFill)((FillOverlayImageEffect)fill.Blip.Effects[0]).Fill).Blip.Image!.Value);
                    break;
                case 3:
                    var effects = (EffectList)importer.Map((EffectProperties)new EffectList(FillOverlay: new FillOverlay(new PictureFill(blip), BlendMode.Over)))!;
                    Blip overlay = ((PictureFill)effects.FillOverlay!.Fill).Blip;
                    Check(first, overlay.Image!.Value);
                    Check(second, overlay.SvgImage!.Value);
                    break;
                case 4:
                    BackgroundProperties background = importer.Map(new BackgroundProperties(new PictureFill(blip)));
                    Blip behind = ((PictureFill)background.Fill).Blip;
                    Check(first, behind.Image!.Value);
                    Check(second, behind.SvgImage!.Value);
                    break;
                default:
                    var frame = new AutoShape();
                    var frameCopy = new AutoShape();
                    if (!first.IsDefault)
                    {
                        source.Images.AddPreservedUsage(first, frame, "rId1");
                        importer.CopyPreservedUsages(frame, frameCopy);
                        Check(first, target.Images.GetPreservedImage(frameCopy, "rId1", default));
                    }

                    break;
            }

            digest.Append(CultureInfo.InvariantCulture, $"{kind};");
        }

        int stored = target.Images.Count;
        Require(stored == imported.Count, "The target does not hold each imported image once.");
        digest.Append(CultureInfo.InvariantCulture, $"|{stored}");
        return new FuzzRunResult(steps, TextInput.Ok, digest.ToString());

        void Check(ImageReference from, ImageReference to)
        {
            if (from.IsDefault || source.Images.Find(from) is not { } image)
            {
                Require(to == from, "A default or stale handle changed.");
                return;
            }

            Require(to.Id == image.Id && target.Images.Find(to) is not null, "A copied handle does not lead to the same bytes in the target.");
            imported.Add(image.Id);
        }
    }

    private static int Next(ReadOnlySpan<byte> input, ref int at)
    {
        return at < input.Length ? input[at++] : 0;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
