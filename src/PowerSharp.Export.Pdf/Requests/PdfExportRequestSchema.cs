// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Pdf.Requests;

/// <summary>What the schema of <see cref="PdfExportRequest"/> says beyond the types: texts, ranges and names (spec 27 section 12.2, FR-PDF-482).</summary>
internal static class PdfExportRequestSchema
{
    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
            Describe<PdfExportRequest>("compliance", "The version or standard, such as pdf-1.7 (the default), pdf-2.0, pdfa-2b or pdfa-2a+pdfua-1."),
            Describe<PdfExportRequest>("pagePerBuildStep", "Whether every step of the animations has a page."),
            Describe<PdfExportRequest>("fonts", "How fonts are embedded."),
            Describe<PdfExportRequest>("images", "How pictures are written."),
            Describe<PdfExportRequest>("compression", "How the file is compressed."),
            Describe<PdfExportRequest>("navigation", "Outline, links and what a viewer shows first."),
            Describe<PdfExportRequest>("metadata", "The document information. What is missing comes from the deck."),
            Describe<PdfExportRequest>("accessibility", "The structure for assistive technology."),
            Describe<PdfExportRequest>("attachments", "The files inside the file."),
            Describe<PdfExportRequest>("encryption", "Protects the file with a password."),
            Describe<PdfExportRequest>("signature", "Signs the file."),
            Describe<PdfFontsRequest>("embedding", "Whether fonts are embedded with the used characters only, the default, or whole."),
            Describe<PdfFontsRequest>("embedCommonFontsForAscii", "Whether common fonts are embedded for plain text too; the default is true."),
            new(typeof(PdfFontsRequest), "additionalCommonFamilies", """{ "maxItems": 64, "description": "More families that count as common." }"""),
            Describe<PdfFontsRequest>("restricted", "What happens to text in a font that may not be embedded: outlines, the default, pictures or an error."),
            Describe<PdfFontsRequest>("syntheticStyles", "How bold and italic are made for fonts that do not have them."),
            Describe<PdfFontsRequest>("colorGlyphs", "Whether colored characters keep their colors; the default is true."),
            new(typeof(PdfImagesRequest), "jpegQuality", """{ "minimum": 1, "maximum": 100, "description": "The quality of new JPEG data; the default is 95." }"""),
            new(typeof(PdfImagesRequest), "sufficientResolution", """{ "minimum": 36, "maximum": 2400, "description": "Pictures with more pixels per inch are made smaller; the default is 300. null keeps every pixel." }"""),
            Describe<PdfImagesRequest>("compression", "How pictures are compressed; the default is auto."),
            Describe<PdfImagesRequest>("passThroughJpeg", "Whether JPEG data is copied as it is when it can be; the default is true."),
            Describe<PdfImagesRequest>("transparentColor", "A color of pictures that becomes transparent."),
            Describe<PdfImagesRequest>("metafilesAsPng", "Whether metafiles become pictures instead of drawings."),
            new(typeof(PdfImagesRequest), "metafileRasterDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of such pictures; the default is 300." }"""),
            new(typeof(PdfImagesRequest), "rasterIslandDpi", """{ "minimum": 72, "maximum": 1200, "description": "The resolution of what cannot be drawn in PDF; the default is 300." }"""),
            Describe<PdfImagesRequest>("invisibleTextOverIslands", "Whether text in such pictures can be searched; the default is true."),
            new(typeof(PdfTransparentColorRequest), "color", """{ "pattern": "^#[0-9A-Fa-f]{6}$", "description": "The color as #RRGGBB." }"""),
            new(typeof(PdfTransparentColorRequest), "tolerance", """{ "minimum": 0, "maximum": 64, "description": "How far a color may be from it; the default is 0." }"""),
            Describe<PdfCompressionRequest>("contentStreams", "How the pages are compressed; the default is flate."),
            Describe<PdfCompressionRequest>("level", "How much time the compression takes; the default is optimal."),
            Describe<PdfCompressionRequest>("objectStreams", "Whether objects are compressed together where the version allows it; the default is true."),
            new(typeof(PdfCompressionRequest), "maxObjectsPerObjectStream", """{ "minimum": 1, "maximum": 1000, "description": "How many of them go together; the default is 100." }"""),
            Describe<PdfNavigationRequest>("outlines", "What the outline lists; the default is sectionsAndSlides."),
            new(typeof(PdfNavigationRequest), "outlineFallbackTitle", """{ "maxLength": 64, "description": "The entry of a slide without a title; {0} is its number. The default is Slide {0}." }"""),
            Describe<PdfNavigationRequest>("outlineOpen", "Whether the outline is unfolded; the default is true."),
            Describe<PdfNavigationRequest>("pageLabels", "Whether pages have the numbers of their slides; the default is true."),
            Describe<PdfNavigationRequest>("links", "Whether hyperlinks work; the default is true."),
            Describe<PdfNavigationRequest>("namedDestinations", "Whether every slide has a name that other files can link to."),
            Describe<PdfNavigationRequest>("displayDocTitle", "Whether a viewer shows the title and not the name of the file; the default is true."),
            Describe<PdfNavigationRequest>("pageTransitions", "Whether the transitions of the slides are kept."),
            Describe<PdfNavigationRequest>("commentsAsAnnotations", "Whether comments become notes in the file."),
            Describe<PdfNavigationRequest>("pageMode", "What a viewer shows beside the pages at first; the default is auto."),
            new(typeof(PdfMetadataRequest), "title", """{ "maxLength": 1000, "description": "The title." }"""),
            new(typeof(PdfMetadataRequest), "author", """{ "maxLength": 1000, "description": "The author." }"""),
            new(typeof(PdfMetadataRequest), "subject", """{ "maxLength": 1000, "description": "The subject." }"""),
            new(typeof(PdfMetadataRequest), "keywords", """{ "maxLength": 1000, "description": "The keywords." }"""),
            new(typeof(PdfMetadataRequest), "creator", """{ "maxLength": 1000, "description": "The program that made the deck." }"""),
            new(typeof(PdfMetadataRequest), "producer", """{ "maxLength": 1000, "description": "The program that made the file." }"""),
            Describe<PdfMetadataRequest>("created", "When the deck was made."),
            Describe<PdfMetadataRequest>("modified", "When the deck was changed."),
            Describe<PdfMetadataRequest>("language", "The language of the text, such as en-US."),
            Describe<PdfMetadataRequest>("writeXmp", "Whether the information is written as XMP too; the default is true."),
            Describe<PdfMetadataRequest>("includeCustomProperties", "Whether the custom properties of the deck are written."),
            Describe<PdfMetadataRequest>("documentId", "The identifier of the file, for equal files from equal exports."),
            Describe<PdfAccessibilityRequest>("tagged", "Whether the file has a structure; the default is true."),
            Describe<PdfAccessibilityRequest>("actualTextForRtl", "Whether text from right to left has its characters in reading order; the default is true."),
            Describe<PdfAccessibilityRequest>("tagNotesAsAside", "Whether notes are marked as beside the content; the default is true."),
            Describe<PdfAccessibilityRequest>("mathMLForFormulas", "Whether formulas have MathML; the default is true."),
            Describe<PdfAccessibilityRequest>("layoutAttributes", "Whether the structure says where elements are; the default is true."),
            Describe<PdfAttachmentsRequest>("embedOleData", "Whether embedded documents are attached."),
            Describe<PdfAttachmentsRequest>("fileAttachmentAnnotations", "Whether they have a mark on the page."),
            new(typeof(PdfEncryptionRequest), "algorithm", """{ "enum": [ "rc4-40", "rc4-128", "aes-128", "aes-256" ], "description": "The algorithm; the default is aes-256. The rc4 ones are not safe." }"""),
            new(typeof(PdfEncryptionRequest), "userPasswordRef", """{ "maxLength": 256, "description": "The name of the secret of the host that opens the file. Never the password itself." }"""),
            new(typeof(PdfEncryptionRequest), "ownerPasswordRef", """{ "maxLength": 256, "description": "The name of the secret of the host that lifts the restrictions. Never the password itself." }"""),
            Describe<PdfEncryptionRequest>("permissions", "What a reader may do; everything when left out."),
            Describe<PdfEncryptionRequest>("encryptMetadata", "Whether the information is encrypted too; the default is true."),
            new(typeof(PdfSignatureRequest), "certificateRef", """{ "maxLength": 256, "description": "The name of the certificate of the host." }"""),
            new(typeof(PdfSignatureRequest), "level", """{ "enum": [ "b-b", "b-t", "b-lt", "b-lta" ], "description": "The PAdES level." }"""),
            new(typeof(PdfSignatureRequest), "digest", """{ "enum": [ "sha256", "sha384", "sha512" ], "description": "The digest algorithm." }"""),
            new(typeof(PdfSignatureRequest), "reason", """{ "maxLength": 1000, "description": "Why it is signed." }"""),
            new(typeof(PdfSignatureRequest), "location", """{ "maxLength": 1000, "description": "Where it is signed." }"""),
            new(typeof(PdfSignatureRequest), "contactInfo", """{ "maxLength": 1000, "description": "How to reach the signer." }"""),
            new(typeof(PdfSignatureRequest), "reservedContentsBytes", """{ "minimum": 4096, "maximum": 262144, "description": "The room for the signature." }"""),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string text)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": " + "\"" + JsonEncodedText.Encode(text) + "\"" + " }");
    }
}
