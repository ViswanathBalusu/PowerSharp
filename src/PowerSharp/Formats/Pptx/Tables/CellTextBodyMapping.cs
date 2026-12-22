// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.RichText;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>
/// Maps the <c>a:txBody</c> of a table cell to the <see cref="TableCell.TextBody"/> of the cell and back (spec 13 SR-TBL-008, SR-TBL-009, FR-TBL-007, FR-TBL-101; spec 11
/// section 5.4, T13.19.01): the chapter 11 side of the two seams of the table mappers, <see cref="TableReader.TextBodyReader"/> (<see cref="Read"/>) and
/// <see cref="TableWriter.TextBodies"/> (this object).
/// </summary>
/// <remarks>
/// <para>
/// <b>Read.</b> <see cref="Read"/> is a <see cref="CellTextBodyReader"/>: it reads the element with <see cref="TextBodyReader"/> and stores the body in the cell. What
/// the text model cannot hold (the warp guides of <c>a:bodyPr</c>, which elements were present in the file, the extensions of hyperlinks) is kept with the body, as the
/// owner of a body does (AP2), for <see cref="Write"/>. Hyperlinks need the relationships of the part, so a mapper made without a read host declines every body, which
/// leaves it to <see cref="TableCell.PreservedTextBody"/>. A cell whose file had no <c>a:txBody</c> gets an empty body from <see cref="CreateEmpty"/>, which
/// <see cref="TableReader"/> calls for a reader that is registered.
/// </para>
/// <para>
/// <b>Write.</b> The body goes out through <see cref="TextBodyWriter"/> as <c>a:txBody</c>, with the details that were kept at the read, so that a table that was not edited
/// is written as it was read, hyperlinks, unknown attributes and children and extensions included. The relationships of the hyperlinks come from the host that the mapper
/// was made with, or else from <see cref="ShapeTreeWriteSeams.Hyperlinks"/> of the shape-tree writer.
/// </para>
/// <para>
/// <b>Registration (T21.22.03).</b> Where the page mappers make the table mappers of a part: <c>new TableReader(blipHost, nonVisual, transforms) { TextBodyReader = mapping.Read }</c>
/// and <c>new TableWriter(blipHost) { TextBodies = mapping }</c>, with <c>mapping = new CellTextBodyMapping(hyperlinkHost, hyperlinkHost)</c> over the
/// <see cref="RelationshipHyperlinkHost"/> of the part (it is both a read and a write host); one object serves a part, on one thread. The list style mapper of T11.04.01
/// is passed as the two optional delegates.
/// </para>
/// </remarks>
internal sealed class CellTextBodyMapping : ICellTextBodyWriter
{
    private const string DrawingMlPrefix = "a";

    // What the read of a body kept beside it, by body: the key lives as long as the body does, and a body that the user replaced has no entry.
    private static readonly ConditionalWeakTable<TextBody, TextBodyReadResult> s_details = [];

    private readonly IHyperlinkReadHost? _readHost;
    private readonly IHyperlinkWriteHost? _writeHost;
    private readonly ListStyleElementReader? _listStyleReader;
    private readonly ListStyleElementWriter? _listStyleWriter;
    private readonly IBlipReadHost? _imageReadHost;
    private readonly IBlipWriteHost? _imageWriteHost;

    /// <summary>Initializes the mapper of the cell text of one part.</summary>
    /// <param name="readHost">The relationships of the part that is read, which the hyperlinks of the text need, or <see langword="null"/> for a mapper that does not read.</param>
    /// <param name="writeHost">
    /// The relationships of the part that is written, or <see langword="null"/> to take <see cref="ShapeTreeWriteSeams.Hyperlinks"/>; a body without hyperlinks needs neither.
    /// </param>
    /// <param name="listStyleReader">The reader of <c>a:lstStyle</c> (T11.04.01), or <see langword="null"/> to keep the element as raw XML.</param>
    /// <param name="listStyleWriter">The writer of <c>a:lstStyle</c> (T11.04.01), or <see langword="null"/> to write back the raw XML.</param>
    /// <param name="imageReadHost">The images of the part that is read, for picture bullets (<c>a:buBlip</c>), or <see langword="null"/> to keep the element as raw XML.</param>
    /// <param name="imageWriteHost">The images of the part that is written, which a picture bullet of the model needs.</param>
    public CellTextBodyMapping(
        IHyperlinkReadHost? readHost,
        IHyperlinkWriteHost? writeHost = null,
        ListStyleElementReader? listStyleReader = null,
        ListStyleElementWriter? listStyleWriter = null,
        IBlipReadHost? imageReadHost = null,
        IBlipWriteHost? imageWriteHost = null)
    {
        _readHost = readHost;
        _writeHost = writeHost;
        _listStyleReader = listStyleReader;
        _listStyleWriter = listStyleWriter;
        _imageReadHost = imageReadHost;
        _imageWriteHost = imageWriteHost;
    }

