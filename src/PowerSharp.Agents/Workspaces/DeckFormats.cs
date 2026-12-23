// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Agents;

/// <summary>The extension and the media type of the formats that a workspace can be made from.</summary>
internal static class DeckFormats
{
    internal static (string Extension, string MediaType) Of(DocumentFormat? format)
    {
        return format switch
        {
            DocumentFormat.Pptx => (".pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation"),
            DocumentFormat.Pptm => (".pptm", "application/vnd.ms-powerpoint.presentation.macroEnabled.12"),
            DocumentFormat.Ppsx => (".ppsx", "application/vnd.openxmlformats-officedocument.presentationml.slideshow"),
            DocumentFormat.Ppsm => (".ppsm", "application/vnd.ms-powerpoint.slideshow.macroEnabled.12"),
            DocumentFormat.Potx => (".potx", "application/vnd.openxmlformats-officedocument.presentationml.template"),
            DocumentFormat.Potm => (".potm", "application/vnd.ms-powerpoint.template.macroEnabled.12"),
            DocumentFormat.PptxFlatXml => (".xml", "application/xml"),
            DocumentFormat.Ppt or DocumentFormat.Ppt95 => (".ppt", "application/vnd.ms-powerpoint"),
            DocumentFormat.Pps => (".pps", "application/vnd.ms-powerpoint"),
            DocumentFormat.Pot => (".pot", "application/vnd.ms-powerpoint"),
            DocumentFormat.Odp => (".odp", "application/vnd.oasis.opendocument.presentation"),
            DocumentFormat.Otp => (".otp", "application/vnd.oasis.opendocument.presentation-template"),
            DocumentFormat.Fodp => (".fodp", "application/vnd.oasis.opendocument.presentation-flat-xml"),
            _ => (".bin", "application/octet-stream"),
        };
    }
}
