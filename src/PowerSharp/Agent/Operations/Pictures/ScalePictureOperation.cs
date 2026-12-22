// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

internal static class ScalePictureOperations
{
    public static void Validate(ScalePictureOperation operation, ValidationContext context)
    {
        if ((operation.Scale is null) == (operation.Reset is null))
        {
            PictureErrors.Report(context, PictureErrors.Conflicting, "/scale", "Give exactly one of scale and reset.", expected: ["scale", "reset"]);
        }

        if (operation.Scale is { } scale)
        {
            Check(context, scale.Width, "/scale/width");
            Check(context, scale.Height, "/scale/height");
        }

        if (!context.TryResolveTarget(operation.Target, "/target", out PictureFrame? frame))
        {
            return;
        }

        if (!(frame.NaturalSize is { } natural && natural.Width.Emu > 0 && natural.Height.Emu > 0))
        {
            PictureErrors.Report(context, PictureErrors.Undecodable, "/target", "The picture has no image whose size is known.", ElementRef.Of(frame).ToString());
        }

        if (PictureLockGuard.Allows(context, frame, frame.Locks.NoResize, "noResize", operation.OverrideLocks) && operation.Scale is { } unequal && unequal.Width != unequal.Height)
        {
            _ = PictureLockGuard.Allows(context, frame, frame.Locks.NoChangeAspect, "noChangeAspect", operation.OverrideLocks);
        }
    }

    public static void Apply(ScalePictureOperation operation, ApplyContext context)
    {
        PictureFrame frame = context.ResolveTarget<PictureFrame>(operation.Target);
        if (operation.Scale is { } scale)
        {
            frame.SetRelativeScale(new ScaleFactors(Percent(scale.Width), Percent(scale.Height)));
        }
        else
        {
            frame.ResetSize(operation.Reset switch
            {
                ScalePictureReset.NaturalFitToSlide => ResetSizeMode.NaturalSizeFitToSlide,
                ScalePictureReset.KeepWidth => ResetSizeMode.KeepWidth,
                ScalePictureReset.KeepHeight => ResetSizeMode.KeepHeight,
                _ => ResetSizeMode.NaturalSize,
            });
        }

        context.ReportChanged(ElementRef.Of(frame));
    }

    private static Ratio Percent(double value)
    {
        return new Ratio((int)Math.Round(value * 1_000, MidpointRounding.AwayFromZero));
    }

    private static void Check(ValidationContext context, double value, string pointer)
    {
        if (value is not (>= 1 and <= 10_000))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "A scale is from 1 to 10000 percent.", null, ["1 to 10000"], value.ToString(CultureInfo.InvariantCulture), "Give the scale in percent.");
        }
    }
}
