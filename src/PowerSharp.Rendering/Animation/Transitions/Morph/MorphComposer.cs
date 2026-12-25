// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Animation.Formulas;
using PowerSharp.Animation.Morph;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Animation;

/// <summary>Puts the frames of a morph together (FR-ANI-575): the surroundings, the shapes that leave, and then the shapes that come in their order, each matched one with the shape that it comes from.</summary>
internal sealed class MorphComposer
{
    private readonly RenderSession _session;
    private readonly Side _outgoing;
    private readonly Side _incoming;
    private readonly MorphOptions _options;
    private readonly List<DisplayList> _leaving = [];
    private readonly List<Action<TransitionFrame, double, CancellationToken>> _coming = [];

    internal MorphComposer(RenderSession session, Slide outgoing, Slide incoming, MorphGranularity granularity, CancellationToken ct)
    {
        _session = session;
        _options = new MorphOptions(granularity);
        _outgoing = new Side(session, outgoing, ct);
        _incoming = new Side(session, incoming, ct);

        // The shapes of a group are matched one by one, so the group itself is not drawn.
        var partners = MorphMatcher.Match(outgoing, incoming, granularity)
            .Where(static pair => pair.Outgoing is not GroupShape && pair.Incoming is not GroupShape)
            .ToDictionary(static pair => pair.Incoming, static pair => pair.Outgoing, ReferenceEqualityComparer.Instance as IEqualityComparer<Shape>);
        var matched = new HashSet<Shape>(partners.Values, ReferenceEqualityComparer.Instance);
        _leaving.AddRange(GetLeaves(outgoing).Where(shape => !matched.Contains(shape)).Select(shape => Build(_outgoing, new PagePart(PagePartContent.Shape, shape), ct).DisplayList));
        foreach (Shape shape in GetLeaves(incoming))
        {
            _coming.Add(partners.TryGetValue(shape, out Shape? partner) ? CreatePair(partner, shape, ct) : CreateFading(shape, ct));
        }
    }

    internal DisplayList Compose(double progress, CancellationToken ct)
    {
        double s = MorphInterpolator.Ease(progress);
        var frame = new TransitionFrame(_outgoing.Surroundings, _incoming.Surroundings, TransitionKind.Morph, _options, progress, new SeededRandom(0));
        frame.Draw(TransitionPage.Outgoing);
        frame.Draw(TransitionPage.Incoming, opacity: s);
        foreach (DisplayList shape in _leaving)
        {
            Draw(frame, shape, MorphInterpolator.Leave(s));
        }

        foreach (Action<TransitionFrame, double, CancellationToken> draw in _coming)
        {
            ct.ThrowIfCancellationRequested();
            draw(frame, s, ct);
        }

        return frame.Build();
    }

    // All shapes that draw something themselves, from back to front, without those of a hidden group.
    private static IEnumerable<Shape> GetLeaves(Slide slide)
    {
        return Walk(slide.Shapes.Shapes);

        static IEnumerable<Shape> Walk(IEnumerable<Shape> shapes)
        {
            return shapes.Where(static shape => !shape.IsHidden).SelectMany(static shape => shape is GroupShape group ? Walk(group.Shapes) : [shape]);
        }
    }

    private Action<TransitionFrame, double, CancellationToken> CreateFading(Shape shape, CancellationToken ct)
    {
        DisplayList whole = Build(_incoming, new PagePart(PagePartContent.Shape, shape), ct).DisplayList;
        return (frame, s, _) => Draw(frame, whole, MorphInterpolator.Come(s));
    }

