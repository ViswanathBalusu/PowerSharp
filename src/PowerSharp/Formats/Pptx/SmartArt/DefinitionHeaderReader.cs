// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Formats.Pptx.SmartArt;

/// <summary>Reads what the three kinds of definition begin with: <c>dgm:title</c>, <c>dgm:desc</c> and <c>dgm:catLst</c> (SR-SMA-051).</summary>
/// <param name="element">The root of the definition.</param>
internal sealed class DefinitionHeaderReader(DefinitionElementReader element)
{
    private readonly List<LocalizedText> _titles = [];
    private readonly List<LocalizedText> _descriptions = [];
    private readonly List<DefinitionCategory> _categories = [];

    public IReadOnlyList<LocalizedText> Titles => _titles;

    public IReadOnlyList<LocalizedText> Descriptions => _descriptions;

    public IReadOnlyList<DefinitionCategory> Categories => _categories;

    /// <summary>Gets a value indicating whether the definition has a category list, which can be empty.</summary>
    public bool HasCategories { get; private set; }

    /// <summary>Reads the child element that the reader is on when it is one of the header.</summary>
    public bool TryRead(string name)
    {
        switch (name)
        {
            case "title":
                _titles.Add(ReadText(element));
                return true;
            case "desc":
                _descriptions.Add(ReadText(element));
                return true;
            case "catLst" when !HasCategories:
                HasCategories = true;
                element.Wrapped("catLst", child =>
                {
                    if (child != "cat")
                    {
                        return false;
                    }

                    _categories.Add(ReadCategory(element));
                    return true;
                });
                return true;
            default:
                return false;
        }
    }

    private static LocalizedText ReadText(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("lang", "val");
        string language = element.Optional("lang") ?? string.Empty;
        string value = element.Text("val") ?? string.Empty;
        element.Leaf();
        return new LocalizedText(language, value) { Preservation = element.Close() };
    }

    private static DefinitionCategory ReadCategory(DefinitionElementReader parent)
    {
        DefinitionElementReader element = parent.Child("type", "pri");
        string type = element.Text("type") ?? string.Empty;
        uint priority = element.Unsigned("pri", 0);
        element.Leaf();
        return new DefinitionCategory(type, priority) { Preservation = element.Close() };
    }
}
