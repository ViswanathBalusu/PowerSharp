// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Odf.Timing;

/// <summary>Reads the elements of a timing tree that change something: the behaviors and the commands (FR-ODP-294, FR-ODP-296).</summary>
internal sealed class SmilBehaviorReader
{
    /// <summary>What PowerPoint writes to play a medium from its start.</summary>
    private const string PlayFromStart = "playFrom(0.0)";

    private readonly Action<string> _report;
    private readonly bool _usesMarkers;

    /// <summary>Initializes the reader.</summary>
    /// <param name="report">Reports what is dropped or approximated (PS2321).</param>
    /// <param name="usesMarkers">Whether the markers of PowerSharp are read.</param>
    public SmilBehaviorReader(Action<string> report, bool usesMarkers)
    {
        _report = report;
        _usesMarkers = usesMarkers;
    }

    /// <summary>Reads a behavior.</summary>
    /// <param name="element">The element.</param>
    /// <param name="target">What it animates.</param>
    /// <returns>The behavior without its times, or <see langword="null"/> when it is dropped, which is reported.</returns>
    public BehaviorNode? Read(OdfStyleElement element, AnimationTarget target)
    {
        BehaviorNode? behavior = element.LocalName switch
        {
            "set" => ReadSet(element),
            "animate" => ReadAnimate(element),
            "animateColor" => ReadColor(element),
            "animateMotion" => ReadMotion(element),
            "animateTransform" => ReadTransform(element),
            "transitionFilter" => ReadFilter(element),
            "command" => ReadCommand(element),
            _ => null,
        };
        if (behavior is null)
        {
            _report(element.LocalName);
            return null;
        }

        behavior.Target = target;
        behavior.Additive = (Smil(element, "additive") ?? (_usesMarkers ? element.GetAttribute(OdfNamespace.PowerSharp, "additive") : null)) switch
        {
            "base" => BehaviorAdditive.Base,
            "sum" => BehaviorAdditive.Sum,
            "replace" => BehaviorAdditive.Replace,
            "multiply" => BehaviorAdditive.Multiply,
            "none" => BehaviorAdditive.None,
            _ => null,
        };
        behavior.Accumulate = Smil(element, "accumulate") switch
        {
            "sum" => BehaviorAccumulate.Always,
            "none" => BehaviorAccumulate.None,
            _ => null,
        };
        return behavior;
    }

    internal static string? Smil(OdfStyleElement element, string localName)
    {
        return element.GetAttribute(OdfNamespace.Smil, localName)?.Trim();
    }

    private static AnimatedAttributeRow? RowOf(OdfStyleElement element)
    {
        return AnimatedAttributeTable.Find(Smil(element, "attributeName"));
    }

    private static T Named<T>(T behavior, AnimatedAttributeRow row)
        where T : BehaviorNode
    {
        behavior.AttributeNames.Add(row.Attribute);
        behavior.Override = row.IsTextStyle ? BehaviorOverride.ChildStyle : null;
        return behavior;
    }

    private static ColorSpec? ColorOf(string? text)
    {
        return text is not null && OdfColor.TryParse(text, out Rgb24 color) ? ColorSpec.FromSrgb(color) : null;
    }

    private static List<string> Split(string? text)
    {
        return string.IsNullOrWhiteSpace(text) ? [] : [.. text.Split(';', StringSplitOptions.TrimEntries)];
    }

    // The first and the last value of a behavior: from and to, or what the list of values begins and ends with.
    private (string? From, string? To) EndsOf(OdfStyleElement element)
    {
        List<string> values = Split(Smil(element, "values"));
        if (values.Count == 0)
        {
            return (Smil(element, "from"), Smil(element, "to"));
        }

        if (values.Count > 2)
        {
            _report("values");
        }

        return (values.Count > 1 ? values[0] : null, values[^1]);
    }

    private static SetBehavior? ReadSet(OdfStyleElement element)
    {
        if (RowOf(element) is not { } row || element.GetAttribute(OdfNamespace.Smil, "to") is not { } to || VariantOf(to, row, isNumberKept: true) is not { } value)
        {
            return null;
        }

        return Named(new SetBehavior { ToValue = value }, row);
    }

    // PowerPoint has numbers in key frames and text in the value of a set behavior.
    private static AnimVariant? VariantOf(string text, AnimatedAttributeRow row, bool isNumberKept)
    {
        if (row.Kind == OdfAnimatedValueKind.Color)
        {
            return ColorOf(text) is { } color ? new ColorVariant(color) : null;
        }

        string value = SmilAnimationValues.ToModel(text, row);
        return !isNumberKept && row.ValueType == AnimateValueType.Number && OdfNumber.TryParseDouble(value, out double number) && Math.Abs(number) <= float.MaxValue
            ? new FloatVariant((float)number)
            : new StringVariant(value);
    }

