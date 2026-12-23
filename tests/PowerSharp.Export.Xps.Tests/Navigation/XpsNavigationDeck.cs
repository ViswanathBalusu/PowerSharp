// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Xps.Tests.Navigation;

/// <summary>Decks with links and the parts of their packages.</summary>
internal static class XpsNavigationDeck
{
    public static Rect2D Box(int row)
    {
        return new Rect2D(Length.FromPoints(20), Length.FromPoints(20 + (row * 30)), Length.FromPoints(100), Length.FromPoints(20));
    }

    public static (XpsExportResult Result, Dictionary<string, byte[]> Parts) Export(Presentation deck, XpsExportOptions? options = null)
    {
        using var output = new MemoryStream();
        XpsExportResult result = deck.SaveAsXps(output, options ?? new XpsExportOptions { Thumbnail = null });
        _ = XpsTestPackage.Check(output.ToArray());
        return (result, XpsTestPackage.Read(output.ToArray()));
    }

    public static string[] Links(Dictionary<string, byte[]> parts, int page)
    {
        return [.. XpsTestPackage.Load(parts["Documents/1/Pages/" + page + ".fpage"]).Descendants().Select(static element => (string?)element.Attribute("FixedPage.NavigateUri")).OfType<string>()];
    }

    public static string[] LinkTargets(Dictionary<string, byte[]> parts)
    {
        XElement document = XpsTestPackage.Load(parts["Documents/1/FixedDocument.fdoc"]);
        return [.. document.Descendants().Where(static element => element.Name.LocalName == "LinkTarget").Select(static element => (string)element.Attribute("Name")!)];
    }

    public static XElement[] Outline(Dictionary<string, byte[]> parts)
    {
        return [.. XpsTestPackage.Load(parts["Documents/1/Structure/DocStructure.struct"]).Descendants().Where(static element => element.Name.LocalName == "OutlineEntry")];
    }
}
