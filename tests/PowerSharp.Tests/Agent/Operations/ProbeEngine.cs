// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>An operation whose validator and applier each test supplies.</summary>
internal sealed record ProbeOperation() : DeckOperation("probe")
{
    /// <summary>Gets the ref of the shape or text it works on.</summary>
    public string? Target { get; init; }

    /// <summary>Gets a number that the delegates of the test interpret.</summary>
    public int N { get; init; }

    /// <summary>Gets the text guard.</summary>
    public string? ExpectText { get; init; }

    /// <summary>Gets the value guard.</summary>
    public GuardValue? ExpectValue { get; init; }
}

/// <summary>An engine with <see cref="ProbeOperation"/> as its only operation, and the deck and helpers of its tests.</summary>
internal static class ProbeEngine
{
    /// <summary>PS0420 as the package writers declare it.</summary>
    internal static readonly DiagnosticDescriptor Clamped = new(
        DiagnosticCode.Parse("PS0420"),
        "ValueClampedOnWrite",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.MinorFormattingLoss,
        CompositeFormatTemplate.Parse("A writer clamped a model value to its schema range."),
        "ps0420");

    /// <summary>Creates an engine.</summary>
    internal static OperationEngine Create(
        Action<ProbeOperation, ApplyContext> apply,
        Action<ProbeOperation, ValidationContext>? validate = null,
        DeckLinter? linter = null)
    {
        return new OperationEngine(new OperationRegistryBuilder().Add(new Module(apply, validate ?? (static (_, _) => { }))).Build(), null, linter);
    }

    /// <summary>Creates a deck with slides that each have one text shape "S".</summary>
    internal static Presentation Deck(int slides = 1)
    {
        Presentation presentation = NewPresentation();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = AddSlide(presentation);
            _ = AddTextShape(slide, "S");

            // Created on first read, which a rollback does; create it now so that model dumps compare content.
            _ = slide.Comments;
        }

        return presentation;
    }

    /// <summary>Returns the canonical ref of the shape of a slide.</summary>
    internal static string ShapeRef(Presentation presentation, int slide = 0)
    {
        return ElementRef.Of(ShapeOf(presentation, slide)).ToString();
    }

    /// <summary>Returns the first shape of a slide.</summary>
    internal static TextShape ShapeOf(Presentation presentation, int slide = 0)
    {
        return (TextShape)presentation.Slides[slide].Shapes.Shapes[0];
    }

    /// <summary>Renames the target to "n" and the number of the operation.</summary>
    internal static void Rename(ProbeOperation operation, ApplyContext context)
    {
        Shape shape = context.ResolveTarget<Shape>(operation.Target!);
        shape.Name = "n" + Id((uint)operation.N);
        context.ReportChanged(ElementRef.Of(shape));
    }

    /// <summary>Returns the statuses of the operations.</summary>
    internal static string Statuses(ApplyResult result)
    {
        return string.Join(",", result.Operations.Select(static o => o.Status));
    }

    private sealed class Module(Action<ProbeOperation, ApplyContext> apply, Action<ProbeOperation, ValidationContext> validate) : IOperationModule
    {
        public string Name => "PowerSharp.Tests.Probe";

        public IReadOnlyList<OperationDescriptor> Operations { get; } =
        [
            new OperationDescriptor<ProbeOperation>(
                "probe",
                "Shapes",
                OperationFlags.None,
                ProbeJsonContext.Default.ProbeOperation,
                static () => JsonElement.Parse("""
                    { "type": "object", "additionalProperties": false, "required": ["op"], "properties": {
                      "op": { "type": "string" }, "id": { "type": "string" }, "as": { "type": "string" }, "target": { "type": ["string", "null"] },
                      "n": { "type": "integer" }, "expectText": { "type": ["string", "null"] },
                      "expectValue": { "type": ["number", "string", "boolean", "null"] } } }
                    """),
                (operation, context) => validate(operation, context),
                (operation, context) => apply(operation, context)),
        ];
    }
}

/// <summary>The source-generated context of the probe operation.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ProbeOperation))]
internal sealed partial class ProbeJsonContext : JsonSerializerContext;
