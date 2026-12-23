// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Timing;

/// <summary>Reads the behaviors of time nodes and the targets of animations and conditions (FR-PPT-200, T22.14.01).</summary>
internal static class TimeBehaviorReaders
{
    private const double PerPercent = 1000;
    private const double PerWhole = 100_000;
    private const int ColorComponentMaximum = 255;

    private static readonly string[] s_calcModes = ["discrete", "lin", "fmla"];
    private static readonly string[] s_valueTypes = ["str", "num", "clr"];
    private static readonly string[] s_commands = ["evt", "call", "verb"];
    private static readonly string[] s_colorSpaces = ["rgb", "hsl"];
    private static readonly string[] s_directions = ["cw", "ccw"];
    private static readonly string[] s_chartElements = ["gridLegend", "series", "category", "ptInSeries", "ptInCategory"];

    /// <summary>Reads a behavior container.</summary>
    /// <param name="context">What the readers share.</param>
    /// <param name="record">The record.</param>
    /// <param name="node">The element with the time properties, which becomes a part of the behavior.</param>
    /// <returns>The element of the behavior, or <see langword="null"/> for another record.</returns>
    internal static XElement? Read(TimeRecordContext context, in RecordEntry record, XElement node)
    {
        ArgumentNullException.ThrowIfNull(context);
        var parts = new Parts(context, record);
        XElement? element = (RecordType)record.Header.Type switch
        {
            RecordType.TimeAnimateBehaviorContainer => ReadAnimate(parts),
            RecordType.TimeColorBehaviorContainer => ReadColor(parts),
            RecordType.TimeEffectBehaviorContainer => ReadEffect(parts),
            RecordType.TimeMotionBehaviorContainer => ReadMotion(parts),
            RecordType.TimeRotationBehaviorContainer => ReadRotation(parts),
            RecordType.TimeScaleBehaviorContainer => ReadScale(parts),
            RecordType.TimeSetBehaviorContainer => ReadSet(parts),
            RecordType.TimeCommandBehaviorContainer => ReadCommand(parts),
            _ => null,
        };
        element?.AddFirst(ReadCommon(parts, element, node));
        return element;
    }

    /// <summary>Gets whether a visual element is the video of a shape.</summary>
    /// <param name="reader">The reader.</param>
    /// <param name="element">The <c>ClientVisualElementContainer</c>.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsVideo(RecordReader reader, in RecordEntry element)
    {
        foreach (RecordEntry child in reader.Children(element))
        {
            if (child.Header.Type == (ushort)RecordType.VisualShapeAtom)
            {
                return TimeAtom.TryRead(reader, child, 4, out TimeAtom atom) && atom.UInt32(0) == 4;
            }
        }

        return false;
    }

    /// <summary>Reads a target. One that names a shape that the page does not have makes the tree invalid.</summary>
    /// <param name="context">What the readers share.</param>
    /// <param name="element">The <c>ClientVisualElementContainer</c>.</param>
    /// <returns>The <c>p:tgtEl</c> element, or <see langword="null"/>.</returns>
    internal static XElement? ReadTarget(TimeRecordContext context, in RecordEntry element)
    {
        foreach (RecordEntry child in context.Reader.Children(element))
        {
            if (child.Header.Type == (ushort)RecordType.VisualPageAtom)
            {
                return TimingXml.Element("tgtEl", TimingXml.Element("sldTgt"));
            }

            if (child.Header.Type == (ushort)RecordType.VisualShapeAtom && TimeAtom.TryRead(context.Reader, child, 20, out TimeAtom atom))
            {
                if (atom.UInt32(4) == 2)
                {
                    return TimingXml.Element("tgtEl", context.CreateSound(atom.UInt32(8)));
                }

                if (context.FindShape(atom.UInt32(8)) is not { } shape)
                {
                    context.Fail(child, "target without a shape");
                    return null;
                }

                return TimingXml.Element("tgtEl", TimingXml.Element("spTgt", TimingXml.Attribute("spid", shape.Id), ReadPart(atom, shape)));
            }
        }

        return null;
    }

