// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.GeometryGen;

/// <summary>Which of the two ECMA-376 definition files a set of definitions comes from.</summary>
internal enum DefinitionKind
{
    /// <summary><c>presetShapeDefinitions.xml</c>: the presets of <c>ST_ShapeType</c>.</summary>
    Shape,

    /// <summary><c>presetTextWarpDefinitions.xml</c>: the presets of <c>ST_TextShapeType</c>.</summary>
    TextWarp,
}

/// <summary>What an operand of the compiled tables refers to. The numbers are the two low bits of an encoded operand.</summary>
internal enum OperandKind
{
    /// <summary>A signed integer literal.</summary>
    Literal = 0,

    /// <summary>A built-in guide of spec 09 section 6.6, by its position in <see cref="GeometryVocabulary.BuiltInGuides"/>.</summary>
    BuiltIn = 1,

    /// <summary>An adjust value (<c>avLst</c>) of the same definition, by its position.</summary>
    Adjust = 2,

    /// <summary>A guide (<c>gdLst</c>) of the same definition, by its position.</summary>
    Guide = 3,
}

/// <summary>A resolved operand: a literal, or a reference to a built-in, an adjust value or a guide.</summary>
internal readonly record struct Operand(OperandKind Kind, long Value);

/// <summary>An adjust value or guide: its name, operator (index into <see cref="GeometryVocabulary.Operators"/>) and resolved operands.</summary>
internal sealed record Formula(string Name, int Operator, Operand[] Operands);

/// <summary>
/// An adjust handle (<c>ahXY</c> or <c>ahPolar</c>). Reference 1, minimum 1 and maximum 1 are <c>gdRefX</c>, <c>minX</c>, <c>maxX</c>
/// (XY) or <c>gdRefR</c>, <c>minR</c>, <c>maxR</c> (polar); the second set is the y or angle set. A reference is the position of an
/// adjust value of the same definition.
/// </summary>
internal sealed record Handle(bool Polar, int? Reference1, Operand? Minimum1, Operand? Maximum1, int? Reference2, Operand? Minimum2, Operand? Maximum2, Operand X, Operand Y);

/// <summary>A connection site (<c>cxn</c>): angle and position.</summary>
internal sealed record Site(Operand Angle, Operand X, Operand Y);

/// <summary>A path command: kind (index into <see cref="GeometryVocabulary.Commands"/>) and operands in schema order.</summary>
internal sealed record Command(int Kind, Operand[] Operands);

/// <summary>A path (<c>path</c>): its coordinate space, fill mode (index into <see cref="GeometryVocabulary.FillModes"/>), flags and commands.</summary>
internal sealed record GeometryPath(long Width, long Height, int Fill, bool Stroke, bool ExtrusionOk, List<Command> Commands);

/// <summary>One preset shape or text warp of a definition file, with every name reference resolved.</summary>
internal sealed class GeometryDefinition
{
    public GeometryDefinition(string token)
    {
        Token = token;
    }

    public string Token { get; }

    public List<Formula> Adjustments { get; } = [];

    public List<Formula> Guides { get; } = [];

    public List<Handle> Handles { get; } = [];

    public List<Site> Sites { get; } = [];

    /// <summary>Gets or sets the text rectangle (<c>l</c>, <c>t</c>, <c>r</c>, <c>b</c>), or null when the definition has none.</summary>
    public Operand[]? TextRect { get; set; }

    public List<GeometryPath> Paths { get; } = [];
}

/// <summary>The fixed vocabularies of the definition files (ECMA-376 Part 1 section 20.1.9 and 20.1.10; spec 09 sections 6.5 and 6.6).</summary>
internal static class GeometryVocabulary
{
    /// <summary>The DrawingML main namespace, which every element below a preset element uses.</summary>
    public const string DrawingMLNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The 17 operators of <c>ST_GeomGuideFormula</c>, in the order of <c>GuideOperator</c> (spec 09 section 3.5).</summary>
    public static readonly string[] Operators = ["*/", "+-", "+/", "?:", "abs", "at2", "cat2", "cos", "max", "min", "mod", "pin", "sat2", "sin", "sqrt", "tan", "val"];

    /// <summary>The number of operands of each operator (spec 09 section 6.5).</summary>
    public static readonly int[] OperatorArity = [3, 3, 3, 3, 1, 2, 3, 2, 2, 2, 3, 3, 3, 2, 1, 2, 1];

    /// <summary>The built-in guides of spec 09 section 6.6, in the order in which the tables number them.</summary>
    /// <remarks>
    /// <c>wd12</c> (w/12, used by <c>rtTriangle</c>) and <c>hd10</c> (h/10, used by <c>flowChartManualInput</c> and
    /// <c>flowChartPunchedTape</c>) are in neither spec 09 section 6.6 nor the list of ECMA-376 Part 1 section 20.1.10.56, but the
    /// attachment uses them; they are added with the value their names follow (the pattern of <c>wd10</c> and <c>hd8</c>).
    /// </remarks>
    public static readonly string[] BuiltInGuides =
    [
        "l", "t", "r", "b", "w", "h", "hc", "vc", "ls", "ss",
        "wd2", "wd3", "wd4", "wd5", "wd6", "wd8", "wd10", "wd12", "wd32",
        "hd2", "hd3", "hd4", "hd5", "hd6", "hd8", "hd10",
        "ssd2", "ssd4", "ssd6", "ssd8", "ssd16", "ssd32",
        "cd2", "cd4", "cd8", "3cd4", "3cd8", "5cd8", "7cd8",
    ];

