// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>One operation of the PPTX mutator on a package.</summary>
/// <param name="package">The package, changed in place.</param>
/// <param name="context">The random generator, the length limit and the dictionary.</param>
/// <returns><see langword="true"/> when the operation changed the package; <see langword="false"/> when the package has nothing it applies to.</returns>
internal delegate bool PptxOperation(PptxPackage package, MutationContext context);

/// <summary>
/// The operations of the PPTX mutator on the ZIP entries of a package (T21.18.01): which parts exist, under which names, in which order, and what
/// one part holds in place of another. They keep the archive itself readable; damage to the ZIP structure is the job of <see cref="ZipMutator"/>.
/// </summary>
internal static class PptxEntryOperations
{
    /// <summary>Takes an entry out of the archive.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an entry was removed.</returns>
    public static bool RemovePart(PptxPackage package, MutationContext context)
    {
        if (package.Entries.Count < 2)
        {
            return false;
        }

        int index = context.Random.Next(package.Entries.Count);
        ZipEntryModel removed = package.Entries[index];
        package.Entries.RemoveAt(index);
        foreach (ZipEntryModel other in package.Entries.Where(entry => entry.OffsetFrom == removed))
        {
            other.OffsetFrom = null;
            other.HasLocal = true;
            other.LocalSlot = removed.LocalSlot;
        }

        return true;
    }

    /// <summary>Adds a copy of an entry, under its own name, under the same name or under a changed one.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an entry was added.</returns>
    public static bool DuplicatePart(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.Pick(random);
        if (entry is null)
        {
            return false;
        }

        ZipEntryModel copy = entry.Clone();
        switch (random.Next(3))
        {
            case 0:
                break;
            case 1:
                PptxPackage.Rename(copy, DamagedName(PptxPackage.NameOf(entry), random));
                break;
            default:
                PptxPackage.Rename(copy, PptxCatalog.PartNames[random.Next(PptxCatalog.PartNames.Count)]);
                break;
        }

        package.Insert(copy, random);
        return true;
    }

    /// <summary>Renames an entry to a name that a part name rule (ECMA-376 part 2) allows or forbids in a small way.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an entry was renamed.</returns>
    public static bool RenamePart(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = package.Pick(context.Random);
        if (entry is null)
        {
            return false;
        }

        PptxPackage.Rename(entry, DamagedName(PptxPackage.NameOf(entry), context.Random));
        return true;
    }

    /// <summary>Gives two entries each other's names, so that the content of a part is where the package says another one is.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when two entries swapped their names.</returns>
    public static bool SwapPartNames(PptxPackage package, MutationContext context)
    {
        List<ZipEntryModel> candidates = package.Readable();
        if (candidates.Count < 2)
        {
            return false;
        }

        int first = context.Random.Next(candidates.Count);
        int second = (first + 1 + context.Random.Next(candidates.Count - 1)) % candidates.Count;
        string name = PptxPackage.NameOf(candidates[first]);
        PptxPackage.Rename(candidates[first], PptxPackage.NameOf(candidates[second]));
        PptxPackage.Rename(candidates[second], name);
        return true;
    }

    /// <summary>Changes the order of the entries: the content types and the relationships move away from the front, or two entries trade places.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when the order changed.</returns>
    public static bool ReorderParts(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<ZipEntryModel> entries = package.Entries;
        if (entries.Count < 2)
        {
            return false;
        }

        if (random.OneIn(2))
        {
            ZipEntryModel? first = package.Find(PptxPackage.ContentTypesName) ?? package.Pick(random, static name => PptxPackage.IsRelationships(name));
            if (first is not null)
            {
                int slotOfLast = entries.Max(static entry => entry.LocalSlot);
                _ = entries.Remove(first);
                entries.Add(first);
                foreach (ZipEntryModel other in entries.Where(other => other != first && other.LocalSlot > first.LocalSlot))
                {
                    other.LocalSlot--;
                }

                first.LocalSlot = slotOfLast;
                return true;
            }
        }

        int left = random.Next(entries.Count);
        int right = (left + 1 + random.Next(entries.Count - 1)) % entries.Count;
        (entries[left], entries[right]) = (entries[right], entries[left]);
        (entries[left].LocalSlot, entries[right].LocalSlot) = (entries[right].LocalSlot, entries[left].LocalSlot);
        return true;
    }

    /// <summary>Adds a part that no relationship leads to, with XML of another part, a picture header or noise as its content.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part was added.</returns>
    public static bool AddOrphanPart(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        string name = PptxCatalog.PartNames[random.Next(PptxCatalog.PartNames.Count)];
        byte[]? content = null;
        if (!random.OneIn(3))
        {
            ZipEntryModel? source = package.PickXmlPart(random);
            content = source is null ? null : PptxPackage.ContentOf(source);
        }

        if (content is null)
        {
            if (random.OneIn(2))
            {
                content = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. new byte[random.Next(24)]];
            }
            else
            {
                content = new byte[random.Next(48)];
                random.NextBytes(content);
            }
        }

