#!/usr/bin/env dotnet
// DefinitionHashes: hashes the definitions that PowerPoint adds to the decks it saves, so that a test can show that no definition of PowerSharp is a copy of
// one (FR-SMA-091, docs/smartart/authoring.md).
//
//   dotnet run tools/SmartArtIdentity/DefinitionHashes.cs -- --out <file> <saved deck>...
//
// This is the only program that opens the definition parts of such decks. It writes identifiers and SHA-256 values and never shows a part or a piece of one;
// do not change that. The hash covers the elements, the attributes in the order of their names and the texts, without comments, white space, namespace prefixes,
// identifier, titles, descriptions and categories, so that renaming a copy does not hide it. ProvenanceTests computes the same value for our definitions.
//
// Exit codes: 0 success, 2 usage error.
#:property PublishAot=false
#:property InvariantGlobalization=true
// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

if (args is not ["--out", _, _, ..])
{
    Console.Error.WriteLine("usage: DefinitionHashes --out <file> <saved deck>...");
    return 2;
}

var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
foreach (string deck in args.Skip(2))
{
    using ZipArchive zip = ZipFile.OpenRead(deck);
    foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/diagrams/", StringComparison.Ordinal) && entry.Name.EndsWith(".xml", StringComparison.Ordinal)))
    {
        using Stream stream = entry.Open();
        var root = XElement.Load(stream);
        if (root.Name.LocalName is "layoutDef" or "colorsDef" or "styleDef" && (string?)root.Attribute("uniqueId") is { } id && id.StartsWith("urn:microsoft.com/", StringComparison.Ordinal))
        {
            var text = new StringBuilder();
            Append(text, root);
            hashes[id] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        }
    }
}

File.WriteAllText(args[1], "{\n  \"$comment\": \"SHA-256 of the definitions that PowerPoint 16.0 build 20625 saves, written by tools/SmartArtIdentity/DefinitionHashes.cs, the only program that opens them. MIT license.\",\n  \"hashes\": {\n"
    + string.Join(",\n", hashes.Select(static pair => $"    \"{pair.Key}\": \"{pair.Value}\"")) + "\n  }\n}\n");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{hashes.Count} definitions"));
return 0;

static void Append(StringBuilder text, XElement element)
{
    _ = text.Append('<').Append(element.Name.LocalName);
    foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "uniqueId").OrderBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal))
    {
        _ = text.Append(' ').Append(attribute.Name.LocalName).Append('=').Append(attribute.Value);
    }

    _ = text.Append('>');
    foreach (XNode node in element.Nodes())
    {
        if (node is XElement child && child.Name.LocalName is not ("title" or "desc" or "catLst"))
        {
            Append(text, child);
        }
        else if (node is XText value && !string.IsNullOrWhiteSpace(value.Value))
        {
            _ = text.Append(value.Value.Trim());
        }
    }

    _ = text.Append("</>");
}
