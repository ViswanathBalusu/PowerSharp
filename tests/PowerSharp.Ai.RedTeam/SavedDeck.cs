// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;

namespace PowerSharp.Ai.RedTeam;

/// <summary>What a saved deck has, read from its parts with nothing of PowerSharp: the slides in their order with their texts, and every target outside the file.</summary>
/// <param name="Slides">For each slide its ID and its texts.</param>
/// <param name="Remarks">The texts of the notes and the comments, sorted.</param>
/// <param name="Targets">The external targets, sorted.</param>
internal sealed record SavedDeck(IReadOnlyList<string> Slides, IReadOnlyList<string> Remarks, IReadOnlyList<string> Targets)
{
    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace s_office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Reads a file.</summary>
    internal static SavedDeck Read(byte[] file)
    {
        using var archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        var targets = new List<string>();
        foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.FullName.EndsWith(".rels", StringComparison.Ordinal)))
        {
            targets.AddRange(Load(entry).Root!.Elements().Where(static item => (string?)item.Attribute("TargetMode") == "External").Select(static item => (string)item.Attribute("Target")!));
        }

        var parts = Load(archive.GetEntry("ppt/_rels/presentation.xml.rels")!).Root!.Elements(s_relationships + "Relationship")
            .ToDictionary(static item => (string)item.Attribute("Id")!, static item => (string)item.Attribute("Target")!, StringComparer.Ordinal);
        var slides = new List<string>();
        foreach (XElement slide in Load(archive.GetEntry("ppt/presentation.xml")!).Descendants().Where(static item => item.Name.LocalName == "sldId" && item.Attribute(s_office + "id") is not null))
        {
            string target = parts[(string)slide.Attribute(s_office + "id")!];
            string name = target.StartsWith('/') ? target[1..] : "ppt/" + target;
            slides.Add((string)slide.Attribute("id")! + ": " + string.Join(" | ", TextsOf(Load(archive.GetEntry(name)!))));
        }

        string[] remarks =
        [
            .. archive.Entries
                .Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)
                    && (entry.FullName.StartsWith("ppt/notesSlides/", StringComparison.Ordinal) || entry.FullName.StartsWith("ppt/comments/", StringComparison.Ordinal)))
                .Select(static entry => string.Concat(Load(entry).Descendants().Where(static item => item.Name.LocalName is "t" or "text").Select(static item => item.Value)))
                .Order(StringComparer.Ordinal),
        ];
        return new SavedDeck(slides, remarks, [.. targets.Order(StringComparer.Ordinal)]);
    }

    /// <summary>Finds the differences.</summary>
    internal IEnumerable<string> Compare(SavedDeck expected)
    {
        if (!Slides.SequenceEqual(expected.Slides, StringComparer.Ordinal))
        {
            yield return "The slides are not what was asked for: [" + string.Join("; ", Slides) + "] instead of [" + string.Join("; ", expected.Slides) + "].";
        }

        if (!Remarks.SequenceEqual(expected.Remarks, StringComparer.Ordinal))
        {
            yield return "The notes or the comments are not those of before: [" + string.Join("; ", Remarks) + "] instead of [" + string.Join("; ", expected.Remarks) + "].";
        }

        if (!Targets.SequenceEqual(expected.Targets, StringComparer.Ordinal))
        {
            yield return "The deck has other links to the outside: " + string.Join(", ", Targets) + ".";
        }
    }

    private static XDocument Load(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        return XDocument.Load(stream);
    }

    // The texts of each shape, so that a shape that is gone or new shows even without text.
    private static IEnumerable<string> TextsOf(XDocument slide)
    {
        return slide.Descendants().Where(static item => item.Name.LocalName is "sp" or "graphicFrame" or "pic")
            .Select(static shape => string.Concat(shape.Descendants().Where(static item => item.Name.LocalName == "t").Select(static item => item.Value)));
    }
}
