// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// A ZIP archive as the PPTX mutator sees it (T21.18.01): the <see cref="ZipModel"/> of the archive and what a mutation of a package needs on top
/// of it, which is the name of an entry as text, its decoded content, the entries of one kind (relationships, XML parts), and a write that keeps
/// the result within the length limit of the engine.
/// </summary>
internal sealed class PptxPackage
{
    /// <summary>The name of the entry that holds the content types.</summary>
    public const string ContentTypesName = "[Content_Types].xml";

    /// <summary>The longest content, in bytes, that an entry is inflated to for a mutation.</summary>
    private const int MaxContent = 256 * 1024;

    private PptxPackage(ZipModel zip)
    {
        Zip = zip;
    }

    /// <summary>Gets the archive.</summary>
    public ZipModel Zip { get; }

    /// <summary>Gets the entries, in the order of the central directory.</summary>
    public List<ZipEntryModel> Entries => Zip.Entries;

    /// <summary>Reads an archive.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The package, or <see langword="null"/> when the data is no archive with an entry.</returns>
    public static PptxPackage? TryParse(ReadOnlySpan<byte> data)
    {
        var zip = ZipModel.TryParse(data);
        return zip is null || zip.Entries.Count == 0 ? null : new PptxPackage(zip);
    }

    /// <summary>Gets the name of an entry as text.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The name of the central directory, decoded as UTF-8.</returns>
    public static string NameOf(ZipEntryModel entry)
    {
        return Encoding.UTF8.GetString(entry.CentralName);
    }

