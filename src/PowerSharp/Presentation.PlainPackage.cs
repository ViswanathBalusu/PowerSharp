// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;

namespace PowerSharp;

// The one way past the guard of Presentation.Security.cs: a package that a part of the library reads itself, such as a merge, which compares two decks by their files (FR-SEC-060, FR-ODP-349).
public sealed partial class Presentation
{
    /// <summary>
    /// Writes the presentation as a package without encryption and without the signatures that are asked for, whatever its security settings say. The content is for the library alone: the caller
    /// keeps it in memory, reads it and gives it to nobody. A presentation that is loaded from it gets the protection of this one with <see cref="Security.SecuritySettings.TakeProtectionOf"/>.
    /// </summary>
    /// <param name="stream">The stream in memory.</param>
    /// <param name="format">The format, one of the PPTX family.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">Cancels the save.</param>
    internal void WritePlainPackage(Stream stream, DocumentFormat format, SaveOptions? options = null, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        RequireWholeDocument();
        SaveOptions effective = Resolve(options);
        FitText(effective, cancellationToken);
        EmbedFonts(format, effective, cancellationToken);
        PptxPresentationSaver.SaveCopy(this, stream, effective, cancellationToken, format);
    }
}
