// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.TableStyleCapture;

/// <summary>Turns the <c>a:tblStyle</c> elements that PowerPoint wrote into the C# code of the catalog of built-in table styles.</summary>
internal static class TableStyleCatalogGenerator
{
    internal const string OutputPath = "src/PowerSharp/Tables/Generated/BuiltInTableStyles.g.cs";

    private const long MaxPartSize = 16 * 1024 * 1024;
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly Dictionary<string, string> s_regions = new(StringComparer.Ordinal)
    {
        ["wholeTbl"] = "WholeTable",
        ["band1H"] = "Band1Horizontal",
        ["band2H"] = "Band2Horizontal",
        ["band1V"] = "Band1Vertical",
        ["band2V"] = "Band2Vertical",
        ["lastCol"] = "LastColumn",
        ["firstCol"] = "FirstColumn",
        ["lastRow"] = "LastRow",
        ["seCell"] = "SouthEastCell",
        ["swCell"] = "SouthWestCell",
        ["firstRow"] = "FirstRow",
        ["neCell"] = "NorthEastCell",
        ["nwCell"] = "NorthWestCell",
    };

    private static readonly Dictionary<string, string> s_borders = new(StringComparer.Ordinal)
    {
        ["left"] = "Left",
        ["right"] = "Right",
        ["top"] = "Top",
        ["bottom"] = "Bottom",
        ["insideH"] = "InsideHorizontal",
        ["insideV"] = "InsideVertical",
        ["tl2br"] = "DiagonalDown",
        ["tr2bl"] = "DiagonalUp",
    };

    private static readonly Dictionary<string, string> s_colors = new(StringComparer.Ordinal)
    {
        ["dk1"] = "Dark1",
        ["lt1"] = "Light1",
        ["dk2"] = "Dark2",
        ["lt2"] = "Light2",
        ["tx1"] = "Text1",
        ["bg1"] = "Background1",
        ["tx2"] = "Text2",
        ["bg2"] = "Background2",
    };

    private static readonly Dictionary<string, string> s_compounds = new(StringComparer.Ordinal)
    {
        ["sng"] = "Single",
        ["dbl"] = "Double",
        ["thickThin"] = "ThickThin",
        ["thinThick"] = "ThinThick",
        ["tri"] = "Triple",
    };

