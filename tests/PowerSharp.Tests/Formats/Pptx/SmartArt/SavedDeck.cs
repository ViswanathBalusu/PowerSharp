// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>A package and what its save reported, read as a ZIP archive so that the tests do not depend on the reader.</summary>
internal sealed class SavedDeck
{
    private readonly Dictionary<string, byte[]> _parts;

    public SavedDeck(byte[] package)
    {
        Package = package;
        using var zip = new ZipArchive(new MemoryStream(package));
        _parts = zip.Entries.ToDictionary(
            static entry => entry.FullName,
            static entry =>
            {
                using Stream content = entry.Open();
                using var copy = new MemoryStream();
                content.CopyTo(copy);
                return copy.ToArray();
            },
            StringComparer.Ordinal);
    }

    public byte[] Package { get; }

    /// <summary>Gets the SmartArt diagnostics of the save.</summary>
    public IReadOnlyList<Diagnostic> Reported { get; private init; } = [];

    public string Codes => string.Join(' ', Reported.Select(static diagnostic => diagnostic.Code.ToString()));

    /// <summary>Gets the names of the diagram parts without folder and extension.</summary>
    public string Diagrams => string.Join(' ', _parts.Keys
        .Where(static name => name.StartsWith("ppt/diagrams/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal))
        .Select(static name => name["ppt/diagrams/".Length..^4]).Order(StringComparer.Ordinal));

    public static SavedDeck Save(Presentation presentation, SaveOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, (options ?? new SaveOptions()) with { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        return new SavedDeck(output.ToArray())
        {
            Reported = [.. sink.Diagnostics.Where(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal))],
        };
    }

    public bool Has(string name)
    {
        return _parts.ContainsKey(name);
    }

    public byte[] Bytes(string name)
    {
        return _parts[name];
    }

    public XElement Xml(string name)
    {
        return XElement.Load(new MemoryStream(_parts[name]));
    }

    /// <summary>Gets the relationships of a part: the last segment of the type and the target by identifier.</summary>
    public Dictionary<string, (string Type, string Target)> Relationships(string name)
    {
        int slash = name.LastIndexOf('/');
        string part = name[..(slash + 1)] + "_rels/" + name[(slash + 1)..] + ".rels";
        return !Has(part)
            ? []
            : Xml(part).Elements().ToDictionary(
                static element => element.Attribute("Id")!.Value,
                static element => (element.Attribute("Type")!.Value.Split('/')[^1], element.Attribute("Target")!.Value));
    }

    /// <summary>Gets the parts that the other package has with other bytes, or that only one of the two has.</summary>
    public string Changed(SavedDeck other)
    {
        return string.Join(' ', _parts.Keys.Union(other._parts.Keys)
            .Where(name => name.Contains("/diagrams/", StringComparison.Ordinal) && !name.EndsWith(".rels", StringComparison.Ordinal))
            .Where(name => !Has(name) || !other.Has(name) || !_parts[name].AsSpan().SequenceEqual(other._parts[name]))
            .Select(static name => name["ppt/diagrams/".Length..^4]).Order(StringComparer.Ordinal));
    }

    /// <summary>Gets the content type that an override gives a part.</summary>
    public string? Override(string name)
    {
        return Xml("[Content_Types].xml").Elements().SingleOrDefault(element => element.Attribute("PartName")?.Value == "/" + name)?.Attribute("ContentType")!.Value;
    }
}
