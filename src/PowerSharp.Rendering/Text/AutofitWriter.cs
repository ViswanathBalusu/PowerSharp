// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>Computes the autofit of text bodies and writes it into the model (chapter 12 section 6.13, FR-LYT-265, FR-LYT-266).</summary>
internal static class AutofitWriter
{
    // 0.01 pt: a shape that has its size already is not touched for the sake of rounding.
    private const long ToleranceEmu = 127;

    /// <summary>Computes the values that a body needs.</summary>
    /// <param name="body">The body.</param>
    /// <param name="fonts">The fonts.</param>
    /// <param name="cancellationToken">Cancels the computation.</param>
    /// <returns>The values, or <see langword="null"/> when the body has no autofit or no shape with a size shows it.</returns>
    internal static AutofitChange? Compute(TextBody body, IFontProvider fonts, CancellationToken cancellationToken)
    {
        LayoutAutofitKind kind = body.GetEffective().Autofit switch
        {
            Autofit.Normal => LayoutAutofitKind.Normal,
            Autofit.Shape => LayoutAutofitKind.Shape,
            _ => LayoutAutofitKind.None,
        };
        if (kind == LayoutAutofitKind.None || TextFrame.Of(body, cancellationToken) is not { Shape: { } shape } frame)
        {
            return null;
        }

        TextLayout layout = frame.LayOut(fonts, new LayoutAutofit(kind, IsStale: true), cancellationToken);
        AutofitResult result = layout.Autofit!;
        return kind == LayoutAutofitKind.Normal
            ? new AutofitChange(body, NormalValue(result), null)
            : new AutofitChange(body, null, NewFrame(shape, frame, result, cancellationToken));
    }

    private static Autofit.Normal NormalValue(AutofitResult result)
    {
        // PowerPoint leaves values out that change nothing.
        var scale = Ratio.FromFraction(result.FontScale);
        var reduction = Ratio.FromFraction(result.LineSpacingReduction);
        return new Autofit.Normal(scale == Ratio.One ? null : scale, reduction == Ratio.Zero ? null : reduction);
    }

    private static DeclaredTransform? NewFrame(AutoShape shape, TextFrame text, AutofitResult result, CancellationToken cancellationToken)
    {
        Shapes.ShapeFrame old = shape.GetEffectiveFrame().Value;
        Size2D local = text.LocalSize;
        var before = new ShapeFrame(Length.Zero, Length.Zero, local.Width, local.Height);
        ShapeFrame after = ShapeAutofitGeometry.Fit(before, old.Rotation != Angle.Zero, text.Geometry, result, cancellationToken: cancellationToken);
        if (IsSame(after.Width, before.Width) && IsSame(after.Height, before.Height))
        {
            return null;
        }

        // The shape is laid out at the size that the groups around it give it; the file has the size before their scale.
        double scaleX = local.Width == Length.Zero ? 1 : (double)old.Width.Emu / local.Width.Emu;
        double scaleY = local.Height == Length.Zero ? 1 : (double)old.Height.Emu / local.Height.Emu;
        return new DeclaredTransform(
            new Point2D(old.X + Scale(after.X, scaleX), old.Y + Scale(after.Y, scaleY)),
            new Size2D(IsSame(after.Width, before.Width) ? old.Width : Scale(after.Width, scaleX), IsSame(after.Height, before.Height) ? old.Height : Scale(after.Height, scaleY)),
            null,
            null,
            null);
    }

    private static bool IsSame(Length a, Length b)
    {
        return Math.Abs(a.Emu - b.Emu) < ToleranceEmu;
    }

    private static Length Scale(Length length, double scale)
    {
        return new Length((long)Math.Round(length.Emu * scale, MidpointRounding.AwayFromZero));
    }
}

/// <summary>The autofit values that a body needs.</summary>
/// <param name="Body">The body.</param>
/// <param name="Normal">The values of a normal autofit, or <see langword="null"/>.</param>
/// <param name="Frame">The place and size of a shape that follows its text, or <see langword="null"/> when it has them already.</param>
internal sealed record AutofitChange(TextBody Body, Autofit.Normal? Normal, DeclaredTransform? Frame)
{
    /// <summary>Gets a value indicating whether the model has other values.</summary>
    internal bool IsNeeded => Frame is not null || (Normal is not null && !IsCurrent(Normal));

    /// <summary>Writes the values.</summary>
    internal void Write()
    {
        if (Normal is not null)
        {
            Body.Properties.Autofit = Normal;
        }

        if (Frame is not null)
        {
            ((Shape)Body.Owner!).Transform = Frame;
        }

        Body.MarkLayoutClean();
    }

    // An inherited value counts too: a placeholder without values of its own needs none when those of its layout fit.
    private bool IsCurrent(Autofit.Normal value)
    {
        return Body.GetEffective().Autofit is Autofit.Normal current
            && (current.FontScale ?? Ratio.One) == (value.FontScale ?? Ratio.One)
            && (current.LineSpacingReduction ?? Ratio.Zero) == (value.LineSpacingReduction ?? Ratio.Zero);
    }
}
