// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Ppt.Timing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Puts timings on slides and describes them, so that the timing before a save compares with the one after it.</summary>
internal static class TimingRoundTrip
{
    /// <summary>Makes a slide with one shape of three paragraphs and gives it a timing. In the markup, <c>SHAPE</c> is the shape and <c>clr</c> a color.</summary>
    internal static Presentation Create(string nodes, string? builds = null)
    {
        var presentation = Presentation.Create();
        AddSlide(presentation, nodes, builds);
        return presentation;
    }

    internal static void AddSlide(Presentation presentation, string nodes, string? builds)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank));
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PowerSharp.Shapes.Geometry.PresetShape.Rectangle, PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000));
        TextBody body = shape.EnsureTextBody();
        _ = body.Paragraphs[0].AppendRun("One");
        _ = body.AddParagraph("Two");
        _ = body.AddParagraph("Three");
        string id = shape.Id.ToString(CultureInfo.InvariantCulture);
        string text = "<p:timing xmlns:p='" + TimingXml.P.NamespaceName + "' xmlns:a='" + TimingXml.A.NamespaceName + "'><p:tnLst><p:par><p:cTn id='1' dur='indefinite' restart='never' nodeType='tmRoot'>"
            + "<p:childTnLst>" + nodes + "</p:childTnLst></p:cTn></p:par></p:tnLst>" + (builds is null ? string.Empty : "<p:bldLst>" + builds + "</p:bldLst>") + "</p:timing>";
        var element = XElement.Parse(text.Replace("SHAPE", id, StringComparison.Ordinal));
        int colors = 0;
        foreach (XElement color in element.Descendants(TimingXml.P + "clr").ToArray())
        {
            ColorSpec value = color.Attribute("scheme") is { } scheme ? ColorSpec.FromScheme(Enum.Parse<SchemeColor>(scheme.Value)) : ColorSpec.FromHex(color.Attribute("rgb")!.Value);
            color.ReplaceWith(TimingXml.ColorPlaceholder(value, colors++));
        }

        PageAnimationMapper.SetTiming(slide, TimingReader.ReadElement(new LoadedTiming(null, element, string.Empty), new TimingReadContext()));
        Assert.IsFalse(slide.Timing!.IsReadOnly);
    }

    /// <summary>Gives the markup of the timing of each slide. Shapes have their place on the slide, because a save gives them other numbers.</summary>
    internal static string[] Describe(Presentation presentation)
    {
        return [.. presentation.Slides.Select(Describe)];
    }

    private static string Describe(Slide slide)
    {
        if (slide.Timing is not { } timing || new TimingWriter().Write(timing) is not { } written)
        {
            return "none";
        }

        XElement element = TimingXml.Copy(written);
        Shape[] shapes = [.. slide.Shapes.Descendants()];
        foreach (XAttribute attribute in element.Descendants().Attributes(TimingXml.ShapeId))
        {
            uint id = uint.Parse(attribute.Value, CultureInfo.InvariantCulture);
            attribute.Value = "#" + Array.FindIndex(shapes, shape => shape.HasId && shape.Id == id).ToString(CultureInfo.InvariantCulture);
        }

        var numbers = new Dictionary<string, int>();
        foreach (XAttribute attribute in element.Descendants(TimingXml.CommonNode).Attributes("id"))
        {
            _ = numbers.TryAdd(attribute.Value, numbers.Count + 1);
        }

        foreach (XElement item in element.Descendants())
        {
            XAttribute? number = item.Name == TimingXml.CommonNode ? item.Attribute("id") : item.Name.LocalName == "tn" ? item.Attribute("val") : null;
            if (number is not null)
            {
                number.Value = numbers.GetValueOrDefault(number.Value, -1).ToString(CultureInfo.InvariantCulture);
            }

            if (item.Name == TimingXml.Color)
            {
                item.SetAttributeValue("n", item.Annotation<TimingValue>()!.Value.ToString());
            }

            item.Attribute(TimingXml.Embed)?.Remove();
        }

        return TimeRecords.Markup(element, sorted: true);
    }
}
