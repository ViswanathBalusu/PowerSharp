// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal static class CropImageOperations
{
    private const double MinAspect = 0.05;
    private const double MaxAspect = 20;

    public static void Validate(CropImageOperation operation, ValidationContext context)
    {
        _ = PictureChecks.FocalPointOf(context, operation.FocalPoint);
        int forms = (operation.Crop is null ? 0 : 1) + (operation.Mode is null ? 0 : 1) + (operation.AspectRatio is null ? 0 : 1);
        if (forms != 1)
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/crop", "Give exactly one of crop, mode and aspectRatio.", expected: ["crop", "mode", "aspectRatio"]);
        }

        if (operation.Crop is { } crop && !CropMath.IsValid(crop.Left, crop.Top, crop.Right, crop.Bottom))
        {
            PictureErrors.Report(context, PictureErrors.CropSums, "/crop", "Each inset is from -1 to under 1, and left plus right and top plus bottom are under 1.", expected: ["sums under 1"]);
        }

        if (operation.AspectRatio is { } aspect && AspectOf(aspect.Value) is not (>= MinAspect and <= MaxAspect))
        {
            PictureErrors.Report(context, PictureErrors.AspectRatio, "/aspectRatio", "Give a number from 0.05 to 20, or \"W:H\".", expected: ["0.05 to 20"], found: aspect.Value.GetRawText());
        }

        if (operation.Shape is { } token && !PresetShapeTokens.TryParse(token, out _))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/shape", "The name is not a preset geometry.", null, ["a preset geometry name such as ellipse"], token, "Give a name of ST_ShapeType.");
        }

        if (context.TryResolveTarget(operation.Target, "/target", out PictureFrame? frame))
        {
            _ = PictureLockGuard.Allows(context, frame, frame.Locks.NoCrop, "noCrop", operation.OverrideLocks);
            bool sized = operation.Mode is CropMode.Fill or CropMode.Fit || operation.AspectRatio is not null;
            if (sized && !(frame.NaturalSize is { } natural && natural.Width.Emu > 0 && natural.Height.Emu > 0))
            {
                PictureErrors.Report(context, PictureErrors.Undecodable, "/target", "The picture has no image whose size is known.", ElementRef.Of(frame).ToString());
            }

            if (operation.DeleteCroppedAreas == true && (context.Layout.Images is null || frame.Image is null))
            {
                PictureErrors.Report(context, PictureErrors.NoService, "/deleteCroppedAreas", "Deleting pixels needs the image processing service of the host.");
            }
        }
    }

    public static void Apply(CropImageOperation operation, ApplyContext context)
    {
        PictureFrame frame = context.ResolveTarget<PictureFrame>(operation.Target);
        FocalPoint? focus = PictureChecks.Focus(operation.FocalPoint);
        if (operation.Crop is { } crop)
        {
            frame.SetCrop(new CropInsets(Units(crop.Left), Units(crop.Top), Units(crop.Right), Units(crop.Bottom)));
        }
        else if (operation.AspectRatio is { } aspect)
        {
            frame.CropToAspectRatio(AspectOf(aspect.Value)!.Value, focus);
        }
        else if (operation.Mode == CropMode.Fill)
        {
            frame.CropToFill(focus);
        }
        else if (operation.Mode == CropMode.Fit)
        {
            frame.CropToFit();
        }
        else
        {
            frame.ResetCrop();
        }

        if (operation.Shape is { } token && PresetShapeTokens.TryParse(token, out PresetShape preset))
        {
            frame.CropToShape(preset);
        }

        // A dry run calls no service, so the pixels stay.
        if (operation.DeleteCroppedAreas == true && !context.IsDryRun)
        {
            Delete(frame, context);
        }

        context.ReportChanged(ElementRef.Of(frame));
    }

    private static void Delete(PictureFrame frame, ApplyContext context)
    {
        if (frame.Fill.SourceRect is not { } rect || frame.Image is not { } reference || context.Presentation.Images.FindForUse(reference) is not { } image)
        {
            return;
        }

        var crop = CropInsets.FromRelativeRect(rect);
        double left = Math.Max(0, crop.Left.Units) / 100_000.0;
        double top = Math.Max(0, crop.Top.Units) / 100_000.0;
        double width = 1 - left - (Math.Max(0, crop.Right.Units) / 100_000.0);
        double height = 1 - top - (Math.Max(0, crop.Bottom.Units) / 100_000.0);
        if (width >= 1 && height >= 1)
        {
            return;
        }

        int x = (int)Math.Round(left * image.Info.PixelWidth);
        int y = (int)Math.Round(top * image.Info.PixelHeight);
        var visible = new ImagePixelRect(
            x,
            y,
            Math.Clamp((int)Math.Round(width * image.Info.PixelWidth), 1, Math.Max(1, image.Info.PixelWidth - x)),
            Math.Clamp((int)Math.Round(height * image.Info.PixelHeight), 1, Math.Max(1, image.Info.PixelHeight - y)));
        ReadOnlyMemory<byte> recoded = context.Layout.Images!.CropAndRecode(image, visible, new RecodeOptions(), CancellationToken.None);
        PresentationImage smaller = context.Presentation.Images.Add(recoded);
        var padding = new CropInsets(
            Units(Math.Min(0, crop.Left.Units) / 100_000.0 / width),
            Units(Math.Min(0, crop.Top.Units) / 100_000.0 / height),
            Units(Math.Min(0, crop.Right.Units) / 100_000.0 / width),
            Units(Math.Min(0, crop.Bottom.Units) / 100_000.0 / height));
        frame.Fill = frame.Fill with { Blip = frame.Fill.Blip with { Image = smaller.Reference }, SourceRect = padding.IsNone ? null : padding.ToRelativeRect() };
    }

    private static Ratio Units(double fraction)
    {
        return new Ratio((int)Math.Round(fraction * 100_000, MidpointRounding.AwayFromZero));
    }

    private static double? AspectOf(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            string[] parts = value.GetString()!.Split(':');
            if (parts.Length == 2
                && double.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double width)
                && double.TryParse(parts[1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double height)
                && width > 0 && height > 0)
            {
                return width / height;
            }
        }

        return null;
    }
}
