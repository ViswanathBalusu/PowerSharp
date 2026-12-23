// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Animation;

namespace PowerSharp.Tests.Animation.Timeline;

/// <summary>
/// Slides with timings in the form in which PowerPoint writes them. The slide is 12,192,000 by 6,858,000 EMU. Shape 2 is a red box with its center at (0.2, 0.2) and shape 3 a green one at (0.7, 0.5), both 0.2 wide and high; shape 4 is a
/// text box of two paragraphs, <c>one two</c> and <c>three</c>.
/// </summary>
internal static class TimelineDeck
{
    public const uint Box = 2;
    public const uint Button = 3;
    public const uint Text = 4;

    public static string Shapes { get; } = Shape(2, 1219200, 685800, "FF0000", "") + Shape(3, 7315200, 2743200, "00FF00", "")
        + Shape(4, 1219200, 4800600, null, "<a:p><a:r><a:rPr lang=\"en-US\"/><a:t>one two</a:t></a:r></a:p><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>three</a:t></a:r></a:p>");

    /// <summary>Loads a slide with a timing.</summary>
    public static Slide Load(string timing, string? shapes = null, string transition = "", string expectedCodes = "")
    {
        var codes = new List<string>();
        Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(transition + timing, shapes: shapes ?? Shapes), codes);
        Assert.AreEqual(expectedCodes, string.Join(' ', codes));
        return presentation.Slides[0];
    }

    public static SlideTimeline Compile(string timing, TimelineOptions? options = null, string? shapes = null)
    {
        return SlideTimeline.Compile(Load(timing, shapes), options);
    }

    /// <summary>Compiles a timing and gets the codes that the engine reports.</summary>
    public static SlideTimeline Compile(string timing, out string[] codes)
    {
        var sink = new CollectingDiagnosticsSink();
        SlideTimeline timeline = Compile(timing, new TimelineOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        codes = [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString())];
        return timeline;
    }

    /// <summary>Gets the state of the box, or of another shape.</summary>
    public static TargetAnimationState At(this SlideTimeline timeline, int step, double milliseconds, uint shape = Box, TimelineInput? input = null)
    {
        return timeline.Evaluate(new TimelinePosition(step, TimeSpan.FromMilliseconds(milliseconds)), input).Shapes[shape];
    }

    /// <summary>A timing with a main sequence.</summary>
    public static string Timing(params string[] groups)
    {
        return Root(MainSequence(groups));
    }

    /// <summary>A timing of any sequences. Nodes without a number of their own get one from 1001 on.</summary>
    public static string Root(params string[] sequences)
    {
        string text = "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst>" + string.Concat(sequences) + "</p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";
        var result = new StringBuilder();
        string[] parts = text.Split("id=\"#\"");
        for (int i = 0; i < parts.Length; i++)
        {
            _ = result.Append(parts[i]);
            if (i + 1 < parts.Length)
            {
                _ = result.Append(CultureInfo.InvariantCulture, $"id=\"{1001 + i}\"");
            }
        }

        return result.ToString();
    }

    public static string MainSequence(params string[] groups)
    {
        return "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"9\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>" + string.Concat(groups) + "</p:childTnLst></p:cTn>"
            + "<p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst><p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq>";
    }

    /// <summary>The effects that a click on a shape starts.</summary>
    public static string Interactive(uint trigger, params string[] groups)
    {
        string condition = $"<p:cond evt=\"onClick\" delay=\"0\"><p:tgtEl><p:spTgt spid=\"{trigger}\"/></p:tgtEl></p:cond>";
        return "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"#\" restart=\"whenNotActive\" fill=\"hold\" evtFilter=\"cancelBubble\" nodeType=\"interactiveSeq\"><p:stCondLst>" + condition
            + "</p:stCondLst><p:endSync evt=\"end\" delay=\"0\"><p:rtn val=\"all\"/></p:endSync><p:childTnLst>" + string.Concat(groups) + "</p:childTnLst></p:cTn><p:nextCondLst>" + condition + "</p:nextCondLst></p:seq>";
    }

    /// <summary>What a click starts: effects one with another.</summary>
    public static string Click(params string[] effects)
    {
        return Outer("<p:cond delay=\"indefinite\"/>", After(0, effects));
    }

    /// <summary>What a click starts: groups made with <see cref="After"/>, one after another.</summary>
    public static string ClickGroups(params string[] groups)
    {
        return Outer("<p:cond delay=\"indefinite\"/>", groups);
    }

    /// <summary>The first group of the first sequence when it starts with the slide.</summary>
    public static string Auto(params string[] effects)
    {
        return Outer("<p:cond delay=\"indefinite\"/><p:cond evt=\"onBegin\" delay=\"0\"><p:tn val=\"9\"/></p:cond>", After(0, effects));
    }

    /// <summary>The first group of an interactive sequence.</summary>
    public static string First(params string[] effects)
    {
        return Outer("<p:cond delay=\"0\"/>", After(0, effects));
    }

    public static string After(int delay, params string[] effects)
    {
        return $"<p:par><p:cTn id=\"#\" fill=\"hold\"><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst><p:childTnLst>{string.Concat(effects)}</p:childTnLst></p:cTn></p:par>";
    }

    /// <summary>An effect.</summary>
    /// <param name="id">The ID of its node.</param>
    /// <param name="behaviors">Its behaviors.</param>
    /// <param name="cls">Its class.</param>
    /// <param name="preset">Its preset.</param>
    /// <param name="delay">Its delay.</param>
    /// <param name="attributes">More attributes of its node.</param>
    /// <param name="subNodes">What its <c>p:subTnLst</c> holds.</param>
    /// <param name="iterate">The <c>p:iterate</c> element.</param>
    /// <param name="fill">Its fill.</param>
    /// <param name="end">What its <c>p:endCondLst</c> holds.</param>
    public static string Effect(int id, string behaviors, string cls = "entr", int preset = 10, int delay = 0, string attributes = "", string subNodes = "", string iterate = "", string fill = "hold", string end = "")
    {
        return $"<p:par><p:cTn id=\"{id}\" presetID=\"{preset}\" presetClass=\"{cls}\" presetSubtype=\"0\" fill=\"{fill}\" nodeType=\"withEffect\" {attributes}><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst>"
            + (end.Length == 0 ? string.Empty : "<p:endCondLst>" + end + "</p:endCondLst>") + iterate + $"<p:childTnLst>{behaviors}</p:childTnLst>" + (subNodes.Length == 0 ? string.Empty : "<p:subTnLst>" + subNodes + "</p:subTnLst>") + "</p:cTn></p:par>";
    }

    public static string Visibility(string value, int delay = 0, string target = "<p:spTgt spid=\"2\"/>")
    {
        return $"<p:set><p:cBhvr><p:cTn id=\"#\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst></p:cTn><p:tgtEl>{target}</p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr>"
            + $"<p:to><p:strVal val=\"{value}\"/></p:to></p:set>";
    }

    /// <summary>A number that goes through key frames, each a time from 0 to 100,000 and a formula.</summary>
    public static string Anim(string attribute, int duration, string attributes = "", string target = "<p:spTgt spid=\"2\"/>", string more = "", params (int Time, string Value)[] frames)
    {
        return $"<p:anim calcmode=\"lin\" valueType=\"num\"><p:cBhvr {more}><p:cTn id=\"#\" dur=\"{duration}\" fill=\"hold\" {attributes}/><p:tgtEl>{target}</p:tgtEl><p:attrNameLst><p:attrName>{attribute}</p:attrName></p:attrNameLst></p:cBhvr><p:tavLst>"
            + string.Concat(frames.Select(static frame => $"<p:tav tm=\"{frame.Time}\"><p:val><p:strVal val=\"{frame.Value}\"/></p:val></p:tav>")) + "</p:tavLst></p:anim>";
    }

    /// <summary>The box goes to the right by a part of the slide width, evenly.</summary>
    public static string Move(int duration, string by = "0.4", string attributes = "", string target = "<p:spTgt spid=\"2\"/>")
    {
        return Anim("ppt_x", duration, attributes, target, frames: [(0, "#ppt_x"), (100000, "#ppt_x+" + by)]);
    }

    public static string Filter(string filter, int duration, string transition = "in", string attributes = "", string target = "<p:spTgt spid=\"2\"/>")
    {
        return $"<p:animEffect transition=\"{transition}\" filter=\"{filter}\"><p:cBhvr><p:cTn id=\"#\" dur=\"{duration}\" {attributes}/><p:tgtEl>{target}</p:tgtEl></p:cBhvr></p:animEffect>";
    }

    /// <summary>An entrance with a fade.</summary>
    public static string FadeIn(int id, int duration = 500, int delay = 0, uint shape = Box)
    {
        string target = $"<p:spTgt spid=\"{shape}\"/>";
        return Effect(id, Visibility("visible", target: target) + Filter("fade", duration, target: target), delay: delay);
    }

    /// <summary>An exit with a fade.</summary>
    public static string FadeOut(int id, int duration = 500, int delay = 0, uint shape = Box)
    {
        string target = $"<p:spTgt spid=\"{shape}\"/>";
        return Effect(id, Filter("fade", duration, "out", target: target) + Visibility("hidden", duration - 1, target), "exit", delay: delay);
    }

    private static string Outer(string conditions, params string[] groups)
    {
        return $"<p:par><p:cTn id=\"#\" fill=\"hold\"><p:stCondLst>{conditions}</p:stCondLst><p:childTnLst>{string.Concat(groups)}</p:childTnLst></p:cTn></p:par>";
    }

    private static string Shape(int id, int x, int y, string? fill, string text)
    {
        return $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"Shape {id}\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{x}\" y=\"{y}\"/><a:ext cx=\"2438400\" cy=\"1371600\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>"
            + (fill is null ? "<a:noFill/>" : $"<a:solidFill><a:srgbClr val=\"{fill}\"/></a:solidFill>") + $"</p:spPr><p:txBody><a:bodyPr/><a:lstStyle/>{(text.Length == 0 ? "<a:p/>" : text)}</p:txBody></p:sp>";
    }
}