    private static XElement? ReadPart(TimeAtom atom, Shape shape)
    {
        const uint WholeText = uint.MaxValue;
        switch (atom.UInt32(0))
        {
            case 2:
                return TimingXml.Element("txEl", ReadRange(shape, atom.Int32(12), atom.Int32(16)));
            case 5 when atom.Int32(16) >= 0 && atom.Int32(12) is > 0 and < 5:
                int number = atom.Int32(16);
                return TimingXml.Element("oleChartEl", TimingXml.Attribute("type", s_chartElements[number == 0 ? 0 : atom.Int32(12)]), TimingXml.Attribute("lvl", number == 0 ? 0 : number - 1));
            case 6:
                return TimingXml.Element("bg");
            case 8:
                return TimingXml.Element("txEl", TimingXml.Element("charRg", TimingXml.Attribute("st", WholeText), TimingXml.Attribute("end", WholeText)));
            default:
                return null;
        }
    }

    // The range counts characters with one for the end of each paragraph. A range of whole paragraphs is one of paragraphs, as in the conversion of PowerPoint.
    private static XElement ReadRange(Shape shape, int start, int end)
    {
        int position = 0;
        int? first = null;
        IReadOnlyList<Paragraph> paragraphs = (shape as AutoShape)?.TextBody?.Paragraphs ?? [];
        for (int i = 0; i < paragraphs.Count; i++)
        {
            if (position == start)
            {
                first = i;
            }

            position += paragraphs[i].Items.Sum(static item => item is Run run ? run.Text.Length : 1);
            if (first is { } from && (end == position + 1 || (end == position && i == paragraphs.Count - 1)))
            {
                return TimingXml.Element("pRg", TimingXml.Attribute("st", from), TimingXml.Attribute("end", i));
            }

            position++;
        }

        start = Math.Max(0, start);
        return TimingXml.Element("charRg", TimingXml.Attribute("st", start), TimingXml.Attribute("end", Math.Max(start, end)));
    }

