// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Export.Pdf.Attachments;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Structure;

/// <summary>Gives the Formula elements of a tagged PDF 2.0 file their MathML as an associated file (spec 27 FR-PDF-344, FR-PDF-442; ISO 32000-2 section 14.13.5).</summary>
internal static class MathMlAssociatedFiles
{
    /// <summary>Embeds the MathML of every formula as <c>formula-&lt;n&gt;.mml</c>, where n counts the formulas in reading order.</summary>
    /// <param name="elements">The elements of the document in reading order.</param>
    /// <param name="files">Embeds the files.</param>
    /// <param name="identification">What the file claims: PDF/A-4 allows embedded files only as PDF/A-4f, and then the formulas have their alternate text only.</param>
    /// <param name="reporter">Receives <c>PS2727</c> for a formula without MathML and <c>PS2702</c> when the profile allows no files; or <see langword="null"/>.</param>
    public static void Attach(IEnumerable<PdfStructureElement> elements, AssociatedFileWriter files, XmpIdentification? identification, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(files);
        bool isAllowed = AssociatedFileWriter.IsAllowed(identification?.PdfAPart ?? 0, identification?.PdfAConformance);
        bool isLost = false;
        int number = 0;
        foreach (PdfStructureElement element in elements)
        {
            if (element.Role != StructureRole.Formula)
            {
                continue;
            }

            number++;
            if (element.Tag.AssociatedContent.FirstOrDefault(static item => item.MediaType == AssociatedContent.MathMlMediaType) is not { } content)
            {
                ReportMissing(element, reporter);
                continue;
            }

            if (!isAllowed)
            {
                isLost = true;
                continue;
            }

            string text = number.ToString(CultureInfo.InvariantCulture);
            var payload = new AssociatedFilePayload("formula-" + text + ".mml", content.MediaType, content.Bytes, PdfAfRelationship.Supplement, "MathML of formula " + text)
            {
                // The element has the file, not the document as a whole.
                IsAssociated = false,
            };
            element.AssociatedFiles = [files.Add(payload)];
        }

        if (isLost && reporter is not null)
        {
            PdfSecurityHandler.ReportAdjustment(reporter, nameof(PdfAccessibilityOptions.MathMLForFormulas), "false");
        }
    }

    private static void ReportMissing(PdfStructureElement element, DiagnosticsReporter? reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.FormulaHasNoMathML;
        if (reporter is null || !reporter.IsEnabled(descriptor))
        {
            return;
        }

        string page = element.PageIndex.ToString(CultureInfo.InvariantCulture);
        reporter.Report(descriptor, new DiagnosticLocation(PageIndex: element.PageIndex), [new KeyValuePair<string, string>("page", page)], "PS2727|" + page + "|" + element.ElementRef);
    }
}
