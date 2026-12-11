// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The sandbox of the file-system resolver that <see cref="ResourceResolvers.FileSystem"/> creates (spec 05 section 3.5 and section 6.9,
/// FR-DIA-261 to FR-DIA-265): the directories it may read from and what it accepts on the way there.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. The defaults are the safe ones: no UNC paths, links only when
/// they stay inside the roots, and at most 256 MiB per file. The resolver copies what it needs when it is created, so changing the list
/// that was passed in afterwards has no effect.
/// </para>
/// <para>
/// A relative target that reaches the resolver without a base URI is read relative to the first root.
/// </para>
/// </remarks>
/// <param name="AllowedRoots">
/// The directories below which files may be read: absolute paths, at least one. Each is canonicalized once, when the resolver is created,
/// and its links are resolved then, so it should exist by that time. A file must lie below a root on a separator boundary: the root
/// <c>/data</c> allows <c>/data/a.png</c>, not <c>/data2/a.png</c>.
/// </param>
public sealed record FileSystemResolverOptions(IReadOnlyList<string> AllowedRoots)
{
    /// <summary>The default of <see cref="MaxBytes"/>: 256 MiB.</summary>
    public const long DefaultMaxBytes = 256L * 1024 * 1024;

    /// <summary>Gets the directories below which files may be read; never <see langword="null"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public IReadOnlyList<string> AllowedRoots { get; init; } = AllowedRoots ?? throw new ArgumentNullException(nameof(AllowedRoots));

    /// <summary>
    /// Gets a value that tells whether UNC paths (two leading separators, including <c>file://server/share</c> URIs) are allowed, as
    /// targets and as roots (FR-DIA-262). The default is <see langword="false"/>, because reaching a remote host can disclose the
    /// credentials of the process to it. A UNC path is still read only below an allowed root.
    /// </summary>
    public bool AllowUncPaths { get; init; }

    /// <summary>
    /// Gets a value that tells whether a path may pass through symbolic links, junctions and other name-surrogate reparse points below a
    /// root, as long as the final target lies inside a root (FR-DIA-264). The default is <see langword="true"/>; with
    /// <see langword="false"/> any link between a root and the file denies the request. A link whose final target lies outside every
    /// root is denied either way.
    /// </summary>
    public bool AllowLinksInsideRoots { get; init; } = true;

    /// <summary>
    /// Gets the largest file that the resolver serves, in bytes (FR-DIA-265). The default is <see cref="DefaultMaxBytes"/>. A larger file
    /// is denied before it is opened. It must be greater than zero. The byte limit of the request, which the resolution service sets from
    /// <c>MaxExternalResourceBytes</c>, applies as well.
    /// </summary>
    public long MaxBytes { get; init; } = DefaultMaxBytes;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="AllowedRoots"/> is <see langword="null"/> or empty, a root is <see langword="null"/>, empty, not an absolute path, holds a
    /// control character, an alternate data stream or a device name, or is a UNC path while <see cref="AllowUncPaths"/> is
    /// <see langword="false"/>; or <see cref="MaxBytes"/> is not positive. <see cref="ArgumentException.ParamName"/> is the name of the
    /// property.
    /// </exception>
    public void Validate()
    {
        if (AllowedRoots is null || AllowedRoots.Count == 0)
        {
            throw new ArgumentException("At least one root is required.", nameof(AllowedRoots));
        }

        foreach (string root in AllowedRoots)
        {
            PathProblem problem = root is null ? PathProblem.Empty : PathSafety.Check(root);
            if (problem == PathProblem.Unc && AllowUncPaths)
            {
                problem = PathProblem.None;
            }

            if (problem != PathProblem.None || !Path.IsPathFullyQualified(root!))
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"Every root must be an absolute directory path without control characters, streams or device names{(AllowUncPaths ? string.Empty : ", and not a UNC path")}."),
                    nameof(AllowedRoots));
            }
        }

        if (MaxBytes <= 0)
        {
            throw new ArgumentException(
                FormattableString.Invariant($"The value must be greater than zero, but is {MaxBytes}."),
                nameof(MaxBytes));
        }
    }
}
