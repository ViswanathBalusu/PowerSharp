// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Tags;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>
/// The standard structure namespace of PDF 2.0 (spec 27 FR-PDF-334, FR-PDF-441; ISO 32000-2 section 14.7.4 and annex L): one namespace dictionary, which the root of the
/// structure tree lists and every element names.
/// </summary>
internal sealed class StructureNamespaceWriter
{
    /// <summary>The name of the namespace.</summary>
    public const string Pdf20Namespace = "http://iso.org/pdf2/ssn";

    private readonly int _number;

    /// <summary>Creates the writer and numbers the namespace dictionary.</summary>
    /// <param name="objects">Allocates the object number.</param>
    public StructureNamespaceWriter(PdfObjectWriter objects)
    {
        _number = objects.AllocateObjectNumber();
    }

    /// <summary>Gets the structure type of a role: PDF 2.0 calls a note <c>FENote</c>; the other roles have the names of PDF 1.x.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The name without the solidus.</returns>
    public static string GetTypeName(StructureRole role)
    {
        return role == StructureRole.Note ? "FENote" : role.ToString();
    }

    /// <summary>Writes the <c>/NS</c> of an element.</summary>
    /// <param name="values">The open dictionary of the element.</param>
    public void WriteEntry(PdfValueWriter values)
    {
        values.WriteName("NS"u8);
        values.WriteReference(_number);
    }

    /// <summary>Writes the <c>/Namespaces</c> of the root.</summary>
    /// <param name="values">The open dictionary of the structure tree root.</param>
    public void WriteList(PdfValueWriter values)
    {
        values.WriteName("Namespaces"u8);
        values.BeginArray();
        values.WriteReference(_number);
        values.EndArray();
    }

    /// <summary>Writes the namespace dictionary.</summary>
    /// <param name="packer">Writes the object.</param>
    public void WriteDefinition(ObjectStreamPacker packer)
    {
        PdfValueWriter values = packer.BeginObject(_number);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Namespace"u8);
        values.WriteName("NS"u8);
        values.WriteTextString(Pdf20Namespace);
        values.EndDictionary();
        packer.EndObject();
    }
}
