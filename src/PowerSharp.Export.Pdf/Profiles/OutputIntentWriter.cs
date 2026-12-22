// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Pdf.Color;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>Writes the output intent of a PDF/A file: the generated sRGB profile, which gives the device colors their meaning (spec 27 FR-PDF-300, SR-PDF-007; ISO 19005-1 section 6.2.2).</summary>
internal static class OutputIntentWriter
{
    /// <summary>Writes the profile stream and the output intent.</summary>
    /// <param name="objects">The object layer.</param>
    /// <param name="streams">The stream writer.</param>
    /// <param name="packer">The packer of the document, which decides where the dictionary goes.</param>
    /// <returns>The object number of the output intent, for <c>/OutputIntents</c> of the catalog.</returns>
    public static int Write(PdfObjectWriter objects, PdfStreamWriter streams, ObjectStreamPacker packer)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(packer);
        int intent = objects.AllocateObjectNumber();
        int profile = objects.AllocateObjectNumber();
        PdfValueWriter values = packer.BeginObject(intent);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("OutputIntent"u8);
        values.WriteName("S"u8);
        values.WriteName("GTS_PDFA1"u8);
        values.WriteName("OutputConditionIdentifier"u8);
        values.WriteTextString(SrgbProfileGenerator.Description);
        values.WriteName("Info"u8);
        values.WriteTextString(SrgbProfileGenerator.Description);
        values.WriteName("RegistryName"u8);
        values.WriteTextString("http://www.color.org");
        values.WriteName("DestOutputProfile"u8);
        values.WriteReference(profile);
        values.EndDictionary();
        packer.EndObject();
        _ = streams.Write(profile, SrgbProfileGenerator.Profile.Span, PdfStreamFilter.Flate, 0, static (entries, _) =>
        {
            entries.WriteName("N"u8);
            entries.WriteInteger(SrgbProfileGenerator.ComponentCount);
        });
        return intent;
    }
}
