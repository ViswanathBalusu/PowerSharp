// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>Recomputes autofit values and the extents of shapes that follow their text (FR-LYT-265). It keeps no state between calls.</summary>
internal sealed class TextFitService : ITextFitService, ITextOverflowProbe
{
    private readonly IFontProvider? _fonts;

    /// <summary>Creates the service.</summary>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of <see cref="SharedFonts"/>, which are looked for at the first use.</param>
    internal TextFitService(IFontProvider? fonts = null)
    {
        _fonts = fonts;
    }

    private IFontProvider Fonts => _fonts ?? SharedFonts.Provider;

    /// <inheritdoc/>
    public TextFitReport Apply(Presentation presentation, AutofitRecompute scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        IFontProvider fonts = SharedFonts.For(presentation, Fonts);
        int examined = 0;
        int updated = 0;
        DerivedUpdate? update = null;
        try
        {
            foreach (SlideBase page in EnumeratePages(presentation))
            {
                foreach (AutoShape shape in page.Shapes.Descendants().OfType<AutoShape>())
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (shape.TextBody is not { } body
                        || (scope == AutofitRecompute.Dirty && !body.IsLayoutDirty)
                        || AutofitWriter.Compute(body, fonts, cancellationToken) is not { } change)
                    {
                        continue;
                    }

                    examined++;
                    if (!change.IsNeeded)
                    {
                        body.MarkLayoutClean();
                        continue;
                    }

                    update ??= DerivedUpdate.Begin(presentation);
                    change.Write();
                    updated++;
                }
            }
        }
        finally
        {
            update?.Dispose();
        }

        return new TextFitReport(examined, updated);
    }

    /// <inheritdoc/>
    public TextFitMeasurement Measure(ModelNode textOwner, CancellationToken cancellationToken)
    {
        TextFrame frame = FrameOf(textOwner, cancellationToken);
        IFontProvider fonts = SharedFonts.For(textOwner.Presentation, Fonts);
        OverflowInfo overflow = frame.LayOut(fonts, LayoutAutofit.None, cancellationToken).Overflow;
        AutofitResult size = frame.LayOut(fonts, new LayoutAutofit(LayoutAutofitKind.Shape), cancellationToken).Autofit!;
        AutofitResult scale = frame.LayOut(fonts, new LayoutAutofit(LayoutAutofitKind.Normal, IsStale: true), cancellationToken).Autofit!;
        return new TextFitMeasurement(
            !overflow.Fits,
            Ratio.FromFraction(scale.FontScale),
            Ratio.FromFraction(scale.LineSpacingReduction),
            Length.FromPoints(size.RequiredHeightPt ?? frame.TextRectangle.Height));
    }

    /// <inheritdoc/>
    public bool Overflows(ModelNode textOwner, CancellationToken cancellationToken)
    {
        return !FrameOf(textOwner, cancellationToken).LayOut(SharedFonts.For(textOwner.Presentation, Fonts), LayoutAutofit.None, cancellationToken).Overflow.Fits;
    }

    private static TextFrame FrameOf(ModelNode textOwner, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(textOwner);
        cancellationToken.ThrowIfCancellationRequested();
        return textOwner is ITextBodyOwner { TextBody: { } body } && TextFrame.Of(body, cancellationToken) is { } frame
            ? frame
            : throw new ArgumentException(textOwner.DiagnosticName + " has no text body in a shape with a size or in a table cell.", nameof(textOwner));
    }

    // Masters and layouts come first, because the placeholders of slides inherit frames and values from them.
    internal static IEnumerable<SlideBase> EnumeratePages(Presentation presentation)
    {
        IEnumerable<SlideBase> pages = [.. presentation.Masters, .. presentation.Layouts, .. presentation.Slides];
        if (presentation.NotesMaster is { } notesMaster)
        {
            pages = pages.Append(notesMaster);
        }

        pages = pages.Concat(presentation.Slides.Select(static slide => slide.Notes).OfType<SlideBase>());
        return presentation.HandoutMaster is { } handoutMaster ? pages.Append(handoutMaster) : pages;
    }
}