    private Action<TransitionFrame, double, CancellationToken> CreatePair(Shape outgoing, Shape incoming, CancellationToken ct)
    {
        MorphBox from = GetBox(outgoing);
        MorphBox to = GetBox(incoming);
        if (HasGeometry(outgoing) && HasGeometry(incoming))
        {
            Action<TransitionFrame, double, CancellationToken>? text = CreateText(outgoing, incoming, from, to, ct);
            var looks = new Looks(outgoing.GetEffectiveFormat(_outgoing.Slide), incoming.GetEffectiveFormat(_incoming.Slide));
            var way = MorphGeometry.Between(MorphGeometry.Of(outgoing), from.Size, MorphGeometry.Of(incoming), to.Size, ct);
            return (frame, s, ct) =>
            {
                DrawBody(frame, outgoing, incoming, looks, way, MorphBox.Between(from, to, s), s, ct);
                text?.Invoke(frame, s, ct);
            };
        }

        // Charts, tables, diagrams and objects are laid out once and their pictures stretched.
        DisplayList first = Build(_outgoing, new PagePart(PagePartContent.Shape, outgoing), ct).DisplayList;
        DisplayList second = Build(_incoming, new PagePart(PagePartContent.Shape, incoming) { ReportsModelTurn = MorphModel3D.IsTurned(outgoing, incoming) }, ct).DisplayList;
        return (frame, s, _) =>
        {
            (MorphBox own, MorphBox other) = MorphBox.Between(from, to, s);
            CrossFade(frame, first, MorphBox.Stretch(from, own), second, MorphBox.Stretch(to, other), s);
        };
    }

    private static bool HasGeometry(Shape shape)
    {
        return shape is AutoShape or Connector or PictureFrame && shape.Kind is ShapeKind.AutoShape or ShapeKind.TextBox or ShapeKind.Connector or ShapeKind.Picture;
    }

    // The bodies are drawn anew for each frame, so that lines keep their widths and corners their radii.
    private void DrawBody(TransitionFrame frame, Shape outgoing, Shape incoming, Looks looks, MorphGeometry? way, (MorphBox Outgoing, MorphBox Incoming) boxes, double s, CancellationToken ct)
    {
        (ShapeGeometry Outgoing, ShapeGeometry Incoming)? geometry = way?.Mix(s);
        PictureFill? picture = outgoing is PictureFrame first && incoming is PictureFrame second ? MorphPictures.Mix(first.Fill, second.Fill, s) : null;
        bool isOnePicture = picture is not null || (outgoing is not PictureFrame && incoming is not PictureFrame);
        EffectiveShapeFormat? format = way is { HasSingles: false } && isOnePicture && boxes.Outgoing == boxes.Incoming ? MorphInterpolator.Mix(picture is null ? looks.Outgoing : looks.Outgoing with { Fill = looks.Incoming.Fill }, _outgoing.Theme, looks.Incoming, _incoming.Theme, s) : null;
        if (format is not null)
        {
            Draw(frame, Body(_incoming, incoming, Look(boxes.Incoming, geometry?.Incoming) with { Format = format, Picture = picture }), 1);
            return;
        }

        CrossFade(frame, Body(_outgoing, outgoing, Look(boxes.Outgoing, geometry?.Outgoing)), null, Body(_incoming, incoming, Look(boxes.Incoming, geometry?.Incoming)), null, s);

        static ElementLook Look(MorphBox box, ShapeGeometry? geometry)
        {
            return new ElementLook(box.ToMatrix(), box.Size) { Geometry = geometry };
        }

        DisplayList Body(Side side, Shape shape, ElementLook look)
        {
            return Build(side, new PagePart(PagePartContent.ShapeWithoutText, shape) { Look = look }, ct).DisplayList;
        }
    }

