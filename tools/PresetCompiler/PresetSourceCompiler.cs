// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;

namespace PowerSharp.PresetCompiler;

/// <summary>An error of a preset source, with its place.</summary>
internal sealed class PresetSourceException(string message) : Exception(message);

/// <summary>Compiles the sources of the effect presets into C# (T20.10.01).</summary>
internal static partial class PresetSourceCompiler
{
    public const string Folder = "src/PowerSharp/Animation/Presets";
    public const string OutputName = "EffectPresets.g.cs";

    /// <summary>The file with the subtypes and presets that change places when a slide is mirrored.</summary>
    public const string MirrorName = "mirror-table.xml";

    private static readonly XNamespace s_ns = "https://powersharp.dev/schemas/effect-presets";

    // In the order of the catalog, with the member of EffectClass.
    private static readonly (string Token, string Member)[] s_classes =
        [("entr", "Entrance"), ("exit", "Exit"), ("emph", "Emphasis"), ("path", "MotionPath"), ("mediacall", "MediaCall"), ("verb", "OleVerb")];

    // The colors that the sources use, with the member of SchemeColor.
    private static readonly Dictionary<string, string> s_colors = new(StringComparer.Ordinal)
    {
        ["bg1"] = "Background1",
        ["tx1"] = "Text1",
        ["bg2"] = "Background2",
        ["tx2"] = "Text2",
        ["accent1"] = "Accent1",
        ["accent2"] = "Accent2",
        ["accent3"] = "Accent3",
        ["accent4"] = "Accent4",
        ["accent5"] = "Accent5",
        ["accent6"] = "Accent6",
        ["hlink"] = "Hyperlink",
        ["folHlink"] = "FollowedHyperlink",
    };

    private static readonly string[] s_common = ["when", "dur", "delay", "fill", "accel", "decel", "autoRev", "tmFilter", "additive", "override", "rctx"];

    // The attributes that each behavior must have, and those that it may have beside the common ones.
    private static readonly Dictionary<string, (string Kind, string[] Required, string[] Optional)> s_behaviors = new(StringComparer.Ordinal)
    {
        ["set"] = ("Set", ["attr", "to"], []),
        ["anim"] = ("Animate", ["attr"], ["from", "to", "fromValue", "toValue", "byValue", "calc", "type"]),
        ["animEffect"] = ("Effect", ["filter"], ["transition", "prLst"]),
        ["animClr"] = ("Color", ["attr"], ["to", "by"]),
        ["animRot"] = ("Rotation", ["attr", "by"], []),
        ["animScale"] = ("Scale", [], ["from", "to", "by"]),
        ["animMotion"] = ("Motion", ["attr", "path"], []),
        ["cmd"] = ("Command", ["type", "cmd"], []),
    };

    // What the placeholder of a parameter needs on the preset.
    private static readonly Dictionary<string, (string Kind, string Default)> s_parameters = new(StringComparer.Ordinal)
    {
        ["color"] = ("Color", "color"),
        ["angle"] = ("Angle", "angle"),
        ["amount"] = ("Amount", "amount"),
        ["opacity"] = ("Opacity", "amount"),
        ["path"] = ("Path", "path"),
        ["font"] = ("Font", "font"),
    };

