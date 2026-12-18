// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The opt-in event attributes of an export (spec 29 FR-SVG-088, FR-SVG-089, section 8): the names of the 19 attributes, the validation of a handler
/// at the call that sets it, and the decision at the moment a shape group is written, which is to write the handlers of the group as attributes when the export has
/// <c>AllowEventAttributes</c> and to drop them, once and counted, when it has not.
/// </summary>
/// <remarks>
/// <para>
/// <b>Source.</b> A handler comes from <see cref="SvgShapeContext.SetEventHandler"/> only, which stores it in the <see cref="SvgShapeGroup"/> apart from the attributes
/// that <see cref="SvgShapeGroup.SetAttribute"/> accepts. Nothing else in the exporter creates an <c>on*</c> attribute, so a page whose callbacks set no handler has none,
/// whatever the options say (FR-SVG-089). Handlers are written on the shape group only, after the attributes of the callbacks, in the order in which the callbacks first
/// set them; setting an event again replaces its script and keeps its place.
/// </para>
/// <para>
/// <b>Validation.</b> The script is any text, to be escaped when it is written (the writer escapes <c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c> and <c>"</c>, so the text
/// <c>]]&gt;</c> becomes <c>]]&amp;gt;</c> and the value cannot end the attribute or the element, and removes the characters that XML 1.0 does not allow, reporting
/// <c>PS2903</c>). It is limited to <see cref="MaxHandlerBytes"/> bytes of UTF-8, 16 KiB (FR-SVG-089); a longer script throws <see cref="ArgumentException"/> at the call.
/// The text is not parsed or rewritten: the author of the callback is responsible for what the script does, and the opt-in is the author's declaration that
/// the document may run it.
/// </para>
/// <para>
/// <b>Dropping.</b> Without <c>AllowEventAttributes</c> every handler of every group is dropped. The first one reports <c>PS2910</c> (warning, with the ref of the shape),
/// so one diagnostic per export, however many pages the export has, as long as the pages share one instance; <see cref="HandlersDropped"/> and <see cref="HandlersWritten"/>
/// count the handlers (not the groups) for the <c>EventHandlersDropped</c> and <c>EventHandlersWritten</c> statistics.
/// </para>
/// <para>An instance belongs to one export and is not thread-safe.</para>
/// </remarks>
internal sealed class SvgEventAttributes
{
    /// <summary>The longest script of a handler, in bytes of UTF-8: 16 KiB (FR-SVG-089).</summary>
    public const int MaxHandlerBytes = 16 * 1024;

    // One diagnostic per export: the reporter folds repeats of this key.
    private const string DroppedKey = "svg-event-handlers-dropped";

    // The attribute names, in the order of SvgEvent (FR-SVG-088).
    private static readonly string[] s_names =
    [
        "onfocusin",
        "onfocusout",
        "onactivate",
        "onclick",
        "onmousedown",
        "onmouseup",
        "onmouseover",
        "onmousemove",
        "onmouseout",
        "onload",
        "onunload",
        "onabort",
        "onerror",
        "onresize",
        "onscroll",
        "onzoom",
        "onbegin",
        "onend",
        "onrepeat",
    ];

    private readonly DiagnosticsReporter? _diagnostics;
    private int _written;
    private int _dropped;
    private bool _reported;

    /// <summary>Creates the event attributes of an export.</summary>
    /// <param name="allowed">The <c>AllowEventAttributes</c> option: <see langword="true"/> to write handlers, <see langword="false"/> to drop them.</param>
    /// <param name="diagnostics">The reporter of <c>PS2910</c>, or <see langword="null"/> to report nothing.</param>
    public SvgEventAttributes(bool allowed, DiagnosticsReporter? diagnostics = null)
    {
        Allowed = allowed;
        _diagnostics = diagnostics;
    }

    /// <summary>Gets a value that says whether handlers are written (<c>AllowEventAttributes</c>).</summary>
    public bool Allowed { get; }

    /// <summary>Gets the number of handlers that were written as attributes so far.</summary>
    public int HandlersWritten => _written;

    /// <summary>Gets the number of handlers that were dropped so far because <see cref="Allowed"/> is off.</summary>
    public int HandlersDropped => _dropped;

    /// <summary>Gets the name of the attribute of an event: <c>onclick</c> for <see cref="SvgEvent.OnClick"/>.</summary>
    /// <param name="svgEvent">The event.</param>
    /// <returns>The attribute name, in lower case.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="svgEvent"/> is not one of the 19 events.</exception>
    public static string AttributeName(SvgEvent svgEvent)
    {
        if (!Enum.IsDefined(svgEvent))
        {
            throw new ArgumentOutOfRangeException(nameof(svgEvent), "The event is not one of the 19 SVG events.");
        }

        return s_names[(int)svgEvent];
    }

    /// <summary>Checks the event and the script of a handler at the call that sets it (FR-SVG-089).</summary>
    /// <param name="svgEvent">The event.</param>
    /// <param name="script">The script; any text up to <see cref="MaxHandlerBytes"/> bytes of UTF-8.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="svgEvent"/> is not one of the 19 events.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="script"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="script"/> is longer than 16 KiB.</exception>
    public static void ValidateHandler(SvgEvent svgEvent, string script)
    {
        if (!Enum.IsDefined(svgEvent))
        {
            throw new ArgumentOutOfRangeException(nameof(svgEvent), "The event is not one of the 19 SVG events.");
        }

        ArgumentNullException.ThrowIfNull(script);

        // A UTF-16 code unit is at least one byte of UTF-8, so a script of more units than the limit is too long without counting.
        if (script.Length > MaxHandlerBytes || Encoding.UTF8.GetByteCount(script) > MaxHandlerBytes)
        {
            throw new ArgumentException("An event handler is at most 16 KiB of UTF-8.", nameof(script));
        }
    }

    /// <summary>
    /// Writes the handlers of a shape group as attributes on the group's start tag, which is still open, or drops them when <see cref="Allowed"/> is off
    /// (FR-SVG-088). A group without handlers writes nothing and counts nothing.
    /// </summary>
    /// <param name="body">The buffer of the page; the start tag of the group is open.</param>
    /// <param name="group">The group, whose callbacks set the handlers.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Write(SvgPageBuffer body, SvgShapeGroup group)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(group);
        IReadOnlyList<KeyValuePair<SvgEvent, string>> handlers = group.EventHandlers;
        if (handlers.Count == 0)
        {
            return;
        }

        if (!Allowed)
        {
            _dropped += handlers.Count;
            ReportDropped(group);
            return;
        }

        foreach (KeyValuePair<SvgEvent, string> handler in handlers)
        {
            _ = body.Attribute(AttributeName(handler.Key), handler.Value);
        }

        _written += handlers.Count;
    }

    private void ReportDropped(SvgShapeGroup group)
    {
        if (_reported)
        {
            return;
        }

        _reported = true;
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.EventHandlersDroppedBecauseAllowEventAttributes))
        {
            reporter.Report(
                DiagnosticDescriptors.EventHandlersDroppedBecauseAllowEventAttributes,
                deduplicationKey: DroppedKey,
                elementRef: group.Ref.ToString());
        }
    }
}
