// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Building;

// Importing a finished display list as a sub-list (T03.02.09, FR-DLS-102, FR-DLS-015).
public sealed partial class DisplayListBuilder
{
    /// <summary>
    /// Copies a finished display list into the resources of this page as a sub-list, so that interpreted metafiles and imported pages
    /// can be drawn with <see cref="DrawList"/>, a pattern paint or a soft mask (FR-DLS-102).
    /// </summary>
    /// <param name="source">The display list to import; it is not changed.</param>
    /// <returns>The ID of a sub-list whose commands draw exactly what the commands of <paramref name="source"/> draw.</returns>
    /// <remarks>
    /// <para>
    /// Every resource of <paramref name="source"/> is copied into the resource tables of this builder under a new typed ID, in the
    /// order paths, strokes, glyph runs, links, tags, sub-lists (in ID order), then the images and paints that no command or sub-list
    /// used: IDs that a resource holds (the tile of a pattern, the boundary of a shape gradient, the image of an image paint, the content
    /// of a vector image, the clip, soft mask and fill-overlay paints of a layer) are remapped on the way. Copies are interned like any
    /// added resource (FR-DLS-011), so a resource that is structurally equal to one this builder already holds keeps the existing ID,
    /// and a resource that the source shares between its page and its sub-lists stays one resource. The same source always yields the
    /// same IDs for the same builder state.
    /// </para>
    /// <para>
    /// The commands of the source and of each of its sub-lists are recorded again through the methods of this builder, so the imported
    /// content is validated, gets its bounds (FR-DLS-016), and counts toward the size limits and the sub-list nesting limit of this
    /// builder (FR-DLS-017): the imported sub-list is one level deeper than the deepest sub-list of the source. The page size,
    /// background and description of the source are not part of the sub-list; a caller that needs the background draws it first. The
    /// commands that the source dropped (<see cref="DisplayList.DroppedCommandCount"/>) are added to the count of the page that gets
    /// the import (FR-DLS-018).
    /// </para>
    /// <para>
    /// When a limit is exceeded the import stops: no sub-list ID is returned, and the resources and sub-lists copied before the failure
    /// stay in the tables unused, as for a sub-list builder that is dropped.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">This builder is a sub-list builder that was already finished.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The imported content exceeds a size limit of this builder, or its sub-lists nest deeper than the limit.
    /// </exception>
    public SubListId ImportSubList(DisplayList source)
    {
        return ImportRecolored(source, colors: null);
    }

    /// <summary>Imports a display list with other colors; <see langword="null"/> keeps them, whatever <see cref="ColorFilter"/> is.</summary>
    internal SubListId ImportRecolored(DisplayList source, DisplayListColorFilter? colors)
    {
        ArgumentNullException.ThrowIfNull(source);
        EnsureRecording();
        SubListId id = new SubListImporter(this, source) { Colors = colors }.Import();
        _resources.AddDropped(source.DroppedCommandCount);
        return id;
    }

    // Copies the resources and replays the commands of one source list into a target builder. Maps hold target index + 1 so that the
    // default 0 means "not copied yet".
    internal sealed class SubListImporter
    {
        private readonly DisplayListBuilder _target;
        private readonly DisplayList _source;
        private readonly int[] _paths;
        private readonly int[] _paints;
        private readonly int[] _strokes;
        private readonly int[] _images;
        private readonly int[] _glyphRuns;
        private readonly int[] _subLists;
        private readonly int[] _links;
        private readonly int[] _tags;

        public SubListImporter(DisplayListBuilder target, DisplayList source)
        {
            _target = target;
            _source = source;
            _paths = new int[source.Resources.PathCount];
            _paints = new int[source.Resources.PaintCount];
            _strokes = new int[source.Resources.StrokeCount];
            _images = new int[source.Resources.ImageCount];
            _glyphRuns = new int[source.Resources.GlyphRunCount];
            _subLists = new int[source.Resources.SubListCount];
            _links = new int[source.Resources.LinkCount];
            _tags = new int[source.Resources.TagCount];
        }

        internal DisplayListColorFilter? Colors { get; init; }

        public SubListId Import()
        {
            CopyResources();
            DisplayListBuilder content = _target.BeginSubList();
            content.ColorFilter = Colors;
            Replay(content, _source.Commands, _source.Payloads);
            return content.EndSubList();
        }