    /// <summary>The path commands, in the order in which the tables number them.</summary>
    public static readonly string[] Commands = ["moveTo", "lnTo", "arcTo", "quadBezTo", "cubicBezTo", "close"];

    /// <summary>The number of operands of each command: points as x, y pairs; <c>arcTo</c> as <c>wR</c>, <c>hR</c>, <c>stAng</c>, <c>swAng</c>.</summary>
    public static readonly int[] CommandOperands = [2, 2, 4, 4, 6, 0];

    /// <summary>The tokens of <c>ST_PathFillMode</c>, in the order of <c>PathFillMode</c> (spec 09 section 3.5).</summary>
    public static readonly string[] FillModes = ["none", "norm", "lighten", "lightenLess", "darken", "darkenLess"];

    /// <summary>The literal range the tables accept: the widest ECMA-376 coordinate types fit in it with room to spare.</summary>
    public const long MaxLiteralMagnitude = 1L << 40;

    /// <summary>
    /// Known errata of the attachment (team-authored): formulas with more operands than their operator takes. In the 5th-edition
    /// <c>presetShapeDefinitions.xml</c> the guides <c>xB</c> and <c>yB</c> of the three circular arrows (and <c>xJ</c>, <c>yJ</c> of
    /// <c>leftRightCircularArrow</c>) are written <c>+- xH 0 dxB 0</c>: <c>+-</c> takes three operands. The extra operand is a literal
    /// 0, and dropping it gives xH − dxB whichever 0 is taken as the extra one, so the formula is read with its first three
    /// operands. Only the formulas listed here are read that way; any other operand count is an error, and an entry
    /// that no longer matches the input fails a full generation, so that a new edition is reviewed.
    /// </summary>
    public static readonly (string Token, string Guide, string Formula)[] Errata =
    [
        ("circularArrow", "xB", "+- xH 0 dxB 0"),
        ("circularArrow", "yB", "+- yH 0 dyB 0"),
        ("leftCircularArrow", "xB", "+- xH 0 dxB 0"),
        ("leftCircularArrow", "yB", "+- yH 0 dyB 0"),
        ("leftRightCircularArrow", "xB", "+- xH 0 dxB 0"),
        ("leftRightCircularArrow", "yB", "+- yH 0 dyB 0"),
        ("leftRightCircularArrow", "xJ", "+- xI 0 dxJ 0"),
        ("leftRightCircularArrow", "yJ", "+- yI 0 dyJ 0"),
    ];

    /// <summary>
    /// Known errata of the attachment (team-authored): names that are neither built in nor defined. In the 5th-edition
    /// <c>presetShapeDefinitions.xml</c> the third connection site of <c>curvedLeftArrow</c> has the angle <c>cd3</c>, which no part of
    /// ECMA-376 defines (section 20.1.10.56 lists <c>cd2</c>, <c>cd4</c> and <c>cd8</c>). The site is on the left edge at <c>y6</c>,
    /// the mirror image of the site of <c>curvedRightArrow</c> on the right edge at <c>y6</c> whose angle is 0, so it is read as
    /// <c>cd2</c> (180 degrees, outward to the left). Each entry applies only to its definition; an entry that no longer matches the
    /// input fails a full generation.
    /// </summary>
    public static readonly (string Token, string Guide, string Formula)[] NameErrata =
    [
        ("curvedLeftArrow", "cd3", "cd2"),
    ];

    /// <summary>
    /// Known errata of the attachment (team-authored): definitions that appear twice. Every edition of
    /// <c>presetShapeDefinitions.xml</c> published by Ecma (1st to 5th) has <c>upDownArrow</c> twice, identical, and no
    /// <c>upArrow</c>. A listed duplicate must be identical to the first; it is dropped (the guide name of the entry is the marker
    /// <c>*</c>). Any other duplicate is an error.
    /// </summary>
    public static readonly (string Token, string Guide, string Formula)[] DuplicateErrata =
    [
        ("upDownArrow", "*", "identical duplicate"),
    ];

