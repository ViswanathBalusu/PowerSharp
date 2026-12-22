// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Export.Pdf;

/// <summary>The PDF version and the standards that a file conforms to (spec 27 section 3.4).</summary>
/// <remarks>
/// The presets are the usual choices. <see cref="Parse"/> also reads combinations such as <c>pdfa-2a+pdfua-1</c>. Which combinations can be
/// exported is said by <see cref="PdfExport.ResolveProfile"/>.
/// </remarks>
/// <param name="Version">The PDF version. The standards need a certain one: 1.4 for PDF/A-1, 2.0 for PDF/A-4, PDF/UA-2 and WTPDF, 1.7 for the others.</param>
/// <param name="PdfA">The part and level of PDF/A, for archiving.</param>
/// <param name="PdfUa">The part of PDF/UA, for accessibility.</param>
/// <param name="Wtpdf">The conformance to Well-Tagged PDF.</param>
public readonly record struct PdfCompliance(
    PdfVersion Version,
    PdfAPart PdfA = PdfAPart.None,
    PdfUaPart PdfUa = PdfUaPart.None,
    WtpdfConformance Wtpdf = WtpdfConformance.None)
{
    private const string TokenList =
        "pdf-1.4, pdf-1.5, pdf-1.6, pdf-1.7, pdf-2.0, pdfa-1a, pdfa-1b, pdfa-2a, pdfa-2b, pdfa-2u, pdfa-3a, pdfa-3b, pdfa-3u, pdfa-4, pdfa-4f, pdfa-4e, "
        + "pdfua-1, pdfua-2, wtpdf-accessibility, wtpdf-reuse";

    /// <summary>Gets PDF 1.4.</summary>
    public static PdfCompliance Pdf14 => new(PdfVersion.Pdf14);

    /// <summary>Gets PDF 1.5.</summary>
    public static PdfCompliance Pdf15 => new(PdfVersion.Pdf15);

    /// <summary>Gets PDF 1.6.</summary>
    public static PdfCompliance Pdf16 => new(PdfVersion.Pdf16);

    /// <summary>Gets PDF 1.7, the default of an export.</summary>
    public static PdfCompliance Pdf17 => new(PdfVersion.Pdf17);

    /// <summary>Gets PDF 2.0.</summary>
    public static PdfCompliance Pdf20 => new(PdfVersion.Pdf20);

    /// <summary>Gets PDF/A-1a.</summary>
    public static PdfCompliance PdfA1a => new(PdfVersion.Pdf14, PdfAPart.A1a);

    /// <summary>Gets PDF/A-1b.</summary>
    public static PdfCompliance PdfA1b => new(PdfVersion.Pdf14, PdfAPart.A1b);

    /// <summary>Gets PDF/A-2a.</summary>
    public static PdfCompliance PdfA2a => new(PdfVersion.Pdf17, PdfAPart.A2a);

    /// <summary>Gets PDF/A-2b.</summary>
    public static PdfCompliance PdfA2b => new(PdfVersion.Pdf17, PdfAPart.A2b);

    /// <summary>Gets PDF/A-2u.</summary>
    public static PdfCompliance PdfA2u => new(PdfVersion.Pdf17, PdfAPart.A2u);

    /// <summary>Gets PDF/A-3a.</summary>
    public static PdfCompliance PdfA3a => new(PdfVersion.Pdf17, PdfAPart.A3a);

    /// <summary>Gets PDF/A-3b.</summary>
    public static PdfCompliance PdfA3b => new(PdfVersion.Pdf17, PdfAPart.A3b);

    /// <summary>Gets PDF/A-3u.</summary>
    public static PdfCompliance PdfA3u => new(PdfVersion.Pdf17, PdfAPart.A3u);

    /// <summary>Gets PDF/A-4.</summary>
    public static PdfCompliance PdfA4 => new(PdfVersion.Pdf20, PdfAPart.A4);

    /// <summary>Gets PDF/A-4f, which can hold embedded files.</summary>
    public static PdfCompliance PdfA4f => new(PdfVersion.Pdf20, PdfAPart.A4f);

    /// <summary>Gets PDF/A-4e, for engineering documents.</summary>
    public static PdfCompliance PdfA4e => new(PdfVersion.Pdf20, PdfAPart.A4e);

    /// <summary>Gets PDF/UA-1.</summary>
    public static PdfCompliance PdfUa1 => new(PdfVersion.Pdf17, PdfUa: PdfUaPart.Ua1);

    /// <summary>Gets PDF/UA-2 with the accessibility conformance of Well-Tagged PDF.</summary>
    public static PdfCompliance PdfUa2 => new(PdfVersion.Pdf20, PdfUa: PdfUaPart.Ua2, Wtpdf: WtpdfConformance.Accessibility);

    /// <summary>Gets the version that the standards need, or <see langword="null"/> when there are none.</summary>
    internal PdfVersion? RequiredVersion =>
        PdfA switch
        {
            PdfAPart.A1a or PdfAPart.A1b => PdfVersion.Pdf14,
            PdfAPart.A4 or PdfAPart.A4f or PdfAPart.A4e => PdfVersion.Pdf20,
            PdfAPart.None => PdfUa == PdfUaPart.Ua2 || Wtpdf != WtpdfConformance.None
                ? PdfVersion.Pdf20
                : PdfUa == PdfUaPart.Ua1 ? PdfVersion.Pdf17 : null,
            _ => PdfVersion.Pdf17,
        };

    /// <summary>Reads a token or several tokens joined with <c>+</c>, for example <c>pdf-1.7</c>, <c>pdfa-2b</c> or <c>pdfa-4+pdfua-2+wtpdf-accessibility</c>.</summary>
    /// <param name="token">The text. Upper and lower case are the same.</param>
    /// <returns>The compliance. A text without a <c>pdf-</c> token gets the version that its first standard needs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">A token is unknown, or two tokens say the same thing in different ways. The message lists the tokens.</exception>
    public static PdfCompliance Parse(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        PdfVersion? version = null;
        PdfAPart pdfA = PdfAPart.None;
        PdfUaPart pdfUa = PdfUaPart.None;
        WtpdfConformance wtpdf = WtpdfConformance.None;
        foreach (string part in token.Split('+'))
        {
            string name = part.Trim().ToLowerInvariant();
            if (ParseVersion(name) is { } parsedVersion)
            {
                Once(version is null);
                version = parsedVersion;
            }
            else if (ParsePdfA(name) is { } parsedPdfA)
            {
                Once(pdfA == PdfAPart.None);
                pdfA = parsedPdfA;
            }
            else if (name is "pdfua-1" or "pdfua-2")
            {
                Once(pdfUa == PdfUaPart.None);
                pdfUa = name == "pdfua-1" ? PdfUaPart.Ua1 : PdfUaPart.Ua2;
            }
            else if (name is "wtpdf-accessibility" or "wtpdf-reuse")
            {
                WtpdfConformance parsed = name == "wtpdf-reuse" ? WtpdfConformance.Reuse : WtpdfConformance.Accessibility;
                Once(wtpdf == WtpdfConformance.None || (wtpdf != WtpdfConformance.AccessibilityAndReuse && wtpdf != parsed));
                wtpdf = wtpdf == WtpdfConformance.None ? parsed : WtpdfConformance.AccessibilityAndReuse;
            }
            else
            {
                throw new FormatException("The compliance has an unknown token. The tokens are " + TokenList + ", joined with '+'.");
            }
        }

        var result = new PdfCompliance(PdfVersion.Pdf17, pdfA, pdfUa, wtpdf);
        return result with { Version = version ?? result.RequiredVersion ?? PdfVersion.Pdf17 };

        static void Once(bool isFirst)
        {
            if (!isFirst)
            {
                throw new FormatException("The compliance names a version or a standard twice. The tokens are " + TokenList + ", joined with '+'; use one of each kind.");
            }
        }
    }

    /// <summary>Returns the text that <see cref="Parse"/> reads. The version is named only when no standard implies it.</summary>
    /// <returns>The tokens in lower case, joined with <c>+</c>.</returns>
    public override string ToString()
    {
        var tokens = new List<string>(4);
        if (RequiredVersion != Version)
        {
            tokens.Add("pdf-" + GetVersionText(Version));
        }

        if (PdfA != PdfAPart.None)
        {
            tokens.Add(PdfA switch
            {
                PdfAPart.A1a => "pdfa-1a",
                PdfAPart.A1b => "pdfa-1b",
                PdfAPart.A2a => "pdfa-2a",
                PdfAPart.A2b => "pdfa-2b",
                PdfAPart.A2u => "pdfa-2u",
                PdfAPart.A3a => "pdfa-3a",
                PdfAPart.A3b => "pdfa-3b",
                PdfAPart.A3u => "pdfa-3u",
                PdfAPart.A4 => "pdfa-4",
                PdfAPart.A4f => "pdfa-4f",
                PdfAPart.A4e => "pdfa-4e",
                _ => "pdfa-?",
            });
        }

        if (PdfUa != PdfUaPart.None)
        {
            tokens.Add(PdfUa switch
            {
                PdfUaPart.Ua1 => "pdfua-1",
                PdfUaPart.Ua2 => "pdfua-2",
                _ => "pdfua-?",
            });
        }

        if (Wtpdf != WtpdfConformance.None)
        {
            tokens.Add(Wtpdf switch
            {
                WtpdfConformance.Accessibility => "wtpdf-accessibility",
                WtpdfConformance.Reuse => "wtpdf-reuse",
                WtpdfConformance.AccessibilityAndReuse => "wtpdf-accessibility+wtpdf-reuse",
                _ => "wtpdf-?",
            });
        }

        return string.Join('+', tokens);
    }

    internal static string GetVersionText(PdfVersion version)
    {
        return version switch
        {
            PdfVersion.Pdf14 => "1.4",
            PdfVersion.Pdf15 => "1.5",
            PdfVersion.Pdf16 => "1.6",
            PdfVersion.Pdf17 => "1.7",
            PdfVersion.Pdf20 => "2.0",
            _ => "?",
        };
    }

    internal void Validate()
    {
        PdfOptionChecks.Defined(Version, nameof(Version));
        PdfOptionChecks.Defined(PdfA, nameof(PdfA));
        PdfOptionChecks.Defined(PdfUa, nameof(PdfUa));
        PdfOptionChecks.Defined(Wtpdf, nameof(Wtpdf));
    }

    private static PdfVersion? ParseVersion(string token)
    {
        return token switch
        {
            "pdf-1.4" => PdfVersion.Pdf14,
            "pdf-1.5" => PdfVersion.Pdf15,
            "pdf-1.6" => PdfVersion.Pdf16,
            "pdf-1.7" => PdfVersion.Pdf17,
            "pdf-2.0" => PdfVersion.Pdf20,
            _ => null,
        };
    }

    private static PdfAPart? ParsePdfA(string token)
    {
        return token switch
        {
            "pdfa-1a" => PdfAPart.A1a,
            "pdfa-1b" => PdfAPart.A1b,
            "pdfa-2a" => PdfAPart.A2a,
            "pdfa-2b" => PdfAPart.A2b,
            "pdfa-2u" => PdfAPart.A2u,
            "pdfa-3a" => PdfAPart.A3a,
            "pdfa-3b" => PdfAPart.A3b,
            "pdfa-3u" => PdfAPart.A3u,
            "pdfa-4" => PdfAPart.A4,
            "pdfa-4f" => PdfAPart.A4f,
            "pdfa-4e" => PdfAPart.A4e,
            _ => null,
        };
    }
}

