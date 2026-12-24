// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// A run of math text: the text, the math run properties and the DrawingML character formatting (<c>m:r</c>, <c>CT_R</c> of
/// ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-006, FR-MTH-050, FR-MTH-051, FR-MTH-054, SR-MTH-050).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Text"/> follows the rules of run text of chapter 11: no paragraph or line-break characters, only characters that XML
/// 1.0 allows and no unpaired surrogate (spec 19 section 3.2 invariant 3). Mathematical alphanumeric characters (U+1D400 to
/// U+1D7FF) are kept exactly as given (FR-MTH-053).
/// </para>
/// <para>
/// <see cref="Properties"/> is owned by the run and never replaced; it declares nothing until a value is set.
/// <see cref="DrawingProperties"/> (<c>a:rPr</c>) holds the font, size and color. A run that the application creates declares
/// the math font <c>Cambria Math</c> there unless the caller names another Latin font (FR-MTH-054); a run that a file reader
/// creates declares only what the file holds, and has no drawing properties when the file has none (<see cref="GetOrCreateDrawingProperties"/>
/// adds them). A run has no control properties: <see cref="MathNode.ControlProperties"/> is <see langword="null"/>.
/// </para>
/// </remarks>
public sealed class MathRun : MathNode
{
    /// <summary>The typeface that runs created by the application declare (FR-MTH-054).</summary>
    internal const string DefaultMathFont = MathDefaults.MathFont;

    private string _text;
    private MathRunProperties? _properties;
    private RunProperties? _drawingProperties;

    // Whether the run declares the math font and no more, for which it needs no object of its own (NFR-MTH-005).
    private readonly bool _declaresMathFontOnly;

    // What such runs declare, for readers that leave it as it is.
    private static readonly RunProperties s_mathFontOnly = DeclareMathFont(null);

    /// <summary>Initializes a detached run.</summary>
    /// <param name="text">The text; it may be empty.</param>
    /// <param name="drawingProperties">
    /// The DrawingML character formatting to copy, or <see langword="null"/> for none. The run owns a copy, which declares the Latin
    /// font <c>Cambria Math</c> unless <paramref name="drawingProperties"/> declares one; <paramref name="drawingProperties"/> itself
    /// is not attached and can be passed while another node owns it.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired
    /// surrogate; the message names the code point and its index.
    /// </exception>
    public MathRun(string text, RunProperties? drawingProperties = null)
        : this(text, drawingProperties is null ? null : DeclareMathFont(drawingProperties), properties: null, declaresMathFontOnly: drawingProperties is null)
    {
    }

    private MathRun(string text, RunProperties? drawingProperties, MathRunProperties? properties, bool declaresMathFontOnly)
    {
        TextValidation.ThrowIfInvalidRunText(text, nameof(text));
        _text = text;
        _properties = properties is null ? null : Adopt(properties);
        _declaresMathFontOnly = declaresMathFontOnly;
        _drawingProperties = drawingProperties is null ? null : Adopt(drawingProperties);
    }

    /// <summary>
    /// Gets or sets the text of the run (<c>m:t</c>). Setting it to a different value records one change and marks the text body
    /// layout-dirty (FR-MTH-010).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The value holds a line or paragraph separator, a character that XML 1.0 does not allow or an unpaired surrogate; the message
    /// names the code point and its index, and nothing changes.
    /// </exception>
    public string Text
    {
        get => _text;
        set
        {
            TextValidation.ThrowIfInvalidRunText(value, nameof(value));
            _ = ModelProperty.Set(this, ref _text, value);
        }
    }

    /// <summary>Gets the math run properties (<c>m:rPr</c>): literal, normal text, alphabet, style, manual break and alignment point.</summary>
    public MathRunProperties Properties
    {
        get
        {
            MathRunProperties? existing = Volatile.Read(ref _properties);
            if (existing is not null)
            {
                return existing;
            }

            // The loser of a race discards its instance, which is attached to this run but referenced by nothing else.
            MathRunProperties created = Adopt(new MathRunProperties());
            return Interlocked.CompareExchange(ref _properties, created, null) ?? created;
        }
    }