    private static XElement ReadCommon(Parts parts, XElement element, XElement node)
    {
        TimeRecordContext context = parts.Context;
        XElement common = TimingXml.Element("cBhvr");
        if (context.Find(parts.Record, RecordType.TimeBehaviorContainer) is not { } container)
        {
            context.Fail(parts.Record, "behavior without a target");
            return common;
        }

        bool hasNames = false;
        if (TimeAtom.TryRead(context.Reader, context.Find(container, RecordType.TimeBehavior), 16, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            hasNames = (flags & 4) != 0;
            if ((flags & 1) != 0)
            {
                common.SetAttributeValue("additive", atom.UInt32(4) == 1 ? "sum" : "base");
            }
        }

        if (context.Find(container, RecordType.TimePropertyList) is { } list)
        {
            ReadProperties(context.Reader, list, common, element);
        }

        common.Add(node);
        if (context.Find(container, RecordType.TimeClientVisualElement) is { } target)
        {
            common.Add(ReadTarget(context, target));
        }

        if (hasNames && context.Find(container, RecordType.TimeVariantList) is { } names)
        {
            XElement attributes = TimingXml.Element("attrNameLst");
            foreach (RecordEntry record in context.Reader.Children(names))
            {
                if (TimeVariant.Read(context.Reader, record).Text is { } name)
                {
                    attributes.Add(TimingXml.Element("attrName", name));
                }
            }

            common.Add(attributes);
        }

        return common;
    }

    // The properties by their identifier (TimePropertyID4TimeBehavior). Those of one kind of behavior are attributes of its element.
    private static void ReadProperties(RecordReader reader, in RecordEntry list, XElement common, XElement element)
    {
        string kind = element.Name.LocalName;
        float? centerX = null;
        float? centerY = null;
        foreach (RecordEntry record in reader.Children(list))
        {
            var value = TimeVariant.Read(reader, record);
            switch (record.Header.Instance)
            {
                case 1 when kind == "animEffect":
                    element.SetAttributeValue("prLst", value.Text);
                    break;
                case 2:
                    common.SetAttributeValue("rctx", value.Text);
                    break;
                case 3 when kind == "animMotion" && value.Flag is { } isRelative:
                    element.SetAttributeValue("pathEditMode", isRelative ? "relative" : "fixed");
                    break;
                case 4 when kind == "animClr" && value.Integer is { } space:
                    element.SetAttributeValue("clrSpc", Token(s_colorSpaces, space));
                    break;
                case 5 when kind == "animClr" && value.Integer is { } direction:
                    element.SetAttributeValue("dir", Token(s_directions, direction));
                    break;
                case 6 when value.Integer == 1:
                    common.SetAttributeValue("override", "childStyle");
                    break;
                case 7 when kind == "animMotion" && value.Number is { } angle:
                    element.SetAttributeValue("rAng", TimeAtom.Scale(angle, Angle.UnitsPerDegree));
                    break;
                case 8 when kind == "animMotion":
                    centerX = value.Number;
                    break;
                case 9 when kind == "animMotion":
                    centerY = value.Number;
                    break;
                case 10 when kind == "animMotion":
                    element.SetAttributeValue("ptsTypes", value.Text);
                    break;
                default:
                    break;
            }
        }

        if (centerX is { } x && centerY is { } y)
        {
            element.Add(TimingXml.Element("rCtr", TimingXml.Attribute("x", TimeAtom.Scale(x, PerPercent)), TimingXml.Attribute("y", TimeAtom.Scale(y, PerPercent))));
        }
    }

    private static string? Token(string[] tokens, int index)
    {
        return (uint)index < (uint)tokens.Length ? tokens[index] : null;
    }

    private static XElement ReadAnimate(Parts parts)
    {
        XElement element = TimingXml.Element("anim");
        if (!parts.TryRead(RecordType.TimeAnimateBehavior, 12, out TimeAtom atom))
        {
            return element;
        }

        uint flags = atom.UInt32(4);
        bool isColor = (flags & 32) != 0 && atom.UInt32(8) == 2;
        element.SetAttributeValue("by", (flags & 1) != 0 ? parts.Text(1) : null);
        element.SetAttributeValue("from", (flags & 2) != 0 ? parts.Text(2) : null);
        element.SetAttributeValue("to", (flags & 4) != 0 ? parts.Text(3) : null);
        element.SetAttributeValue("calcmode", (flags & 8) != 0 ? Token(s_calcModes, atom.Int32(0)) : null);
        element.SetAttributeValue("valueType", (flags & 32) != 0 ? Token(s_valueTypes, atom.Int32(8)) : null);
        if ((flags & 16) != 0 && parts.Context.Find(parts.Record, RecordType.TimeAnimationValueList) is { } list)
        {
            element.Add(ReadKeyframes(parts.Context, list, isColor));
        }

        return element;
    }

    // Each entry is the atom with its time, then the value, then the formula.
    private static XElement? ReadKeyframes(TimeRecordContext context, in RecordEntry list, bool isColor)
    {
        XElement frames = TimingXml.Element("tavLst");
        XElement? frame = null;
        int count = 0;
        foreach (RecordEntry record in context.Reader.Children(list))
        {
            if (record.Header.Type == (ushort)RecordType.TimeAnimationValue)
            {
                if (++count > context.Limits.MaxKeyframes)
                {
                    context.Fail(record, "more key points than the limits allow");
                    return null;
                }

                int time = TimeAtom.TryRead(context.Reader, record, 4, out TimeAtom atom) ? atom.Int32(0) : -1;
                frame = TimingXml.Element("tav", TimingXml.Attribute("tm", time is >= 0 and <= 1000 ? (time * 100).ToString(CultureInfo.InvariantCulture) : "indefinite"));
                frames.Add(frame);
            }
            else if (record.Header.Type == (ushort)RecordType.TimeVariant && frame is not null)
            {
                var value = TimeVariant.Read(context.Reader, record);
                if (record.Header.Instance == 0 && CreateValue(context, value, isColor) is { } content)
                {
                    frame.Add(TimingXml.Element("val", content));
                }
                else if (record.Header.Instance == 1 && value.Text is { Length: > 0 } formula)
                {
                    if (formula.Length > context.Limits.MaxFormulaLength)
                    {
                        context.Fail(record, "a longer formula than the limits allow");
                        return null;
                    }

                    frame.SetAttributeValue("fmla", formula);
                }
            }
        }

        return frames;
    }

    private static XElement? CreateValue(TimeRecordContext context, TimeVariant value, bool isColor)
    {
        return value.Value switch
        {
            bool flag => TimingXml.Element("boolVal", TimingXml.Attribute("val", flag)),
            int number => TimingXml.Element("intVal", TimingXml.Attribute("val", number)),
            float number when float.IsFinite(number) => TimingXml.Element("fltVal", TimingXml.Attribute("val", number)),
            string text when isColor && ParseColor(text) is { } color => TimingXml.Element("clrVal", context.CreateColor(color)),
            string text => TimingXml.Element("strVal", TimingXml.Attribute("val", text)),
            _ => null,
        };
    }

    // "#ed7d31 [5]" is the color of a slot of the scheme with the value that it had; "#ed7d31" is a color of its own.
    internal static ColorSpec? ParseColor(string text)
    {
        const int RgbLength = 7;
        if (text.Length < RgbLength || text[0] != '#' || !uint.TryParse(text.AsSpan(1, RgbLength - 1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint rgb))
        {
            return null;
        }

        ReadOnlySpan<char> slot = text.AsSpan(RgbLength).Trim();
        return slot is ['[', .. var digits, ']'] && int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && ColorSchemeMap.TryGetSchemeColor(index, out SchemeColor scheme)
            ? ColorSpec.FromScheme(scheme)
            : ColorSpec.FromSrgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    }

    private static XElement ReadColor(Parts parts)
    {
        XElement element = TimingXml.Element("animClr");
        if (!parts.TryRead(RecordType.TimeColorBehavior, 52, out TimeAtom atom))
        {
            return element;
        }

        uint flags = atom.UInt32(0);
        element.Add(
            (flags & 1) != 0 ? ReadOffset(atom, 4) : null,
            (flags & 2) != 0 && ReadColor(parts.Context, atom, 20) is { } from ? TimingXml.Element("from", from) : null,
            (flags & 4) != 0 && ReadColor(parts.Context, atom, 36) is { } to ? TimingXml.Element("to", to) : null);
        return element;
    }

    // The components are fractions of 255, also the angle of the hue.
    private static XElement? ReadOffset(TimeAtom atom, int offset)
    {
        const int Circle = 360 * Angle.UnitsPerDegree;
        return atom.UInt32(offset) switch
        {
            0 => TimingXml.Element("by", TimingXml.Element("rgb", Component("r", 4, 100_000), Component("g", 8, 100_000), Component("b", 12, 100_000))),
            1 => TimingXml.Element("by", TimingXml.Element("hsl", Component("h", 4, Circle), Component("s", 8, 100_000), Component("l", 12, 100_000))),
            _ => null,
        };

        XAttribute? Component(string name, int place, int whole)
        {
            int value = Math.Clamp(atom.Int32(offset + place), -ColorComponentMaximum, ColorComponentMaximum);
            return TimingXml.Attribute(name, (int)Math.Round((double)value * whole / ColorComponentMaximum, MidpointRounding.AwayFromZero));
        }
    }

    private static XElement? ReadColor(TimeRecordContext context, TimeAtom atom, int offset)
    {
        return atom.UInt32(offset) switch
        {
            0 => context.CreateColor(ColorSpec.FromSrgb(Component(4), Component(8), Component(12))),
            2 when ColorSchemeMap.TryGetSchemeColor((int)Math.Min(atom.UInt32(offset + 4), int.MaxValue), out SchemeColor scheme) => context.CreateColor(ColorSpec.FromScheme(scheme)),
            _ => null,
        };

        byte Component(int place)
        {
            return (byte)Math.Min(atom.UInt32(offset + place), ColorComponentMaximum);
        }
    }

    private static XElement ReadEffect(Parts parts)
    {
        XElement element = TimingXml.Element("animEffect");
        if (parts.TryRead(RecordType.TimeEffectBehavior, 8, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            element.SetAttributeValue("transition", (flags & 1) == 0 ? null : atom.UInt32(4) == 1 ? "out" : "in");
            element.SetAttributeValue("filter", (flags & 2) != 0 ? parts.Text(1) : null);
            if ((flags & 4) != 0 && parts.Value(2).Number is { } progress)
            {
                element.Add(TimingXml.Element("progress", TimingXml.Element("fltVal", TimingXml.Attribute("val", progress))));
            }
        }

        return element;
    }

    private static XElement ReadMotion(Parts parts)
    {
        XElement element = TimingXml.Element("animMotion");
        if (parts.TryRead(RecordType.TimeMotionBehavior, 32, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            element.SetAttributeValue("origin", (flags & 8) == 0 ? null : atom.UInt32(28) == 2 ? "layout" : "parent");
            element.SetAttributeValue("path", (flags & 16) != 0 ? parts.Text(1) : null);
            AddPoints(element, atom, flags);
        }

        return element;
    }

    private static XElement ReadScale(Parts parts)
    {
        XElement element = TimingXml.Element("animScale");
        if (parts.TryRead(RecordType.TimeScaleBehavior, 32, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            element.SetAttributeValue("zoomContents", (flags & 8) == 0 ? null : atom.Byte(28) != 0 ? "1" : "0");
            AddPoints(element, atom, flags);
        }

        return element;
    }

    // The points of motions and scales are pairs of percentages.
    private static void AddPoints(XElement element, TimeAtom atom, uint flags)
    {
        element.Add(
            (flags & 1) != 0 ? Point("by", 4) : null,
            (flags & 2) != 0 ? Point("from", 12) : null,
            (flags & 4) != 0 ? Point("to", 20) : null);

        XElement Point(string name, int offset)
        {
            return TimingXml.Element(name, TimingXml.Attribute("x", atom.Scaled(offset, PerPercent)), TimingXml.Attribute("y", atom.Scaled(offset + 4, PerPercent)));
        }
    }

    private static XElement ReadRotation(Parts parts)
    {
        XElement element = TimingXml.Element("animRot");
        if (parts.TryRead(RecordType.TimeRotationBehavior, 20, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            element.Add(
                (flags & 1) != 0 ? TimingXml.Attribute("by", atom.Scaled(4, Angle.UnitsPerDegree)) : null,
                (flags & 2) != 0 ? TimingXml.Attribute("from", atom.Scaled(8, Angle.UnitsPerDegree)) : null,
                (flags & 4) != 0 ? TimingXml.Attribute("to", atom.Scaled(12, Angle.UnitsPerDegree)) : null);
        }

        return element;
    }

    private static XElement ReadSet(Parts parts)
    {
        XElement element = TimingXml.Element("set");
        if (parts.TryRead(RecordType.TimeSetBehavior, 8, out TimeAtom atom) && (atom.UInt32(0) & 1) != 0
            && CreateValue(parts.Context, parts.Value(1), isColor: true) is { } value)
        {
            element.Add(TimingXml.Element("to", value));
        }

        return element;
    }

    private static XElement ReadCommand(Parts parts)
    {
        XElement element = TimingXml.Element("cmd");
        if (parts.TryRead(RecordType.TimeCommandBehavior, 8, out TimeAtom atom))
        {
            uint flags = atom.UInt32(0);
            element.SetAttributeValue("type", (flags & 1) != 0 ? Token(s_commands, atom.Int32(4)) : null);
            element.SetAttributeValue("cmd", (flags & 2) != 0 ? parts.Text(1) : null);
        }

        return element;
    }

    // The records of one behavior.
    private readonly record struct Parts(TimeRecordContext Context, RecordEntry Record)
    {
        internal bool TryRead(RecordType type, int length, out TimeAtom atom)
        {
            return TimeAtom.TryRead(Context.Reader, Context.Find(Record, type), length, out atom);
        }

        internal string? Text(int instance)
        {
            return Value(instance).Text;
        }

        internal TimeVariant Value(int instance)
        {
            foreach (RecordEntry child in Context.Reader.Children(Record))
            {
                if (child.Header.Type == (ushort)RecordType.TimeVariant && child.Header.Instance == instance)
                {
                    return TimeVariant.Read(Context.Reader, child);
                }
            }

            return default;
        }
    }
}
