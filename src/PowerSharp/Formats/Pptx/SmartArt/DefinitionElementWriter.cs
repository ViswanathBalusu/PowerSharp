// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>
/// Writes the elements of a definition part: attributes at their default only when the file declared them, and what <see cref="DefinitionElementReader"/> kept where it was read
/// (FR-SMA-075, SR-SMA-063).
/// </summary>
internal sealed class DefinitionElementWriter
{
    public const string Prefix = "dgm";

    private readonly PreservedXmlEmitter _emitter;

    public DefinitionElementWriter(PptxXmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Writer = writer;
        _emitter = new PreservedXmlEmitter(writer.Scope, readContext: null, writer.PartName);
        Services = DiagramWriteServices.Create(writer, _emitter);
    }

    /// <summary>Writes the children of an element; each goes through <paramref name="child"/>, which puts the kept content in front of it.</summary>
    /// <param name="child">Writes one child.</param>
    public delegate void ChildrenWriter(Action<Action> child);

    public PptxXmlWriter Writer { get; }

    public ShapeWriteServices Services { get; }

    /// <summary>Announces kept content. The root declares the namespaces that it needs, so everything is announced before the root is written.</summary>
    public void Plan(DefinitionPreservation kept)
    {
        foreach (PreservedPayload payload in kept.Payloads)
        {
            _ = _emitter.Plan(payload);
        }
    }

    /// <summary>Announces the kept content of a node.</summary>
    public void Plan(ModelNode? node)
    {
        if (node is { HasPreserved: true })
        {
            _ = _emitter.Plan(node);
        }
    }

    /// <summary>Announces the kept content of the titles, descriptions and categories.</summary>
    public void PlanHeader(IReadOnlyList<LocalizedText> titles, IReadOnlyList<LocalizedText> descriptions, IReadOnlyList<DefinitionCategory> categories)
    {
        foreach (LocalizedText title in titles)
        {
            Plan(title.Preservation);
        }

        foreach (LocalizedText description in descriptions)
        {
            Plan(description.Preservation);
        }

        foreach (DefinitionCategory category in categories)
        {
            Plan(category.Preservation);
        }
    }

    /// <summary>Writes the root element and completes the part.</summary>
    public void Root(string localName, bool usesRelationships, DefinitionPreservation kept, Action attributes, ChildrenWriter children)
    {
        var namespaces = new NamespaceOrder(Prefix, DefinitionElementReader.DiagramNamespace);
        _ = namespaces.UseKnown("a");
        if (usesRelationships)
        {
            _ = namespaces.UseKnown("r");
        }

        _emitter.StartRoot(Writer, localName, namespaces);
        Content(kept, attributes, children);
    }

    /// <summary>Writes an element that has an object of its own.</summary>
    public void Element(string localName, DefinitionPreservation kept, Action? attributes = null, ChildrenWriter? children = null)
    {
        Writer.StartElement(Prefix, localName);
        Content(kept, attributes, children);
    }

    /// <summary>Writes a child element without an object of its own, whose unknown content is kept with its owner (<see cref="DefinitionElementReader.Wrapped"/>).</summary>
    public void Wrapped(string prefix, string localName, string path, DefinitionPreservation kept, Action? attributes = null, params IReadOnlyList<Action> children)
    {
        Writer.StartElement(prefix, localName);
        attributes?.Invoke();
        WrappedAttributes(path, kept);
        for (int i = 0; i < children.Count; i++)
        {
            WriteAt(i, isLast: false);
            children[i]();
        }

        WriteAt(children.Count, isLast: true);
        Writer.EndElement();

        void WriteAt(int position, bool isLast)
        {
            foreach (PreservedPayload payload in kept.Payloads)
            {
                if (payload.Kind != PreservedKind.Attribute && payload.Element is { } element && element.Path == path
                    && (element.Position == position || (isLast && element.Position > position)))
                {
                    Services.WritePayload(payload);
                }
            }
        }
    }

    /// <summary>Writes the unknown attributes of a child element without an object of its own.</summary>
    public void WrappedAttributes(string path, DefinitionPreservation kept)
    {
        Services.WriteAttributes(Select(kept, payload => payload.Element is { } element && element.Path == path));
    }

