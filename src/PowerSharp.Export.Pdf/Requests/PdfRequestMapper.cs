// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Export.Requests;

namespace PowerSharp.Export.Pdf.Requests;

/// <summary>Makes <see cref="PdfExportOptions"/> from the member <c>pdf</c> of an export request (spec 27 section 12.2, FR-PDF-482, FR-PDF-493).</summary>
internal static class PdfRequestMapper
{
    private const int MaxFamilies = 64;
    private const int MaxNameLength = 64;
    private const int MaxTextLength = 1000;
    private const int MaxReferenceLength = 256;

    private static readonly (string Name, PdfEncryptionAlgorithm Value)[] s_algorithms =
    [
        ("rc4-40", PdfEncryptionAlgorithm.Rc4With40BitKey), ("rc4-128", PdfEncryptionAlgorithm.Rc4With128BitKey), ("aes-128", PdfEncryptionAlgorithm.Aes128), ("aes-256", PdfEncryptionAlgorithm.Aes256),
    ];

    /// <summary>Reads the member and makes the options. The passwords are not in them: the caller resolves the references of the request.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="request">The request that was read, or <see langword="null"/> when it could not be read.</param>
    /// <param name="errors">Gets the errors, with pointers from the start of the export request.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static PdfExportOptions Map(JsonElement? json, out PdfExportRequest? request, ICollection<OpError> errors)
    {
        request = new PdfExportRequest();
        if (json is not { } element)
        {
            return new PdfExportOptions();
        }

        if (!ExportRequestJson.TryRead(element, PdfExportRequestJsonContext.Default.PdfExportRequest, "/pdf", out request, out OpError? error))
        {
            errors.Add(error);
            return new PdfExportOptions();
        }

        bool keepsResolution = element.TryGetProperty("images", out JsonElement images)
            && images.ValueKind == JsonValueKind.Object
            && images.TryGetProperty("sufficientResolution", out JsonElement resolution)
            && resolution.ValueKind == JsonValueKind.Null;
        var check = new Checks(errors);
        CheckSignature(request.Signature, check);
        var defaults = new PdfExportOptions();
        return new PdfExportOptions
        {
            Compliance = Compliance(request.Compliance, defaults.Compliance, errors),
            PagePerBuildStep = request.PagePerBuildStep ?? defaults.PagePerBuildStep,
            Fonts = Fonts(request.Fonts, check),
            Images = Images(request.Images, keepsResolution, check),
            Compression = Compression(request.Compression, check),
            Navigation = Navigation(request.Navigation, check),
            Metadata = Metadata(request.Metadata, check),
            Accessibility = Accessibility(request.Accessibility),
            Attachments = Attachments(request.Attachments),
            Encryption = Encryption(request.Encryption, check),
        };
    }

    private static PdfCompliance Compliance(string? token, PdfCompliance standard, ICollection<OpError> errors)
    {
        if (token is null)
        {
            return standard;
        }

        try
        {
            // Parts that do not go together are found with the other options, by PdfExport.ResolveProfile.
            return PdfCompliance.Parse(token);
        }
        catch (FormatException exception)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/pdf/compliance", exception.Message, ["pdf-1.7", "pdf-2.0", "pdfa-2b", "pdfa-2a+pdfua-1", "pdfua-1"], Shown(token)));
        }