    /// <summary>
    /// Reads the <c>a:txBody</c> that the reader is on into the text body of <paramref name="cell"/>: the <see cref="CellTextBodyReader"/> of this mapper.
    /// </summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:txBody</c>.</param>
    /// <param name="cell">The cell, which has no body yet; the current frame of the recorder targets it.</param>
    /// <returns><see langword="true"/> when the body was read; <see langword="false"/>, before anything was read, for a mapper without a read host.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The text of the body exceeds a limit.</exception>
    public bool Read(ShapeReadServices services, PptxPartReader reader, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(cell);
        if (_readHost is null)
        {
            return false;
        }

        TextBody body = TextBodyReader.Read(services.Context, reader, _readHost, out TextBodyReadResult details, services.Recorder, _listStyleReader, _imageReadHost);
        ((ITextBodyOwner)cell).SetTextBody(body);
        s_details.AddOrUpdate(body, details);
        return true;
    }

    /// <summary>
    /// Gives <paramref name="cell"/> the body of a cell that the file had none for (FR-TBL-007): one empty paragraph and no declared properties, clean as a body that was read is.
    /// </summary>
    /// <param name="cell">The cell, which has no body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cell"/> is <see langword="null"/>.</exception>
    public static void CreateEmpty(TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var body = new TextBody();
        body.MarkLayoutClean();
        ((ITextBodyOwner)cell).SetTextBody(body);
    }

    /// <summary>Gets what the read of a body kept beside it.</summary>
    /// <param name="body">The body.</param>
    /// <returns>The details, or <see langword="null"/> for a body that was not read by <see cref="Read"/>.</returns>
    internal static TextBodyReadResult? GetDetails(TextBody body)
    {
        return s_details.TryGetValue(body, out TextBodyReadResult? details) ? details : null;
    }

    /// <summary>Sets what is kept for a body that was cloned from one that was read.</summary>
    /// <param name="body">The clone.</param>
    /// <param name="details">The details of the clone.</param>
    internal static void SetDetails(TextBody body, TextBodyReadResult details)
    {
        s_details.AddOrUpdate(body, details);
    }

    /// <inheritdoc/>
    public bool HasTextBody(TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return cell.TextBody is not null;
    }

    /// <inheritdoc/>
    public void Plan(PreservedXmlEmitter emitter, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.TextBody is { } body)
        {
            TextBodyWriter.Plan(emitter, body);
        }
    }

    /// <inheritdoc/>
    public void RegisterNamespaces(NamespaceOrder namespaces, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.TextBody is { } body)
        {
            TextBodyWriter.RegisterNamespaces(namespaces, body);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">The text holds a hyperlink and neither this mapper nor the shape-tree writer has a hyperlink host.</exception>
    public void Write(ShapeWriteServices services, TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(cell);
        if (cell.TextBody is not { } body)
        {
            return;
        }

        PptxXmlWriter writer = services.Writer;
        TextBodyWriter.Write(
            writer,
            writer.Scope,
            writer.PartName,
            DrawingMlPrefix,
            body,
            GetWriteHost(services, body, cell),
            services.Emitter,
            GetDetails(body),
            _listStyleWriter,
            DrawingMlPrefix,
            imageHost: _imageWriteHost);
    }

    private IHyperlinkWriteHost GetWriteHost(ShapeWriteServices services, TextBody body, TableCell cell)
    {
        IHyperlinkWriteHost? host = _writeHost ?? services.Seams.Hyperlinks;
        if (host is not null)
        {
            return host;
        }

        using (IEnumerator<HyperlinkUse> uses = HyperlinkQuery.OfTextBody(body, null).GetEnumerator())
        {
            if (uses.MoveNext())
            {
                throw new InvalidOperationException(
                    "Cannot write the hyperlinks of " + cell.DiagnosticName + ": the writer has no hyperlink host (ShapeTreeWriteSeams.Hyperlinks).");
            }
        }

        return NoHyperlinks.Instance;
    }

    // The host of a body without hyperlinks, which asks it for nothing.
    private sealed class NoHyperlinks : IHyperlinkWriteHost
    {
        public static NoHyperlinks Instance { get; } = new();

        public string AddExternalRelationship(string target)
        {
            throw Refused();
        }

        public string? AddSlideRelationship(Slide slide)
        {
            throw Refused();
        }

        public uint? GetCustomShowId(CustomShow show)
        {
            throw Refused();
        }

        public string AddAudioRelationship(HyperlinkSound sound)
        {
            throw Refused();
        }

        private static InvalidOperationException Refused()
        {
            return new InvalidOperationException("A text body without hyperlinks asked for a hyperlink relationship.");
        }
    }
}
