// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation;

/// <summary>A slide with a text (2), a group (3) with a shape (4) and a group (5) with a shape (6), and a line (7).</summary>
internal static class TargetDeck
{
    public static Presentation Create(string timing = "", params string[] paragraphs)
    {
        string text = string.Concat((paragraphs.Length == 0 ? ["One", "Two", "Three", "Four"] : paragraphs).Select(static paragraph => "<a:p><a:r><a:t>" + paragraph + "</a:t></a:r></a:p>"));
        string shapes = Shape(2, "<p:txBody><a:bodyPr/><a:p/></p:txBody>".Replace("<a:p/>", text, StringComparison.Ordinal))
            + Group(3, Shape(4) + Group(5, Shape(6)))
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"7\" name=\"Line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>";
        return AnimationDeck.Load(AnimationDeck.Build(timing, shapes: shapes));
    }

    /// <summary>A timing with a click effect of the shape 2 for each target.</summary>
    public static Presentation WithEffects(params string[] targets)
    {
        string groups = string.Concat(targets.Select(static (target, i) => TimingFixtures.Level(100 * (i + 1), "indefinite", TimingFixtures.Level((100 * (i + 1)) + 1, "0", TimingFixtures.Effect((100 * (i + 1)) + 2, target: target)))));
        return Create(TimingFixtures.Timing(TimingFixtures.MainSequence(groups), "<p:bldLst><p:bldP spid=\"2\" grpId=\"0\" build=\"p\"/></p:bldLst>"));
    }

    public static string Paragraphs(int start, int end)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:txEl><p:pRg st=\"{start}\" end=\"{end}\"/></p:txEl>");
    }

    public static string Characters(int start, int end)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:txEl><p:charRg st=\"{start}\" end=\"{end}\"/></p:txEl>");
    }

    /// <summary>The ranges that are left, in document order.</summary>
    public static string Ranges(Presentation presentation)
    {
        return string.Join(' ', EffectNodes.Of(presentation.Slides[0].Timing!).Select(static effect => ((ShapeTarget)BehaviorTargets.Resolve(effect)!).Sub switch
        {
            ParagraphRangeSubTarget range => range.Start + "-" + range.End,
            CharacterRangeSubTarget range => "c" + range.Start + "-" + range.End,
            _ => "all",
        }));
    }

    public static PowerSharp.RichText.TextBody Text(Presentation presentation)
    {
        return ((AutoShape)presentation.Slides[0].Shapes.FindById(2)!).TextBody!;
    }

    private static string Shape(int id, string text = "")
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Shape {id}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/>{text}</p:sp>");
    }

    private static string Group(int id, string content)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"{id}\" name=\"Group {id}\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{content}</p:grpSp>");
    }
}