    private AnimateBehavior? ReadAnimate(OdfStyleElement element)
    {
        if (RowOf(element) is not { } row)
        {
            return null;
        }

        string? mode = Smil(element, "calcMode");
        if (mode is "spline" or "paced" || Smil(element, "keySplines") is not null)
        {
            _report("keySplines");
        }

        AnimateBehavior behavior = Named(new AnimateBehavior { CalcMode = mode == "discrete" ? AnimateCalcMode.Discrete : AnimateCalcMode.Linear, ValueType = row.ValueType }, row);
        List<string> values = Split(Smil(element, "values"));
        string? formula = element.GetAttribute(OdfNamespace.Anim, "formula");
        if (values.Count > 0)
        {
            KeyTime[] times = TimesOf(element, values.Count, mode == "discrete");
            for (int i = 0; i < values.Count; i++)
            {
                if (VariantOf(values[i], row, isNumberKept: false) is not { } value)
                {
                    return null;
                }

                behavior.Keyframes.Add(new AnimationKeyframe(times[i], value, i == 0 && !string.IsNullOrWhiteSpace(formula) ? SmilAnimationValues.ToModel(formula, row) : null));
            }

            return behavior;
        }

        behavior.FromValue = TextOf("from");
        behavior.ToValue = TextOf("to");
        behavior.ByValue = TextOf("by");
        return behavior.ToValue is null && behavior.ByValue is null ? null : behavior;

        string? TextOf(string name)
        {
            return Smil(element, name) is { Length: > 0 } text ? SmilAnimationValues.ToModel(text, row) : null;
        }
    }

    // The key times, or equal steps when they do not fit the values.
    private KeyTime[] TimesOf(OdfStyleElement element, int count, bool isDiscrete)
    {
        List<string> texts = Split(Smil(element, "keyTimes"));
        var times = new KeyTime[count];
        bool isValid = texts.Count == count;
        double last = 0;
        for (int i = 0; i < count && isValid; i++)
        {
            isValid = OdfNumber.TryParseDouble(texts[i], out double time) && time >= last && time <= 1;
            if (isValid)
            {
                times[i] = KeyTime.FromFraction(time);
                last = time;
            }
        }

        if (isValid)
        {
            return times;
        }

        if (texts.Count > 0)
        {
            _report("keyTimes");
        }

        int steps = isDiscrete ? count : Math.Max(count - 1, 1);
        for (int i = 0; i < count; i++)
        {
            times[i] = KeyTime.FromFraction((double)i / steps);
        }

        return times;
    }

    private AnimateColorBehavior? ReadColor(OdfStyleElement element)
    {
        if (RowOf(element) is not { Kind: OdfAnimatedValueKind.Color } row)
        {
            return null;
        }

        (string? from, string? to) = EndsOf(element);
        ColorOffset? by = null;
        if (Smil(element, "by") is { } offset)
        {
            by = SmilAnimationValues.ReadColor(offset, out Rgb24 color, out double hue, out double saturation, out double luminance) switch
            {
                1 => new RgbOffset(Ratio.FromFraction(color.R / 255d), Ratio.FromFraction(color.G / 255d), Ratio.FromFraction(color.B / 255d)),
                2 when Math.Abs(hue) <= 36_000 => new HslOffset(Angle.FromDegrees(hue), Ratio.FromFraction(saturation), Ratio.FromFraction(luminance)),
                _ => null,
            };
        }

        AnimateColorBehavior behavior = Named(
            new AnimateColorBehavior
            {
                ColorSpace = element.GetAttribute(OdfNamespace.Anim, "color-interpolation")?.Trim() == "hsl" ? ColorAnimationSpace.Hsl : ColorAnimationSpace.Rgb,
                Direction = element.GetAttribute(OdfNamespace.Anim, "color-interpolation-direction")?.Trim() == "counter-clockwise" ? ColorAnimationDirection.CounterClockwise : ColorAnimationDirection.Clockwise,
                FromColor = ColorOf(from),
                ToColor = ColorOf(to),
                ByOffset = by,
            },
            row);
        return behavior.ToColor is null && by is null ? null : behavior;
    }

    private AnimateMotionBehavior? ReadMotion(OdfStyleElement element)
    {
        AnimateMotionBehavior behavior = CreateMotion();
        if (element.GetAttribute(OdfNamespace.Svg, "path") is { } text && !string.IsNullOrWhiteSpace(text))
        {
            if (!MotionPath.TryParse(text.Trim(), out MotionPath? path))
            {
                return null;
            }

            // PowerPoint ends a path that is not closed.
            behavior.Path = path.Segments is [.., { Command: MotionPathCommand.Close or MotionPathCommand.End }] ? path : MotionPath.Create([.. path.Segments, MotionPathSegment.End()]);
            return behavior;
        }

        return SetPoints(behavior, element) ? behavior : null;
    }

    private static AnimateMotionBehavior CreateMotion()
    {
        var behavior = new AnimateMotionBehavior { Origin = MotionOrigin.Layout, PathEditMode = MotionPathEditMode.Relative, PointTypes = string.Empty };
        behavior.AttributeNames.Add(AnimatedAttribute.PptX);
        behavior.AttributeNames.Add(AnimatedAttribute.PptY);
        return behavior;
    }

