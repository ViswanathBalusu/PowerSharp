// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Diffing;

/// <summary>
/// A deck as a save writes it, taken apart so that a merge can tell for each page and shape whether two decks have the same (spec 40 FR-ENH-006). The model and the detectors of the diff
/// name what changed; this class is the proof that nothing else did.
/// </summary>
/// <remarks>
/// Relationship identifiers are replaced by what they lead to: a page by its ID, a link by its target, and any other part by a hash of it with everything that it leads to. So a chart is another
/// one when a cell of its workbook is. IDs for the co-authoring of PowerPoint, which it changes with every save, do not count.
/// </remarks>
internal sealed class SavedDeck : IDisposable
{
    private const string PresentationMl = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly HashSet<string> s_shapes = new(StringComparer.Ordinal) { "sp", "grpSp", "graphicFrame", "cxnSp", "pic", "contentPart", "AlternateContent" };

    // Lists of pages, which the merge compares by their matches, and what does not belong to the content.
    private static readonly HashSet<string> s_lists = new(StringComparer.Ordinal) { "sldIdLst", "sldMasterIdLst", "notesMasterIdLst", "handoutMasterIdLst", "sldLayoutIdLst" };
    private static readonly HashSet<string> s_ignoredParts = new(StringComparer.Ordinal) { "slide", "slideMaster", "slideLayout", "viewProps", "commentAuthors", "authors", "printerSettings" };
    private static readonly HashSet<string> s_ignoredPackageParts = new(StringComparer.Ordinal) { "officeDocument", "core-properties", "extended-properties", "thumbnail" };

    private readonly OperationScope _scope;
    private readonly OpcPackage _package;
    private readonly OpcPart _root;
    private readonly Dictionary<string, OpcPart> _parts = new(StringComparer.Ordinal);
    private readonly Dictionary<PartName, string> _pages = [];
    private readonly Dictionary<PartName, string> _hashes = [];
    private readonly HashSet<PartName> _open = [];
    private readonly Dictionary<PartName, SavedPage> _read = [];

