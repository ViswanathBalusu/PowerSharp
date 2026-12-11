// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// Layers the fonts that a presentation embeds over the font index of a provider (chapter 12 section 6.4.1 step 5, FR-LYT-049): the
/// result lists the faces in the order in which ties are broken, and a face that both layers hold is listed once.
/// </summary>
/// <remarks>
/// <para>
/// By default the document fonts come first, then the memory fonts, the files and folders of the caller and the system fonts, the order
/// of the installed index. With <c>PreferInstalledOverDocument</c> the document fonts come last: a family that the installed index
/// has is resolved from it, and the embedded font is used only for families that it does not have.
/// </para>
/// <para>
/// Two faces are one face when their font data is the same (FR-LYT-046): the same face index and the same SHA-256 hash of the font data,
/// whatever they were registered as. The layer that comes first in the effective order keeps its entry. The hash of a font file costs
/// a read of the whole file, so only faces that agree in the face index, the size and the names are compared that way; faces that
/// differ in any of these cannot have the same data.
/// </para>
/// <para>This type changes neither index; it builds a new one that shares the entries.</para>
/// </remarks>
internal static class DocumentFontOverlay
{
    /// <summary>Layers a document index over an installed one.</summary>
    /// <param name="installed">The index of the base provider: memory fonts, files and folders of the caller, system fonts.</param>
    /// <param name="document">The index of the document fonts; every entry has the origin <see cref="FontIndexOrigin.Document"/>.</param>
    /// <param name="preferInstalledOverDocument">Whether faces of <paramref name="installed"/> win over faces of <paramref name="document"/>.</param>
    /// <returns>The index of both, without duplicate faces; <paramref name="installed"/> itself when <paramref name="document"/> has no face.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="installed"/> or <paramref name="document"/> is <see langword="null"/>.</exception>
    internal static FontIndex Layer(FontIndex installed, FontIndex document, bool preferInstalledOverDocument)
    {
        ArgumentNullException.ThrowIfNull(installed);
        ArgumentNullException.ThrowIfNull(document);
        if (document.Count == 0)
        {
            return installed;
        }

        // The document layer is small: look the installed faces up in it by what is cheap to compare.
        var byShape = new Dictionary<(long Size, int FaceIndex), List<FontIndexEntry>>();
        foreach (FontIndexEntry entry in document.Entries)
        {
            (long, int) key = (entry.FileSize, entry.FaceIndex);
            if (!byShape.TryGetValue(key, out List<FontIndexEntry>? list))
            {
                list = [];
                byShape.Add(key, list);
            }

            list.Add(entry);
        }

        var duplicates = new HashSet<FontIndexEntry>(ReferenceEqualityComparer.Instance);
        foreach (FontIndexEntry entry in installed.Entries)
        {
            if (!byShape.TryGetValue((entry.FileSize, entry.FaceIndex), out List<FontIndexEntry>? candidates))
            {
                continue;
            }

            foreach (FontIndexEntry candidate in candidates)
            {
                if (SameFace(entry, candidate))
                {
                    // The one that comes later in the effective order is the duplicate.
                    duplicates.Add(preferInstalledOverDocument ? candidate : entry);
                }
            }
        }

        var merged = new List<FontIndexEntry>(installed.Count + document.Count);
        if (!preferInstalledOverDocument)
        {
            AddAll(merged, document.Entries, duplicates);
        }

        AddAll(merged, installed.Entries, duplicates);
        if (preferInstalledOverDocument)
        {
            AddAll(merged, document.Entries, duplicates);
        }

        return new FontIndex([.. merged]);
    }

    private static void AddAll(List<FontIndexEntry> target, IReadOnlyList<FontIndexEntry> source, HashSet<FontIndexEntry> skipped)
    {
        foreach (FontIndexEntry entry in source)
        {
            if (!skipped.Contains(entry))
            {
                target.Add(entry);
            }
        }
    }

    private static bool SameFace(FontIndexEntry left, FontIndexEntry right)
    {
        if (!string.Equals(left.FullName, right.FullName, StringComparison.Ordinal)
            || !string.Equals(left.PostScriptName, right.PostScriptName, StringComparison.Ordinal)
            || !string.Equals(left.FamilyName, right.FamilyName, StringComparison.Ordinal))
        {
            return false;
        }

        FontFace? leftFace = left.OpenFace();
        FontFace? rightFace = right.OpenFace();
        return leftFace is not null && rightFace is not null && leftFace.Id == rightFace.Id;
    }
}
