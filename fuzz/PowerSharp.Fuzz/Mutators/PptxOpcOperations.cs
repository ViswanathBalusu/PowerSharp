// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The operations of the PPTX mutator on the content types and on the relationships of a package (T21.18.01, ECMA-376 part 2 sections 10 and 9):
/// they change what the package says about its parts, so that a part has a type that is not its own, a relationship leads nowhere, in a circle or out
/// of the package, and identifiers repeat. They work on the tree of the XML, so the result stays well-formed unless an operation says otherwise.
/// </summary>
internal static class PptxOpcOperations
{
    private static readonly XmlMutator s_xml = new();

    private static readonly string[] s_targetModes = ["External", "Internal", "external", string.Empty, "Bogus", " External"];

    private static readonly string[] s_hostileTargets =
    [
        "../../../../etc/passwd", "..\\..\\x.xml", "/", string.Empty, "#frag", "slides/slide1.xml#a", "http://example.com/a", "https://example.com/x?y=1", "file:///C:/x.xml",
        "mailto:a@b", "\\\\host\\share\\f", "%2e%2e/%2e%2e/x.xml", "a/./b/../c.xml", "slides/slide1.xml?x=1", "slides/slide1.xml ", "slides/slide1.xml.", "[Content_Types].xml",
        "_rels/.rels", ".", "..", "./", "slides//slide1.xml", "slides/Slide1.XML", "missing.xml", "../missing/x.xml", "slides/slide%201.xml", "\u00E9.xml", "data:text/xml,<a/>",
    ];

    private static readonly string[] s_ids =
    [
        string.Empty, " ", "1", "rId", "rId0", "rId-1", "rId 1", "RID1", "rId1 ", "r:id", "rId" + "9999999999", "\u00E9", "rId\u0001", "a.b", "-1",
    ];

    // ---- content types ----------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Gives an <c>Override</c> or a <c>Default</c> another content type, the content type of the main part more often than the others.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a content type changed.</returns>
    public static bool ChangeContentType(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenContentTypes(package, out ZipEntryModel? entry, out XmlModel? model))
        {
            return false;
        }

        List<XmlElement> items = TypeItems(model);
        if (items.Count == 0)
        {
            return false;
        }

        XmlElement item = items[random.Next(items.Count)];
        if (random.OneIn(3))
        {
            XmlElement? main = items.FirstOrDefault(static candidate => string.Equals(AttributeOf(candidate, "PartName"), "/ppt/presentation.xml", StringComparison.OrdinalIgnoreCase));
            item = main ?? item;
        }

