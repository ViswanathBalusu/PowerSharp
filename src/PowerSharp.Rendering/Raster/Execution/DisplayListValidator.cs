// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Raster.Execution;

/// <summary>
/// Checks a display list before the rasterizer draws it (spec 25, FR-RAS-004): the scopes of the command stream and of every sub-list that
/// it reaches are balanced and properly nested, every resource ID indexes an existing resource of its own kind, every payload index lies
/// in the side tables, and the sub-lists do not refer to each other in a cycle.
/// </summary>
/// <remarks>
/// <para>
/// The builder enforces these rules for the lists it creates (FR-DLS-010); this check protects the rasterizer from lists that a decoder
/// produced from damaged input, so that the executor never indexes outside a table, never pops an empty stack and never recurses without
/// end. A violation throws <see cref="ArgumentException"/> before the first command is executed, so no pixel has been written. The message
/// names the command index (and the sub-list, when the command is inside one), the opcode and the offending ID.
/// </para>
/// <para>
/// The pass visits every command of the page and of every sub-list that the page reaches exactly once, so it takes O(commands) time. It
/// allocates nothing when the list is valid: the scope stack, the sub-list states and the traversal stack are rented from
/// <see cref="ArrayPool{T}.Shared"/> and returned afterwards. Sub-lists that no command, paint or mask reaches are not read. The sub-list
/// references are followed without recursion, so a long chain of sub-lists cannot exhaust the stack.
/// </para>
/// <para>
/// The IDs inside the paints of the paint table (the image or sub-list of a pattern, the image of an image paint and the boundary of a
/// shape gradient) are checked too, and so are the IDs inside the layer parameters (clip path, soft-mask sub-list and the paint of a fill
/// overlay), because the rasterizer follows them.
/// </para>
/// </remarks>
internal static class DisplayListValidator
{
    /// <summary>Checks a display list.</summary>
    /// <param name="page">The page to check.</param>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The page violates a rule above; <see cref="ArgumentException.ParamName"/> is <c>page</c> and the message names the command, the opcode and the ID.
    /// </exception>
    internal static void Validate(DisplayList page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Validate(page.Commands, page.Payloads, page.Resources, nameof(page));
    }

    /// <summary>Checks a command stream with its side tables and resource tables.</summary>
    /// <typeparam name="TPath">The path resource type.</typeparam>
    /// <typeparam name="TPaint">The paint resource type.</typeparam>
    /// <typeparam name="TStroke">The stroke style resource type.</typeparam>
    /// <typeparam name="TImage">The image resource type.</typeparam>
    /// <typeparam name="TGlyphRun">The glyph run resource type.</typeparam>
    /// <typeparam name="TLink">The link target resource type.</typeparam>
    /// <typeparam name="TTag">The structure tag resource type.</typeparam>
    /// <param name="commands">The commands of the page in drawing order.</param>
    /// <param name="payloads">The side tables of <paramref name="commands"/>.</param>
    /// <param name="resources">The resource tables that the resource IDs of the commands (and of every sub-list) index.</param>
    /// <param name="paramName">The parameter name of the <see cref="ArgumentException"/> that reports a violation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> or <paramref name="resources"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The stream violates a rule of the class description.</exception>
    internal static void Validate<TPath, TPaint, TStroke, TImage, TGlyphRun, TLink, TTag>(
        ReadOnlySpan<Command> commands,
        CommandPayloads payloads,
        DisplayListResources<TPath, TPaint, TStroke, TImage, TGlyphRun, SubList, TLink, TTag> resources,
        string paramName = "commands")
        where TPaint : Paint
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(resources);

