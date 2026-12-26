// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

// The folder is Agent/Operations/Math, as the backlog names it; the namespace is Equations, because a namespace Math would hide System.Math from the other operations.
namespace PowerSharp.AgentInterface.Operations.Equations;

/// <summary>The operations on equations (spec 19 section 12.3).</summary>
internal sealed class MathOperationModule : IOperationModule
{
    private MathOperationModule()
    {
    }

    internal static MathOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new MathOperationModule());

    public string Name => "PowerSharp.Math";

    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<InsertMathOperation>(
            "insertMath", "Math", OperationFlags.None, MathOperationJsonContext.Default.InsertMathOperation,
            static () => Schema("insertMath"), InsertMathOperations.Validate, InsertMathOperations.Apply),
        new OperationDescriptor<SetMathOperation>(
            "setMath", "Math", OperationFlags.Idempotent, MathOperationJsonContext.Default.SetMathOperation,
            static () => Schema("setMath"), MathEditOperations.ValidateSet, MathEditOperations.ApplySet),
        new OperationDescriptor<DeleteMathOperation>(
            "deleteMath", "Math", OperationFlags.Destructive, MathOperationJsonContext.Default.DeleteMathOperation,
            static () => Schema("deleteMath"), MathEditOperations.ValidateDelete, MathEditOperations.ApplyDelete),
        new OperationDescriptor<SetMathFormatOperation>(
            "setMathFormat", "Math", OperationFlags.Idempotent, MathOperationJsonContext.Default.SetMathFormatOperation,
            static () => Schema("setMathFormat"), MathEditOperations.ValidateFormat, MathEditOperations.ApplyFormat),
        new OperationDescriptor<ConvertLatexTextOperation>(
            "convertLatexText", "Math", OperationFlags.Idempotent, MathOperationJsonContext.Default.ConvertLatexTextOperation,
            static () => Schema("convertLatexText"), MathConversionOperations.ValidateLatex, MathConversionOperations.ApplyLatex),
        new OperationDescriptor<ConvertMathToTextOperation>(
            "convertMathToText", "Math", OperationFlags.None, MathOperationJsonContext.Default.ConvertMathToTextOperation,
            static () => Schema("convertMathToText"), MathConversionOperations.ValidateText, MathConversionOperations.ApplyText),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? schema)
            ? JsonElement.Parse(schema)
            : throw new InvalidOperationException("The schema of the operation " + name + " is not embedded.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(InsertMathOperation))]
[JsonSerializable(typeof(SetMathOperation))]
[JsonSerializable(typeof(DeleteMathOperation))]
[JsonSerializable(typeof(SetMathFormatOperation))]
[JsonSerializable(typeof(ConvertLatexTextOperation))]
[JsonSerializable(typeof(ConvertMathToTextOperation))]
internal sealed partial class MathOperationJsonContext : JsonSerializerContext;

/// <summary>What the schemas of the operations say beyond their types.</summary>
internal static class MathSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        const string Latex = """{ "minLength": 1, "maxLength": 65536, "description": "LaTeX math without $ signs, such as \\frac{a}{b}. Give exactly one of latex, mathml, unicodeMath and omml." }""";
        const string MathML = """{ "minLength": 1, "maxLength": 1048576, "description": "A presentation MathML math element." }""";
        const string UnicodeMath = """{ "minLength": 1, "maxLength": 65536, "description": "The linear format of UnicodeMath, such as a/b." }""";
        const string Omml = """{ "minLength": 1, "maxLength": 1048576, "description": "An m:oMath or m:oMathPara element of Office Math; the prefixes m, a and w need no declaration." }""";
        const string Size = """{ "minimum": 1, "maximum": 4000, "description": "Points." }""";
        SchemaConstraint[] constraints =
        [
            new(typeof(InsertMathOperation), null, """{ "examples": [ { "op": "insertMath", "target": "slide:256/shape:2/text", "latex": "E = mc^2" }, { "op": "insertMath", "target": "slide:256/shape:2/text/para:0@7..7", "latex": "\\sqrt{2}" } ] }"""),
            new(typeof(InsertMathOperation), "target", """{ "description": "A para: ref with an empty range for an equation in the line, or a text, shape or cell ref for a paragraph of its own." }"""),
            new(typeof(InsertMathOperation), "paragraphIndex", """{ "minimum": 0, "description": "With a text, shape or cell ref: the place among the paragraphs; the end by default." }"""),
            new(typeof(InsertMathOperation), "latex", Latex),
            new(typeof(InsertMathOperation), "mathml", MathML),
            new(typeof(InsertMathOperation), "unicodeMath", UnicodeMath),
            new(typeof(InsertMathOperation), "omml", Omml),
            new(typeof(InsertMathOperation), "display", """{ "description": "Display math has its paragraph for itself; the default where the paragraph is new or empty." }"""),
            new(typeof(InsertMathOperation), "justification", """{ "description": "Only for display math; centerGroup by default." }"""),
            new(typeof(InsertMathOperation), "font", """{ "description": "A font for math; Cambria Math by default." }"""),
            new(typeof(InsertMathOperation), "size", Size),
            new(typeof(SetMathOperation), null, """{ "examples": [ { "op": "setMath", "target": "slide:256/shape:2/text/para:0/math:0", "latex": "E = \\gamma mc^2", "expectLatex": "E=mc^{2}" } ] }"""),
            new(typeof(SetMathOperation), "latex", Latex),
            new(typeof(SetMathOperation), "mathml", MathML),
            new(typeof(SetMathOperation), "unicodeMath", UnicodeMath),
            new(typeof(SetMathOperation), "omml", Omml),
            new(typeof(SetMathOperation), "expectLatex", """{ "description": "The whole latex of the equation in the view; another equation rejects the operation." }"""),
            new(typeof(DeleteMathOperation), null, """{ "examples": [ { "op": "deleteMath", "target": "slide:256/shape:2/text/para:0/math:0" } ] }"""),
            new(typeof(DeleteMathOperation), "targets", Targets("math: refs, with the indexes before the operation.")),
            new(typeof(SetMathFormatOperation), null, """{ "examples": [ { "op": "setMathFormat", "target": "slide:256", "size": 28, "color": "accent1" } ] }"""),
            new(typeof(SetMathFormatOperation), "targets", Targets("math: refs, or refs of paragraphs, texts, shapes, cells or slides for every equation in them.")),
            new(typeof(SetMathFormatOperation), "size", Size),
            new(typeof(SetMathFormatOperation), "justification", """{ "description": "Only for display math." }"""),
            new(typeof(ConvertLatexTextOperation), null, """{ "examples": [ { "op": "convertLatexText", "target": "slide:256" } ] }"""),
            new(typeof(ConvertLatexTextOperation), "targets", Targets("Scope refs; the slides and notes when both are left out.")),
            new(typeof(ConvertLatexTextOperation), "inline", """{ "description": "Whether $...$ becomes an equation in the line; true by default." }"""),
            new(typeof(ConvertLatexTextOperation), "display", """{ "description": "Whether $$...$$ becomes an equation in a paragraph of its own; true by default." }"""),
            new(typeof(ConvertMathToTextOperation), null, """{ "examples": [ { "op": "convertMathToText", "target": "slide:256/shape:2/text/para:0/math:0" } ] }"""),
            new(typeof(ConvertMathToTextOperation), "targets", Targets("math: refs or scope refs; the slides and notes when both are left out.")),
            new(typeof(ConvertMathToTextOperation), "format", """{ "enum": [ "unicodeMath", "latex", null ], "description": "unicodeMath by default; latex is written without $ signs." }"""),
        ];

        return SchemaConstraints.Create([.. core.Definitions], [.. core.Constraints, .. constraints]);
    }

    private static string Targets(string description)
    {
        return "{ \"minItems\": 1, \"maxItems\": 1000, \"description\": \"" + description + "\" }";
    }
}