    /// <summary>
    /// Gets the DrawingML character formatting of the run (<c>a:rPr</c>): font, size, color, bold, italic and language (FR-MTH-051),
    /// or <see langword="null"/> for a run read from a file that holds none. The effective Latin typeface of the run is its math font
    /// (FR-MTH-054).
    /// </summary>
    public RunProperties? DrawingProperties => Volatile.Read(ref _drawingProperties) ?? (_declaresMathFontOnly ? GetOrCreateDrawingProperties() : null);

    /// <summary>Gets the math run properties for a reader that changes nothing: those of the run, or a shared instance that declares nothing. It makes no object for the run.</summary>
    internal MathRunProperties DeclaredProperties => Volatile.Read(ref _properties) ?? MathRunProperties.None;

    /// <summary>Gets <see cref="DrawingProperties"/> for a reader that changes nothing. It makes no object for the run.</summary>
    internal RunProperties? DeclaredDrawingProperties => Volatile.Read(ref _drawingProperties) ?? (_declaresMathFontOnly ? s_mathFontOnly : null);

    /// <summary>
    /// Gets the bold and italic of normal text (<c>m:nor</c>), <see langword="null"/> for neither and for a run of math letters. A file has them in <c>b</c> and <c>i</c> of <c>a:rPr</c>, because
    /// <c>CT_RPR</c> of ECMA-376-1 has no room for <c>m:sty</c> beside <c>m:nor</c>; a style that a model sets counts too.
    /// </summary>
    internal MathStyle? NormalTextStyle
    {
        get
        {
            MathRunProperties properties = DeclaredProperties;
            if (!properties.EffectiveNormalText)
            {
                return null;
            }

            RunProperties? drawing = DeclaredDrawingProperties;
            bool isBold = drawing?.Bold ?? properties.Style is MathStyle.Bold or MathStyle.BoldItalic;
            bool isItalic = drawing?.Italic ?? properties.Style is MathStyle.Italic or MathStyle.BoldItalic;
            return (isBold, isItalic) switch
            {
                (true, true) => MathStyle.BoldItalic,
                (true, false) => MathStyle.Bold,
                (false, true) => MathStyle.Italic,
                _ => null,
            };
        }
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "MathRun";

    /// <inheritdoc/>
    internal override bool HasControlProperties => false;

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        // A run is a leaf: it owns no argument.
    }

    /// <summary>
    /// Returns the DrawingML character formatting of the run, adding properties that declare nothing when the run has none (FR-MTH-052).
    /// </summary>
    /// <returns>The properties, which the run owns.</returns>
    public RunProperties GetOrCreateDrawingProperties()
    {
        RunProperties? existing = Volatile.Read(ref _drawingProperties);
        if (existing is not null)
        {
            return existing;
        }

        // The loser of a race discards its instance, which is attached to this run but referenced by nothing else.
        RunProperties created = Adopt(_declaresMathFontOnly ? DeclareMathFont(null) : new RunProperties());
        return Interlocked.CompareExchange(ref _drawingProperties, created, null) ?? created;
    }

    /// <summary>Creates a detached deep copy: the text, the math run properties, the DrawingML properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathRun Clone()
    {
        var copy = new MathRun(_text, Volatile.Read(ref _drawingProperties)?.Clone(), Volatile.Read(ref _properties)?.Clone(), _declaresMathFontOnly);
        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>
    /// Creates a detached run for a file reader: it declares exactly the properties that the file holds and no <c>Cambria Math</c>
    /// font of its own.
    /// </summary>
    /// <param name="text">The text, as the file holds it.</param>
    /// <param name="drawingProperties">The DrawingML properties to copy, or <see langword="null"/> when the file has no <c>a:rPr</c>.</param>
    /// <returns>The run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> breaks the rules of <see cref="Text"/>.</exception>
    internal static MathRun CreateFromFile(string text, RunProperties? drawingProperties)
    {
        return new MathRun(text, drawingProperties?.Clone(), properties: null, declaresMathFontOnly: false);
    }

    private static RunProperties DeclareMathFont(RunProperties? drawingProperties)
    {
        RunProperties copy = drawingProperties is null ? new RunProperties() : drawingProperties.Clone();
        copy.Latin ??= new TextFont(DefaultMathFont);
        return copy;
    }
}