        // Copies every resource, also those that nothing uses. Replay copies the ones that its commands need.
        internal void CopyResources()
        {
            for (int i = 0; i < _paths.Length; i++)
            {
                _ = MapPath(new PathId(i));
            }

            for (int i = 0; i < _strokes.Length; i++)
            {
                _ = MapStroke(new StrokeId(i));
            }

            for (int i = 0; i < _glyphRuns.Length; i++)
            {
                _ = MapGlyphRun(new GlyphRunId(i));
            }

            for (int i = 0; i < _links.Length; i++)
            {
                _ = MapLink(new LinkId(i));
            }

            for (int i = 0; i < _tags.Length; i++)
            {
                _ = MapTag(new TagId(i));
            }

            // A sub-list refers only to sub-lists, paints and images that existed when it was finished, so in ID order everything it
            // needs is copied before it, and the copies get IDs in the order of the source.
            for (int i = 0; i < _subLists.Length; i++)
            {
                MapSubList(new SubListId(i));
            }

            for (int i = 0; i < _images.Length; i++)
            {
                MapImage(new ImageId(i));
            }

            for (int i = 0; i < _paints.Length; i++)
            {
                MapPaint(new PaintId(i));
            }
        }


        internal void Replay(DisplayListBuilder builder, ReadOnlySpan<Command> commands, CommandPayloads payloads)
        {
            foreach (Command command in commands)
            {
                switch (command.Opcode)
                {
                    case Opcode.PushTransform:
                        builder.PushTransform(command.AsPushTransform(payloads).Transform);
                        break;
                    case Opcode.PopTransform:
                        builder.PopTransform();
                        break;
                    case Opcode.PushClip:
                        {
                            PushClipView clip = command.AsPushClip();
                            builder.PushClip(MapPath(clip.Path), clip.FillRule, clip.Antialias);
                            break;
                        }

                    case Opcode.PushClipGlyphs:
                        builder.PushClipGlyphs(MapGlyphRun(command.AsPushClipGlyphs().GlyphRun));
                        break;
                    case Opcode.PopClip:
                        builder.PopClip();
                        break;
                    case Opcode.PushLayer:
                        builder.PushLayer(MapLayer(command.AsPushLayer(payloads).Parameters));
                        break;
                    case Opcode.PopLayer:
                        builder.PopLayer();
                        break;
                    case Opcode.FillPath:
                        {
                            FillPathView fill = command.AsFillPath();
                            builder.FillPath(MapPath(fill.Path), MapPaint(fill.Paint), fill.FillRule);
                            break;
                        }

                    case Opcode.StrokePath:
                        {
                            StrokePathView stroke = command.AsStrokePath();
                            builder.StrokePath(MapPath(stroke.Path), MapStroke(stroke.Stroke), MapPaint(stroke.Paint));
                            break;
                        }

                    case Opcode.DrawImage:
                        {
                            DrawImageView image = command.AsDrawImage(payloads);
                            builder.DrawImage(MapImage(image.Image), image.Transform, image.SourceRect, image.Interpolation, image.Opacity);
                            break;
                        }

                    case Opcode.DrawGlyphRun:
                        {
                            DrawGlyphRunView run = command.AsDrawGlyphRun(payloads);
                            builder.DrawGlyphRun(
                                MapGlyphRun(run.GlyphRun),
                                run.FillPaint is { } fill ? MapPaint(fill) : null,
                                run.Stroke is { } stroke ? MapStroke(stroke) : null,
                                run.StrokePaint is { } strokePaint ? MapPaint(strokePaint) : null);
                            break;
                        }

                    case Opcode.DrawList:
                        {
                            DrawListView list = command.AsDrawList(payloads);
                            builder.DrawList(MapSubList(list.SubList), list.Transform);
                            break;
                        }

                    case Opcode.BeginTag:
                        builder.BeginTag(MapTag(command.AsBeginTag().Tag));
                        break;
                    case Opcode.EndTag:
                        builder.EndTag();
                        break;
                    case Opcode.BeginArtifact:
                        builder.BeginArtifact(command.AsBeginArtifact().Kind);
                        break;
                    case Opcode.EndArtifact:
                        builder.EndArtifact();
                        break;
                    case Opcode.Link:
                        {
                            LinkView link = command.AsLink();
                            builder.Link(MapPath(link.Region), MapLink(link.Target));
                            break;
                        }

                    case Opcode.BeginElement:
                        builder.BeginElement(command.AsBeginElement(payloads).ElementRef);
                        break;
                    default:
                        // Opcode.EndElement, the last opcode: a display list holds no undefined opcode.
                        builder.EndElement();
                        break;
                }
            }
        }

