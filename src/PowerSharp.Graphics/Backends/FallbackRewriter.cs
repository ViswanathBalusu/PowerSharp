// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// Applies a <see cref="FallbackPlan"/>: rewrites a page into the display list that a backend with the planned capabilities receives,
/// replacing every construct it cannot draw by the fallback of spec 03 section 5.2 (FR-DLS-073, FR-DLS-070).
/// </summary>
/// <remarks>
/// <para><b>Rules.</b> Each entry of the plan is applied with its <see cref="FallbackRule"/>:</para>
/// <list type="bullet">
/// <item><description>
/// <see cref="FallbackRule.LayerIsland"/> (effects, soft masks, isolation, and composite operators inside an isolated group, whose
/// island is that group) and <see cref="FallbackRule.BackdropIsland"/> (blend modes, and composite operators of a layer that no
/// isolated group holds, FR-DLS-079):
/// the layer, from its <c>PushLayer</c> to its <c>PopLayer</c>, becomes one <c>DrawImage</c> of an <see cref="IslandImageResource"/> that
/// references the layer in the planned page with the bounds of <see cref="IslandBounds"/>; a backdrop island also renders the backdrop
/// under the layer (FR-DLS-076). The backend resolves the image through its <see cref="IRasterIslandRenderer"/>.
/// </description></item>
/// <item><description>
/// <see cref="FallbackRule.FillIsland"/> (rect, shape and sweep gradients): the fill, or the stroke, that uses the paint becomes an island
/// of that fill alone, clipped to its path by the renderer; a stroke of the same shape is a command of its own and stays vector. A glyph
/// run that is filled with such a paint and stroked with another keeps its stroke vector too: the island then references a small list
/// of its own that draws the fill alone.
/// </description></item>
/// <item><description>
/// <see cref="FallbackRule.TileExpansion"/> (pattern paints, and image paints that tile): the paint is expanded into a clip to the
/// painted geometry (the path, the glyph outlines, or the outline of the stroke) and one command per tile that covers the bounds of
/// that geometry: a <c>DrawList</c> of the tile sub-list clipped to its tile rectangle, or a <c>DrawImage</c> of the tile image, mirrored
/// for the flip modes. When more than <see cref="MaxPatternTiles"/> tiles would be needed, or the tiles cannot be computed (a hairline
/// stroke, an image paint whose image is not an <see cref="ImageResource"/>), the command becomes an island instead.
/// </description></item>
/// <item><description>
/// <see cref="FallbackRule.GlyphOutlines"/> (<see cref="BackendCapabilities.TextAsGlyphs"/>): a glyph run becomes a fill of its outline
/// (<see cref="GlyphRunGeometry.GetOutline(GlyphRun)"/>, non-zero rule) with its fill paint and a stroke of the outline with its stroke
/// and stroke paint; a glyph clip becomes a clip to the outline. The paint rules apply to the new fill and stroke as well.
/// </description></item>
/// <item><description><see cref="FallbackRule.Ignore"/> (links, structure tags and artifacts): the commands are left out.</description></item>
/// </list>
/// <para>
/// <b>Nesting.</b> An island covers the constructs inside it, whatever they need. A sub-list is rewritten once with the rules of its own
/// entries; a sub-list that needs an island (directly, or through a sub-list, a tile or a mask it uses) has no place on the page by
/// itself, so the page command that draws it, the <c>DrawList</c>, the fill whose pattern uses it as a tile or the layer whose soft mask
/// it is, becomes the island. Links, structure tags, artifacts and element annotations inside an island are kept, after the island image
/// is drawn at the first drawing command of the range, so hyperlinks and the logical structure survive the rasterization.
/// </para>
/// <para>
/// <b>Output.</b> The rewritten list has the page size, background and description of the planned page and is built with
/// <see cref="DisplayListBuilder"/> under <see cref="PlannerOptions.Limits"/>, so its resources are interned and its commands have bounds.
/// The resolution of islands is <see cref="PlannerOptions.IslandDpi"/>, lowered to the pixel limit with <c>PS0301</c> to
/// <see cref="PlannerOptions.Diagnostics"/> (FR-DLS-075). The rewrite is deterministic: the same plan and options give a structurally
/// equal list on every platform and run. Island images are entries of the image table that are not <see cref="ImageResource"/>s.
/// </para>
/// <para>
/// <b>Reporting.</b> Every fallback that the rewrite applies is reported as info diagnostic <c>PS0302</c> and counted by the counter
/// <c>powersharp.render.fallbacks</c> (<see cref="FallbackReporting"/>, FR-DLS-077); a construct that an island covers is not applied
/// on its own and is not reported.
/// </para>
/// </remarks>
public static class FallbackRewriter
{
    /// <summary>The most tiles that a pattern or tiled image paint is expanded into; a paint that needs more is drawn as a raster island.</summary>
    public const int MaxPatternTiles = 10_000;

    /// <summary>Rewrites the page of a plan for the backend it was planned for.</summary>
    /// <param name="plan">The plan, from <see cref="FallbackPlanner.Plan"/>.</param>
    /// <param name="options">The resolution of islands, the limits and the diagnostics, or <see langword="null"/> for <see cref="PlannerOptions.Default"/>.</param>
    /// <returns>The list that the backend receives: <see cref="FallbackPlan.List"/> itself when the plan is empty, otherwise a new list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The rewritten list exceeds a limit of <see cref="PlannerOptions.Limits"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException">A diagnostic of the rewrite (<c>PS0301</c>, <c>PS0302</c>) aborted the operation.</exception>
    public static DisplayList Rewrite(FallbackPlan plan, PlannerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.IsEmpty)
        {
            return plan.List;
        }

