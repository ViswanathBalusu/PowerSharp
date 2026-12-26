// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Security;

namespace PowerSharp.Formats;

/// <summary>Copies a presentation through a file in memory: the copy has the same refs and shares nothing with the original.</summary>
internal static class InMemoryCopy
{
    /// <summary>Makes a copy that the caller may change.</summary>
    /// <param name="presentation">The presentation, which stays as it is.</param>
    /// <param name="layout">The services of the save, or <see langword="null"/> for none.</param>
    /// <param name="cancellationToken">Cancels the copy.</param>
    /// <returns>The copy, which belongs to the caller. It is no less protected than the original: a save of it needs the same password, or the same decision about OpenPGP recipients (FR-ODP-349).</returns>
    public static Presentation Of(Presentation presentation, LayoutServices? layout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        using var stream = new MemoryStream();
        DocumentFormat format = presentation.VbaProject is null ? DocumentFormat.Pptx : DocumentFormat.Pptm;
        SaveOptions options = layout is null ? new SaveOptions() : new SaveOptions { Layout = layout };
        presentation.SaveAsync(stream, format, options, FormatTable.BuiltIn, cancellationToken, isCopyInMemory: true).AsTask().GetAwaiter().GetResult();
        cancellationToken.ThrowIfCancellationRequested();
        SecuritySettings? security = presentation.ExistingSecurity;
        var copy = Presentation.Load(stream.ToArray(), new LoadOptions { Password = security?.Password, Fonts = presentation.LoadedFonts });
        if (security is { WasEncryptedToOpenPgp: true })
        {
            copy.Security.RecordOpenPgp();
        }

        return copy;
    }
}