    private Action<TransitionFrame, double, CancellationToken>? CreateText(Shape outgoing, Shape incoming, MorphBox from, MorphBox to, CancellationToken ct)
    {
        ScenePage first = Build(_outgoing, new PagePart(PagePartContent.Text, outgoing), ct);
        ScenePage second = Build(_incoming, new PagePart(PagePartContent.Text, incoming), ct);
        if (first.DisplayList.Commands.IsEmpty && second.DisplayList.Commands.IsEmpty)
        {
            return null;
        }

        // Warped text is bent as a whole and has no units.
        if (_options.Granularity != MorphGranularity.ByObject && first.Texts is [{ } firstText] && second.Texts is [{ } secondText])
        {
            List<MorphTextUnit> own = MorphText.GetUnits(firstText, _options.Granularity);
            List<MorphTextUnit> goal = MorphText.GetUnits(secondText, _options.Granularity);
            List<(int Outgoing, int Incoming)> pairs = MorphText.Match([.. own.Select(static unit => unit.Text)], [.. goal.Select(static unit => unit.Text)]);
            if (pairs.Count > 0)
            {
                SizeF slide = _incoming.Surroundings.PageSize;
                return (frame, s, ct) => CrossFade(
                    frame,
                    Build(_outgoing, new PagePart(PagePartContent.Text, outgoing) { Animation = MorphText.Move(outgoing, own, pairs.Select(pair => (pair.Outgoing, goal[pair.Incoming].Box)), s, slide, GetShare(MorphInterpolator.Leave(s), 1 - s)) }, ct).DisplayList,
                    null,
                    Build(_incoming, new PagePart(PagePartContent.Text, incoming) { Animation = MorphText.Move(incoming, goal, pairs.Select(pair => (pair.Incoming, own[pair.Outgoing].Box)), 1 - s, slide, GetShare(MorphInterpolator.Come(s), s)) }, ct).DisplayList,
                    null,
                    s);
            }
        }

        // Each text keeps its lines and goes with the middle of the shape.
        return (frame, s, _) =>
        {
            MorphBox box = MorphBox.Between(from, to, s).Incoming;
            CrossFade(frame, first.DisplayList, MorphBox.Move(from, box), second.DisplayList, MorphBox.Move(to, box), s);
        };
    }

    // The opacity that something has to have in a layer to be seen with another one.
    private static double GetShare(double opacity, double layer)
    {
        return layer > 0 ? Math.Min(1, opacity / layer) : 1;
    }

    private static MorphBox GetBox(Shape shape)
    {
        Matrix3x2 transform = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);
        return MorphBox.Of(transform, size);
    }

    private ScenePage Build(Side side, PagePart part, CancellationToken ct)
    {
        return _session.BuildPart(side.Slide, part, ct);
    }

    private static void Draw(TransitionFrame frame, DisplayList part, double opacity)
    {
        if (!part.Commands.IsEmpty)
        {
            frame.DrawList(frame.Builder.ImportSubList(part), null, opacity, 0);
        }
    }

    // The two add up, so that what is the same in both does not become translucent on the way.
    private static void CrossFade(TransitionFrame frame, DisplayList from, Matrix3x2? fromPlace, DisplayList to, Matrix3x2? toPlace, double s)
    {
        DisplayListBuilder builder = frame.Builder;
        using BuilderScope whole = builder.Layer(new LayerParams(1, isolated: true));
        Part(from, fromPlace, 1 - s, CompositeOperator.SourceOver);
        Part(to, toPlace, s, CompositeOperator.PlusLighter);

        void Part(DisplayList list, Matrix3x2? place, double opacity, CompositeOperator composite)
        {
            if (!list.Commands.IsEmpty && opacity > 0)
            {
                using BuilderScope layer = builder.Layer(new LayerParams((float)opacity, isolated: true, composite: composite));
                frame.DrawList(builder.ImportSubList(list), place, 1, 0);
            }
        }
    }

    private sealed record Looks(EffectiveShapeFormat Outgoing, EffectiveShapeFormat Incoming);

    private sealed class Side(RenderSession session, Slide slide, CancellationToken ct)
    {
        internal Slide Slide { get; } = slide;

        internal EffectiveTheme Theme { get; } = slide.GetEffectiveTheme();

        /// <summary>Gets the background with the shapes of the layout and master.</summary>
        internal DisplayList Surroundings { get; } = session.BuildPart(slide, new PagePart(PagePartContent.Surroundings), ct).DisplayList;
    }
}