    /// <summary>
    /// Team-authored definitions for tokens that the attachment does not define (MIT, like the rest of this tool). <c>upArrow</c>
    /// is the vertical mirror image of the attachment's <c>downArrow</c>, written the way <c>leftArrow</c> mirrors
    /// <c>rightArrow</c>: the same adjust values and defaults (adj1 shaft width, adj2 head length, both 50,000), the head from
    /// <c>t</c> to <c>y2</c>, the handles at the free end of the shaft and at the base of the head, the four sites of
    /// <c>downArrow</c> in the same order, and the text rectangle over the shaft and the inner part of the head. A supplement is used
    /// only for a token the input does not define; a full generation fails when the input defines it, so that the supplement is
    /// reviewed. <c>textNoShape</c>, which <c>presetTextWarpDefinitions.xml</c> does not define either, is the absence of a warp
    /// (ECMA-376 Part 1 section 20.1.10.76): its definition is empty.
    /// </summary>
    public const string Supplement =
        """
        <supplement>
          <upArrow>
            <avLst xmlns="http://schemas.openxmlformats.org/drawingml/2006/main">
              <gd name="adj1" fmla="val 50000" />
              <gd name="adj2" fmla="val 50000" />
            </avLst>
            <gdLst xmlns="http://schemas.openxmlformats.org/drawingml/2006/main">
              <gd name="maxAdj2" fmla="*/ 100000 h ss" />
              <gd name="a1" fmla="pin 0 adj1 100000" />
              <gd name="a2" fmla="pin 0 adj2 maxAdj2" />
              <gd name="dy2" fmla="*/ ss a2 100000" />
              <gd name="y2" fmla="+- t dy2 0" />
              <gd name="dx1" fmla="*/ w a1 200000" />
              <gd name="x1" fmla="+- hc 0 dx1" />
              <gd name="x2" fmla="+- hc dx1 0" />
              <gd name="dy1" fmla="*/ x1 dy2 wd2" />
              <gd name="y1" fmla="+- y2 0 dy1" />
            </gdLst>
            <ahLst xmlns="http://schemas.openxmlformats.org/drawingml/2006/main">
              <ahXY gdRefX="adj1" minX="0" maxX="100000">
                <pos x="x1" y="b" />
              </ahXY>
              <ahXY gdRefY="adj2" minY="0" maxY="maxAdj2">
                <pos x="l" y="y2" />
              </ahXY>
            </ahLst>
            <cxnLst xmlns="http://schemas.openxmlformats.org/drawingml/2006/main">
              <cxn ang="3cd4">
                <pos x="hc" y="t" />
              </cxn>
              <cxn ang="cd2">
                <pos x="l" y="y2" />
              </cxn>
              <cxn ang="cd4">
                <pos x="hc" y="b" />
              </cxn>
              <cxn ang="0">
                <pos x="r" y="y2" />
              </cxn>
            </cxnLst>
            <rect l="x1" t="y1" r="x2" b="b" xmlns="http://schemas.openxmlformats.org/drawingml/2006/main" />
            <pathLst xmlns="http://schemas.openxmlformats.org/drawingml/2006/main">
              <path>
                <moveTo>
                  <pt x="l" y="y2" />
                </moveTo>
                <lnTo>
                  <pt x="hc" y="t" />
                </lnTo>
                <lnTo>
                  <pt x="r" y="y2" />
                </lnTo>
                <lnTo>
                  <pt x="x2" y="y2" />
                </lnTo>
                <lnTo>
                  <pt x="x2" y="b" />
                </lnTo>
                <lnTo>
                  <pt x="x1" y="b" />
                </lnTo>
                <lnTo>
                  <pt x="x1" y="y2" />
                </lnTo>
                <close />
              </path>
            </pathLst>
          </upArrow>
          <textNoShape />
        </supplement>
        """;

    public static bool IsErratum(string token, string guide, string formula)
    {
        return Array.IndexOf(Errata, (token, guide, formula)) >= 0;
    }

    /// <summary>Gets the name an erratum of <see cref="NameErrata"/> reads in place of <paramref name="name"/>, or null.</summary>
    public static string? NameErratum(string token, string name)
    {
        foreach ((string t, string n, string replacement) in NameErrata)
        {
            if (t == token && n == name)
            {
                return replacement;
            }
        }

        return null;
    }
}

/// <summary>
/// Reads a definition file into <see cref="GeometryDefinition"/> objects and checks it (FR-SHP-082): every element and attribute
/// must be known, every operator and path command must exist and have the right operands, and every name must be a built-in guide
/// (spec 09 section 6.6), an adjust value of the definition or a guide defined earlier in it. A violation is an
/// <see cref="InvalidDataException"/> whose message names the file, the line and the definition.
/// </summary>
internal static class DefinitionParser
{
    public static List<GeometryDefinition> Parse(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Parse(stream, Path.GetFileName(path));
    }

