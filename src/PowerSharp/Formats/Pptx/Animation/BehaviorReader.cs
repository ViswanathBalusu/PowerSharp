// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads the eight behaviors (SR-ANI-060 to SR-ANI-070).</summary>
internal static class BehaviorReader
{
    /// <summary>Creates the behavior of an element.</summary>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The behavior, or <see langword="null"/> when the element is none.</returns>
    public static BehaviorNode? Create(string localName)
    {
        return localName switch
        {
            "anim" => new AnimateBehavior(),
            "animClr" => new AnimateColorBehavior(),
            "animEffect" => new AnimateEffectBehavior(),
            "animMotion" => new AnimateMotionBehavior(),
            "animRot" => new AnimateRotationBehavior(),
            "animScale" => new AnimateScaleBehavior(),
            "cmd" => new CommandBehavior(),
            "set" => new SetBehavior(),
            _ => null,
        };
    }

    /// <summary>Reads what a behavior has besides its common time node.</summary>
    /// <param name="behavior">The behavior.</param>
    /// <param name="element">Its element.</param>
    /// <param name="common">The <c>p:cBhvr</c>.</param>
    /// <param name="context">The read.</param>
    public static void Read(BehaviorNode behavior, XElement element, XElement common, TimingReadContext context)
    {
        ReadCommon(behavior, common, context);
        switch (behavior)
        {
            case AnimateBehavior animate:
                ReadAnimate(animate, element, context);
                break;
            case AnimateColorBehavior color:
                ReadColor(color, element, context);
                break;
            case AnimateEffectBehavior effect:
                ReadEffect(effect, element, context);
                break;
            case AnimateMotionBehavior motion:
                ReadMotion(motion, element, context);
                break;
            case AnimateRotationBehavior rotation:
                rotation.By = context.Angle(element, "by");
                rotation.From = context.Angle(element, "from");
                rotation.To = context.Angle(element, "to");
                break;
            case AnimateScaleBehavior scale:
                scale.ZoomContents = context.Boolean(element, "zoomContents");
                scale.By = ReadScale(element, "by", context);
                scale.From = ReadScale(element, "from", context);
                scale.To = ReadScale(element, "to", context);
                break;
            case CommandBehavior command:
                if (context.Token(element, "type") is { } kind)
                {
                    command.SetKindFromToken(kind);
                }

                command.Command = TimingReadContext.Text(element, "cmd");
                break;
            case SetBehavior set:
                set.ToValue = ReadVariant(element.Element(TimingXml.P + "to"), context);
                break;
            default:
                break;
        }
    }

    private static void ReadCommon(BehaviorNode behavior, XElement common, TimingReadContext context)
    {
        if (context.Token(common, "additive") is { } additive)
        {
            behavior.SetAdditiveFromToken(additive);
        }

        if (context.Token(common, "accumulate") is { } accumulate)
        {
            behavior.SetAccumulateFromToken(accumulate);
        }

        if (context.Token(common, "xfrmType") is { } transform)
        {
            behavior.SetTransformTypeFromToken(transform);
        }

        if (context.Token(common, "override") is { } override_)
        {
            behavior.SetOverrideFromToken(override_);
        }

        behavior.From = TimingReadContext.Text(common, "from");
        behavior.To = TimingReadContext.Text(common, "to");
        behavior.By = TimingReadContext.Text(common, "by");
        behavior.RuntimeContext = TimingReadContext.Text(common, "rctx");
        behavior.Target = TargetReader.Read(common.Element(TimingXml.Target), context);
        foreach (XElement name in common.Element(TimingXml.AttributeNameList)?.Elements(TimingXml.P + "attrName") ?? [])
        {
            TimingXml.MarkItem(name);
            behavior.AttributeNames.AddRead(name.Value);
        }
    }

    private static void ReadAnimate(AnimateBehavior behavior, XElement element, TimingReadContext context)
    {
        behavior.ByValue = TimingReadContext.Text(element, "by");
        behavior.FromValue = TimingReadContext.Text(element, "from");
        behavior.ToValue = TimingReadContext.Text(element, "to");
        if (context.Token(element, "calcmode") is { } mode)
        {
            behavior.SetCalcModeFromToken(mode);
        }

        if (context.Token(element, "valueType") is { } type)
        {
            behavior.SetValueTypeFromToken(type);
        }

        int last = 0;
        foreach (XElement keyframe in element.Element(TimingXml.KeyframeList)?.Elements(TimingXml.P + "tav") ?? [])
        {
            // A keyframe that breaks the order of the times (FR-ANI-063) stays in the element.
            KeyTime time = context.Key(keyframe, "tm") ?? KeyTime.Indefinite;
            if (time.Fraction is { } fraction)
            {
                if (fraction.Units < last)
                {
                    context.Invalid(keyframe, "tm");
                    continue;
                }

                last = fraction.Units;
            }

            TimingXml.MarkItem(keyframe);
            behavior.Keyframes.Add(new AnimationKeyframe(time, ReadVariant(keyframe.Element(TimingXml.P + "val"), context), TimingReadContext.Text(keyframe, "fmla")));
        }
    }

