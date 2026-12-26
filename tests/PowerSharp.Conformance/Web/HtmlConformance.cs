// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Conformance.Web;

/// <summary>
/// The rules of the HTML standard and of ARIA in HTML that a page of the export can break: elements and attributes that exist, what may stand in what, IDs and the references to them, roles, and
/// what an element must have. It is stricter than a browser and smaller than the Nu Html Checker, which <see cref="NuHtmlChecker"/> runs where it is installed.
/// </summary>
internal static class HtmlConformance
{
    private static readonly HashSet<string> s_metadata = ["base", "link", "meta", "noscript", "script", "style", "template", "title"];

    private static readonly HashSet<string> s_phrasing =
    [
        "a", "abbr", "audio", "b", "bdi", "bdo", "br", "button", "canvas", "cite", "code", "data", "datalist", "del", "dfn", "em", "embed", "i", "iframe", "img", "input", "ins", "kbd", "label", "map", "mark", "math",
        "meter", "noscript", "object", "output", "picture", "progress", "q", "ruby", "s", "samp", "script", "select", "slot", "small", "span", "strong", "sub", "sup", "svg", "template", "textarea", "time", "u", "var", "video", "wbr",
    ];

    private static readonly HashSet<string> s_flow =
    [
        .. s_phrasing, "address", "article", "aside", "blockquote", "details", "dialog", "div", "dl", "fieldset", "figure", "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hgroup", "hr", "main", "menu", "nav",
        "ol", "p", "pre", "search", "section", "table", "ul",
    ];

    // The elements that hold only words and what stands between words.
    private static readonly HashSet<string> s_holdsPhrasing =
    [
        "abbr", "b", "bdi", "bdo", "button", "cite", "code", "data", "dfn", "em", "h1", "h2", "h3", "h4", "h5", "h6", "i", "kbd", "label", "mark", "meter", "output", "p", "pre", "progress", "q", "s", "samp", "small", "span", "strong", "sub",
        "summary", "sup", "time", "u", "var",
    ];

    private static readonly Dictionary<string, HashSet<string>> s_children = new(StringComparer.Ordinal)
    {
        ["html"] = ["head", "body"],
        ["head"] = s_metadata,
        ["ul"] = ["li", "script", "template"],
        ["ol"] = ["li", "script", "template"],
        ["menu"] = ["li", "script", "template"],
        ["dl"] = ["dt", "dd", "div", "script", "template"],
        ["table"] = ["caption", "colgroup", "thead", "tbody", "tfoot", "tr", "script", "template"],
        ["thead"] = ["tr", "script", "template"],
        ["tbody"] = ["tr", "script", "template"],
        ["tfoot"] = ["tr", "script", "template"],
        ["tr"] = ["td", "th", "script", "template"],
        ["colgroup"] = ["col", "template"],
        ["picture"] = ["source", "img", "script", "template"],
        ["select"] = ["option", "optgroup", "hr", "script", "template"],
    };

    // Elements that stand only in the ones named.
    private static readonly Dictionary<string, HashSet<string>> s_parents = new(StringComparer.Ordinal)
    {
        ["head"] = ["html"],
        ["body"] = ["html"],
        ["li"] = ["ul", "ol", "menu"],
        ["dt"] = ["dl", "div"],
        ["dd"] = ["dl", "div"],
        ["caption"] = ["table"],
        ["colgroup"] = ["table"],
        ["col"] = ["colgroup"],
        ["thead"] = ["table"],
        ["tbody"] = ["table"],
        ["tfoot"] = ["table"],
        ["tr"] = ["table", "thead", "tbody", "tfoot"],
        ["td"] = ["tr"],
        ["th"] = ["tr"],
        ["figcaption"] = ["figure"],
        ["summary"] = ["details"],
        ["legend"] = ["fieldset"],
        ["source"] = ["audio", "video", "picture"],
        ["track"] = ["audio", "video"],
        ["option"] = ["select", "optgroup", "datalist"],
        ["style"] = ["head", "noscript"],
        ["title"] = ["head"],
    };

