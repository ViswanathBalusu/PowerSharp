// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The formatting callbacks of an SVG export (spec 29 section 3.3, FR-SVG-086, FR-SVG-087): the PowerSharp design for shape and text-span
/// formatting, a record of two actions instead of controller interfaces.
/// </summary>
/// <remarks>
/// <para>
/// <b>When they run.</b> <see cref="OnShape"/> is called once per shape group and <see cref="OnTextSpan"/> once per run <c>&lt;tspan&gt;</c>, in
/// document order and before the element is written, so that what the callback sets is written with the element. A context is valid during its
/// call only; a context that a callback keeps refuses every change afterwards (<see cref="InvalidOperationException"/>).
/// </para>
/// <para>
/// <b>What they may do.</b> A callback sets an ID, class tokens, <c>data-*</c> attributes and, for a shape, an ARIA label. The contexts accept
/// nothing else, so that no style, link, script or event attribute reaches the output through them; the event handlers of
/// <c>AllowEventAttributes</c> have their own method (FR-SVG-088, FR-SVG-089). The model is for reading: a callback that changes the
/// presentation fails the export (FR-SVG-002).
/// </para>
/// <para>
/// <b>Failures.</b> A value that a context refuses throws <see cref="ArgumentException"/> at the call (FR-SVG-016, FR-SVG-087). An exception that
/// leaves a callback, whatever its type, aborts the export as <see cref="SvgExportException"/> with <c>PS2909</c> and the ref of the element, with
/// the exception as its <see cref="Exception.InnerException"/> (FR-SVG-086); only an <see cref="OperationCanceledException"/> passes
/// unchanged, because a canceled export is not a failed one.
/// </para>
/// </remarks>
/// <param name="OnShape">Called with the context of every shape group, or <see langword="null"/> for none.</param>
/// <param name="OnTextSpan">Called with the context of every run <c>&lt;tspan&gt;</c> of text written as text, or <see langword="null"/> for none.</param>
public sealed record SvgCallbacks(Action<SvgShapeContext>? OnShape = null, Action<SvgTextSpanContext>? OnTextSpan = null);