    /// <summary>Parses a definition file; <paramref name="usedErrata"/>, when given, receives the errata (token, guide) the file needed.</summary>
    public static List<GeometryDefinition> Parse(Stream stream, string source, ISet<(string Token, string Guide)>? usedErrata = null)
    {
        usedErrata ??= new HashSet<(string Token, string Guide)>();
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true,
        };

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(stream, settings);
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException e)
        {
            throw new InvalidDataException($"{source}: not well-formed XML: {e.Message}", e);
        }

        var definitions = new List<GeometryDefinition>();
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        foreach (XElement element in document.Root!.Elements())
        {
            if (element.Name.NamespaceName.Length != 0)
            {
                throw Error(source, element, element.Name.LocalName, "a definition element must have no namespace");
            }

            string token = element.Name.LocalName;
            if (!tokens.Add(token))
            {
                XElement first = document.Root.Elements(element.Name).First();
                if (Array.IndexOf(GeometryVocabulary.DuplicateErrata, (token, "*", "identical duplicate")) >= 0 && XNode.DeepEquals(first, element))
                {
                    usedErrata.Add((token, "*"));
                    continue;
                }

                throw Error(source, element, token, "the definition appears twice");
            }

            definitions.Add(ParseDefinition(source, element, usedErrata));
        }

        return definitions;
    }

    private static GeometryDefinition ParseDefinition(string source, XElement element, ISet<(string Token, string Guide)> usedErrata)
    {
        var definition = new GeometryDefinition(element.Name.LocalName);
        var context = new Context(source, definition.Token, usedErrata);
        CheckAttributes(context, element);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        XElement? avLst = null;
        XElement? gdLst = null;
        XElement? ahLst = null;
        XElement? cxnLst = null;
        XElement? rect = null;
        XElement? pathLst = null;
        foreach (XElement child in element.Elements())
        {
            string name = CheckName(context, child);
            if (!seen.Add(name))
            {
                throw context.Error(child, $"the element '{name}' appears twice");
            }

            switch (name)
            {
                case "avLst":
                    avLst = child;
                    break;
                case "gdLst":
                    gdLst = child;
                    break;
                case "ahLst":
                    ahLst = child;
                    break;
                case "cxnLst":
                    cxnLst = child;
                    break;
                case "rect":
                    rect = child;
                    break;
                case "pathLst":
                    pathLst = child;
                    break;
                default:
                    throw context.Error(child, $"unknown element '{name}'");
            }
        }

        // Adjust values see the built-in guides only (spec 09 SR-SHP-051); guides see the built-ins, the adjust values and the guides
        // defined before them (FR-SHP-118); everything else sees all of them, a later definition shadowing an earlier one of the same name.
        var scope = new Dictionary<string, Operand>(StringComparer.Ordinal);
        for (int i = 0; i < GeometryVocabulary.BuiltInGuides.Length; i++)
        {
            scope[GeometryVocabulary.BuiltInGuides[i]] = new Operand(OperandKind.BuiltIn, i);
        }

        var builtInScope = new Dictionary<string, Operand>(scope, StringComparer.Ordinal);
        foreach (XElement gd in ListItems(context, avLst, "gd"))
        {
            definition.Adjustments.Add(ParseGuide(context, gd, builtInScope));
            scope[definition.Adjustments[^1].Name] = new Operand(OperandKind.Adjust, definition.Adjustments.Count - 1);
        }

        foreach (XElement gd in ListItems(context, gdLst, "gd"))
        {
            definition.Guides.Add(ParseGuide(context, gd, scope));
            scope[definition.Guides[^1].Name] = new Operand(OperandKind.Guide, definition.Guides.Count - 1);
        }

        if (ahLst is not null)
        {
            CheckAttributes(context, ahLst);
            foreach (XElement handle in ahLst.Elements())
            {
                definition.Handles.Add(ParseHandle(context, handle, definition, scope));
            }
        }

        foreach (XElement cxn in ListItems(context, cxnLst, "cxn"))
        {
            CheckAttributes(context, cxn, "ang");
            Operand angle = Resolve(context, cxn, Required(context, cxn, "ang"), scope);
            (Operand x, Operand y) = ParsePosition(context, cxn, "pos", scope);
            definition.Sites.Add(new Site(angle, x, y));
        }

        if (rect is not null)
        {
            CheckAttributes(context, rect, "l", "t", "r", "b");
            CheckNoChildren(context, rect);
            definition.TextRect =
            [
                Resolve(context, rect, Required(context, rect, "l"), scope),
                Resolve(context, rect, Required(context, rect, "t"), scope),
                Resolve(context, rect, Required(context, rect, "r"), scope),
                Resolve(context, rect, Required(context, rect, "b"), scope),
            ];
        }

        foreach (XElement path in ListItems(context, pathLst, "path"))
        {
            definition.Paths.Add(ParsePath(context, path, scope));
        }

        return definition;
    }

    private static IEnumerable<XElement> ListItems(Context context, XElement? list, string itemName)
    {
        if (list is null)
        {
            yield break;
        }

        CheckAttributes(context, list);
        foreach (XElement item in list.Elements())
        {
            string name = CheckName(context, item);
            if (name != itemName)
            {
                throw context.Error(item, $"unknown element '{name}' in '{list.Name.LocalName}'");
            }

            yield return item;
        }
    }

    private static Formula ParseGuide(Context context, XElement gd, Dictionary<string, Operand> scope)
    {
        CheckAttributes(context, gd, "name", "fmla");
        CheckNoChildren(context, gd);
        string name = Required(context, gd, "name");
        string formula = Required(context, gd, "fmla");
        if (name.Length == 0)
        {
            throw context.Error(gd, "a guide has an empty name");
        }

        CheckName(context, gd, name);
        string[] parts = formula.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            throw context.Error(gd, $"the guide '{name}' has an empty formula");
        }

        int op = Array.IndexOf(GeometryVocabulary.Operators, parts[0]);
        if (op < 0)
        {
            throw context.Error(gd, $"the guide '{name}' uses the unknown operator '{parts[0]}'");
        }

        int arity = GeometryVocabulary.OperatorArity[op];
        if (parts.Length - 1 > arity && GeometryVocabulary.IsErratum(context.Token, name, formula) && parts.AsSpan(arity + 1).ToArray().All(p => p == "0"))
        {
            context.UsedErrata.Add((context.Token, name));
            parts = parts[..(arity + 1)];
        }

        if (parts.Length - 1 != arity)
        {
            throw context.Error(gd, $"the guide '{name}': the operator '{parts[0]}' takes {arity} operand(s), the formula has {parts.Length - 1}");
        }

        var operands = new Operand[arity];
        for (int i = 0; i < arity; i++)
        {
            operands[i] = Resolve(context, gd, parts[i + 1], scope, name);
        }

        return new Formula(name, op, operands);
    }

    private static Handle ParseHandle(Context context, XElement handle, GeometryDefinition definition, Dictionary<string, Operand> scope)
    {
        string kind = CheckName(context, handle);
        bool polar;
        string[] names;
        if (kind == "ahXY")
        {
            polar = false;
            names = ["gdRefX", "minX", "maxX", "gdRefY", "minY", "maxY"];
        }
        else if (kind == "ahPolar")
        {
            polar = true;
            names = ["gdRefR", "minR", "maxR", "gdRefAng", "minAng", "maxAng"];
        }
        else
        {
            throw context.Error(handle, $"unknown element '{kind}' in 'ahLst'");
        }

        CheckAttributes(context, handle, names);
        int? reference1 = AdjustReference(context, handle, names[0], definition);
        Operand? minimum1 = OptionalOperand(context, handle, names[1], scope);
        Operand? maximum1 = OptionalOperand(context, handle, names[2], scope);
        int? reference2 = AdjustReference(context, handle, names[3], definition);
        Operand? minimum2 = OptionalOperand(context, handle, names[4], scope);
        Operand? maximum2 = OptionalOperand(context, handle, names[5], scope);
        (Operand x, Operand y) = ParsePosition(context, handle, "pos", scope);
        return new Handle(polar, reference1, minimum1, maximum1, reference2, minimum2, maximum2, x, y);
    }

    private static int? AdjustReference(Context context, XElement element, string attribute, GeometryDefinition definition)
    {
        string? value = (string?)element.Attribute(attribute);
        if (value is null)
        {
            return null;
        }

        int index = definition.Adjustments.FindLastIndex(a => a.Name == value);
        if (index < 0)
        {
            throw context.Error(element, $"'{attribute}' names '{value}', which is not an adjust value of the definition");
        }

        return index;
    }

    private static Operand? OptionalOperand(Context context, XElement element, string attribute, Dictionary<string, Operand> scope)
    {
        string? value = (string?)element.Attribute(attribute);
        return value is null ? null : Resolve(context, element, value, scope);
    }

    private static (Operand X, Operand Y) ParsePosition(Context context, XElement parent, string childName, Dictionary<string, Operand> scope)
    {
        XElement[] children = [.. parent.Elements()];
        if (children.Length != 1 || CheckName(context, children[0]) != childName)
        {
            throw context.Error(parent, $"'{parent.Name.LocalName}' must have exactly one '{childName}' element");
        }

        return ParsePoint(context, children[0], scope);
    }

    private static (Operand X, Operand Y) ParsePoint(Context context, XElement point, Dictionary<string, Operand> scope)
    {
        CheckAttributes(context, point, "x", "y");
        CheckNoChildren(context, point);
        return (Resolve(context, point, Required(context, point, "x"), scope), Resolve(context, point, Required(context, point, "y"), scope));
    }

    private static GeometryPath ParsePath(Context context, XElement path, Dictionary<string, Operand> scope)
    {
        CheckAttributes(context, path, "w", "h", "fill", "stroke", "extrusionOk");
        long width = Coordinate(context, path, "w");
        long height = Coordinate(context, path, "h");
        string fillToken = (string?)path.Attribute("fill") ?? "norm";
        int fill = Array.IndexOf(GeometryVocabulary.FillModes, fillToken);
        if (fill < 0)
        {
            throw context.Error(path, $"unknown fill mode '{fillToken}'");
        }

        bool stroke = Boolean(context, path, "stroke");
        bool extrusionOk = Boolean(context, path, "extrusionOk");
        var commands = new List<Command>();
        foreach (XElement command in path.Elements())
        {
            string name = CheckName(context, command);
            int kind = Array.IndexOf(GeometryVocabulary.Commands, name);
            if (kind < 0)
            {
                throw context.Error(command, $"unknown path command '{name}'");
            }

            var operands = new List<Operand>(GeometryVocabulary.CommandOperands[kind]);
            if (name == "arcTo")
            {
                CheckAttributes(context, command, "wR", "hR", "stAng", "swAng");
                CheckNoChildren(context, command);
                foreach (string attribute in (string[])["wR", "hR", "stAng", "swAng"])
                {
                    operands.Add(Resolve(context, command, Required(context, command, attribute), scope));
                }
            }
            else
            {
                CheckAttributes(context, command);
                int points = GeometryVocabulary.CommandOperands[kind] / 2;
                XElement[] children = [.. command.Elements()];
                if (children.Length != points)
                {
                    throw context.Error(command, $"'{name}' must have {points} 'pt' element(s), it has {children.Length}");
                }

                foreach (XElement point in children)
                {
                    if (CheckName(context, point) != "pt")
                    {
                        throw context.Error(point, $"unknown element '{point.Name.LocalName}' in '{name}'");
                    }

                    (Operand x, Operand y) = ParsePoint(context, point, scope);
                    operands.Add(x);
                    operands.Add(y);
                }
            }

            commands.Add(new Command(kind, [.. operands]));
        }

        return new GeometryPath(width, height, fill, stroke, extrusionOk, commands);
    }

    private static long Coordinate(Context context, XElement element, string attribute)
    {
        string? value = (string?)element.Attribute(attribute);
        if (value is null)
        {
            return 0;
        }

        if (!IsInteger(value) || value[0] == '-' || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long result) || result > GeometryVocabulary.MaxLiteralMagnitude)
        {
            throw context.Error(element, $"'{attribute}' must be a non-negative coordinate, not '{value}'");
        }

        return result;
    }

    private static bool Boolean(Context context, XElement element, string attribute)
    {
        string? value = (string?)element.Attribute(attribute);
        return value switch
        {
            null or "true" or "1" => true,
            "false" or "0" => false,
            _ => throw context.Error(element, $"'{attribute}' must be a boolean, not '{value}'"),
        };
    }

    private static Operand Resolve(Context context, XElement element, string text, Dictionary<string, Operand> scope, string? guide = null)
    {
        if (IsInteger(text))
        {
            if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) || Math.Abs(value) > GeometryVocabulary.MaxLiteralMagnitude)
            {
                throw context.Error(element, $"the literal '{text}' is out of range");
            }

            return new Operand(OperandKind.Literal, value);
        }

        if (text.Length == 0)
        {
            throw context.Error(element, "an operand is empty");
        }

        if (!scope.TryGetValue(text, out Operand operand) && GeometryVocabulary.NameErratum(context.Token, text) is string replacement && scope.TryGetValue(replacement, out operand))
        {
            context.UsedErrata.Add((context.Token, text));
            return operand;
        }

        if (!scope.TryGetValue(text, out operand))
        {
            string where = guide is null ? $"'{element.Name.LocalName}'" : $"the guide '{guide}'";
            throw context.Error(element, $"{where} references '{text}', which is neither a built-in guide (spec 09 section 6.6) nor defined earlier");
        }

        return operand;
    }

    private static bool IsInteger(string text)
    {
        int start = text.Length > 0 && (text[0] == '-' || text[0] == '+') ? 1 : 0;
        if (start == text.Length)
        {
            return false;
        }

        for (int i = start; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static string Required(Context context, XElement element, string attribute)
    {
        return (string?)element.Attribute(attribute) ?? throw context.Error(element, $"'{element.Name.LocalName}' has no '{attribute}' attribute");
    }

    private static string CheckName(Context context, XElement element)
    {
        if (element.Name.NamespaceName != GeometryVocabulary.DrawingMLNamespace)
        {
            throw context.Error(element, $"the element '{element.Name.LocalName}' is not in the DrawingML namespace");
        }

        return element.Name.LocalName;
    }

    private static void CheckName(Context context, XElement element, string name)
    {
        foreach (char c in name)
        {
            if (c is < '!' or > '~')
            {
                throw context.Error(element, $"the name '{name}' has a character other than printable ASCII");
            }
        }
    }

    private static void CheckAttributes(Context context, XElement element, params string[] allowed)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            if (attribute.Name.NamespaceName.Length != 0 || Array.IndexOf(allowed, attribute.Name.LocalName) < 0)
            {
                throw context.Error(element, $"unknown attribute '{attribute.Name.LocalName}' on '{element.Name.LocalName}'");
            }
        }
    }

    private static void CheckNoChildren(Context context, XElement element)
    {
        if (element.HasElements)
        {
            throw context.Error(element, $"'{element.Name.LocalName}' must have no child elements");
        }
    }

    private static InvalidDataException Error(string source, XElement element, string token, string message)
    {
        return new Context(source, token, new HashSet<(string Token, string Guide)>()).Error(element, message);
    }

    private readonly record struct Context(string Source, string Token, ISet<(string Token, string Guide)> UsedErrata)
    {
        public InvalidDataException Error(XElement element, string message)
        {
            int line = ((IXmlLineInfo)element).HasLineInfo() ? ((IXmlLineInfo)element).LineNumber : 0;
            return new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{Source}({line}): {Token}: {message}."));
        }
    }
}

