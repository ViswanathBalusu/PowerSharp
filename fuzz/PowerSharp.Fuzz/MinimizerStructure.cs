// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Numerics;
using System.Text;
using PowerSharp.Fuzz.Mutators;

namespace PowerSharp.Fuzz;

/// <summary>
/// The structure-aware passes of the minimizer (FR-TST-214): they remove or simplify whole parts of an input (ZIP entries, XML nodes, CFB
/// directory entries and sectors, records, text lines) with the models of the structure-aware mutators, so that one run removes what a
/// byte-level pass would need many runs for, and removes it without breaking the lengths and offsets around it.
/// </summary>
/// <remarks>
/// Every pass takes an input that the test accepts and returns an input that the test accepted, or its argument when it changed nothing.
/// A pass never makes the input longer than it was, except where it says so. The models read leniently, so a pass on an input that is not
/// of the format returns it as it is.
/// </remarks>
internal static class MinimizerStructure
{
    private const int MaxInflated = 4 << 20;
    private const int MaxRecordRounds = 64;
    private const int DirectoryEntrySize = 128;

    // ------------------------------------------------------------------ ZIP

    /// <summary>Removes entries of the archive (the local record and the central directory record) with ddmin over the entries.</summary>
    public static byte[] ZipEntries(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var model = ZipModel.TryParse(input);
        if (model is null)
        {
            return input;
        }

        int count = model.Entries.Count;
        List<int> kept = MinimizerPasses.DdMin(Enumerable.Range(0, count).ToArray(), subset => WithEntries(input, subset) is { } candidate && test(candidate), session);
        return kept.Count == count ? input : WithEntries(input, kept) ?? input;
    }

    /// <summary>Empties what the entries and the archive carry besides names and content: content of entries, comments, extra fields, gaps, data descriptors, the prefix and the suffix.</summary>
    public static byte[] ZipFields(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var model = ZipModel.TryParse(input);
        if (model is null)
        {
            return input;
        }

        List<Action<ZipModel>> edits = [];
        for (int i = 0; i < model.Entries.Count; i++)
        {
            int index = i;
            edits.Add(m => m.Entries[index].SetContent([], 0, [], 0));
            edits.Add(m => m.Entries[index].Comment = []);
            edits.Add(m => m.Entries[index].CentralExtra = []);
            edits.Add(m => m.Entries[index].LocalExtra = []);
            edits.Add(m => m.Entries[index].GapBefore = []);
            edits.Add(m => m.Entries[index].Descriptor = null);
        }

        edits.Add(static m => m.Prefix = []);
        edits.Add(static m => m.GapBeforeCentral = []);
        edits.Add(static m => m.Suffix = []);
        edits.Add(static m => m.Comment = []);

        byte[] best = input;
        foreach (Action<ZipModel> edit in edits)
        {
            if (session.Exhausted)
            {
                break;
            }

            var current = ZipModel.TryParse(best);
            if (current is null || current.Entries.Count != model.Entries.Count)
            {
                break;
            }

            edit(current);
            byte[] candidate = current.Write();
            if (!candidate.AsSpan().SequenceEqual(best) && test(candidate))
            {
                best = candidate;
            }
        }

        return best;
    }

