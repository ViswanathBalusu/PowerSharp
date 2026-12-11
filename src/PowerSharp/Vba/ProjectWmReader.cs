// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>
/// Reads the <c>PROJECTwm</c> stream of a VBA project: the module name map, a list of module names in the project code page, each
/// followed by the same name in UTF-16, which confirms the module names of the <c>dir</c> stream (FR-VBA-063; [MS-OVBA] 2.3.3).
/// </summary>
/// <remarks>
/// <para>
/// An entry is the MBCS name and a null byte, then the Unicode name and a null character. The list ends with a pair of empty names:
/// the first zero byte where an MBCS name should start ends the list, whether the stream then holds the one byte of the empty MBCS
/// name and the two of the empty Unicode name, or only two zero bytes, as writers differ.
/// </para>
/// <para>
/// The map only confirms: the stream is auxiliary, the names of the <c>dir</c> stream stay what they are, and a stream that is cut
/// short, has no terminator or has bytes after it is read as far as it goes (<see cref="ProjectWmData.IsComplete"/> says whether the
/// terminator was reached). The specification defines no diagnostic for a damaged map, so none is reported. A Unicode name is
/// found at a 2-byte step from the end of the MBCS name, so an odd stray byte never reads past the buffer.
/// </para>
/// <para>
/// On save the map is regenerated from the module names (FR-VBA-063); this type reads only. The stream length is checked against
/// <see cref="MaxBytes"/> before anything is allocated (FR-VBA-181).
/// </para>
/// </remarks>
internal static class ProjectWmReader
{
    /// <summary>The most bytes the <c>PROJECTwm</c> stream may have (spec 33 states no bound; see the report of T33.01.06). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const long MaxBytes = 16L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxBytes"/> in a limit failure.</summary>
    internal const string LimitName = "MaxVbaProjectWmStreamBytes";

    /// <summary>The part name that diagnostics of the stream carry.</summary>
    internal const string PartName = VbaProjectStorage.ProjectWmStreamName;

    /// <summary>
    /// Reads the <c>PROJECTwm</c> stream of an opened project.
    /// </summary>
    /// <param name="stream">The <c>PROJECTwm</c> stream, or <see langword="null"/> when the project has none, which gives no data.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="maxBytes">The most bytes accepted, <see cref="MaxBytes"/> by default.</param>
    /// <returns>The map, or <see langword="null"/> when <paramref name="stream"/> is <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is not positive or is above <see cref="MaxBytes"/>.</exception>
    /// <exception cref="CorruptDocumentException">The stream's sector chain is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream is longer than <paramref name="maxBytes"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static ProjectWmData? Read(CfbStreamEntry? stream, Encoding encoding, OperationScope scope, long maxBytes = MaxBytes)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxBytes, MaxBytes);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (stream is null)
        {
            return null;
        }

        long length = stream.Length;
        if (length > maxBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(LimitName), maxBytes, length, new DiagnosticLocation(PartName: PartName));
        }

        // length is at most maxBytes, so the array is sized from a checked value (FR-VBA-181).
        byte[] bytes = new byte[(int)length];
        using (Stream content = stream.OpenRead())
        {
            content.ReadExactly(bytes);
        }

        return Parse(bytes, encoding);
    }

    /// <summary>Parses the bytes of a <c>PROJECTwm</c> stream (FR-VBA-063). The caller has sized them against its limits.</summary>
    /// <param name="bytes">The bytes of the stream.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <returns>The map; never <see langword="null"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/> is <see langword="null"/>.</exception>
    internal static ProjectWmData Parse(ReadOnlySpan<byte> bytes, Encoding encoding)
    {
        ArgumentNullException.ThrowIfNull(encoding);

        var entries = new List<ProjectWmEntry>();
        int position = 0;
        bool complete = false;
        while (position < bytes.Length)
        {
            int mbcsLength = bytes[position..].IndexOf((byte)0);
            if (mbcsLength < 0)
            {
                break;
            }

            if (mbcsLength == 0)
            {
                complete = true;
                break;
            }

            string mbcs = encoding.GetString(bytes.Slice(position, mbcsLength));
            int unicodeStart = position + mbcsLength + 1;
            int unicodeLength = IndexOfNullCharacter(bytes[unicodeStart..]);
            if (unicodeLength < 0)
            {
                break;
            }

            entries.Add(new ProjectWmEntry(mbcs, Encoding.Unicode.GetString(bytes.Slice(unicodeStart, unicodeLength))));
            position = unicodeStart + unicodeLength + sizeof(char);
        }

        return new ProjectWmData(entries, complete);
    }

    // The offset of the first aligned zero character, or -1 when the span holds none; a trailing odd byte is not part of a character.
    private static int IndexOfNullCharacter(ReadOnlySpan<byte> bytes)
    {
        for (int offset = 0; offset + sizeof(char) <= bytes.Length; offset += sizeof(char))
        {
            if (bytes[offset] == 0 && bytes[offset + 1] == 0)
            {
                return offset;
            }
        }

        return -1;
    }
}