    /// <summary>Writes the titles, the descriptions and the category list (SR-SMA-051).</summary>
    public void Header(
        Action<Action> child,
        IReadOnlyList<LocalizedText> titles,
        IReadOnlyList<LocalizedText> descriptions,
        IReadOnlyList<DefinitionCategory> categories,
        DefinitionPreservation kept)
    {
        foreach (LocalizedText title in titles)
        {
            child(() => WriteText("title", title));
        }

        foreach (LocalizedText description in descriptions)
        {
            child(() => WriteText("desc", description));
        }

        if (categories.Count == 0 && !Has(kept, "catLst"))
        {
            return;
        }

        var items = new Action[categories.Count];
        for (int i = 0; i < items.Length; i++)
        {
            DefinitionCategory category = categories[i];
            items[i] = () => Element("cat", category.Preservation, () =>
            {
                Writer.WriteAttribute("type", category.Type);
                Required("pri", category.Priority.ToString(CultureInfo.InvariantCulture), category.Preservation);
            });
        }

        child(() => Wrapped(Prefix, "catLst", "catLst", kept, null, items));
    }

    /// <summary>Returns whether the file has a child element without an object of its own.</summary>
    public static bool Has(DefinitionPreservation kept, string path)
    {
        foreach (string wrapper in kept.Wrappers)
        {
            if (wrapper == path)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes an attribute that is always there.</summary>
    public void Required(string name, string value, DefinitionPreservation kept, string? key = null)
    {
        Writer.WriteAttribute(name, kept.RawValues.GetValueOrDefault(key ?? name, value));
    }

    /// <summary>Writes a string attribute whose default is the empty string.</summary>
    public void String(string name, string? value, DefinitionPreservation kept)
    {
        if (kept.RawValues.TryGetValue(name, out string? raw))
        {
            Writer.WriteAttribute(name, raw);
        }
        else if (!string.IsNullOrEmpty(value))
        {
            Writer.WriteAttribute(name, value);
        }
    }

    /// <summary>Writes a token when it is not the default or the file declared it.</summary>
    public void Token<TEnum>(string name, TEnum value, TEnum absent, DefinitionPreservation kept, string? key = null)
        where TEnum : unmanaged, Enum
    {
        // Unknown, the member after the last token, has none: its text is one of the raw values, or the file lacked the attribute.
        bool isKnown = Unsafe.As<TEnum, int>(ref value) < DiagramTokens.Tokens<TEnum>().Count;
        String(key, name, isKnown && !EqualityComparer<TEnum>.Default.Equals(value, absent) ? DiagramTokens.ToToken(value) : null, kept);
    }

    public void Boolean(string name, bool value, bool absent, DefinitionPreservation kept, string? key = null)
    {
        String(key, name, value == absent ? null : value ? "1" : "0", kept);
    }

    public void Integer(string name, long value, long absent, DefinitionPreservation kept, string? key = null)
    {
        String(key, name, value == absent ? null : value.ToString(CultureInfo.InvariantCulture), kept);
    }

    public void Number(string name, double value, double absent, DefinitionPreservation kept)
    {
        String(null, name, value.Equals(absent) ? null : ToText(value), kept);
    }

    /// <summary>Gets an <c>xsd:double</c>.</summary>
    public static string ToText(double value)
    {
        return double.IsNaN(value) ? "NaN"
            : double.IsPositiveInfinity(value) ? "INF"
            : double.IsNegativeInfinity(value) ? "-INF"
            : value.ToString("R", CultureInfo.InvariantCulture);
    }

    private void String(string? key, string name, string? value, DefinitionPreservation kept)
    {
        string? written = kept.RawValues.GetValueOrDefault(key ?? name) ?? value;
        if (written is not null)
        {
            Writer.WriteAttribute(name, written);
        }
    }

    private void WriteText(string localName, LocalizedText text)
    {
        Element(localName, text.Preservation, () =>
        {
            String("lang", text.Language, text.Preservation);
            Writer.WriteAttribute("val", text.Value);
        });
    }

    private void Content(DefinitionPreservation kept, Action? attributes, ChildrenWriter? children)
    {
        attributes?.Invoke();
        List<PreservedPayload> own = Select(kept, static payload => payload.Element is null);
        Services.WriteAttributes(own);
        var gaps = new PreservedChildWriter(Services, own);
        children?.Invoke(write =>
        {
            gaps.Before(0, counting: true);
            write();
            gaps.After(counting: true);
        });
        gaps.Finish();
        Writer.EndElement();
    }

    private static List<PreservedPayload> Select(DefinitionPreservation kept, Func<PreservedPayload, bool> include)
    {
        var selected = new List<PreservedPayload>();
        foreach (PreservedPayload payload in kept.Payloads)
        {
            if (include(payload))
            {
                selected.Add(payload);
            }
        }

        return selected;
    }
}