/// <summary>
/// The compact form of the definitions that the generated tables hold (FR-SHP-081): one byte string per definition, and a pool of
/// the adjust value and guide names. The library reads it; the generator writes it and reads it back to check it.
/// </summary>
/// <remarks>
/// <para>Numbers are unsigned LEB128 (7 bits per byte, low group first). An operand is <c>payload &lt;&lt; 2 | kind</c> with the
/// kind of <see cref="OperandKind"/>; the payload of a literal is its zigzag form (<c>(v &lt;&lt; 1) ^ (v &gt;&gt; 63)</c>), of a reference
/// the position it refers to. A definition is, in this order:</para>
/// <list type="number">
/// <item>the adjust values: count, then per value its name (pool index), operator (one byte, the order of <c>GuideOperator</c>) and
/// as many operands as the operator takes;</item>
/// <item>the guides, in the same form;</item>
/// <item>the handles: count, then per handle a kind byte (0 <c>ahXY</c>, 1 <c>ahPolar</c>), a presence byte (bit 0 reference 1,
/// bit 1 minimum 1, bit 2 maximum 1, bits 3 to 5 the same for the second coordinate), the present items in that order (a reference
/// is the position of an adjust value, minima and maxima are operands), then the x and y operands of the position;</item>
/// <item>the connection sites: count, then per site the angle, x and y operands;</item>
/// <item>the text rectangle: one byte (0 none, 1 present), then the l, t, r and b operands when present;</item>
/// <item>the paths: count, then per path its width, its height, a flag byte (bits 0 to 2 the fill mode in the order of
/// <c>PathFillMode</c>, bit 3 stroke, bit 4 extrusionOk), the command count and per command a kind byte (moveTo, lnTo, arcTo,
/// quadBezTo, cubicBezTo, close) and its 2, 2, 4, 4, 6 or 0 operands.</item>
/// </list>
/// </remarks>
internal static class DefinitionCodec
{
    public const int FormatVersion = 1;

