// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Rendering;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL2406: an element that is seen in color and not on a black-and-white page (spec 24 section 12.3, FR-SCN-526): its mode leaves it out, or turns all of it white where the page is white too.
/// The colors are those of spec 24 section 6.15.
/// </summary>
internal sealed class InvisibleInBlackWhiteRule(ILayoutMeasurement measurement) : SceneRule("PSL2406", measurement)
{
    // Lighter than this is white on a print, and colors that differ by less look the same.
    private const float LeastWhite = 0.99f;
    private const float SameColor = 0.01f;

    private static readonly BlackWhiteMode[] s_better = [BlackWhiteMode.Automatic, BlackWhiteMode.Gray];

    protected override void Check(LintContext context, SceneLintContext scenes)
    {
        Slide slide = context.Slide;
        SceneLintSlide scene = scenes.GetSlide(slide, context.CancellationToken);
        List<SceneShape> shapes = ShapesOf(context, scene);
        var looks = new Looks(slide.GetEffectiveTheme());
        IReadOnlySet<string>? drawn = null;
        List<SceneShape>? page = null;
        foreach (SceneShape shape in shapes)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            BlackWhiteMode mode = BlackWhiteModeResolver.Resolve(shape.Shape);
            bool isHidden = BlackWhiteModeResolver.IsHidden(shape.Shape, OutputColorMode.BlackAndWhite);
            if (shape.Shape is GroupShape || !(isHidden || looks.IsWhite(shape.Shape, mode)))
            {
                continue;
            }

            drawn ??= scenes.GetDrawn(slide, context.CancellationToken);
            page ??= [.. InheritedOf(slide, scene), .. shapes];
            SceneShape[] behind = [.. page.Where(other => other.Metrics.ZIndex < shape.Metrics.ZIndex && other.Shape is not GroupShape && Touch(other, shape) && drawn.Contains(other.Metrics.Ref.ToString()))];
            if (!drawn.Contains(shape.Metrics.Ref.ToString()) || !looks.IsSeenInColor(slide, shape.Shape, behind) || !(isHidden || looks.IsPageWhite(slide, shape, behind)))
            {
                continue;
            }

            // Automatic leaves gradients, patterns and pictures without a line white; their grays are seen.
            int better = Array.FindIndex(s_better, other => !looks.IsWhite(shape.Shape, other));
            DeckOperation[] fix = better < 0 ? [] : [new SetBlackWhiteModeOperation { Targets = [shape.Metrics.Ref.ToString()], Mode = s_better[better] }];
            context.Report(
                shape.Metrics.Ref,
                isHidden ? "The mode {mode} leaves it out." : "The mode {mode} makes it white on white.",
                [new LintValue("mode", JsonNamingPolicy.CamelCase.ConvertName(mode.ToString()))],
                fix);
        }
    }

    // What the layout and the master draw behind the shapes of the slide.
    private static IEnumerable<SceneShape> InheritedOf(Slide slide, SceneLintSlide scene)
    {
        foreach (SlideBase? page in new SlideBase?[] { slide.Layout?.Master, slide.Layout })
        {
            foreach (Shape shape in page?.Shapes.Descendants() ?? [])
            {
                if (ElementRef.TryOf(shape, out ElementRef? reference) && scene.Metrics.Find(reference) is { } metrics)
                {
                    yield return new SceneShape(shape, metrics);
                }
            }
        }
    }

    private static bool Touch(SceneShape a, SceneShape b)
    {
        return RectangleF.Intersect(a.Metrics.VisualBounds, b.Metrics.VisualBounds) is { IsEmpty: false };
    }

    /// <summary>What the shapes of a page look like.</summary>
    private sealed class Looks(EffectiveTheme theme)
    {
        /// <summary>Tells whether everything that a shape draws is white on a black-and-white page.</summary>
        internal bool IsWhite(Shape shape, BlackWhiteMode mode, bool withLine = true)
        {
            switch (shape)
            {
                case AutoShape or Connector or PictureFrame:
                    break;
                case Table:
                    // Tables ignore the mode; their borders and their text are black.
                    return false;
                default:
                    // Charts, diagrams and the like have parts of every kind.
                    return mode == BlackWhiteMode.White;
            }

            foreach ((PaintRole role, Fill? fill) in PartsOf(shape))
            {
                if ((withLine || role != PaintRole.Line) && !IsWhite(fill, BlackWhiteColorMapper.GetTone(mode, OutputColorMode.BlackAndWhite, role)))
                {
                    return false;
                }
            }

            // A solid area without a line has an outline where lines are black or gray (WhiteShapeOutline).
            EffectiveShapeFormat format = shape.GetEffectiveFormat();
            return !withLine
                || format.Line.IsVisible
                || format.Fill.Value is not SolidFill solid
                || theme.Resolve(solid.Color).A <= 0
                || mode == BlackWhiteMode.Black
                || BlackWhiteColorMapper.GetTone(mode, OutputColorMode.BlackAndWhite, PaintRole.Line) is not (ColorTone.Black or ColorTone.MediumGray);
        }

        /// <summary>Tells whether the page is white behind a shape.</summary>
        internal bool IsPageWhite(Slide slide, SceneShape shape, SceneShape[] behind)
        {
            EffectiveBackground background = slide.GetEffectiveBackground();
            BlackWhiteMode mode = background.Source.BackgroundOrNull?.BlackWhiteMode is { } declared and not BlackWhiteMode.Unknown ? declared : BlackWhiteMode.White;
            if (background.Fill.Value is not NoFill && !IsWhite(background.Fill.Value, BlackWhiteColorMapper.GetTone(mode, OutputColorMode.BlackAndWhite, PaintRole.Fill)))
            {
                return false;
            }

            // The line around a larger shape is not behind this one.
            return Array.TrueForAll(
                behind,
                other => BlackWhiteModeResolver.IsHidden(other.Shape, OutputColorMode.BlackAndWhite)
                    || IsWhite(other.Shape, BlackWhiteModeResolver.Resolve(other.Shape), withLine: !Contains(other.Metrics.GeometryBounds, shape.Metrics.VisualBounds)));
        }

        /// <summary>Tells whether a shape differs from what is behind it in color. What has no single color differs.</summary>
        internal bool IsSeenInColor(Slide slide, Shape shape, SceneShape[] behind)
        {
            if (shape is not (AutoShape or Connector or PictureFrame) || slide.GetEffectiveBackground().Fill.Value is not (SolidFill or NoFill))
            {
                return true;
            }

            var colors = new List<ColorF> { slide.GetEffectiveBackground().Fill.Value is SolidFill page ? theme.Resolve(page.Color) : new ColorF(1, 1, 1, 1) };
            foreach (SceneShape other in behind)
            {
                foreach ((_, Fill? fill) in PartsOf(other.Shape))
                {
                    if (fill is not SolidFill solid)
                    {
                        return true;
                    }

                    colors.Add(theme.Resolve(solid.Color));
                }
            }

            return PartsOf(shape).Any(part => part.Fill is not SolidFill solid || colors.Exists(color => !IsSame(color, theme.Resolve(solid.Color))));
        }

        // What a shape draws and with which fill; null for colors of many kinds.
        private IEnumerable<(PaintRole Role, Fill? Fill)> PartsOf(Shape shape)
        {
            if (shape is not (AutoShape or Connector or PictureFrame))
            {
                yield return (PaintRole.Picture, null);
                yield break;
            }

            EffectiveShapeFormat format = shape.GetEffectiveFormat();
            if (shape is not Connector && format.Fill.Value is not NoFill && !(format.Fill.Value is SolidFill solid && theme.Resolve(solid.Color).A <= 0))
            {
                yield return (PaintRole.Fill, format.Fill.Value);
            }

            if (shape is PictureFrame)
            {
                yield return (PaintRole.Picture, null);
            }

            if (format.Line.IsVisible)
            {
                yield return (PaintRole.Line, format.Line.Fill.Value);
            }

            if (shape is AutoShape { TextBody: { } body } && PlaceholderFilter.HasContent(body))
            {
                yield return (PaintRole.Text, null);
            }
        }

        private bool IsWhite(Fill? fill, ColorTone tone)
        {
            return tone == ColorTone.White || (fill is SolidFill solid && BlackWhiteColorMapper.Map(theme.Resolve(solid.Color), tone) is { R: >= LeastWhite, G: >= LeastWhite, B: >= LeastWhite });
        }

        private static bool IsSame(ColorF a, ColorF b)
        {
            return Math.Abs(a.R - b.R) <= SameColor && Math.Abs(a.G - b.G) <= SameColor && Math.Abs(a.B - b.B) <= SameColor;
        }

        private static bool Contains(RectangleF outer, RectangleF inner)
        {
            return outer.Left <= inner.Left && outer.Top <= inner.Top && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;
        }
    }
}