    /// <summary>
    /// Minimizes the content of each entry with the passes of its own format (XML for parts that look like XML, bytes otherwise). A deflated
    /// entry is stored first, because its compressed bytes cannot be edited; the entry stays stored only when that makes the archive shorter.
    /// </summary>
    public static byte[] ZipContent(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        byte[] best = input;
        var model = ZipModel.TryParse(input);
        int count = model?.Entries.Count ?? 0;
        for (int index = 0; index < count && !session.Exhausted; index++)
        {
            var current = ZipModel.TryParse(best);
            if (current is null || index >= current.Entries.Count)
            {
                break;
            }

            ZipEntryModel entry = current.Entries[index];
            if (!entry.HasLocal || entry.Payload.Length == 0 || (entry.LocalFlags & 0x0001) != 0)
            {
                continue;
            }

            byte[]? content = ContentOf(entry);
            if (content is null || content.Length == 0)
            {
                continue;
            }

            byte[]? working = Rebuild(best, index, content);
            if (working is null || (!working.AsSpan().SequenceEqual(best) && !test(working)))
            {
                continue;
            }

            FuzzInputFormat format = LooksLikeXml(entry, content) ? FuzzInputFormat.Xml : FuzzInputFormat.Bytes;
            byte[] anchor = working;
            byte[] minimized = MinimizerPasses.Pipeline(content, format, structural: true, inner => Rebuild(anchor, index, inner) is { } candidate && test(candidate), session, steps: null);
            byte[]? result = Rebuild(anchor, index, minimized);
            if (result is not null && result.Length < best.Length)
            {
                best = result;
            }
        }

        return best;
    }

    private static byte[]? WithEntries(byte[] archive, IReadOnlyList<int> keep)
    {
        var model = ZipModel.TryParse(archive);
        if (model is null)
        {
            return null;
        }

        List<ZipEntryModel> kept = [.. keep.Select(i => model.Entries[i])];
        model.Entries.Clear();
        model.Entries.AddRange(kept);
        return model.Write();
    }

    private static byte[]? Rebuild(byte[] archive, int index, byte[] content)
    {
        var model = ZipModel.TryParse(archive);
        if (model is null || index >= model.Entries.Count)
        {
            return null;
        }

        model.Entries[index].SetContent(content, 0, content, ZipModel.Crc32(content));
        return model.Write();
    }

