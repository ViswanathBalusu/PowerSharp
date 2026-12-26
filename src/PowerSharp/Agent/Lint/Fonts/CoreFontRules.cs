// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Themes;

namespace PowerSharp.AgentInterface.Lint.Fonts;

/// <summary>The rules about the fonts of a deck that need no font files (chapter 12 section 12.4, FR-LYT-456): PSL1203, PSL1204 and PSL1207.</summary>
internal static class CoreFontRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new RestrictedFontRule(), new ManyFontsRule(), new NotEmbeddedRule()]);

    // The fonts that text of the slides is in, the most used one first. Symbol fonts draw pictures, not text.
    private static List<(string Font, int Characters)> GetSlideFonts(Presentation presentation)
    {
        return
        [
            .. presentation.FontsForReading.GetUsedFonts()
                .Where(static font => font.Slot != FontSlot.Symbol && font.CharacterCount > 0 && font.Refs.Any(static reference => reference.Scope.Kind == RefScopeKind.Slide))
                .GroupBy(static font => font.Typeface, StringComparer.OrdinalIgnoreCase)
                .Select(static font => (Font: font.Key, Characters: font.Sum(static use => use.CharacterCount)))
                .OrderByDescending(static font => font.Characters).ThenBy(static font => font.Font, StringComparer.Ordinal),
        ];
    }

    /// <summary>PSL1203: an embedded font whose license does not let it be embedded.</summary>
    private sealed class RestrictedFontRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1203", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            foreach (EmbeddedFont font in context.Presentation.FontsForReading.EmbeddedFonts)
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                string? permission = ((IBlobSource?[])[font.Regular, font.Bold, font.Italic, font.BoldItalic])
                    .Select(static data => data is null ? null : EmbeddingRights.GetObstacle(data))
                    .FirstOrDefault(static obstacle => obstacle is not null);
                if (permission is not null)
                {
                    context.Report(
                        ElementRef.Deck,
                        "The permission of {font} is {permission}.",
                        [new LintValue("font", font.Typeface), new LintValue("permission", permission)],
                        [new RemoveEmbeddedFontOperation { Typeface = font.Typeface }]);
                }
            }
        }
    }

    /// <summary>PSL1204: more fonts than a deck needs.</summary>
    private sealed class ManyFontsRule : ILintRule
    {
        private const string Maximum = "maxFontFamilies";
        private const int MostNamed = 8;

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL1204", LintRuleTarget.Deck, [new LintThreshold(Maximum, 3, 1, 100, "The number of typefaces that slides may use.")]);

        public void Check(LintContext context)
        {
            int maximum = (int)context.GetThreshold(Maximum);
            List<(string Font, int Characters)> fonts = GetSlideFonts(context.Presentation);
            if (fonts.Count <= maximum)
            {
                return;
            }

            string names = string.Join(", ", fonts.Take(MostNamed).Select(static font => font.Font));
            context.Report(
                ElementRef.Deck,
                "The slides use {count} typefaces: {fonts}.",
                [new LintValue("count", fonts.Count), new LintValue("fonts", fonts.Count > MostNamed ? names + ", ..." : names)],
                [.. fonts.Skip(maximum).Select(font => Replace(context.Presentation, font.Font, fonts[0].Font))]);
        }

        private static ReplaceFontOperation Replace(Presentation presentation, string from, string to)
        {
            bool isThemeFont = presentation.Masters.Select(static master => master.GetEffectiveTheme().Fonts)
                .SelectMany(static fonts => (ThemeFontCollection[])[fonts.Major, fonts.Minor])
                .SelectMany(static set => (string[])[set.Latin.Typeface, set.EastAsian.Typeface, set.ComplexScript.Typeface])
                .Any(name => string.Equals(name, from, StringComparison.OrdinalIgnoreCase));
            return new ReplaceFontOperation { From = from, To = to, IncludeTheme = isThemeFont };
        }
    }

    /// <summary>PSL1207: a deck that says that its fonts are embedded, and a used font that is not.</summary>
    private sealed class NotEmbeddedRule : ILintRule
    {
        public LintRuleDescriptor Descriptor { get; } = new("PSL1207", LintRuleTarget.Deck);

        public void Check(LintContext context)
        {
            PresentationFonts fonts = context.Presentation.FontsForReading;
            if (!fonts.EmbedTrueTypeFonts)
            {
                return;
            }

            var embedded = fonts.EmbeddedFonts.Select(static font => font.Typeface).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach ((string font, int characters) in GetSlideFonts(context.Presentation))
            {
                if (!embedded.Contains(font))
                {
                    context.Report(
                        ElementRef.Deck,
                        "{font} draws {characters} characters and is not embedded.",
                        [new LintValue("font", font), new LintValue("characters", characters)],
                        [new EmbedFontOperation { Typeface = font }]);
                }
            }
        }
    }

    /// <summary>Reads the embedding permissions of a font (OS/2 <c>fsType</c>) without loading it.</summary>
    private static class EmbeddingRights
    {
        private const ushort Usage = 0x000F;
        private const ushort Restricted = 0x0002;
        private const ushort BitmapOnly = 0x0200;
        private const int EotHeader = 36;
        private const int MostTables = 256;

        /// <summary>Gets what forbids to embed the outlines of a font, or <see langword="null"/> when nothing does or the data does not tell.</summary>
        internal static string? GetObstacle(IBlobSource data)
        {
            using Stream stream = data.OpenRead();
            Span<byte> header = stackalloc byte[EotHeader];
            int length = stream.ReadAtLeast(header, EotHeader, throwOnEndOfStream: false);
            ushort? rights = length == EotHeader && header[34] == 0x4C && header[35] == 0x50
                ? BinaryPrimitives.ReadUInt16LittleEndian(header[32..])
                : ReadSfnt(data);
            return rights switch
            {
                null => null,
                { } value when (value & Usage) == Restricted => "restricted",
                { } value when (value & BitmapOnly) != 0 => "bitmapOnly",
                _ => null,
            };
        }

        private static ushort? ReadSfnt(IBlobSource data)
        {
            using Stream stream = data.OpenRead();
            Span<byte> header = stackalloc byte[12];
            if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length
                || BinaryPrimitives.ReadUInt32BigEndian(header) is not (0x00010000 or 0x4F54544F or 0x74727565))
            {
                return null;
            }

            int tables = Math.Min((int)BinaryPrimitives.ReadUInt16BigEndian(header[4..]), MostTables);
            Span<byte> record = stackalloc byte[16];
            long position = header.Length;
            for (int i = 0; i < tables; i++)
            {
                if (stream.ReadAtLeast(record, record.Length, throwOnEndOfStream: false) < record.Length)
                {
                    return null;
                }

                position += record.Length;
                if (!record[..4].SequenceEqual("OS/2"u8))
                {
                    continue;
                }

                // The tables follow the directory; fsType is at byte 8 of OS/2.
                long skip = BinaryPrimitives.ReadUInt32BigEndian(record[8..]) + 8L - position;
                return skip >= 0 && Skip(stream, skip) && stream.ReadAtLeast(record[..2], 2, throwOnEndOfStream: false) == 2
                    ? BinaryPrimitives.ReadUInt16BigEndian(record)
                    : null;
            }

            return null;
        }

        private static bool Skip(Stream stream, long count)
        {
            Span<byte> buffer = stackalloc byte[1024];
            while (count > 0)
            {
                int read = stream.Read(buffer[..(int)Math.Min(count, buffer.Length)]);
                if (read == 0)
                {
                    return false;
                }

                count -= read;
            }

            return true;
        }
    }
}
