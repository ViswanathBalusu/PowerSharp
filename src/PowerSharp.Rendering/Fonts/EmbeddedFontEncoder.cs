// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Fonts;

/// <summary>Makes the entries of fonts that are embedded in a presentation (spec 12 section 6.18.6): each style as an uncompressed EOT file with the glyphs that are needed.</summary>
internal static class EmbeddedFontEncoder
{
    private const byte SymbolCharset = 2;

    /// <summary>Makes the data of an entry.</summary>
    /// <param name="presentation">The presentation, whose blob store gets the data.</param>
    /// <param name="font">The font of the entry.</param>
    /// <param name="faces">The whole fonts in the order regular, bold, italic, bold italic; at least one is there and none forbids embedding.</param>
    /// <param name="characters">The characters that the font needs, or <see langword="null"/> for all it has.</param>
    /// <param name="reporter">Receives what goes wrong with the font.</param>
    internal static EmbeddedFont Encode(Presentation presentation, TextFont font, IReadOnlyList<FontFace?> faces, IReadOnlySet<int>? characters, DiagnosticsReporter reporter)
    {
        var data = new IBlobSource?[DocumentFontLoader.StyleCount];
        var originals = new IBlobSource?[DocumentFontLoader.StyleCount];
        for (int style = 0; style < data.Length; style++)
        {
            if (faces[style] is not { } face)
            {
                continue;
            }

            ReadOnlyMemory<byte> program = face.GetFontProgram();
            originals[style] = Store(presentation, program.Span);
            data[style] = Store(presentation, Encode(face, program, characters, reporter));
        }

        return new EmbeddedFont(font, data[0], data[1], data[2], data[3]) { Originals = originals, Characters = characters };
    }

    /// <summary>Puts the styles of an entry into another one of the same typeface, whose other styles stay.</summary>
    internal static EmbeddedFont Merge(EmbeddedFont known, EmbeddedFont added)
    {
        var data = new IBlobSource?[DocumentFontLoader.StyleCount];
        var originals = new IBlobSource?[DocumentFontLoader.StyleCount];
        string?[] ids = new string?[DocumentFontLoader.StyleCount];
        string?[] names = new string?[DocumentFontLoader.StyleCount];
        for (int style = 0; style < data.Length; style++)
        {
            bool isNew = added.GetData(style) is not null;
            data[style] = isNew ? added.GetData(style) : known.GetData(style);
            originals[style] = isNew ? added.Originals[style] : style < known.Originals.Length ? known.Originals[style] : null;
            ids[style] = isNew ? null : known.GetRelationshipId(style);
            names[style] = isNew || style >= known.PartNames.Length ? null : known.PartNames[style];
        }

        return new EmbeddedFont(added.Font, data[0], data[1], data[2], data[3]) { Originals = originals, Characters = added.Characters, RelationshipIds = ids, PartNames = names };
    }

    /// <summary>Gets the whole fonts of an entry that was made here.</summary>
    internal static FontFace?[] LoadOriginals(EmbeddedFont font)
    {
        var faces = new FontFace?[DocumentFontLoader.StyleCount];
        for (int style = 0; style < font.Originals.Length; style++)
        {
            faces[style] = font.Originals[style] is { } original && FontFace.Load(DocumentFontLoader.ReadAll(original)) is [var face, ..] ? face : null;
        }

        return faces;
    }

    /// <summary>Gets the characters of a typeface that a subset has to have: those of the text, and always the space.</summary>
    internal static ImmutableSortedSet<int> GetCharacters(IReadOnlyDictionary<string, SortedSet<int>> used, string typeface)
    {
        IReadOnlyCollection<int> characters = used.TryGetValue(typeface, out SortedSet<int>? found) ? found : [];
        ImmutableSortedSet<int>.Builder all = ImmutableSortedSet.CreateBuilder<int>();
        all.UnionWith(characters);
        _ = all.Add(' ');

        // Text from right to left shows the other one of a pair.
        foreach (int character in characters)
        {
            int pair = "()[]{}<>\u00AB\u00BB\u2039\u203A".IndexOf((char)character, StringComparison.Ordinal);
            if (character <= char.MaxValue && pair >= 0)
            {
                _ = all.Add("()[]{}<>\u00AB\u00BB\u2039\u203A"[pair ^ 1]);
            }
        }

        return all.ToImmutable();
    }

    /// <summary>Describes a face for <c>p:font</c>: its PANOSE classification, its pitch and family, and whether it is a symbol font.</summary>
    internal static TextFont Describe(string typeface, FontFace face)
    {
        ReadOnlySpan<byte> os2 = face.GetTable(OpenTypeTag.Create("OS/2")).Span;
        ReadOnlySpan<byte> panose = os2.Length >= 42 ? os2.Slice(32, 10) : default;
        ReadOnlySpan<byte> post = face.GetTable(OpenTypeTag.Create("post")).Span;
        bool isFixed = post.Length >= 16 && BinaryPrimitives.ReadUInt32BigEndian(post[12..]) != 0;

        // The values of LOGFONT.lfPitchAndFamily: 1 fixed and 2 variable pitch; 0x10 roman, 0x20 swiss, 0x30 modern, 0x40 script, 0x50 decorative.
        int family = panose.IsEmpty ? 0 : panose[0] switch
        {
            _ when isFixed => 0x30,
            2 => panose[1] switch { >= 2 and <= 10 => 0x10, >= 11 and <= 15 => 0x20, _ => 0 },
            3 => 0x40,
            4 => 0x50,
            _ => 0,
        };
        bool isClassified = panose.ContainsAnyExcept((byte)0);
        return new TextFont(typeface, isClassified ? Convert.ToHexString(panose) : null, (byte)(family | (isFixed ? 1 : 2)), face.IsSymbolFont ? SymbolCharset : (byte)0);
    }

    private static byte[] Encode(FontFace face, ReadOnlyMemory<byte> program, IReadOnlySet<int>? characters, DiagnosticsReporter reporter)
    {
        // CFF2 outlines and fonts of pictures cannot be subset, and fsType can forbid it.
        if (characters is null
            || face.OutlineFormat is not (FontOutlineFormat.TrueType or FontOutlineFormat.Cff)
            || EmbeddingPolicy.Decide(face.EmbeddingPermissions, EmbeddingTarget.Pptx).Action == EmbeddingAction.EmbedFull)
        {
            return EotCodec.Encode(program.Span);
        }

        FontSubset subset = EmbeddingPolicy.Embed(face, new SubsetRequest(characters, KeepHinting: true), EmbeddingTarget.Pptx, reporter)
            ?? throw new InvalidOperationException("A font that forbids embedding came to the encoder.");
        return EotCodec.Encode(subset.FontProgram.Span, new EotEncodeOptions { IsSubset = true });
    }

    private static IBlobSource Store(Presentation presentation, ReadOnlySpan<byte> data)
    {
        return presentation.Blobs.Get(presentation.Blobs.Add(data));
    }
}
