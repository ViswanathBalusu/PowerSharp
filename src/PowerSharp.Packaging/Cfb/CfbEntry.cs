// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Globalization;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// An entry of a compound file: a storage (<see cref="CfbStorage"/>) or a stream (<see cref="CfbStreamEntry"/>), with the metadata
/// that [MS-CFB] section 2.6.1 keeps for it (spec 06 section 3.5, FR-PKG-341, FR-PKG-363 and FR-PKG-364).
/// </summary>
/// <remarks>
/// <para>
/// The name is exactly the name of the file, including leading control characters such as the U+0005 of
/// <c>\u0005SummaryInformation</c> (FR-PKG-341). The class identifier, the state bits and the two times are those of the directory
/// entry and are kept for a file that is opened and saved without changes (FR-PKG-367); a time that is not set is
/// <see langword="null"/>, which the writer stores as zero (FR-PKG-363). A time that the file stores but that
/// <see cref="DateTime"/> cannot represent also reads as <see langword="null"/>, and is kept as stored until it is set.
/// </para>
/// <para>
/// The types of this namespace are not thread-safe for changes; reading the content of streams of one opened file from several
/// threads is.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
[ModelHierarchy]
public abstract class CfbEntry
{
    /// <summary>The most UTF-16 code units that the name of an entry may have when it is added (FR-PKG-364): 31 and a terminating NUL fill the 64-byte name field.</summary>
    internal const int MaxNameLength = 31;

    private const long MaxFileTime = 2_650_467_743_999_999_999;

    private protected CfbEntry(CompoundFile owner, string name)
    {
        Owner = owner;
        Name = name;
    }

    /// <summary>Gets the name of the entry, without the terminating NUL; control characters are part of it.</summary>
    public string Name { get; }

    /// <summary>Gets or sets the class identifier of the entry; <see cref="Guid.Empty"/> when it has none.</summary>
    public Guid ClassId { get; set; }

    /// <summary>Gets or sets the user-defined state bits of the entry.</summary>
    public uint StateBits { get; set; }

    /// <summary>Gets or sets the creation time in UTC, or <see langword="null"/> when it is not set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value cannot be stored as a FILETIME (it is before 1601-01-01 UTC).</exception>
    public DateTime? CreationTimeUtc
    {
        get => FromFileTime(CreationFileTime);
        set => CreationFileTime = ToFileTime(value);
    }

    /// <summary>Gets or sets the modification time in UTC, or <see langword="null"/> when it is not set.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value cannot be stored as a FILETIME (it is before 1601-01-01 UTC).</exception>
    public DateTime? ModifiedTimeUtc
    {
        get => FromFileTime(ModifiedFileTime);
        set => ModifiedFileTime = ToFileTime(value);
    }

    /// <summary>Gets the file the entry belongs to.</summary>
    internal CompoundFile Owner { get; }

    /// <summary>Gets or sets the creation time as stored: a FILETIME, 0 when not set. A value that <see cref="DateTime"/> cannot hold survives here.</summary>
    internal ulong CreationFileTime { get; set; }

    /// <summary>Gets or sets the modification time as stored: a FILETIME, 0 when not set.</summary>
    internal ulong ModifiedFileTime { get; set; }

    /// <summary>
    /// Checks the name of an entry that is added (FR-PKG-364): 1 to 31 UTF-16 code units, none of '/', '\', ':' and '!'. A NUL is not
    /// allowed either, because it ends the name in the directory entry.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="parameterName">The name of the argument, for the exception.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The name is not valid.</exception>
    internal static void ValidateName(string name, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(name, parameterName);
        if (name.Length is 0 or > MaxNameLength)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The name of a compound file entry has 1 to {MaxNameLength} UTF-16 code units, not {name.Length}."),
                parameterName);
        }

        for (int index = 0; index < name.Length; index++)
        {
            char unit = name[index];
            if (unit is '/' or '\\' or ':' or '!' or '\0')
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The name of a compound file entry cannot contain U+{(int)unit:X4} (at index {index}); '/', '\\', ':', '!' and NUL are not allowed."),
                    parameterName);
            }
        }
    }

    /// <summary>Copies the metadata of a directory entry that was read from a file.</summary>
    /// <param name="source">The directory entry.</param>
    internal void CopyMetadata(CfbDirectoryEntry source)
    {
        ClassId = source.Clsid;
        StateBits = source.StateBits;
        CreationFileTime = source.CreationFileTime;
        ModifiedFileTime = source.ModifiedFileTime;
    }

    private static DateTime? FromFileTime(ulong fileTime)
    {
        if (fileTime == 0 || fileTime > MaxFileTime)
        {
            return null;
        }

        return DateTime.FromFileTimeUtc((long)fileTime);
    }

    private static ulong ToFileTime(DateTime? value)
    {
        if (value is not { } time)
        {
            return 0;
        }

        long fileTime = time.ToFileTimeUtc();
        return (ulong)fileTime;
    }
}
