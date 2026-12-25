// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>Reads the document information of an export from the options and the presentation (spec 27 section 6.13).</summary>
internal static class DocumentMetadata
{
    public static PdfInformation GetInformation(Presentation presentation, PdfMetadataOptions options)
    {
        CoreProperties core = presentation.Properties.Core;
        return InfoDictionaryWriter.Resolve(
            new PdfInfoOverrides
            {
                Title = options.Title,
                Author = options.Author,
                Subject = options.Subject,
                Keywords = options.Keywords,
                Creator = options.Creator,
                Producer = options.Producer,
                Created = options.Created,
                Modified = options.Modified,
            },
            new PdfDocumentPropertyValues
            {
                Title = core.Title,
                Creator = core.Creator,
                Subject = core.Subject,
                Keywords = core.Keywords,
                Application = presentation.Properties.Extended.Application,
                Created = core.Created,
                Modified = core.Modified,
            });
    }

    /// <summary>Gets the language of the document: the option, the default text style, or the first text that has one (FR-PDF-277).</summary>
    public static string? GetLanguage(Presentation presentation, PdfMetadataOptions options)
    {
        // The language that setProperties gives a deck comes before the one of the first text (T27.23.02).
        string? byDefault = presentation.DefaultTextStyle.GetLevel(1)?.DefaultRunProperties.Language;
        return LanguageResolver.Resolve(options.Language, byDefault, presentation.ExistingProperties?.Core.Language)
            ?? (string.IsNullOrEmpty(options.Language) ? LanguageResolver.Resolve(null, null, GetFirstLanguage(presentation)) : null);
    }

    /// <summary>Gets the custom properties of the types that FR-PDF-278 names: text, numbers, booleans and dates.</summary>
    public static IReadOnlyList<PdfCustomProperty> GetCustomProperties(Presentation presentation)
    {
        var result = new List<PdfCustomProperty>();
        foreach (CustomProperty property in presentation.Properties.Custom)
        {
            if (Convert(property.Name, property.Value) is { } converted)
            {
                result.Add(converted);
            }
        }

        return result;
    }

    private static PdfCustomProperty? Convert(string name, PropertyValue value)
    {
        return value.Kind switch
        {
            PropertyValueKind.String when value.TryGet(out string? text) => PdfCustomProperty.FromText(name, text),
            PropertyValueKind.Int32 or PropertyValueKind.Int64 when value.TryGet(out long integer) => PdfCustomProperty.FromInteger(name, integer),
            PropertyValueKind.Int32 when value.TryGet(out int integer) => PdfCustomProperty.FromInteger(name, (long)integer),
            PropertyValueKind.UInt32 or PropertyValueKind.UInt64 when value.TryGet(out ulong integer) => PdfCustomProperty.FromInteger(name, integer),
            PropertyValueKind.UInt32 when value.TryGet(out uint integer) => PdfCustomProperty.FromInteger(name, (ulong)integer),
            PropertyValueKind.Decimal when value.TryGet(out decimal number) => PdfCustomProperty.FromReal(name, number),
            PropertyValueKind.Double when value.TryGet(out double number) && IsDecimal(number) => PdfCustomProperty.FromReal(name, number),
            PropertyValueKind.Single when value.TryGet(out float number) && IsDecimal(number) => PdfCustomProperty.FromReal(name, (double)number),
            PropertyValueKind.Boolean when value.TryGet(out bool flag) => PdfCustomProperty.FromBoolean(name, flag),
            PropertyValueKind.DateTime when value.TryGet(out DateTimeOffset date) => PdfCustomProperty.FromDate(name, date),
            _ => null,
        };
    }

    // FromReal takes what fits a decimal, whose largest value is about 7.9e28.
    private static bool IsDecimal(double number)
    {
        return Math.Abs(number) < 7.9e28;
    }

    private static string? GetFirstLanguage(Presentation presentation)
    {
        foreach (Slide slide in presentation.Slides)
        {
            foreach (Run run in SlideText.GetRuns(slide.Shapes))
            {
                if (!string.IsNullOrEmpty(run.Properties.Language))
                {
                    return run.Properties.Language;
                }
            }
        }

        return null;
    }
}