        var counts = new Counts(
            resources.PathCount,
            resources.PaintCount,
            resources.StrokeCount,
            resources.ImageCount,
            resources.GlyphRunCount,
            resources.SubListCount,
            resources.LinkCount,
            resources.TagCount);
        var pass = new Pass(
            commands,
            payloads,
            ReadOnlySpan<Paint>.CastUp(resources.Paints.AsSpan()),
            resources.SubLists.AsSpan(),
            counts,
            VectorContents(resources.Images.AsSpan()),
            paramName);
        try
        {
            pass.Run();
        }
        finally
        {
            pass.Release();
        }
    }

    // The sub-list of each vector image, −1 for a raster image; null when no image is a vector image. DrawImage follows it like DrawList
    // (FR-RAS-177), so it takes part in the cycle check.
    private static int[]? VectorContents<TImage>(ReadOnlySpan<TImage> images)
    {
        int[]? contents = null;
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i] is PowerSharp.Graphics.Images.ImageResource { VectorContent: { } content })
            {
                if (contents is null)
                {
                    contents = new int[images.Length];
                    Array.Fill(contents, -1);
                }

                contents[i] = content.Index;
            }
        }

        return contents;
    }

    private readonly record struct Counts(int Paths, int Paints, int Strokes, int Images, int GlyphRuns, int SubLists, int Links, int Tags);

    private readonly record struct ScopeEntry(Opcode Opening, int CommandIndex);

    // One level of the traversal of the sub-list graph: the sub-list (-1 for the page itself) and the part of the shared edge list that
    // has not been followed yet.
    private record struct Frame(int Node, int Cursor, int End);

    private ref struct Pass
    {
        private const byte Unvisited = 0;
        private const byte InProgress = 1;
        private const byte Done = 2;

        private readonly ReadOnlySpan<Command> _commands;
        private readonly CommandPayloads _payloads;
        private readonly ReadOnlySpan<Paint> _paints;
        private readonly ReadOnlySpan<SubList> _subLists;
        private readonly Counts _counts;
        private readonly int[]? _vectorContents;
        private readonly string _paramName;

        private ScopeEntry[]? _scopes;
        private int _scopeCount;
        private int[]? _edges;
        private int _edgeCount;
        private byte[]? _states;
        private Frame[]? _frames;

        internal Pass(
            ReadOnlySpan<Command> commands,
            CommandPayloads payloads,
            ReadOnlySpan<Paint> paints,
            ReadOnlySpan<SubList> subLists,
            Counts counts,
            int[]? vectorContents,
            string paramName)
        {
            _vectorContents = vectorContents;
            _commands = commands;
            _payloads = payloads;
            _paints = paints;
            _subLists = subLists;
            _counts = counts;
            _paramName = paramName;
        }

        internal void Release()
        {
            if (_scopes is not null)
            {
                ArrayPool<ScopeEntry>.Shared.Return(_scopes);
                _scopes = null;
            }

            if (_edges is not null)
            {
                ArrayPool<int>.Shared.Return(_edges);
                _edges = null;
            }

            if (_states is not null)
            {
                ArrayPool<byte>.Shared.Return(_states);
                _states = null;
            }

            if (_frames is not null)
            {
                ArrayPool<Frame>.Shared.Return(_frames);
                _frames = null;
            }
        }

        internal void Run()
        {
            CheckPaintTable();
            ScanStream(_commands, _payloads, -1);
            if (_edgeCount == 0)
            {
                return;
            }

            // Sub-lists are scanned when the traversal first reaches them, so each is read once. A sub-list that is in progress is on the
            // traversal stack, so a reference to it is a cycle.
            _states = ArrayPool<byte>.Shared.Rent(_subLists.Length);
            Array.Clear(_states, 0, _subLists.Length);
            _frames = ArrayPool<Frame>.Shared.Rent(_subLists.Length + 1);
            int top = 0;
            _frames[top++] = new Frame(-1, 0, _edgeCount);
            while (top > 0)
            {
                ref Frame frame = ref _frames[top - 1];
                if (frame.Cursor == frame.End)
                {
                    if (frame.Node >= 0)
                    {
                        _states[frame.Node] = Done;
                    }

                    top--;
                    continue;
                }

                int child = _edges![frame.Cursor++];
                if (_states[child] != Unvisited)
                {
                    continue;
                }

                _states[child] = InProgress;
                int begin = _edgeCount;
                SubList list = _subLists[child];
                ScanStream(list.Commands, list.Payloads, child);
                _frames[top++] = new Frame(child, begin, _edgeCount);
            }
        }

        private readonly void CheckPaintTable()
        {
            for (int i = 0; i < _paints.Length; i++)
            {
                switch (_paints[i])
                {
                    case ImagePaint image:
                        RequirePaintReference(i, "image", image.Image.Index, _counts.Images);
                        break;
                    case PatternPaint pattern:
                        if (pattern.TileSubList is { } tile)
                        {
                            RequirePaintReference(i, "sub-list", tile.Index, _counts.SubLists);
                        }

                        if (pattern.TileImage is { } tileImage)
                        {
                            RequirePaintReference(i, "image", tileImage.Index, _counts.Images);
                        }

                        break;
                    case ShapeGradientPaint shape:
                        RequirePaintReference(i, "path", shape.Boundary.Index, _counts.Paths);
                        break;
                    default:
                        break;
                }
            }
        }

        private readonly void RequirePaintReference(int paint, string kind, int index, int count)
        {
            if ((uint)index >= (uint)count)
            {
                throw Reject(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"Paint {paint} ({_paints[paint].Kind}) refers to {kind} ID {index}, which does not exist; the display list has {count} {kind}s."));
            }
        }

        // Checks the commands of one stream (the page or a sub-list) and appends the sub-lists it refers to, that are still unvisited, to
        // the edge list.
        private void ScanStream(ReadOnlySpan<Command> commands, CommandPayloads payloads, int node)
        {
            _scopeCount = 0;
            for (int i = 0; i < commands.Length; i++)
            {
                Command command = commands[i];
                Opcode opcode = command.Opcode;
                switch (opcode)
                {
                    case Opcode.PushTransform:
                        try
                        {
                            _ = command.AsPushTransform(payloads);
                        }
                        catch (ArgumentException exception)
                        {
                            throw PayloadFailure(node, i, command, exception);
                        }

                        Push(opcode, i);
                        break;
                    case Opcode.PushClip:
                        {
                            PushClipView view = command.AsPushClip();
                            RequireFillRule(view.FillRule, node, i, opcode);
                            Require(view.Path.Index, _counts.Paths, "path", node, i, opcode);
                            Push(opcode, i);
                            break;
                        }

                    case Opcode.PushClipGlyphs:
                        Require(command.AsPushClipGlyphs().GlyphRun.Index, _counts.GlyphRuns, "glyph run", node, i, opcode);
                        Push(opcode, i);
                        break;
                    case Opcode.PushLayer:
                        CheckLayer(command, payloads, node, i);
                        Push(opcode, i);
                        break;
                    case Opcode.FillPath:
                        {
                            FillPathView view = command.AsFillPath();
                            RequireFillRule(view.FillRule, node, i, opcode);
                            Require(view.Path.Index, _counts.Paths, "path", node, i, opcode);
                            CheckPaint(view.Paint, node, i, opcode);
                            break;
                        }

                    case Opcode.StrokePath:
                        {
                            StrokePathView view = command.AsStrokePath();
                            Require(view.Path.Index, _counts.Paths, "path", node, i, opcode);
                            Require(view.Stroke.Index, _counts.Strokes, "stroke style", node, i, opcode);
                            CheckPaint(view.Paint, node, i, opcode);
                            break;
                        }

                    case Opcode.DrawImage:
                        {
                            DrawImageView view;
                            try
                            {
                                view = command.AsDrawImage(payloads);
                            }
                            catch (ArgumentException exception)
                            {
                                throw PayloadFailure(node, i, command, exception);
                            }

                            Require(view.Image.Index, _counts.Images, "image", node, i, opcode);
                            if (_vectorContents is not null && _vectorContents[view.Image.Index] >= 0)
                            {
                                AddEdge(_vectorContents[view.Image.Index], node, i, opcode);
                            }

                            break;
                        }

                    case Opcode.DrawGlyphRun:
                        {
                            DrawGlyphRunView view;
                            try
                            {
                                view = command.AsDrawGlyphRun(payloads);
                            }
                            catch (ArgumentException exception)
                            {
                                throw PayloadFailure(node, i, command, exception);
                            }

                            Require(view.GlyphRun.Index, _counts.GlyphRuns, "glyph run", node, i, opcode);
                            if (view.FillPaint is { } fill)
                            {
                                CheckPaint(fill, node, i, opcode);
                            }

                            if (view.Stroke is { } stroke)
                            {
                                Require(stroke.Index, _counts.Strokes, "stroke style", node, i, opcode);
                            }

                            if (view.StrokePaint is { } strokePaint)
                            {
                                CheckPaint(strokePaint, node, i, opcode);
                            }

                            break;
                        }

                    case Opcode.DrawList:
                        {
                            DrawListView view;
                            try
                            {
                                view = command.AsDrawList(payloads);
                            }
                            catch (ArgumentException exception)
                            {
                                throw PayloadFailure(node, i, command, exception);
                            }

                            AddEdge(view.SubList.Index, node, i, opcode);
                            break;
                        }

                    case Opcode.BeginTag:
                        Require(command.AsBeginTag().Tag.Index, _counts.Tags, "structure tag", node, i, opcode);
                        Push(opcode, i);
                        break;
                    case Opcode.BeginArtifact:
                        {
                            ArtifactKind kind = command.AsBeginArtifact().Kind;
                            if (kind is not (ArtifactKind.Background or ArtifactKind.Pagination or ArtifactKind.Layout))
                            {
                                throw Reject(
                                    string.Create(CultureInfo.InvariantCulture, $"{Where(node, i, opcode)}: the artifact kind {(int)kind} is not defined."));
                            }

                            Push(opcode, i);
                            break;
                        }

                    case Opcode.Link:
                        {
                            LinkView view = command.AsLink();
                            Require(view.Region.Index, _counts.Paths, "path", node, i, opcode);
                            Require(view.Target.Index, _counts.Links, "link target", node, i, opcode);
                            break;
                        }

                    case Opcode.BeginElement:
                        try
                        {
                            _ = command.AsBeginElement(payloads);
                        }
                        catch (ArgumentException exception)
                        {
                            throw PayloadFailure(node, i, command, exception);
                        }

                        Push(opcode, i);
                        break;
                    case Opcode.PopTransform:
                    case Opcode.PopClip:
                    case Opcode.PopLayer:
                    case Opcode.EndTag:
                    case Opcode.EndArtifact:
                    case Opcode.EndElement:
                        Pop(opcode, node, i);
                        break;
                    default:
                        throw Reject(string.Create(CultureInfo.InvariantCulture, $"{Where(node, i, opcode)}: the opcode {(byte)opcode} is not defined."));
                }
            }

            if (_scopeCount != 0)
            {
                throw Reject(DescribeOpenScopes(node));
            }
        }

        private void CheckLayer(Command command, CommandPayloads payloads, int node, int index)
        {
            LayerParams parameters;
            try
            {
                parameters = command.AsPushLayer(payloads).Parameters;
            }
            catch (ArgumentException exception)
            {
                throw PayloadFailure(node, index, command, exception);
            }

            if (parameters.ClipPathId is { } clip)
            {
                Require(clip.Index, _counts.Paths, "path", node, index, Opcode.PushLayer);
            }

            if (parameters.Mask is { } mask)
            {
                AddEdge(mask.SubList.Index, node, index, Opcode.PushLayer);
            }

            if (parameters.Effects is { } effects)
            {
                foreach (Effect effect in effects.AsSpan())
                {
                    if (effect is FillOverlayEffect overlay)
                    {
                        CheckPaint(overlay.Paint, node, index, Opcode.PushLayer);
                    }
                }
            }
        }

        // A paint must exist; a pattern paint with a sub-list tile draws that sub-list, so it is an edge of the sub-list graph.
        private void CheckPaint(PaintId paint, int node, int index, Opcode opcode)
        {
            Require(paint.Index, _counts.Paints, "paint", node, index, opcode);
            if (_paints[paint.Index] is PatternPaint { TileSubList: { } tile })
            {
                AddEdge(tile.Index, node, index, opcode);
            }
        }

        private void AddEdge(int subList, int node, int index, Opcode opcode)
        {
            Require(subList, _counts.SubLists, "sub-list", node, index, opcode);
            byte state = _states is null ? Unvisited : _states[subList];
            if (state == InProgress)
            {
                throw Reject(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Where(node, index, opcode)}: sub-list {subList} is being drawn already, so the sub-lists refer to each other in a cycle."));
            }

            if (state != Unvisited)
            {
                return;
            }

            if (_edges is null)
            {
                _edges = ArrayPool<int>.Shared.Rent(16);
            }
            else if (_edgeCount == _edges.Length)
            {
                int[] larger = ArrayPool<int>.Shared.Rent(checked(_edges.Length * 2));
                Array.Copy(_edges, larger, _edgeCount);
                ArrayPool<int>.Shared.Return(_edges);
                _edges = larger;
            }

            _edges[_edgeCount++] = subList;
        }

        private readonly void Require(int id, int count, string kind, int node, int index, Opcode opcode)
        {
            if ((uint)id >= (uint)count)
            {
                throw Reject(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Where(node, index, opcode)}: {kind} ID {id} does not exist; the display list has {count} {kind}s."));
            }
        }

        private readonly void RequireFillRule(FillRule rule, int node, int index, Opcode opcode)
        {
            if (rule is not (FillRule.NonZero or FillRule.EvenOdd))
            {
                throw Reject(string.Create(CultureInfo.InvariantCulture, $"{Where(node, index, opcode)}: the fill rule {(int)rule} is not defined."));
            }
        }

        private void Push(Opcode opening, int index)
        {
            if (_scopes is null)
            {
                _scopes = ArrayPool<ScopeEntry>.Shared.Rent(16);
            }
            else if (_scopeCount == _scopes.Length)
            {
                ScopeEntry[] larger = ArrayPool<ScopeEntry>.Shared.Rent(checked(_scopes.Length * 2));
                Array.Copy(_scopes, larger, _scopeCount);
                ArrayPool<ScopeEntry>.Shared.Return(_scopes);
                _scopes = larger;
            }

            _scopes[_scopeCount++] = new ScopeEntry(opening, index);
        }

        private void Pop(Opcode closing, int node, int index)
        {
            if (_scopeCount == 0)
            {
                throw Reject(
                    string.Create(CultureInfo.InvariantCulture, $"{Where(node, index, closing)}: there is no open scope to close."));
            }

            ScopeEntry innermost = _scopes![_scopeCount - 1];
            Opcode expected = ClosingOf(innermost.Opening);
            if (expected != closing)
            {
                throw Reject(
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"{Where(node, index, closing)}: it does not match the innermost open scope {innermost.Opening} (command {innermost.CommandIndex}), which {expected} closes."));
            }

            _scopeCount--;
        }

        private readonly string DescribeOpenScopes(int node)
        {
            var text = new StringBuilder();
            text.Append(CultureInfo.InvariantCulture, $"{StreamName(node)}: {_scopeCount} {(_scopeCount == 1 ? "scope is" : "scopes are")} still open at the end, innermost first: ");
            for (int i = _scopeCount - 1; i >= 0; i--)
            {
                if (i != _scopeCount - 1)
                {
                    text.Append(", ");
                }

                text.Append(CultureInfo.InvariantCulture, $"{_scopes![i].Opening} (command {_scopes[i].CommandIndex})");
            }

            text.Append('.');
            return text.ToString();
        }

        private static Opcode ClosingOf(Opcode opening)
        {
            return opening switch
            {
                Opcode.PushTransform => Opcode.PopTransform,
                Opcode.PushClip or Opcode.PushClipGlyphs => Opcode.PopClip,
                Opcode.PushLayer => Opcode.PopLayer,
                Opcode.BeginTag => Opcode.EndTag,
                Opcode.BeginArtifact => Opcode.EndArtifact,
                _ => Opcode.EndElement,
            };
        }

        private static string StreamName(int node)
        {
            return node < 0 ? "The command stream" : string.Create(CultureInfo.InvariantCulture, $"Sub-list {node}");
        }

        private static string Where(int node, int index, Opcode opcode)
        {
            return node < 0
                ? string.Create(CultureInfo.InvariantCulture, $"Command {index} ({opcode})")
                : string.Create(CultureInfo.InvariantCulture, $"Sub-list {node}, command {index} ({opcode})");
        }

        private readonly ArgumentException PayloadFailure(int node, int index, Command command, ArgumentException inner)
        {
            return new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"{Where(node, index, command.Opcode)}: {command} refers to a payload entry that the side tables do not hold. {inner.Message}"),
                _paramName,
                inner);
        }

        private readonly ArgumentException Reject(string message)
        {
            return new ArgumentException(message, _paramName);
        }
    }
}
