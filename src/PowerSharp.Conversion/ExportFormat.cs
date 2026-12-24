// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conversion;

/// <summary>Every format that PowerSharp writes (spec 34 section 3.2, FR-LOW-001). <see cref="ExportFormats"/> tells their extensions, kinds and packages.</summary>
public enum ExportFormat
{
    /// <summary>A presentation (<c>.pptx</c>).</summary>
    Pptx = 0,

    /// <summary>A presentation with macros (<c>.pptm</c>).</summary>
    Pptm = 1,

    /// <summary>A slide show (<c>.ppsx</c>).</summary>
    Ppsx = 2,

    /// <summary>A slide show with macros (<c>.ppsm</c>).</summary>
    Ppsm = 3,

    /// <summary>A template (<c>.potx</c>).</summary>
    Potx = 4,

    /// <summary>A template with macros (<c>.potm</c>).</summary>
    Potm = 5,

    /// <summary>A presentation as one XML file (<c>.xml</c>).</summary>
    PptxFlatXml = 6,

    /// <summary>A binary presentation of PowerPoint 97 to 2003 (<c>.ppt</c>).</summary>
    Ppt = 7,

    /// <summary>A binary slide show of PowerPoint 97 to 2003 (<c>.pps</c>).</summary>
    Pps = 8,

    /// <summary>A binary template of PowerPoint 97 to 2003 (<c>.pot</c>).</summary>
    Pot = 9,

    /// <summary>An OpenDocument presentation (<c>.odp</c>).</summary>
    Odp = 10,

    /// <summary>An OpenDocument template (<c>.otp</c>).</summary>
    Otp = 11,

    /// <summary>An OpenDocument presentation as one XML file (<c>.fodp</c>).</summary>
    Fodp = 12,

    /// <summary>A PDF file.</summary>
    Pdf = 13,

    /// <summary>An XPS document.</summary>
    Xps = 14,

    /// <summary>A TIFF file with one page for each slide.</summary>
    Tiff = 15,

    /// <summary>An animated GIF.</summary>
    Gif = 16,

    /// <summary>A web page.</summary>
    Html = 17,

    /// <summary>A web page that plays the slide show.</summary>
    Html5 = 18,

    /// <summary>A Markdown file.</summary>
    Markdown = 19,

    /// <summary>XAML, one page for each slide.</summary>
    Xaml = 20,

    /// <summary>A PNG image for each slide.</summary>
    Png = 21,

    /// <summary>A JPEG image for each slide.</summary>
    Jpeg = 22,

    /// <summary>A BMP image for each slide.</summary>
    Bmp = 23,

    /// <summary>An SVG image for each slide.</summary>
    Svg = 24,

    /// <summary>An EMF image for each slide.</summary>
    Emf = 25,

    /// <summary>A TIFF file of one page for each slide.</summary>
    TiffPerSlide = 26,

    /// <summary>A GIF image, which does not move, for each slide.</summary>
    GifPerSlide = 27,

    /// <summary>The text of the slides (<c>.txt</c>).</summary>
    Text = 28,
}

/// <summary>What a format makes of a presentation (spec 34 section 3.1, FR-LOW-003).</summary>
public enum ExportFormatKind
{
    /// <summary>A file that holds the whole presentation, for editing.</summary>
    Document = 0,

    /// <summary>One file with pages, for reading.</summary>
    FixedLayout = 1,

    /// <summary>One file for each slide.</summary>
    PerSlide = 2,

    /// <summary>The text alone.</summary>
    Text = 3,
}
