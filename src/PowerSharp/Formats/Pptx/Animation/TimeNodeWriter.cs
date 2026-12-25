// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Makes the elements of the time nodes from their values, in the order of the schema (SR-ANI-010 to SR-ANI-019, SR-ANI-060 to SR-ANI-070, SR-ANI-110). Lists of nodes are the matter of <see cref="TimingWriter"/>.</summary>
internal static class TimeNodeWriter
{
    public static readonly string[] PreviousActions = ["none", "skipTimed"];
    public static readonly string[] NextActions = ["none", "seek"];

    /// <summary>Makes the element of a node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="hasId">Whether its ID is written.</param>
    /// <param name="lists">The lists of its child nodes and sub nodes, which come last in its <c>p:cTn</c>.</param>
    /// <param name="numberOf">Gives equal colors the same number.</param>
    /// <returns>The element.</returns>
    public static XElement Write(TimeNode node, bool hasId, IReadOnlyList<XElement?> lists, Func<ColorSpec, int> numberOf)
    {
        XElement common = WriteCommon(node.Timing, hasId, lists);
        return node switch
        {
            ParallelTimeNode => TimingXml.Element("par", common),
            ExclusiveTimeNode => TimingXml.Element("excl", common),
            SequenceTimeNode sequence => TimingXml.Element(
                "seq",
                TimingXml.Attribute("concurrent", sequence.Concurrent),
                TimingXml.Attribute("prevAc", sequence.PreviousAction is { } previous ? PreviousActions[(int)previous] : null),
                TimingXml.Attribute("nextAc", sequence.NextAction is { } next ? NextActions[(int)next] : null),
                common,
                TargetWriter.WriteConditions("prevCondLst", sequence.PreviousConditionsOrNull),
                TargetWriter.WriteConditions("nextCondLst", sequence.NextConditionsOrNull)),
            MediaTimeNode media => WriteMedia(media, common),
            BehaviorNode behavior => WriteBehavior(behavior, common, numberOf),
            _ => throw new ArgumentException("There is no markup for a node of the type " + node.GetType().Name + ".", nameof(node)),
        };
    }

    private static XElement WriteCommon(CommonTimeNode timing, bool hasId, IReadOnlyList<XElement?> lists)
    {
        return TimingXml.Element(
            "cTn",
            TimingXml.Attribute("id", hasId ? timing.Id : null),
            TimingXml.Attribute("presetID", timing.PresetId),
            TimingXml.Attribute("presetClass", timing.PresetClassToken),
            TimingXml.Attribute("presetSubtype", timing.PresetSubtype),
            TimingXml.Attribute("dur", timing.Duration),
            TimingXml.Attribute("repeatCount", timing.RepeatCount),
            TimingXml.Attribute("repeatDur", timing.RepeatDuration),
            TimingXml.Attribute("spd", timing.Speed),
            TimingXml.Attribute("accel", timing.Accelerate),
            TimingXml.Attribute("decel", timing.Decelerate),
            TimingXml.Attribute("autoRev", timing.AutoReverse),
            TimingXml.Attribute("restart", timing.RestartToken),
            TimingXml.Attribute("fill", timing.FillToken),
            TimingXml.Attribute("syncBehavior", timing.SyncBehaviorToken),
            TimingXml.Attribute("tmFilter", timing.TimeFilter),
            TimingXml.Attribute("evtFilter", timing.EventFilter),
            TimingXml.Attribute("display", timing.Display),
            TimingXml.Attribute("masterRel", timing.MasterRelationToken),
            TimingXml.Attribute("bldLvl", timing.BuildLevel),
            TimingXml.Attribute("grpId", timing.GroupId),
            TimingXml.Attribute("afterEffect", timing.IsAfterEffect),
            TimingXml.Attribute("nodeType", timing.NodeTypeToken),
            TimingXml.Attribute("nodePh", timing.IsPlaceholderNode),
            TargetWriter.WriteConditions("stCondLst", timing.StartConditionsOrNull),
            TargetWriter.WriteConditions("endCondLst", timing.EndConditionsOrNull),
            TargetWriter.WriteCondition("endSync", timing.EndSync),
            TargetWriter.WriteIteration(timing.Iterate),
            lists);
    }

