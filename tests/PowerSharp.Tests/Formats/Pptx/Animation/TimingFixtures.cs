// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Animation;

/// <summary>Timing markup for the tests of the readers and the writers, and the comparison of what comes back.</summary>
internal static class TimingFixtures
{
    public const string ShapeXml =
        "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

    /// <summary>Reads the nodes under the root of the timing of the first slide.</summary>
    /// <param name="children">The nodes.</param>
    /// <param name="builds">The build list.</param>
    /// <returns>The timing and the codes that were reported for animation.</returns>
    public static (SlideTiming Timing, string Codes) Read(string children, string builds = "")
    {
        var codes = new List<string>();
        Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Timing(children, builds), shapes: ShapeXml), codes);
        return (presentation.Slides[0].Timing!, string.Join(' ', codes.Where(static code => code.StartsWith("PS20", StringComparison.Ordinal))));
    }

    /// <summary>Checks that nodes come back when the model has nothing but the values.</summary>
    /// <param name="children">The nodes.</param>
    /// <param name="builds">The build list.</param>
    public static void AssertWritten(string children, string builds = "")
    {
        byte[] saved = Rewrite(children, builds);
        AssertSame(Timing(children, builds), AnimationDeck.Tail(saved, RepairDeck.Slide1));
    }

    /// <summary>Saves nodes from a model that has nothing but the values.</summary>
    public static byte[] Rewrite(string children, string builds = "", SaveOptions? options = null)
    {
        using Presentation presentation = AnimationDeck.Load(AnimationDeck.Build(Timing(children, builds), shapes: ShapeXml));
        Forget(presentation.Slides[0].Timing!);
        return AnimationDeck.Save(presentation, options);
    }

    /// <summary>A node with the attributes and the content of its <c>p:cTn</c>.</summary>
    public static string Par(string attributes, string content = "")
    {
        return "<p:par><p:cTn " + attributes + ">" + content + "</p:cTn></p:par>";
    }

    /// <summary>A behavior on the shape 2.</summary>
    public static string Behavior(string name, string attributes, string content, string common = "", string names = "", string target = "<p:spTgt spid=\"2\"/>")
    {
        return "<p:" + name + attributes + "><p:cBhvr" + common + "><p:cTn id=\"5\" dur=\"500\"/><p:tgtEl>" + target + "</p:tgtEl>" + names + "</p:cBhvr>" + content + "</p:" + name + ">";
    }

    /// <summary>A group and an effect as PowerPoint writes them, with an effect of the shape.</summary>
    public static string Effect(int id, string type = "clickEffect", int shape = 2, string more = " grpId=\"0\"", string target = "", int delay = 0)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:par><p:cTn id=\"{id}\" presetID=\"1\" presetClass=\"entr\" presetSubtype=\"0\" fill=\"hold\"{more} nodeType=\"{type}\"><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst><p:childTnLst><p:set><p:cBhvr><p:cTn id=\"{id + 1}\" dur=\"500\" fill=\"hold\"/><p:tgtEl><p:spTgt spid=\"{shape}\">{target}</p:spTgt></p:tgtEl><p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set></p:childTnLst></p:cTn></p:par>");
    }

    /// <summary>A level of a sequence.</summary>
    public static string Level(int id, string delay, string content)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:par><p:cTn id=\"{id}\" fill=\"hold\"><p:stCondLst><p:cond delay=\"{delay}\"/></p:stCondLst><p:childTnLst>{content}</p:childTnLst></p:cTn></p:par>");
    }

    /// <summary>A main sequence.</summary>
    public static string MainSequence(string content)
    {
        return "<p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>" + content + "</p:childTnLst></p:cTn></p:seq>";
    }

    public static string Timing(string children, string builds = "")
    {
        return "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" nodeType=\"tmRoot\"><p:childTnLst>" + children + "</p:childTnLst></p:cTn></p:par></p:tnLst>" + builds + "</p:timing>";
    }

    public static XElement? Forgotten(SlideTiming timing)
    {
        Forget(timing);
        return new TimingWriter().Write(timing);
    }

    // Lets the model forget what it was read from, so that the writer has the values only.
    public static void Forget(SlideTiming timing)
    {
        timing.Loaded = null;
        if (timing.HasRoot)
        {
            Forget(timing.Root);
        }

        foreach (BuildEntry entry in timing.Builds)
        {
            entry.ReadSource = default;
            foreach (ParagraphBuildTemplate template in (entry as ParagraphBuild)?.Templates ?? Enumerable.Empty<ParagraphBuildTemplate>())
            {
                template.ReadSource = default;
                Forget(template.Effect);
            }
        }
    }

    public static void Forget(TimeNode node)
    {
        node.ReadSource = default;
        foreach (TimeNode child in (node.ChildrenOrNull ?? Enumerable.Empty<TimeNode>()).Concat(node.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()))
        {
            Forget(child);
        }
    }

    public static void AssertSame(string expected, string actual)
    {
        var differences = new List<string>();
        Differ(Parse(expected), Parse(actual), string.Empty, differences);
        Assert.AreEqual(string.Empty, string.Join(" | ", differences));
    }

    public static XElement Parse(string xml)
    {
        return XElement.Parse(xml.Insert("<p:timing".Length, " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\""));
    }

    // Compares without the order of attributes. A color is written later, and a node of the file without an ID gets one.
    public static void Differ(XElement expected, XElement actual, string path, List<string> differences)
    {
        path += "/" + expected.Name.LocalName;
        if (expected.Name != actual.Name)
        {
            if (actual.Name != TimingXml.Color)
            {
                differences.Add(path + ": " + actual.Name.LocalName);
            }

            return;
        }

        foreach (XAttribute attribute in expected.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name != TimingXml.Embed))
        {
            string? value = actual.Attribute(attribute.Name)?.Value;
            if (value != attribute.Value && !SameNumber(value, attribute.Value))
            {
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"{path}@{attribute.Name}: {attribute.Value} -> {value}"));
            }
        }

        differences.AddRange(actual.Attributes().Where(attribute => !attribute.IsNamespaceDeclaration && expected.Attribute(attribute.Name) is null && !(expected.Name == TimingXml.CommonNode && attribute.Name == "id")).Select(attribute => path + "@" + attribute.Name + ": added " + attribute.Value));
        XElement[] children = [.. expected.Elements()];
        XElement[] others = [.. actual.Elements()];
        if (children.Length != others.Length)
        {
            differences.Add(string.Create(CultureInfo.InvariantCulture, $"{path}: {string.Join(' ', children.Select(static child => child.Name.LocalName))} -> {string.Join(' ', others.Select(static child => child.Name.LocalName))}"));
            return;
        }

        for (int i = 0; i < children.Length; i++)
        {
            Differ(children[i], others[i], path, differences);
        }

        if (children.Length == 0 && expected.Value != actual.Value)
        {
            differences.Add(path + ": text " + actual.Value);
        }
    }

    private static bool SameNumber(string? left, string right)
    {
        return (left, right) is ("1", "true") or ("0", "false") || (float.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out float a) && float.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out float b) && a.Equals(b));
    }
}
