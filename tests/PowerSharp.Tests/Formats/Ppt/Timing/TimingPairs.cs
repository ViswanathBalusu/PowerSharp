// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Tests.Formats.Ppt.Timing;

/// <summary>Compares the animations and transitions of a .ppt file with those of its conversion by PowerPoint.</summary>
/// <remarks>
/// The two number the shapes and the time nodes differently, so shapes go by their place on the page and nodes by their place in the tree. PowerPoint also names the groups
/// around effects (<c>clickPar</c>, <c>withGroup</c> and <c>afterGroup</c>) when it converts a file, which it does not do otherwise.
/// </remarks>
internal static class TimingPairs
{
    internal const string Timing = "timing";
    internal const string Transition = "transition";

    private static readonly string[] s_groupNames = ["clickPar", "withGroup", "afterGroup"];

    /// <summary>Asserts that a deck of the corpus and the deck <c>-converted</c> have the same elements on every page.</summary>
    internal static void AssertEqual(string name, string element = Timing, Func<int, bool>? slides = null)
    {
        using Presentation actual = PptCorpus.Load(name);
        using Presentation expected = PptCorpus.Load(name + "-converted");
        string[] theirs = Describe(expected, element);
        string[] ours = Describe(actual, element);

        Assert.HasCount(theirs.Length, ours);
        var differences = new List<string>();
        for (int i = 0; i < ours.Length; i++)
        {
            if (slides?.Invoke(i + 1) != false && ours[i] != theirs[i])
            {
                int at = ours[i].Zip(theirs[i]).TakeWhile(static pair => pair.First == pair.Second).Count();
                differences.Add(string.Create(CultureInfo.InvariantCulture, $"slide {i + 1}: {Around(ours[i], at)} instead of {Around(theirs[i], at)}"));
            }
        }

        Assert.IsTrue(theirs.Any(static text => text != "none"), "The conversion has nothing to compare.");
        Assert.IsEmpty(differences, string.Join('\n', differences.Take(5)));
    }

    private static string Around(string text, int position)
    {
        int start = Math.Max(0, position - 60);
        return text.Substring(start, Math.Min(140, text.Length - start));
    }

    private static string[] Describe(Presentation presentation, string element)
    {
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var zip = new ZipArchive(stream);
        return
        [
            .. zip.Entries
                .Select(static entry => (Entry: entry, Match: Regex.Match(entry.FullName, @"^ppt/slides/slide(\d+)\.xml$")))
                .Where(static item => item.Match.Success)
                .OrderBy(static item => int.Parse(item.Match.Groups[1].Value, CultureInfo.InvariantCulture))
                .Select(item => Describe(item.Entry, element)),
        ];
    }

    private static string Describe(ZipArchiveEntry entry, string element)
    {
        using Stream content = entry.Open();
        var page = XDocument.Load(content);
        XElement? found = page.Descendants().FirstOrDefault(candidate => candidate.Name.LocalName == element);
        if (found is null)
        {
            return "none";
        }

        Dictionary<string, int> shapes = [];
        foreach (XElement shape in page.Descendants().Where(static e => e.Name.LocalName == "cNvPr"))
        {
            _ = shapes.TryAdd(shape.Attribute("id")!.Value, shapes.Count);
        }

        Dictionary<string, int> nodes = [];
        foreach (XElement node in found.Descendants().Where(static e => e.Name.LocalName == "cTn"))
        {
            if (node.Attribute("id") is { } id)
            {
                _ = nodes.TryAdd(id.Value, nodes.Count + 1);
            }

            if (s_groupNames.Contains(node.Attribute("nodeType")?.Value))
            {
                node.Attribute("nodeType")!.Remove();
            }
        }

        foreach (XElement item in found.DescendantsAndSelf())
        {
            Replace(item.Attribute("spid"), shapes);
            Replace(item.Name.LocalName == "cTn" ? item.Attribute("id") : null, nodes);
            Replace(item.Name.LocalName == "tn" ? item.Attribute("val") : null, nodes);

            // The relationship of a sound.
            item.Attributes().Where(static a => a.Name.LocalName == "embed").Remove();
        }

        return TimeRecords.Markup(found, sorted: true);
    }

    private static void Replace(XAttribute? attribute, Dictionary<string, int> numbers)
    {
        if (attribute is not null)
        {
            attribute.Value = numbers.TryGetValue(attribute.Value, out int number) ? number.ToString(CultureInfo.InvariantCulture) : "?" + attribute.Value;
        }
    }
}
