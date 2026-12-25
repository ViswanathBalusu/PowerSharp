// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Resources;
using PowerSharp.Security;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// What a save as ODF does with the document signatures of the loaded file (T23.15.02, FR-ODP-361, FR-ODP-395): they are kept only when every signed file is written
/// byte for byte, which is the case when the loaded file itself is written again; otherwise they are left out and PS2334 is reported.
/// </summary>
/// <remarks>
/// <para>
/// A document signature refers to every file of the package, also to the manifest, and a save makes the parts anew. So one changed text invalidates the signature, and there
/// is no form of a save between "the file as it was" and "no signature". The file is written again only when nothing asks for anything else: the presentation has the
/// version that it had after the load, the format is that of the file, and no option names slides, properties, another edition or other content.
/// </para>
/// <para>
/// Writing the file again says nothing about the signature: one that was not valid before is not valid afterwards, and
/// <see cref="SignatureCollection.Verify"/> says so in both files.
/// </para>
/// </remarks>
internal static class SignaturePolicy
{
    private static readonly OdpSaveOptions s_defaults = new();

    /// <summary>Finds the loaded file when a save may write it again as it is.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="format">The format of the save.</param>
    /// <returns>The file, or <see langword="null"/> when there is no signature to keep or the save has to make the document anew.</returns>
    internal static IBlobSource? FindUnchangedFile(Presentation presentation, SaveOptions options, DocumentFormat format)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        return presentation.OdfSource?.SignedFile is { } file
            && presentation.SourceFormat == format
            && presentation.LoadedVersion == presentation.Version
            && presentation.ExistingSecurity is not ({ HasPassword: true } or { Signatures.KeepsFileSignatures: false })
            && options.Odp.Encryption.OpenPgpRecipients.Count == 0
            && !PropertyUpdatePolicy.RemovesPersonalInfo(presentation)
            && !ChangesContent(options)
            ? presentation.Blobs.Get(file)
            : null;
    }

    /// <summary>Ends a save that would leave out a signature when the caller asked for that (<see cref="SignatureSavePolicy.Fail"/>).</summary>
    /// <param name="report">What the save loses.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="format">The format of the save; a flat document cannot have a signature, so its save is a conversion and not refused.</param>
    /// <exception cref="InvalidOperationException">A signature would be left out.</exception>
    internal static void RequireKept(ConversionReport report, SaveOptions options, DocumentFormat format)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(options);
        if (options.Security.Signatures != SignatureSavePolicy.Fail || format == DocumentFormat.Fodp)
        {
            return;
        }

        foreach (ConversionLoss loss in report.Losses)
        {
            if (loss.Code == DiagnosticDescriptors.DocumentSignaturesRemovedBecauseContentChanged.Code.Value)
            {
                throw new InvalidOperationException("Saving would invalidate the digital signatures of the OpenDocument file, and SaveOptions.Security.Signatures is Fail. Nothing was written.");
            }
        }
    }

    // What does not change the file: the loss policy, the collector, and the cipher of a document that is not encrypted.
    private static bool ChangesContent(SaveOptions options)
    {
        OdpSaveOptions odp = options.Odp with
        {
            Flat = false,
            Template = false,
            LossPolicy = s_defaults.LossPolicy,
            ReportCollector = null,
            Encryption = s_defaults.Encryption,
        };
        return options.Slides is not null || options.UpdateModifiedTime || options.IncrementRevision || options.Statistics == StatisticsPolicy.Always
            || options.LinkedResources != LinkedResourceSavePolicy.KeepLinks || odp != s_defaults;
    }
}
