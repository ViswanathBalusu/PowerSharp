// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.AgentInterface;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Svg;

/// <summary>Finds the model node that an element ref of the display list names; <see langword="null"/> when the presentation has no such node.</summary>
/// <param name="reference">The ref.</param>
/// <returns>The node, or <see langword="null"/>.</returns>
internal delegate object? SvgModelLookup(ElementRef reference);

/// <summary>
/// Calls the formatting callbacks of an export (spec 29 FR-SVG-086, FR-SVG-087): it turns the element that the page emitter is about to write into
/// the public context, runs the callback, and ends the context. An exception of a callback aborts the export as <see cref="SvgExportException"/> with
/// <c>PS2909</c> and the ref.
/// </summary>
/// <remarks>
/// <para>
/// The page emitter takes <see cref="InvokeShape"/> as its <c>onShape</c> action (when <see cref="HasShapeCallback"/> is set) and the text writer of
/// T29.08.01 takes <see cref="InvokeTextSpan"/>, so the order of the calls is the order of the elements in the document, and each is before the
/// element is written. The invoker reads the model through <see cref="SvgModelLookup"/> and never changes it.
/// </para>
/// <para>
/// A ref that the presentation does not resolve, or resolves to a node of the wrong kind, means that the display list does not belong to the
/// presentation as it is, which is a presentation that changed during the export (<c>PS2901</c>, FR-SVG-002); the callback is not called.
/// </para>
/// <para>The invoker is not thread-safe.</para>
/// </remarks>
internal sealed class SvgCallbackInvoker
{
    private readonly SvgCallbacks? _callbacks;
    private readonly SvgModelLookup _lookup;
    private readonly DiagnosticsReporter? _diagnostics;

    /// <summary>Creates an invoker.</summary>
    /// <param name="callbacks">The callbacks of the export, or <see langword="null"/> for none.</param>
    /// <param name="lookup">Finds the model node of a ref.</param>
    /// <param name="diagnostics">The reporter of <c>PS2909</c>, or <see langword="null"/> to report nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="lookup"/> is <see langword="null"/>.</exception>
    public SvgCallbackInvoker(SvgCallbacks? callbacks, SvgModelLookup lookup, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        _callbacks = callbacks;
        _lookup = lookup;
        _diagnostics = diagnostics;
    }

    /// <summary>Gets a value that says whether there is an <see cref="SvgCallbacks.OnShape"/> action.</summary>
    public bool HasShapeCallback => _callbacks?.OnShape is not null;

    /// <summary>Gets a value that says whether there is an <see cref="SvgCallbacks.OnTextSpan"/> action.</summary>
    public bool HasTextSpanCallback => _callbacks?.OnTextSpan is not null;

    /// <summary>Creates an invoker that reads the model of a presentation.</summary>
    /// <param name="callbacks">The callbacks of the export, or <see langword="null"/> for none.</param>
    /// <param name="presentation">The presentation that the export reads.</param>
    /// <param name="diagnostics">The reporter of <c>PS2909</c>, or <see langword="null"/> to report nothing.</param>
    /// <returns>The invoker.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static SvgCallbackInvoker For(SvgCallbacks? callbacks, Presentation presentation, DiagnosticsReporter? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        return new SvgCallbackInvoker(callbacks, reference => reference.Resolve(presentation).Node, diagnostics);
    }

    /// <summary>Calls <see cref="SvgCallbacks.OnShape"/> for a shape group that is about to be written; does nothing without the callback.</summary>
    /// <param name="group">The group; its ref names the shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="group"/> is <see langword="null"/>.</exception>
    /// <exception cref="SvgExportException">The ref names no shape of the presentation (<c>PS2901</c>), or the callback threw (<c>PS2909</c>).</exception>
    /// <exception cref="OperationCanceledException">The callback threw it.</exception>
    public void InvokeShape(SvgShapeGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        Action<SvgShapeContext>? action = _callbacks?.OnShape;
        if (action is null)
        {
            return;
        }

        if (_lookup(group.Ref) is not Shape shape)
        {
            ThrowNotInPresentation(group.Ref, "shape");
            return;
        }

        var context = new SvgShapeContext(group, shape);
        try
        {
            action(context);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ThrowCallbackThrew(nameof(SvgCallbacks.OnShape), group.Ref, exception);
        }
        finally
        {
            context.Close();
        }
    }

    /// <summary>Calls <see cref="SvgCallbacks.OnTextSpan"/> for a run <c>&lt;tspan&gt;</c> that is about to be written; does nothing without the callback.</summary>
    /// <param name="span">The span; its ref names the run.</param>
    /// <exception cref="ArgumentNullException"><paramref name="span"/> is <see langword="null"/>.</exception>
    /// <exception cref="SvgExportException">The ref names no run of the presentation (<c>PS2901</c>), or the callback threw (<c>PS2909</c>).</exception>
    /// <exception cref="OperationCanceledException">The callback threw it.</exception>
    public void InvokeTextSpan(SvgShapeGroup span)
    {
        ArgumentNullException.ThrowIfNull(span);
        Action<SvgTextSpanContext>? action = _callbacks?.OnTextSpan;
        if (action is null)
        {
            return;
        }

        // The run is the last step; its paragraph and its body are the two steps above it.
        ElementRef? paragraphRef = span.Ref.Parent;
        ElementRef? bodyRef = paragraphRef?.Parent;
        if (_lookup(span.Ref) is not InlineItem run
            || paragraphRef is null
            || _lookup(paragraphRef) is not Paragraph paragraph
            || bodyRef is null
            || _lookup(bodyRef) is not TextBody body)
        {
            ThrowNotInPresentation(span.Ref, "run");
            return;
        }

        var context = new SvgTextSpanContext(span, run, paragraph, body);
        try
        {
            action(context);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            ThrowCallbackThrew(nameof(SvgCallbacks.OnTextSpan), span.Ref, exception);
        }
        finally
        {
            context.Close();
        }
    }

    [DoesNotReturn]
    private void ThrowNotInPresentation(ElementRef reference, string kind)
    {
        SvgExportException.Throw(
            _diagnostics,
            DiagnosticDescriptors.PresentationChangedDuringExport,
            "The " + kind + " " + MessageText.Sanitize(reference.ToString()) + " of the display list is not in the presentation.",
            reference);
    }

    [DoesNotReturn]
    private void ThrowCallbackThrew(string callback, ElementRef reference, Exception exception)
    {
        SvgExportException.Throw(
            _diagnostics,
            DiagnosticDescriptors.FormattingCallbackThrew,
            callback + " threw " + exception.GetType().Name + " for " + MessageText.Sanitize(reference.ToString()) + ".",
            reference,
            exception);
    }
}
