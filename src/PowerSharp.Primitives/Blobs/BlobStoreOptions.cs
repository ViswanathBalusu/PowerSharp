// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The policy of a <see cref="BlobStore"/> (spec 01 section 6.5, FR-ARC-041): how many bytes of blobs may be resident in memory,
/// whether blobs that do not fit may be written to temporary files, and where. <c>LoadOptions.Blobs</c> composes it (spec 07
/// section 3.4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. A blob that is read lazily from the source package takes
/// no memory and is not counted against <see cref="MaxInMemoryBytes"/>; only blobs that the store copied into memory are.
/// </para>
/// <para>
/// When a blob would take the resident bytes above <see cref="MaxInMemoryBytes"/>, the store writes it to a temporary file if
/// <see cref="AllowTemporaryFiles"/> is <see langword="true"/> and fails with <c>ResourceLimitExceededException</c> otherwise.
/// </para>
/// </remarks>
public sealed record BlobStoreOptions
{
    /// <summary>The default of <see cref="MaxInMemoryBytes"/>: 128 MiB.</summary>
    public const long DefaultMaxInMemoryBytes = 128L * 1024 * 1024;

    /// <summary>
    /// Gets the options with every member at its default: 128 MiB in memory, temporary files allowed, in the temporary directory of
    /// the system.
    /// </summary>
    public static BlobStoreOptions Default { get; } = new();

    /// <summary>
    /// Gets the most bytes of blob content that the store keeps in memory at one time. The default is
    /// <see cref="DefaultMaxInMemoryBytes"/>; zero sends every copied blob to a temporary file (or fails when those are not allowed).
    /// It must not be negative.
    /// </summary>
    public long MaxInMemoryBytes { get; init; } = DefaultMaxInMemoryBytes;

    /// <summary>
    /// Gets a value that tells whether blobs that do not fit in <see cref="MaxInMemoryBytes"/> may be written to temporary files.
    /// The default is <see langword="true"/>. When it is <see langword="false"/> the store never creates a file.
    /// </summary>
    public bool AllowTemporaryFiles { get; init; } = true;

    /// <summary>
    /// Gets the directory of the temporary files, or <see langword="null"/> (the default) for the temporary directory of the system.
    /// The directory must exist when the first blob is spilled; the store does not create it.
    /// </summary>
    public string? TemporaryDirectory { get; init; }

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="MaxInMemoryBytes"/> is negative, or <see cref="TemporaryDirectory"/> is empty, white space or contains an invalid
    /// character; <see cref="ArgumentException.ParamName"/> is the name of the property.
    /// </exception>
    public void Validate()
    {
        if (MaxInMemoryBytes < 0)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must not be negative, but is {MaxInMemoryBytes}."),
                nameof(MaxInMemoryBytes));
        }

        if (TemporaryDirectory is { } directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("The value must not be empty or white space; use null for the system temporary directory.", nameof(TemporaryDirectory));
            }

            if (directory.AsSpan().IndexOfAny(Path.GetInvalidPathChars()) >= 0)
            {
                throw new ArgumentException("The value contains a character that is not allowed in a path.", nameof(TemporaryDirectory));
            }
        }
    }
}
