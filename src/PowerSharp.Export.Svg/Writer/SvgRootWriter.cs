// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes the start tag of the root <c>&lt;svg&gt;</c> element (spec 29 FR-SVG-010 to FR-SVG-012): the namespaces of the profile, the size in
/// the sizing unit, the point-based <c>viewBox</c>, the language and the responsive form.
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes, in this order.</b> <c>xmlns</c> (the SVG namespace, declared by <see cref="SvgXmlWriter.StartElement"/>), then for
/// <see cref="SvgProfile.Svg11"/> <c>xmlns:xlink</c> and <c>version="1.1"</c>, then <c>width</c>, <c>height</c>, <c>viewBox</c>, for a
/// responsive page <c>preserveAspectRatio</c>, and last the language: <c>xml:lang</c> for <see cref="SvgProfile.Svg11"/> and <c>lang</c> for
/// <see cref="SvgProfile.Svg2"/>. <see cref="SvgProfile.Svg2"/> writes references as <c>href</c>, so it declares no XLink namespace and no version.
/// </para>
/// <para>
/// <b>Size.</b> The <c>viewBox</c> is <c>0 0 W H</c> in points, the unit of the display list, so that display-list coordinates are written
/// unchanged. <c>width</c> and <c>height</c> are the same lengths converted to the unit of <see cref="SvgSizing"/> and always carry the unit text
/// (<c>960pt</c>, <c>1280px</c>), also for pixels. Numbers use the <see cref="SvgXmlWriter.CoordinateDecimals"/> of the writer. A responsive
/// page writes <c>100%</c> for both and <c>preserveAspectRatio="xMidYMid meet"</c> whatever the unit, so that the page scales into its
/// container and keeps its proportions; <see cref="SvgUnit.Percent"/> alone writes <c>100%</c> without the aspect attribute, so that the
/// default of the SVG specification (the same value) applies.
/// </para>
/// </remarks>
internal static class SvgRootWriter
{
    /// <summary>The SVG namespace, the default namespace of the root element.</summary>
    public const string SvgNamespace = "http://www.w3.org/2000/svg";

    /// <summary>The XLink namespace, declared as <c>xmlns:xlink</c> when the profile writes <c>xlink:href</c>.</summary>
    public const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    /// <summary>The value of <c>preserveAspectRatio</c> of a responsive page (FR-SVG-012).</summary>
    public const string ResponsiveAspectRatio = "xMidYMid meet";

    /// <summary>Starts the root element and leaves it open for its content.</summary>
    /// <param name="writer">The writer; no element may be open.</param>
    /// <param name="profile">The profile that decides the namespaces, the version and the language attribute.</param>
    /// <param name="sizing">The unit of <c>width</c> and <c>height</c> and the numbers that relate it to points.</param>
    /// <param name="widthPoints">The width of the page in points; finite and positive.</param>
    /// <param name="heightPoints">The height of the page in points; finite and positive.</param>
    /// <param name="responsive"><see langword="true"/> for the responsive form of FR-SVG-012.</param>
    /// <param name="language">The document language as a BCP 47 tag, or <see langword="null"/> or empty to write none.</param>
    /// <returns>The writer, with the start tag of the root element still open for more attributes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="sizing"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="writer"/> already has an element open.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not a defined profile, or a size is not finite and positive.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="sizing"/> asks for a unit whose parameter is not a positive finite number.</exception>
    public static SvgXmlWriter Start(
        SvgXmlWriter writer,
        SvgProfile profile,
        SvgSizing sizing,
        double widthPoints,
        double heightPoints,
        bool responsive = false,
        string? language = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(sizing);
        if (writer.Depth != 0)
        {
            throw new ArgumentException("The root element is the first element of the document.", nameof(writer));
        }

        if (profile is not (SvgProfile.Svg11 or SvgProfile.Svg2))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "The profile is Svg11 or Svg2.");
        }

        RequireSize(widthPoints, nameof(widthPoints));
        RequireSize(heightPoints, nameof(heightPoints));

        // Both lengths are computed before the first byte goes out, so that a bad sizing leaves the output untouched.
        string width = responsive ? "100%" : sizing.FormatLength(widthPoints, writer.CoordinateDecimals);
        string height = responsive ? "100%" : sizing.FormatLength(heightPoints, writer.CoordinateDecimals);

        _ = writer.StartElement("svg", SvgNamespace);
        if (profile == SvgProfile.Svg11)
        {
            _ = writer.Attribute("xmlns:xlink", XlinkNamespace).Attribute("version", "1.1");
        }

        _ = writer.Attribute("width", width).Attribute("height", height);
        _ = writer.Attribute("viewBox", string.Concat(
            "0 0 ",
            SvgNumberFormat.Format(widthPoints, writer.CoordinateDecimals),
            " ",
            SvgNumberFormat.Format(heightPoints, writer.CoordinateDecimals)));
        if (responsive)
        {
            _ = writer.Attribute("preserveAspectRatio", ResponsiveAspectRatio);
        }

        if (!string.IsNullOrEmpty(language))
        {
            _ = writer.Attribute(profile == SvgProfile.Svg11 ? "xml:lang" : "lang", language);
        }

        return writer;
    }

    private static void RequireSize(double points, string name)
    {
        if (!double.IsFinite(points) || points <= 0d)
        {
            throw new ArgumentOutOfRangeException(name, "The size of a page is finite and positive.");
        }
    }
}
