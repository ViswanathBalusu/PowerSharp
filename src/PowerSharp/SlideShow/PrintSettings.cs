// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// What and how the editor prints (<c>p:prnPr</c> of the presentation properties part, <c>CT_PrintProperties</c> of ECMA-376
/// part 1 section 19.2.1, spec 07 section 4.14, FR-DOM-266, SR-DOM-102). The presentation creates them and exposes them as
/// <see cref="Presentation.Print"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every setting is a nullable declared value with an <c>Effective…</c> counterpart for the schema default (AP3).
/// </para>
/// <para>
/// The HTML and web publishing settings, the recently used colors and unknown extensions of the presentation properties
/// (SR-DOM-103) are not part of these settings; the PPTX reader keeps them as preserved content.
/// </para>
/// </remarks>
public sealed class PrintSettings : ModelNode
{
    private PrintWhat? _printWhat;
    private PrintColorMode? _colorMode;
    private bool? _printHiddenSlides;
    private bool? _scaleToFitPaper;
    private bool? _frameSlides;

    /// <summary>Initializes settings that declare nothing. The presentation creates them.</summary>
    internal PrintSettings()
    {
    }

    /// <summary>
    /// Gets or sets the declared <c>prnWhat</c>: what to print. <see langword="null"/> when undeclared; the schema default is
    /// <see cref="PrintWhat.Slides"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="PrintWhat"/>.</exception>
    public PrintWhat? What
    {
        get => _printWhat;
        set
        {
            if (value is { } what)
            {
                ModelProperty.ThrowIfUndefined(what, nameof(value));
            }

            ModelProperty.Set(this, ref _printWhat, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>clrMode</c>: the color mode. <see langword="null"/> when undeclared; the schema default is
    /// <see cref="PrintColorMode.Color"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="PrintColorMode"/>.</exception>
    public PrintColorMode? ColorMode
    {
        get => _colorMode;
        set
        {
            if (value is { } mode)
            {
                ModelProperty.ThrowIfUndefined(mode, nameof(value));
            }

            ModelProperty.Set(this, ref _colorMode, value);
        }
    }

    /// <summary>
    /// Gets or sets the declared <c>hiddenSlides</c>: whether hidden slides are printed. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? PrintHiddenSlides
    {
        get => _printHiddenSlides;
        set => ModelProperty.Set(this, ref _printHiddenSlides, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>scaleToFitPaper</c>: whether slides are scaled to fit the paper. <see langword="null"/>
    /// when undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? ScaleToFitPaper
    {
        get => _scaleToFitPaper;
        set => ModelProperty.Set(this, ref _scaleToFitPaper, value);
    }

    /// <summary>
    /// Gets or sets the declared <c>frameSlides</c>: whether a frame is printed around each slide. <see langword="null"/> when
    /// undeclared; the schema default is <see langword="false"/>.
    /// </summary>
    public bool? FrameSlides
    {
        get => _frameSlides;
        set => ModelProperty.Set(this, ref _frameSlides, value);
    }

    /// <summary>Gets <see cref="What"/>, or <see cref="PrintWhat.Slides"/> when it is undeclared.</summary>
    public PrintWhat EffectiveWhat => _printWhat ?? PrintWhat.Slides;

    /// <summary>Gets <see cref="ColorMode"/>, or <see cref="PrintColorMode.Color"/> when it is undeclared.</summary>
    public PrintColorMode EffectiveColorMode => _colorMode ?? PrintColorMode.Color;

    /// <summary>Gets <see cref="PrintHiddenSlides"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectivePrintHiddenSlides => _printHiddenSlides ?? false;

    /// <summary>Gets <see cref="ScaleToFitPaper"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveScaleToFitPaper => _scaleToFitPaper ?? false;

    /// <summary>Gets <see cref="FrameSlides"/>, or <see langword="false"/> when it is undeclared.</summary>
    public bool EffectiveFrameSlides => _frameSlides ?? false;

    /// <inheritdoc/>
    internal override string DiagnosticName => "PrintSettings";
}
