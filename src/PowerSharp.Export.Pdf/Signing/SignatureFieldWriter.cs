// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// Writes the invisible signature field of a document (spec 27 FR-PDF-461, FR-PDF-462; ISO 32000-2 section 12.8): the field with its widget on the first page, the
/// signature dictionary with placeholders, and the interactive form.
/// </summary>
/// <remarks>
/// A document time-stamp has a field of its own. It is written without a value, and the incremental update that signs it writes the field again with one, so that no
/// page changes after the first signature.
/// </remarks>
internal sealed class SignatureFieldWriter
{
    /// <summary>The name of the field of the signature.</summary>
    public const string SignatureName = "Signature1";

    /// <summary>The name of the field of the document time-stamp.</summary>
    public const string TimestampName = "Signature2";

    // Print and Locked: PDF/A wants the first, and nobody moves what cannot be seen.
    private const int AnnotationFlags = 132;

    // SignaturesExist and AppendOnly.
    private const int FormFlags = 3;

    private readonly PdfObjectWriter _objects;
    private readonly PdfSignatureFieldSettings _settings;
    private readonly PdfDateForm _dateForm;
    private readonly int _dictionary;
    private readonly int _field;
    private int _appearance;
    private int _page;
    private int? _timestampKey;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="dateForm">The form of the signing time.</param>
    public SignatureFieldWriter(PdfObjectWriter objects, PdfSignatureFieldSettings settings, PdfDateForm dateForm)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(settings);
        _objects = objects;
        _settings = settings;
        _dateForm = dateForm;
        _field = objects.AllocateObjectNumber();
        _dictionary = objects.AllocateObjectNumber();
        TimestampField = settings.HasDocumentTimestamp ? objects.AllocateObjectNumber() : 0;
    }

    /// <summary>Gets the object number of the field of the document time-stamp, or 0.</summary>
    public int TimestampField { get; }

    /// <summary>Gets the room for a signature in bytes.</summary>
    public int ReservedBytes => _settings.ReservedBytes;

    /// <summary>Writes the fields, which are their own widgets, for the first page.</summary>
    /// <param name="packer">Writes the objects.</param>
    /// <param name="page">The object number of the page.</param>
    /// <param name="structure">
    /// The structure tree, whose page is still open, or <see langword="null"/> to leave the widgets out of it. PDF 1.x puts each in a <c>Form</c> element (ISO 14289-1
    /// section 7.18.4); in PDF 2.0 a widget without an area is an artifact, which has no element (ISO 14289-2 section 8.9.2).
    /// </param>
    /// <param name="appearance">The object number of an empty appearance, which PDF/A-1 wants of every field, or 0.</param>
    /// <returns>The object numbers of the annotations.</returns>
    public int[] WriteFields(ObjectStreamPacker packer, int page, PdfStructureBuilder? structure, int appearance)
    {
        ArgumentNullException.ThrowIfNull(packer);
        _page = page;
        _appearance = appearance;
        PdfValueWriter values = packer.BeginObject(_field, ObjectStreamExclusion.SignatureField);
        WriteField(values, SignatureName, _dictionary, Tag(structure, _field, "Signature"));
        packer.EndObject();
        if (TimestampField == 0)
        {
            return [_field];
        }

        _timestampKey = Tag(structure, TimestampField, "Document time-stamp");
        values = packer.BeginObject(TimestampField, ObjectStreamExclusion.SignatureField);
        WriteField(values, TimestampName, 0, _timestampKey);
        packer.EndObject();
        return [_field, TimestampField];
    }

    /// <summary>Writes the signature dictionary, after the last page.</summary>
    /// <returns>The places to fill in.</returns>
    public SignaturePlaceholder WriteDictionary()
    {
        PdfValueWriter values = _objects.BeginObject(_dictionary);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Sig"u8);
        SignaturePlaceholder places = WritePlaceholders(_objects, "ETSI.CAdES.detached"u8, _settings.ReservedBytes);
        values.WriteName("M"u8);
        values.WriteDate(_settings.SigningTime, _dateForm);
        WriteText(values, "Reason"u8, _settings.Reason);
        WriteText(values, "Location"u8, _settings.Location);
        WriteText(values, "ContactInfo"u8, _settings.ContactInfo);
        values.EndDictionary();
        _objects.EndObject();
        return places;
    }

    /// <summary>Writes the interactive form.</summary>
    /// <param name="packer">Writes the object.</param>
    /// <returns>Its object number.</returns>
    public int WriteForm(ObjectStreamPacker packer)
    {
        ArgumentNullException.ThrowIfNull(packer);
        int number = _objects.AllocateObjectNumber();
        PdfValueWriter values = packer.BeginObject(number);
        values.BeginDictionary();
        values.WriteName("Fields"u8);
        values.BeginArray();
        values.WriteReference(_field);
        if (TimestampField != 0)
        {
            values.WriteReference(TimestampField);
        }

        values.EndArray();
        values.WriteName("SigFlags"u8);
        values.WriteInteger(FormFlags);
        values.EndDictionary();
        packer.EndObject();
        return number;
    }

    /// <summary>Writes the field of the document time-stamp again, with its value.</summary>
    /// <param name="objects">The object layer of the update.</param>
    /// <param name="dictionary">The object number of the time-stamp dictionary.</param>
    public void WriteTimestampField(PdfObjectWriter objects, int dictionary)
    {
        ArgumentNullException.ThrowIfNull(objects);
        WriteField(objects.BeginObject(TimestampField), TimestampName, dictionary, _timestampKey);
        objects.EndObject();
    }

    /// <summary>Writes the entries that a signature and a document time-stamp share, with room for the values that are known later.</summary>
    /// <param name="objects">The object layer, with the open dictionary.</param>
    /// <param name="subFilter">The encoding of the contents.</param>
    /// <param name="reservedBytes">The room for the contents.</param>
    /// <returns>The places to fill in.</returns>
    public static SignaturePlaceholder WritePlaceholders(PdfObjectWriter objects, ReadOnlySpan<byte> subFilter, int reservedBytes)
    {
        ArgumentNullException.ThrowIfNull(objects);
        PdfValueWriter values = objects.Values;
        values.WriteName("Filter"u8);
        values.WriteName("Adobe.PPKLite"u8);
        values.WriteName("SubFilter"u8);
        values.WriteName(subFilter);
        values.WriteName("ByteRange"u8);
        long range = objects.Output.Position;
        values.BeginArray();
        for (int i = 0; i < 4; i++)
        {
            values.WriteInteger(0);
        }

        Span<byte> blanks = stackalloc byte[SignaturePlaceholder.RangePadding];
        blanks.Fill((byte)' ');
        objects.Output.Write(blanks);
        values.EndArray();
        values.WriteName("Contents"u8);
        long contents = objects.Output.Position;
        values.WriteHexString(new byte[reservedBytes], encrypt: false);
        return new SignaturePlaceholder(range, contents, reservedBytes);
    }

    private static int? Tag(PdfStructureBuilder? structure, int annotation, string text)
    {
        if (structure is null)
        {
            return null;
        }

        structure.Open(new StructureTag(StructureRole.Annot, alternateText: text), typeName: "Form");
        int key = structure.AddAnnotation(annotation);
        structure.Close();
        return key;
    }

    private void WriteField(PdfValueWriter values, string name, int value, int? key)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Annot"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Widget"u8);
        values.WriteName("FT"u8);
        values.WriteName("Sig"u8);
        values.WriteName("T"u8);
        values.WriteTextString(name);

        // ISO 14289-1 section 7.18.4: what assistive technology calls the field.
        values.WriteName("TU"u8);
        values.WriteTextString(name == SignatureName ? "Signature" : "Document time-stamp");
        if (value != 0)
        {
            values.WriteName("V"u8);
            values.WriteReference(value);
        }

        values.WriteName("Rect"u8);
        values.BeginArray();
        for (int i = 0; i < 4; i++)
        {
            values.WriteInteger(0);
        }

        values.EndArray();
        values.WriteName("F"u8);
        values.WriteInteger(AnnotationFlags);
        values.WriteName("P"u8);
        values.WriteReference(_page);
        if (_appearance != 0)
        {
            values.WriteName("AP"u8);
            values.BeginDictionary();
            values.WriteName("N"u8);
            values.WriteReference(_appearance);
            values.EndDictionary();
        }

        if (key is { } parent)
        {
            values.WriteName("StructParent"u8);
            values.WriteInteger(parent);
        }

        values.EndDictionary();
    }

    private static void WriteText(PdfValueWriter values, ReadOnlySpan<byte> key, string? text)
    {
        if (!string.IsNullOrEmpty(text))
        {
            values.WriteName(key);
            values.WriteTextString(text);
        }
    }
}