/// <summary>The versions of PDF that an export writes.</summary>
public enum PdfVersion
{
    /// <summary>PDF 1.4.</summary>
    Pdf14 = 0,

    /// <summary>PDF 1.5.</summary>
    Pdf15 = 1,

    /// <summary>PDF 1.6.</summary>
    Pdf16 = 2,

    /// <summary>PDF 1.7 (ISO 32000-1).</summary>
    Pdf17 = 3,

    /// <summary>PDF 2.0 (ISO 32000-2).</summary>
    Pdf20 = 4,
}

/// <summary>The parts and levels of PDF/A (ISO 19005).</summary>
public enum PdfAPart
{
    /// <summary>Not PDF/A.</summary>
    None = 0,

    /// <summary>PDF/A-1a: tagged.</summary>
    A1a = 1,

    /// <summary>PDF/A-1b.</summary>
    A1b = 2,

    /// <summary>PDF/A-2a: tagged.</summary>
    A2a = 3,

    /// <summary>PDF/A-2b.</summary>
    A2b = 4,

    /// <summary>PDF/A-2u: all text can be read as Unicode.</summary>
    A2u = 5,

    /// <summary>PDF/A-3a: tagged, with embedded files.</summary>
    A3a = 6,

    /// <summary>PDF/A-3b: with embedded files.</summary>
    A3b = 7,

    /// <summary>PDF/A-3u: all text can be read as Unicode, with embedded files.</summary>
    A3u = 8,

    /// <summary>PDF/A-4.</summary>
    A4 = 9,

    /// <summary>PDF/A-4f: with embedded files.</summary>
    A4f = 10,

    /// <summary>PDF/A-4e: for engineering documents.</summary>
    A4e = 11,
}

/// <summary>The parts of PDF/UA (ISO 14289).</summary>
public enum PdfUaPart
{
    /// <summary>Not PDF/UA.</summary>
    None = 0,

    /// <summary>PDF/UA-1.</summary>
    Ua1 = 1,

    /// <summary>PDF/UA-2.</summary>
    Ua2 = 2,
}

/// <summary>The conformance levels of Well-Tagged PDF 1.0.</summary>
public enum WtpdfConformance
{
    /// <summary>None is declared.</summary>
    None = 0,

    /// <summary>For accessibility.</summary>
    Accessibility = 1,

    /// <summary>For reuse of the content.</summary>
    Reuse = 2,

    /// <summary>For accessibility and reuse.</summary>
    AccessibilityAndReuse = 3,
}
