// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Testing.Builders;

/// <summary>The content models of <c>CT_SlideTiming</c> and all it holds, written by hand after the Transitional schema of ECMA-376 Part 1 (pml.xsd, dml-main.xsd), to check timing markup (TR-ANI-003).</summary>
public static class TimingSchema
{
    private const string Nodes = "(par|seq|excl|anim|animClr|animEffect|animMotion|animRot|animScale|cmd|set|audio|video)+";
    private const string Color = "(scrgbClr|srgbClr|hslClr|sysClr|schemeClr|prstClr)";
    private const string Variant = "(boolVal|intVal|fltVal|strVal|clrVal)";
    private const string Point = "x! y!";
    private const string Build = "spid! grpId! uiExpand ";

    // The attributes, where ! marks a required one, and the children as a regular expression of their names.
    private static readonly Dictionary<string, (string Attributes, string Children)> s_elements = new(StringComparer.Ordinal)
    {
        ["timing"] = ("", "tnLst? bldLst? extLst?"),
        ["tnLst"] = ("", Nodes),
        ["childTnLst"] = ("", Nodes),
        ["subTnLst"] = ("", Nodes),
        ["par"] = ("", "cTn"),
        ["excl"] = ("", "cTn"),
        ["seq"] = ("concurrent prevAc nextAc", "cTn prevCondLst? nextCondLst?"),
        ["cTn"] = ("id presetID presetClass presetSubtype dur repeatCount repeatDur spd accel decel autoRev restart fill syncBehavior tmFilter evtFilter display masterRel bldLvl grpId afterEffect nodeType nodePh", "stCondLst? endCondLst? endSync? iterate? childTnLst? subTnLst?"),
        ["stCondLst"] = ("", "cond+"),
        ["endCondLst"] = ("", "cond+"),
        ["prevCondLst"] = ("", "cond+"),
        ["nextCondLst"] = ("", "cond+"),
        ["cond"] = ("evt delay", "(tgtEl|tn|rtn)?"),
        ["endSync"] = ("evt delay", "(tgtEl|tn|rtn)?"),
        ["tn"] = ("val!", ""),
        ["rtn"] = ("val!", ""),
        ["iterate"] = ("type backwards", "(tmAbs|tmPct)"),
        ["tmAbs"] = ("val!", ""),
        ["tmPct"] = ("val!", ""),
        ["tgtEl"] = ("", "(sldTgt|sndTgt|spTgt|inkTgt)"),
        ["sldTgt"] = ("", ""),
        ["sndTgt"] = ("embed! name builtIn", ""),
        ["inkTgt"] = ("spid!", ""),
        ["spTgt"] = ("spid!", "(bg|subSp|oleChartEl|txEl|graphicEl)?"),
        ["bg"] = ("", ""),
        ["subSp"] = ("spid!", ""),
        ["oleChartEl"] = ("type! lvl", ""),
        ["txEl"] = ("", "(charRg|pRg)?"),
        ["charRg"] = ("st! end!", ""),
        ["pRg"] = ("st! end!", ""),
        ["graphicEl"] = ("", "(dgm|chart)"),
        ["dgm"] = ("id bldStep", ""),
        ["chart"] = ("seriesIdx categoryIdx bldStep!", ""),
        ["cBhvr"] = ("additive accumulate xfrmType from to by rctx override", "cTn tgtEl attrNameLst?"),
        ["attrNameLst"] = ("", "attrName+"),
        ["attrName"] = ("", ""),
        ["anim"] = ("by from to calcmode valueType", "cBhvr tavLst?"),
        ["tavLst"] = ("", "tav*"),
        ["tav"] = ("tm fmla", "val?"),
        ["val"] = ("", Variant),
        ["progress"] = ("", Variant),
        ["boolVal"] = ("val!", ""),
        ["intVal"] = ("val!", ""),
        ["fltVal"] = ("val!", ""),
        ["strVal"] = ("val!", ""),
        ["clrVal"] = ("", Color),
        ["animClr"] = ("clrSpc dir", "cBhvr by? from? to?"),
        ["animClr/by"] = ("", "(rgb|hsl)"),
        ["animClr/from"] = ("", Color),
        ["animClr/to"] = ("", Color),
        ["rgb"] = ("r! g! b!", ""),
        ["hsl"] = ("h! s! l!", ""),
        ["animEffect"] = ("transition filter prLst", "cBhvr progress?"),
        ["animMotion"] = ("origin path pathEditMode rAng ptsTypes", "cBhvr by? from? to? rCtr?"),
        ["rCtr"] = (Point, ""),
        ["by"] = (Point, ""),
        ["from"] = (Point, ""),
        ["to"] = (Point, ""),
        ["animRot"] = ("by from to", "cBhvr"),
        ["animScale"] = ("zoomContents", "cBhvr by? from? to?"),
        ["cmd"] = ("type cmd", "cBhvr"),
        ["set"] = ("", "cBhvr to?"),
        ["set/to"] = ("", Variant),
        ["audio"] = ("isNarration", "cMediaNode"),
        ["video"] = ("fullScrn", "cMediaNode"),
        ["cMediaNode"] = ("vol mute numSld showWhenStopped", "cTn tgtEl"),
        ["bldLst"] = ("", "(bldP|bldDgm|bldOleChart|bldGraphic)+"),
        ["bldP"] = (Build + "build bldLvl animBg autoUpdateAnimBg rev advAuto", "tmplLst?"),
        ["tmplLst"] = ("", "tmpl*"),
        ["tmpl"] = ("lvl", "tnLst"),
        ["bldDgm"] = (Build + "bld", ""),
        ["bldOleChart"] = (Build + "bld animBg", ""),
        ["bldGraphic"] = (Build, "(bldAsOne|bldSub)"),
        ["bldAsOne"] = ("", ""),
        ["bldSub"] = ("", "(bldDgm|bldChart)"),
        ["bldSub/bldDgm"] = ("bld rev", ""),
        ["bldChart"] = ("bld animBg", ""),
    };