/// <summary>One entry of the <c>PROJECTwm</c> name map: a module name in the project code page and the same name in UTF-16 (FR-VBA-063).</summary>
/// <param name="MbcsName">The name decoded with the project code page.</param>
/// <param name="UnicodeName">The name as UTF-16 text; empty when the stream gave none.</param>
internal sealed record ProjectWmEntry(string MbcsName, string UnicodeName)
{
    /// <summary>Gets a value indicating whether both spellings are the same name: the code page kept every character of it.</summary>
    internal bool IsConsistent => string.Equals(MbcsName, UnicodeName, StringComparison.Ordinal);
}

/// <summary>The parsed <c>PROJECTwm</c> stream: the name map that confirms the module names of the project (FR-VBA-063).</summary>
internal sealed class ProjectWmData
{
    internal ProjectWmData(IReadOnlyList<ProjectWmEntry> entries, bool isComplete)
    {
        Entries = entries;
        IsComplete = isComplete;
    }

    /// <summary>Gets the entries in stream order.</summary>
    internal IReadOnlyList<ProjectWmEntry> Entries { get; }

    /// <summary>Gets a value indicating whether the stream ended with the terminator; <see langword="false"/> means it was cut short or had no terminator.</summary>
    internal bool IsComplete { get; }

    /// <summary>Returns whether the map names the module, in either spelling, ignoring case as VBA names do.</summary>
    /// <param name="moduleName">The module name.</param>
    /// <returns><see langword="true"/> when an entry's MBCS or Unicode name is <paramref name="moduleName"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="moduleName"/> is <see langword="null"/>.</exception>
    internal bool Confirms(string moduleName)
    {
        return TryFind(moduleName, out _);
    }

    /// <summary>Finds the entry of a module.</summary>
    /// <param name="moduleName">The module name, in either spelling.</param>
    /// <param name="entry">The entry.</param>
    /// <returns><see langword="true"/> when an entry's MBCS or Unicode name is <paramref name="moduleName"/> (ignoring case).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="moduleName"/> is <see langword="null"/>.</exception>
    internal bool TryFind(string moduleName, out ProjectWmEntry entry)
    {
        ArgumentNullException.ThrowIfNull(moduleName);
        foreach (ProjectWmEntry candidate in Entries)
        {
            if (candidate.MbcsName.Equals(moduleName, StringComparison.OrdinalIgnoreCase)
                || candidate.UnicodeName.Equals(moduleName, StringComparison.OrdinalIgnoreCase))
            {
                entry = candidate;
                return true;
            }
        }

        entry = null!;
        return false;
    }

    /// <summary>Returns the names of <paramref name="moduleNames"/> that the map does not confirm, in the given order.</summary>
    /// <param name="moduleNames">The module names of the project.</param>
    /// <returns>The unconfirmed names; empty when the map confirms all.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="moduleNames"/> is <see langword="null"/>.</exception>
    internal IReadOnlyList<string> FindUnconfirmed(IEnumerable<string> moduleNames)
    {
        ArgumentNullException.ThrowIfNull(moduleNames);
        var unconfirmed = new List<string>();
        foreach (string name in moduleNames)
        {
            if (!Confirms(name))
            {
                unconfirmed.Add(name);
            }
        }

        return unconfirmed;
    }
}