    /// <summary>Encodes definitions. A null entry (a token the definition file does not define) encodes as no bytes.</summary>
    public static (byte[] Data, int[] Starts, string[] Names) Encode(IReadOnlyList<GeometryDefinition?> definitions)
    {
        string[] names =
        [
            .. definitions
                .Where(d => d is not null)
                .SelectMany(d => d!.Adjustments.Concat(d.Guides))
                .Select(f => f.Name)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
        var nameIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < names.Length; i++)
        {
            nameIndex.Add(names[i], i);
        }

        var data = new List<byte>();
        int[] starts = new int[definitions.Count + 1];
        for (int i = 0; i < definitions.Count; i++)
        {
            starts[i] = data.Count;
            GeometryDefinition? definition = definitions[i];
            if (definition is not null)
            {
                EncodeDefinition(data, definition, nameIndex);
            }
        }

        starts[definitions.Count] = data.Count;
        return ([.. data], starts, names);
    }

    private static void EncodeDefinition(List<byte> data, GeometryDefinition definition, Dictionary<string, int> nameIndex)
    {
        foreach (List<Formula> formulas in (List<Formula>[])[definition.Adjustments, definition.Guides])
        {
            WriteNumber(data, (ulong)formulas.Count);
            foreach (Formula formula in formulas)
            {
                WriteNumber(data, (ulong)nameIndex[formula.Name]);
                data.Add((byte)formula.Operator);
                foreach (Operand operand in formula.Operands)
                {
                    WriteOperand(data, operand);
                }
            }
        }

        WriteNumber(data, (ulong)definition.Handles.Count);
        foreach (Handle handle in definition.Handles)
        {
            data.Add(handle.Polar ? (byte)1 : (byte)0);
            int mask = (handle.Reference1 is null ? 0 : 1) | (handle.Minimum1 is null ? 0 : 2) | (handle.Maximum1 is null ? 0 : 4)
                | (handle.Reference2 is null ? 0 : 8) | (handle.Minimum2 is null ? 0 : 16) | (handle.Maximum2 is null ? 0 : 32);
            data.Add((byte)mask);
            WriteOptional(data, handle.Reference1, handle.Minimum1, handle.Maximum1);
            WriteOptional(data, handle.Reference2, handle.Minimum2, handle.Maximum2);
            WriteOperand(data, handle.X);
            WriteOperand(data, handle.Y);
        }

        WriteNumber(data, (ulong)definition.Sites.Count);
        foreach (Site site in definition.Sites)
        {
            WriteOperand(data, site.Angle);
            WriteOperand(data, site.X);
            WriteOperand(data, site.Y);
        }

        data.Add(definition.TextRect is null ? (byte)0 : (byte)1);
        foreach (Operand operand in definition.TextRect ?? [])
        {
            WriteOperand(data, operand);
        }

        WriteNumber(data, (ulong)definition.Paths.Count);
        foreach (GeometryPath path in definition.Paths)
        {
            WriteNumber(data, (ulong)path.Width);
            WriteNumber(data, (ulong)path.Height);
            data.Add((byte)(path.Fill | (path.Stroke ? 8 : 0) | (path.ExtrusionOk ? 16 : 0)));
            WriteNumber(data, (ulong)path.Commands.Count);
            foreach (Command command in path.Commands)
            {
                data.Add((byte)command.Kind);
                foreach (Operand operand in command.Operands)
                {
                    WriteOperand(data, operand);
                }
            }
        }
    }