    private static XElement WriteMedia(MediaTimeNode media, XElement common)
    {
        XElement data = TimingXml.Element(
            "cMediaNode",
            TimingXml.Attribute("vol", media.Volume),
            TimingXml.Attribute("mute", media.Mute),
            TimingXml.Attribute("numSld", media.NumberOfSlides),
            TimingXml.Attribute("showWhenStopped", media.ShowWhenStopped),
            common,
            TargetWriter.Write(media.Target));
        return media.Kind == MediaNodeKind.Audio
            ? TimingXml.Element("audio", TimingXml.Attribute("isNarration", media.IsNarration), data)
            : TimingXml.Element("video", TimingXml.Attribute("fullScrn", media.FullScreen), data);
    }

    private static XElement WriteBehavior(BehaviorNode node, XElement common, Func<ColorSpec, int> numberOf)
    {
        XElement? names = null;
        if (node.AttributeNames.Count > 0)
        {
            names = TimingXml.Element("attrNameLst");
            foreach (AnimatedAttribute name in node.AttributeNames)
            {
                names.Add(TimingXml.Element("attrName", name.Name));
            }
        }

        XElement behavior = TimingXml.Element(
            "cBhvr",
            TimingXml.Attribute("additive", node.AdditiveToken),
            TimingXml.Attribute("accumulate", node.AccumulateToken),
            TimingXml.Attribute("xfrmType", node.TransformTypeToken),
            TimingXml.Attribute("from", node.From),
            TimingXml.Attribute("to", node.To),
            TimingXml.Attribute("by", node.By),
            TimingXml.Attribute("rctx", node.RuntimeContext),
            TimingXml.Attribute("override", node.OverrideToken),
            common,
            TargetWriter.Write(node.Target),
            names);
        return node switch
        {
            AnimateBehavior animate => TimingXml.Element(
                "anim",
                TimingXml.Attribute("by", animate.ByValue),
                TimingXml.Attribute("from", animate.FromValue),
                TimingXml.Attribute("to", animate.ToValue),
                TimingXml.Attribute("calcmode", animate.CalcModeToken),
                TimingXml.Attribute("valueType", animate.ValueTypeToken),
                behavior,
                WriteKeyframes(animate.Keyframes, numberOf)),
            AnimateColorBehavior color => TimingXml.Element(
                "animClr",
                TimingXml.Attribute("clrSpc", color.ColorSpaceToken),
                TimingXml.Attribute("dir", color.DirectionToken),
                behavior,
                WriteOffset(color.ByOffset),
                WriteColor("from", color.FromColor, numberOf),
                WriteColor("to", color.ToColor, numberOf)),
            AnimateEffectBehavior effect => TimingXml.Element(
                "animEffect",
                TimingXml.Attribute("transition", effect.TransitionToken),
                TimingXml.Attribute("filter", effect.Filter?.ToString()),
                TimingXml.Attribute("prLst", effect.PropertyList),
                behavior,
                WriteVariant("progress", effect.Progress, numberOf)),
            AnimateMotionBehavior motion => TimingXml.Element(
                "animMotion",
                TimingXml.Attribute("origin", motion.OriginToken),
                TimingXml.Attribute("path", motion.Path?.ToString()),
                TimingXml.Attribute("pathEditMode", motion.PathEditModeToken),
                TimingXml.Attribute("rAng", motion.PathRotation),
                TimingXml.Attribute("ptsTypes", motion.PointTypes),
                behavior,
                WritePoint("by", motion.ByPoint),
                WritePoint("from", motion.FromPoint),
                WritePoint("to", motion.ToPoint),
                WritePoint("rCtr", motion.RotationCenter)),
            AnimateRotationBehavior rotation => TimingXml.Element(
                "animRot",
                TimingXml.Attribute("by", rotation.By),
                TimingXml.Attribute("from", rotation.From),
                TimingXml.Attribute("to", rotation.To),
                behavior),
            AnimateScaleBehavior scale => TimingXml.Element(
                "animScale",
                TimingXml.Attribute("zoomContents", scale.ZoomContents),
                behavior,
                WriteScale("by", scale.By),
                WriteScale("from", scale.From),
                WriteScale("to", scale.To)),
            CommandBehavior command => TimingXml.Element("cmd", TimingXml.Attribute("type", command.KindToken), TimingXml.Attribute("cmd", command.Command), behavior),
            SetBehavior set => TimingXml.Element("set", behavior, WriteVariant("to", set.ToValue, numberOf)),
            _ => throw new ArgumentException("There is no markup for a behavior of the type " + node.GetType().Name + ".", nameof(node)),
        };
    }

