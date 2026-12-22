// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.FlatOpc;

/// <summary>
/// Writes an <see cref="OpcPackage"/> as a flat OPC document, the single-file XML form of a package that Office saves as "PowerPoint XML
/// Presentation" (spec 06 sections 4.16 and 6.14; FR-PKG-384, FR-PKG-385, SR-PKG-011, SR-PKG-016). It is the counterpart of
/// <see cref="FlatOpcReader"/>: a package that is read from a flat document and written again has the same parts, content types and relationships.
/// </summary>
/// <remarks>
/// <para>
/// The document is UTF-8 without a byte order mark and starts with <c>&lt;?xml version="1.0" standalone="yes"?&gt;</c>, the processing instruction
/// <c>&lt;?mso-application progid="PowerPoint.Show"?&gt;</c> and the root <c>pkg:package</c>, with the elements and attributes of the flat OPC namespace
/// (<c>http://schemas.microsoft.com/office/2006/xmlPackage</c>, prefix <c>pkg</c>). The parts follow in the order of the ZIP writer without
/// <c>[Content_Types].xml</c> (FR-PKG-185, FR-PKG-384): <c>/_rels/.rels</c> when the package has package relationships, then the parts that the caller
/// lists, in its order, and the other parts in package order, each part followed at once by its relationships part, which is written only when the
/// part has relationships (FR-PKG-161); <see cref="PackageWriteOptions.RelationshipsBeforeSourcePart"/> puts it in front of its part instead. There is no content-types stream; every <c>pkg:part</c> carries its <c>pkg:name</c> and <c>pkg:contentType</c>
/// (<see cref="OpcPart.ContentType"/>).
/// </para>
/// <para>
/// A part whose content type is an XML media type (<c>application/xml</c> or <c>text/xml</c>, or an <c>application</c> or <c>text</c> type whose
/// subtype ends with <c>+xml</c>, which covers every relationships part) and whose content is a well-formed XML document with DTDs prohibited is
/// written as <c>pkg:xmlData</c> (FR-PKG-385): its root element with all that is under it, with the declaration, and any comments or processing
/// instructions outside the root element, left out (SR-PKG-016). Any other part, and an XML part whose content is not such a document (damaged,
/// empty, or with a DTD), is written as <c>pkg:binaryData</c>: base64 in lines of 76 characters, separated by a line feed, so that every byte is kept.
/// An XML part is read twice, the first time to decide which of the two forms it gets, so that the choice is made before its first byte is written.
/// <c>pkg:compression</c> and <c>pkg:padding</c> are written only for a part that had them in the flat document it was read from, with the values it
/// had (FR-PKG-385); the writer never invents them. The text of the document is the same for the same package on every run and in every culture.
/// </para>
/// <para>
/// Content is streamed: a binary part is encoded in chunks and an XML part is copied node by node, so no part is held in memory as a whole. The XML
/// of a part is read through the safe XML reader stack, so <c>MaxXmlPartBytes</c> applies to each <c>pkg:xmlData</c> element and the XML limits apply
/// to its content (FR-PKG-387, FR-PKG-523); a package that is too large for them fails the save rather than being written in the binary form.
/// </para>
/// </remarks>
public static class FlatOpcWriter
{
    /// <summary>Writes a package as a flat OPC document to a stream.</summary>
    /// <param name="package">The package to write. It is not changed; <see cref="OpcPackage.IsModified"/> keeps its value.</param>
    /// <param name="output">The writable stream that receives the document from its current position. It is neither sought nor closed, and it must not be the stream that the package reads its parts from.</param>
    /// <param name="options">The options of the save. Only their validity matters here: the members of the ZIP container and of verbatim copying do not apply to a flat document.</param>
    /// <param name="partOrder">
    /// The parts that come first, in this order, as the format writer wants them (chapter 21 gives the PPTX order), or <see langword="null"/> (or
    /// empty) for package order. Every name must be a part of <see cref="OpcPackage.Parts"/>, each at most once; relationships parts are not listed,
    /// since each follows its source part.
    /// </param>
    /// <param name="scope">
    /// The operation of the save: limits, diagnostics, cancellation and progress. The save begins a <see cref="Primitives.Progress.ProgressPhase.Writing"/>
    /// phase of weight 1 that counts bytes, so an operation holds one save.
    /// </param>
    /// <remarks>
    /// Before the first byte is written the arguments are checked and the relationships part of every part is read, so that those failures leave
    /// <paramref name="output"/> untouched. A failure later leaves an incomplete document in <paramref name="output"/>. A write stream of a part that
    /// is still open is not part of the save: the previous content of the part is written. The package layer never opens a path; a save to a file goes
    /// through the atomic path save of chapter 05 (FR-PKG-191), with this method inside its callback.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partOrder"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> is not writable or is the stream that the package reads from; <paramref name="options"/> is invalid
    /// (<see cref="PackageWriteOptions.Validate"/>); <paramref name="partOrder"/> holds <c>default</c>, a name that is not a part of the package, or a
    /// part twice; or the progress of <paramref name="scope"/> has no weight left for the Writing phase (<see cref="ArgumentOutOfRangeException"/>).
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The package or <paramref name="scope"/> was disposed, or content or relationships must still be read from the source and the operation that the
    /// package was opened in has ended.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part that was not read yet, the XML of a part, or its content exceeds a limit (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The content of a part cannot be decompressed (PS0610), or the XML of a part reaches a character that XML 1.0 forbids after it was accepted (PS0692).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static void Write(OpcPackage package, Stream output, PackageWriteOptions options, IReadOnlyList<PartName>? partOrder, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        options.Validate();
        package.ThrowIfNotSavableTo(output);
        List<OpcPart> order = PackageWriter.PrepareOrder(package, partOrder, scope);
        new FlatOpcWriteSession(package, order, options.RelationshipsBeforeSourcePart, scope).Write(output);
    }
}
