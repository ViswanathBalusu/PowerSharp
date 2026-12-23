// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Execution;

/// <summary>
/// Executes the commands of a display list into a surface: walks them in drawing order, keeps the transform, clip and layer state of
/// <see cref="RasterState"/>, draws sub-lists for <c>DrawList</c>, checks cancellation between commands and dispatches every drawing command
/// through one switch to its handler method (spec 25 section 3.2, FR-RAS-002, FR-RAS-003, FR-RAS-006).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RenderToSurface(DisplayList, RenderContext)"/> validates the list first (<see cref="DisplayListValidator"/>, FR-RAS-004), so
/// the walk never meets an unbalanced scope, a dangling resource ID or a sub-list cycle. <c>BeginTag</c>, <c>EndTag</c>,
/// <c>BeginArtifact</c>, <c>EndArtifact</c>, <c>Link</c> and the element annotations draw nothing; an element annotation only names the
/// element that the diagnostics of the commands inside it refer to.
/// </para>
/// <para>
/// <c>DrawList</c> executes the sub-list with its matrix pre-multiplied onto the current transform and inherits the clip and the layer. A
/// sub-list that would be drawn more than <see cref="RasterLimits.MaxRasterLayerDepth"/> sub-lists deep is skipped with <c>PS2502</c>. The
/// sub-lists are entered without recursion, on a frame stack rented from <see cref="ArrayPool{T}.Shared"/>, so a deep chain cannot exhaust
/// the call stack whatever the limit is.
/// </para>
/// <para>
/// The handler methods (<see cref="FillPath"/>, <see cref="StrokePath"/>, <see cref="DrawImage"/>, <see cref="DrawGlyphRun"/> and the clip
/// and layer hooks) are filled in by the drawing tasks of chapter 25; until then they draw nothing. The scope hooks run after the state was
/// pushed and before it is popped, so a hook sees the state of its own scope. An instance has no state of its own and can render any number of
/// pages, also on several threads at once with one <see cref="RenderContext"/> each.
/// </para>
/// <para>
/// A drawing command reaches its handler only through <see cref="HandlerGuards"/>, which skips what cannot change a pixel and reports
/// geometry that is not finite as <c>PS2503</c>; an <see cref="OverflowException"/> from the checked size arithmetic of a handler or hook
/// is reported as <c>PS2502</c> and costs that one command (FR-RAS-381, FR-RAS-382). Nothing else is caught, so that a bug of a handler is
/// not hidden: what can leave a render is a validation <see cref="ArgumentException"/> before the first command, a
/// <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> of the <c>Fail</c> action, an
/// <see cref="OperationCanceledException"/>, and the abort of the diagnostics reporter that the caller asked for.
/// </para>
/// </remarks>
internal class CommandExecutor
{
    /// <summary>
    /// Validates a page and executes its commands into the surface of a context. The context forgets the page and its state returns to the
    /// start when the page completes, fails or is cancelled, so no display list is kept afterwards.
    /// </summary>
    /// <param name="page">The page to render.</param>
    /// <param name="context">The context of the render.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The page violates a rule of <see cref="DisplayListValidator"/>; nothing was drawn.</exception>
    /// <exception cref="InvalidOperationException">The context is executing another page.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The time budget of the operation is spent (PS0512).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException">The operation was asked to abort.</exception>
    internal void RenderToSurface(DisplayList page, RenderContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        DisplayListValidator.Validate(page);
        context.BeginPage(page);
        Frame[]? frames = null;
        try
        {
            Execute(page, context, ref frames);
        }
        finally
        {
            if (frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
            }

            context.EndPage();
        }
    }

