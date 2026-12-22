// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Tests.StructureTree;

/// <summary>Writes display lists as tagged PDF and reads the structure tree with regular expressions of its own.</summary>
internal static partial class TaggedPdf
{
    public static readonly PdfDocumentWriterSettings Settings = ExportedPdf.PlainClassic with { Tagged = true };

    public static DisplayList Page(Action<DisplayListBuilder> draw)
    {
        DisplayListBuilder builder = new(new SizeF(200, 100));
        draw(builder);
        return builder.Build();
    }

    public static byte[] Export(PdfDocumentWriterSettings settings, params Action<DisplayListBuilder>[] pages)
    {
        byte[] file = ExportedPdf.Export(pages.Select(Page), settings);
        ReachabilityCheck.AssertAllReachable(file);
        return file;
    }

    public static void Rect(DisplayListBuilder builder, float x)
    {
        PathId path = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(x, 0))
            .LineTo(new Vector2(x + 5, 0))
            .LineTo(new Vector2(x + 5, 5))
            .Close()
            .ToPath());
        builder.FillPath(path, builder.AddPaint(new SolidPaint(new ColorF(1, 0, 0, 1))));
    }

    public static void Tag(DisplayListBuilder builder, StructureRole role, Action content)
    {
        Tag(builder, new StructureTag(role), content);
    }

    public static void Tag(DisplayListBuilder builder, StructureTag tag, Action content)
    {
        builder.BeginTag(builder.AddTag(tag));
        content();
        builder.EndTag();
    }

    /// <summary>Gets the tree as text: <c>Sect(P[0 1] Figure[2])</c>. A kid of another page or a form is <c>{page:mcid}</c> or <c>{form:mcid}</c>.</summary>
    public static string Tree(byte[] file)
    {
        string root = ExportedPdf.ObjectBody(file, Root(file));
        return Element(file, Reference(root, "K"), parent: 0);
    }

    public static int Root(byte[] file)
    {
        return Reference(ExportedPdf.ObjectBody(file, 1), "StructTreeRoot");
    }

    /// <summary>Gets the bodies of the elements of a structure type, in the order of the file.</summary>
    public static List<string> Elements(byte[] file, string type)
    {
        return [.. ElementPattern().Matches(ExportedPdf.Latin1(file)).Select(static match => match.Groups[1].Value)
            .Where(body => body.Contains("/S/" + type + "/", StringComparison.Ordinal))];
    }

    /// <summary>Gets the content of the parent tree: for each key the structure types that own MCID 0, 1, and so on.</summary>
    public static string ParentTree(byte[] file)
    {
        string body = ExportedPdf.ObjectBody(file, Reference(ExportedPdf.ObjectBody(file, Root(file)), "ParentTree"));
        var result = new StringBuilder();
        foreach (Match match in ParentPattern().Matches(body[body.IndexOf('[', StringComparison.Ordinal)..]))
        {
            string owners = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
            _ = result.Append(result.Length == 0 ? "" : " ").Append(match.Groups[1].Value).Append(':')
                .AppendJoin(',', ReferencePattern().Matches(owners).Select(reference => Type(ExportedPdf.ObjectBody(file, Number(reference.Groups[1].Value)))));
        }

        return result.ToString();
    }

    public static int Reference(string body, string key)
    {
        Match match = Regex.Match(body, "/" + key + " (\\d+) 0 R", RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, "There is no /" + key + " in " + body);
        return Number(match.Groups[1].Value);
    }

    private static string Element(byte[] file, int number, int parent)
    {
        string body = ExportedPdf.ObjectBody(file, number);
        if (parent != 0)
        {
            Assert.AreEqual(parent, Reference(body, "P"));
        }

        int page = body.Contains("/Pg ", StringComparison.Ordinal) ? Reference(body, "Pg") : 0;
        int start = body.IndexOf("/K", StringComparison.Ordinal);
        if (start < 0)
        {
            return Type(body);
        }

        List<string> contents = [];
        List<string> kids = [];
        foreach (Match kid in KidPattern().Matches(body[(start + 2)..]))
        {
            if (kid.Groups[1].Success)
            {
                string reference = kid.Groups[1].Value;
                contents.Add("{" + KeyPattern().Replace(reference, "") + "}");
            }
            else if (kid.Groups[2].Success)
            {
                kids.Add(Element(file, Number(kid.Groups[2].Value), number));
            }
            else
            {
                Assert.AreNotEqual(0, page, "An element with an MCID has no /Pg.");
                contents.Add(kid.Groups[3].Value);
            }
        }

        return Type(body) + (contents.Count > 0 ? "[" + string.Join(' ', contents) + "]" : "") + (kids.Count > 0 ? "(" + string.Join(' ', kids) + ")" : "");
    }

    private static string Type(string body)
    {
        return TypePattern().Match(body).Groups[1].Value;
    }

    private static int Number(string text)
    {
        return int.Parse(text, CultureInfo.InvariantCulture);
    }

    [GeneratedRegex("/S/(\\w+)")]
    private static partial Regex TypePattern();

    [GeneratedRegex("obj\\s*(<</Type/StructElem.*?)\\s*endobj", RegexOptions.Singleline)]
    private static partial Regex ElementPattern();

    [GeneratedRegex("<<(.*?)>>|(\\d+) 0 R|(\\d+)", RegexOptions.Singleline)]
    private static partial Regex KidPattern();

    [GeneratedRegex("(\\d+) ?(?:\\[(.*?)\\]|(\\d+ 0 R))", RegexOptions.Singleline)]
    private static partial Regex ParentPattern();

    [GeneratedRegex("(\\d+) 0 R")]
    private static partial Regex ReferencePattern();

    [GeneratedRegex("/(Type/)?")]
    private static partial Regex KeyPattern();
}
