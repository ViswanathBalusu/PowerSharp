// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Parts;

namespace PowerSharp.Defaults;

/// <summary>
/// The placeholder arrangement of each of the 36 layout types (spec 07 section 6.12, FR-DOM-043). The types of the default master have their arrangement in its layouts
/// (<c>slideLayout1.xml</c> to <c>slideLayout11.xml</c>); the others are in <c>layout-types.xml</c>. Both are read on first use.
/// </summary>
internal static class LayoutTemplates
{
    private const long DefaultWidth = 12_192_000;
    private const long DefaultHeight = 6_858_000;
    private const string PresentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly Lazy<FrozenDictionary<SlideLayoutType, byte[]>> s_templates = new(Read, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Gets the layout types that have a template: all of the schema.</summary>
    internal static IReadOnlyCollection<SlideLayoutType> Types => s_templates.Value.Keys;

    /// <summary>Opens the template of a layout type.</summary>
    /// <param name="type">The type; <see cref="SlideLayoutType.Unknown"/> has none.</param>
    /// <returns>A <c>p:sldLayout</c> document.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The type has no template.</exception>
    internal static Stream Open(SlideLayoutType type)
    {
        return s_templates.Value.TryGetValue(type, out byte[]? template)
            ? new MemoryStream(template, writable: false)
            : throw new ArgumentOutOfRangeException(nameof(type), type, "The layout type has no placeholder template.");
    }

    /// <summary>
    /// Gives a new layout the placeholders of the template of a type, and its name. The placeholders bind to those of the master by type. The type of the layout is not
    /// set; the caller does that and may set another name.
    /// </summary>
    /// <param name="layout">A layout without shapes.</param>
    /// <param name="type">The type.</param>
    /// <param name="prompts">The prompt texts that replace the English ones, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The type has no template.</exception>
    internal static void ApplyTo(SlideLayout layout, SlideLayoutType type, PlaceholderPromptTexts? prompts = null)
    {
        ArgumentNullException.ThrowIfNull(layout);
        using Stream template = Sized(type, layout.HomePresentation.SlideSize);
        DefaultTemplate.ReadPage(layout, PageSchema.Layout, template, "slideLayout.xml");
        if (prompts is not null)
        {
            DefaultTemplate.ApplyPrompts(layout, prompts);
        }
    }

    // The templates are laid out on the default slide; another slide size stretches the frames with it.
    private static Stream Sized(SlideLayoutType type, SlideSize size)
    {
        Stream template = Open(type);
        if (size.Width.Emu == DefaultWidth && size.Height.Emu == DefaultHeight)
        {
            return template;
        }

        using (template)
        {
            var stretched = new MemoryStream();
            using (var reader = XmlReader.Create(template, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            {
                var document = XDocument.Load(reader);
                DefaultTemplate.ScaleFrames(document, size.Width.Emu, DefaultWidth, size.Height.Emu, DefaultHeight);
                document.Save(stretched);
            }

            stretched.Position = 0;
            return stretched;
        }
    }

    private static FrozenDictionary<SlideLayoutType, byte[]> Read()
    {
        XNamespace p = PresentationNamespace;
        IEnumerable<XElement> layouts = Enumerable.Range(1, DefaultTemplate.LayoutCount)
            .Select(static n => Load(string.Create(CultureInfo.InvariantCulture, $"slideLayout{n}.xml")))
            .Concat(Load("layout-types.xml").Elements(p + "sldLayout"));
        return layouts.ToFrozenDictionary(static layout => SlideLayoutTypeTokens.Parse((string)layout.Attribute("type")!), Write);
    }

    private static XElement Load(string part)
    {
        using Stream stream = DefaultTemplate.OpenResource(part);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }

    private static byte[] Write(XElement layout)
    {
        // An element of layout-types.xml takes the namespace declarations of its root with it.
        var copy = new XElement(layout);
        foreach (XAttribute declaration in layout.Ancestors().SelectMany(static a => a.Attributes()).Where(static a => a.IsNamespaceDeclaration && a.Name.LocalName != "xmlns"))
        {
            if (copy.Attribute(declaration.Name) is null)
            {
                copy.Add(new XAttribute(declaration));
            }
        }

        // The template is an arrangement of placeholders: the decoration that a layout of the default master has does not belong to it.
        XNamespace p = PresentationNamespace;
        copy.Descendants(p + "sp").Where(shape => !shape.Descendants(p + "ph").Any()).Remove();
        using var stream = new MemoryStream();
        copy.Save(stream);
        return stream.ToArray();
    }
}