    /// <summary>
    /// Executes one sub-list of a page that was validated before, into the surface of a context of its own, as a <c>DrawList</c> of it under
    /// the device transform of that context would: the pattern tiles of <see cref="Paints.PatternTileRenderer"/> are drawn this way
    /// (T25.03.07). The context forgets the page and its state returns to the start when the sub-list completes, fails or is cancelled.
    /// </summary>
    /// <param name="page">The page that holds the sub-list and the resources that its commands use; validated by the caller.</param>
    /// <param name="subList">The sub-list to execute.</param>
    /// <param name="context">The context of the render, not executing a page, with the surface the sub-list draws into.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The context is executing another page.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal void RenderSubList(DisplayList page, PowerSharp.Graphics.Resources.SubListId subList, RenderContext context)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        context.BeginPage(page);
        Frame[]? frames = null;
        try
        {
            context.State.PushSubList(Matrix3x2.Identity);
            Execute(page, context, ref frames, subList.Index);
        }
        finally
        {
            if (frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
            }

            context.EndPage();
        }
    }

    /// <summary>
    /// Executes a range of the commands of a page that was validated before, after replaying the scopes that are open around it: the
    /// raster island renderer draws the subtree of a layer this way (T25.06.01). The context forgets the page and its state returns to
    /// the start when the range completes, fails or is cancelled.
    /// </summary>
    /// <param name="page">The page that holds the commands and the resources that they use; validated by the caller.</param>
    /// <param name="context">The context of the render, not executing a page, with the surface the range draws into.</param>
    /// <param name="scopes">
    /// The indices of the opening commands of the scopes to replay before the range, in drawing order: transforms, clips and element
    /// annotations. Layers, tags and artifacts around the range are not replayed.
    /// </param>
    /// <param name="first">The index of the first command of the range.</param>
    /// <param name="end">The index after the last command of the range.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The context is executing another page.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal void RenderRange(DisplayList page, RenderContext context, ReadOnlySpan<int> scopes, int first, int end)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        context.BeginPage(page);
        Frame[]? frames = null;
        try
        {
            ReadOnlySpan<Command> commands = page.Commands;
            foreach (int index in scopes)
            {
                context.SetPosition(-1, index);
                context.ThrowIfCancellationRequested();
                _ = Dispatch(page, commands[index], page.Payloads, context, out _);
            }

            Execute(page, context, ref frames, -1, first, end);
        }
        finally
        {
            if (frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
            }

            context.EndPage();
        }
    }

    /// <summary>
    /// Executes spans of the commands of a page that was validated before, one after the other, with the state that each span leaves open
    /// carried into the next: the raster island renderer draws the backdrop of a layer, the scopes that are open around it and then the
    /// layer itself this way (T25.06.03). The context forgets the page and its state returns to the start when the last span completes,
    /// fails or is cancelled.
    /// </summary>
    /// <param name="page">The page that holds the commands and the resources that they use; validated by the caller.</param>
    /// <param name="context">The context of the render, not executing a page, with the surface the spans draw into.</param>
    /// <param name="spans">
    /// The spans in execution order, each the first command and the index after its last command. A span may open a scope that a later
    /// span draws in; nothing closes it, so the spans after it run under its state.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The context is executing another page.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal void RenderSpans(DisplayList page, RenderContext context, ReadOnlySpan<(int First, int End)> spans)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        context.BeginPage(page);
        Frame[]? frames = null;
        try
        {
            foreach ((int first, int end) in spans)
            {
                Execute(page, context, ref frames, -1, first, end);
                if (frames is not null)
                {
                    ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
                    frames = null;
                }
            }
        }
        finally
        {
            if (frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
            }

            context.EndPage();
        }
    }

    /// <summary>
    /// Fills a path with a paint. Solid paints are drawn by the <see cref="FillRenderer"/> (T25.01.06); the other paint kinds are filled
    /// in by the paint tasks and draw nothing until then.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void FillPath(RenderContext context, FillPathView command)
    {
        context.Fills.Fill(context, command);
    }

    /// <summary>
    /// Strokes a path. The <see cref="PowerSharp.Rendering.Raster.Strokes.StrokeRasterizer"/> draws it (T25.02.01): the outline of the
    /// shared stroker is filled non-zero through the fill pipeline. The hairline and thin-stroke tasks are filled in by their own tasks;
    /// a hairline draws nothing until then.
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void StrokePath(RenderContext context, StrokePathView command)
    {
        context.Strokes.Stroke(context, command);
    }

    /// <summary>
    /// Draws a raster image: the <see cref="Images.ImageDrawer"/> samples it over its destination parallelogram (T25.04.01). A vector
    /// image does not come here: its sub-list is entered like a <c>DrawList</c> (<see cref="Images.VectorImageDrawer"/>).
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void DrawImage(RenderContext context, DrawImageView command)
    {
        Images.ImageDrawer.Draw(context, command);
    }

    /// <summary>
    /// Draws a glyph run: the <see cref="Text.GlyphRunRenderer"/> fills each glyph outline with its quantized placement (T25.10.01), then
    /// strokes the outlines of the run with the same placement (T25.10.04).
    /// </summary>
    /// <param name="context">The context of the render, with the current state.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void DrawGlyphRun(RenderContext context, DrawGlyphRunView command)
    {
        context.Glyphs.Draw(context, command);
    }

    /// <summary>
    /// Called after the state of a <c>PushClip</c> was pushed: opens the clip on the <see cref="RenderContext.Clips"/> stack, which keeps a
    /// pixel-aligned rectangle as an integer box and builds the coverage mask of any other path lazily, at the first draw (T25.01.07).
    /// </summary>
    /// <param name="context">The context of the render, with the state of the new clip scope.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void PushClip(RenderContext context, PushClipView command)
    {
        context.Clips.Push(context, command);
    }

    /// <summary>
    /// Called after the state of a <c>PushClipGlyphs</c> was pushed: opens the clip of the glyph run on the
    /// <see cref="RenderContext.Clips"/> stack, whose coverage is the union of the glyph outlines of the run placed by
    /// <c>GlyphRunGeometry</c>, built lazily at the first draw like the mask of a <c>PushClip</c> (FR-RAS-073, T25.01.08).
    /// </summary>
    /// <param name="context">The context of the render, with the state of the new clip scope.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void PushClipGlyphs(RenderContext context, PushClipGlyphsView command)
    {
        context.Clips.PushGlyphs(context, command);
    }

    /// <summary>Called before the state of a clip scope is popped: closes the clip and returns its mask to the pool.</summary>
    /// <param name="context">The context of the render, with the state of the clip scope that closes.</param>
    internal virtual void PopClip(RenderContext context)
    {
        context.Clips.Pop();
    }

    /// <summary>
    /// Called after the state of a <c>PushLayer</c> was pushed: sizes the layer, rents its surface and redirects <see cref="RasterState.Target"/>
    /// to it, or skips or flattens the layer (<see cref="Layers.LayerStack.Push"/>, T25.05.01).
    /// </summary>
    /// <param name="context">The context of the render, with the state of the new layer scope.</param>
    /// <param name="command">The fields of the command.</param>
    internal virtual void PushLayer(RenderContext context, PushLayerView command)
    {
        context.Layers.Push(context, command.Parameters);
    }

    /// <summary>
    /// Called before the state of a layer scope is popped: composites the layer onto <see cref="RasterState.LayerParent"/> within the
    /// clip and returns its surface to the pool (<see cref="Layers.LayerStack.Pop"/>, T25.05.01); this executor draws the sub-list of its
    /// soft mask (T25.05.05).
    /// </summary>
    /// <param name="context">The context of the render, with the state of the layer scope that closes.</param>
    internal virtual void PopLayer(RenderContext context)
    {
        context.Layers.Pop(context, this);
    }

    /// <summary>
    /// Draws a sub-list of the page that is being rendered into another surface of the same device space as the current target: the
    /// sub-list of a soft mask (T25.05.05). The sub-list is entered as a <c>DrawList</c> with the identity matrix, so it draws with the
    /// current transform and clip bounds, but the clips that are open do not apply to it: the base box of its clips is the whole of
    /// <paramref name="target"/>. A sub-list that would be drawn more than <see cref="RasterLimits.MaxRasterLayerDepth"/> sub-lists deep is
    /// skipped with <c>PS2502</c>. The state, the clip stack and the position of the context are what they were when the call returns.
    /// </summary>
    /// <param name="context">The context of the render, executing a page.</param>
    /// <param name="subList">The index of the sub-list in the resources of the page.</param>
    /// <param name="target">The surface the sub-list draws into.</param>
    /// <param name="origin">
    /// The pixel of the current target that is pixel (0, 0) of <paramref name="target"/>, which the sub-list then fills without the clip
    /// bounds of the current target, or <see langword="null"/> when the two surfaces have the same origin and extent.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The context is not executing a page.</exception>
    /// <exception cref="OperationCanceledException">The render was cancelled.</exception>
    internal void ExecuteSubList(RenderContext context, int subList, Surface target, (int X, int Y)? origin = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(target);
        DisplayList page = context.Page ?? throw new InvalidOperationException("The render context is not executing a page.");
        RasterState state = context.State;
        int depth = state.SubListDepth + 1;
        if (depth > context.Limits.MaxRasterLayerDepth)
        {
            ReportSubListTooDeep(context, subList, depth);
            return;
        }

        int savedList = context.SubListIndex;
        int savedCommand = context.CommandIndex;
        ClipFrame clips = context.Clips.EnterLayer(new RectClip(0, 0, target.Width, target.Height), RectClip.Of(target.Window));
        Frame[]? frames = null;
        try
        {
            // The sub-list frame pops this entry when it ends, which restores the target.
            state.PushSubList(Matrix3x2.Identity);
            if (origin is { } corner)
            {
                state.RedirectToMask(target, corner.X, corner.Y);
            }
            else
            {
                state.Target = target;
            }

            Execute(page, context, ref frames, subList);
        }
        finally
        {
            if (frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
            }

            context.Clips.ExitLayer(clips);
            context.SetPosition(savedList, savedCommand);
        }
    }

    private static void Grow(ref Frame[] frames)
    {
        Frame[] larger = ArrayPool<Frame>.Shared.Rent(checked(frames.Length * 2));
        Array.Copy(frames, larger, frames.Length);
        ArrayPool<Frame>.Shared.Return(frames, clearArray: true);
        frames = larger;
    }

    private static RectangleF ClipBoundsOf(DisplayList page, PushClipView view, RenderContext context)
    {
        Path path = page.Resources.Paths[view.Path];
        return HandlerGuards.ClipDeviceBounds(context, path);
    }

    internal static void ReportSubListTooDeep(RenderContext context, int subList, int depth)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.RasterLayerLimitReached;
        DiagnosticsReporter reporter = context.Diagnostics;
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        int pageIndex = context.Page!.Info.Index;
        string limit = MessageText.Invariant(context.Limits.MaxRasterLayerDepth);
        string subListText = MessageText.Invariant(subList);
        reporter.Report(
            descriptor,
            context.Location,
            [
                new KeyValuePair<string, string>("limit", nameof(RasterLimits.MaxRasterLayerDepth)),
                new KeyValuePair<string, string>("configured", limit),
                new KeyValuePair<string, string>("observed", MessageText.Invariant(depth)),
                new KeyValuePair<string, string>("subList", subListText),
                new KeyValuePair<string, string>("command", MessageText.Invariant(context.CommandIndex)),
                new KeyValuePair<string, string>("action", "sub-list skipped"),
            ],
            deduplicationKey: string.Concat(MessageText.Invariant(pageIndex), "|DrawList|", subListText),
            elementRef: context.State.ElementRef);
    }

    private static bool IsBackgroundArtifact(Command command)
    {
        return command.Opcode == Opcode.BeginArtifact && command.AsBeginArtifact().Kind == ArtifactKind.Background;
    }

    // The index after the EndArtifact that matches the BeginArtifact at `begin`; the validator has checked that the scopes nest.
    private static int AfterArtifact(ReadOnlySpan<Command> commands, int begin)
    {
        int depth = 0;
        for (int i = begin; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (opcode == Opcode.BeginArtifact)
            {
                depth++;
            }
            else if (opcode == Opcode.EndArtifact && --depth == 0)
            {
                return i + 1;
            }
        }

        return commands.Length;
    }

    // Walks the page and the sub-lists it draws. Each frame is one command stream that is being executed; a DrawList pushes a frame and the
    // end of a sub-list pops it, so the walk needs no recursion.
    // The walk starts with the commands of `first`: -1 for the page, or a sub-list whose state the caller has pushed.
    // `start` and `end` bound the commands of the first stream only; they are the whole stream by default.
    private void Execute(DisplayList page, RenderContext context, ref Frame[]? frames, int first = -1, int start = 0, int end = int.MaxValue)
    {
        ReadOnlySpan<SubList> subLists = page.Resources.SubLists.AsSpan();
        RasterState state = context.State;
        frames = ArrayPool<Frame>.Shared.Rent(8);
        frames[0] = new Frame(first, start);
        int count = 1;
        while (count > 0)
        {
            int listIndex = frames[count - 1].SubList;
            SubList? list = listIndex < 0 ? null : subLists[listIndex];
            ReadOnlySpan<Command> commands = list is null ? page.Commands : list.Commands;
            CommandPayloads payloads = list is null ? page.Payloads : list.Payloads;
            int next = frames[count - 1].Next;
            int entered = -1;
            VectorScope scope = VectorScope.None;
            int limit = count == 1 ? Math.Min(commands.Length, end) : commands.Length;
            while (next < limit)
            {
                context.SetPosition(listIndex, next);
                context.ThrowIfCancellationRequested();
                if (context.SkipBackgroundArtifacts && IsBackgroundArtifact(commands[next]))
                {
                    next = AfterArtifact(commands, next);
                    continue;
                }

                entered = Dispatch(page, commands[next], payloads, context, out scope);
                next++;
                if (entered >= 0)
                {
                    break;
                }
            }

            if (entered >= 0)
            {
                frames[count - 1].Next = next;
                if (count == frames.Length)
                {
                    Frame[] full = frames;
                    Grow(ref full);
                    frames = full;
                }

                frames[count++] = new Frame(entered, 0, scope);
                continue;
            }

            if (listIndex >= 0)
            {
                state.PopSubList();
            }

            CloseVector(context, frames[count - 1].Close);
            count--;
        }
    }

    // Closes the layer and the clip around the sub-list of a vector image (FR-RAS-177).
    private void CloseVector(RenderContext context, VectorScope scope)
    {
        if (scope == VectorScope.None)
        {
            return;
        }

        if (scope == VectorScope.ClipAndLayer)
        {
            try
            {
                PopLayer(context);
            }
            catch (OverflowException exception)
            {
                HandlerGuards.ReportOverflow(context, Opcode.PopLayer, exception);
            }

            context.State.PopLayer();
        }

        PopClip(context);
        context.State.PopClip();
    }

    // Executes one command. Returns the index of the sub-list that a DrawList or a vector image entered (its state is pushed already),
    // or -1; `scope` is what a vector image opened around it.
    private int Dispatch(DisplayList page, Command command, CommandPayloads payloads, RenderContext context, out VectorScope scope)
    {
        scope = VectorScope.None;
        RasterState state = context.State;
        switch (command.Opcode)
        {
            case Opcode.PushTransform:
                state.PushTransform(command.AsPushTransform(payloads).Transform);
                break;
            case Opcode.PopTransform:
                state.PopTransform();
                break;
            case Opcode.PushClip:
                {
                    // The hook of a scope always runs, so that the hook of its end has something to release; a clip that cannot be placed
                    // on the surface is an empty clip (FR-RAS-381).
                    PushClipView view = command.AsPushClip();
                    state.PushClip(ClipBoundsOf(page, view, context));
                    try
                    {
                        PushClip(context, view);
                    }
                    catch (OverflowException exception)
                    {
                        HandlerGuards.ReportOverflow(context, Opcode.PushClip, exception);
                    }

                    break;
                }

            case Opcode.PushClipGlyphs:
                // The bounds of the glyph outlines are measured by the glyph clip handler; the state keeps the outer clip bounds meanwhile.
                state.PushClip(null);
                try
                {
                    PushClipGlyphs(context, command.AsPushClipGlyphs());
                }
                catch (OverflowException exception)
                {
                    HandlerGuards.ReportOverflow(context, Opcode.PushClipGlyphs, exception);
                }

                break;
            case Opcode.PopClip:
                try
                {
                    PopClip(context);
                }
                catch (OverflowException exception)
                {
                    HandlerGuards.ReportOverflow(context, Opcode.PopClip, exception);
                }

                state.PopClip();
                break;
            case Opcode.PushLayer:
                {
                    PushLayerView view = command.AsPushLayer(payloads);
                    state.PushLayer(view.Parameters);
                    try
                    {
                        PushLayer(context, view);
                    }
                    catch (OverflowException exception)
                    {
                        HandlerGuards.ReportOverflow(context, Opcode.PushLayer, exception);
                    }

                    break;
                }

            case Opcode.PopLayer:
                try
                {
                    PopLayer(context);
                }
                catch (OverflowException exception)
                {
                    HandlerGuards.ReportOverflow(context, Opcode.PopLayer, exception);
                }

                state.PopLayer();
                break;

            // A drawing command runs its handler only when its guard allows it: finite geometry, resources that exist, a clip that leaves
            // pixels and device bounds that reach them. A handler that still overflows loses its command, not the render (FR-RAS-381).
            case Opcode.FillPath:
                {
                    FillPathView view = command.AsFillPath();
                    if (HandlerGuards.CanFill(context, view))
                    {
                        try
                        {
                            FillPath(context, view);
                        }
                        catch (OverflowException exception)
                        {
                            HandlerGuards.ReportOverflow(context, Opcode.FillPath, exception);
                        }
                    }

                    break;
                }

            case Opcode.StrokePath:
                {
                    StrokePathView view = command.AsStrokePath();
                    if (HandlerGuards.CanStroke(context, view))
                    {
                        try
                        {
                            StrokePath(context, view);
                        }
                        catch (OverflowException exception)
                        {
                            HandlerGuards.ReportOverflow(context, Opcode.StrokePath, exception);
                        }
                    }

                    break;
                }

            case Opcode.DrawImage:
                {
                    DrawImageView view = command.AsDrawImage(payloads);
                    if (HandlerGuards.CanDrawImage(context, view))
                    {
                        if (page.Resources.Images.TryGet(view.Image, out object? resource) && resource is ImageResource { IsVector: true, Effects.IsEmpty: true } vector)
                        {
                            int depth = state.SubListDepth + 1;
                            if (depth > context.Limits.MaxRasterLayerDepth)
                            {
                                ReportSubListTooDeep(context, vector.VectorContent!.Value.Index, depth);
                                break;
                            }

                            int content = Images.VectorImageDrawer.Enter(context, view, vector, out bool layered);
                            if (content >= 0)
                            {
                                scope = layered ? VectorScope.ClipAndLayer : VectorScope.Clip;
                            }

                            return content;
                        }

                        try
                        {
                            DrawImage(context, view);
                        }
                        catch (OverflowException exception)
                        {
                            HandlerGuards.ReportOverflow(context, Opcode.DrawImage, exception);
                        }
                    }

                    break;
                }

            case Opcode.DrawGlyphRun:
                {
                    DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                    if (!context.SkipGlyphs && HandlerGuards.CanDrawGlyphRun(context, view))
                    {
                        try
                        {
                            DrawGlyphRun(context, view);
                        }
                        catch (OverflowException exception)
                        {
                            HandlerGuards.ReportOverflow(context, Opcode.DrawGlyphRun, exception);
                        }
                    }

                    break;
                }

            case Opcode.DrawList:
                {
                    DrawListView view = command.AsDrawList(payloads);
                    int depth = state.SubListDepth + 1;
                    if (depth > context.Limits.MaxRasterLayerDepth)
                    {
                        ReportSubListTooDeep(context, view.SubList.Index, depth);
                        break;
                    }

                    state.PushSubList(view.Transform);
                    return view.SubList.Index;
                }

            case Opcode.BeginElement:
                state.PushElement(command.AsBeginElement(payloads).ElementRef);
                break;
            case Opcode.EndElement:
                state.PopElement();
                break;
            default:
                // BeginTag, EndTag, BeginArtifact, EndArtifact and Link carry structure and hyperlinks for other backends and draw nothing
                // (FR-RAS-002). The validator has rejected every other opcode.
                break;
        }

        return -1;
    }

    private enum VectorScope
    {
        None,
        Clip,
        ClipAndLayer,
    }

    // One command stream being executed: the sub-list (-1 for the page), the index of its next command and what closes when it ends.
    private record struct Frame(int SubList, int Next, VectorScope Close = VectorScope.None);
}
