// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;

namespace PowerSharp.Export.Svg;

/// <summary>
/// What an <see cref="SvgCallbacks.OnTextSpan"/> callback sees and sets for one run <c>&lt;tspan&gt;</c> (spec 29 section 3.3, FR-SVG-060,
/// FR-SVG-086, FR-SVG-087): the ref, the run, its paragraph and its text body, and the ID, class tokens and <c>data-*</c> attributes of the span.
/// </summary>
/// <remarks>
/// The values, their validation and the lifetime are those of <see cref="SvgShapeContext"/>; a span has no ARIA label, because its text is read
/// as part of the shape's. The <c>Run</c> property is the inline item that the span is written for: a <see cref="PowerSharp.RichText.Run"/> in
/// nearly every case, and a text field when the span shows its cached text (the type is <see cref="InlineItem"/> for that reason; the spec sketch
/// calls it <c>TextRun</c>).
/// </remarks>
public sealed class SvgTextSpanContext
{
    private readonly SvgShapeGroup _span;
    private bool _closed;

    internal SvgTextSpanContext(SvgShapeGroup span, InlineItem run, Paragraph paragraph, TextBody textBody)
    {
        ArgumentNullException.ThrowIfNull(span);
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(paragraph);
        ArgumentNullException.ThrowIfNull(textBody);
        _span = span;
        Run = run;
        Paragraph = paragraph;
        TextBody = textBody;
    }

    /// <summary>Gets the ref of the run: <c>slide:257/shape:4/text/para:1/run:0</c>.</summary>
    public ElementRef Ref => _span.Ref;

    /// <summary>Gets the run that the span is written for. It is for reading; changing the presentation during the export fails it.</summary>
    public InlineItem Run { get; }

    /// <summary>Gets the paragraph of the run.</summary>
    public Paragraph Paragraph { get; }

    /// <summary>Gets the text body of the paragraph.</summary>
    public TextBody TextBody { get; }

    /// <summary>Gets or sets the ID of the span; a valid XML name without a colon, unique in the page.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not a valid XML name without a colon (FR-SVG-016).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public string Id
    {
        get => _span.Id;
        set
        {
            RequireOpen();
            _span.Id = value;
        }
    }

    /// <summary>Adds a class token to the span; a token that is already there is not added again.</summary>
    /// <param name="className">The token, <c>^[A-Za-z_][A-Za-z0-9_-]*$</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="className"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="className"/> is not a class token (FR-SVG-087).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void AddClass(string className)
    {
        RequireOpen();
        SvgCallbackValues.AddClass(_span, className);
    }

    /// <summary>Sets a <c>data-*</c> attribute of the span.</summary>
    /// <param name="name">The name without the prefix, <c>^[a-z][a-z0-9-]*$</c>, and not <c>ref</c>.</param>
    /// <param name="value">The value, any text.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a data name (FR-SVG-087).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void SetData(string name, string value)
    {
        RequireOpen();
        SvgCallbackValues.SetData(_span, name, value);
    }

    /// <summary>Ends the validity of the context, which the exporter does when the callback returns or throws.</summary>
    internal void Close()
    {
        _closed = true;
    }

    private void RequireOpen()
    {
        if (_closed)
        {
            throw new InvalidOperationException("The context is valid during the callback only.");
        }
    }
}
