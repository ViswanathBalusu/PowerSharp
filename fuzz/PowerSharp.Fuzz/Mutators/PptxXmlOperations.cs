// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The operations of the PPTX mutator on the XML of the parts of a package (T21.18.01): the structure of a part (shapes, text, the lists of IDs and
/// the containers a reader needs), the values of its attributes, and its markup compatibility blocks (<c>mc:AlternateContent</c> with its
/// <c>mc:Choice</c> and <c>mc:Fallback</c>, <c>mc:Ignorable</c>, <c>mc:MustUnderstand</c>, <c>mc:ProcessContent</c>, <c>mc:PreserveElements</c> and
/// <c>mc:PreserveAttributes</c>, ECMA-376 part 3). The operations read a part into the tree of <see cref="XmlModel"/>, change the tree and write it
/// back, so the result is well-formed whenever the operation does not mean to break the markup.
/// </summary>
internal static class PptxXmlOperations
{
    private static readonly XmlMutator s_xml = new();

    private static readonly string[] s_numbers =
    [
        "2147483647", "2147483648", "-2147483648", "-2147483649", "4294967295", "4294967296", "9223372036854775807", "99999999999999999999", "0", "-1", "1e9", "0.5", " 7", "7 ",
        "+7", "0x7", "\u0663", "\uFF11\uFF12", "1,5", "5.", ".5", "--5", "27273042329600", "-27273042329601", "51206400", "5144400000", "100000", "-100001", "1000",
    ];

    private static readonly string[] s_relationshipIds = ["rId0", "rId1", "rId2", "rId3", "rId9", "rId99", "rId1 ", " rId1", "rid1", "RId1", string.Empty, "r1", "1", "rId-1", "rId\u00E9"];

    private static readonly string[] s_directives = ["mc:MustUnderstand", "mc:ProcessContent", "mc:PreserveElements", "mc:PreserveAttributes", "mc:Ignorable"];

    private static readonly string[] s_directiveValues =
        ["p14", "fz", "p14:foo", "p14:*", "fz:foo fz:*", "*:*", "a14:*", "p14 a14", "fz:foo fz:bar fz:foo", "undeclared:x", "foo", "fz:", ":foo", string.Empty];

    // ---- structure --------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>Applies the XML mutator to a part: structure, namespaces, text, encoding, and now and then markup that is not well-formed.</summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool MutateXmlStructure(PptxPackage package, MutationContext context)
    {
        ZipEntryModel? entry = package.PickXmlPart(context.Random);
        byte[]? content = entry is null ? null : PptxPackage.ContentOf(entry);
        if (entry is null || content is null)
        {
            return false;
        }

        PptxPackage.SetContent(entry, s_xml.Mutate(content, context));
        return true;
    }

    /// <summary>
    /// Changes the tree of a part in the ways that a reader of PresentationML has to answer for: shapes that repeat, the containers of a part that are
    /// missing, children that are out of order, groups that nest deeply, and elements that appear where another part kind has them.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool EditTree(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.PickXmlPart(random);
        XmlModel? model = entry is null ? null : PptxPackage.ReadXml(entry);
        if (entry is null || model is null)
        {
            return false;
        }

        bool changed = random.Next(7) switch
        {
            0 => DuplicateShapes(model, package, context),
            1 => DeleteStructure(model, random),
            2 => MoveChild(model, random),
            3 => NestGroups(model, package, context),
            4 => GraftWithin(model, package, context),
            5 => GraftAcross(model, package, entry, context),
            _ => SwapChildren(model, random),
        };
        if (changed)
        {
            PptxPackage.WriteXml(entry, model);
        }

