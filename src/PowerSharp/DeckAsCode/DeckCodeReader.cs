// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.DeckAsCode;

/// <summary>Makes a PPTX package of the files of a deck and loads it (spec 40 FR-ENH-021). The files have passed the schema.</summary>
internal sealed class DeckCodeReader
{
    private static readonly string[] s_names = ["ppt/slides/slide", "ppt/slideLayouts/slideLayout", "ppt/slideMasters/slideMaster", "ppt/theme/theme"];

    private readonly DeckCode _code;
    private readonly OpcPackage _package = OpcPackage.Create();
    private readonly Dictionary<string, PartName> _parts = new(StringComparer.Ordinal);
    private readonly Dictionary<PartName, (string ContentType, byte[] Bytes)> _content = [];
    private readonly List<(RelationshipCollection To, IReadOnlyList<RelationshipContract> From, string Key, string File, string Pointer)> _open = [];

    private DeckCodeReader(DeckCode code)
    {
        _code = code;
    }

    /// <summary>Makes the deck.</summary>
    /// <exception cref="DeckAsCodeException">The files do not fit together.</exception>
    public static Presentation Read(DeckCode code)
    {
        var reader = new DeckCodeReader(code);
        using (reader._package)
        {
            return Presentation.Load(reader.Build());
        }
    }

    private byte[] Build()
    {
        CheckPages();
        DeckDocumentContract deck = _code.Deck;
        OpcPart root = AddPart("deck", deck.ContentType, PageMarkup.At(DeckCode.DeckFile, string.Empty, () => Bytes(DeckMarkup.Build(deck))), "ppt/presentation", ".xml", DeckCode.DeckFile, string.Empty);
        foreach ((string path, PageDocumentContract page) in _code.Pages)
        {
            OpcPart part = AddPart(
                DeckCode.KeyOf(page.Kind, page.Id), page.ContentType ?? PageMarkup.ContentTypeOf(page.Kind), PageMarkup.At(path, string.Empty, () => Bytes(PageMarkup.Build(page, path))), s_names[(int)page.Kind], ".xml", path, string.Empty);
            AddRelationships(part.Relationships, page.Relationships, DeckCode.KeyOf(page.Kind, page.Id), path, "/relationships");
        }

        // What a page has is known before the deck, so that a name of the deck can lead there.
        AddRelationships(root.Relationships, deck.Relationships, "deck", DeckCode.DeckFile, "/relationships");
        AddRelationships(_package.Relationships, deck.PackageRelationships, "package", DeckCode.DeckFile, "/packageRelationships");
        foreach ((string name, PartContract part) in deck.Shared ?? new Dictionary<string, PartContract>())
        {
            string pointer = "/shared/" + Escape(name);
            if (!PartName.TryParse("/" + name, out PartName parsed, out _))
            {
                throw DeckAsCodeException.Create(DeckCode.DeckFile, pointer, "It is not the name of a part.");
            }

            AddPart(part, "shared/" + name, parsed, DeckCode.DeckFile, pointer);
        }

        foreach ((RelationshipCollection to, IReadOnlyList<RelationshipContract> from, string key, string file, string pointer) in _open)
        {
            for (int i = 0; i < from.Count; i++)
            {
                RelationshipContract relationship = from[i];
                _ = PageMarkup.At(file, pointer + "/" + Number(i), () => Connect(to, relationship, key, file, pointer + "/" + Number(i)));
            }
        }

        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return PageMarkup.At(null, string.Empty, () =>
        {
            _package.Save(output, new PackageWriteOptions(), null, scope);
            return output.ToArray();
        });
    }