    private static readonly HashSet<string> s_global =
    [
        "accesskey", "autocapitalize", "autofocus", "class", "contenteditable", "dir", "draggable", "enterkeyhint", "hidden", "id", "inert", "inputmode", "is", "itemid", "itemprop", "itemref", "itemscope", "itemtype", "lang", "nonce",
        "popover", "role", "slot", "spellcheck", "style", "tabindex", "title", "translate",
    ];

    private static readonly Dictionary<string, HashSet<string>> s_attributes = new(StringComparer.Ordinal)
    {
        ["a"] = ["download", "href", "hreflang", "ping", "referrerpolicy", "rel", "target", "type"],
        ["audio"] = ["autoplay", "controls", "crossorigin", "loop", "muted", "preload", "src"],
        ["blockquote"] = ["cite"],
        ["button"] = ["disabled", "form", "formaction", "name", "popovertarget", "type", "value"],
        ["col"] = ["span"],
        ["colgroup"] = ["span"],
        ["del"] = ["cite", "datetime"],
        ["details"] = ["name", "open"],
        ["dialog"] = ["open"],
        ["html"] = [],
        ["img"] = ["alt", "crossorigin", "decoding", "fetchpriority", "height", "ismap", "loading", "referrerpolicy", "sizes", "src", "srcset", "usemap", "width"],
        ["input"] = ["checked", "disabled", "max", "min", "name", "placeholder", "readonly", "required", "step", "type", "value"],
        ["ins"] = ["cite", "datetime"],
        ["label"] = ["for"],
        ["li"] = ["value"],
        ["link"] = ["as", "crossorigin", "href", "hreflang", "integrity", "media", "referrerpolicy", "rel", "sizes", "type"],
        ["meta"] = ["charset", "content", "http-equiv", "media", "name"],
        ["ol"] = ["reversed", "start", "type"],
        ["script"] = ["async", "crossorigin", "defer", "integrity", "nomodule", "referrerpolicy", "src", "type"],
        ["source"] = ["height", "media", "sizes", "src", "srcset", "type", "width"],
        ["style"] = ["media"],
        ["td"] = ["colspan", "headers", "rowspan"],
        ["textarea"] = ["cols", "disabled", "name", "placeholder", "readonly", "rows"],
        ["th"] = ["abbr", "colspan", "headers", "rowspan", "scope"],
        ["time"] = ["datetime"],
        ["track"] = ["default", "kind", "label", "src", "srclang"],
        ["video"] = ["autoplay", "controls", "crossorigin", "height", "loop", "muted", "playsinline", "poster", "preload", "src", "width"],
    };

    private static readonly HashSet<string> s_interactive = ["a", "button", "details", "embed", "iframe", "input", "label", "select", "textarea"];

    private static readonly HashSet<string> s_roles =
    [
        "alert", "alertdialog", "application", "article", "banner", "blockquote", "button", "caption", "cell", "checkbox", "code", "columnheader", "combobox", "complementary", "contentinfo", "definition", "deletion", "dialog",
        "document", "emphasis", "feed", "figure", "form", "generic", "grid", "gridcell", "group", "heading", "img", "insertion", "link", "list", "listbox", "listitem", "log", "main", "marquee", "math", "menu", "menubar", "menuitem",
        "menuitemcheckbox", "menuitemradio", "meter", "navigation", "none", "note", "option", "paragraph", "presentation", "progressbar", "radio", "radiogroup", "region", "row", "rowgroup", "rowheader", "scrollbar", "search",
        "searchbox", "separator", "slider", "spinbutton", "status", "strong", "subscript", "superscript", "switch", "tab", "table", "tablist", "tabpanel", "term", "textbox", "time", "timer", "toolbar", "tooltip", "tree", "treegrid",
        "treeitem", "graphics-document", "graphics-object", "graphics-symbol",
    ];

    private static readonly HashSet<string> s_aria =
    [
        "activedescendant", "atomic", "autocomplete", "braillelabel", "brailleroledescription", "busy", "checked", "colcount", "colindex", "colindextext", "colspan", "controls", "current", "describedby", "description", "details",
        "disabled", "errormessage", "expanded", "flowto", "haspopup", "hidden", "invalid", "keyshortcuts", "label", "labelledby", "level", "live", "modal", "multiline", "multiselectable", "orientation", "owns", "placeholder",
        "posinset", "pressed", "readonly", "relevant", "required", "roledescription", "rowcount", "rowindex", "rowindextext", "rowspan", "selected", "setsize", "sort", "valuemax", "valuemin", "valuenow", "valuetext",
    ];