    /// <summary>Runs the command line.</summary>
    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? root = null;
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
            else
            {
                error.WriteLine("Unknown argument " + args[i] + ". Use [--check] [--root <dir>].");
                return 2;
            }
        }

        root ??= FindRoot();
        if (root is null)
        {
            error.WriteLine("No parent folder holds PowerSharp.slnx; use --root.");
            return 2;
        }

        string folder = Path.Combine(root, Folder);
        string text;
        try
        {
            string[] files = [.. Directory.GetFiles(folder, "*.xml").Where(static file => Path.GetFileName(file) != MirrorName)];
            text = Compile([.. files.Select(static file => (Path.GetFileName(file), File.ReadAllText(file)))], File.ReadAllText(Path.Combine(folder, "presets.xsd")), File.ReadAllText(Path.Combine(folder, MirrorName)));
        }
        catch (Exception exception) when (exception is PresetSourceException or IOException)
        {
            error.WriteLine(exception.Message);
            return 2;
        }

        string target = Path.Combine(folder, OutputName);
        if (check)
        {
            bool isCurrent = File.Exists(target) && File.ReadAllText(target) == text;
            (isCurrent ? output : error).WriteLine(OutputName + (isCurrent ? " is current." : " differs from its sources; run tools/PresetCompiler."));
            return isCurrent ? 0 : 1;
        }

        File.WriteAllText(target, text, new UTF8Encoding(false));
        output.WriteLine("Wrote " + OutputName + ".");
        return 0;
    }

    /// <summary>Compiles sources.</summary>
    /// <param name="sources">The name and the text of each file, in any order.</param>
    /// <param name="schema">The text of <c>presets.xsd</c>.</param>
    /// <param name="mirrors">The text of <c>mirror-table.xml</c>, or <see langword="null"/> for a catalog in which nothing changes places.</param>
    /// <returns>The C# file.</returns>
    /// <exception cref="PresetSourceException">A source is wrong.</exception>
    public static string Compile(IReadOnlyList<(string Name, string Text)> sources, string schema, string? mirrors = null)
    {
        var schemas = new XmlSchemaSet();
        using (var reader = XmlReader.Create(new StringReader(schema)))
        {
            _ = schemas.Add(null, reader);
        }

        var byClass = new Dictionary<string, (string File, XElement Root)>(StringComparer.Ordinal);
        foreach ((string name, string text) in sources.OrderBy(static source => source.Name, StringComparer.Ordinal))
        {
            XElement root = Load(name, text, schemas);
            string token = root.Attribute("class")!.Value;
            if (!byClass.TryAdd(token, (name, root)))
            {
                throw Error(name, root, "The class " + token + " has a file already: " + byClass[token].File + ".");
            }
        }

        string[] versions = [.. byClass.Values.Select(static source => source.Root.Attribute("catalogVersion")!.Value).Distinct()];
        if (versions.Length != 1)
        {
            throw new PresetSourceException("The sources need one catalogVersion, and they have " + (versions.Length == 0 ? "none" : string.Join(", ", versions)) + ".");
        }

        var output = new StringBuilder();
        _ = output.Append("// Copyright (c) PowerSharp contributors. Licensed under the MIT license.\n\n// <auto-generated>\n// Generated by tools/PresetCompiler from the XML files of this folder. Do not edit.\n// </auto-generated>\n\n#nullable enable\n\nusing PowerSharp.Primitives;\nusing PowerSharp.Primitives.Colors;\n\nnamespace PowerSharp.Animation;\n\npublic static partial class EffectPresets\n{\n");
        _ = output.Append("    private const int Version = ").Append(versions[0]).Append(";\n");
        foreach ((string token, string member) in s_classes)
        {
            _ = output.Append("\n    private static EffectPreset[] Create").Append(member).Append("()\n    {\n");
            if (byClass.TryGetValue(token, out (string File, XElement Root) source))
            {
                string application = source.Root.Attribute("application")!.Value;
                string date = source.Root.Attribute("date")!.Value.Replace("-0", "-", StringComparison.Ordinal).Replace("-", ", ", StringComparison.Ordinal);
                string author = source.Root.Attribute("author")!.Value;
                _ = output.Append("        const string Application = ").Append(Text(application)).Append(";\n        const string Author = ").Append(Text(author)).Append(";\n        var date = new System.DateOnly(").Append(date).Append(");\n        return\n        [\n");
                foreach (XElement preset in source.Root.Elements())
                {
                    WritePreset(output, source.File, member, preset);
                }

                _ = output.Append("        ];\n");
            }
            else
            {
                _ = output.Append("        return [];\n");
            }

            _ = output.Append("    }\n");
        }

        WriteMirrors(output, mirrors is null ? null : Load(MirrorName, mirrors, schemas), byClass);
        return output.Append("}\n").ToString();
    }

    private static void WriteMirrors(StringBuilder output, XElement? mirrors, Dictionary<string, (string File, XElement Root)> byClass)
    {
        foreach (string axis in new[] { "horizontal", "vertical" })
        {
            XElement? source = mirrors?.Elements().Single(element => Value(element, "name") == axis);
            var partners = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (XElement element in source?.Elements() ?? [])
            {
                if (element.Name.LocalName == "presets")
                {
                    CheckMirroredPresets(element, byClass);
                    continue;
                }

                foreach ((string name, string partner) in element.Name.LocalName == "same" ? Names(element, "names").Select(static name => (name, name)) : [(Value(element, "first")!, Value(element, "second")!), (Value(element, "second")!, Value(element, "first")!)])
                {
                    if (!partners.TryAdd(name, partner))
                    {
                        throw Error(MirrorName, element, "The axis " + axis + " has the subtype " + name + " twice.");
                    }
                }
            }

            foreach ((string file, XElement root) in byClass.Values)
            {
                foreach (XElement preset in source is null ? [] : root.Elements())
                {
                    CheckMirroredSubtypes(file, preset, axis, partners);
                }
            }

            string prefix = axis == "horizontal" ? "Horizontal" : "Vertical";
            _ = output.Append("\n    private static (EffectSubtype First, EffectSubtype Second)[] Create").Append(prefix).Append("Subtypes()\n    {\n        return ")
                .Append(List((source?.Elements(s_ns + "subtypes") ?? []).Select(static pair => "(EffectSubtype." + Value(pair, "first") + ", EffectSubtype." + Value(pair, "second") + ")"))).Append(";\n    }\n");
            _ = output.Append("\n    private static (EffectClass Class, int First, int Second)[] Create").Append(prefix).Append("Presets()\n    {\n        return ")
                .Append(List((source?.Elements(s_ns + "presets") ?? []).Select(static pair => "(EffectClass." + s_classes.Single(known => known.Token == Value(pair, "class")).Member + ", " + Value(pair, "first") + ", " + Value(pair, "second") + ")"))).Append(";\n    }\n");
        }
    }

    private static void CheckMirroredPresets(XElement pair, Dictionary<string, (string File, XElement Root)> byClass)
    {
        foreach (string id in new[] { Value(pair, "first")!, Value(pair, "second")! })
        {
            if (!byClass.TryGetValue(Value(pair, "class")!, out (string File, XElement Root) known) || !known.Root.Elements().Any(preset => Value(preset, "id") == id))
            {
                throw Error(MirrorName, pair, "The class " + Value(pair, "class") + " has no preset " + id + ".");
            }
        }
    }

    // Every subtype has a decision, and the other subtype of a pair is one that the preset has and that the same behaviors serve.
    private static void CheckMirroredSubtypes(string file, XElement preset, string axis, Dictionary<string, string> partners)
    {
        foreach (XElement subtype in preset.Elements(s_ns + "subtype"))
        {
            string name = Value(subtype, "name")!;
            if (!partners.TryGetValue(name, out string? partner))
            {
                throw Error(file, subtype, "The axis " + axis + " of " + MirrorName + " does not have the subtype " + name + ".");
            }

            XElement other = preset.Elements(s_ns + "subtype").FirstOrDefault(candidate => Value(candidate, "name") == partner)
                ?? throw Error(file, subtype, "The preset has the subtype " + name + " but not " + partner + ", which takes its place on the axis " + axis + ".");
            foreach (XElement behavior in preset.Element(s_ns + "template")?.Elements() ?? [])
            {
                string[] when = Names(behavior, "when");
                if (when.Contains(Value(subtype, "id")) != when.Contains(Value(other, "id")))
                {
                    throw Error(file, behavior, "The behavior is for only one of the subtypes " + name + " and " + partner + ", which change places on the axis " + axis + ".");
                }
            }
        }
    }

    private static XElement Load(string name, string text, XmlSchemaSet schemas)
    {
        string? problem = null;
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, ValidationType = ValidationType.Schema, Schemas = schemas };
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        settings.ValidationEventHandler += (_, e) => problem ??= name + "(" + e.Exception.LineNumber.ToString(CultureInfo.InvariantCulture) + "): " + e.Message;
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), settings);
            var root = XElement.Load(reader, LoadOptions.SetLineInfo);
            return problem is null ? root : throw new PresetSourceException(problem);
        }
        catch (XmlException exception)
        {
            throw new PresetSourceException(name + "(" + exception.LineNumber.ToString(CultureInfo.InvariantCulture) + "): " + exception.Message);
        }
    }

    private static void WritePreset(StringBuilder output, string file, string member, XElement preset)
    {
        XElement[] subtypes = [.. preset.Elements(s_ns + "subtype")];
        XElement? template = preset.Element(s_ns + "template");
        string[] ids = [.. subtypes.Select(static subtype => subtype.Attribute("id")!.Value)];
        if (ids.Distinct().Count() != ids.Length || subtypes.Select(static subtype => subtype.Attribute("name")!.Value).Distinct().Count() != ids.Length)
        {
            throw Error(file, preset, "Two subtypes have the same ID or name.");
        }

        string standard = Value(preset, "defaultSubtype") ?? ids[0];
        if (!ids.Contains(standard))
        {
            throw Error(file, preset, "The default subtype " + standard + " is none of the subtypes.");
        }

        if (Value(preset, "color") is { } name && !s_colors.ContainsKey(name))
        {
            throw Error(file, preset, "The color " + name + " is no color of the scheme.");
        }

        if (template is not null && Value(preset, "defaultDuration") is null)
        {
            throw Error(file, preset, "A preset with a template needs a defaultDuration.");
        }

        string[] variables = [.. subtypes[0].Elements().Select(static let => let.Attribute("name")!.Value)];
        if (template is not null)
        {
            // Every subtype that the template serves has the variables that some subtype has, unless the behaviors that use them leave it out.
            variables = [.. subtypes.SelectMany(static subtype => subtype.Elements()).Select(static let => let.Attribute("name")!.Value).Distinct()];
            CheckTemplate(file, subtypes, template, variables);
        }

        _ = output.Append("            new(EffectClass.").Append(member).Append(", ").Append(Value(preset, "id")).Append(", ").Append(Text(Value(preset, "name")!)).Append(", ").Append(Text(Value(preset, "displayName")!))
            .Append(", ").Append(List(Names(preset, "aliases").Select(Text))).Append(", ").Append(List(Names(preset, "type").Select(static type => "EffectType." + type)))
            .Append(", ").Append(standard).Append(", ").Append(Duration(Value(preset, "defaultDuration"))).Append(", new(").Append(Text(Value(preset, "source") ?? string.Empty)).Append(", Application, date, Author))\n            {\n                Subtypes =\n                [\n");
        foreach (XElement subtype in subtypes)
        {
            bool hasTemplate = template is not null && Value(subtype, "template") is not ("false" or "0");
            string? source = Value(subtype, "source") ?? Value(preset, "source");
            if (source is null)
            {
                throw Error(file, subtype, "The subtype names no source, and neither does the preset.");
            }

            _ = output.Append("                    new(").Append(Value(subtype, "id")).Append(", EffectSubtype.").Append(Value(subtype, "name")).Append(", ").Append(Text(source)).Append(", ").Append(hasTemplate ? "true" : "false").Append(')');
            if (variables.Length > 0 && hasTemplate)
            {
                _ = output.Append(" { Values = ").Append(List(variables.Select(variable => subtype.Elements().FirstOrDefault(let => let.Attribute("name")!.Value == variable) is { } let ? Literal(let.Attribute("value")!.Value) : "default"))).Append(" }");
            }

            _ = output.Append(",\n");
        }

        _ = output.Append("                ],\n");
        if (template is not null)
        {
            WriteTemplate(output, file, preset, template, variables);
        }

        _ = output.Append("            },\n");
    }

    private static void CheckTemplate(string file, XElement[] subtypes, XElement template, string[] variables)
    {
        foreach (XElement behavior in template.Elements())
        {
            string[] when = Names(behavior, "when");
            foreach (string id in when)
            {
                if (!subtypes.Any(subtype => Value(subtype, "id") == id))
                {
                    throw Error(file, behavior, "The behavior is for the subtype " + id + ", which the preset does not have.");
                }
            }

            foreach (XAttribute attribute in behavior.DescendantsAndSelf().Attributes())
            {
                foreach (Match match in Placeholder().Matches(attribute.Value))
                {
                    string variable = match.Groups[1].Value;
                    if (variables.Contains(variable)
                        && subtypes.FirstOrDefault(subtype => (when.Length == 0 || when.Contains(Value(subtype, "id"))) && Value(subtype, "template") is not ("false" or "0") && !subtype.Elements().Any(let => let.Attribute("name")!.Value == variable)) is { } missing)
                    {
                        throw Error(file, behavior, "The subtype " + Value(missing, "name") + " has no value for {" + variable + "}.");
                    }
                }
            }
        }
    }

    private static void WriteTemplate(StringBuilder output, string file, XElement preset, XElement template, string[] variables)
    {
        _ = output.Append("                Template = new()\n                {\n");
        Property("Fill", Fill(Value(template, "fill") ?? "hold"));
        Property("Accelerate", Percent(template, "accel"));
        Property("Decelerate", Percent(template, "decel"));
        Property("Iteration", Value(template, "iterate") is { } iterate ? Iteration(iterate) : null);
        Property("HasGroup", Value(template, "group") is "false" or "0" ? "false" : null);
        Property("Color", Value(preset, "color") is { } color ? "SchemeColor." + s_colors[color] : null);
        Property("FontName", Value(preset, "font") is { } font ? Text(font) : null);
        Property("Angle", Number(Value(preset, "angle")));
        Property("Amount", Number(Value(preset, "amount")));
        Property("Path", Value(preset, "path") is { } path ? Text(path) : null);
        _ = output.Append("                    Behaviors =\n                    [\n");
        foreach (XElement behavior in template.Elements())
        {
            (string kind, string[] required, string[] optional) = s_behaviors[behavior.Name.LocalName];
            foreach (string name in required)
            {
                if (Value(behavior, name) is null)
                {
                    throw Error(file, behavior, "The element " + behavior.Name.LocalName + " needs the attribute " + name + ".");
                }
            }

            foreach (XAttribute attribute in behavior.Attributes())
            {
                string name = attribute.Name.LocalName;
                if (!required.Contains(name) && !optional.Contains(name) && !s_common.Contains(name))
                {
                    throw Error(file, behavior, "The element " + behavior.Name.LocalName + " takes no attribute " + name + ".");
                }
            }

            CheckForm(file, behavior);
            string[] when = Names(behavior, "when");
            _ = output.Append("                        new(TemplateBehaviorKind.").Append(kind).Append(") { ");
            Inline("When", when.Length == 0 ? null : List(when));
            Inline("Attributes", Value(behavior, "attr") is { } names ? List(names.Split(' ').Select(Text)) : null);
            bool isScale = kind == "Scale";
            bool isCommand = kind == "Command";
            bool isHsl = kind == "Color" && Value(behavior, "by") is not null;
            Inline("Frames", behavior.HasElements ? List(behavior.Elements().Select(Frame)) : null);
            Inline("From", isScale ? null : Placed("from"));
            Inline("To", isScale ? null : kind == "Set" && !Value(behavior, "to")!.Contains('{') ? "TemplateValue.OfText(" + Text(Value(behavior, "to")!) + ")" : Placed("to"));
            Inline("FromText", Value(behavior, "fromValue") is { } fromText ? Text(fromText) : null);
            Inline("ToText", Value(behavior, "toValue") is { } toText && !toText.Contains('{') ? Text(toText) : null);
            if (Value(behavior, "toValue") is { } placed && placed.Contains('{'))
            {
                Inline("To", Compiled(file, behavior, preset, variables, placed));
            }

            Inline("ByText", Value(behavior, "byValue") is { } byText ? Text(byText) : null);
            Inline("FromScale", isScale && Value(behavior, "from") is { } fromScale ? Scale(file, behavior, fromScale) : null);
            Inline("ToScale", isScale && Value(behavior, "to") is { } toScale ? Scale(file, behavior, toScale) : null);
            Inline("CalcMode", Value(behavior, "calc") is null ? null : "AnimateCalcMode.Discrete");
            Inline("ValueType", !isCommand && Value(behavior, "type") is { } valueType ? "AnimateValueType." + (valueType == "clr" ? "Color" : "String") : null);
            Inline("By", isHsl ? null : Placed("by"));
            Inline("ByColor", isHsl ? Hsl(file, behavior, Value(behavior, "by")!) : null);
            Inline("Command", isCommand ? "CommandKind." + (Value(behavior, "type") == "verb" ? "Verb" : "Call") : null);
            Inline("CommandText", isCommand ? Text(Value(behavior, "cmd")!) : null);
            Inline("Transition", Value(behavior, "transition") is { } transition ? "FilterTransition." + (transition == "in" ? "In" : "Out") : null);
            Inline("Filter", Placed("filter"));
            Inline("Properties", Placed("prLst"));
            Inline("Path", Placed("path"));
            Inline("Accelerate", Percent(behavior, "accel"));
            Inline("Decelerate", Percent(behavior, "decel"));
            Inline("Duration", Placed("dur"));
            Inline("Delay", Placed("delay"));
            Inline("Fill", Value(behavior, "fill") is { } fill ? Fill(fill) : null);
            Inline("AutoReverse", Value(behavior, "autoRev") is "true" or "1" ? "true" : null);
            Inline("TimeFilter", Value(behavior, "tmFilter") is { } filter ? Text(filter) : null);
            Inline("Additive", Value(behavior, "additive") is { } additive ? "BehaviorAdditive." + (additive == "sum" ? "Sum" : "Base") : null);
            Inline("OverridesChildStyle", Value(behavior, "override") is null ? null : "true");
            Inline("RuntimeContext", Value(behavior, "rctx") is { } context ? Text(context) : null);
            output.Length -= 2;
            _ = output.Append(" },\n");

            string Frame(XElement frame)
            {
                string value = Value(frame, "value")!;
                string compiled = Value(behavior, "type") == "clr"
                    ? s_colors.TryGetValue(value, out string? color) ? "TemplateValue.OfColor(SchemeColor." + color + ")" : throw Error(file, frame, "The color " + value + " is no color of the scheme.")
                    : Compiled(file, frame, preset, variables, value);
                return "new(" + (decimal.Parse(Value(frame, "at")!, CultureInfo.InvariantCulture) * 1000).ToString("0", CultureInfo.InvariantCulture) + ", " + compiled + (Value(frame, "formula") is { } formula ? ", " + Text(formula) : null) + ")";
            }

            string? Placed(string name)
            {
                return Value(behavior, name) is { } text ? Compiled(file, behavior, preset, variables, text) : null;
            }
        }

        _ = output.Append("                    ],\n                },\n");

        void Property(string name, string? value)
        {
            if (value is not null)
            {
                _ = output.Append("                    ").Append(name).Append(" = ").Append(value).Append(",\n");
            }
        }

        void Inline(string name, string? value)
        {
            if (value is not null)
            {
                _ = output.Append(name).Append(" = ").Append(value).Append(", ");
            }
        }
    }

    // An animation has two values, or keyframes, or the attributes; a scale has a factor, or an end and perhaps a start.
    private static void CheckForm(string file, XElement behavior)
    {
        bool hasFrom = Value(behavior, "from") is not null;
        bool hasTo = Value(behavior, "to") is not null;
        bool hasBy = Value(behavior, "by") is not null;
        switch (behavior.Name.LocalName)
        {
            case "anim":
                bool hasAttributes = Value(behavior, "fromValue") is not null || Value(behavior, "toValue") is not null || Value(behavior, "byValue") is not null;
                if (hasFrom != hasTo || (hasFrom ? 1 : 0) + (behavior.HasElements ? 1 : 0) + (hasAttributes ? 1 : 0) != 1)
                {
                    throw Error(file, behavior, "The element anim needs from and to, or keyframes, or some of fromValue, toValue and byValue, and only one of these forms.");
                }

                break;
            case "animScale":
                if (hasBy == hasTo || (hasFrom && !hasTo) || (hasBy && hasFrom))
                {
                    throw Error(file, behavior, "The element animScale needs by, or to and perhaps from.");
                }

                break;
            default:
                break;
        }

        if (behavior.HasElements && behavior.Name.LocalName != "anim")
        {
            throw Error(file, behavior, "The element " + behavior.Name.LocalName + " takes no keyframes.");
        }
    }

    // The width and the height in percent, as "80 100".
    private static string Scale(string file, XElement behavior, string text)
    {
        string[] parts = text.Split(' ');
        return parts.Length == 2 && parts.All(static part => Numeric().IsMatch(part))
            ? "(" + parts[0] + ", " + parts[1] + ")"
            : throw Error(file, behavior, "The scale \"" + text + "\" is no width and height in percent.");
    }

    // The change of the hue in degrees, and of the saturation and the luminance in percent, as "120 0 -25".
    private static string Hsl(string file, XElement behavior, string text)
    {
        string[] parts = text.Split(' ');
        if (parts.Length != 3 || !parts.All(static part => Numeric().IsMatch(part)))
        {
            throw Error(file, behavior, "The offset \"" + text + "\" is no hue, saturation and luminance.");
        }

        return "new(Angle.FromDegrees(" + parts[0] + "), Ratio.FromPercent(" + parts[1] + "), Ratio.FromPercent(" + parts[2] + "))";
    }

    // The unit and the interval in percent of the duration, as "lt 50"; the schema checks the form.
    private static string Iteration(string text)
    {
        string interval = text.EndsWith("ms", StringComparison.Ordinal) ? "TimeValue.FromMilliseconds(" + text[3..^2] + ")" : "Ratio.FromPercent(" + text[3..] + ")";
        return "new(IterationUnit." + (text.StartsWith("wd", StringComparison.Ordinal) ? "Word" : "Letter") + ", false, " + interval + ")";
    }

    // A value is a literal, or a text that ends with one placeholder.
    private static string Compiled(string file, XElement behavior, XElement preset, string[] variables, string text)
    {
        if (!text.Contains('{') && !text.Contains('}'))
        {
            return Literal(text);
        }

        Match match = Placeholder().Match(text);
        if (!match.Success || match.Index + match.Length != text.Length || text.IndexOf('{', StringComparison.Ordinal) != match.Index)
        {
            throw Error(file, behavior, "The value \"" + text + "\" is no literal and no text with one placeholder at its end.");
        }

        string name = match.Groups[1].Value;
        string arithmetic = match.Groups[2].Value;
        string prefix = text[..match.Index];
        if (name == "dur" && prefix.Length == 0)
        {
            return arithmetic.Length == 0 ? "TemplateValue.OfDuration()" : arithmetic[0] == '*' ? "TemplateValue.OfDuration(" + arithmetic[1..] + ")" : "TemplateValue.OfDuration(1, " + arithmetic.TrimStart('+') + ")";
        }

        if (arithmetic.Length == 0 && Array.IndexOf(variables, name) is >= 0 and int index && prefix.Length == 0)
        {
            return "TemplateValue.OfVariable(" + index.ToString(CultureInfo.InvariantCulture) + ")";
        }

        if (arithmetic.Length == 0 && s_parameters.TryGetValue(name, out (string Kind, string Default) parameter))
        {
            return Value(preset, parameter.Default) is null
                ? throw Error(file, behavior, "The placeholder {" + name + "} needs the attribute " + parameter.Default + " of the preset, which gives its default.")
                : "TemplateValue.OfParameter(TemplateValueKind." + parameter.Kind + (prefix.Length == 0 ? ")" : ", " + Text(prefix) + ")");
        }

        throw Error(file, behavior, "Unknown placeholder {" + name + arithmetic + "}.");
    }

    private static string Literal(string text)
    {
        return Numeric().IsMatch(text) ? "TemplateValue.OfNumber(" + text + ")" : "TemplateValue.OfText(" + Text(text) + ")";
    }

    private static string? Percent(XElement element, string name)
    {
        return Number(Value(element, name));
    }

    private static string? Number(string? text)
    {
        return text is null ? null : decimal.Parse(text, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }

    private static string Duration(string? text)
    {
        return text switch
        {
            null => "null",
            "indefinite" => "TimeValue.Indefinite",
            _ => "TimeValue.FromMilliseconds(" + text + ")",
        };
    }

    private static string Fill(string token)
    {
        return token switch
        {
            "hold" => "TimeNodeFill.Hold",
            "remove" => "TimeNodeFill.Remove",
            _ => "null",
        };
    }

    private static string List(IEnumerable<string> items)
    {
        return "[" + string.Join(", ", items) + "]";
    }

    private static string Text(string text)
    {
        return "\"" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    private static string? Value(XElement element, string name)
    {
        return element.Attribute(name)?.Value;
    }

    private static string[] Names(XElement element, string name)
    {
        return Value(element, name)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
    }

    private static PresetSourceException Error(string file, XElement element, string message)
    {
        return new PresetSourceException(file + "(" + ((IXmlLineInfo)element).LineNumber.ToString(CultureInfo.InvariantCulture) + "): " + message);
    }

    private static string? FindRoot()
    {
        for (DirectoryInfo? directory = new(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }

    [GeneratedRegex(@"\{([A-Za-z][A-Za-z0-9]*)((?:\*[0-9]*\.?[0-9]+)|(?:[+-][0-9]+))?\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\A-?[0-9]+(\.[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Numeric();
}
