// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using PowerSharp.Security;

namespace PowerSharp.Conversion;

/// <summary>One of the presentations of a merge (spec 34 section 3.2, FR-LOW-040). It has a path, a stream or a loaded presentation, and only one of them.</summary>
/// <param name="Path">The path of a file.</param>
/// <param name="Stream">A stream, read from its position. It is not closed.</param>
/// <param name="Presentation">A loaded presentation. It is not changed.</param>
/// <param name="Password">The password of the file or stream, or <see langword="null"/>. The caller disposes it after the merge. The text of the record does not show it.</param>
/// <param name="Slides">The slides to take, or <see langword="null"/> for all. Hidden slides are taken too and stay hidden.</param>
/// <param name="SectionName">The name of the section of the slides (<see cref="MergeOptions.SectionPerSource"/>), or <see langword="null"/> for the name of the file without its extension.</param>
public sealed record MergeSource(
    string? Path = null, Stream? Stream = null, Presentation? Presentation = null, SecretValue? Password = null, SlideSelection? Slides = null, string? SectionName = null)
{
    /// <summary>Checks the source.</summary>
    /// <exception cref="ArgumentException">There is not exactly one of path, stream and presentation, or a loaded presentation has a password.</exception>
    public void Validate()
    {
        if (Path is { Length: 0 })
        {
            throw new ArgumentException("The path of a source is empty.", nameof(Path));
        }

        if ((Path is null ? 0 : 1) + (Stream is null ? 0 : 1) + (Presentation is null ? 0 : 1) != 1)
        {
            throw new ArgumentException("A source of a merge has a path, a stream or a presentation, and only one of them.");
        }

        if (Stream is { CanRead: false })
        {
            throw new ArgumentException("The stream of a source cannot be read.", nameof(Stream));
        }

        if (Presentation is not null && Password is not null)
        {
            throw new ArgumentException("A presentation that is loaded needs no password.", nameof(Password));
        }
    }

    /// <summary>Gets the name of the source in results and for its section.</summary>
    /// <param name="index">Its position among the sources, from 0.</param>
    internal string NameOf(int index)
    {
        string? name = SectionName ?? (Path is null ? null : System.IO.Path.GetFileNameWithoutExtension(Path));
        return string.IsNullOrEmpty(name) ? FormattableString.Invariant($"Source {index + 1}") : name;
    }

    // Without the password, and without a call into the stream or the presentation.
    private bool PrintMembers(StringBuilder builder)
    {
        _ = builder.Append("Path = ").Append(Path)
            .Append(", Stream = ").Append(Stream is null ? "no" : "yes")
            .Append(", Presentation = ").Append(Presentation is null ? "no" : "yes")
            .Append(", Password = ").Append(Password is null ? "no" : "yes")
            .Append(", Slides = ").Append(Slides?.ToString())
            .Append(", SectionName = ").Append(SectionName);
        return true;
    }
}