        return standard;
    }

    private static PdfFontOptions Fonts(PdfFontsRequest? request, Checks check)
    {
        var defaults = new PdfFontOptions();
        if (request is null)
        {
            return defaults;
        }

        const string Pointer = "/pdf/fonts/additionalCommonFamilies";
        IReadOnlyList<string> families = request.AdditionalCommonFamilies ?? defaults.AdditionalCommonFamilies;
        check.Range(families.Count, 0, MaxFamilies, Pointer);
        for (int i = 0; i < families.Count && i < MaxFamilies; i++)
        {
            string at = Pointer + "/" + i.ToString(CultureInfo.InvariantCulture);
            check.Text(families[i], MaxNameLength, at);
            if (string.IsNullOrWhiteSpace(families[i]))
            {
                check.Refuse(at, "A font family has a name.", ["the name of a font family"]);
            }
        }

        return new PdfFontOptions
        {
            Embedding = request.Embedding ?? defaults.Embedding,
            EmbedCommonFontsForAscii = request.EmbedCommonFontsForAscii ?? defaults.EmbedCommonFontsForAscii,
            AdditionalCommonFamilies = families,
            Restricted = request.Restricted ?? defaults.Restricted,
            SyntheticStyles = request.SyntheticStyles ?? defaults.SyntheticStyles,
            ColorGlyphs = request.ColorGlyphs ?? defaults.ColorGlyphs,
        };
    }

    private static PdfImageOptions Images(PdfImagesRequest? request, bool keepsResolution, Checks check)
    {
        var defaults = new PdfImageOptions();
        if (request is null)
        {
            return defaults;
        }

        check.Range(request.JpegQuality, 1, 100, "/pdf/images/jpegQuality");
        check.Range(request.SufficientResolution, 36, 2400, "/pdf/images/sufficientResolution");
        check.Range(request.MetafileRasterDpi, 72, 1200, "/pdf/images/metafileRasterDpi");
        check.Range(request.RasterIslandDpi, 72, 1200, "/pdf/images/rasterIslandDpi");
        ColorKeyMask? mask = null;
        if (request.TransparentColor is { } key)
        {
            check.Range(key.Tolerance, 0, 64, "/pdf/images/transparentColor/tolerance");
            if (key.Color.StartsWith('#') && Rgb24.TryParseHex(key.Color.AsSpan(1), out Rgb24 color))
            {
                mask = new ColorKeyMask(new ColorF(color.R / 255f, color.G / 255f, color.B / 255f, 1f), key.Tolerance ?? 0);
            }
            else
            {
                check.Refuse("/pdf/images/transparentColor/color", "The color is not one.", ["#RRGGBB"]);
            }
        }

        return new PdfImageOptions
        {
            JpegQuality = request.JpegQuality ?? defaults.JpegQuality,
            SufficientResolution = keepsResolution ? null : request.SufficientResolution ?? defaults.SufficientResolution,
            Compression = request.Compression ?? defaults.Compression,
            PassThroughJpeg = request.PassThroughJpeg ?? defaults.PassThroughJpeg,
            TransparentColor = mask,
            MetafilesAsPng = request.MetafilesAsPng ?? defaults.MetafilesAsPng,
            MetafileRasterDpi = request.MetafileRasterDpi ?? defaults.MetafileRasterDpi,
            RasterIslandDpi = request.RasterIslandDpi ?? defaults.RasterIslandDpi,
            InvisibleTextOverIslands = request.InvisibleTextOverIslands ?? defaults.InvisibleTextOverIslands,
        };
    }

    private static PdfCompressionOptions Compression(PdfCompressionRequest? request, Checks check)
    {
        var defaults = new PdfCompressionOptions();
        check.Range(request?.MaxObjectsPerObjectStream, 1, 1000, "/pdf/compression/maxObjectsPerObjectStream");
        return new PdfCompressionOptions
        {
            ContentStreams = request?.ContentStreams ?? defaults.ContentStreams,
            Level = request?.Level switch
            {
                PdfCompressionLevel.Fastest => CompressionLevel.Fastest,
                PdfCompressionLevel.Optimal => CompressionLevel.Optimal,
                PdfCompressionLevel.Smallest => CompressionLevel.SmallestSize,
                _ => defaults.Level,
            },
            ObjectStreams = request?.ObjectStreams ?? defaults.ObjectStreams,
            MaxObjectsPerObjectStream = request?.MaxObjectsPerObjectStream ?? defaults.MaxObjectsPerObjectStream,
        };
    }

    private static PdfNavigationOptions Navigation(PdfNavigationRequest? request, Checks check)
    {
        var defaults = new PdfNavigationOptions();
        if (request is null)
        {
            return defaults;
        }

        const string Pointer = "/pdf/navigation/outlineFallbackTitle";
        check.Text(request.OutlineFallbackTitle, MaxNameLength, Pointer);
        if (request.OutlineFallbackTitle is { } title && title.Split("{0}") is { Length: > 2 })
        {
            check.Refuse(Pointer, "The text has {0}, the number of the slide, at most once.", ["Slide {0}"]);
        }

        return new PdfNavigationOptions
        {
            Outlines = request.Outlines ?? defaults.Outlines,
            OutlineFallbackTitle = request.OutlineFallbackTitle ?? defaults.OutlineFallbackTitle,
            OutlineOpen = request.OutlineOpen ?? defaults.OutlineOpen,
            PageLabels = request.PageLabels ?? defaults.PageLabels,
            Links = request.Links ?? defaults.Links,
            NamedDestinations = request.NamedDestinations ?? defaults.NamedDestinations,
            PageMode = request.PageMode ?? defaults.PageMode,
            DisplayDocTitle = request.DisplayDocTitle ?? defaults.DisplayDocTitle,
            PageTransitions = request.PageTransitions ?? defaults.PageTransitions,
            CommentsAsAnnotations = request.CommentsAsAnnotations ?? defaults.CommentsAsAnnotations,
        };
    }

    private static PdfMetadataOptions Metadata(PdfMetadataRequest? request, Checks check)
    {
        var defaults = new PdfMetadataOptions();
        if (request is null)
        {
            return defaults;
        }

        check.Text(request.Title, MaxTextLength, "/pdf/metadata/title");
        check.Text(request.Author, MaxTextLength, "/pdf/metadata/author");
        check.Text(request.Subject, MaxTextLength, "/pdf/metadata/subject");
        check.Text(request.Keywords, MaxTextLength, "/pdf/metadata/keywords");
        check.Text(request.Creator, MaxTextLength, "/pdf/metadata/creator");
        check.Text(request.Producer, MaxTextLength, "/pdf/metadata/producer");
        if (request.Language is { } language && !LanguageResolver.IsWellFormed(language.Trim()))
        {
            check.Refuse("/pdf/metadata/language", "The language is not a BCP 47 tag.", ["en-US", "de-DE"]);
        }

        return new PdfMetadataOptions
        {
            Title = request.Title,
            Author = request.Author,
            Subject = request.Subject,
            Keywords = request.Keywords,
            Creator = request.Creator,
            Producer = request.Producer,
            Created = request.Created,
            Modified = request.Modified,
            Language = request.Language,
            WriteXmp = request.WriteXmp ?? defaults.WriteXmp,
            IncludeCustomProperties = request.IncludeCustomProperties ?? defaults.IncludeCustomProperties,
            DocumentId = request.DocumentId,
        };
    }

    private static PdfAccessibilityOptions Accessibility(PdfAccessibilityRequest? request)
    {
        var defaults = new PdfAccessibilityOptions();
        return new PdfAccessibilityOptions
        {
            Tagged = request?.Tagged ?? defaults.Tagged,
            ActualTextForRtl = request?.ActualTextForRtl ?? defaults.ActualTextForRtl,
            TagNotesAsAside = request?.TagNotesAsAside ?? defaults.TagNotesAsAside,
            MathMLForFormulas = request?.MathMLForFormulas ?? defaults.MathMLForFormulas,
            LayoutAttributes = request?.LayoutAttributes ?? defaults.LayoutAttributes,
        };
    }

    private static PdfAttachmentOptions Attachments(PdfAttachmentsRequest? request)
    {
        var defaults = new PdfAttachmentOptions();
        return new PdfAttachmentOptions
        {
            EmbedOleData = request?.EmbedOleData ?? defaults.EmbedOleData,
            FileAttachmentAnnotations = request?.FileAttachmentAnnotations ?? defaults.FileAttachmentAnnotations,
        };
    }

    private static PdfEncryptionOptions? Encryption(PdfEncryptionRequest? request, Checks check)
    {
        if (request is null)
        {
            return null;
        }

        var defaults = new PdfEncryptionOptions();
        PdfEncryptionAlgorithm algorithm = defaults.Algorithm;
        if (request.Algorithm is { } name)
        {
            int index = Array.FindIndex(s_algorithms, item => item.Name == name);
            if (index < 0)
            {
                check.Refuse("/pdf/encryption/algorithm", "The value is not one of the names.", [.. s_algorithms.Select(static item => item.Name)]);
            }
            else
            {
                algorithm = s_algorithms[index].Value;
            }
        }

        if (request.UserPasswordRef is null && request.OwnerPasswordRef is null)
        {
            check.Refuse("/pdf/encryption", "An encryption names a password.", ["userPasswordRef"]);
        }

        check.Text(request.UserPasswordRef, MaxReferenceLength, "/pdf/encryption/userPasswordRef");
        check.Text(request.OwnerPasswordRef, MaxReferenceLength, "/pdf/encryption/ownerPasswordRef");
        return new PdfEncryptionOptions
        {
            Algorithm = algorithm,
            Permissions = request.Permissions is { } names ? names.Aggregate(PdfPermissions.None, static (all, permission) => all | PermissionOf(permission)) : defaults.Permissions,
            EncryptMetadata = request.EncryptMetadata ?? defaults.EncryptMetadata,
        };
    }

    private static PdfPermissions PermissionOf(PdfPermissionName name)
    {
        return name switch
        {
            PdfPermissionName.Print => PdfPermissions.Print,
            PdfPermissionName.Modify => PdfPermissions.Modify,
            PdfPermissionName.Copy => PdfPermissions.Copy,
            PdfPermissionName.Annotate => PdfPermissions.Annotate,
            PdfPermissionName.FillForms => PdfPermissions.FillForms,
            PdfPermissionName.ExtractForAccessibility => PdfPermissions.ExtractForAccessibility,
            PdfPermissionName.Assemble => PdfPermissions.Assemble,
            _ => PdfPermissions.PrintHighQuality,
        };
    }

    private static void CheckSignature(PdfSignatureRequest? request, Checks check)
    {
        if (request is null)
        {
            return;
        }

        check.Text(request.CertificateRef, MaxReferenceLength, "/pdf/signature/certificateRef");
        check.Name(request.Level, ["b-b", "b-t", "b-lt", "b-lta"], "/pdf/signature/level");
        check.Name(request.Digest, ["sha256", "sha384", "sha512"], "/pdf/signature/digest");
        check.Text(request.Reason, MaxTextLength, "/pdf/signature/reason");
        check.Text(request.Location, MaxTextLength, "/pdf/signature/location");
        check.Text(request.ContactInfo, MaxTextLength, "/pdf/signature/contactInfo");
        check.Range(request.ReservedContentsBytes, 4096, 262_144, "/pdf/signature/reservedContentsBytes");
    }

    private static string Shown(string text)
    {
        return Primitives.Diagnostics.MessageText.Sanitize(text.Length > MaxNameLength ? text[..MaxNameLength] : text);
    }

    // Collects what is outside its range. A text that was given is never repeated: it may be a secret in the wrong place.
    private sealed class Checks(ICollection<OpError> errors)
    {
        public void Range(double? value, double min, double max, string pointer)
        {
            if (value is { } number && !(number >= min && number <= max))
            {
                errors.Add(ExportRequestJson.Error(
                    PsaCodes.ValueOutOfRange, pointer, "The value is outside its range.",
                    [string.Create(CultureInfo.InvariantCulture, $"{min} to {max}")], number.ToString(CultureInfo.InvariantCulture)));
            }
        }

        public void Text(string? value, int max, string pointer)
        {
            if (value?.Length > max)
            {
                errors.Add(ExportRequestJson.Error(
                    PsaCodes.ValueOutOfRange, pointer, "The text is too long.",
                    [string.Create(CultureInfo.InvariantCulture, $"at most {max} characters")], string.Create(CultureInfo.InvariantCulture, $"{value.Length} characters")));
            }
        }

        public void Name(string? value, string[] names, string pointer)
        {
            if (value is not null && Array.IndexOf(names, value) < 0)
            {
                Refuse(pointer, "The value is not one of the names.", names);
            }
        }

        public void Refuse(string pointer, string detail, IReadOnlyList<string> expected)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, pointer, detail, expected));
        }
    }
}