        private PathId MapPath(PathId id)
        {
            if (_paths[id.Index] == 0)
            {
                _paths[id.Index] = _target.AddPath(_source.Resources[id]).Index + 1;
            }

            return new PathId(_paths[id.Index] - 1);
        }

        private StrokeId MapStroke(StrokeId id)
        {
            if (_strokes[id.Index] == 0)
            {
                _strokes[id.Index] = _target.AddStroke(_source.Resources[id]).Index + 1;
            }

            return new StrokeId(_strokes[id.Index] - 1);
        }

        private GlyphRunId MapGlyphRun(GlyphRunId id)
        {
            if (_glyphRuns[id.Index] == 0)
            {
                _glyphRuns[id.Index] = _target.AddGlyphRun(_source.Resources[id]).Index + 1;
            }

            return new GlyphRunId(_glyphRuns[id.Index] - 1);
        }

        private LinkId MapLink(LinkId id)
        {
            if (_links[id.Index] == 0)
            {
                _links[id.Index] = _target.AddLink(_source.Resources[id]).Index + 1;
            }

            return new LinkId(_links[id.Index] - 1);
        }

        private TagId MapTag(TagId id)
        {
            if (_tags[id.Index] == 0)
            {
                _tags[id.Index] = _target.AddTag(_source.Resources[id]).Index + 1;
            }

            return new TagId(_tags[id.Index] - 1);
        }

        // Replays a source sub-list into a new sub-list of the target the first time it is needed.
        internal SubListId MapSubList(SubListId id)
        {
            if (_subLists[id.Index] == 0)
            {
                SubList subList = _source.Resources[id];
                DisplayListBuilder builder = _target.BeginSubList();
                builder.ColorFilter = Colors;
                Replay(builder, subList.Commands, subList.Payloads);
                _subLists[id.Index] = builder.EndSubList().Index + 1;
            }

            return new SubListId(_subLists[id.Index] - 1);
        }

        private ImageId MapImage(ImageId id)
        {
            if (_images[id.Index] == 0)
            {
                _images[id.Index] = CopyImage(_source.Resources[id]).Index + 1;
            }

            return new ImageId(_images[id.Index] - 1);
        }

        // Adds an image of the source, with the content and the overlay paints that it refers to, to the target.
        internal ImageId CopyImage(object image)
        {
            if (image is not ImageResource resource)
            {
                return _target.AddImage(image);
            }

            ImageEffectChain effects = MapImageEffects(resource.Effects);
            if (resource is { VectorContent: { } content, VectorSize: { } size })
            {
                SubListId mapped = MapSubList(content);
                if (mapped != content || !ReferenceEquals(effects, resource.Effects))
                {
                    resource = ImageResource.CreateVector(resource.Source, resource.Format, mapped, size, resource.Crop, effects, resource.PixelSize);
                }
            }
            else if (!ReferenceEquals(effects, resource.Effects))
            {
                resource = ImageResource.CreateRaster(
                    resource.Source, resource.Format, resource.PixelSize, resource.DpiX, resource.DpiY, resource.ColorSpace, resource.IccProfile, resource.Crop, effects);
            }

            return _target.AddImage(resource);
        }

        private ImageEffectChain MapImageEffects(ImageEffectChain effects)
        {
            ImageEffect[]? copies = null;
            for (int i = 0; i < effects.Count; i++)
            {
                if (effects[i] is FillOverlayImageEffect overlay && MapPaint(overlay.Paint) is var mapped && mapped != overlay.Paint)
                {
                    copies ??= [.. effects];
                    copies[i] = new FillOverlayImageEffect(mapped, overlay.Blend);
                }
            }

            return copies is null ? effects : ImageEffectChain.Create(copies);
        }

        internal PaintId MapPaint(PaintId id)
        {
            if (_paints[id.Index] == 0)
            {
                _paints[id.Index] = CopyPaint(_source.Resources[id]).Index + 1;
            }

            return new PaintId(_paints[id.Index] - 1);
        }

        // Adds a paint of the source, with the images, sub-lists and paths that it refers to, to the target.
        internal PaintId CopyPaint(Paint paint)
        {
            return _target.AddPaint(paint switch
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
            });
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