    /// <summary>Runs the command line.</summary>
    /// <returns>The exit code.</returns>
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? deck = null;
        string? root = null;
        bool check = false;
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--check")
            {
                check = true;
            }
            else if (args[i] == "--root" && i + 1 < args.Length)
            {
                root = args[++i];
            }
            else if (deck is null && !args[i].StartsWith('-'))
            {
                deck = args[i];
            }
            else
            {
                error.WriteLine("Unknown argument " + args[i] + ".");
                return 2;
            }
        }

        root ??= FindRoot();
        if (deck is null || root is null)
        {
            error.WriteLine("Usage: TableStyleCapture <deck.pptx> [--check] [--root <dir>]");
            return 2;
        }

        string code;
        try
        {
            code = Generate(ReadPart(deck));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or XmlException or UnauthorizedAccessException)
        {
            error.WriteLine(deck + ": " + exception.Message);
            return 2;
        }

        string path = Path.Combine(root, OutputPath);
        if (check)
        {
            bool same = File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n") == code;
            output.WriteLine(same ? OutputPath + " is current." : OutputPath + " differs from the definitions of the deck.");
            return same ? 0 : 1;
        }

        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, code, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        output.WriteLine("Wrote " + OutputPath + ".");
        return 0;
    }

    /// <summary>Makes the code of the catalog.</summary>
    /// <param name="tableStyles">The XML of a table styles part.</param>
    /// <returns>The code, with LF line ends.</returns>
    /// <exception cref="InvalidDataException">The part holds something that the generator does not know, or no style.</exception>
    internal static string Generate(string tableStyles)
    {
        using var reader = XmlReader.Create(new StringReader(tableStyles), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var root = XElement.Load(reader);
        var templates = new Dictionary<string, List<(string Member, List<string> Accents)>>(StringComparer.Ordinal);
        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string member, XElement style) in root.Elements(s_a + "tblStyle")
            .Select(static element => (MemberOf(Required(element, "styleName")), element))
            .OrderBy(static item => item.Item1, StringComparer.Ordinal))
        {
            if (!members.Add(member))
            {
                throw new InvalidDataException("Two styles have the name of " + member + ".");
            }

            var accents = new List<string>();
            string body = WriteStyle(style, accents);
            if (!templates.TryGetValue(body, out List<(string, List<string>)>? users))
            {
                templates.Add(body, users = []);
            }

            users.Add((member, accents));
        }

        if (members.Count == 0)
        {
            throw new InvalidDataException("The deck defines no table style.");
        }

        var named = templates.Select(static pair => (Name: MethodOf(pair.Value), Body: pair.Key, Users: pair.Value)).OrderBy(static item => item.Name, StringComparer.Ordinal).ToList();
        var code = new StringBuilder();
        _ = code.Append("""
            // <auto-generated>
            // Made by tools/TableStyleCapture from the definitions that PowerPoint wrote (corpus/tables/builtin-styles). Do not edit.
            // </auto-generated>
            #nullable enable

            using PowerSharp.Formatting;
            using PowerSharp.Primitives.Colors;

            namespace PowerSharp.Tables;

            internal static partial class BuiltInTableStyleCatalog
            {
                private static void Fill(BuiltInTableStyle style, TableStyle target)
                {
                    switch (style)
                    {

            """.ReplaceLineEndings("\n"));
        foreach ((string member, string method, List<string> accents) in named
            .SelectMany(static item => item.Users.Select(user => (user.Member, item.Name, user.Accents)))
            .OrderBy(static item => item.Member, StringComparer.Ordinal))
        {
            _ = code.Append("            case BuiltInTableStyle.").Append(member).Append(":\n                ").Append(method).Append("(target");
            foreach (string accent in accents)
            {
                _ = code.Append(", SchemeColor.Accent").Append(accent);
            }

            _ = code.Append(");\n                break;\n");
        }

        _ = code.Append("            default:\n                break;\n        }\n    }\n");
        foreach ((string name, string body, List<(string Member, List<string> Accents)> users) in named)
        {
            _ = code.Append("\n    private static void ").Append(name).Append("(TableStyle style");
            for (int i = 0; i < users[0].Accents.Count; i++)
            {
                _ = code.Append(CultureInfo.InvariantCulture, $", SchemeColor accent{i}");
            }

            _ = code.Append(")\n    {\n").Append(body).Append("    }\n");
        }

        return code.Append("}\n").ToString();
    }

    // "Medium Style 2 - Accent 1" is MediumStyle2Accent1.
    private static string MemberOf(string name)
    {
        return string.Concat(name.Where(char.IsAsciiLetterOrDigit));
    }

    private static string MethodOf(List<(string Member, List<string> Accents)> users)
    {
        if (users.Count == 1)
        {
            return "Fill" + users[0].Member;
        }

        string prefix = users[0].Member;
        foreach ((string member, _) in users)
        {
            int length = 0;
            while (length < prefix.Length && length < member.Length && prefix[length] == member[length])
            {
                length++;
            }

            prefix = prefix[..length];
        }

        return "Fill" + prefix;
    }

    private static string ReadPart(string deck)
    {
        using ZipArchive archive = ZipFile.OpenRead(deck);
        ZipArchiveEntry entry = archive.GetEntry("ppt/tableStyles.xml") ?? throw new InvalidDataException("The deck has no table styles part.");
        if (entry.Length > MaxPartSize)
        {
            throw new InvalidDataException("The table styles part is too large.");
        }

        using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? folder = new(Directory.GetCurrentDirectory()); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
            {
                return folder.FullName;
            }
        }

        return null;
    }

    private static string WriteStyle(XElement style, List<string> accents)
    {
        Allow(style, "styleId", "styleName");
        var body = new StringBuilder();
        foreach (XElement child in style.Elements())
        {
            if (child.Name == s_a + "tblBg")
            {
                _ = body.Append("        style.Background = ").Append(WriteBackground(child, accents)).Append(";\n");
            }
            else if (child.Name.Namespace == s_a && s_regions.TryGetValue(child.Name.LocalName, out string? region))
            {
                Allow(child);
                string text = "null";
                string cell = "null";
                foreach (XElement part in child.Elements())
                {
                    switch (LocalName(part))
                    {
                        case "tcTxStyle":
                            text = WriteText(part, accents);
                            break;
                        case "tcStyle":
                            cell = WriteCell(part, accents);
                            break;
                        default:
                            throw Unknown(part);
                    }
                }

                _ = body.Append("        style[TableRegion.").Append(region).Append("] = new(").Append(text).Append(", ").Append(cell).Append(");\n");
            }
            else
            {
                throw Unknown(child);
            }
        }

        return body.ToString();
    }

    private static string WriteBackground(XElement element, List<string> accents)
    {
        Allow(element);
        string fill = "null";
        string effect = "null";
        foreach (XElement child in element.Elements())
        {
            switch (LocalName(child))
            {
                case "fill" or "fillRef":
                    fill = WriteFill(child, accents);
                    break;
                case "effectRef":
                    effect = WriteReference("ReferencedStyledEffect", child, accents);
                    break;
                default:
                    throw Unknown(child);
            }
        }

        return "new(" + fill + ", " + effect + ")";
    }

    private static string WriteText(XElement element, List<string> accents)
    {
        Allow(element, "b", "i");
        string font = "null";
        string color = "null";
        foreach (XElement child in element.Elements())
        {
            if (LocalName(child) == "fontRef")
            {
                Allow(child, "idx");
                string index = Required(child, "idx") switch
                {
                    "major" => "Major",
                    "minor" => "Minor",
                    "none" => "None",
                    _ => throw Unknown(child),
                };
                font = "new ReferencedTableFontStyle(TableFontIndex." + index + ", " + (child.Elements().SingleOrDefault() is { } inner ? WriteColor(inner, accents) : "null") + ")";
            }
            else
            {
                color = WriteColor(child, accents);
            }
        }

        return "new(" + OnOff(element, "b") + ", " + OnOff(element, "i") + ", " + font + ", " + color + ")";
    }

    private static string OnOff(XElement element, string name)
    {
        return element.Attribute(name)?.Value switch
        {
            null => "null",
            "on" => "OnOffStyle.On",
            "off" => "OnOffStyle.Off",
            "def" => "OnOffStyle.Default",
            _ => throw Unknown(element),
        };
    }

    private static string WriteCell(XElement element, List<string> accents)
    {
        Allow(element);
        string borders = "null";
        string fill = "null";
        foreach (XElement child in element.Elements())
        {
            switch (LocalName(child))
            {
                case "tcBdr":
                    borders = WriteBorders(child, accents);
                    break;
                case "fill" or "fillRef":
                    fill = WriteFill(child, accents);
                    break;
                default:
                    throw Unknown(child);
            }
        }

        return "new(" + borders + ", " + fill + ", null)";
    }

    private static string WriteBorders(XElement element, List<string> accents)
    {
        Allow(element);
        var lines = new List<string>();
        foreach (XElement child in element.Elements())
        {
            Allow(child);
            if (!s_borders.TryGetValue(LocalName(child), out string? side))
            {
                throw Unknown(child);
            }

            XElement line = child.Elements().Single();
            lines.Add(side + " = " + (LocalName(line) switch
            {
                "lnRef" => WriteReference("ReferencedStyledLine", line, accents),
                "ln" => WriteLine(line, accents),
                _ => throw Unknown(line),
            }));
        }

        return lines.Count == 0 ? "s_noBorders" : "s_noBorders with { " + string.Join(", ", lines) + " }";
    }

    private static string WriteLine(XElement element, List<string> accents)
    {
        Allow(element, "w", "cmpd");
        var members = new List<string>();
        if (element.Attribute("w") is { } width)
        {
            members.Add("width: new(" + Number(width) + ")");
        }

        if (element.Attribute("cmpd") is { } compound)
        {
            members.Add("compound: CompoundLine." + (s_compounds.TryGetValue(compound.Value, out string? kind) ? kind : throw Unknown(element)));
        }

        if (element.Elements().SingleOrDefault() is { } fill)
        {
            members.Add("fill: " + WriteFillChoice(fill, accents));
        }

        return "new DirectStyledLine(new(" + string.Join(", ", members) + "))";
    }

    private static string WriteFill(XElement element, List<string> accents)
    {
        if (LocalName(element) == "fillRef")
        {
            return WriteReference("ReferencedStyledFill", element, accents);
        }

        Allow(element);
        return "new DirectStyledFill(" + WriteFillChoice(element.Elements().Single(), accents) + ")";
    }

    private static string WriteFillChoice(XElement element, List<string> accents)
    {
        Allow(element);
        return LocalName(element) switch
        {
            "noFill" => "Formatting.Fill.None",
            "solidFill" => "new SolidFill(" + WriteColor(element.Elements().Single(), accents) + ")",
            _ => throw Unknown(element),
        };
    }

    private static string WriteReference(string type, XElement element, List<string> accents)
    {
        Allow(element, "idx");
        string color = element.Elements().SingleOrDefault() is { } child ? WriteColor(child, accents) : "null";
        return "new " + type + "(" + Number(element.Attribute("idx") ?? throw Unknown(element)) + ", " + color + ")";
    }

    private static string WriteColor(XElement element, List<string> accents)
    {
        string color;
        switch (LocalName(element))
        {
            case "schemeClr":
                Allow(element, "val");
                string value = Required(element, "val");
                if (value.Length == 7 && value.StartsWith("accent", StringComparison.Ordinal) && value[6] is >= '1' and <= '6')
                {
                    string number = value[6..];
                    if (!accents.Contains(number))
                    {
                        accents.Add(number);
                    }

                    color = "ColorSpec.FromScheme(accent" + accents.IndexOf(number).ToString(CultureInfo.InvariantCulture) + ")";
                }
                else
                {
                    color = "ColorSpec.FromScheme(SchemeColor." + (s_colors.TryGetValue(value, out string? slot) ? slot : throw Unknown(element)) + ")";
                }

                break;
            case "prstClr" when Required(element, "val") == "black":
                Allow(element, "val");
                color = "ColorSpec.FromPreset(PresetColor.Black)";
                break;
            case "scrgbClr" when Required(element, "r") == "0" && Required(element, "g") == "0" && Required(element, "b") == "0":
                Allow(element, "r", "g", "b");
                color = "ColorSpec.FromScRgb(default, default, default)";
                break;
            default:
                throw Unknown(element);
        }

        foreach (XElement transform in element.Elements())
        {
            Allow(transform, "val");
            string kind = LocalName(transform) switch
            {
                "tint" => "Tint",
                "shade" => "Shade",
                "alpha" => "Alpha",
                _ => throw Unknown(transform),
            };
            color += ".AddTransform(new(ColorTransformKind." + kind + ", " + Number(transform.Attribute("val") ?? throw Unknown(transform)) + "))";
        }

        return color;
    }

    private static string LocalName(XElement element)
    {
        return element.Name.Namespace == s_a ? element.Name.LocalName : throw Unknown(element);
    }

    private static string Number(XAttribute attribute)
    {
        return int.TryParse(attribute.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            ? value.ToString(CultureInfo.InvariantCulture)
            : throw Unknown(attribute.Parent!);
    }

    private static string Required(XElement element, string name)
    {
        return element.Attribute(name)?.Value ?? throw Unknown(element);
    }

    private static void Allow(XElement element, params ReadOnlySpan<string> names)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (!attribute.IsNamespaceDeclaration && !(attribute.Name.Namespace == XNamespace.None && names.Contains(attribute.Name.LocalName)))
            {
                throw Unknown(element);
            }
        }
    }

    private static InvalidDataException Unknown(XElement element)
    {
        string text = element.ToString(SaveOptions.DisableFormatting);
        return new InvalidDataException("The generator does not know this content: " + text[..Math.Min(text.Length, 200)]);
    }
}