    private static XElement? WriteKeyframes(KeyframeList keyframes, Func<ColorSpec, int> numberOf)
    {
        if (keyframes.Count == 0)
        {
            return null;
        }

        XElement list = TimingXml.Element("tavLst");
        foreach (AnimationKeyframe keyframe in keyframes)
        {
            list.Add(TimingXml.Element("tav", TimingXml.Attribute("tm", keyframe.Time), TimingXml.Attribute("fmla", keyframe.Formula), WriteVariant("val", keyframe.Value, numberOf)));
        }

        return list;
    }

    private static XElement? WriteVariant(string name, AnimVariant? variant, Func<ColorSpec, int> numberOf)
    {
        XElement? value = variant switch
        {
            null => null,
            BoolVariant flag => TimingXml.Element("boolVal", TimingXml.Attribute("val", flag.Value)),
            IntVariant number => TimingXml.Element("intVal", TimingXml.Attribute("val", number.Value)),
            FloatVariant number => TimingXml.Element("fltVal", TimingXml.Attribute("val", number.Value)),
            StringVariant text => TimingXml.Element("strVal", TimingXml.Attribute("val", text.Value)),
            ColorVariant color => WriteColor("clrVal", color.Value, numberOf),
            _ => throw new ArgumentException("There is no markup for a value of the type " + variant.GetType().Name + ".", nameof(variant)),
        };
        return value is null ? null : TimingXml.Element(name, value);
    }

    private static XElement? WriteColor(string name, ColorSpec? color, Func<ColorSpec, int> numberOf)
    {
        return color is { } value ? TimingXml.Element(name, TimingXml.ColorPlaceholder(value, numberOf(value))) : null;
    }

    private static XElement? WriteOffset(ColorOffset? offset)
    {
        return offset switch
        {
            RgbOffset rgb => TimingXml.Element("by", TimingXml.Element("rgb", TimingXml.Attribute("r", rgb.Red), TimingXml.Attribute("g", rgb.Green), TimingXml.Attribute("b", rgb.Blue))),
            HslOffset hsl => TimingXml.Element("by", TimingXml.Element("hsl", TimingXml.Attribute("h", hsl.Hue), TimingXml.Attribute("s", hsl.Saturation), TimingXml.Attribute("l", hsl.Luminance))),
            _ => null,
        };
    }

    private static XElement? WritePoint(string name, SlidePoint? point)
    {
        if (point is not { } value)
        {
            return null;
        }

        (Ratio x, Ratio y) = value.ToRatios();
        return WriteScale(name, new ScalePoint(x, y));
    }

    private static XElement? WriteScale(string name, ScalePoint? point)
    {
        return point is { } value ? TimingXml.Element(name, TimingXml.Attribute("x", value.X), TimingXml.Attribute("y", value.Y)) : null;
    }
}