    // A page file says itself what it is, and the deck has to know every slide.
    private void CheckPages()
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string path, PageDocumentContract page) in _code.Pages)
        {
            string name = path[(path.IndexOf('/', StringComparison.Ordinal) + 1)..^".json".Length];
            if (!path.StartsWith(DeckCode.PageFolders[(int)page.Kind] + "/", StringComparison.Ordinal))
            {
                throw DeckAsCodeException.Create(path, "/kind", "A file of this kind belongs into the folder " + DeckCode.PageFolders[(int)page.Kind] + ".");
            }

            if (name[(name.IndexOf('-', StringComparison.Ordinal) + 1)..] != page.Id.ToString(CultureInfo.InvariantCulture))
            {
                throw DeckAsCodeException.Create(path, "/id", "The ID differs from the one in the name of the file.");
            }

            if (!keys.Add(DeckCode.KeyOf(page.Kind, page.Id)))
            {
                throw DeckAsCodeException.Create(path, "/id", "Another file has the same ID.");
            }

            if (page.Kind == CodePageKind.Slide && _code.Deck.Slides is { } slides && !slides.Contains(page.Id))
            {
                throw DeckAsCodeException.Create(path, "/id", "The member 'slides' of deck.json does not list the slide.");
            }
        }
    }

    private void AddRelationships(RelationshipCollection to, IReadOnlyList<RelationshipContract>? from, string key, string file, string pointer)
    {
        if (from is null)
        {
            return;
        }

        _open.Add((to, from, key, file, pointer));
        for (int i = 0; i < from.Count; i++)
        {
            if (from[i].Part is { } part)
            {
                AddPart(part, key + "/" + from[i].Id, null, file, pointer + "/" + Number(i) + "/part");
            }
        }
    }

    private void AddPart(PartContract part, string key, PartName? name, string file, string pointer)
    {
        if (part.Text is null == part.Media is null)
        {
            throw DeckAsCodeException.Create(file, pointer, "A part has either the member 'text' or the member 'media'.");
        }

        byte[] bytes;
        if (part.Text is { } text)
        {
            bytes = Encoding.UTF8.GetBytes(text);
        }
        else if (_code.Media.TryGetValue(part.Media!, out ReadOnlyMemory<byte> media))
        {
            bytes = media.ToArray();
        }
        else
        {
            throw DeckAsCodeException.Create(file, pointer + "/media", "There is no media file '" + MessageText.Sanitize(part.Media!) + "'.");
        }

        OpcPart added = name is { } known
            ? AddPart(known, part.ContentType, bytes, key, file, pointer)
            : AddPart(key, part.ContentType, bytes, part.Text is null ? "ppt/media/media" : "ppt/parts/part", part.Media is { } from ? from[from.IndexOf('.', StringComparison.Ordinal)..] : ".xml", file, pointer);
        AddRelationships(added.Relationships, part.Relationships, key, file, pointer + "/relationships");
    }

    private OpcPart AddPart(string key, string contentType, byte[] bytes, string prefix, string extension, string file, string pointer)
    {
        if (_code.Deck.PartNames is { } names && names.TryGetValue(key, out string? given))
        {
            return PartName.TryParse("/" + given, out PartName parsed, out _)
                ? AddPart(parsed, contentType, bytes, key, file, pointer)
                : throw DeckAsCodeException.Create(DeckCode.DeckFile, "/partNames/" + Escape(key), "It is not the name of a part.");
        }

        // A file that was written by hand has no name there.
        for (int i = 1; ; i++)
        {
            string value = "/" + prefix + (prefix.EndsWith("presentation", StringComparison.Ordinal) ? string.Empty : Number(i)) + extension;
            var name = PartName.Parse(value);
            if (!_content.ContainsKey(name) && !(_code.Deck.PartNames?.Values.Contains(value[1..], StringComparer.OrdinalIgnoreCase) ?? false))
            {
                return AddPart(name, contentType, bytes, key, file, pointer);
            }
        }
    }

    private OpcPart AddPart(PartName name, string contentType, byte[] bytes, string key, string file, string pointer)
    {
        if (!_parts.TryAdd(key, name))
        {
            throw DeckAsCodeException.Create(file, pointer, "There are two parts '" + MessageText.Sanitize(key) + "'.");
        }

        if (_content.TryGetValue(name, out (string ContentType, byte[] Bytes) known))
        {
            // Two pages with the same picture name one part.
            return known.ContentType == contentType && known.Bytes.AsSpan().SequenceEqual(bytes)
                ? _package.GetPart(name)!
                : throw DeckAsCodeException.Create(file, pointer, "Another part with other content has the name '" + MessageText.Sanitize(name.Value) + "'.");
        }

        OpcPart part = PageMarkup.At(file, pointer, () => _package.AddPart(name, System.Xml.XmlConvert.VerifyXmlChars(contentType)));
        using (Stream stream = part.OpenWrite())
        {
            stream.Write(bytes);
        }

        _content.Add(name, (contentType, bytes));
        return part;
    }

    private bool Connect(RelationshipCollection to, RelationshipContract from, string key, string file, string pointer)
    {
        if (to.GetById(from.Id) is not null)
        {
            throw DeckAsCodeException.Create(file, pointer + "/id", "Another relationship has the same ID.");
        }

        foreach (string? text in new[] { from.Id, from.Type, from.External, from.Target, from.Fragment })
        {
            _ = System.Xml.XmlConvert.VerifyXmlChars(text ?? string.Empty);
        }

        int members = new object?[] { from.Page, from.Shared, from.Same, from.External, from.Target, from.Part }.Count(static member => member is not null);
        if (members != 1)
        {
            throw DeckAsCodeException.Create(file, pointer, "A relationship has one of the members 'page', 'shared', 'same', 'external', 'target' and 'part'.");
        }

        if (from.External is { } external)
        {
            _ = to.Add(from.Type, external, TargetMode.External, from.Id);
            return true;
        }

        if (from.Target is { } nothing)
        {
            _ = to.Add(from.Type, nothing, TargetMode.Internal, from.Id);
            return true;
        }

        (string member, string target) = from switch
        {
            { Page: { } page } => ("/page", page),
            { Shared: { } shared } => ("/shared", "shared/" + shared),
            { Same: { } same } => ("/same", same),
            _ => ("/part", key + "/" + from.Id),
        };
        if (!_parts.TryGetValue(target, out PartName name))
        {
            throw DeckAsCodeException.Create(file, pointer + member, "There is no '" + MessageText.Sanitize(target) + "'.");
        }

        _ = from.Fragment is { } fragment
            ? to.Add(from.Type, name.Value + "#" + fragment, TargetMode.Internal, from.Id)
            : to.AddInternal(from.Type, name, from.Id);
        return true;
    }

    private static byte[] Bytes(XElement root)
    {
        using var stream = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(stream, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), Indent = false, NewLineHandling = System.Xml.NewLineHandling.Entitize }))
        {
            new XDocument(new XDeclaration("1.0", "UTF-8", "yes"), root).Save(writer);
        }

        return stream.ToArray();
    }

    private static string Escape(string token)
    {
        return token.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