    // ARIA in HTML: these have no name of their own unless a role gives them one.
    private static readonly HashSet<string> s_nameless = ["b", "bdi", "bdo", "code", "div", "em", "i", "p", "pre", "span", "strong", "sub", "sup", "u"];

    private static readonly string[] s_references = ["aria-labelledby", "aria-describedby", "aria-controls", "aria-details", "aria-owns", "aria-flowto", "for", "headers"];

    /// <summary>Checks a page.</summary>
    /// <param name="page">The markup.</param>
    /// <returns>What is wrong with it.</returns>
    public static List<string> Check(string page)
    {
        var errors = new List<string>();
        var document = HtmlNode.Parse(page, errors);
        HtmlNode[] all = [.. document.Descendants()];
        HtmlNode? html = document.Elements.FirstOrDefault();
        if (html?.Name != "html" || document.Elements.Count() != 1 || !html.Elements.Select(static child => child.Name).SequenceEqual(["head", "body"]))
        {
            errors.Add("The page is not one html element with a head and a body.");
            return errors;
        }

        CheckHead(page, html, errors);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (HtmlNode node in all)
        {
            if (node["id"] is { } id && (id.Length == 0 || id.Any(char.IsWhiteSpace) || !ids.Add(id)))
            {
                errors.Add(node + " has an ID that is empty, has a space or is there twice.");
            }

            CheckAria(node, errors);
            if (node.IsForeign)
            {
                CheckForeign(node, errors);
            }
            else
            {
                CheckElement(node, errors);
                CheckAttributes(node, errors);
            }
        }

        foreach (HtmlNode node in all)
        {
            foreach (string attribute in s_references)
            {
                foreach (string target in node.Words(attribute).Where(target => !ids.Contains(target)))
                {
                    errors.Add(node + " refers with " + attribute + " to " + target + ", which is not there.");
                }
            }

            string? address = node["href"] ?? node["xlink:href"];
            if (address is { Length: > 1 } && address[0] == '#' && !ids.Contains(Uri.UnescapeDataString(address[1..])))
            {
                errors.Add(node + " links to " + address + ", which is not there.");
            }

            foreach (string value in node.IsForeign ? node.Attributes.Values.Where(static value => value.StartsWith("url(#", StringComparison.Ordinal)) : [])
            {
                string target = value[5..value.IndexOf(')', StringComparison.Ordinal)];
                if (!ids.Contains(target))
                {
                    errors.Add(node + " paints with " + target + ", which is not there.");
                }
            }
        }

        if (all.Count(static node => node.Name == "main" && node["hidden"] is null) > 1)
        {
            errors.Add("There is more than one main element that shows.");
        }

        return errors;
    }

    private static void CheckHead(string page, HtmlNode html, List<string> errors)
    {
        HtmlNode[] head = [.. html.Elements.First().Elements];
        if (head.Count(static node => node.Name == "title") != 1 || head.Any(static node => node.Name == "title" && string.IsNullOrWhiteSpace(node.Text())))
        {
            errors.Add("The head has not one title with a text.");
        }

        int charset = page.IndexOf("<meta charset=\"utf-8\">", StringComparison.OrdinalIgnoreCase);
        if (charset is < 0 or > 1000)
        {
            errors.Add("The character set is not in the first 1024 bytes.");
        }

        if (string.IsNullOrWhiteSpace(html["lang"]))
        {
            errors.Add("The page has no language.");
        }
    }