    private static byte[]? ContentOf(ZipEntryModel entry)
    {
        if (entry.LocalMethod == 0)
        {
            return entry.Payload;
        }

        if (entry.LocalMethod != 8)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(entry.Payload, writable: false);
            using var inflate = new DeflateStream(stream, CompressionMode.Decompress);
            byte[] buffer = new byte[MaxInflated + 1];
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

            return total > MaxInflated ? null : buffer[..total];
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            return null;
        }
    }

    private static bool LooksLikeXml(ZipEntryModel entry, byte[] content)
    {
        string name = Encoding.Latin1.GetString(entry.CentralName);
        if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        ReadOnlySpan<byte> trimmed = content.AsSpan().TrimStart((byte)' ');
        return !trimmed.IsEmpty && trimmed[0] == (byte)'<';
    }

    // ------------------------------------------------------------------ XML

    /// <summary>Removes the nodes of the document (elements with everything below them, text, comments, processing instructions, the declaration), list by list from the top, with ddmin over each list of siblings.</summary>
    public static byte[] XmlNodes(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var search = new XmlSearch(input, test);
        var pending = new Queue<List<XmlNode>>();
        pending.Enqueue(search.Model.Nodes);
        while (pending.Count > 0 && !session.Exhausted)
        {
            List<XmlNode> list = pending.Dequeue();
            List<XmlNode> kept = MinimizerPasses.DdMin(list.ToArray(), subset =>
            {
                Assign(list, subset);
                return search.Try();
            }, session);
            Assign(list, kept);
            foreach (XmlElement element in kept.OfType<XmlElement>())
            {
                pending.Enqueue(element.Children);
            }
        }

        return search.Best;
    }

    /// <summary>Removes attributes, namespace declarations included, with ddmin over the attributes of each element.</summary>
    public static byte[] XmlAttributes(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var search = new XmlSearch(input, test);
        foreach (XmlElement element in search.Model.Flatten().Select(static info => info.Element).ToList())
        {
            if (session.Exhausted)
            {
                break;
            }

            if (element.Attributes.Count == 0)
            {
                continue;
            }

            List<XmlAttribute> kept = MinimizerPasses.DdMin(element.Attributes.ToArray(), subset =>
            {
                Assign(element.Attributes, subset);
                return search.Try();
            }, session);
            Assign(element.Attributes, kept);
        }

        return search.Best;
    }

    /// <summary>Replaces an element by its children, so that wrappers around the structure that matters go away.</summary>
    public static byte[] XmlUnwrap(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var search = new XmlSearch(input, test);
        List<XmlElementInfo> infos = search.Model.Flatten();
        int position = 0;
        while (position < infos.Count && !session.Exhausted)
        {
            XmlElementInfo info = infos[position];
            XmlElement element = info.Element;
            if (element.Children.Count == 0)
            {
                position++;
                continue;
            }

            List<XmlNode> before = [.. info.Siblings];
            int at = info.Siblings.IndexOf(element);
            info.Siblings.RemoveAt(at);
            info.Siblings.InsertRange(at, element.Children);
            if (search.Try())
            {
                // The tree changed: the elements below the unwrapped one now live in another list, so the snapshot is taken again.
                infos = search.Model.Flatten();
            }
            else
            {
                Assign(info.Siblings, before);
                position++;
            }
        }

        return search.Best;
    }

    private static void Assign<T>(List<T> list, IReadOnlyList<T> items)
    {
        T[] copy = [.. items];
        list.Clear();
        list.AddRange(copy);
    }

    /// <summary>An XML model that is edited in place, and the smallest serialization that the test accepted.</summary>
    private sealed class XmlSearch(byte[] input, Func<byte[], bool> test)
    {
        public XmlModel Model { get; } = XmlModel.Parse(input);

        public byte[] Best { get; private set; } = input;

        public bool Try()
        {
            byte[] bytes = Model.Serialize();
            bool accepted = test(bytes);
            if (accepted)
            {
                Best = bytes;
            }

            return accepted;
        }
    }

    // ------------------------------------------------------------------ CFB

    /// <summary>Marks directory entries as unallocated (zeroes them) with ddmin over the allocated entries; the root entry stays.</summary>
    public static byte[] CfbEntries(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var model = CfbModel.TryCreate(input);
        if (model is null)
        {
            return input;
        }

        List<int> offsets = model.DirectoryEntries(model.FatSectors());
        int[] allocated = [.. Enumerable.Range(1, Math.Max(0, offsets.Count - 1)).Where(i => input[offsets[i] + 0x42] != 0)];

        byte[] Build(IReadOnlyList<int> keep)
        {
            byte[] copy = [.. input];
            foreach (int entry in allocated.Except(keep))
            {
                Array.Clear(copy, offsets[entry], DirectoryEntrySize);
            }

            return copy;
        }

        List<int> kept = MinimizerPasses.DdMin(allocated, subset => test(Build(subset)), session);
        return kept.Count == allocated.Length ? input : Build(kept);
    }

    /// <summary>Zeroes the sectors that are not needed (stream data, free sectors) with ddmin, then cuts sectors off the end of the file.</summary>
    public static byte[] CfbSectors(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        var model = CfbModel.TryCreate(input);
        if (model is null)
        {
            return input;
        }

        int size = model.SectorSize;
        int whole = input.Length / size;
        int[] used = [.. Enumerable.Range(1, Math.Max(0, whole - 1)).Where(sector => input.AsSpan(sector * size, size).ContainsAnyExcept((byte)0))];

        byte[] Build(IReadOnlyList<int> keep)
        {
            byte[] copy = [.. input];
            foreach (int sector in used.Except(keep))
            {
                copy.AsSpan(sector * size, size).Clear();
            }

            return copy;
        }

        List<int> kept = MinimizerPasses.DdMin(used, subset => test(Build(subset)), session);
        byte[] best = kept.Count == used.Length ? input : Build(kept);

        // Whole sectors off the end, in steps of powers of two; first the part of a sector that a cut file may have at the end.
        if (best.Length % size != 0 && whole >= 1 && !session.Exhausted)
        {
            byte[] candidate = best[..(whole * size)];
            if (test(candidate))
            {
                best = candidate;
            }
        }

        int units = best.Length / size;
        for (int step = units > 1 ? 1 << BitOperations.Log2((uint)(units - 1)) : 0; step >= 1 && !session.Exhausted; step >>= 1)
        {
            while (units - step >= 1 && !session.Exhausted)
            {
                byte[] candidate = best[..((units - step) * size)];
                if (!test(candidate))
                {
                    break;
                }

                best = candidate;
                units -= step;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ records

    /// <summary>
    /// Removes records with ddmin over each group of sibling records, from the top of the tree down, and corrects the lengths of the
    /// containers around them (and the counts of an EMF header), so a removal does not make the stream inconsistent.
    /// </summary>
    public static byte[] Records(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        byte[] best = input;
        for (int round = 0; round < MaxRecordRounds && !session.Exhausted; round++)
        {
            var model = new RecordModel([.. best]);
            bool changed = false;
            foreach (List<int> group in SiblingGroups(model))
            {
                List<int> kept = MinimizerPasses.DdMin(group, subset => WithoutRecords(best, model, group.Except(subset)) is { } candidate && test(candidate), session);
                if (kept.Count < group.Count)
                {
                    best = WithoutRecords(best, model, group.Except(kept)) ?? best;
                    changed = true;
                    break;
                }
            }

            if (!changed)
            {
                break;
            }
        }

        return best;
    }

    private static List<List<int>> SiblingGroups(RecordModel model)
    {
        var byParent = new SortedDictionary<int, List<int>>();
        for (int i = 0; i < model.Nodes.Count; i++)
        {
            if (!byParent.TryGetValue(model.Nodes[i].Parent, out List<int>? group))
            {
                group = [];
                byParent.Add(model.Nodes[i].Parent, group);
            }

            group.Add(i);
        }

        // The roots (parent -1) come first, then the children of each container in document order.
        return [.. byParent.Values];
    }

    private static byte[]? WithoutRecords(byte[] data, RecordModel model, IEnumerable<int> removed)
    {
        List<int> nodes = [.. removed];
        if (nodes.Count == 0)
        {
            return data;
        }

        List<(int Start, int End)> ranges = [.. nodes.Select(i => (model.Nodes[i].Offset, model.Nodes[i].End)).OrderBy(static range => range.Item1)];
        using var output = new MemoryStream();
        int cursor = 0;
        int removedBytes = 0;
        foreach ((int start, int end) in ranges)
        {
            if (start < cursor)
            {
                return null;
            }

            output.Write(data, cursor, start - cursor);
            cursor = end;
            removedBytes += end - start;
        }

        output.Write(data, cursor, data.Length - cursor);
        byte[] result = output.ToArray();
        if (model.IsEmf)
        {
            new RecordModel(result).Rebuild();
        }
        else
        {
            // The removed records are siblings, so one parent chain holds them all; the headers of the chain lie before the removed bytes.
            for (int p = model.Nodes[nodes[0]].Parent; p >= 0; p = model.Nodes[p].Parent)
            {
                StructureBytes.Add32(result, model.Nodes[p].Offset + 4, -removedBytes, bigEndian: false);
            }
        }

        return result;
    }
    // ------------------------------------------------------------------ text

    /// <summary>Removes lines of a text (a line ends with <c>\n</c> and keeps it) with ddmin over the lines.</summary>
    public static byte[] Lines(byte[] input, Func<byte[], bool> test, MinimizationSession session)
    {
        List<byte[]> lines = [];
        int start = 0;
        for (int i = 0; i < input.Length; i++)
        {
            if (input[i] == (byte)'\n')
            {
                lines.Add(input[start..(i + 1)]);
                start = i + 1;
            }
        }

        if (start < input.Length)
        {
            lines.Add(input[start..]);
        }

        if (lines.Count < 2)
        {
            return input;
        }

        byte[] Join(IReadOnlyList<byte[]> parts)
        {
            return [.. parts.SelectMany(static part => part)];
        }

        List<byte[]> kept = MinimizerPasses.DdMin(lines, subset => test(Join(subset)), session);
        return kept.Count == lines.Count ? input : Join(kept);
    }
}
