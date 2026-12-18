// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg;

/// <summary>
/// What an <see cref="SvgCallbacks.OnShape"/> callback sees and sets for one shape group (spec 29 section 3.3, FR-SVG-015, FR-SVG-016,
/// FR-SVG-086, FR-SVG-087): the ref and the shape, and the ID, class tokens, <c>data-*</c> attributes and ARIA label of the group's <c>&lt;g&gt;</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>ID.</b> <see cref="Id"/> starts as the deterministic <c>{prefix}s{slideId}-{shapeId}</c> (FR-SVG-015). A value that is not a valid XML name
/// without a colon throws <see cref="ArgumentException"/> (FR-SVG-016). An ID that is taken in the page gets <c>-2</c>, <c>-3</c>, … and the export
/// reports <c>PS2902</c>, after the callback returned.
/// </para>
/// <para>
/// <b>Values.</b> Class tokens match <c>^[A-Za-z_][A-Za-z0-9_-]*$</c> and are written in the order they were added, each once; data names match
/// <c>^[a-z][a-z0-9-]*$</c> and are written as <c>data-&lt;name&gt;</c>, a second call with the same name replacing the value; <c>ref</c> is not a data
/// name, because <c>data-ref</c> holds the ref and is written by the exporter. An ARIA label is any text. Values are escaped when written
/// (FR-SVG-019). An invalid value throws <see cref="ArgumentException"/> at the call (FR-SVG-087).
/// </para>
/// <para>
/// <b>Lifetime.</b> The context is valid during the callback. After it returns, the setters throw <see cref="InvalidOperationException"/>,
/// because the group has been written. The properties that read remain readable. <see cref="Shape"/> is for reading: changing the
/// presentation during the export fails it (FR-SVG-002).
/// </para>
/// <para>
/// <b>Event handlers.</b> <see cref="SetEventHandler"/> is the only way to put an <c>on*</c> attribute into the output (FR-SVG-089). A handler is written on the group
/// when the export has <c>AllowEventAttributes</c>; without it the handler is dropped, with one <c>PS2910</c> per export and a count in the statistics (FR-SVG-088).
/// A handler is code: the exporter escapes it but does not inspect it.
/// </para>
/// </remarks>
public sealed class SvgShapeContext
{
    private readonly SvgShapeGroup _group;
    private bool _closed;

    internal SvgShapeContext(SvgShapeGroup group, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(group);
        ArgumentNullException.ThrowIfNull(shape);
        _group = group;
        Shape = shape;
    }

    /// <summary>Gets the ref of the shape: <c>slide:257/shape:4</c>.</summary>
    public ElementRef Ref => _group.Ref;

    /// <summary>Gets the shape that the group is drawn for. It is for reading; changing the presentation during the export fails it.</summary>
    public Shape Shape { get; }

    /// <summary>Gets or sets the ID of the group; a valid XML name without a colon, unique in the page.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value is not a valid XML name without a colon (FR-SVG-016).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public string Id
    {
        get => _group.Id;
        set
        {
            RequireOpen();
            _group.Id = value;
        }
    }

    /// <summary>Adds a class token to the group; a token that is already there is not added again.</summary>
    /// <param name="className">The token, <c>^[A-Za-z_][A-Za-z0-9_-]*$</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="className"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="className"/> is not a class token (FR-SVG-087).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void AddClass(string className)
    {
        RequireOpen();
        SvgCallbackValues.AddClass(_group, className);
    }

    /// <summary>Sets a <c>data-*</c> attribute of the group.</summary>
    /// <param name="name">The name without the prefix, <c>^[a-z][a-z0-9-]*$</c>, and not <c>ref</c>.</param>
    /// <param name="value">The value, any text.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a data name (FR-SVG-087).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void SetData(string name, string value)
    {
        RequireOpen();
        SvgCallbackValues.SetData(_group, name, value);
    }

    /// <summary>Sets the <c>aria-label</c> of the group.</summary>
    /// <param name="label">The label, any text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="label"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void SetAriaLabel(string label)
    {
        RequireOpen();
        ArgumentNullException.ThrowIfNull(label);
        _group.SetAttribute("aria-label", label);
    }

    /// <summary>Sets the script of an event handler of the group; it is written as the attribute of the event only when the export allows event attributes.</summary>
    /// <param name="svgEvent">The event; <see cref="SvgEvent.OnClick"/> is written as <c>onclick</c>.</param>
    /// <param name="script">The script, any text up to 16 KiB of UTF-8; it is XML-escaped when written. Setting the same event again replaces the script.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="svgEvent"/> is not one of the 19 events.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="script"/> is longer than 16 KiB (FR-SVG-089).</exception>
    /// <exception cref="InvalidOperationException">The callback has returned.</exception>
    public void SetEventHandler(SvgEvent svgEvent, string script)
    {
        RequireOpen();
        _group.SetEventHandler(svgEvent, script);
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
