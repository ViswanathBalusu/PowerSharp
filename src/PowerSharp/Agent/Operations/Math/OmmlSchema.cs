// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>
/// The element structure of Office Math (ECMA-376-1 section 22.1 and its schema <c>shared-math.xsd</c>): which children an element has, in which order. The reader of the
/// library takes files that are not quite right; what an agent writes is checked first, so that it hears of its first mistake. The values are left to the reader.
/// </summary>
internal static class OmmlSchema
{
    private const string Structures = "MATH";

    private const string ArgumentModel = "argPr? MATH* ctrlPr?";

    // The children in their order: ? is optional, * any number, + one or more, and MATH a run or a structure.
    private static readonly FrozenDictionary<string, Particle[]> s_models = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["oMathPara"] = "oMathParaPr? oMath+",
        ["oMathParaPr"] = "jc?",
        ["oMath"] = "MATH*",
        ["e"] = ArgumentModel,
        ["num"] = ArgumentModel,
        ["den"] = ArgumentModel,
        ["fName"] = ArgumentModel,
        ["lim"] = ArgumentModel,
        ["sub"] = ArgumentModel,
        ["sup"] = ArgumentModel,
        ["deg"] = ArgumentModel,
        ["argPr"] = "argSz?",
        ["r"] = "rPr? t*",
        ["rPr"] = "lit? nor? scr? sty? brk? aln?",
        ["acc"] = "accPr? e",
        ["accPr"] = "chr? ctrlPr?",
        ["bar"] = "barPr? e",
        ["barPr"] = "pos? ctrlPr?",
        ["box"] = "boxPr? e",
        ["boxPr"] = "opEmu? noBreak? diff? brk? aln? ctrlPr?",
        ["borderBox"] = "borderBoxPr? e",
        ["borderBoxPr"] = "hideTop? hideBot? hideLeft? hideRight? strikeH? strikeV? strikeBLTR? strikeTLBR? ctrlPr?",
        ["d"] = "dPr? e+",
        ["dPr"] = "begChr? sepChr? endChr? grow? shp? ctrlPr?",
        ["eqArr"] = "eqArrPr? e+",
        ["eqArrPr"] = "baseJc? maxDist? objDist? rSpRule? rSp? ctrlPr?",
        ["f"] = "fPr? num den",
        ["fPr"] = "type? ctrlPr?",
        ["func"] = "funcPr? fName e",
        ["funcPr"] = "ctrlPr?",
        ["groupChr"] = "groupChrPr? e",
        ["groupChrPr"] = "chr? pos? vertJc? ctrlPr?",
        ["limLow"] = "limLowPr? e lim",
        ["limLowPr"] = "ctrlPr?",
        ["limUpp"] = "limUppPr? e lim",
        ["limUppPr"] = "ctrlPr?",
        ["m"] = "mPr? mr+",
        ["mPr"] = "baseJc? plcHide? rSpRule? cGpRule? rSp? cSp? cGp? mcs? ctrlPr?",
        ["mcs"] = "mc+",
        ["mc"] = "mcPr?",
        ["mcPr"] = "count? mcJc?",
        ["mr"] = "e+",
        ["nary"] = "naryPr? sub sup e",
        ["naryPr"] = "chr? limLoc? grow? subHide? supHide? ctrlPr?",
        ["phant"] = "phantPr? e",
        ["phantPr"] = "show? zeroWid? zeroAsc? zeroDesc? transp? ctrlPr?",
        ["rad"] = "radPr? deg e",
        ["radPr"] = "degHide? ctrlPr?",
        ["sPre"] = "sPrePr? sub sup e",
        ["sPrePr"] = "ctrlPr?",
        ["sSub"] = "sSubPr? e sub",
        ["sSubPr"] = "ctrlPr?",
        ["sSubSup"] = "sSubSupPr? e sub sup",
        ["sSubSupPr"] = "alnScr? ctrlPr?",
        ["sSup"] = "sSupPr? e sup",
        ["sSupPr"] = "ctrlPr?",
    }.ToFrozenDictionary(static model => model.Key, static model => Array.ConvertAll(model.Value.Split(' '), Particle.Parse), StringComparer.Ordinal);

    private static readonly FrozenSet<string> s_structures = FrozenSet.ToFrozenSet(
        ["r", "acc", "bar", "box", "borderBox", "d", "eqArr", "f", "func", "groupChr", "limLow", "limUpp", "m", "nary", "phant", "rad", "sPre", "sSub", "sSubSup", "sSup"], StringComparer.Ordinal);

    private static readonly XmlReaderSettings s_settings = new()
    {
        ConformanceLevel = ConformanceLevel.Document,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>Finds the first place where an equation breaks the schema.</summary>
    /// <param name="xml">A document whose root is the equation.</param>
    /// <returns>What is wrong and what is allowed there, or <see langword="null"/>.</returns>
    public static (string Detail, string? Expected)? FindError(string xml)
    {
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, s_settings);
        var open = new Stack<Frame>();
        try
        {
            while (reader.Read())
            {
                (string, string?)? error = reader.NodeType switch
                {
                    XmlNodeType.Element => Enter(reader, open),
                    XmlNodeType.EndElement => open.Pop().Close(reader),
                    XmlNodeType.Text or XmlNodeType.CDATA when open.Peek().Name != "t" => At(reader, "text stands in " + Name(open.Peek().Name) + ".", "text only in m:t"),
                    _ => null,
                };
                if (error is not null)
                {
                    return error;
                }
            }
        }
        catch (XmlException exception)
        {
            return ("The XML is not well formed: " + MessageText.Truncate(exception.Message), "well-formed XML without a document type declaration");
        }

        return null;
    }

    private static (string, string?)? Enter(XmlReader reader, Stack<Frame> open)
    {
        string name = reader.LocalName;
        if (open.Count == 0)
        {
            if (!IsMath(reader) || name is not ("oMath" or "oMathPara"))
            {
                return At(reader, "the root is " + MessageText.Sanitize(reader.Name) + ".", "m:oMath or m:oMathPara in the namespace " + MathReader.MathNamespace);
            }
        }
        else if (!IsMath(reader))
        {
            // The run properties of DrawingML or WordprocessingML in a run and in the properties of a structure. Their content is not math.
            if (open.Peek().Name is not ("r" or "ctrlPr") || name is not ("rPr" or "ins" or "del"))
            {
                return At(reader, MessageText.Sanitize(reader.Name) + " is not allowed in " + Name(open.Peek().Name) + ".", open.Peek().Allowed());
            }

            // This leaves the reader on the end of the element.
            using XmlReader content = reader.ReadSubtree();
            while (content.Read())
            {
            }

            return null;
        }
        else if (open.Peek().Take(name) is { } expected)
        {
            return At(reader, "m:" + MessageText.Sanitize(name) + " is not allowed at this place in " + Name(open.Peek().Name) + ".", expected);
        }

        var frame = new Frame(name, s_models.GetValueOrDefault(name) ?? []);
        if (reader.IsEmptyElement)
        {
            return frame.Close(reader);
        }

        open.Push(frame);
        return null;
    }

    private static bool IsMath(XmlReader reader)
    {
        return reader.NamespaceURI is MathReader.MathNamespace or MathReader.StrictMathNamespace;
    }

    private static string Name(string name)
    {
        return "m:" + name;
    }

    private static (string Detail, string? Expected)? At(XmlReader reader, string detail, string? expected)
    {
        var place = (IXmlLineInfo)reader;
        return (TextOperationErrors.Say($"Line {place.LineNumber}, column {place.LinePosition}: {detail}"), expected);
    }

    private readonly record struct Particle(string Name, bool IsRequired, bool IsRepeated)
    {
        public static Particle Parse(string text)
        {
            char last = text[^1];
            return new Particle(last is '?' or '*' or '+' ? text[..^1] : text, last is not ('?' or '*'), last is '*' or '+');
        }

        public bool Matches(string name)
        {
            return Name == Structures ? s_structures.Contains(name) : Name == name;
        }

        public override string ToString()
        {
            return Name == Structures ? "a run or a structure such as m:r or m:f" : "m:" + Name;
        }
    }

    private sealed class Frame(string name, Particle[] model)
    {
        private int _at;
        private bool _isTaken;

        public string Name { get; } = name;

        /// <summary>Takes the next child, or returns what was expected in its place.</summary>
        public string? Take(string child)
        {
            string allowed = Allowed();
            while (_at < model.Length)
            {
                Particle particle = model[_at];
                if (particle.Matches(child) && (particle.IsRepeated || !_isTaken))
                {
                    _isTaken = true;
                    return null;
                }

                if (particle.IsRequired && !_isTaken)
                {
                    break;
                }

                _at++;
                _isTaken = false;
            }

            return allowed;
        }

        public (string, string?)? Close(XmlReader reader)
        {
            for (int i = _at; i < model.Length; i++)
            {
                if (model[i].IsRequired && !(i == _at && _isTaken))
                {
                    return At(reader, "m:" + Name + " has no " + model[i] + ".", model[i].ToString());
                }
            }

            return null;
        }

        // What can come next: up to the first particle that has to.
        public string Allowed()
        {
            var names = new List<string>();
            for (int i = _at; i < model.Length; i++)
            {
                bool isTaken = i == _at && _isTaken;
                if (!isTaken || model[i].IsRepeated)
                {
                    names.Add(model[i].ToString());
                }

                if (model[i].IsRequired && !isTaken)
                {
                    break;
                }
            }

            return names.Count == 0 ? "no further element" : string.Join(", ", names);
        }
    }
}