    private static void CheckElement(HtmlNode node, List<string> errors)
    {
        HtmlNode parent = node.Parent!;
        if (parent.Name == "#document")
        {
            return;
        }

        bool isKnown = s_flow.Contains(node.Name) || s_metadata.Contains(node.Name) || s_parents.ContainsKey(node.Name);
        if (!isKnown)
        {
            errors.Add(node + " is not an element of HTML.");
            return;
        }

        if (s_parents.TryGetValue(node.Name, out HashSet<string>? parents) && !parents.Contains(parent.Name))
        {
            errors.Add(node + " stands in " + parent + ".");
        }

        if (s_children.TryGetValue(parent.Name, out HashSet<string>? children) && !children.Contains(node.Name))
        {
            errors.Add(node + " stands in " + parent + ".");
        }

        // A link, an insertion and the like hold what the element around them does.
        HtmlNode holder = parent;
        while (holder.Name is "a" or "ins" or "del" or "map" or "noscript" or "video" or "audio" && holder.Parent is { } outer)
        {
            holder = outer;
        }

        if (s_holdsPhrasing.Contains(holder.Name) && !s_phrasing.Contains(node.Name) && !s_parents.ContainsKey(node.Name) && !(holder.Name == "summary" && node.Name is ['h', _]))
        {
            errors.Add(node + " stands in " + holder + ", which holds only phrases.");
        }

        if (node.Name is "a" or "button" or "input" or "select" or "textarea" or "iframe" or "label" || node["tabindex"] is not null)
        {
            HtmlNode? around = node.Ancestors().FirstOrDefault(static outer => outer.Name is "a" or "button" && !outer.IsForeign);
            if (around is not null)
            {
                errors.Add(node + " can be used and stands in " + around + ".");
            }
        }

        if (node.Name is "header" or "footer" && node.Ancestors().Any(static outer => outer.Name is "header" or "footer"))
        {
            errors.Add(node + " stands in a header or footer.");
        }

        if (parent.Name is "table" or "thead" or "tbody" or "tfoot" or "tr" or "ul" or "ol" or "dl" && parent.Children.Any(static child => child.IsText && !string.IsNullOrWhiteSpace(child.Value)))
        {
            errors.Add(parent + " has a text beside its elements.");
        }

        if (node.Name == "table")
        {
            CheckTable(node, errors);
        }
    }

    // Cells that overlap, and rows that end past the others.
    private static void CheckTable(HtmlNode table, List<string> errors)
    {
        foreach (IGrouping<HtmlNode?, HtmlNode> group in table.Descendants().Where(row => row.Name == "tr" && row.Ancestors().First(static outer => outer.Name == "table") == table).GroupBy(static row => row.Parent))
        {
            var taken = new HashSet<(int Row, int Column)>();
            HtmlNode[] rows = [.. group];
            for (int row = 0; row < rows.Length; row++)
            {
                int column = 0;
                foreach (HtmlNode cell in rows[row].Elements.Where(static cell => cell.Name is "td" or "th"))
                {
                    while (taken.Contains((row, column)))
                    {
                        column++;
                    }

                    int width = ReadSpan(cell, "colspan", errors);
                    int height = ReadSpan(cell, "rowspan", errors);
                    if (row + height > rows.Length)
                    {
                        errors.Add(cell + " spans more rows than there are.");
                    }

                    for (int y = row; y < row + height; y++)
                    {
                        for (int x = column; x < column + width; x++)
                        {
                            if (!taken.Add((y, x)))
                            {
                                errors.Add(cell + " overlaps another cell.");
                            }
                        }
                    }

                    column += width;
                }
            }
        }
    }

    private static int ReadSpan(HtmlNode cell, string name, List<string> errors)
    {
        if (cell[name] is not { } text)
        {
            return 1;
        }

        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value is > 0 and <= 1000)
        {
            return value;
        }

