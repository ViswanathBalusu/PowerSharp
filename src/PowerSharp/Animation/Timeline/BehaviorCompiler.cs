// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Animation;

/// <summary>Makes the programs of behaviors. A behavior that the engine cannot evaluate has none, and a problem that says why (FR-ANI-425).</summary>
/// <param name="colors">Resolves the colors of the slide.</param>
internal sealed class BehaviorCompiler(EffectiveTheme colors)
{
    // What a browser and not PowerPoint does; PowerPoint writes it beside its own behavior.
    private const string BrowserContext = "IE";

    /// <summary>Makes the program of a behavior.</summary>
    /// <param name="node">The behavior.</param>
    /// <param name="problem">Why there is no program, or what the program leaves out; <see langword="null"/> when nothing is wrong.</param>
    /// <returns>The program, or <see langword="null"/>.</returns>
    public BehaviorProgram? Compile(BehaviorNode node, out string? problem)
    {
        problem = null;
        if (string.Equals(node.RuntimeContext, BrowserContext, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return node switch
        {
            AnimateBehavior animate => Compile(animate, out problem),
            AnimateColorBehavior color => Compile(color, out problem),
            SetBehavior set => Compile(set, out problem),
            AnimateMotionBehavior motion => Compile(motion, out problem),
            AnimateRotationBehavior rotation => Compile(rotation, out problem),
            AnimateScaleBehavior scale => Compile(scale, out problem),
            AnimateEffectBehavior effect => Compile(effect, out problem),
            _ => null,
        };
    }

    private static AttributeInfo[] Attributes(BehaviorNode node, out string? problem)
    {
        var known = new List<AttributeInfo>();
        problem = node.AttributeNames.Count == 0 ? "The behavior names no attribute." : null;
        foreach (AnimatedAttribute attribute in node.AttributeNames)
        {
            if (AttributeCatalog.Find(attribute) is { } info && (known.Count == 0 || (known[0].IsColor == info.IsColor && known[0].IsDiscrete == info.IsDiscrete)))
            {
                known.Add(info);
            }
            else
            {
                problem ??= "The engine does not evaluate the attribute " + attribute.Name + ".";
            }
        }

        return [.. known];
    }

    private static CompositionMode ModeOf(BehaviorNode node, bool isOffsetOnly)
    {
        return AttributeSandwich.ModeOf(node.Additive, isOffsetOnly);
    }

    private static string? TextOf(AnimVariant? value)
    {
        return value switch
        {
            StringVariant text => text.Value,
            BoolVariant flag => flag.Value ? "true" : "false",
            IntVariant number => number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            FloatVariant number => number.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private ColorF? ColorOf(AnimVariant? value)
    {
        return value switch
        {
            ColorVariant color => ColorResolver.Resolve(color.Value, colors),
            StringVariant { Value: ['#', .. { Length: 6 } digits] } when uint.TryParse(digits, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out uint rgb) => Quantization.ToColorF(new Rgba32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255)),
            _ => null,
        };
    }

    private BehaviorProgram? Compile(AnimateBehavior node, out string? problem)
    {
        AttributeInfo[] attributes = Attributes(node, out problem);
        if (attributes.Length == 0)
        {
            return null;
        }

        bool isDiscrete = node.CalcMode == AnimateCalcMode.Discrete;
        BehaviorProgram? program = attributes[0].IsColor ? CompileColors(node, attributes, isDiscrete) : attributes[0].IsDiscrete ? CompileTexts(node, attributes) : CompileNumbers(node, attributes, isDiscrete);
        problem ??= program is null ? "The behavior has no values that the engine can evaluate." : null;
        return program;
    }

    // The time of each keyframe. One without a time holds the value before it, so it has no place of its own.
    private static IEnumerable<(double Time, AnimationKeyframe Frame)> FramesOf(AnimateBehavior node)
    {
        return node.Keyframes.Where(static frame => !frame.Time.IsIndefinite).Select(static frame => (frame.Time.Fraction!.Value.Units / (double)Primitives.Ratio.UnitsPerWhole, frame));
    }

    private static NumberProgram? CompileNumbers(AnimateBehavior node, AttributeInfo[] attributes, bool isDiscrete)
    {
        bool accumulates = node.Accumulate == BehaviorAccumulate.Always;
        if (node.Keyframes.Count > 0)
        {
            var frames = new List<NumberFrame>();
            foreach ((double time, AnimationKeyframe frame) in FramesOf(node))
            {
                ValueSource? value = null;
                ValueSource? formula = null;
                if (frame.Value is not null)
                {
                    if (!ValueSource.TryRead(frame.Value, out ValueSource read))
                    {
                        return null;
                    }

                    value = read;
                }

                if (!string.IsNullOrWhiteSpace(frame.Formula))
                {
                    if (!ValueSource.TryRead(frame.Formula, out ValueSource read))
                    {
                        return null;
                    }

                    formula = read;
                }

                if (value is null && formula is null)
                {
                    return null;
                }

                frames.Add(new NumberFrame(time, value, formula));
            }

            return frames.Count == 0 ? null : new NumberProgram(attributes, [.. frames], NumberProgram.FrameKind.Values, isDiscrete, ModeOf(node, isOffsetOnly: false), accumulates);
        }

        ValueSource? from = Read(node.FromValue ?? node.From);
        ValueSource? to = Read(node.ToValue ?? node.To);
        ValueSource? by = Read(node.ByValue ?? node.By);
        if (from is { } start && (to is not null || by is not null))
        {
            if (to is { } end)
            {
                double middle = isDiscrete ? 0.5 : 1;
                return new NumberProgram(attributes, [new NumberFrame(0, start, null), new NumberFrame(middle, end, null)], NumberProgram.FrameKind.Values, isDiscrete, ModeOf(node, isOffsetOnly: false), accumulates);
            }

            return new NumberProgram(attributes, [new NumberFrame(0, start, null), new NumberFrame(1, by, null)], NumberProgram.FrameKind.StartAndOffset, isDiscrete, ModeOf(node, isOffsetOnly: false), accumulates);
        }

        return to is { } last ? new NumberProgram(attributes, [new NumberFrame(0, last, null)], NumberProgram.FrameKind.End, isDiscrete, ModeOf(node, isOffsetOnly: false), accumulates)
            : by is { } offset ? new NumberProgram(attributes, [new NumberFrame(0, offset, null)], NumberProgram.FrameKind.Offset, isDiscrete, ModeOf(node, isOffsetOnly: true), accumulates)
            : null;
    }

    private static ValueSource? Read(string? text)
    {
        return !string.IsNullOrWhiteSpace(text) && ValueSource.TryRead(text, out ValueSource value) ? value : null;
    }

    private static TextProgram? CompileTexts(AnimateBehavior node, AttributeInfo[] attributes)
    {
        var frames = new List<(double Time, string Text)>();
        foreach ((double time, AnimationKeyframe frame) in FramesOf(node))
        {
            if (TextOf(frame.Value) is not { } text)
            {
                return null;
            }

            frames.Add((time, text));
        }

        if (frames.Count == 0 && (node.ToValue ?? node.To) is { } to)
        {
            if ((node.FromValue ?? node.From) is { } from)
            {
                frames.Add((0, from));
                frames.Add((0.5, to));
            }
            else
            {
                frames.Add((0, to));
            }
        }

        return frames.Count == 0 ? null : new TextProgram(attributes, [.. frames]);
    }

    private ColorProgram? CompileColors(AnimateBehavior node, AttributeInfo[] attributes, bool isDiscrete)
    {
        var frames = new List<(double Time, ColorF? Color)>();
        foreach ((double time, AnimationKeyframe frame) in FramesOf(node))
        {
            if (ColorOf(frame.Value) is not { } color)
            {
                return null;
            }

            frames.Add((time, color));
        }

        return frames.Count == 0 ? null : new ColorProgram(attributes, [.. frames], null, isDiscrete, ColorAnimationSpace.Rgb, ColorAnimationDirection.Clockwise);
    }

    private ColorProgram? Compile(AnimateColorBehavior node, out string? problem)
    {
        AttributeInfo[] attributes = [.. Attributes(node, out problem).Where(static attribute => attribute.IsColor)];
        if (attributes.Length == 0)
        {
            problem ??= "The behavior animates no color.";
            return null;
        }

        ColorF? from = node.FromColor is { } first ? ColorResolver.Resolve(first, colors) : null;
        ColorAnimationSpace space = node.ColorSpace ?? ColorAnimationSpace.Rgb;
        ColorAnimationDirection direction = node.Direction ?? ColorAnimationDirection.Clockwise;
        if (node.ToColor is { } last)
        {
            return new ColorProgram(attributes, [(0, from), (1, ColorResolver.Resolve(last, colors))], null, isDiscrete: false, space, direction);
        }

        if (node.ByOffset is { } by)
        {
            return new ColorProgram(attributes, [(0, from)], by, isDiscrete: false, space, direction);
        }

        problem ??= "The behavior has no color to go to.";
        return null;
    }

    private BehaviorProgram? Compile(SetBehavior node, out string? problem)
    {
        AttributeInfo[] attributes = Attributes(node, out problem);
        if (attributes.Length == 0)
        {
            return null;
        }

        BehaviorProgram? program = null;
        if (attributes[0].IsColor)
        {
            program = (ColorOf(node.ToValue) ?? (node.ToValue is null && node.To is { } name ? ColorOf(new StringVariant(name)) : null)) is { } color
                ? new ColorProgram(attributes, [(0, color)], null, isDiscrete: true, ColorAnimationSpace.Rgb, ColorAnimationDirection.Clockwise)
                : null;
        }
        else if (attributes[0].IsDiscrete)
        {
            program = (TextOf(node.ToValue) ?? node.To) is { } text ? new TextProgram(attributes, [(0, text)]) : null;
        }
        else if ((node.ToValue is { } value && ValueSource.TryRead(value, out ValueSource source)) || (node.To is { } plain && ValueSource.TryRead(plain, out source)))
        {
            program = new NumberProgram(attributes, [new NumberFrame(0, source, null)], NumberProgram.FrameKind.Values, isDiscrete: true, ModeOf(node, isOffsetOnly: false), node.Accumulate == BehaviorAccumulate.Always);
        }

        problem ??= program is null ? "The behavior has no value that the engine can evaluate." : null;
        return program;
    }

    private static MotionProgram? Compile(AnimateMotionBehavior node, out string? problem)
    {
        problem = null;
        FlattenedMotionPath? path = null;
        if (node.Path is { } drawn)
        {
            MotionPath turned = node.PathRotation is { } angle && angle != Primitives.Angle.Zero ? MotionPathGeometry.Rotate(drawn, node.RotationCenter ?? SlidePoint.Zero, angle) : drawn;
            path = MotionPathGeometry.Flatten(turned);
        }
        else if (node.ToPoint is null && node.ByPoint is null)
        {
            problem = "The motion has no path and no point to go to.";
            return null;
        }

        bool isOffset = path is null && node.ToPoint is null;
        bool namesNone = node.AttributeNames.Count == 0;
        return new MotionProgram(
            path,
            node.FromPoint,
            node.ToPoint ?? node.ByPoint ?? SlidePoint.Zero,
            isOffset,
            ModeOf(node, isOffset && node.FromPoint is null),
            node.Accumulate == BehaviorAccumulate.Always,
            namesNone || node.AttributeNames.Contains(AnimatedAttribute.PptX),
            namesNone || node.AttributeNames.Contains(AnimatedAttribute.PptY));
    }

    private static RotationProgram? Compile(AnimateRotationBehavior node, out string? problem)
    {
        problem = null;
        if ((node.To ?? node.By) is not { } angle)
        {
            problem = "The rotation has no angle to go to.";
            return null;
        }

        bool isOffset = node.To is null;
        return new RotationProgram(node.From?.Degrees, angle.Degrees, isOffset, ModeOf(node, isOffset && node.From is null), node.Accumulate == BehaviorAccumulate.Always);
    }

    private static ScaleProgram? Compile(AnimateScaleBehavior node, out string? problem)
    {
        problem = null;
        if (node.To is null && node.By is null && node.From is null)
        {
            problem = "The scale has no size to go to.";
            return null;
        }

        return new ScaleProgram(ScaleProgram.Factors(node.From), ScaleProgram.Factors(node.To), ScaleProgram.Factors(node.By), ModeOf(node, isOffsetOnly: false), node.ZoomContents);
    }

    private static FilterProgram? Compile(AnimateEffectBehavior node, out string? problem)
    {
        problem = null;
        double? progress = node.Progress is { } given && ValueSource.TryRead(given, out ValueSource source) ? Math.Clamp(source.Get(default, default, 0, default), 0, 1) : null;
        bool isOut = node.Transition == FilterTransition.Out;
        FilterSpec? filter = node.Filter;
        if (filter is null || filter.Kind is FilterKind.None)
        {
            problem = "The behavior has no filter.";
            return null;
        }

        if (!filter.IsSupported || filter.Kind == FilterKind.Unknown)
        {
            problem = "The filter is not known and is drawn as a fade.";
            return new FilterProgram(FilterKind.Fade, null, null, isOut, progress, node.PropertyList);
        }

        return new FilterProgram(filter.Kind, filter.Parameter, filter.Spokes, isOut, progress, node.PropertyList);
    }
}
