// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// Makes the files of a deck out of its PPTX package (spec 40 FR-ENH-020 to FR-ENH-022). Every part of the package is in exactly one file, so nothing has to be known about a part to keep it.
/// </summary>
internal sealed class DeckCodeWriter
{
    // Text above this goes to the media, which are no JSON.
    private const int MaxText = 16 << 20;

    private const string DocumentRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XName s_id = XName.Get("id", DocumentRelationships);
    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly OpcPackage _package;
    private readonly OpcPart _root;
    private readonly List<Page> _pages = [];
    private readonly Dictionary<PartName, string> _keys = [];
    private readonly HashSet<PartName> _shared = [];
    private readonly Dictionary<PartName, string> _written = [];
    private readonly SortedDictionary<string, string> _names = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, ReadOnlyMemory<byte>> _media = new(StringComparer.Ordinal);

    private DeckCodeWriter(OpcPackage package)
    {
        _package = package;
        _root = Follow(package.Relationships, "officeDocument").FirstOrDefault() ?? throw new InvalidOperationException("The saved deck has no main part.");
    }

    /// <summary>Makes the files. The deck stays as it is. The files are plain text also when the deck has a password: who has it open can read all of it.</summary>
    public static DeckCode Write(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.WritePlainPackage(stream, FormatOf(presentation));
        stream.Position = 0;
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var package = OpcPackage.Open(stream, new PackageReadOptions(), scope);
        return new DeckCodeWriter(package).Write();
    }

    // The variant of the PPTX family that the deck came from, as long as it can hold the macros.
    private static DocumentFormat FormatOf(Presentation presentation)
    {
        return presentation.SourceFormat switch
        {
            DocumentFormat.Pptm or DocumentFormat.Potm or DocumentFormat.Ppsm => presentation.SourceFormat.Value,
            _ when presentation.VbaProject is not null => DocumentFormat.Pptm,
            DocumentFormat.Potx or DocumentFormat.Ppsx => presentation.SourceFormat.Value,
            _ => DocumentFormat.Pptx,
        };
    }


    private DeckCode Write()
    {
        XElement root = Load(_root);
        ListPages(root);
        FindShared();

        var pages = new SortedDictionary<string, PageDocumentContract>(StringComparer.Ordinal);
        foreach (Page page in _pages)
        {
            pages.Add(page.Path, Write(page));
        }

        // The parts of the deck come last, so that a part of a page is with the page.
        var shared = new SortedDictionary<string, PartContract>(StringComparer.Ordinal);
        SortedDictionary<string, string> namespaces = MarkupText.Namespaces(root);
        IReadOnlyList<RelationshipContract>? relationships = Write(_root.Relationships, "deck");
        IReadOnlyList<RelationshipContract>? package = Write(_package.Relationships, "package");
        foreach (OpcPart part in _package.Parts.Where(part => _shared.Contains(part.Name)).OrderBy(static part => part.Name.Value, StringComparer.Ordinal))
        {
            shared.Add(NameOf(part), Write(part, "shared/" + NameOf(part)));
        }

        _names["deck"] = NameOf(_root);
        var deck = new DeckDocumentContract
        {
            SchemaVersion = DeckCode.SchemaVersion,
            ContentType = _root.ContentType,
            Namespaces = namespaces,
            Markup = MarkupText.Write(root, namespaces),
            Relationships = relationships,
            PackageRelationships = package,
            Shared = shared.Count == 0 ? null : shared,
            PartNames = _names,
        };
        DeckMarkup.Take(deck, root);
        return new DeckCode { Deck = deck, Pages = pages, Media = _media };
    }

    private void ListPages(XElement root)
    {
        OpcPart[] masters = [.. List(root, _root, "sldMasterId", CodePageKind.Master, 0)];
        int layouts = 0;
        foreach (OpcPart master in masters)
        {
            layouts += List(Load(master), master, "sldLayoutId", CodePageKind.Layout, layouts).Count;
        }

        _ = List(root, _root, "sldId", CodePageKind.Slide, 0);

        // Themes have no IDs, so they are counted: those of the masters first.
        OpcPart[] themes =
        [
            .. masters.SelectMany(master => Follow(master.Relationships, "theme"))
                .Concat(_package.Parts.Where(static part => part.ContentType == "application/vnd.openxmlformats-officedocument.theme+xml").OrderBy(static part => part.Name.Value, StringComparer.Ordinal))
                .DistinctBy(static part => part.Name),
        ];
        for (int i = 0; i < themes.Length; i++)
        {
            Add(themes[i], CodePageKind.Theme, i, (uint)i + 1);
        }
    }

