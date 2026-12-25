// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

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
    public static void Read(BehaviorNode behavior, TimingElement element, TimingElement common, TimingReadContext context)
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
                rotation.By = context.Angle(element, TimingAttributes.By);
                rotation.From = context.Angle(element, TimingAttributes.From);
                rotation.To = context.Angle(element, TimingAttributes.To);
                break;
            case AnimateScaleBehavior scale:
                scale.ZoomContents = context.Boolean(element, TimingAttributes.ZoomContents);
                scale.By = ReadScale(element, TimingNames.By, context);
                scale.From = ReadScale(element, TimingNames.From, context);
                scale.To = ReadScale(element, TimingNames.To, context);
                break;
            case CommandBehavior command:
                if (context.Token(element, TimingAttributes.Type) is { } kind)
                {
                    command.SetKindFromToken(kind);
                }

                command.Command = TimingReadContext.Text(element, TimingAttributes.Cmd);
                break;
            case SetBehavior set:
                set.ToValue = ReadVariant(element.Element(TimingNames.To), context);
                break;
            default:
                break;
        }
    }

    private static void ReadCommon(BehaviorNode behavior, TimingElement common, TimingReadContext context)
    {
        if (context.Token(common, TimingAttributes.Additive) is { } additive)
        {
            behavior.SetAdditiveFromToken(additive);
        }

        if (context.Token(common, TimingAttributes.Accumulate) is { } accumulate)
        {
            behavior.SetAccumulateFromToken(accumulate);
        }

        if (context.Token(common, TimingAttributes.XfrmType) is { } transform)
        {
            behavior.SetTransformTypeFromToken(transform);
        }

        if (context.Token(common, TimingAttributes.Override) is { } override_)
        {
            behavior.SetOverrideFromToken(override_);
        }

        behavior.From = TimingReadContext.Text(common, TimingAttributes.From);
        behavior.To = TimingReadContext.Text(common, TimingAttributes.To);
        behavior.By = TimingReadContext.Text(common, TimingAttributes.By);
        behavior.RuntimeContext = TimingReadContext.Text(common, TimingAttributes.Rctx);
        behavior.Target = TargetReader.Read(common.Element(TimingXml.Target), context);
        if (common.Element(TimingXml.AttributeNameList)?.FirstChild is { } only && only.Name == TimingNames.AttrName && only.Next is null)
        {
            only.MarkItem();
            behavior.SetReadAttributeName(only.Value);
            return;
        }

        foreach (TimingElement name in common.Element(TimingXml.AttributeNameList)?.Elements(TimingNames.AttrName) ?? default)
        {
            name.MarkItem();
            behavior.AttributeNames.AddRead(name.Value);
        }
    }

    private static void ReadAnimate(AnimateBehavior behavior, TimingElement element, TimingReadContext context)
    {
        behavior.ByValue = TimingReadContext.Text(element, TimingAttributes.By);
        behavior.FromValue = TimingReadContext.Text(element, TimingAttributes.From);
        behavior.ToValue = TimingReadContext.Text(element, TimingAttributes.To);
        if (context.Token(element, TimingAttributes.Calcmode) is { } mode)
        {
            behavior.SetCalcModeFromToken(mode);
        }

        if (context.Token(element, TimingAttributes.ValueType) is { } type)
        {
            behavior.SetValueTypeFromToken(type);
        }

        int last = 0;
        List<AnimationKeyframe> items = element.Document?.Values.Keyframes ?? [];
        items.Clear();
        foreach (TimingElement keyframe in element.Element(TimingXml.KeyframeList)?.Elements(TimingNames.Tav) ?? default)
        {
            // A keyframe that breaks the order of the times (FR-ANI-063) stays in the element.
            KeyTime time = context.Key(keyframe, TimingAttributes.Tm) ?? KeyTime.Indefinite;
            if (time.Fraction is { } fraction)
            {
                if (fraction.Units < last)
                {
                    context.Invalid(keyframe, TimingAttributes.Tm);
                    continue;
                }

                last = fraction.Units;
            }

            keyframe.MarkItem();
            var item = new AnimationKeyframe(time, ReadVariant(keyframe.Element(TimingNames.Val), context), TimingReadContext.Text(keyframe, TimingAttributes.Fmla));
            items.Add(keyframe.Document?.Values.Share(item) ?? item);
        }

        if (items.Count > 0)
        {
            behavior.SetReadKeyframes([.. items]);
        }
    }

    private static void ReadColor(AnimateColorBehavior behavior, TimingElement element, TimingReadContext context)
    {
        if (context.Token(element, TimingAttributes.ClrSpc) is { } space)
        {
            behavior.SetColorSpaceFromToken(space);
        }

        if (context.Token(element, TimingAttributes.Dir) is { } direction)
        {
            behavior.SetDirectionFromToken(direction);
        }

        behavior.FromColor = ReadColorOf(element.Element(TimingNames.From), context);
        behavior.ToColor = ReadColorOf(element.Element(TimingNames.To), context);
        if (element.Element(TimingNames.By)?.FirstChild is not { } by)
        {
            return;
        }

        if (by.Name == TimingNames.Rgb && context.Percentage(by, TimingAttributes.R) is { } red && context.Percentage(by, TimingAttributes.G) is { } green && context.Percentage(by, TimingAttributes.B) is { } blue)
        {
            behavior.ByOffset = new RgbOffset(red, green, blue);
        }
        else if (by.Name == TimingNames.Hsl && context.Angle(by, TimingAttributes.H) is { } hue && context.Percentage(by, TimingAttributes.S) is { } saturation && context.Percentage(by, TimingAttributes.L) is { } luminance)
        {
            behavior.ByOffset = new HslOffset(hue, saturation, luminance);
        }
    }

    private static void ReadEffect(AnimateEffectBehavior behavior, TimingElement element, TimingReadContext context)
    {
        if (context.Token(element, TimingAttributes.Transition) is { } transition)
        {
            behavior.SetTransitionFromToken(transition);
        }

        if (TimingReadContext.Text(element, TimingAttributes.Filter) is { } filter)
        {
            TimingValueCache? values = element.Document?.Values;
            if (values?.FindFilter(filter) is { } known)
            {
                behavior.Filter = known;
            }
            else if (FilterSpec.TryParse(filter, out FilterSpec? spec))
            {
                behavior.Filter = spec;
                values?.AddFilter(filter, spec);
            }
            else
            {
                context.Invalid(element, TimingAttributes.Filter);
            }
        }

        behavior.PropertyList = TimingReadContext.Text(element, TimingAttributes.PrLst);
        behavior.Progress = ReadVariant(element.Element(TimingNames.Progress), context);
    }

    private static void ReadMotion(AnimateMotionBehavior behavior, TimingElement element, TimingReadContext context)
    {
        if (context.Token(element, TimingAttributes.Origin) is { } origin)
        {
            behavior.SetOriginFromToken(origin);
        }

        if (context.Token(element, TimingAttributes.PathEditMode) is { } mode)
        {
            behavior.SetPathEditModeFromToken(mode);
        }

        if (TimingReadContext.Text(element, TimingAttributes.Path) is { } text)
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

        behavior.PathRotation = context.Angle(element, TimingAttributes.RAng);
        behavior.PointTypes = TimingReadContext.Text(element, TimingAttributes.PtsTypes);
        behavior.ByPoint = ReadPoint(TimingNames.By);
        behavior.FromPoint = ReadPoint(TimingNames.From);
        behavior.ToPoint = ReadPoint(TimingNames.To);
        behavior.RotationCenter = ReadPoint(TimingNames.RCtr);

        SlidePoint? ReadPoint(XName name)
        {
            return ReadScale(element, name, context) is { } point ? SlidePoint.FromRatios(point.X, point.Y) : null;
        }
    }

    private static ScalePoint? ReadScale(TimingElement element, XName name, TimingReadContext context)
    {
        return element.Element(name) is { } point && context.Percentage(point, TimingAttributes.X) is { } x && context.Percentage(point, TimingAttributes.Y) is { } y ? new ScalePoint(x, y) : null;
    }

    private static AnimVariant? ReadVariant(TimingElement? holder, TimingReadContext context)
    {
        if (holder?.FirstChild is not { } value || value.Name.Namespace != TimingXml.P)
        {
            return null;
        }

        TimingValueCache? values = value.Document?.Values;
        string? shared = values is null || value.Name == TimingNames.ClrVal ? null : TimingReadContext.Text(value, TimingAttributes.Val);
        if (shared is not null && values!.FindVariant(value.Name, shared) is { } same)
        {
            return same;
        }

        AnimVariant? variant = value.Name.LocalName switch
        {
            "boolVal" => context.Boolean(value, TimingAttributes.Val) is { } flag ? new BoolVariant(flag) : null,
            "intVal" => context.Integer(value, TimingAttributes.Val) is { } number ? new IntVariant(number) : null,
            "fltVal" => context.Single(value, TimingAttributes.Val) is { } number ? new FloatVariant(number) : null,
            "strVal" => TimingReadContext.Text(value, TimingAttributes.Val) is { } text ? new StringVariant(text) : null,
            "clrVal" => ReadColorOf(value, context) is { } color ? new ColorVariant(color) : null,
            _ => null,
        };
        if (shared is not null && variant is not null)
        {
            values!.AddVariant(value.Name, shared, variant);
        }

        return variant;
    }

    private static ColorSpec? ReadColorOf(TimingElement? holder, TimingReadContext context)
    {
        if (holder?.FirstChild is not { } element)
        {
            return null;
        }

        if (element.GetNote() is ColorSpec known)
        {
            return known;
        }

        if (context.ReadColor?.Invoke(element.ToTree()) is not { } color)
        {
            return null;
        }

        element.SetNote(color);
        return color;
    }
}