        return changed;
    }

    private static bool DuplicateShapes(XmlModel model, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<XmlElementInfo> candidates = Named(model, PptxCatalog.ShapeElements, includeRoot: false);
        if (candidates.Count == 0)
        {
            return false;
        }

        XmlElementInfo info = candidates[random.Next(candidates.Count)];
        int copies = random.OneIn(3) ? 2 + random.Next(30) : 1;
        copies = Math.Min(copies, package.Budget(context) / Math.Max(1, XmlModel.ElementText(info.Element).Length));
        if (copies < 1)
        {
            return false;
        }

        int index = info.Siblings.IndexOf(info.Element) + 1;
        for (int i = 0; i < copies; i++)
        {
            info.Siblings.Insert(index, info.Element.Clone());
        }

        return true;
    }

    private static bool DeleteStructure(XmlModel model, FuzzRandom random)
    {
        List<XmlElementInfo> candidates = Named(model, PptxCatalog.StructuralElements, includeRoot: false);
        if (candidates.Count == 0)
        {
            return false;
        }

        XmlElementInfo info = candidates[random.Next(candidates.Count)];
        int index = info.Siblings.IndexOf(info.Element);
        info.Siblings.RemoveAt(index);
        if (random.OneIn(3))
        {
            // The children stay: the container is gone, and what it held is one level up.
            info.Siblings.InsertRange(index, info.Element.Children);
        }

        return true;
    }

    private static bool MoveChild(XmlModel model, FuzzRandom random)
    {
        List<XmlElementInfo> parents = [.. model.Flatten().Where(static info => info.Element.Children.OfType<XmlElement>().Count() >= 2)];
        if (parents.Count == 0)
        {
            return false;
        }

        XmlElement parent = parents[random.Next(parents.Count)].Element;
        List<XmlElement> children = [.. parent.Children.OfType<XmlElement>()];
        XmlElement child = children[random.Next(children.Count)];
        _ = parent.Children.Remove(child);
        parent.Children.Insert(random.OneIn(2) ? 0 : parent.Children.Count, child);
        return true;
    }

    private static bool SwapChildren(XmlModel model, FuzzRandom random)
    {
        List<XmlElementInfo> parents = [.. model.Flatten().Where(static info => info.Element.Children.OfType<XmlElement>().Count() >= 2)];
        if (parents.Count == 0)
        {
            return false;
        }

        XmlElement parent = parents[random.Next(parents.Count)].Element;
        int[] positions = [.. Enumerable.Range(0, parent.Children.Count).Where(i => parent.Children[i] is XmlElement)];
        int first = positions[random.Next(positions.Length)];
        int second = positions[random.Next(positions.Length)];
        if (first == second)
        {
            return false;
        }

        (parent.Children[first], parent.Children[second]) = (parent.Children[second], parent.Children[first]);
        return true;
    }

    private static bool NestGroups(XmlModel model, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<XmlElementInfo> candidates = Named(model, PptxCatalog.ShapeElements, includeRoot: false);
        if (candidates.Count == 0)
        {
            return false;
        }

        XmlElementInfo info = candidates[random.Next(candidates.Count)];
        string prefix = info.Element.Prefix;
        string wrapperName = random.OneIn(3) ? info.Element.LocalName : "grpSp";
        string name = prefix.Length == 0 ? wrapperName : prefix + ":" + wrapperName;
        int[] depths = [2, 8, 32, 100, 400];
        int depth = Math.Min(depths[random.Next(depths.Length)], package.Budget(context) / (2 * name.Length + 5));
        if (depth < 2)
        {
            return false;
        }

        XmlElement current = info.Element;
        int index = info.Siblings.IndexOf(current);
        for (int i = 0; i < depth; i++)
        {
            var wrapper = new XmlElement(name);
            wrapper.Children.Add(current);
            current = wrapper;
        }

        info.Siblings[index] = current;
        return true;
    }

    private static bool GraftWithin(XmlModel model, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<XmlElementInfo> sources = Named(model, PptxCatalog.ShapeElements, includeRoot: false);
        List<XmlElementInfo> all = model.Flatten();
        if (sources.Count == 0 || all.Count == 0)
        {
            return false;
        }

        XmlElement copy = sources[random.Next(sources.Count)].Element.Clone();
        if (XmlModel.ElementText(copy).Length > package.Budget(context))
        {
            return false;
        }

        XmlElement destination = all[random.Next(all.Count)].Element;
        destination.SelfClosing = false;
        destination.MissingEnd = false;
        destination.Children.Insert(random.Next(destination.Children.Count + 1), copy);
        return true;
    }

    private static bool GraftAcross(XmlModel model, PptxPackage package, ZipEntryModel own, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? other = package.Pick(random, name => PptxPackage.IsXmlPart(name) && !ReferenceEquals(own, package.Find(name)));
        XmlModel? otherModel = other is null ? null : PptxPackage.ReadXml(other);
        if (otherModel is null)
        {
            return false;
        }

        List<XmlElementInfo> sources = Named(otherModel, [.. PptxCatalog.ShapeElements, .. PptxCatalog.StructuralElements], includeRoot: false);
        List<XmlElementInfo> all = model.Flatten();
        if (sources.Count == 0 || all.Count == 0)
        {
            return false;
        }

        XmlElementInfo source = sources[random.Next(sources.Count)];
        XmlElementInfo destination = all[random.Next(all.Count)];
        XmlElement copy = source.Element.Clone();
        if (XmlModel.ElementText(copy).Length > package.Budget(context))
        {
            return false;
        }

        // The copy carries the declarations it needs from where it came from, so that it is a well-formed fragment in its new place.
        foreach (KeyValuePair<string, string> declaration in source.Scope)
        {
            string attribute = declaration.Key.Length == 0 ? "xmlns" : "xmlns:" + declaration.Key;
            if (!(destination.Scope.TryGetValue(declaration.Key, out string? bound) && string.Equals(bound, declaration.Value, StringComparison.Ordinal))
                && !copy.Attributes.Any(candidate => candidate.Name == attribute))
            {
                copy.Attributes.Insert(0, new XmlAttribute(attribute, declaration.Value));
            }
        }

        destination.Element.SelfClosing = false;
        destination.Element.MissingEnd = false;
        destination.Element.Children.Insert(random.Next(destination.Element.Children.Count + 1), copy);
        return true;
    }

    // ---- attribute values -------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Changes the values of the attributes of a part to boundary values of their simple types, to the value of another attribute of the same name,
    /// to an identifier of a relationship, to a token of an enumeration or to a number at the edge of what a reader can hold; and now and then adds or removes an attribute.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool ChangeAttributeValues(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.PickXmlPart(random);
        XmlModel? model = entry is null ? null : PptxPackage.ReadXml(entry);
        if (entry is null || model is null)
        {
            return false;
        }

        int count = random.OneIn(3) ? 2 + random.Next(4) : 1;
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            changed |= ChangeOneAttribute(model, random);
        }

        if (changed)
        {
            PptxPackage.WriteXml(entry, model);
        }

        return changed;
    }

    private static bool ChangeOneAttribute(XmlModel model, FuzzRandom random)
    {
        List<XmlElementInfo> infos = model.Flatten();
        List<(XmlElement Element, XmlAttribute Attribute)> attributes =
        [
            .. infos.SelectMany(static info => info.Element.Attributes
                .Where(static attribute => attribute.Literal is null && !attribute.IsNamespaceDeclaration && !attribute.Name.StartsWith("xml:", StringComparison.Ordinal))
                .Select(attribute => (info.Element, attribute))),
        ];
        if (attributes.Count == 0 || random.OneIn(10))
        {
            // No attribute to change, or one more to add.
            if (infos.Count == 0)
            {
                return false;
            }

            XmlElement element = infos[random.Next(infos.Count)].Element;
            string added = PptxCatalog.AttributeNames[random.Next(PptxCatalog.AttributeNames.Count)];
            if (element.Attributes.Any(attribute => attribute.Name == added))
            {
                return false;
            }

            element.Attributes.Insert(random.Next(element.Attributes.Count + 1), new XmlAttribute(added, model.Fit(XmlModel.EscapeAttribute(ValueFor(added, [], random), '"'))));
            return true;
        }

        List<(XmlElement Element, XmlAttribute Attribute)> known = [.. attributes.Where(static pair => PptxCatalog.AttributeNames.Contains(pair.Attribute.Name))];
        (XmlElement owner, XmlAttribute attribute) = known.Count > 0 && !random.OneIn(4) ? known[random.Next(known.Count)] : attributes[random.Next(attributes.Count)];
        if (random.OneIn(12))
        {
            return owner.Attributes.Remove(attribute);
        }

        attribute.Value = model.Fit(XmlModel.EscapeAttribute(ValueFor(attribute.Name, [.. attributes.Where(pair => pair.Attribute.Name == attribute.Name && !ReferenceEquals(pair.Attribute, attribute)).Select(static pair => pair.Attribute.Value)], random), attribute.Quote));
        return true;
    }

    private static string ValueFor(string name, List<string> sameName, FuzzRandom random)
    {
        string local = name.Contains(':', StringComparison.Ordinal) ? name[(name.IndexOf(':', StringComparison.Ordinal) + 1)..] : name;
        bool reference = name.StartsWith("r:", StringComparison.Ordinal);
        return random.Next(6) switch
        {
            0 or 1 when !reference => SimpleTypeBoundaries.Pick(random, local),
            2 when !reference => PptxCatalog.EnumTokens[random.Next(PptxCatalog.EnumTokens.Count)],
            3 when sameName.Count > 0 => System.Net.WebUtility.HtmlDecode(sameName[random.Next(sameName.Count)]),
            4 => reference || local is "id" or "idx" ? s_relationshipIds[random.Next(s_relationshipIds.Length)] : s_numbers[random.Next(s_numbers.Length)],
            _ => s_numbers[random.Next(s_numbers.Length)],
        };
    }

    // ---- markup compatibility ---------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Changes the markup compatibility constructs of a part: wraps content in <c>mc:AlternateContent</c>, edits the blocks that are there, changes the
    /// list of ignorable prefixes and the other directives, inserts content of extension namespaces, and puts <c>mc:Choice</c> and <c>mc:Fallback</c> where they do not belong.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <param name="context">The context.</param>
    /// <returns><see langword="true"/> when a part changed.</returns>
    public static bool EditMarkupCompatibility(PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        ZipEntryModel? entry = package.PickXmlPart(random);
        XmlModel? model = entry is null ? null : PptxPackage.ReadXml(entry);
        XmlElement? root = model?.Root;
        if (entry is null || model is null || root is null)
        {
            return false;
        }

        bool changed = random.Next(8) switch
        {
            0 or 1 => WrapInAlternateContent(model, root, package, context),
            2 or 3 => EditAlternateContent(model, root, package, context),
            4 => EditIgnorable(model, root, context),
            5 => AddDirective(model, root, random),
            6 => InsertExtensionContent(model, root, package, context),
            _ => MisplaceChoice(model, root, package, context),
        };
        if (!changed)
        {
            changed = WrapInAlternateContent(model, root, package, context);
        }

        if (changed)
        {
            PptxPackage.WriteXml(entry, model);
        }

        return changed;
    }

    private static bool WrapInAlternateContent(XmlModel model, XmlElement root, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<XmlElementInfo> candidates = random.OneIn(3) ? [.. model.Flatten().Where(info => info.Element != root)] : Named(model, PptxCatalog.ShapeElements, includeRoot: false);
        if (candidates.Count == 0)
        {
            candidates = [.. model.Flatten().Where(info => info.Element != root)];
        }

        if (candidates.Count == 0 || XmlModel.ElementText(candidates[0].Element).Length > package.Budget(context) + 4096)
        {
            return false;
        }

        XmlElementInfo info = candidates[random.Next(candidates.Count)];
        string prefix = random.OneIn(8) ? "m" : "mc";
        string requires = PptxCatalog.PrefixLists[random.Next(PptxCatalog.PrefixLists.Count)];
        EnsureNamespace(root, prefix, PptxCatalog.Mce);
        DeclareRequired(root, requires);
        var alternate = new XmlElement(prefix + ":AlternateContent");
        var choice = new XmlElement(prefix + ":Choice");
        choice.Attributes.Add(new XmlAttribute("Requires", model.Fit(XmlModel.EscapeAttribute(requires, '"'))));
        int index = info.Siblings.IndexOf(info.Element);
        info.Siblings[index] = alternate;
        choice.Children.Add(info.Element);
        alternate.Children.Add(choice);
        if (random.OneIn(4))
        {
            var second = new XmlElement(prefix + ":Choice") { SelfClosing = true };
            second.Attributes.Add(new XmlAttribute("Requires", PptxCatalog.PrefixLists[random.Next(PptxCatalog.PrefixLists.Count)].Trim()));
            alternate.Children.Insert(random.Next(2), second);
        }

        if (!random.OneIn(5))
        {
            var fallback = new XmlElement(prefix + ":Fallback");
            if (random.OneIn(2))
            {
                fallback.Children.Add(info.Element.Clone());
            }
            else
            {
                fallback.SelfClosing = true;
            }

            alternate.Children.Add(fallback);
        }

        return true;
    }

    private static bool EditAlternateContent(XmlModel model, XmlElement root, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<XmlElementInfo> blocks = [.. model.Flatten().Where(static info => info.Element.LocalName == "AlternateContent")];
        if (blocks.Count == 0)
        {
            return false;
        }

        XmlElementInfo block = blocks[random.Next(blocks.Count)];
        List<XmlElement> choices = [.. block.Element.Children.OfType<XmlElement>().Where(static child => child.LocalName == "Choice")];
        List<XmlElement> fallbacks = [.. block.Element.Children.OfType<XmlElement>().Where(static child => child.LocalName == "Fallback")];
        string prefix = block.Element.Prefix;
        switch (random.Next(8))
        {
            case 0:
                // Fallback before the choices, or the order of all children reversed.
                block.Element.Children.Reverse();
                return block.Element.Children.Count > 1;
            case 1:
                return fallbacks.Count > 0 && block.Element.Children.RemoveAll(child => fallbacks.Contains(child)) > 0;
            case 2:
                return choices.Count > 0 && block.Element.Children.RemoveAll(child => choices.Contains(child)) > 0;
            case 3 when choices.Count > 0:
                XmlElement chosen = choices[random.Next(choices.Count)];
                if (XmlModel.ElementText(chosen).Length > package.Budget(context))
                {
                    return false;
                }

                block.Element.Children.Insert(block.Element.Children.IndexOf(chosen) + 1, chosen.Clone());
                return true;
            case 4:
                XmlElement target = choices.Count > 0 && !random.OneIn(5) ? choices[random.Next(choices.Count)] : block.Element;
                string requires = PptxCatalog.PrefixLists[random.Next(PptxCatalog.PrefixLists.Count)];
                DeclareRequired(root, requires);
                if (random.OneIn(5))
                {
                    return target.Attributes.RemoveAll(static attribute => attribute.Name == "Requires") > 0;
                }

                PptxOpcOperations.SetAttribute(model, target, "Requires", requires);
                return true;
            case 5:
                // The block inside one of its own choices (and again, as far as the budget goes).
                int levels = Math.Min(1 + random.Next(6), package.Budget(context) / Math.Max(1, XmlModel.ElementText(block.Element).Length + 1));
                if (levels < 1)
                {
                    return false;
                }

                XmlElement host = choices.Count > 0 ? choices[0] : (fallbacks.Count > 0 ? fallbacks[0] : block.Element);
                for (int i = 0; i < levels; i++)
                {
                    host.SelfClosing = false;
                    host.Children.Add(block.Element.Clone());
                }

                return true;
            case 6:
                return MoveOutOfPlace(model, block, random);
            default:
                string directive = prefix.Length == 0 ? "Ignorable" : prefix + ":" + s_directives[random.Next(s_directives.Length)][3..];
                EnsureNamespace(root, prefix.Length == 0 ? "mc" : prefix, PptxCatalog.Mce);
                DeclareRequired(root, "p14 a14 fz");
                XmlElement owner = block.Element.Children.OfType<XmlElement>().FirstOrDefault() ?? block.Element;
                PptxOpcOperations.SetAttribute(model, owner, directive, s_directiveValues[random.Next(s_directiveValues.Length)]);
                return true;
        }
    }

    private static bool MoveOutOfPlace(XmlModel model, XmlElementInfo block, FuzzRandom random)
    {
        var inside = new HashSet<XmlElement>(ReferenceComparer.Instance);
        var pending = new Stack<XmlElement>();
        pending.Push(block.Element);
        while (pending.Count > 0)
        {
            XmlElement element = pending.Pop();
            _ = inside.Add(element);
            foreach (XmlElement child in element.Children.OfType<XmlElement>())
            {
                pending.Push(child);
            }
        }

        List<XmlElementInfo> destinations = [.. model.Flatten().Where(info => !inside.Contains(info.Element) && info.Element.LocalName != "AlternateContent")];
        if (destinations.Count == 0)
        {
            return false;
        }

        XmlElement destination = destinations[random.Next(destinations.Count)].Element;
        _ = block.Siblings.Remove(block.Element);
        destination.SelfClosing = false;
        destination.MissingEnd = false;
        destination.Children.Insert(random.Next(destination.Children.Count + 1), block.Element);
        return true;
    }

    private static bool EditIgnorable(XmlModel model, XmlElement root, MutationContext context)
    {
        FuzzRandom random = context.Random;
        EnsureNamespace(root, "mc", PptxCatalog.Mce);
        List<string> declared = [.. root.Attributes.Where(static attribute => attribute.Name.StartsWith("xmlns:", StringComparison.Ordinal)).Select(static attribute => attribute.Name[6..])];
        string value;
        switch (random.Next(5))
        {
            case 0:
                value = string.Join(' ', declared);
                break;
            case 1:
                // Many prefixes that are not declared, as many as the budget holds.
                int count = Math.Min(1 + random.Next(120), context.MaxLength / 8);
                value = string.Join(' ', Enumerable.Range(0, count).Select(static i => "u" + i.ToString(CultureInfo.InvariantCulture)));
                break;
            case 2:
                value = string.Join(' ', PptxCatalog.ExtensionNamespaces.Select(static extension => extension.Prefix));
                foreach ((string prefix, string uri) in PptxCatalog.ExtensionNamespaces)
                {
                    EnsureNamespace(root, prefix, uri);
                }

                break;
            default:
                value = PptxCatalog.PrefixLists[random.Next(PptxCatalog.PrefixLists.Count)];
                DeclareRequired(root, value);
                break;
        }

        string name = random.OneIn(5) ? s_directives[random.Next(s_directives.Length)] : "mc:Ignorable";
        PptxOpcOperations.SetAttribute(model, root, name, value);
        return true;
    }

    private static bool AddDirective(XmlModel model, XmlElement root, FuzzRandom random)
    {
        List<XmlElementInfo> infos = model.Flatten();
        XmlElement element = infos[random.Next(infos.Count)].Element;
        EnsureNamespace(root, "mc", PptxCatalog.Mce);
        DeclareRequired(root, "p14 a14 fz");
        PptxOpcOperations.SetAttribute(model, element, s_directives[random.Next(s_directives.Length)], s_directiveValues[random.Next(s_directiveValues.Length)]);
        return true;
    }

    private static bool InsertExtensionContent(XmlModel model, XmlElement root, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (package.Budget(context) < 200)
        {
            return false;
        }

        (string prefix, string uri) = PptxCatalog.ExtensionNamespaces[random.Next(PptxCatalog.ExtensionNamespaces.Count)];
        List<XmlElementInfo> infos = model.Flatten();
        XmlElement destination = infos[random.Next(infos.Count)].Element;
        bool ignorable = random.OneIn(2);
        if (ignorable)
        {
            EnsureNamespace(root, "mc", PptxCatalog.Mce);
            EnsureNamespace(root, prefix, uri);
            XmlAttribute? existing = root.Attributes.FirstOrDefault(static attribute => attribute.Name == "mc:Ignorable");
            if (existing is null)
            {
                root.Attributes.Add(new XmlAttribute("mc:Ignorable", prefix));
            }
            else
            {
                existing.Value += " " + prefix;
            }
        }

        if (random.OneIn(3) && destination.Attributes.All(attribute => attribute.Name != prefix + ":flag"))
        {
            // An attribute of an extension namespace on an element of the schema.
            EnsureNamespace(destination, prefix, uri);
            destination.Attributes.Add(new XmlAttribute(prefix + ":flag", "1"));
            return true;
        }

        var extension = new XmlElement(prefix + ":ext");
        if (!ignorable || random.OneIn(2))
        {
            extension.Attributes.Add(new XmlAttribute("xmlns:" + prefix, uri));
        }

        extension.Attributes.Add(new XmlAttribute("id", SimpleTypeBoundaries.Pick(random, "id") is { Length: < 40 } id ? XmlModel.EscapeAttribute(id, '"') : "1"));
        var inner = new XmlElement(prefix + ":inner") { SelfClosing = true };
        extension.Children.Add(inner);
        extension.Children.Add(new XmlRawNode(XmlRawKind.Text, "text"));
        destination.SelfClosing = false;
        destination.MissingEnd = false;
        destination.Children.Insert(random.Next(destination.Children.Count + 1), extension);
        return true;
    }

    private static bool MisplaceChoice(XmlModel model, XmlElement root, PptxPackage package, MutationContext context)
    {
        FuzzRandom random = context.Random;
        if (package.Budget(context) < 300)
        {
            return false;
        }

        EnsureNamespace(root, "mc", PptxCatalog.Mce);
        DeclareRequired(root, "p14 a14");
        List<XmlElementInfo> infos = [.. model.Flatten().Where(static info => info.Element.LocalName != "AlternateContent")];
        if (infos.Count == 0)
        {
            // Earlier mutations left nothing but blocks.
            return false;
        }

        XmlElement destination = infos[random.Next(infos.Count)].Element;
        XmlElement placed;
        switch (random.Next(5))
        {
            case 0:
                placed = new XmlElement("mc:Choice") { SelfClosing = true };
                placed.Attributes.Add(new XmlAttribute("Requires", "p14"));
                break;
            case 1:
                placed = new XmlElement("mc:Fallback") { SelfClosing = true };
                break;
            case 2:
                placed = new XmlElement("mc:AlternateContent") { SelfClosing = true };
                break;
            case 3:
                placed = new XmlElement("mc:AlternateContent");
                placed.Children.Add(new XmlElement("mc:Fallback") { SelfClosing = true });
                break;
            default:
                // A block inside a block, two levels of choices and a fallback in the choice.
                placed = new XmlElement("mc:AlternateContent");
                var outer = new XmlElement("mc:Choice");
                outer.Attributes.Add(new XmlAttribute("Requires", "p14"));
                var nested = new XmlElement("mc:AlternateContent");
                var choice = new XmlElement("mc:Choice") { SelfClosing = true };
                choice.Attributes.Add(new XmlAttribute("Requires", "a14"));
                nested.Children.Add(choice);
                outer.Children.Add(nested);
                placed.Children.Add(outer);
                placed.Children.Add(new XmlElement("mc:Fallback") { SelfClosing = true });
                break;
        }

        destination.SelfClosing = false;
        destination.MissingEnd = false;
        destination.Children.Insert(random.Next(destination.Children.Count + 1), placed);
        return true;
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------------------------------

    private static List<XmlElementInfo> Named(XmlModel model, IReadOnlyList<string> localNames, bool includeRoot)
    {
        XmlElement? root = model.Root;
        return [.. model.Flatten().Where(info => (includeRoot || info.Element != root) && localNames.Contains(info.Element.LocalName))];
    }

    private static void EnsureNamespace(XmlElement element, string prefix, string uri)
    {
        string name = "xmlns:" + prefix;
        if (element.Attributes.All(attribute => attribute.Name != name))
        {
            element.Attributes.Add(new XmlAttribute(name, uri));
        }
    }

    /// <summary>Declares on the root the extension prefixes that a list of prefixes names, so that the list is about namespaces that exist.</summary>
    private static void DeclareRequired(XmlElement root, string list)
    {
        string[] tokens = list.Split([' ', '\t', '\n', ','], StringSplitOptions.RemoveEmptyEntries);
        foreach ((string prefix, string uri) in PptxCatalog.ExtensionNamespaces)
        {
            if (tokens.Contains(prefix, StringComparer.Ordinal))
            {
                EnsureNamespace(root, prefix, uri);
            }
        }
    }

    private sealed class ReferenceComparer : IEqualityComparer<XmlElement>
    {
        public static ReferenceComparer Instance { get; } = new();

        public bool Equals(XmlElement? x, XmlElement? y)
        {
            return ReferenceEquals(x, y);
        }

        public int GetHashCode(XmlElement obj)
        {
            return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }
    }
}