    private static void ReadColor(AnimateColorBehavior behavior, XElement element, TimingReadContext context)
    {
        if (context.Token(element, "clrSpc") is { } space)
        {
            behavior.SetColorSpaceFromToken(space);
        }

        if (context.Token(element, "dir") is { } direction)
        {
            behavior.SetDirectionFromToken(direction);
        }

        behavior.FromColor = ReadColorOf(element.Element(TimingXml.P + "from"), context);
        behavior.ToColor = ReadColorOf(element.Element(TimingXml.P + "to"), context);
        if (element.Element(TimingXml.P + "by")?.Elements().FirstOrDefault() is not { } by)
        {
            return;
        }

        if (by.Name == TimingXml.P + "rgb" && context.Percentage(by, "r") is { } red && context.Percentage(by, "g") is { } green && context.Percentage(by, "b") is { } blue)
        {
            behavior.ByOffset = new RgbOffset(red, green, blue);
        }
        else if (by.Name == TimingXml.P + "hsl" && context.Angle(by, "h") is { } hue && context.Percentage(by, "s") is { } saturation && context.Percentage(by, "l") is { } luminance)
        {
            behavior.ByOffset = new HslOffset(hue, saturation, luminance);
        }
    }

    private static void ReadEffect(AnimateEffectBehavior behavior, XElement element, TimingReadContext context)
    {
        if (context.Token(element, "transition") is { } transition)
        {
            behavior.SetTransitionFromToken(transition);
        }

        if (TimingReadContext.Text(element, "filter") is { } filter)
        {
            if (FilterSpec.TryParse(filter, out FilterSpec? spec))
            {
                behavior.Filter = spec;
            }
            else
            {
                context.Invalid(element, "filter");
            }
        }

        behavior.PropertyList = TimingReadContext.Text(element, "prLst");
        behavior.Progress = ReadVariant(element.Element(TimingXml.P + "progress"), context);
    }

    private static void ReadMotion(AnimateMotionBehavior behavior, XElement element, TimingReadContext context)
    {
        if (context.Token(element, "origin") is { } origin)
        {
            behavior.SetOriginFromToken(origin);
        }

        if (context.Token(element, "pathEditMode") is { } mode)
        {
            behavior.SetPathEditModeFromToken(mode);
        }

        if (TimingReadContext.Text(element, "path") is { } text)
        {
            if (MotionPath.TryParse(text, context.Limits.MaxPathPoints, out MotionPath? path, out _))
            {
                behavior.Path = path;
            }
            else
            {
                context.Report?.Invoke(DiagnosticDescriptors.MotionPathOrPointTypesCannot, "animMotion@path");
            }
        }

        behavior.PathRotation = context.Angle(element, "rAng");
        behavior.PointTypes = TimingReadContext.Text(element, "ptsTypes");
        behavior.ByPoint = ReadPoint("by");
        behavior.FromPoint = ReadPoint("from");
        behavior.ToPoint = ReadPoint("to");
        behavior.RotationCenter = ReadPoint("rCtr");

        SlidePoint? ReadPoint(string name)
        {
            return ReadScale(element, name, context) is { } point ? SlidePoint.FromRatios(point.X, point.Y) : null;
        }
    }

    private static ScalePoint? ReadScale(XElement element, string name, TimingReadContext context)
    {
        return element.Element(TimingXml.P + name) is { } point && context.Percentage(point, "x") is { } x && context.Percentage(point, "y") is { } y ? new ScalePoint(x, y) : null;
    }

    private static AnimVariant? ReadVariant(XElement? holder, TimingReadContext context)
    {
        if (holder?.Elements().FirstOrDefault() is not { } value || value.Name.Namespace != TimingXml.P)
        {
            return null;
        }

        return value.Name.LocalName switch
        {
            "boolVal" => context.Boolean(value, "val") is { } flag ? new BoolVariant(flag) : null,
            "intVal" => context.Integer(value, "val") is { } number ? new IntVariant(number) : null,
            "fltVal" => context.Single(value, "val") is { } number ? new FloatVariant(number) : null,
            "strVal" => TimingReadContext.Text(value, "val") is { } text ? new StringVariant(text) : null,
            "clrVal" => ReadColorOf(value, context) is { } color ? new ColorVariant(color) : null,
            _ => null,
        };
    }

    private static ColorSpec? ReadColorOf(XElement? holder, TimingReadContext context)
    {
        if (holder?.Elements().FirstOrDefault() is not { } element)
        {
            return null;
        }

        if (element.Annotation<TimingValue>()?.Value is ColorSpec known)
        {
            return known;
        }

        if (context.ReadColor?.Invoke(element) is not { } color)
        {
            return null;
        }

        element.AddAnnotation(new TimingValue(color));
        return color;
    }
}
