// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Formats;

/// <summary>
/// Writes a copy of a document in which only the property parts differ (spec 07 FR-DOM-307): the per-format half of the contract of
/// <c>Presentation.UpdateProperties</c>. E21 implements it for the PPTX family (spec 21 FR-PPTX-261, task T21.12.02); <see cref="PropertyUpdaterTable"/>
/// lists the implementations.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PropertyUpdater"/> does everything that does not depend on the format: it detects the format from the content, classifies the
/// encryption, refuses a rights-managed document, finds the password of an encrypted document, reads the properties with the inspector of the format
/// (<see cref="IPresentationInspector.ReadProperties"/>), applies the caller's edit to them exactly once and reports <c>PS0722</c> for a signed
/// document. What is left to the updater is the writing: it receives the edited properties and writes the copy.
/// </para>
/// <para>
/// An updater holds no state between calls and is safe to call from several threads at the same time. It reads the original from
/// <see cref="InspectionContext.Source"/> and does not dispose it, writes only to the output stream and does not dispose that either, and
/// works within the limits of <see cref="InspectionContext.Scope"/>.
/// </para>
/// </remarks>
internal interface IPropertyUpdater
{
    /// <summary>Gets the formats this updater handles; never <see cref="DocumentFormat.Unknown"/>, and the list does not change.</summary>
    IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>
    /// Writes a copy of the document to <paramref name="output"/> in which the property parts hold <paramref name="properties"/> and nothing else
    /// differs (FR-DOM-307): a part that is added also adds its content-type and relationship entries.
    /// </summary>
    /// <param name="context">
    /// The original document. <see cref="InspectionContext.Source"/> is positioned at its start. For an encrypted document it is the encrypted
    /// container, <see cref="InspectionContext.Password"/> holds the password that the verifier accepted (the updater decrypts with it, encrypts the
    /// copy again and does not keep it), and <see cref="InspectionContext.Format"/> is the family of an encrypted OOXML package.
    /// </param>
    /// <param name="properties">
    /// The properties after the caller's edit: the set that <see cref="IPresentationInspector.ReadProperties"/> returned, as the edit changed it. The
    /// updater writes it as it is.
    /// </param>
    /// <param name="output">The writable stream that receives the copy at its current position; the updater does not close it.</param>
    /// <remarks>
    /// An updater that learns that the document is signed in a way the dispatcher cannot (an encrypted package hides its signatures) reports it with
    /// <see cref="PropertyUpdater.ReportSignatureInvalidated"/>.
    /// </remarks>
    void Update(InspectionContext context, DocumentProperties properties, Stream output);
}
