// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>Reads the nodes of the timing tree (SR-ANI-010 to SR-ANI-019, SR-ANI-110).</summary>
internal static class TimeNodeReader
{
    /// <summary>Reads a node.</summary>
    /// <param name="element">The element. The node refers to it, so it is not changed any more.</param>
    /// <param name="context">The read. The depth of the tree is within its limits.</param>
    /// <param name="deep">Whether the child nodes are read too.</param>
    /// <returns>The node, or <see langword="null"/> when the element is no time node or lacks its <c>p:cTn</c>; the list keeps such an element.</returns>
    public static TimeNode? Read(XElement element, TimingReadContext context, bool deep = true)
    {
        if (!TimingXml.IsTimeNode(element))
        {
            return null;
        }

        BehaviorNode? behavior = BehaviorReader.Create(element.Name.LocalName);
        bool isMedia = element.Name.LocalName is "audio" or "video";
        XElement? holder = behavior is not null ? element.Element(TimingXml.CommonBehavior) : isMedia ? element.Element(TimingXml.CommonMedia) : element;
        if (holder?.Element(TimingXml.CommonNode) is not { } common)
        {
            context.Report?.Invoke(DiagnosticDescriptors.TimingTreeIsNotCanonical, element.Name.LocalName);
            return null;
        }

        TimeNode node = behavior ?? element.Name.LocalName switch
        {
            "par" => new ParallelTimeNode(),
            "seq" => new SequenceTimeNode(),
            "excl" => new ExclusiveTimeNode(),
            "audio" => new MediaTimeNode(MediaNodeKind.Audio),
            _ => (TimeNode)new MediaTimeNode(MediaNodeKind.Video),
        };
        node.ReadFrom = element;
        TimingXml.MarkItem(element);
        ReadCommon(node.Timing, common, context);
        switch (node)
        {
            case BehaviorNode:
                BehaviorReader.Read(behavior!, element, holder, context);
                break;
            case SequenceTimeNode sequence:
                ReadSequence(sequence, element, context);
                break;
            case MediaTimeNode media:
                ReadMedia(media, element, holder, context);
                break;
            default:
                break;
        }

        if (deep)
        {
            if (node.IsContainer && common.Element(TimingXml.ChildList) is { } children)
            {
                ReadList(children, node.Children, context);
            }

            if (common.Element(TimingXml.SubNodeList) is { } subNodes)
            {
                ReadList(subNodes, node.SubNodes, context);
            }
        }

        return node;
    }

    private static void ReadList(XElement list, TimeNodeList nodes, TimingReadContext context)
    {
        foreach (XElement element in list.Elements())
        {
            if (Read(element, context) is { } node)
            {
                nodes.Add(node);
            }
        }
    }

    private static void ReadCommon(CommonTimeNode timing, XElement element, TimingReadContext context)
    {
        if (context.Unsigned(element, "id") is { } id)
        {
            timing.SetFileId(id);
        }

        timing.PresetId = context.Integer(element, "presetID");
        if (context.Token(element, "presetClass") is { } presetClass)
        {
            timing.SetPresetClassFromToken(presetClass);
        }

        timing.PresetSubtype = context.Integer(element, "presetSubtype");
        timing.Duration = context.Time(element, "dur");
        timing.RepeatCount = context.Repeat(element, "repeatCount");
        timing.RepeatDuration = context.Time(element, "repeatDur");
        if (context.Percentage(element, "spd") is { } speed)
        {
            if (speed.Units == 0)
            {
                context.Invalid(element, "spd");
            }
            else
            {
                timing.Speed = speed;
            }
        }

        ReadEasing(timing, element, context);
        timing.AutoReverse = context.Boolean(element, "autoRev");
        if (context.Token(element, "restart") is { } restart)
        {
            timing.SetRestartFromToken(restart);
        }

        if (context.Token(element, "fill") is { } fill)
        {
            timing.SetFillFromToken(fill);
        }

        if (context.Token(element, "syncBehavior") is { } sync)
        {
            timing.SetSyncBehaviorFromToken(sync);
        }

        timing.TimeFilter = TimingReadContext.Text(element, "tmFilter");
        timing.EventFilter = TimingReadContext.Text(element, "evtFilter");
        timing.Display = context.Boolean(element, "display");
        if (context.Token(element, "masterRel") is { } relation)
        {
            timing.SetMasterRelationFromToken(relation);
        }

        timing.BuildLevel = context.Integer(element, "bldLvl");
        timing.GroupId = context.Unsigned(element, "grpId");
        timing.IsAfterEffect = context.Boolean(element, "afterEffect");
        if (context.Token(element, "nodeType") is { } nodeType)
        {
            timing.SetNodeTypeFromToken(nodeType);
        }

        timing.IsPlaceholderNode = context.Boolean(element, "nodePh");
        if (element.Element(TimingXml.P + "stCondLst") is { } start)
        {
            ConditionReader.ReadList(start, timing.StartConditions, context);
        }

        if (element.Element(TimingXml.P + "endCondLst") is { } end)
        {
            ConditionReader.ReadList(end, timing.EndConditions, context);
        }

        timing.EndSync = element.Element(TimingXml.P + "endSync") is { } endSync ? ConditionReader.Read(endSync, context) : null;
        timing.Iterate = ConditionReader.ReadIteration(element.Element(TimingXml.P + "iterate"), context);
    }