    private List<OpcPart> List(XElement root, OpcPart owner, string element, CodePageKind kind, int first)
    {
        var parts = new List<OpcPart>();
        foreach (XElement entry in root.Descendants(s_p + element))
        {
            if (entry.Attribute(s_id)?.Value is { } relationship && uint.TryParse(entry.Attribute("id")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                && owner.Relationships.GetById(relationship) is { } target && PartOf(target) is { } part && !_keys.ContainsKey(part.Name))
            {
                Add(part, kind, first + parts.Count, id);
                parts.Add(part);
            }
        }

        return parts;
    }

    private void Add(OpcPart part, CodePageKind kind, int index, uint id)
    {
        string key = DeckCode.KeyOf(kind, id);
        _keys.Add(part.Name, key);
        _names[key] = NameOf(part);
        _pages.Add(new Page(part, kind, id, key, DeckCode.PathOf(kind, index, id)));
    }

    // A part with text that several files lead to, or none, is in the file of the deck. Media are named in every file that uses them.
    private void FindShared()
    {
        var owners = new Dictionary<PartName, string>();
        foreach (Page page in _pages)
        {
            Visit(page.Part.Relationships, page.Key, []);
        }

        var open = new HashSet<PartName>();
        Visit(_root.Relationships, "deck", open);
        Visit(_package.Relationships, "deck", open);
        foreach (OpcPart part in _package.Parts.Where(part => part.Name != _root.Name && !_keys.ContainsKey(part.Name) && !owners.ContainsKey(part.Name)))
        {
            _ = _shared.Add(part.Name);
        }

        void Visit(RelationshipCollection relationships, string owner, HashSet<PartName> seen)
        {
            foreach (OpcPart part in relationships.Select(PartOf).OfType<OpcPart>())
            {
                if (part.Name == _root.Name || _keys.ContainsKey(part.Name) || !seen.Add(part.Name))
                {
                    continue;
                }

                if (!owners.TryAdd(part.Name, owner) && owners[part.Name] != owner && (IsText(part) || part.Relationships.Count > 0))
                {
                    _ = _shared.Add(part.Name);
                }

                Visit(part.Relationships, owner, seen);
            }
        }
    }

    private PageDocumentContract Write(Page page)
    {
        XElement root = Load(page.Part);
        SortedDictionary<string, string> namespaces = MarkupText.Namespaces(root);
        var document = new PageDocumentContract
        {
            SchemaVersion = DeckCode.SchemaVersion,
            Kind = page.Kind,
            Id = page.Id,
            ContentType = page.Part.ContentType == PageMarkup.ContentTypeOf(page.Kind) ? null : page.Part.ContentType,
            Namespaces = namespaces,
            Markup = string.Empty,
            Relationships = Write(page.Part.Relationships, page.Key),
        };
        PageMarkup.Take(document, root);
        return document;
    }

    private RelationshipContract[]? Write(RelationshipCollection relationships, string prefix)
    {
        return relationships.Count == 0 ? null : [.. relationships.OrderBy(static relationship => relationship.Id, StringComparer.Ordinal).Select(relationship => Write(relationship, prefix))];
    }

    private RelationshipContract Write(Relationship relationship, string prefix)
    {
        var written = new RelationshipContract { Id = relationship.Id, Type = relationship.OriginalType ?? relationship.Type };
        if (relationship.TargetMode == TargetMode.External)
        {
            written.External = relationship.Target;
            return written;
        }

        if (PartOf(relationship) is not { } part)
        {
            // It leads to nothing in the package.
            written.Target = relationship.Target;
            return written;
        }

        string key = prefix + "/" + relationship.Id;
        written.Fragment = relationship.Fragment;
        if (part.Name == _root.Name)
        {
            written.Page = "deck";
        }
        else if (_keys.TryGetValue(part.Name, out string? page))
        {
            written.Page = page;
        }
        else if (_shared.Contains(part.Name))
        {
            written.Shared = NameOf(part);
        }
        else if (_written.TryGetValue(part.Name, out string? same) && (IsText(part) || part.Relationships.Count > 0))
        {
            written.Same = same;
        }
        else
        {
            _written[part.Name] = key;
            _names[key] = NameOf(part);
            written.Part = Write(part, key);
        }

        return written;
    }

    private PartContract Write(OpcPart part, string key)
    {
        byte[] bytes = Read(part);
        string? text = IsText(part) && bytes.Length <= MaxText && Decode(bytes) is { } decoded ? IsOffice(part) ? MarkupText.Normalize(decoded) : decoded : null;
        string? media = null;
        if (text is null)
        {
            string extension = part.Name.Extension.TrimStart('.').ToLowerInvariant();
            media = Convert.ToHexStringLower(SHA256.HashData(bytes)) + "." + (extension.Length is > 0 and <= 8 && extension.All(char.IsAsciiLetterOrDigit) ? extension : "bin");
            _media[media] = bytes;
        }

        return new PartContract { ContentType = part.ContentType, Text = text, Media = media, Relationships = Write(part.Relationships, key) };
    }

    // Only what comes back as the same bytes is text.
    private static string? Decode(byte[] bytes)
    {
        try
        {
            string text = s_utf8.GetString(bytes);
            return s_utf8.GetBytes(text).AsSpan().SequenceEqual(bytes) ? text : null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    // A picture or data of somebody else keeps its bytes.
    private static bool IsOffice(OpcPart part)
    {
        return part.ContentType.StartsWith("application/vnd.openxmlformats-", StringComparison.OrdinalIgnoreCase) || part.ContentType.StartsWith("application/vnd.ms-", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsText(OpcPart part)
    {
        return part.ContentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase);
    }

    private static string NameOf(OpcPart part)
    {
        return part.Name.Value[1..];
    }

    private static byte[] Read(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static XElement Load(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        return MarkupText.Load(stream);
    }

    private IEnumerable<OpcPart> Follow(RelationshipCollection relationships, string type)
    {
        return relationships.Where(relationship => relationship.Type.EndsWith("/" + type, StringComparison.Ordinal)).Select(PartOf).OfType<OpcPart>();
    }

    private OpcPart? PartOf(Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } name ? _package.GetPart(name) : null;
    }

    private sealed record Page(OpcPart Part, CodePageKind Kind, uint Id, string Key, string Path);
}