    private SavedDeck(byte[] bytes)
    {
        Bytes = bytes;
        _scope = new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(DiagnosticsSinks.Null));
        _package = OpcPackage.Open(new MemoryStream(bytes, writable: false), new PackageReadOptions(), _scope);
        _root = Follow(_package.Relationships, "officeDocument").First();
        XElement presentation = Load(_root);
        ListPages(_root, presentation, "sldId", "slide:");
        foreach (OpcPart master in ListPages(_root, presentation, "sldMasterId", "master:"))
        {
            _ = ListPages(master, Load(master), "sldLayoutId", "layout:");
        }
    }

    /// <summary>Gets the saved file.</summary>
    public byte[] Bytes { get; }

    /// <summary>Saves a deck, which stays as it is. The bytes have no encryption, also when the deck has a password: they are for the merge alone.</summary>
    public static SavedDeck Of(Presentation presentation)
    {
        using var stream = new MemoryStream();
        presentation.WritePlainPackage(stream, presentation.VbaProject is null ? DocumentFormat.Pptx : DocumentFormat.Pptm);
        return new SavedDeck(stream.ToArray());
    }

    /// <summary>Gets what a page has. A notes slide is found by its slide.</summary>
    public SavedPage? Find(SlideBase? page)
    {
        OpcPart? part = page switch
        {
            Slide slide => _parts.GetValueOrDefault("slide:" + Number(slide.Id)),
            SlideLayout layout => _parts.GetValueOrDefault("layout:" + Number(layout.Id)),
            SlideMaster master => _parts.GetValueOrDefault("master:" + Number(master.Id)),
            NotesSlide { Slide: { } owner } => _parts.GetValueOrDefault("slide:" + Number(owner.Id)) is { } slide ? Follow(slide.Relationships, "notesSlide").FirstOrDefault() : null,
            _ => null,
        };
        if (part is null)
        {
            return null;
        }

        if (!_read.TryGetValue(part.Name, out SavedPage? read))
        {
            read = Read(part);
            _read.Add(part.Name, read);
        }

        return read;
    }

    /// <summary>Gets what the deck itself has besides its pages and its core properties, by the names of the elements and parts.</summary>
    public IReadOnlyDictionary<string, string> DeckProperties()
    {
        var properties = new SortedDictionary<string, string>(StringComparer.Ordinal);
        XElement root = Load(_root);
        foreach (XElement list in root.Descendants().Where(static element => element.Name.LocalName is "sectionLst").ToArray())
        {
            RemoveWithExtension(list);
        }

        AddProperties(properties, root, _root);
        AddParts(properties, _root.Relationships, _root, s_ignoredParts);

        // The presentation names the theme of a master once more, and there it is compared.
        PartName[] themes = [.. ThemesOf(_root)];
        PartName[] known = [.. _parts.Where(static page => page.Key.StartsWith("master:", StringComparison.Ordinal)).SelectMany(page => ThemesOf(page.Value))];
        if (themes.All(known.Contains))
        {
            _ = properties.Remove("theme");
        }

        AddParts(properties, _package.Relationships, null, s_ignoredPackageParts);
        return properties;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _package.Dispose();
        _scope.Dispose();
    }

    private IEnumerable<PartName> ThemesOf(OpcPart part)
    {
        return Follow(part.Relationships, "theme").Select(static theme => theme.Name);
    }

    private static string Number(uint id)
    {
        return id.ToString(CultureInfo.InvariantCulture);
    }

    private static IEnumerable<OpcPart> ListPages(SavedDeck deck, OpcPart owner, XElement root, string element, string prefix)
    {
        foreach (XElement entry in root.Descendants(XName.Get(element, PresentationMl)))
        {
            if (entry.Attribute(XName.Get("id", Relationships)) is { } relationship
                && owner.Relationships.GetById(relationship.Value) is { } target
                && deck.PartOf(target) is { } part)
            {
                string name = prefix + entry.Attribute("id")?.Value;
                deck._parts[name] = part;
                deck._pages[part.Name] = name;
                yield return part;
            }
        }
    }

    private OpcPart[] ListPages(OpcPart owner, XElement root, string element, string prefix)
    {
        return [.. ListPages(this, owner, root, element, prefix)];
    }

    private SavedPage Read(OpcPart part)
    {
        XElement root = Load(part);
        var shapes = new Dictionary<uint, string>();
        if (root.Element(XName.Get("cSld", PresentationMl)) is { } content)
        {
            if (content.Element(XName.Get("spTree", PresentationMl)) is { } tree)
            {
                ReadShapes(tree, part, shapes);
                tree.Remove();
            }

            // The parts of the content count on their own: the background is another property than the name.
            root.Add(content.Elements());
            root.Add(content.Attributes());
            content.Remove();
        }

        var properties = new SortedDictionary<string, string>(StringComparer.Ordinal);
        AddProperties(properties, root, part);
        AddParts(properties, part.Relationships, part, s_ignoredParts);
        if (Follow(part.Relationships, "slideLayout").FirstOrDefault() is { } layout && _pages.TryGetValue(layout.Name, out string? name))
        {
            properties["layout"] = name;
        }

        return new SavedPage(properties, shapes);
    }

    private void ReadShapes(XElement container, OpcPart part, Dictionary<uint, string> shapes)
    {
        foreach (XElement shape in container.Elements().Where(static element => s_shapes.Contains(element.Name.LocalName)))
        {
            XElement? identity = shape.Descendants().FirstOrDefault(static element => element.Name.LocalName == "cNvPr");
            if (identity?.Attribute("id") is not { } id || !uint.TryParse(id.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
            {
                continue;
            }

            var copy = new XElement(shape);
            copy.Descendants().First(static element => element.Name.LocalName == "cNvPr").SetAttributeValue("id", null);
            if (shape.Name.LocalName == "grpSp")
            {
                // The shapes of a group count on their own.
                copy.Elements().Where(static element => s_shapes.Contains(element.Name.LocalName)).Remove();
                ReadShapes(shape, part, shapes);
            }

            shapes[number] = Canonical(copy, part.Relationships);
        }
    }

    private void AddProperties(SortedDictionary<string, string> properties, XElement root, OpcPart part)
    {
        foreach (XAttribute attribute in root.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "Ignorable"))
        {
            properties["@" + attribute.Name.LocalName] = attribute.Value;
        }

        foreach (XElement element in root.Elements().Where(static element => !s_lists.Contains(element.Name.LocalName)))
        {
            // An alternative of the transition or the timing is one.
            string name = element.Name == XName.Get("AlternateContent", Compatibility)
                ? element.Elements().Elements().FirstOrDefault()?.Name.LocalName ?? element.Name.LocalName
                : element.Name.LocalName;
            string text = Canonical(new XElement(element), part.Relationships);
            if (text.Length > 0)
            {
                properties[name] = properties.TryGetValue(name, out string? other) ? other + text : text;
            }
        }
    }

    // What a part has without naming it in its XML, such as the notes and the theme.
    private void AddParts(SortedDictionary<string, string> properties, RelationshipCollection relationships, OpcPart? owner, HashSet<string> ignored)
    {
        string text = string.Empty;
        if (owner is not null)
        {
            // The mention of the comments is left out where a page is compared, so here they count.
            XElement root = Load(owner);
            root.Descendants().Where(static element => element.Name.LocalName == "commentRel").Remove();
            text = root.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        foreach (IGrouping<string, Relationship> group in relationships.GroupBy(static relationship => TypeOf(relationship), StringComparer.Ordinal))
        {
            string[] values = [.. group
                .Where(relationship => !text.Contains("\"" + relationship.Id + "\"", StringComparison.Ordinal))
                .Select(TokenOf)
                .Order(StringComparer.Ordinal)];
            if (values.Length > 0 && !ignored.Contains(group.Key))
            {
                properties[group.Key] = string.Join(' ', values);
            }
        }
    }

    private string Canonical(XElement element, RelationshipCollection relationships)
    {
        foreach (XElement inside in element.DescendantsAndSelf().ToArray())
        {
            // Comments are compared as such.
            if (inside.Name.LocalName is "creationId" or "modId" or "commentRel")
            {
                RemoveWithExtension(inside);
                continue;
            }

            foreach (XAttribute attribute in inside.Attributes().ToArray())
            {
                if (attribute.IsNamespaceDeclaration)
                {
                    attribute.Remove();
                }
                else if (attribute.Name.NamespaceName == Relationships && relationships.GetById(attribute.Value) is { } relationship)
                {
                    attribute.Value = TokenOf(relationship);
                }
            }
        }

        // An extension list that only had an identifier is as good as none.
        return element is { Name.LocalName: "extLst", HasElements: false } ? string.Empty : element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    private static void RemoveWithExtension(XElement element)
    {
        if (element.Parent is not { Name.LocalName: "ext" } extension)
        {
            if (element.Parent is not null)
            {
                element.Remove();
            }

            return;
        }

        XElement? list = extension.Parent;
        if (list is null)
        {
            element.Remove();
            return;
        }

        extension.Remove();
        if (list is { HasElements: false, Parent: not null, Name.LocalName: "extLst" })
        {
            list.Remove();
        }
    }

    private string TokenOf(Relationship relationship)
    {
        return PartOf(relationship) is { } part
            ? _pages.TryGetValue(part.Name, out string? page) ? page : "part:" + HashOf(part)
            : "target:" + relationship.Target;
    }

    private string HashOf(OpcPart part)
    {
        if (_hashes.TryGetValue(part.Name, out string? known))
        {
            return known;
        }

        if (!_open.Add(part.Name))
        {
            // A part that leads back to itself, as notes do to their slide.
            return "cycle";
        }

        byte[] bytes;
        using (Stream stream = part.OpenRead())
        using (var copy = new MemoryStream())
        {
            stream.CopyTo(copy);
            bytes = copy.ToArray();
        }

        if (part.ContentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase) && part.Relationships.Count > 0)
        {
            bytes = Encoding.UTF8.GetBytes(Canonical(Load(part), part.Relationships) + string.Join(' ', part.Relationships.Select(TokenOf).Order(StringComparer.Ordinal)));
        }

        _ = _open.Remove(part.Name);
        string hash = part.ContentType + " " + Convert.ToHexString(SHA256.HashData(bytes));
        _hashes.Add(part.Name, hash);
        return hash;
    }

    private IEnumerable<OpcPart> Follow(RelationshipCollection relationships, string type)
    {
        return relationships.Where(relationship => TypeOf(relationship) == type).Select(PartOf).OfType<OpcPart>();
    }

    private OpcPart? PartOf(Relationship relationship)
    {
        return relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } name ? _package.GetPart(name) : null;
    }

    private static string TypeOf(Relationship relationship)
    {
        return relationship.Type[(relationship.Type.LastIndexOf('/') + 1)..];
    }

    private static XElement Load(OpcPart part)
    {
        using Stream stream = part.OpenRead();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }
}

/// <summary>What a page has in a <see cref="SavedDeck"/>.</summary>
/// <param name="Properties">What the page itself has, by the names of the elements, attributes (with an "@") and parts.</param>
/// <param name="Shapes">The shapes by their IDs, each without its ID and, for a group, without the shapes in it.</param>
internal sealed record SavedPage(IReadOnlyDictionary<string, string> Properties, IReadOnlyDictionary<uint, string> Shapes)
{
    /// <summary>Whether two pages have the same.</summary>
    public static bool AreEqual(SavedPage? first, SavedPage? second)
    {
        return first is null || second is null
            ? ReferenceEquals(first, second)
            : AreEqual(first.Properties, second.Properties) && AreEqual(first.Shapes, second.Shapes);
    }

    private static bool AreEqual<TKey>(IReadOnlyDictionary<TKey, string> first, IReadOnlyDictionary<TKey, string> second)
    {
        return first.Count == second.Count && first.All(pair => second.TryGetValue(pair.Key, out string? other) && string.Equals(pair.Value, other, StringComparison.Ordinal));
    }
}