        if (content.Length > package.Budget(context))
        {
            return false;
        }

        package.Insert(PptxPackage.Create(name, content), random);
        return true;
    }

    /// <summary>Puts the content of one XML part into another, so that a slide is where a layout is expected, and a master where the presentation is.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part took the content of another.</returns>
    public static bool CopyContentAcross(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<ZipEntryModel> parts = package.Readable(PptxPackage.IsXmlPart);
        if (parts.Count < 2)
        {
            return false;
        }

        ZipEntryModel target = parts[random.Next(parts.Count)];
        ZipEntryModel source = parts[random.Next(parts.Count)];
        byte[]? content = ReferenceEquals(source, target) ? null : PptxPackage.ContentOf(source);
        if (content is null || content.Length > package.Budget(context) + target.LocalUncompressedSize)
        {
            return false;
        }

        PptxPackage.SetContent(target, content);
        return true;
    }

    /// <summary>Changes the bytes of a part with one of the generic mutators.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool GarblePart(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = random.OneIn(2) ? package.PickXmlPart(random) : package.Pick(random);
        byte[]? content = entry is null ? null : PptxPackage.ContentOf(entry);
        if (entry is null || content is null)
        {
            return false;
        }

        byte[] changed = ByteMutators.All[random.Next(ByteMutators.All.Count)].Mutate(content, context);
        PptxPackage.SetContent(entry, changed);
        return true;
    }

    /// <summary>Cuts the content of a part at a random length.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part was cut.</returns>
    public static bool TruncatePart(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = context.Random.OneIn(4) ? package.Pick(context.Random) : package.PickXmlPart(context.Random);
        byte[]? content = entry is null ? null : PptxPackage.ContentOf(entry);
        if (entry is null || content is null || content.Length == 0)
        {
            return false;
        }

        PptxPackage.SetContent(entry, content[..context.Random.Next(content.Length)]);
        return true;
    }

    /// <summary>Gives a name a small defect of the kinds that a part name rule is about: case, dot segments, separators, escapes, trailing characters and size.</summary>
    /// <param name="name">The name of an entry.</param>
    /// <param name="random">The generator.</param>
    /// <returns>A name that differs from <paramref name="name"/>.</returns>
    public static string DamagedName(string name, FuzzRandom random)
    {
        string[] segments = name.Split('/');
        int dot = name.LastIndexOf('.');
        string stem = dot > 0 ? name[..dot] : name;
        string extension = dot > 0 ? name[dot..] : string.Empty;
        string result = random.Next(17) switch
        {
            0 => name.ToUpperInvariant(),
            1 => string.Concat(name.Select(static (c, i) => i % 2 == 0 ? char.ToUpperInvariant(c) : c)),
            2 => "/" + name,
            3 => "./" + name,
            4 => segments.Length > 1 ? segments[0] + "/../" + name : "../" + name,
            5 => name.Replace('/', '\\'),
            6 => segments.Length > 1 && segments[^1].Length > 0 ? string.Join('/', segments[..^1]) + "/%" + ((int)segments[^1][0]).ToString("X2", CultureInfo.InvariantCulture) + segments[^1][1..] : "%41" + name,
            7 => name + ".",
            8 => name + " ",
            9 => stem + extension.ToUpperInvariant(),
            10 => name.Replace("/", "//", StringComparison.Ordinal),
            11 => stem + "\u00E9" + extension,
            12 => stem + "\uFF53" + extension,
            13 => stem + "\u0001" + extension,
            14 => string.Concat(Enumerable.Repeat("a/", 60)) + name,
            15 => name + "/",
            _ => stem,
        };
        if (string.Equals(result, name, StringComparison.Ordinal))
        {
            result = name + "x";
        }

        return result.Length > 250 ? result[..250] : result;
    }

    /// <summary>Gets the relative path from a directory to a part name (both without a leading slash).</summary>
    /// <param name="fromDirectory">The directory, with a trailing slash, or empty for the root.</param>
    /// <param name="partName">The name of the part.</param>
    /// <returns>The path, with <c>../</c> for each directory that is left.</returns>
    public static string RelativePath(string fromDirectory, string partName)
    {
        string[] from = fromDirectory.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string[] to = partName.Split('/');
        int common = 0;
        while (common < from.Length && common < to.Length - 1 && string.Equals(from[common], to[common], StringComparison.Ordinal))
        {
            common++;
        }

        var path = new StringBuilder();
        for (int i = common; i < from.Length; i++)
        {
            _ = path.Append("../");
        }

        return path.Append(string.Join('/', to[common..])).ToString();
    }
}