    private bool SetPoints(AnimateMotionBehavior behavior, OdfStyleElement element)
    {
        (string? from, string? to) = EndsOf(element);
        behavior.FromPoint = PointOf(from) is { } start ? new SlidePoint(start.X, start.Y) : null;
        behavior.ToPoint = PointOf(to) is { } end ? new SlidePoint(end.X, end.Y) : null;
        behavior.ByPoint = PointOf(Smil(element, "by")) is { } by ? new SlidePoint(by.X, by.Y) : null;
        return behavior.ToPoint is not null || behavior.ByPoint is not null;
    }

    private static (double X, double Y)? PointOf(string? text)
    {
        if (text is null)
        {
            return null;
        }

        string[] parts = text.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length is 1 or 2 && OdfNumber.TryParseDouble(parts[0], out double x) && Math.Abs(x) <= 1000
            ? parts.Length == 1 ? (x, x) : OdfNumber.TryParseDouble(parts[1], out double y) && Math.Abs(y) <= 1000 ? (x, y) : null
            : null;
    }

    private static ScalePoint? ScaleOf(string? text)
    {
        return PointOf(text) is { } point ? new ScalePoint(Ratio.FromFraction(point.X), Ratio.FromFraction(point.Y)) : null;
    }

    private static Angle? AngleOf(string? text)
    {
        return text is not null && OdfNumber.TryParseDouble(text, out double degrees) && Math.Abs(degrees) <= 35_000 ? Angle.FromDegrees(degrees) : null;
    }

    private BehaviorNode? ReadTransform(OdfStyleElement element)
    {
        switch (element.GetAttribute(OdfNamespace.Svg, "type")?.Trim())
        {
            case "scale":
                (string? from, string? to) = EndsOf(element);
                var scale = new AnimateScaleBehavior { From = ScaleOf(from), To = ScaleOf(to), By = ScaleOf(Smil(element, "by")) };
                return scale.To is null && scale.By is null ? null : scale;
            case "rotate":
                (from, to) = EndsOf(element);
                var rotation = new AnimateRotationBehavior { From = AngleOf(from), To = AngleOf(to), By = AngleOf(Smil(element, "by")) };
                rotation.AttributeNames.Add(AnimatedAttribute.R);
                return rotation.To is null && rotation.By is null ? null : rotation;
            case "translate":
                AnimateMotionBehavior motion = CreateMotion();
                return SetPoints(motion, element) ? motion : null;
            case "skewX":
            case "skewY":
                (from, to) = EndsOf(element);
                string? by = Smil(element, "by");
                if (to is null && by is null)
                {
                    return null;
                }

                var skew = new AnimateBehavior { CalcMode = AnimateCalcMode.Linear, ValueType = AnimateValueType.Number, FromValue = from, ToValue = to, ByValue = by };
                skew.AttributeNames.Add(element.GetAttribute(OdfNamespace.Svg, "type")!.Trim() == "skewX" ? AnimatedAttribute.Xshear : AnimatedAttribute.Yshear);
                return skew;
            default:
                return null;
        }
    }

    private AnimateEffectBehavior? ReadFilter(OdfStyleElement element)
    {
        string? type = Smil(element, "type");
        if (string.IsNullOrEmpty(type))
        {
            return null;
        }

        TransitionFilterRow? row = TransitionFilterTable.Find(type, Smil(element, "subtype"), Smil(element, "direction") == "reverse", out bool isExact);
        if (!isExact)
        {
            _report("transitionFilter");
        }

        return new AnimateEffectBehavior
        {
            Transition = Smil(element, "mode") == "out" ? FilterTransition.Out : FilterTransition.In,
            Filter = row?.ToFilter() ?? FilterSpec.Create(FilterKind.Fade),
        };
    }

    private static CommandBehavior? ReadCommand(OdfStyleElement element)
    {
        switch (element.GetAttribute(OdfNamespace.Anim, "command")?.Trim())
        {
            case "play":
                return new CommandBehavior { Kind = CommandKind.Call, Command = PlayFromStart };
            case "toggle-pause":
                return new CommandBehavior { Kind = CommandKind.Call, Command = MediaCommand.TogglePause.ToString() };
            case "stop":
                return new CommandBehavior { Kind = CommandKind.Call, Command = MediaCommand.Stop.ToString() };
            case "verb":
                string verb = "0";
                foreach (OdfStyleElement param in element.Children)
                {
                    if (param.Is(OdfNamespace.Anim, "param") && param.GetAttribute(OdfNamespace.Anim, "name")?.Trim() == "verb"
                        && OdfNumber.TryParseInt32(param.GetAttribute(OdfNamespace.Anim, "value") ?? string.Empty, out int index))
                    {
                        verb = OdfNumber.Format(index);
                    }
                }

                return new CommandBehavior { Kind = CommandKind.Verb, Command = verb };
            default:
                return null;
        }
    }
}