        SetAttribute(model, item, "ContentType", PptxCatalog.ContentTypes[random.Next(PptxCatalog.ContentTypes.Count)]);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Takes an <c>Override</c> or a <c>Default</c> out of the content types.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an item was removed.</returns>
    public static bool RemoveContentType(PptxPackage package, MutationContext context)
    {
        if (!OpenContentTypes(package, out ZipEntryModel? entry, out XmlModel? model))
        {
            return false;
        }

        List<XmlElementInfo> items = [.. model.Flatten().Where(static info => info.Element.LocalName is "Override" or "Default")];
        if (items.Count == 0)
        {
            return false;
        }

        XmlElementInfo item = items[context.Random.Next(items.Count)];
        _ = item.Siblings.Remove(item.Element);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Adds an <c>Override</c> for a part name, a variant of the name of a part that is there or another name, with a content type of the catalog.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an item was added.</returns>
    public static bool AddOverride(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenContentTypes(package, out ZipEntryModel? entry, out XmlModel? model))
        {
            return false;
        }

        string name;
        ZipEntryModel? part = random.OneIn(4) ? null : package.Pick(random, static candidate => !PptxPackage.IsRelationships(candidate));
        if (part is null)
        {
            name = PptxCatalog.PartNames[random.Next(PptxCatalog.PartNames.Count)];
        }
        else
        {
            name = PptxEntryOperations.DamagedName(PptxPackage.NameOf(part), random);
            if (random.OneIn(3))
            {
                name = PptxPackage.NameOf(part);
            }
        }

        var item = new XmlElement("Override") { SelfClosing = true };
        item.Attributes.Add(new XmlAttribute("PartName", model.Fit(XmlModel.EscapeAttribute(name.StartsWith('/') || random.OneIn(6) ? name : "/" + name, '"'))));
        item.Attributes.Add(new XmlAttribute("ContentType", model.Fit(XmlModel.EscapeAttribute(PptxCatalog.ContentTypes[random.Next(PptxCatalog.ContentTypes.Count)], '"'))));
        InsertChild(model.Root!, item, random);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Adds a <c>Default</c> for an extension, one that a part of the package has or another, with a content type of the catalog; or changes the extension of one that is there.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an item was added or changed.</returns>
    public static bool ChangeDefaultExtension(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenContentTypes(package, out ZipEntryModel? entry, out XmlModel? model))
        {
            return false;
        }

        string[] extensions = ["xml", "rels", "png", "jpeg", "jpg", "bin", "vml", "emf", "wmf", "mp4", string.Empty, ".xml", "XML", "xml ", "x.y", "rels.", "x\u00E9"];
        string extension = extensions[random.Next(extensions.Length)];
        List<XmlElement> defaults = [.. TypeItems(model).Where(static item => item.LocalName == "Default")];
        if (defaults.Count > 0 && random.OneIn(2))
        {
            SetAttribute(model, defaults[random.Next(defaults.Count)], "Extension", extension);
        }
        else
        {
            var item = new XmlElement("Default") { SelfClosing = true };
            item.Attributes.Add(new XmlAttribute("Extension", model.Fit(XmlModel.EscapeAttribute(extension, '"'))));
            item.Attributes.Add(new XmlAttribute("ContentType", model.Fit(XmlModel.EscapeAttribute(PptxCatalog.ContentTypes[random.Next(PptxCatalog.ContentTypes.Count)], '"'))));
            InsertChild(model.Root!, item, random);
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Copies an <c>Override</c> or a <c>Default</c> and gives the copy another content type, so that one part has two.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an item was copied.</returns>
    public static bool ConflictingContentType(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenContentTypes(package, out ZipEntryModel? entry, out XmlModel? model))
        {
            return false;
        }

        List<XmlElement> items = TypeItems(model);
        if (items.Count == 0)
        {
            return false;
        }

        XmlElement copy = items[random.Next(items.Count)].Clone();
        SetAttribute(model, copy, "ContentType", PptxCatalog.ContentTypes[random.Next(PptxCatalog.ContentTypes.Count)]);
        if (random.OneIn(3))
        {
            SetAttribute(model, copy, copy.Attributes.Any(static attribute => attribute.Name == "PartName") ? "PartName" : "Extension", copy.Attributes.Any(static attribute => attribute.Name == "PartName") ? "/PPT/Presentation.xml" : "XML");
        }

        InsertChild(model.Root!, copy, random);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Applies the XML mutator to the content types.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when the content types changed.</returns>
    public static bool MutateContentTypesXml(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = package.Find(PptxPackage.ContentTypesName);
        byte[]? content = entry is null ? null : PptxPackage.ContentOf(entry);
        if (entry is null || content is null)
        {
            return false;
        }

        PptxPackage.SetContent(entry, s_xml.Mutate(content, context));
        return true;
    }

    /// <summary>Takes the content types out of the package, so that every type has to be inferred.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when the entry was removed.</returns>
    public static bool RemoveContentTypesPart(PptxPackage package, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ZipEntryModel? entry = package.Find(PptxPackage.ContentTypesName);
        return entry is not null && package.Entries.Count > 1 && package.Entries.Remove(entry);
    }

    // ---- relationships ----------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Gives a relationship another type: that of another part kind, the Strict one, a case variant or none.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a type changed.</returns>
    public static bool ChangeRelationshipType(PptxPackage package, MutationContext context)
    {
        if (!OpenRelationship(package, context.Random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out _))
        {
            return false;
        }

        SetAttribute(model, relationship, "Type", PptxCatalog.RelationshipTypes[context.Random.Next(PptxCatalog.RelationshipTypes.Count)]);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Points a relationship at another part, at itself, at a part that is not there or out of the package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a target changed.</returns>
    public static bool RetargetRelationship(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenRelationship(package, random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out string? relsName))
        {
            return false;
        }

        string target = ChooseTarget(package, relsName, random, out bool external);
        SetAttribute(model, relationship, "Target", target);
        if (external)
        {
            SetAttribute(model, relationship, "TargetMode", "External");
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Changes, adds or removes the <c>TargetMode</c> of a relationship.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when the mode changed.</returns>
    public static bool ChangeTargetMode(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenRelationship(package, random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out _))
        {
            return false;
        }

        if (random.OneIn(4))
        {
            _ = relationship.Attributes.RemoveAll(static attribute => attribute.Name == "TargetMode");
        }
        else
        {
            SetAttribute(model, relationship, "TargetMode", s_targetModes[random.Next(s_targetModes.Length)]);
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Gives a relationship an identifier that another one has, a damaged one, or none, which also breaks the references of <c>r:id</c> in the part.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an identifier changed.</returns>
    public static bool ChangeRelationshipId(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenRelationship(package, random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out _))
        {
            return false;
        }

        List<XmlElement> others = [.. model.Flatten().Select(static info => info.Element).Where(candidate => candidate.LocalName == "Relationship" && !ReferenceEquals(candidate, relationship))];
        switch (random.Next(4))
        {
            case 0 when others.Count > 0:
                SetAttribute(model, relationship, "Id", AttributeOf(others[random.Next(others.Count)], "Id") ?? "rId1");
                break;
            case 1:
                _ = relationship.Attributes.RemoveAll(static attribute => attribute.Name is "Id" or "Type" or "Target");
                break;
            default:
                SetAttribute(model, relationship, "Id", s_ids[random.Next(s_ids.Length)]);
                break;
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Takes one of the three attributes that a relationship needs out of it.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when an attribute was removed.</returns>
    public static bool RemoveRelationshipAttribute(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (!OpenRelationship(package, random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out _))
        {
            return false;
        }

        string[] names = ["Id", "Type", "Target"];
        string name = names[random.Next(names.Length)];
        if (relationship.Attributes.RemoveAll(attribute => attribute.Name == name) == 0)
        {
            return false;
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Adds relationships to a part: one, or a long list of them, to parts of the package, to the part itself or out of the package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when relationships were added.</returns>
    public static bool AddRelationships(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.Pick(random, PptxPackage.IsRelationships);
        XmlModel? model = entry is null ? null : PptxPackage.ReadXml(entry);
        if (entry is null || model is null)
        {
            return false;
        }

        string relsName = PptxPackage.NameOf(entry);
        int count = random.OneIn(5) ? 8 + random.Next(33) : 1;
        count = Math.Min(count, package.Budget(context) / 160);
        if (count < 1)
        {
            return false;
        }

        List<XmlElement> existing = [.. model.Flatten().Select(static info => info.Element).Where(static candidate => candidate.LocalName == "Relationship")];
        string type = PptxCatalog.RelationshipTypes[random.Next(PptxCatalog.RelationshipTypes.Count)];
        for (int i = 0; i < count; i++)
        {
            var relationship = new XmlElement("Relationship") { SelfClosing = true };
            string id = random.OneIn(6) && existing.Count > 0 ? AttributeOf(existing[random.Next(existing.Count)], "Id") ?? "rId1" : "rId" + (900 + i).ToString(CultureInfo.InvariantCulture);
            string target = ChooseTarget(package, relsName, random, out bool external);
            relationship.Attributes.Add(new XmlAttribute("Id", model.Fit(XmlModel.EscapeAttribute(id, '"'))));
            relationship.Attributes.Add(new XmlAttribute("Type", model.Fit(XmlModel.EscapeAttribute(count > 1 && !random.OneIn(4) ? type : PptxCatalog.RelationshipTypes[random.Next(PptxCatalog.RelationshipTypes.Count)], '"'))));
            relationship.Attributes.Add(new XmlAttribute("Target", model.Fit(XmlModel.EscapeAttribute(target, '"'))));
            if (external)
            {
                relationship.Attributes.Add(new XmlAttribute("TargetMode", "External"));
            }

            InsertChild(model.Root!, relationship, random);
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Takes a relationship out of a part, or all of them.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a relationship was removed.</returns>
    public static bool RemoveRelationship(PptxPackage package, MutationContext context)
    {
        if (!OpenRelationship(package, context.Random, out ZipEntryModel? entry, out XmlModel? model, out XmlElement? relationship, out _))
        {
            return false;
        }

        if (context.Random.OneIn(6))
        {
            foreach (XmlElementInfo info in model.Flatten().Where(static info => info.Element.LocalName == "Relationship"))
            {
                _ = info.Siblings.Remove(info.Element);
            }
        }
        else
        {
            XmlElementInfo found = model.Flatten().First(info => ReferenceEquals(info.Element, relationship));
            _ = found.Siblings.Remove(relationship);
        }

        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Gives two relationships the target of each other.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when two targets were exchanged.</returns>
    public static bool SwapRelationshipTargets(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.Pick(random, PptxPackage.IsRelationships);
        XmlModel? model = entry is null ? null : PptxPackage.ReadXml(entry);
        if (entry is null || model is null)
        {
            return false;
        }

        List<XmlElement> relationships = [.. model.Flatten().Select(static info => info.Element).Where(static candidate => candidate.LocalName == "Relationship")];
        if (relationships.Count < 2)
        {
            return false;
        }

        XmlElement first = relationships[random.Next(relationships.Count)];
        XmlElement second = relationships[random.Next(relationships.Count)];
        string firstTarget = AttributeOf(first, "Target") ?? string.Empty;
        SetRawAttribute(first, "Target", AttributeOf(second, "Target") ?? string.Empty);
        SetRawAttribute(second, "Target", firstTarget);
        PptxPackage.WriteXml(entry, model);
        return true;
    }

    /// <summary>Gives a part that has no relationships a part of its own, which leads to the layout, the master, the slide or a notes part, a circle among them.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a relationships part was added.</returns>
    public static bool CreateRelationshipsPart(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? part = package.Pick(random, name => PptxPackage.IsXmlPart(name) && package.Find(RelsNameOf(name)) is null);
        if (part is null)
        {
            return false;
        }

        string partName = PptxPackage.NameOf(part);
        string relsName = RelsNameOf(partName);
        var text = new System.Text.StringBuilder("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        int count = 1 + random.Next(3);
        for (int i = 0; i < count; i++)
        {
            string target = ChooseTarget(package, relsName, random, out bool external);
            string type = PptxCatalog.RelationshipTypes[random.Next(PptxCatalog.RelationshipTypes.Count)];
            _ = text.Append("<Relationship Id=\"rId").Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append("\" Type=\"").Append(XmlModel.EscapeAttribute(type, '"'))
                .Append("\" Target=\"").Append(XmlModel.EscapeAttribute(target, '"')).Append('"').Append(external ? " TargetMode=\"External\"" : string.Empty).Append("/>");
        }

        _ = text.Append("</Relationships>");
        byte[] content = System.Text.Encoding.UTF8.GetBytes(text.ToString());
        if (content.Length > package.Budget(context))
        {
            return false;
        }

        package.Insert(PptxPackage.Create(relsName, content), random);
        return true;
    }

    /// <summary>Takes a relationships part out of the package.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part was removed.</returns>
    public static bool RemoveRelationshipsPart(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = package.Pick(context.Random, PptxPackage.IsRelationships);
        return entry is not null && package.Entries.Remove(entry);
    }

    /// <summary>Applies the XML mutator to a relationships part.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool MutateRelationshipsXml(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = package.Pick(context.Random, PptxPackage.IsRelationships);
        byte[]? content = entry is null ? null : PptxPackage.ContentOf(entry);
        if (entry is null || content is null)
        {
            return false;
        }

        PptxPackage.SetContent(entry, s_xml.Mutate(content, context));
        return true;
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Gets the name of the relationships part of a part.</summary>
    /// <param name="partName">The part name without a leading slash.</param>
    /// <returns>The name, such as <c>ppt/slides/_rels/slide1.xml.rels</c>.</returns>
    internal static string RelsNameOf(string partName)
    {
        int slash = partName.LastIndexOf('/');
        return slash < 0 ? "_rels/" + partName + ".rels" : partName[..(slash + 1)] + "_rels/" + partName[(slash + 1)..] + ".rels";
    }

    private static bool OpenContentTypes(PptxPackage package, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ZipEntryModel? entry, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out XmlModel? model)
    {
        entry = package.Readable(static name => string.Equals(name, PptxPackage.ContentTypesName, StringComparison.Ordinal)).FirstOrDefault();
        model = entry is null ? null : PptxPackage.ReadXml(entry);
        return model is not null;
    }

    private static bool OpenRelationship(
        PptxPackage package,
        FuzzRandom random,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ZipEntryModel? entry,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out XmlModel? model,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out XmlElement? relationship,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? relsName)
    {
        // The relationships that have relationships in them: the parts are picked first, so that a package with one long list does not hide the others.
        List<(ZipEntryModel Entry, XmlModel Model)> parts = [];
        foreach (ZipEntryModel candidate in package.Readable(PptxPackage.IsRelationships))
        {
            XmlModel? candidateModel = PptxPackage.ReadXml(candidate);
            if (candidateModel is not null && candidateModel.Flatten().Any(static info => info.Element.LocalName == "Relationship"))
            {
                parts.Add((candidate, candidateModel));
            }
        }

        if (parts.Count == 0)
        {
            entry = null;
            model = null;
            relationship = null;
            relsName = null;
            return false;
        }

        (entry, model) = parts[random.Next(parts.Count)];
        List<XmlElement> relationships = [.. model.Flatten().Select(static info => info.Element).Where(static candidate => candidate.LocalName == "Relationship")];
        relationship = relationships[random.Next(relationships.Count)];
        relsName = PptxPackage.NameOf(entry);
        return true;
    }

    private static List<XmlElement> TypeItems(XmlModel model)
    {
        return [.. model.Flatten().Select(static info => info.Element).Where(static element => element.LocalName is "Override" or "Default")];
    }

    private static string? AttributeOf(XmlElement element, string name)
    {
        return element.Attributes.FirstOrDefault(attribute => attribute.Name == name)?.Value;
    }

    private static void SetRawAttribute(XmlElement element, string name, string rawValue)
    {
        XmlAttribute? attribute = element.Attributes.FirstOrDefault(candidate => candidate.Name == name);
        if (attribute is null)
        {
            element.Attributes.Add(new XmlAttribute(name, rawValue));
        }
        else
        {
            attribute.Value = rawValue;
            attribute.Literal = null;
        }
    }

    /// <summary>Sets an attribute to a plain value, which is escaped for the document.</summary>
    /// <param name="model">The document.</param>
    /// <param name="element">The element.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="value">The plain value.</param>
    internal static void SetAttribute(XmlModel model, XmlElement element, string name, string value)
    {
        XmlAttribute? attribute = element.Attributes.FirstOrDefault(candidate => candidate.Name == name);
        if (attribute is null)
        {
            element.Attributes.Add(new XmlAttribute(name, model.Fit(XmlModel.EscapeAttribute(value, '"'))));
        }
        else
        {
            attribute.Value = model.Fit(XmlModel.EscapeAttribute(value, attribute.Quote));
            attribute.Literal = null;
        }
    }

    private static void InsertChild(XmlElement parent, XmlNode child, FuzzRandom random)
    {
        parent.SelfClosing = false;
        parent.MissingEnd = false;
        parent.Children.Insert(random.Next(parent.Children.Count + 1), child);
    }

    /// <summary>Chooses the target of a relationship in the part that the relationships belong to: a part of the package, that part, a part that is not there or an address outside.</summary>
    private static string ChooseTarget(PptxPackage package, string relsName, FuzzRandom random, out bool external)
    {
        external = false;
        string directory = SourceDirectory(relsName);
        switch (random.Next(8))
        {
            case 0:
                string target = s_hostileTargets[random.Next(s_hostileTargets.Length)];
                external = target.Contains("://", StringComparison.Ordinal) && random.OneIn(2);
                return target;
            case 1:
                string? self = SourcePart(relsName);
                return self is null ? "/" : random.OneIn(2) ? PptxEntryOperations.RelativePath(directory, self) : "/" + self;
            default:
                ZipEntryModel? part = package.Pick(random, static name => !PptxPackage.IsRelationships(name));
                if (part is null)
                {
                    return "missing.xml";
                }

                string name = PptxPackage.NameOf(part);
                return random.Next(4) switch
                {
                    0 => "/" + name,
                    1 => name,
                    2 => PptxEntryOperations.RelativePath(directory, name).Replace("../", "../../", StringComparison.Ordinal),
                    _ => PptxEntryOperations.RelativePath(directory, name),
                };
        }
    }

    private static string SourceDirectory(string relsName)
    {
        int marker = relsName.LastIndexOf("_rels/", StringComparison.Ordinal);
        return marker <= 0 ? string.Empty : relsName[..marker];
    }

    private static string? SourcePart(string relsName)
    {
        int marker = relsName.LastIndexOf("_rels/", StringComparison.Ordinal);
        if (marker < 0 || !relsName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string file = relsName[(marker + 6)..^5];
        return file.Length == 0 ? null : relsName[..marker] + file;
    }
}