    private static void WriteOptional(List<byte> data, int? reference, Operand? minimum, Operand? maximum)
    {
        if (reference is int index)
        {
            WriteNumber(data, (ulong)index);
        }

        if (minimum is Operand min)
        {
            WriteOperand(data, min);
        }

        if (maximum is Operand max)
        {
            WriteOperand(data, max);
        }
    }

    private static void WriteOperand(List<byte> data, Operand operand)
    {
        ulong payload = operand.Kind == OperandKind.Literal ? (ulong)((operand.Value << 1) ^ (operand.Value >> 63)) : (ulong)operand.Value;
        WriteNumber(data, (payload << 2) | (ulong)operand.Kind);
    }

    private static void WriteNumber(List<byte> data, ulong value)
    {
        while (value >= 0x80)
        {
            data.Add((byte)(value | 0x80));
            value >>= 7;
        }

        data.Add((byte)value);
    }

    /// <summary>Decodes one definition; the reverse of <see cref="Encode"/>. Throws <see cref="InvalidDataException"/> on malformed bytes.</summary>
    public static GeometryDefinition Decode(string token, ReadOnlySpan<byte> bytes, IReadOnlyList<string> names)
    {
        var reader = new Reader(bytes.ToArray());
        var definition = new GeometryDefinition(token);
        foreach (List<Formula> formulas in (List<Formula>[])[definition.Adjustments, definition.Guides])
        {
            int count = reader.Count();
            for (int i = 0; i < count; i++)
            {
                string name = names[reader.Count()];
                int op = reader.Byte();
                if (op >= GeometryVocabulary.Operators.Length)
                {
                    throw new InvalidDataException($"{token}: operator {op} is out of range.");
                }

                var operands = new Operand[GeometryVocabulary.OperatorArity[op]];
                for (int j = 0; j < operands.Length; j++)
                {
                    operands[j] = reader.Operand();
                }

                formulas.Add(new Formula(name, op, operands));
            }
        }

        int handles = reader.Count();
        for (int i = 0; i < handles; i++)
        {
            bool polar = reader.Byte() == 1;
            int mask = reader.Byte();
            int? reference1 = (mask & 1) != 0 ? reader.Count() : null;
            Operand? minimum1 = (mask & 2) != 0 ? reader.Operand() : null;
            Operand? maximum1 = (mask & 4) != 0 ? reader.Operand() : null;
            int? reference2 = (mask & 8) != 0 ? reader.Count() : null;
            Operand? minimum2 = (mask & 16) != 0 ? reader.Operand() : null;
            Operand? maximum2 = (mask & 32) != 0 ? reader.Operand() : null;
            Operand x = reader.Operand();
            Operand y = reader.Operand();
            definition.Handles.Add(new Handle(polar, reference1, minimum1, maximum1, reference2, minimum2, maximum2, x, y));
        }

        int sites = reader.Count();
        for (int i = 0; i < sites; i++)
        {
            Operand angle = reader.Operand();
            Operand x = reader.Operand();
            Operand y = reader.Operand();
            definition.Sites.Add(new Site(angle, x, y));
        }

        if (reader.Byte() == 1)
        {
            definition.TextRect = [reader.Operand(), reader.Operand(), reader.Operand(), reader.Operand()];
        }

        int paths = reader.Count();
        for (int i = 0; i < paths; i++)
        {
            long width = (long)reader.Number();
            long height = (long)reader.Number();
            int flags = reader.Byte();
            var commands = new List<Command>();
            int count = reader.Count();
            for (int j = 0; j < count; j++)
            {
                int kind = reader.Byte();
                if (kind >= GeometryVocabulary.Commands.Length)
                {
                    throw new InvalidDataException($"{token}: command {kind} is out of range.");
                }

                var operands = new Operand[GeometryVocabulary.CommandOperands[kind]];
                for (int k = 0; k < operands.Length; k++)
                {
                    operands[k] = reader.Operand();
                }

                commands.Add(new Command(kind, operands));
            }

            definition.Paths.Add(new GeometryPath(width, height, flags & 7, (flags & 8) != 0, (flags & 16) != 0, commands));
        }

        if (!reader.AtEnd)
        {
            throw new InvalidDataException($"{token}: bytes follow the definition.");
        }

        return definition;
    }