    /// <summary>Gets the elements of spec 20 sections 5.1 to 5.6.</summary>
    public static IReadOnlyCollection<string> ElementNames { get; } = [.. s_elements.Keys.Select(static key => key[(key.IndexOf('/', StringComparison.Ordinal) + 1)..]).Distinct(StringComparer.Ordinal)];

    /// <summary>Checks a <c>p:timing</c>. Colors, extensions and what is in other namespaces are not looked into.</summary>
    /// <param name="timing">The element.</param>
    /// <returns>What is wrong with it.</returns>
    public static IReadOnlyList<string> Validate(XElement timing)
    {
        var errors = new List<string>();
        Validate(timing, errors);
        return errors;
    }

    private static void Validate(XElement element, List<string> errors)
    {
        string name = element.Name.LocalName;
        if (name == "extLst" || name.EndsWith("Clr", StringComparison.Ordinal))
        {
            if (name != "animClr")
            {
                return;
            }
        }

        if (!s_elements.TryGetValue(element.Parent?.Name.LocalName + "/" + name, out (string Attributes, string Children) model) && !s_elements.TryGetValue(name, out model))
        {
            errors.Add(name + " is not in the schema");
            return;
        }

        string[] declared = model.Attributes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            if (!declared.Any(entry => entry.TrimEnd('!') == attribute.Name.LocalName))
            {
                errors.Add(name + " has no attribute " + attribute.Name.LocalName);
            }
        }

        errors.AddRange(declared.Where(entry => entry.EndsWith('!') && !element.Attributes().Any(attribute => attribute.Name.LocalName == entry.TrimEnd('!'))).Select(entry => name + " needs " + entry.TrimEnd('!')));
        string pattern = "^" + Regex.Replace(model.Children, "[A-Za-z]+", "(?:$0;)").Replace(" ", string.Empty, StringComparison.Ordinal) + "$";
        string children = string.Concat(element.Elements().Select(static child => child.Name.LocalName + ";"));
        if (!Regex.IsMatch(children, pattern))
        {
            errors.Add(name + " holds " + children + " and not " + model.Children);
        }

        foreach (XElement child in element.Elements())
        {
            Validate(child, errors);
        }
    }
}