        return new Rewriting(plan, options ?? PlannerOptions.Default).Run();
    }

    // The rules of spec 03 section 5.2 as flags, so that a command with several entries is handled at once.
    [Flags]
    private enum Rules
    {
        None = 0,
        Layer = 1,
        Backdrop = 2,
        Fill = 4,
        Tiles = 8,
        Glyphs = 16,
        Ignore = 32,
    }

    // What becomes of the fill or the stroke of a drawing command.
    private enum Treatment
    {
        Plain,
        Island,
        Tiles,
    }

    // Whether a sub-list needs a raster island somewhere inside, and for what.
    private struct IslandNeed
    {
        public bool Needed;
        public bool Backdrop;
        public BackendCapabilities Capabilities;

        public void Add(IslandNeed other)
        {
            if (other.Needed)
            {
                Add(other.Backdrop, other.Capabilities);
            }
        }

        public void Add(bool backdrop, BackendCapabilities capabilities)
        {
            Needed = true;
            Backdrop |= backdrop;
            Capabilities |= capabilities;
        }
    }

    // The tiles of a pattern or image paint that cover a fill, in tiling space; Columns * Rows is at most MaxPatternTiles.
    private readonly record struct TileGrid(
        Matrix3x2 Transform,
        double OriginX,
        double OriginY,
        double Width,
        double Height,
        long FirstColumn,
        long FirstRow,
        int Columns,
        int Rows,
        bool MirrorX,
        bool MirrorY)
    {
        public bool IsEmpty => Columns <= 0 || Rows <= 0;
    }

    // The fill or the stroke of a drawing command and what becomes of it.
    private struct Part
    {
        public Treatment Treatment;
        public BackendCapabilities Capabilities;
        public bool Backdrop;
        public TileGrid Grid;
        public Path? StrokeOutline;
    }

    // A FillPath, StrokePath or DrawGlyphRun split into its fill and its stroke.
    private struct Draw
    {
        public Opcode Opcode;
        public PathId SourcePath;
        public FillRule FillRule;
        public GlyphRunId Run;
        public GlyphRun? GlyphRun;
        public bool AsOutline;
        public Path? Outline;
        public PaintId? FillPaint;
        public StrokeId? Stroke;
        public PaintId? StrokePaint;
        public Part Fill;
        public Part StrokePart;

        public readonly bool IsText => Opcode == Opcode.DrawGlyphRun && !AsOutline;
    }

    // One rewrite of one page. Maps hold target index + 1, so that the default 0 means "not copied yet".
    private sealed class Rewriting
    {
        private static readonly RectangleF s_unitRect = new(0f, 0f, 1f, 1f);

        private readonly DisplayList _page;
        private readonly DisplayListResources<Path, Paint, StrokeStyle, object, object, SubList, object, object> _resources;
        private readonly PlannerOptions _options;
        private readonly long _pixelLimit;
        private readonly Dictionary<long, BackendCapabilities> _entries = [];
        private HashSet<long>? _backdropEntries;
        private readonly DisplayListBuilder _target;
        private readonly int[] _paths;
        private readonly int[] _strokes;
        private readonly int[] _paints;
        private readonly int[] _images;
        private readonly int[] _glyphRuns;
        private readonly int[] _links;
        private readonly int[] _tags;
        private readonly int[] _subLists;
        private readonly int[] _tileWrappers;
        private readonly IslandNeed[] _needs;
        private int _analyzed;
        private int _analyzing = -1;

        public Rewriting(FallbackPlan plan, PlannerOptions options)
        {
            _page = plan.List;
            _resources = _page.Resources;
            _options = options;
            _pixelLimit = options.IslandPixelLimit;
            foreach (FallbackEntry entry in plan.Entries)
            {
                long key = Key(entry.SubList, entry.CommandIndex);
                _entries[key] = (_entries.TryGetValue(key, out BackendCapabilities known) ? known : BackendCapabilities.None) | entry.Capability;
                if (entry.Rule == FallbackRule.BackdropIsland && FallbackPlanner.RuleFor(entry.Capability) != FallbackRule.BackdropIsland)
                {
                    (_backdropEntries ??= []).Add(key);
                }
            }

            _target = new DisplayListBuilder(_page.PageSize, _page.Info, _page.Background, options.Diagnostics, options.Limits);
            _target.EnsureCapacity(_page.CommandCount, Math.Max(_resources.PathCount, _resources.PaintCount));
            _paths = new int[_resources.PathCount];
            _strokes = new int[_resources.StrokeCount];
            _paints = new int[_resources.PaintCount];
            _images = new int[_resources.ImageCount];
            _glyphRuns = new int[_resources.GlyphRunCount];
            _links = new int[_resources.LinkCount];
            _tags = new int[_resources.TagCount];
            _subLists = new int[_resources.SubListCount];
            _tileWrappers = new int[_resources.PaintCount];
            _needs = new IslandNeed[_resources.SubListCount];
        }

        public DisplayList Run()
        {
            Walk(_target, null, _page.Commands, _page.Payloads);
            return _target.Build();
        }

        // ------------------------------------------------------------------ plan lookup

        private static long Key(SubListId? scope, int index)
        {
            return ((long)((scope?.Index ?? -1) + 1) << 32) | (uint)index;
        }

        private BackendCapabilities CapabilitiesAt(SubListId? scope, int index)
        {
            return _entries.TryGetValue(Key(scope, index), out BackendCapabilities capabilities) ? capabilities : BackendCapabilities.None;
        }

        // The rules of the entries at a command: those of the capabilities, and the backdrop rule of an entry that the planner gave it
        // although the capability's own rule is a plain island (a composite operator of a layer that no isolated group holds).
        private Rules RulesAt(SubListId? scope, int index, BackendCapabilities capabilities)
        {
            Rules rules = RulesOf(capabilities);
            if (_backdropEntries is { } backdrop && backdrop.Contains(Key(scope, index)))
            {
                rules |= Rules.Backdrop;
            }

            return rules;
        }

        private static Rules RulesOf(BackendCapabilities capabilities)
        {
            Rules rules = Rules.None;
            for (int bit = 0; bit < 31; bit++)
            {
                var flag = (BackendCapabilities)(1 << bit);
                if ((capabilities & flag) != 0)
                {
                    rules |= RuleOf(flag);
                }
            }

            return rules;
        }

        private static Rules RuleOf(BackendCapabilities flag)
        {
            return FallbackPlanner.RuleFor(flag) switch
            {
                FallbackRule.LayerIsland => Rules.Layer,
                FallbackRule.BackdropIsland => Rules.Backdrop,
                FallbackRule.FillIsland => Rules.Fill,
                FallbackRule.TileExpansion => Rules.Tiles,
                FallbackRule.GlyphOutlines => Rules.Glyphs,
                _ => Rules.Ignore,
            };
        }

        // The capabilities among the given ones whose rule rasterizes a whole layer.
        private static BackendCapabilities LayerCapabilities(BackendCapabilities capabilities)
        {
            BackendCapabilities result = BackendCapabilities.None;
            for (int bit = 0; bit < 31; bit++)
            {
                var flag = (BackendCapabilities)(1 << bit);
                if ((capabilities & flag) != 0 && (RuleOf(flag) & (Rules.Layer | Rules.Backdrop)) != 0)
                {
                    result |= flag;
                }
            }

            return result;
        }

        // ------------------------------------------------------------------ command streams

        // Rewrites the commands of the page (scope null) or of a sub-list into a builder. Only the page has a place for islands; in a
        // sub-list a construct that would need one is copied as it is, which happens only for content that no analyzed path reaches
        // (the paint of a fill-overlay effect).
        private void Walk(DisplayListBuilder builder, SubListId? scope, ReadOnlySpan<Command> commands, CommandPayloads payloads)
        {
            var open = new List<bool>();
            bool onPage = scope is null;
            for (int i = 0; i < commands.Length; i++)
            {
                Command command = commands[i];
                BackendCapabilities capabilities = CapabilitiesAt(scope, i);
                Rules rules = RulesAt(scope, i, capabilities);
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        builder.PushTransform(command.AsPushTransform(payloads).Transform);
                        open.Add(true);
                        break;
                    case Opcode.PushClip:
                        {
                            PushClipView clip = command.AsPushClip();
                            builder.PushClip(MapPath(clip.Path), clip.FillRule, clip.Antialias);
                            open.Add(true);
                            break;
                        }

                    case Opcode.PushClipGlyphs:
                        if (PushGlyphClip(builder, command.AsPushClipGlyphs().GlyphRun, (rules & Rules.Glyphs) != 0))
                        {
                            Applied(scope, i, capabilities & BackendCapabilities.TextAsGlyphs);
                        }

                        open.Add(true);
                        break;
                    case Opcode.PushLayer:
                        {
                            LayerParams layer = command.AsPushLayer(payloads).Parameters;
                            if (onPage && TryLayerIsland(builder, i, layer, capabilities, rules, out int end))
                            {
                                i = end;
                                break;
                            }

                            builder.PushLayer(MapLayer(layer));
                            open.Add(true);
                            break;
                        }

                    case Opcode.BeginTag:
                        open.Add(Keep(rules));
                        if (Keep(rules))
                        {
                            builder.BeginTag(MapTag(command.AsBeginTag().Tag));
                        }
                        else
                        {
                            Applied(scope, i, WithRules(capabilities, Rules.Ignore));
                        }

                        break;
                    case Opcode.BeginArtifact:
                        open.Add(Keep(rules));
                        if (Keep(rules))
                        {
                            builder.BeginArtifact(command.AsBeginArtifact().Kind);
                        }
                        else
                        {
                            Applied(scope, i, WithRules(capabilities, Rules.Ignore));
                        }

                        break;
                    case Opcode.BeginElement:
                        builder.BeginElement(command.AsBeginElement(payloads).ElementRef);
                        open.Add(true);
                        break;
                    case Opcode.PopTransform:
                    case Opcode.PopClip:
                    case Opcode.PopLayer:
                    case Opcode.EndTag:
                    case Opcode.EndArtifact:
                    case Opcode.EndElement:
                        Close(builder, command.Opcode, open);
                        break;
                    case Opcode.FillPath:
                    case Opcode.StrokePath:
                    case Opcode.DrawGlyphRun:
                        WriteDrawing(builder, scope, command, payloads, i, capabilities);
                        break;
                    case Opcode.DrawImage:
                        {
                            DrawImageView image = command.AsDrawImage(payloads);
                            IslandNeed need = ImageNeed(image.Image);
                            if (onPage && need.Needed)
                            {
                                _ = EmitIsland(builder, i, need.Backdrop, need.Capabilities);
                                break;
                            }

                            builder.DrawImage(MapImage(image.Image), image.Transform, image.SourceRect, image.Interpolation, image.Opacity);
                            break;
                        }

                    case Opcode.DrawList:
                        {
                            DrawListView list = command.AsDrawList(payloads);
                            IslandNeed need = Analyze(list.SubList);
                            if (onPage && need.Needed)
                            {
                                _ = EmitIsland(builder, i, need.Backdrop, need.Capabilities);
                                break;
                            }

                            builder.DrawList(MapSubList(list.SubList), list.Transform);
                            break;
                        }

                    case Opcode.Link:
                        if (Keep(rules))
                        {
                            LinkView link = command.AsLink();
                            builder.Link(MapPath(link.Region), MapLink(link.Target));
                        }
                        else
                        {
                            Applied(scope, i, WithRules(capabilities, Rules.Ignore));
                        }

                        break;
                    default:
                        break;
                }
            }
        }

        // Reports a fallback that was applied to the command at an index of the page or of a sub-list (FR-DLS-077).
        private void Applied(SubListId? scope, int index, BackendCapabilities capabilities, Size2I pixelSize = default, bool backdrop = false)
        {
            FallbackReporting.Report(_options, _page.Info.Index, scope, index, capabilities, pixelSize, backdrop);
        }

        // The capabilities among the given ones whose rule is one of the given rules.
        private static BackendCapabilities WithRules(BackendCapabilities capabilities, Rules rules)
        {
            BackendCapabilities result = BackendCapabilities.None;
            for (int bit = 0; bit < 31; bit++)
            {
                var flag = (BackendCapabilities)(1 << bit);
                if ((capabilities & flag) != 0 && (RuleOf(flag) & rules) != 0)
                {
                    result |= flag;
                }
            }

            return result;
        }

        private static bool Keep(Rules rules)
        {
            return (rules & Rules.Ignore) == 0;
        }

        // Closes the innermost open scope of the source; the builder gets the closing command only when it got the opening one.
        private static void Close(DisplayListBuilder builder, Opcode closing, List<bool> open)
        {
            if (open.Count == 0)
            {
                return;
            }

            bool written = open[^1];
            open.RemoveAt(open.Count - 1);
            if (!written)
            {
                return;
            }

            switch (closing)
            {
                case Opcode.PopTransform:
                    builder.PopTransform();
                    break;
                case Opcode.PopClip:
                    builder.PopClip();
                    break;
                case Opcode.PopLayer:
                    builder.PopLayer();
                    break;
                case Opcode.EndTag:
                    builder.EndTag();
                    break;
                case Opcode.EndArtifact:
                    builder.EndArtifact();
                    break;
                default:
                    builder.EndElement();
                    break;
            }
        }

        // Returns whether the clip was written as the outline of the glyphs, which is a fallback that was applied.
        private bool PushGlyphClip(DisplayListBuilder builder, GlyphRunId run, bool asOutline)
        {
            if (asOutline && _resources.GlyphRuns[run] is GlyphRun glyphRun)
            {
                builder.PushClip(builder.AddPath(GlyphRunGeometry.GetOutline(glyphRun)), FillRule.NonZero, antialias: true);
                return true;
            }

            builder.PushClipGlyphs(MapGlyphRun(run));
            return false;
        }

        // ------------------------------------------------------------------ islands

        private bool TryLayerIsland(DisplayListBuilder builder, int index, in LayerParams layer, BackendCapabilities capabilities, Rules rules, out int end)
        {
            var need = default(IslandNeed);
            if ((rules & (Rules.Layer | Rules.Backdrop)) != 0)
            {
                need.Add((rules & Rules.Backdrop) != 0, LayerCapabilities(capabilities));
            }

            if (layer.Mask is { } mask)
            {
                need.Add(Analyze(mask.SubList));
            }

            if (!need.Needed)
            {
                end = index;
                return false;
            }

            end = EmitIsland(builder, index, need.Backdrop, need.Capabilities);
            return true;
        }

        // Replaces a command or scope of the page by an island and returns the index of its last command. The structure inside the
        // scope (links, tags, artifacts and element annotations, with the transforms around them) is kept, and the image is drawn at
        // its first drawing command, so that it lies inside the tags and elements that open before it.
        private int EmitIsland(DisplayListBuilder builder, int index, bool backdrop, BackendCapabilities capabilities)
        {
            var bounds = IslandBounds.ForCommand(_page, index, backdrop, _options.IslandDpi, _pixelLimit, _options.Diagnostics);
            int end = bounds.EndIndex;
            Applied(null, index, capabilities, bounds.PixelSize, backdrop);
            for (int inner = index + 1; inner < end; inner++)
            {
                // Links, tags and artifacts inside the island are left out even though the island covers everything else.
                BackendCapabilities ignored = WithRules(CapabilitiesAt(null, inner), Rules.Ignore);
                if (ignored != BackendCapabilities.None)
                {
                    Applied(null, inner, ignored);
                }
            }

            IslandImageResource? image = null;
            if (!bounds.IsEmpty)
            {
                var request = IslandRequest.ForCommandRange(_page, index, end - index + 1, bounds.Bounds, bounds.Dpi, bounds.Background);
                image = new IslandImageResource(request, capabilities, bounds.PixelSize, bounds.RequestedDpi);
            }

            if (end > index && HasStructure(index + 1, end - 1))
            {
                WriteStructure(builder, index + 1, end - 1, image);
            }
            else if (image is not null)
            {
                DrawIsland(builder, image);
            }

            return end;
        }

        private bool HasStructure(int first, int last)
        {
            ReadOnlySpan<Command> commands = _page.Commands;
            for (int i = first; i <= last; i++)
            {
                switch (commands[i].Opcode)
                {
                    case Opcode.BeginElement:
                        return true;
                    case Opcode.BeginTag:
                    case Opcode.BeginArtifact:
                    case Opcode.Link:
                        if (Keep(RulesAt(null, i, CapabilitiesAt(null, i))))
                        {
                            return true;
                        }

                        break;
                    default:
                        break;
                }
            }

            return false;
        }

        // Copies the structure of a rasterized range: transforms, kept tags and artifacts, element annotations and kept links. Clips
        // and layers draw nothing here, because the island image holds their result.
        private void WriteStructure(DisplayListBuilder builder, int first, int last, IslandImageResource? image)
        {
            ReadOnlySpan<Command> commands = _page.Commands;
            CommandPayloads payloads = _page.Payloads;
            var open = new List<bool>();
            bool drawn = image is null;
            for (int i = first; i <= last; i++)
            {
                Command command = commands[i];
                Rules rules = RulesAt(null, i, CapabilitiesAt(null, i));
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        builder.PushTransform(command.AsPushTransform(payloads).Transform);
                        open.Add(true);
                        break;
                    case Opcode.PushClip:
                    case Opcode.PushClipGlyphs:
                    case Opcode.PushLayer:
                        open.Add(false);
                        break;
                    case Opcode.BeginTag:
                        open.Add(Keep(rules));
                        if (Keep(rules))
                        {
                            builder.BeginTag(MapTag(command.AsBeginTag().Tag));
                        }

                        break;
                    case Opcode.BeginArtifact:
                        open.Add(Keep(rules));
                        if (Keep(rules))
                        {
                            builder.BeginArtifact(command.AsBeginArtifact().Kind);
                        }

                        break;
                    case Opcode.BeginElement:
                        builder.BeginElement(command.AsBeginElement(payloads).ElementRef);
                        open.Add(true);
                        break;
                    case Opcode.PopTransform:
                    case Opcode.PopClip:
                    case Opcode.PopLayer:
                    case Opcode.EndTag:
                    case Opcode.EndArtifact:
                    case Opcode.EndElement:
                        Close(builder, command.Opcode, open);
                        break;
                    case Opcode.Link:
                        if (Keep(rules))
                        {
                            LinkView link = command.AsLink();
                            builder.Link(MapPath(link.Region), MapLink(link.Target));
                        }

                        break;
                    default:
                        // A drawing command: the island holds its pixels.
                        if (!drawn)
                        {
                            DrawIsland(builder, image!);
                            drawn = true;
                        }

                        break;
                }
            }

            if (!drawn)
            {
                DrawIsland(builder, image!);
            }
        }

        // Draws an island image at its page-space bounds from the current space of the builder.
        private static void DrawIsland(DisplayListBuilder builder, IslandImageResource image)
        {
            if (!Affine.TryInvert(builder.CurrentTransform, out Matrix3x2 inverse))
            {
                // Nothing drawn in a singular space reaches the page.
                return;
            }

            RectangleF bounds = image.Bounds;
            var unitToBounds = new Matrix3x2(bounds.Width, 0f, 0f, bounds.Height, bounds.X, bounds.Y);
            builder.DrawImage(builder.AddImage((object)image), PaintSpace.Compose(unitToBounds, inverse), s_unitRect, ImageInterpolation.Bilinear, 1f);
        }

        // An island of one part of a glyph run whose other part stays vector: the part is drawn alone in a list of its own, in page
        // space, sized by the island of the whole command (which covers the part).
        private void EmitPartIsland(DisplayListBuilder builder, int index, ref Draw draw, in Part part, bool isStroke)
        {
            var bounds = IslandBounds.ForCommand(_page, index, false, _options.IslandDpi, _pixelLimit, _options.Diagnostics);
            Applied(null, index, part.Capabilities, bounds.PixelSize);
            if (bounds.IsEmpty)
            {
                return;
            }

            var own = new DisplayListBuilder(_page.PageSize, _page.Info, null, null, _options.Limits);
            Matrix3x2 transform = builder.CurrentTransform;
            bool transformed = !transform.IsIdentity;
            if (transformed)
            {
                own.PushTransform(transform);
            }

            int before = own.CommandCount;
            PaintId paint = own.AddPaint(CopyForOwnList(own, _resources.Paints[isStroke ? draw.StrokePaint!.Value : draw.FillPaint!.Value]));
            if (isStroke)
            {
                StrokeId stroke = own.AddStroke(_resources.Strokes[draw.Stroke!.Value]);
                if (draw.IsText)
                {
                    own.DrawGlyphRun(own.AddGlyphRun(draw.GlyphRun!), null, stroke, paint);
                }
                else
                {
                    own.StrokePath(own.AddPath(GeometryOf(ref draw)!), stroke, paint);
                }
            }
            else if (draw.IsText)
            {
                own.DrawGlyphRun(own.AddGlyphRun(draw.GlyphRun!), paint);
            }
            else
            {
                own.FillPath(own.AddPath(GeometryOf(ref draw)!), paint, FillRule.NonZero);
            }

            bool drew = own.CommandCount > before;
            if (transformed)
            {
                own.PopTransform();
            }

            DisplayList list = own.Build();
            if (!drew)
            {
                return;
            }

            var request = IslandRequest.ForCommandRange(list, 0, list.CommandCount, bounds.Bounds, bounds.Dpi, IslandBackground.Transparent);
            DrawIsland(builder, new IslandImageResource(request, part.Capabilities, bounds.PixelSize, bounds.RequestedDpi));
        }

        // The paints that a part island draws alone are gradients; a shape gradient refers to its boundary path.
        private Paint CopyForOwnList(DisplayListBuilder own, Paint paint)
        {
            return paint is ShapeGradientPaint shape
                ? new ShapeGradientPaint(own.AddPath(_resources.Paths[shape.Boundary]), shape.Focus, shape.Stops, shape.Space, shape.AlphaInterpolation, shape.Transform)
                : paint;
        }

        // ------------------------------------------------------------------ drawing commands

        private void WriteDrawing(DisplayListBuilder builder, SubListId? scope, Command command, CommandPayloads payloads, int index, BackendCapabilities capabilities)
        {
            Draw draw = Describe(command, payloads, capabilities, builder.CurrentTransform);
            bool hasFill = draw.FillPaint.HasValue;
            bool hasStroke = draw.StrokePaint.HasValue;
            bool fillIsland = hasFill && draw.Fill.Treatment == Treatment.Island;
            bool strokeIsland = hasStroke && draw.StrokePart.Treatment == Treatment.Island;
            if (scope is null && (fillIsland || strokeIsland))
            {
                bool whole = (fillIsland || !hasFill) && (strokeIsland || !hasStroke);
                if (!whole)
                {
                    // Only a gradient can be drawn apart from the rest of the command; a pattern or image needs its sub-lists and images.
                    PaintId islandPaint = fillIsland ? draw.FillPaint!.Value : draw.StrokePaint!.Value;
                    whole = _resources.Paints[islandPaint] is PatternPaint or ImagePaint;
                }

                if (whole)
                {
                    bool backdrop = (fillIsland && draw.Fill.Backdrop) || (strokeIsland && draw.StrokePart.Backdrop);
                    BackendCapabilities islandCapabilities = (fillIsland ? draw.Fill.Capabilities : BackendCapabilities.None)
                        | (strokeIsland ? draw.StrokePart.Capabilities : BackendCapabilities.None);
                    _ = EmitIsland(builder, index, backdrop, islandCapabilities);
                    return;
                }
            }

            if (draw.AsOutline)
            {
                Applied(scope, index, capabilities & BackendCapabilities.TextAsGlyphs);
            }

            if (draw.Opcode == Opcode.DrawGlyphRun && draw.IsText
                && (!hasFill || draw.Fill.Treatment == Treatment.Plain)
                && (!hasStroke || draw.StrokePart.Treatment == Treatment.Plain))
            {
                builder.DrawGlyphRun(
                    MapGlyphRun(draw.Run),
                    hasFill ? MapPaint(draw.FillPaint!.Value) : null,
                    hasStroke ? MapStroke(draw.Stroke!.Value) : null,
                    hasStroke ? MapPaint(draw.StrokePaint!.Value) : null);
                return;
            }

            if (hasFill)
            {
                WritePart(builder, scope, index, ref draw, draw.Fill, isStroke: false);
            }

            if (hasStroke)
            {
                WritePart(builder, scope, index, ref draw, draw.StrokePart, isStroke: true);
            }
        }

        private void WritePart(DisplayListBuilder builder, SubListId? scope, int index, ref Draw draw, in Part part, bool isStroke)
        {
            switch (part.Treatment)
            {
                case Treatment.Tiles:
                    Applied(scope, index, part.Capabilities);
                    WriteTiles(builder, ref draw, part, isStroke);
                    break;
                case Treatment.Island when scope is null:
                    EmitPartIsland(builder, index, ref draw, part, isStroke);
                    break;
                default:
                    WritePlain(builder, ref draw, isStroke);
                    break;
            }
        }

        private void WritePlain(DisplayListBuilder builder, ref Draw draw, bool isStroke)
        {
            if (isStroke)
            {
                StrokeId stroke = MapStroke(draw.Stroke!.Value);
                PaintId paint = MapPaint(draw.StrokePaint!.Value);
                if (draw.IsText)
                {
                    builder.DrawGlyphRun(MapGlyphRun(draw.Run), null, stroke, paint);
                }
                else
                {
                    builder.StrokePath(PathFor(builder, ref draw), stroke, paint);
                }
            }
            else
            {
                PaintId paint = MapPaint(draw.FillPaint!.Value);
                if (draw.IsText)
                {
                    builder.DrawGlyphRun(MapGlyphRun(draw.Run), paint);
                }
                else
                {
                    builder.FillPath(PathFor(builder, ref draw), paint, draw.FillRule);
                }
            }
        }

        // A clip to the painted geometry and one command per tile.
        private void WriteTiles(DisplayListBuilder builder, ref Draw draw, in Part part, bool isStroke)
        {
            TileGrid grid = part.Grid;
            if (grid.IsEmpty)
            {
                return;
            }

            if (isStroke)
            {
                builder.PushClip(builder.AddPath(part.StrokeOutline!), FillRule.NonZero, antialias: true);
            }
            else if (draw.IsText)
            {
                builder.PushClipGlyphs(MapGlyphRun(draw.Run));
            }
            else
            {
                builder.PushClip(PathFor(builder, ref draw), draw.FillRule, antialias: true);
            }

            PaintId source = isStroke ? draw.StrokePaint!.Value : draw.FillPaint!.Value;
            Paint paint = _resources.Paints[source];
            for (int row = 0; row < grid.Rows; row++)
            {
                long tileRow = grid.FirstRow + row;
                for (int column = 0; column < grid.Columns; column++)
                {
                    long tileColumn = grid.FirstColumn + column;
                    WriteTile(builder, source, paint, grid, tileColumn, tileRow);
                }
            }

            builder.PopClip();
        }

        private void WriteTile(DisplayListBuilder builder, PaintId source, Paint paint, in TileGrid grid, long column, long row)
        {
            double x = grid.OriginX + (column * grid.Width);
            double y = grid.OriginY + (row * grid.Height);
            switch (paint)
            {
                case PatternPaint { TileSubList: not null } pattern:
                    {
                        // The wrapper draws the tile clipped to the tile rectangle; tile (c, r) is it moved by (c w, r h).
                        var offset = Matrix3x2.CreateTranslation((float)(x - pattern.TileRect.X), (float)(y - pattern.TileRect.Y));
                        builder.DrawList(TileWrapper(source, pattern), PaintSpace.Compose(offset, grid.Transform));
                        break;
                    }

                case PatternPaint { TileImage: { } image }:
                    builder.DrawImage(MapImage(image), PaintSpace.Compose(CellMatrix(x, y, grid.Width, grid.Height, false, false), grid.Transform), s_unitRect);
                    break;
                case ImagePaint image:
                    {
                        bool flipX = grid.MirrorX && (column & 1L) != 0L;
                        bool flipY = grid.MirrorY && (row & 1L) != 0L;
                        builder.DrawImage(MapImage(image.Image), PaintSpace.Compose(CellMatrix(x, y, grid.Width, grid.Height, flipX, flipY), grid.Transform), s_unitRect);
                        break;
                    }

                default:
                    break;
            }
        }

        // The matrix that maps the unit square to a tile cell, mirrored within the cell on the flipped axes.
        private static Matrix3x2 CellMatrix(double x, double y, double width, double height, bool flipX, bool flipY)
        {
            return new Matrix3x2(
                (float)(flipX ? -width : width),
                0f,
                0f,
                (float)(flipY ? -height : height),
                (float)(flipX ? x + width : x),
                (float)(flipY ? y + height : y));
        }

        // A sub-list that draws the tile of a pattern clipped to its tile rectangle, made once per pattern. The clip is not antialiased,
        // so that tiles that abut cover every pixel once and leave no seam.
        private SubListId TileWrapper(PaintId source, PatternPaint pattern)
        {
            if (_tileWrappers[source.Index] == 0)
            {
                RectangleF tile = pattern.TileRect;
                var rectangle = new PathBuilder()
                    .MoveTo(new Vector2(tile.Left, tile.Top))
                    .LineTo(new Vector2(tile.Right, tile.Top))
                    .LineTo(new Vector2(tile.Right, tile.Bottom))
                    .LineTo(new Vector2(tile.Left, tile.Bottom))
                    .Close()
                    .ToPath();
                SubListId content = MapSubList(pattern.TileSubList!.Value);
                DisplayListBuilder wrapper = _target.BeginSubList();
                wrapper.PushClip(wrapper.AddPath(rectangle), FillRule.NonZero, antialias: false);
                wrapper.DrawList(content);
                wrapper.PopClip();
                _tileWrappers[source.Index] = wrapper.EndSubList().Index + 1;
            }

            return new SubListId(_tileWrappers[source.Index] - 1);
        }

        // Splits a drawing command into its fill and stroke and decides what becomes of each; transform is the current transform of
        // the command, which chooses the flattening tolerance of a stroke outline.
        private Draw Describe(Command command, CommandPayloads payloads, BackendCapabilities capabilities, Matrix3x2 transform)
        {
            var draw = new Draw { Opcode = command.Opcode, FillRule = FillRule.NonZero };
            switch (command.Opcode)
            {
                case Opcode.FillPath:
                    {
                        FillPathView fill = command.AsFillPath();
                        draw.SourcePath = fill.Path;
                        draw.FillRule = fill.FillRule;
                        draw.FillPaint = fill.Paint;
                        break;
                    }

                case Opcode.StrokePath:
                    {
                        StrokePathView stroke = command.AsStrokePath();
                        draw.SourcePath = stroke.Path;
                        draw.Stroke = stroke.Stroke;
                        draw.StrokePaint = stroke.Paint;
                        break;
                    }

                default:
                    {
                        DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                        draw.Run = run.GlyphRun;
                        draw.GlyphRun = _resources.GlyphRuns[run.GlyphRun] as GlyphRun;
                        draw.AsOutline = (capabilities & BackendCapabilities.TextAsGlyphs) != 0 && draw.GlyphRun is not null;
                        draw.FillPaint = run.FillPaint;
                        draw.Stroke = run.Stroke;
                        draw.StrokePaint = run.StrokePaint;
                        break;
                    }
            }

            if (draw.FillPaint is { } fillPaint)
            {
                draw.Fill = Treat(ref draw, fillPaint, capabilities, isStroke: false, transform);
            }

            if (draw.StrokePaint is { } strokePaint)
            {
                draw.StrokePart = Treat(ref draw, strokePaint, capabilities, isStroke: true, transform);
            }

            return draw;
        }

        private Part Treat(ref Draw draw, PaintId paintId, BackendCapabilities capabilities, bool isStroke, Matrix3x2 transform)
        {
            var part = default(Part);
            if (!_resources.Paints.TryGet(paintId, out Paint paint))
            {
                return part;
            }

            IslandNeed dependency = PaintNeed(paint);
            BackendCapabilities needed = CapabilityOf(paint);
            bool missing = needed != BackendCapabilities.None && (capabilities & needed) != 0;
            if (dependency.Needed)
            {
                part.Treatment = Treatment.Island;
                part.Backdrop = dependency.Backdrop;
                part.Capabilities = dependency.Capabilities | (missing ? needed : BackendCapabilities.None);
                return part;
            }

            if (!missing)
            {
                return part;
            }

            part.Capabilities = needed;
            switch (FallbackPlanner.RuleFor(needed))
            {
                case FallbackRule.FillIsland:
                    part.Treatment = Treatment.Island;
                    break;
                case FallbackRule.TileExpansion:
                    part.Treatment = TryPlanTiles(ref draw, paint, isStroke, transform, out part.Grid, out part.StrokeOutline)
                        ? Treatment.Tiles
                        : Treatment.Island;
                    break;
                default:
                    break;
            }

            return part;
        }

        // The capability that drawing with a paint needs, or none.
        private static BackendCapabilities CapabilityOf(Paint paint)
        {
            return paint switch
            {
                RectGradientPaint => BackendCapabilities.RectGradients,
                ShapeGradientPaint => BackendCapabilities.ShapeGradients,
                SweepGradientPaint => BackendCapabilities.SweepGradients,
                PatternPaint => BackendCapabilities.PatternPaint,
                ImagePaint { TileMode: not ImageTileMode.None } => BackendCapabilities.ImageTiling,
                _ => BackendCapabilities.None,
            };
        }

        // The path that a fill or stroke covers: the source path, or the outline of a glyph run; null for a glyph run whose resource
        // is not a GlyphRun.
        private Path? GeometryOf(ref Draw draw)
        {
            if (draw.Opcode != Opcode.DrawGlyphRun)
            {
                return _resources.Paths[draw.SourcePath];
            }

            if (draw.GlyphRun is null)
            {
                return null;
            }

            draw.Outline ??= GlyphRunGeometry.GetOutline(draw.GlyphRun);
            return draw.Outline;
        }

        private PathId PathFor(DisplayListBuilder builder, ref Draw draw)
        {
            return draw.Opcode == Opcode.DrawGlyphRun ? builder.AddPath(GeometryOf(ref draw)!) : MapPath(draw.SourcePath);
        }

        // The tiles that cover the painted geometry, or false when they cannot be drawn as tiles.
        private bool TryPlanTiles(ref Draw draw, Paint paint, bool isStroke, Matrix3x2 transform, out TileGrid grid, out Path? strokeOutline)
        {
            grid = default;
            strokeOutline = null;
            Path? geometry = GeometryOf(ref draw);
            if (geometry is null)
            {
                return false;
            }

            RectangleF alignBox = geometry.Bounds;
            RectangleF coverBox = alignBox;
            if (isStroke)
            {
                StrokeStyle style = _resources.Strokes[draw.Stroke!.Value];
                if (style.IsHairline)
                {
                    // A hairline is one device pixel wide, which has no outline in the space of the command.
                    return false;
                }

                strokeOutline = Stroker.Stroke(geometry, style, Flattener.UserSpaceTolerance(transform, Flattener.DefaultTolerance));
                coverBox = strokeOutline.Bounds;
            }

            return TryCreateGrid(paint, alignBox, coverBox, out grid);
        }

        private bool TryCreateGrid(Paint paint, RectangleF alignBox, RectangleF coverBox, out TileGrid grid)
        {
            grid = default;
            Matrix3x2 transform = PaintSpace.TransformOf(paint);
            if (!Affine.TryInvert(transform, out Matrix3x2 inverse))
            {
                // A paint whose space cannot be inverted draws nothing (FR-DLS-037): no tiles.
                return true;
            }

            double originX;
            double originY;
            double width;
            double height;
            bool mirrorX = false;
            bool mirrorY = false;
            switch (paint)
            {
                case PatternPaint pattern:
                    originX = pattern.TileRect.X;
                    originY = pattern.TileRect.Y;
                    width = pattern.TileRect.Width;
                    height = pattern.TileRect.Height;
                    break;
                case ImagePaint image:
                    {
                        if (!_resources.Images.TryGet(image.Image, out object resource) || resource is not ImageResource picture)
                        {
                            return false;
                        }

                        SizeF natural = ImagePaintEvaluator.GetNaturalSize(picture);
                        RectangleF fillBox = Affine.TransformBounds(alignBox, inverse);
                        if (!natural.IsFinite || natural.IsEmpty || !fillBox.IsFinite)
                        {
                            return false;
                        }

                        var mapping = new TileMapping(image.TileMode, image.Alignment, fillBox, natural, image.ScaleX, image.ScaleY);
                        originX = mapping.OriginX;
                        originY = mapping.OriginY;
                        width = mapping.TileWidth;
                        height = mapping.TileHeight;
                        mirrorX = mapping.XAddressing == TileAddressing.Mirror;
                        mirrorY = mapping.YAddressing == TileAddressing.Mirror;
                        break;
                    }

                default:
                    return false;
            }

            RectangleF cover = Affine.TransformBounds(coverBox, inverse);
            if (!(width > 0.0 && height > 0.0 && double.IsFinite(width) && double.IsFinite(height)) || !cover.IsFinite)
            {
                return false;
            }

            if (coverBox.IsEmpty || cover.IsEmpty)
            {
                // Nothing is painted: no tiles.
                grid = grid with { Transform = transform };
                return true;
            }

            double firstColumn = Math.Floor((cover.Left - originX) / width);
            double firstRow = Math.Floor((cover.Top - originY) / height);
            double columns = Math.Ceiling((cover.Right - originX) / width) - firstColumn;
            double rows = Math.Ceiling((cover.Bottom - originY) / height) - firstRow;
            if (!(double.IsFinite(firstColumn) && double.IsFinite(firstRow) && Math.Abs(firstColumn) < 9e15 && Math.Abs(firstRow) < 9e15)
                || !(columns <= MaxPatternTiles && rows <= MaxPatternTiles && columns * rows <= MaxPatternTiles))
            {
                return false;
            }

            grid = new TileGrid(transform, originX, originY, width, height, (long)firstColumn, (long)firstRow, (int)columns, (int)rows, mirrorX, mirrorY);
            return true;
        }

        // ------------------------------------------------------------------ analysis of sub-lists

        // Whether drawing with a paint draws a sub-list or vector image that needs an island.
        private IslandNeed PaintNeed(Paint paint)
        {
            return paint switch
            {
                PatternPaint { TileSubList: { } tile } => Analyze(tile),
                PatternPaint { TileImage: { } image } => ImageNeed(image),
                ImagePaint image => ImageNeed(image.Image),
                _ => default,
            };
        }

        private IslandNeed ImageNeed(ImageId id)
        {
            return _resources.Images.TryGet(id, out object image) && image is ImageResource { VectorContent: { } content }
                ? Analyze(content)
                : default;
        }

        // Analyzes the sub-lists in ID order up to the one asked for: a sub-list refers to lower IDs only, so every sub-list it draws
        // is known when it is analyzed. A reference that breaks that order counts as needing nothing.
        private IslandNeed Analyze(SubListId id)
        {
            int index = id.Index;
            if ((uint)index >= (uint)_needs.Length)
            {
                return default;
            }

            if (index < _analyzed)
            {
                return _needs[index];
            }

            if (_analyzing >= 0)
            {
                return default;
            }

            for (; _analyzed <= index; _analyzed++)
            {
                _analyzing = _analyzed;
                _needs[_analyzed] = AnalyzeOne(new SubListId(_analyzed));
            }

            _analyzing = -1;
            return _needs[index];
        }

        private IslandNeed AnalyzeOne(SubListId id)
        {
            SubList subList = _resources.SubLists[id];
            ReadOnlySpan<Command> commands = subList.Commands;
            CommandPayloads payloads = subList.Payloads;
            var need = default(IslandNeed);
            var saved = new List<Matrix3x2>();
            Matrix3x2 transform = Matrix3x2.Identity;
            for (int i = 0; i < commands.Length; i++)
            {
                Command command = commands[i];
                BackendCapabilities capabilities = CapabilitiesAt(id, i);
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        saved.Add(transform);
                        transform = Matrix3x2.Multiply(command.AsPushTransform(payloads).Transform, transform);
                        break;
                    case Opcode.PushClip:
                    case Opcode.PushClipGlyphs:
                    case Opcode.BeginTag:
                    case Opcode.BeginArtifact:
                    case Opcode.BeginElement:
                        saved.Add(transform);
                        break;
                    case Opcode.PushLayer:
                        {
                            saved.Add(transform);
                            Rules rules = RulesAt(id, i, capabilities);
                            if ((rules & (Rules.Layer | Rules.Backdrop)) != 0)
                            {
                                need.Add((rules & Rules.Backdrop) != 0, LayerCapabilities(capabilities));
                            }

                            if (command.AsPushLayer(payloads).Parameters.Mask is { } mask)
                            {
                                need.Add(Analyze(mask.SubList));
                            }

                            break;
                        }

                    case Opcode.PopTransform:
                    case Opcode.PopClip:
                    case Opcode.PopLayer:
                    case Opcode.EndTag:
                    case Opcode.EndArtifact:
                    case Opcode.EndElement:
                        if (saved.Count > 0)
                        {
                            transform = saved[^1];
                            saved.RemoveAt(saved.Count - 1);
                        }

                        break;
                    case Opcode.FillPath:
                    case Opcode.StrokePath:
                    case Opcode.DrawGlyphRun:
                        {
                            Draw draw = Describe(command, payloads, capabilities, transform);
                            if (draw.FillPaint.HasValue && draw.Fill.Treatment == Treatment.Island)
                            {
                                need.Add(draw.Fill.Backdrop, draw.Fill.Capabilities);
                            }

                            if (draw.StrokePaint.HasValue && draw.StrokePart.Treatment == Treatment.Island)
                            {
                                need.Add(draw.StrokePart.Backdrop, draw.StrokePart.Capabilities);
                            }

                            break;
                        }

                    case Opcode.DrawList:
                        need.Add(Analyze(command.AsDrawList(payloads).SubList));
                        break;
                    case Opcode.DrawImage:
                        need.Add(ImageNeed(command.AsDrawImage(payloads).Image));
                        break;
                    default:
                        break;
                }
            }

            return need;
        }

        // ------------------------------------------------------------------ resources

        private PathId MapPath(PathId id)
        {
            if (_paths[id.Index] == 0)
            {
                _paths[id.Index] = _target.AddPath(_resources.Paths[id]).Index + 1;
            }

            return new PathId(_paths[id.Index] - 1);
        }

        private StrokeId MapStroke(StrokeId id)
        {
            if (_strokes[id.Index] == 0)
            {
                _strokes[id.Index] = _target.AddStroke(_resources.Strokes[id]).Index + 1;
            }

            return new StrokeId(_strokes[id.Index] - 1);
        }

        private GlyphRunId MapGlyphRun(GlyphRunId id)
        {
            if (_glyphRuns[id.Index] == 0)
            {
                _glyphRuns[id.Index] = _target.AddGlyphRun(_resources.GlyphRuns[id]).Index + 1;
            }

            return new GlyphRunId(_glyphRuns[id.Index] - 1);
        }

        private LinkId MapLink(LinkId id)
        {
            if (_links[id.Index] == 0)
            {
                _links[id.Index] = _target.AddLink(_resources.Links[id]).Index + 1;
            }

            return new LinkId(_links[id.Index] - 1);
        }

        private TagId MapTag(TagId id)
        {
            if (_tags[id.Index] == 0)
            {
                _tags[id.Index] = _target.AddTag(_resources.Tags[id]).Index + 1;
            }

            return new TagId(_tags[id.Index] - 1);
        }

        // Rewrites a sub-list with the rules of its own entries the first time it is needed.
        private SubListId MapSubList(SubListId id)
        {
            if (_subLists[id.Index] == 0)
            {
                SubList subList = _resources.SubLists[id];
                DisplayListBuilder builder = _target.BeginSubList();
                Walk(builder, id, subList.Commands, subList.Payloads);
                _subLists[id.Index] = builder.EndSubList().Index + 1;
            }

            return new SubListId(_subLists[id.Index] - 1);
        }

        private ImageId MapImage(ImageId id)
        {
            if (_images[id.Index] == 0)
            {
                object image = _resources.Images[id];
                if (image is ImageResource { VectorContent: { } content, VectorSize: { } size } vector)
                {
                    SubListId mapped = MapSubList(content);
                    if (mapped != content)
                    {
                        image = ImageResource.CreateVector(vector.Source, vector.Format, mapped, size, vector.Crop, vector.Effects, vector.PixelSize);
                    }
                }

                _images[id.Index] = _target.AddImage(image).Index + 1;
            }

            return new ImageId(_images[id.Index] - 1);
        }

        private PaintId MapPaint(PaintId id)
        {
            if (_paints[id.Index] == 0)
            {
                Paint paint = _resources.Paints[id];
                Paint copy = paint switch
                {
                    PatternPaint { TileSubList: { } tile } pattern when MapSubList(tile) is var mapped && mapped != tile
                        => PatternPaint.FromSubList(mapped, pattern.TileRect, pattern.Transform),
                    PatternPaint { TileImage: { } tile } pattern when MapImage(tile) is var mapped && mapped != tile
                        => PatternPaint.FromImage(mapped, pattern.TileRect, pattern.Transform),
                    ShapeGradientPaint shape when MapPath(shape.Boundary) is var mapped && mapped != shape.Boundary
                        => new ShapeGradientPaint(mapped, shape.Focus, shape.Stops, shape.Space, shape.AlphaInterpolation, shape.Transform),
                    ImagePaint image when MapImage(image.Image) is var mapped && mapped != image.Image
                        => new ImagePaint(mapped, image.TileMode, image.Alignment, image.ScaleX, image.ScaleY, image.Transform),
                    _ => paint,
                };
                _paints[id.Index] = _target.AddPaint(copy).Index + 1;
            }

            return new PaintId(_paints[id.Index] - 1);
        }

        private LayerParams MapLayer(LayerParams parameters)
        {
            PathId? clip = parameters.ClipPathId is { } path ? MapPath(path) : null;
            SoftMask? mask = parameters.Mask is { } source ? MapMask(source) : null;
            EffectStack? effects = parameters.Effects is { } stack ? MapEffects(stack) : null;
            if (clip == parameters.ClipPathId && ReferenceEquals(mask, parameters.Mask) && ReferenceEquals(effects, parameters.Effects))
            {
                return parameters;
            }

            return new LayerParams(parameters.Opacity, parameters.Blend, parameters.Isolated, clip, mask, effects, parameters.Bounds, parameters.Composite);
        }

        private SoftMask MapMask(SoftMask mask)
        {
            SubListId mapped = MapSubList(mask.SubList);
            if (mapped == mask.SubList)
            {
                return mask;
            }

            return mask.Kind == SoftMaskKind.Alpha
                ? SoftMask.CreateAlpha(mapped, mask.TransferTable)
                : SoftMask.CreateLuminosity(mapped, mask.BackdropColor.GetValueOrDefault(), mask.TransferTable);
        }

        private EffectStack MapEffects(EffectStack stack)
        {
            Effect[]? copies = null;
            ReadOnlySpan<Effect> effects = stack.AsSpan();
            for (int i = 0; i < effects.Length; i++)
            {
                if (effects[i] is FillOverlayEffect overlay && MapPaint(overlay.Paint) is var mapped && mapped != overlay.Paint)
                {
                    copies ??= effects.ToArray();
                    copies[i] = new FillOverlayEffect(mapped, overlay.Blend);
                }
            }

            return copies is null ? stack : EffectStack.Create(copies);
        }
    }
}