    // The two parts of the duration may not be longer than the whole; a file where they are is scaled down (PS2017).
    private static void ReadEasing(CommonTimeNode timing, XElement element, TimingReadContext context)
    {
        Ratio? accelerate = Fraction("accel");
        Ratio? decelerate = Fraction("decel");
        long sum = (long)(accelerate?.Units ?? 0) + (decelerate?.Units ?? 0);
        if (sum > Ratio.UnitsPerWhole)
        {
            context.Report?.Invoke(DiagnosticDescriptors.AccelDecelAbove100OnRead, "cTn");
            accelerate = new Ratio((int)((long)accelerate!.Value.Units * Ratio.UnitsPerWhole / sum));
            decelerate = new Ratio((int)((long)decelerate!.Value.Units * Ratio.UnitsPerWhole / sum));
        }

        timing.Accelerate = accelerate;
        timing.Decelerate = decelerate;

        Ratio? Fraction(string name)
        {
            if (context.Percentage(element, name) is not { } value)
            {
                return null;
            }

            if (value.Units is >= 0 and <= Ratio.UnitsPerWhole)
            {
                return value;
            }

            context.Invalid(element, name);
            return null;
        }
    }

    private static void ReadSequence(SequenceTimeNode sequence, XElement element, TimingReadContext context)
    {
        sequence.Concurrent = context.Boolean(element, "concurrent");
        sequence.PreviousAction = context.Enum<PreviousAction>(element, "prevAc", TimeNodeWriter.PreviousActions);
        sequence.NextAction = context.Enum<NextAction>(element, "nextAc", TimeNodeWriter.NextActions);
        if (element.Element(TimingXml.P + "prevCondLst") is { } previous)
        {
            ConditionReader.ReadList(previous, sequence.PreviousConditions, context);
        }

        if (element.Element(TimingXml.P + "nextCondLst") is { } next)
        {
            ConditionReader.ReadList(next, sequence.NextConditions, context);
        }
    }

    private static void ReadMedia(MediaTimeNode media, XElement element, XElement common, TimingReadContext context)
    {
        if (media.Kind == MediaNodeKind.Audio)
        {
            media.IsNarration = context.Boolean(element, "isNarration");
        }
        else
        {
            media.FullScreen = context.Boolean(element, "fullScrn");
        }

        if (context.Percentage(common, "vol") is { } volume)
        {
            if (volume.Units is >= 0 and <= Ratio.UnitsPerWhole)
            {
                media.Volume = volume;
            }
            else
            {
                context.Invalid(common, "vol");
            }
        }

        media.Mute = context.Boolean(common, "mute");
        if (context.Unsigned(common, "numSld") is { } slides)
        {
            if (slides > 0)
            {
                media.NumberOfSlides = slides;
            }
            else
            {
                context.Invalid(common, "numSld");
            }
        }

        media.ShowWhenStopped = context.Boolean(common, "showWhenStopped");
        media.Target = TargetReader.Read(common.Element(TimingXml.Target), context);
    }
}