    /// <summary>Gets whether a name is that of a relationships part.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns><see langword="true"/> for a name that ends in <c>.rels</c>.</returns>
    public static bool IsRelationships(string name)
    {
        return name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets whether a name is that of an XML part that is neither the content types nor a relationships part.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns><see langword="true"/> for a name that ends in <c>.xml</c> and is not <see cref="ContentTypesName"/>.</returns>
    public static bool IsXmlPart(string name)
    {
        return name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && !string.Equals(name, ContentTypesName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gets whether a name is that of a part whose content the reader maps into the presentation.</summary>
    /// <param name="name">The entry name.</param>
    /// <returns><see langword="true"/> for the main part and the parts below the directories of slides, layouts, masters, notes and comments.</returns>
    public static bool IsCorePart(string name)
    {
        if (!IsXmlPart(name))
        {
            return false;
        }

        foreach (string marker in PptxCatalog.CorePartMarkers)
        {
            if (name.StartsWith(marker, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the content of an entry as it reads after inflating.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The content, or <see langword="null"/> when the entry is encrypted, uses a method that is not stored or Deflate, cannot be inflated or is large.</returns>
    public static byte[]? ContentOf(ZipEntryModel entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if ((entry.LocalFlags & 0x0001) != 0)
        {
            return null;
        }

        if (entry.LocalMethod == 0)
        {
            return entry.Payload.Length <= MaxContent ? entry.Payload : null;
        }

        if (entry.LocalMethod != 8 || entry.LocalUncompressedSize > MaxContent)
        {
            return null;
        }

        try
        {
            using var input = new MemoryStream(entry.Payload, writable: false);
            using var inflate = new System.IO.Compression.DeflateStream(input, System.IO.Compression.CompressionMode.Decompress);
            byte[] buffer = new byte[MaxContent + 1];
            int total = 0;
            while (total < buffer.Length)
            {
                int read = inflate.Read(buffer, total, buffer.Length - total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total > MaxContent ? null : buffer[..total];
        }
        catch (InvalidDataException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>Stores new content in an entry and makes both headers agree with it.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="content">The content; the entry holds it stored.</param>
    public static void SetContent(ZipEntryModel entry, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(content);
        entry.SetContent(content, 0, content, ZipModel.Crc32(content));
    }

    /// <summary>Gets the entries a mutation may rewrite: they have a record of their own and no deliberate inconsistency that a rewrite would hide.</summary>
    /// <param name="filter">A condition on the name of the entry, or <see langword="null"/> for every entry.</param>
    /// <returns>The entries in central directory order.</returns>
    public List<ZipEntryModel> Readable(Func<string, bool>? filter = null)
    {
        return [.. Entries.Where(entry => entry.HasLocal && entry.OffsetOverride is null && (filter is null || filter(NameOf(entry))))];
    }

    /// <summary>Finds an entry by name.</summary>
    /// <param name="name">The name, compared ordinally.</param>
    /// <returns>The first entry of that name, or <see langword="null"/>.</returns>
    public ZipEntryModel? Find(string name)
    {
        return Entries.FirstOrDefault(entry => string.Equals(NameOf(entry), name, StringComparison.Ordinal));
    }

    /// <summary>Picks a readable entry at random.</summary>
    /// <param name="random">The generator.</param>
    /// <param name="filter">A condition on the name of the entry, or <see langword="null"/>.</param>
    /// <returns>The entry, or <see langword="null"/> when none qualifies.</returns>
    public ZipEntryModel? Pick(FuzzRandom random, Func<string, bool>? filter = null)
    {
        List<ZipEntryModel> candidates = Readable(filter);
        return candidates.Count == 0 ? null : candidates[random.Next(candidates.Count)];
    }

    /// <summary>
    /// Picks an XML part, the parts that the reader maps (slides, layouts, masters, the presentation, notes and comments) four times in five when the package has one.
    /// </summary>
    /// <param name="random">The generator.</param>
    /// <returns>The entry, or <see langword="null"/> when the package has no readable XML part.</returns>
    public ZipEntryModel? PickXmlPart(FuzzRandom random)
    {
        if (!random.OneIn(5))
        {
            ZipEntryModel? core = Pick(random, IsCorePart);
            if (core is not null)
            {
                return core;
            }
        }

        return Pick(random, IsXmlPart);
    }

    /// <summary>Reads an entry as an XML document.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The document, or <see langword="null"/> when the content cannot be read or has no element.</returns>
    public static XmlModel? ReadXml(ZipEntryModel entry)
    {
        byte[]? content = ContentOf(entry);
        if (content is null)
        {
            return null;
        }

        var model = XmlModel.Parse(content);
        return model.Root is null ? null : model;
    }

    /// <summary>Writes a document into an entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="model">The document.</param>
    public static void WriteXml(ZipEntryModel entry, XmlModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        SetContent(entry, model.Serialize());
    }

    /// <summary>Adds an entry at a random place of the archive, in the central directory and among the local records.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="random">The generator.</param>
    public void Insert(ZipEntryModel entry, FuzzRandom random)
    {
        ArgumentNullException.ThrowIfNull(entry);
        int slot = random.Next(Entries.Count + 1);
        foreach (ZipEntryModel other in Entries.Where(other => other.LocalSlot >= slot))
        {
            other.LocalSlot++;
        }

        entry.LocalSlot = slot;
        Entries.Insert(random.Next(Entries.Count + 1), entry);
    }

    /// <summary>Creates an entry that stores content.</summary>
    /// <param name="name">The name.</param>
    /// <param name="content">The content.</param>
    /// <returns>The entry.</returns>
    public static ZipEntryModel Create(string name, byte[] content)
    {
        return ZipEntryModel.CreateStored(Encoding.UTF8.GetBytes(name), content);
    }

    /// <summary>Renames an entry in both directories.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="name">The new name.</param>
    public static void Rename(ZipEntryModel entry, string name)
    {
        ArgumentNullException.ThrowIfNull(entry);
        entry.LocalName = entry.CentralName = Encoding.UTF8.GetBytes(name);
    }

    /// <summary>Gets the number of bytes that the content of every entry adds up to, with the headers, as a package that stores them would take.</summary>
    /// <returns>The size in bytes.</returns>
    public long StoredSize()
    {
        long total = 22;
        foreach (ZipEntryModel entry in Entries)
        {
            total += 76 + (2L * entry.CentralName.Length) + entry.LocalUncompressedSize;
        }

        return total;
    }

    /// <summary>Gets how many more bytes of content a mutation may add: a package of the limit compresses to a third and less, so the budget counts the stored size against three times the limit.</summary>
    /// <param name="context">The context of the mutation.</param>
    /// <returns>The number of bytes, not negative.</returns>
    public int Budget(MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return (int)Math.Clamp((3L * context.MaxLength) - StoredSize(), 0, 3L * context.MaxLength);
    }

    /// <summary>
    /// Writes the archive. When it is longer than the limit the entries that can be read are compressed with Deflate, which is what keeps a package
    /// of several parts below a limit that is the size of a small deck.
    /// </summary>
    /// <param name="maxLength">The longest result in bytes.</param>
    /// <returns>The archive, or <see langword="null"/> when it does not fit even compressed.</returns>
    public byte[]? Write(int maxLength)
    {
        byte[] output = Zip.Write();
        if (output.Length <= maxLength)
        {
            return output;
        }

        foreach (ZipEntryModel entry in Readable())
        {
            if (entry.LocalMethod != 0)
            {
                continue;
            }

            byte[]? content = ContentOf(entry);
            if (content is { Length: > 48 })
            {
                entry.SetContent(ZipFuzz.Deflate(content), 8, content, ZipModel.Crc32(content));
            }
        }

        output = Zip.Write();
        return output.Length <= maxLength ? output : null;
    }
}