        errors.Add(cell + " has a wrong " + name + ".");
        return 1;
    }

    private static void CheckAttributes(HtmlNode node, List<string> errors)
    {
        HashSet<string>? own = s_attributes.GetValueOrDefault(node.Name);
        foreach ((string name, string value) in node.Attributes)
        {
            if (name.Any(char.IsAsciiLetterUpper))
            {
                errors.Add(node + " has the attribute " + name + " with capitals.");
            }

            if (!s_global.Contains(name) && !name.StartsWith("aria-", StringComparison.Ordinal) && !(name.StartsWith("data-", StringComparison.Ordinal) && name.Length > 5) && own?.Contains(name) != true)
            {
                errors.Add(node + " has the attribute " + name + ", which it cannot have.");
            }

            if (name is "href" or "src" or "poster" or "cite" && (value.Any(static c => char.IsWhiteSpace(c) || c is '<' or '>' or '"' or '\\' or '^' or '`' or '{' or '|' or '}') || (value.Length == 0 && name != "href")))
            {
                errors.Add(node + " has the address " + value + " in " + name + ".");
            }
        }

        if (node["tabindex"] is { } index && !int.TryParse(index, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _))
        {
            errors.Add(node + " has a wrong tabindex.");
        }

        if (node["lang"] is { } language && (language.Length == 0 || !language.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-')))
        {
            errors.Add(node + " has the language " + language + ".");
        }

        if (node["dir"] is { } direction && direction is not ("ltr" or "rtl" or "auto"))
        {
            errors.Add(node + " has the direction " + direction + ".");
        }

        string? missing = node.Name switch
        {
            "img" => node["src"] is null ? "src" : node["alt"] is null ? "alt" : null,
            "meta" => node["charset"] is null && node["content"] is null ? "content" : null,
            "link" => node["rel"] is null ? "rel" : node["href"] is null ? "href" : null,
            _ => null,
        };
        if (missing is not null)
        {
            errors.Add(node + " has no " + missing + ".");
        }

        foreach (string size in (string[])["width", "height"])
        {
            if (node[size] is { } value && !value.All(char.IsAsciiDigit))
            {
                errors.Add(node + " has the " + size + " " + value + ", which is not a number of pixels.");
            }
        }
    }

    private static void CheckAria(HtmlNode node, List<string> errors)
    {
        foreach (string role in node.Words("role").Where(static role => !s_roles.Contains(role)))
        {
            errors.Add(node + " has the role " + role + ", which there is not.");
        }

        foreach ((string name, string value) in node.Attributes.Where(static attribute => attribute.Key.StartsWith("aria-", StringComparison.Ordinal)))
        {
            if (!s_aria.Contains(name[5..]))
            {
                errors.Add(node + " has the attribute " + name + ", which there is not.");
            }

            bool isValid = name switch
            {
                "aria-hidden" or "aria-atomic" or "aria-disabled" or "aria-expanded" or "aria-modal" => value is "true" or "false",
                "aria-live" => value is "off" or "polite" or "assertive",
                "aria-current" => value is "page" or "step" or "location" or "date" or "time" or "true" or "false",
                "aria-pressed" or "aria-checked" => value is "true" or "false" or "mixed",
                "aria-level" => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int level) && level > 0,
                "aria-label" or "aria-roledescription" => !string.IsNullOrWhiteSpace(value),
                _ => true,
            };
            if (!isValid)
            {
                errors.Add(node + " has the value \"" + value + "\" in " + name + ".");
            }
        }

        if (!node.IsForeign && node["role"] is null && s_nameless.Contains(node.Name) && (node["aria-label"] is not null || node["aria-labelledby"] is not null))
        {
            errors.Add(node + " has a name and no role that can have one.");
        }

        if (node["role"] == "heading" && node["aria-level"] is null)
        {
            errors.Add(node + " is a heading without a level.");
        }

        if (node["aria-hidden"] == "true" && (IsFocusable(node) || node.Descendants().Any(IsFocusable)))
        {
            errors.Add(node + " is hidden from screen readers and can have the focus, or has something that can.");
        }
    }

    private static bool IsFocusable(HtmlNode node)
    {
        return node["tabindex"] is { } index
            ? !index.StartsWith('-')
            : (node.Name == "a" && (node["href"] ?? node["xlink:href"]) is not null) || (s_interactive.Contains(node.Name) && node.Name is not ("a" or "label") && node["disabled"] is null);
    }

    private static void CheckForeign(HtmlNode node, List<string> errors)
    {
        if (node.Name is "script" or "foreignObject" or "iframe")
        {
            errors.Add(node + " does not belong in a picture.");
        }

        if (node.Name is "path" && node["d"] is null)
        {
            errors.Add(node + " has no d.");
        }

        foreach (string name in (string[])["width", "height", "r", "rx", "ry", "stroke-width"])
        {
            if (node[name] is ['-', ..])
            {
                errors.Add(node + " has a negative " + name + ".");
            }
        }
    }
}
