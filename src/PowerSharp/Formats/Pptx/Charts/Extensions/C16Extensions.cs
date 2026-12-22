// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Charts.Extensions;

/// <summary>The extensions of Office 2016 and later (SR-CHM-084). <c>c16:pivotOptions16</c>, the unique IDs of points and labels, and everything of <c>c16r2</c> are preserved.</summary>
internal static class C16Extensions
{
    private const string Id = "c16:uniqueId";
    private const string Options = "c16r3:dataDisplayOptions16";
    private const string Blank = "c16r3:dispNaAsBlank";

    private static readonly ChartSchema s_options = new(Blank);
    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, ConformanceLevel = ConformanceLevel.Fragment, CheckCharacters = false };

    /// <summary>Gets the row of the unique ID of a series.</summary>
    public static ChartExtension UniqueId { get; } = new(ChartExtensionUris.UniqueId, "c16", ChartExNamespaces.C16, ["ser"], new ChartSchema(Id), ReadId, WriteId);

    /// <summary>
    /// Gets the row of the display of <c>#N/A</c>. Its namespace is not one that chart parts understand (SR-CHM-085), so the extension that was read stays preserved content;
    /// <see cref="ReadDisplay"/> takes the value from it, and the row writes a new one in its place once the value differs.
    /// </summary>
    public static ChartExtension DataDisplay { get; } = new(ChartExtensionUris.DataDisplayOptions, "c16r3", ChartExNamespaces.C16R3, ["chart"], new ChartSchema(Options), static (_, _, _, _) => false, WriteDisplay);

    /// <summary>Gets the display of <c>#N/A</c> that a preserved extension has.</summary>
    /// <param name="payload">The extension.</param>
    /// <returns>The value, or <see langword="null"/> when the extension is another one.</returns>
    public static bool? ReadDisplay(PreservedPayload payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Kind != PreservedKind.Extension || payload.Text is not { } text || !ChartExtensionUris.AreSame(payload.ExtensionUri, ChartExtensionUris.DataDisplayOptions))
        {
            return null;
        }

        try
        {
            var names = new XmlNamespaceManager(new NameTable());
            foreach (PreservedNamespace name in payload.Namespaces)
            {
                names.AddNamespace(name.Prefix, name.NamespaceUri);
            }

            XNamespace c16r3 = ChartExNamespaces.C16R3;
            using var reader = XmlReader.Create(new StringReader(text), s_settings, new XmlParserContext(null, names, null, XmlSpace.None));
            var extension = XElement.Load(reader);
            return extension.Element(c16r3 + "dataDisplayOptions16")?.Element(c16r3 + "dispNaAsBlank") is { } blank ? ChartSimpleTypes.ParseBoolean((string?)blank.Attribute("val") ?? "0") : null;
        }
        catch (XmlException)
        {
            // An ancestor declared a prefix of the extension, so it is none that an application writes.
            return null;
        }
    }

    private static bool ReadId(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name)
    {
        if (name != Id || owner is not ChartSeries series)
        {
            return false;
        }

        series.SetUniqueId(content.ReadText(kept));
        return true;
    }

    // A series of the file that had no ID gets none. That of a new one depends on nothing but the part and the series (FR-CHM-044).
    private static void WriteId(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Owner is not ChartSeries series)
        {
            return;
        }

        string? id = series.UniqueId ?? (series.ReadChildren.IsEmpty ? ChartGuidFactory.Create(target.Writer.Xml.PartName, "c:ser", series.Index).ToString("B").ToUpperInvariant() : null);
        if (id is not null)
        {
            children.Text(Id, id);
        }
    }

    private static void WriteDisplay(ChartChildren children, ChartExtensionTarget target)
    {
        if (target.Owner is Chart { DisplayNotAvailableAsBlank: { } value } && !target.Preserved.Any(payload => ReadDisplay(payload) == value))
        {
            children.Element(Options, null, s_options, own => own.Boolean(Blank, value));
        }
    }
}