    private sealed class Reader(byte[] bytes)
    {
        private int _position;

        public bool AtEnd => _position == bytes.Length;

        public int Byte()
        {
            if (_position >= bytes.Length)
            {
                throw new InvalidDataException("The definition ends early.");
            }

            return bytes[_position++];
        }

        public ulong Number()
        {
            ulong value = 0;
            for (int shift = 0; ; shift += 7)
            {
                if (shift > 63)
                {
                    throw new InvalidDataException("A number is too long.");
                }

                int b = Byte();
                value |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80)
                {
                    return value;
                }
            }
        }

        public int Count()
        {
            return checked((int)Number());
        }

        public Operand Operand()
        {
            ulong value = Number();
            var kind = (OperandKind)(value & 3);
            ulong payload = value >> 2;
            long number = kind == OperandKind.Literal ? (long)(payload >> 1) ^ -(long)(payload & 1) : (long)payload;
            return new Operand(kind, number);
        }
    }
}

/// <summary>Writes definitions as plain text, one item per line, so that a golden file shows what the tables hold.</summary>
internal static class DefinitionText
{
    public static string Describe(IEnumerable<GeometryDefinition> definitions)
    {
        var builder = new StringBuilder();
        foreach (GeometryDefinition definition in definitions)
        {
            Describe(builder, definition);
        }

        return builder.ToString();
    }

    private static void Describe(StringBuilder builder, GeometryDefinition definition)
    {
        builder.Append(definition.Token).Append('\n');
        foreach (Formula formula in definition.Adjustments)
        {
            builder.Append("  av ").Append(formula.Name).Append(" = ").Append(Formula(definition, formula)).Append('\n');
        }

        foreach (Formula formula in definition.Guides)
        {
            builder.Append("  gd ").Append(formula.Name).Append(" = ").Append(Formula(definition, formula)).Append('\n');
        }

        foreach (Handle handle in definition.Handles)
        {
            string[] labels = handle.Polar ? ["r", "ang"] : ["x", "y"];
            builder.Append(handle.Polar ? "  ahPolar" : "  ahXY");
            AppendLimit(builder, definition, labels[0], handle.Reference1, handle.Minimum1, handle.Maximum1);
            AppendLimit(builder, definition, labels[1], handle.Reference2, handle.Minimum2, handle.Maximum2);
            builder.Append(" pos ").Append(Name(definition, handle.X)).Append(' ').Append(Name(definition, handle.Y)).Append('\n');
        }

        foreach (Site site in definition.Sites)
        {
            builder.Append("  cxn ang ").Append(Name(definition, site.Angle)).Append(" pos ").Append(Name(definition, site.X)).Append(' ').Append(Name(definition, site.Y)).Append('\n');
        }

        if (definition.TextRect is Operand[] rect)
        {
            builder.Append("  rect ").AppendJoin(' ', rect.Select(o => Name(definition, o))).Append('\n');
        }

        foreach (GeometryPath path in definition.Paths)
        {
            builder.Append(CultureInfo.InvariantCulture, $"  path w {path.Width} h {path.Height} fill {GeometryVocabulary.FillModes[path.Fill]} stroke {(path.Stroke ? 1 : 0)} extrusionOk {(path.ExtrusionOk ? 1 : 0)}\n");
            foreach (Command command in path.Commands)
            {
                builder.Append("    ").Append(GeometryVocabulary.Commands[command.Kind]);
                foreach (Operand operand in command.Operands)
                {
                    builder.Append(' ').Append(Name(definition, operand));
                }

                builder.Append('\n');
            }
        }
    }

    private static void AppendLimit(StringBuilder builder, GeometryDefinition definition, string label, int? reference, Operand? minimum, Operand? maximum)
    {
        if (reference is int index)
        {
            builder.Append(" gdRef").Append(label).Append(' ').Append(definition.Adjustments[index].Name);
        }

        if (minimum is Operand min)
        {
            builder.Append(" min").Append(label).Append(' ').Append(Name(definition, min));
        }

        if (maximum is Operand max)
        {
            builder.Append(" max").Append(label).Append(' ').Append(Name(definition, max));
        }
    }

    private static string Formula(GeometryDefinition definition, Formula formula)
    {
        return GeometryVocabulary.Operators[formula.Operator] + string.Concat(formula.Operands.Select(o => " " + Name(definition, o)));
    }

    /// <summary>The text of an operand: a literal, or the name it refers to with a prefix for its kind (b: built-in, a: adjust, g: guide).</summary>
    private static string Name(GeometryDefinition definition, Operand operand)
    {
        return operand.Kind switch
        {
            OperandKind.Literal => operand.Value.ToString(CultureInfo.InvariantCulture),
            OperandKind.BuiltIn => "b:" + GeometryVocabulary.BuiltInGuides[operand.Value],
            OperandKind.Adjust => "a:" + definition.Adjustments[(int)operand.Value].Name,
            _ => "g:" + definition.Guides[(int)operand.Value].Name,
        };
    }
}
