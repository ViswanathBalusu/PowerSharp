// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Conformance.Conversion;

/// <summary>
/// The structure of a binary presentation, read without the reader of the library: the records of <c>PowerPoint Document</c> fill the stream and each container exactly ([MS-PPT] section 2.3.1), the
/// <c>Current User</c> stream names the last user edit (section 2.3.2), and the persist directory of each edit points to records, of which one is the document (sections 2.3.3 and 2.3.4).
/// </summary>
internal static class PptRecords
{
    private const int HeaderSize = 8;
    private const int Container = 0xF;
    private const int DocumentContainer = 0x03E8;
    private const int UserEditAtom = 0x0FF5;
    private const int PersistDirectoryAtom = 0x1772;
    private const int CurrentUserAtom = 0x0FF6;

    // The payloads of these containers belong to other programs or hold records of another layout.
    private const int BlipStore = 0xF001;

    /// <summary>Checks a file.</summary>
    /// <param name="file">The bytes.</param>
    /// <returns>The faults.</returns>
    public static IReadOnlyList<string> Validate(byte[] file)
    {
        using var scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var compound = CompoundFile.Open(new MemoryStream(file, writable: false), scope);
        var faults = new List<string>();
        if (Read(compound, "PowerPoint Document") is not { } document || Read(compound, "Current User") is not { } user)
        {
            return ["The file has no PowerPoint Document or no Current User stream."];
        }

        var starts = new Dictionary<int, int>();
        Walk(document, 0, document.Length, 0, starts, faults);
        if (faults.Count > 0)
        {
            return faults;
        }

        if (user.Length < 20 || Type(user, 0) != CurrentUserAtom)
        {
            return ["The Current User stream has no CurrentUserAtom."];
        }

        var persisted = new Dictionary<int, int>();
        int documentId = 0;
        for (int edit = Int(user, 16), count = 0; edit != 0 && count < 100; edit = Int(document, edit + 16), count++)
        {
            if (starts.GetValueOrDefault(edit) != UserEditAtom)
            {
                return [.. faults, FormattableString.Invariant($"There is no UserEditAtom at {edit}.")];
            }

            int directory = Int(document, edit + 20);
            if (starts.GetValueOrDefault(directory) != PersistDirectoryAtom)
            {
                return [.. faults, FormattableString.Invariant($"There is no PersistDirectoryAtom at {directory}.")];
            }

            documentId = documentId == 0 ? Int(document, edit + 24) : documentId;
            ReadDirectory(document, directory, persisted);
        }

        foreach ((int id, int offset) in persisted)
        {
            if (!starts.ContainsKey(offset))
            {
                faults.Add(FormattableString.Invariant($"The persist object {id} at {offset} is no record of the stream."));
            }
        }

        if (!persisted.TryGetValue(documentId, out int at) || starts.GetValueOrDefault(at) != DocumentContainer)
        {
            faults.Add(FormattableString.Invariant($"The persist object {documentId} is no DocumentContainer."));
        }

        return faults;
    }

    private static void ReadDirectory(byte[] document, int directory, Dictionary<int, int> persisted)
    {
        int end = directory + HeaderSize + Int(document, directory + 4);
        for (int at = directory + HeaderSize; at < end;)
        {
            int entry = Int(document, at);
            int first = entry & 0xFFFFF;
            int count = (int)((uint)entry >> 20);
            for (int i = 0; i < count; i++)
            {
                // The newest edit comes first, so what it has already is the current version.
                _ = persisted.TryAdd(first + i, Int(document, at + 4 + (i * 4)));
            }

            at += 4 + (count * 4);
        }
    }

    // Notes the type of each record of the stream itself, which is what an offset can point to.
    private static void Walk(byte[] data, int from, int to, int depth, Dictionary<int, int> starts, List<string> faults)
    {
        int at = from;
        while (at < to && faults.Count < 20)
        {
            int length = to - at < HeaderSize ? -1 : Int(data, at + 4);
            if (length < 0 || length > to - at - HeaderSize)
            {
                faults.Add(FormattableString.Invariant($"The record at {at}, depth {depth}, does not fit into its container, which ends at {to}."));
                return;
            }

            int type = Type(data, at);
            if (depth == 0)
            {
                starts.Add(at, type);
            }

            if ((data[at] & 0xF) == Container && type != BlipStore)
            {
                Walk(data, at + HeaderSize, at + HeaderSize + length, depth + 1, starts, faults);
            }

            at += HeaderSize + length;
        }
    }

    private static byte[]? Read(CompoundFile file, string name)
    {
        if (file.Root.GetStream(name) is not { } entry)
        {
            return null;
        }

        using Stream stream = entry.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static int Type(byte[] data, int at)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2));
    }

    private static int Int(byte[] data, int at)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at));
    }
}
