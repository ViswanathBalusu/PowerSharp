// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.OperationKit;

/// <summary>Adds a label (a text shape) to a slide and reports it as created.</summary>
internal sealed record AddLabelOperation() : DeckOperation("addLabel")
{
    /// <summary>Gets the ref of the slide.</summary>
    public string Slide { get; init; } = string.Empty;

    /// <summary>Gets the name of the new label, 1 to 20 characters.</summary>
    public string Name { get; init; } = "Label";
}

/// <summary>Renames a label.</summary>
internal sealed record RenameLabelOperation() : DeckOperation("renameLabel")
{
    /// <summary>Gets the ref of the label.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets the new name, 1 to 20 characters.</summary>
    public string Name { get; init; } = string.Empty;
}

/// <summary>Moves a label to another position in the z-order of its slide.</summary>
internal sealed record MoveLabelOperation() : DeckOperation("moveLabel")
{
    /// <summary>Gets the ref of the label.</summary>
    public string Target { get; init; } = string.Empty;

    /// <summary>Gets the new zero-based position among the shapes of the slide.</summary>
    public int Index { get; init; }
}

/// <summary>Deletes a label and reports its ref as deleted.</summary>
internal sealed record DeleteLabelOperation() : DeckOperation("deleteLabel")
{
    /// <summary>Gets the ref of the label.</summary>
    public string Target { get; init; } = string.Empty;
}

/// <summary>Renames its target and then throws, to show that the engine undoes what an applier did before it failed.</summary>
internal sealed record BreakLabelOperation() : DeckOperation("breakLabel")
{
    /// <summary>Gets the ref of the label.</summary>
    public string Target { get; init; } = string.Empty;
}

/// <summary>
/// The fake module that the tests of the operation kit (T38.03.08) run against: it shows what an area module contributes, which cases the
/// kit asserts for it, and in the tests of <see cref="OperationTestKitTests"/> the lines each case takes.
/// </summary>
/// <remarks>
/// The operations stand for the usual kinds: a creating one (<c>addLabel</c>), an editing one that checks the kind of its target
/// (<c>renameLabel</c>), one with a range check (<c>moveLabel</c>), a destructive one (<c>deleteLabel</c>) and one whose applier fails
/// (<c>breakLabel</c>).
/// </remarks>
internal sealed class LabelModule : IOperationModule
{
    private const string Common = "\"op\": { \"type\": \"string\" }, \"id\": { \"type\": \"string\" }, \"as\": { \"type\": \"string\" }";
    private const string NameSchema = "\"name\": { \"type\": \"string\", \"minLength\": 1, \"maxLength\": 20 }";
    private const string TargetSchema = "\"target\": { \"type\": \"string\" }";

    private static readonly OperationDescriptor[] s_operations =
    [
        new OperationDescriptor<AddLabelOperation>(
            "addLabel",
            "Labels",
            OperationFlags.None,
            LabelJsonContext.Default.AddLabelOperation,
            static () => Schema("\"slide\": { \"type\": \"string\" }, " + NameSchema, "slide"),
            static (operation, context) => context.TryResolveTarget(operation.Slide, "/slide", out Slide? _),
            static (operation, context) =>
            {
                Slide slide = context.ResolveTarget<Slide>(operation.Slide);
                var label = new TextShape();
                slide.Shapes.Shapes.Add(label);
                label.Name = operation.Name;
                context.ReportCreated(ElementRef.Of(label));
            }),
        new OperationDescriptor<RenameLabelOperation>(
            "renameLabel",
            "Labels",
            OperationFlags.Idempotent,
            LabelJsonContext.Default.RenameLabelOperation,
            static () => Schema(TargetSchema + ", " + NameSchema, "target", "name"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                Shape label = context.ResolveTarget<Shape>(operation.Target);
                label.Name = operation.Name;
                context.ReportChanged(ElementRef.Of(label));
            }),
        new OperationDescriptor<MoveLabelOperation>(
            "moveLabel",
            "Labels",
            OperationFlags.Idempotent,
            LabelJsonContext.Default.MoveLabelOperation,
            static () => Schema(TargetSchema + ", \"index\": { \"type\": \"integer\" }", "target", "index"),
            static (operation, context) =>
            {
                if (context.TryResolveTarget(operation.Target, "/target", out Shape? label))
                {
                    _ = context.CheckIndex(operation.Index, label.Tree!.Shapes.Count, false, "/index");
                }
            },
            static (operation, context) =>
            {
                Shape label = context.ResolveTarget<Shape>(operation.Target);
                ShapeCollection shapes = label.Tree!.Shapes;
                int from = 0;
                while (!ReferenceEquals(shapes[from], label))
                {
                    from++;
                }

                shapes.Move(from, operation.Index);
                context.ReportChanged(ElementRef.Of(label));
            }),
        new OperationDescriptor<DeleteLabelOperation>(
            "deleteLabel",
            "Labels",
            OperationFlags.Destructive,
            LabelJsonContext.Default.DeleteLabelOperation,
            static () => Schema(TargetSchema, "target"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                Shape label = context.ResolveTarget<Shape>(operation.Target);
                var reference = ElementRef.Of(label);
                _ = label.Tree!.Shapes.Remove(label);
                context.ReportDeleted(reference);
            }),
        new OperationDescriptor<BreakLabelOperation>(
            "breakLabel",
            "Labels",
            OperationFlags.None,
            LabelJsonContext.Default.BreakLabelOperation,
            static () => Schema(TargetSchema, "target"),
            static (operation, context) => context.TryResolveTarget(operation.Target, "/target", out Shape? _),
            static (operation, context) =>
            {
                context.ResolveTarget<Shape>(operation.Target).Name = "half done";
                throw new InvalidOperationException("the applier failed");
            }),
    ];

    /// <inheritdoc/>
    public string Name => "PowerSharp.Tests.Labels";

    /// <inheritdoc/>
    public IReadOnlyList<OperationDescriptor> Operations => s_operations;

    private static JsonElement Schema(string properties, params string[] required)
    {
        string requiredList = string.Concat(required.Select(static name => ", \"" + name + "\""));
        return JsonElement.Parse(
            "{ \"type\": \"object\", \"additionalProperties\": false, \"required\": [\"op\"" + requiredList + "], \"properties\": { " + Common + ", " + properties + " } }");
    }
}

/// <summary>A presentation with one slide and two labels, "First" and "Second", built the same way every time (the same ID seed).</summary>
internal sealed class LabelDeck : IDisposable
{
    private LabelDeck(Presentation presentation, Slide slide, TextShape first, TextShape second)
    {
        Presentation = presentation;
        Slide = slide;
        First = first;
        Second = second;
    }

    /// <summary>Gets the presentation.</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the slide.</summary>
    public Slide Slide { get; }

    /// <summary>Gets the first label.</summary>
    public TextShape First { get; }

    /// <summary>Gets the second label.</summary>
    public TextShape Second { get; }

    /// <summary>Gets the ref of the slide.</summary>
    public string SlideRef => "slide:" + Id(Slide.Id);

    /// <summary>Gets the ref of the first label.</summary>
    public string FirstRef => SlideRef + "/shape:" + Id(First.Id);

    /// <summary>Gets the ref of the second label.</summary>
    public string SecondRef => SlideRef + "/shape:" + Id(Second.Id);

    /// <summary>Gets the ref of a label that does not exist.</summary>
    public string MissingRef => SlideRef + "/shape:4000";

    /// <summary>Creates the deck.</summary>
    /// <returns>The deck, which the caller disposes.</returns>
    public static LabelDeck Create()
    {
        Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        TextShape first = AddTextShape(slide, "First");
        TextShape second = AddTextShape(slide, "Second");

        // The comment collection is created on first read, and removing a shape reads it (comment anchors), as the rollback of an added shape
        // does; create it now so that the state dumps compare content.
        _ = slide.Comments;
        return new LabelDeck(presentation, slide, first, second);
    }

    /// <summary>Creates a presentation for <see cref="OperationTestKit.DryRunEqualsRealRun(Func{Presentation}, DeckOperation[])"/>.</summary>
    /// <returns>The presentation.</returns>
    public static Presentation CreatePresentation()
    {
        return Create().Presentation;
    }

    /// <summary>Gets the label with a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The shape.</returns>
    public Shape LabelNamed(string name)
    {
        return Slide.Shapes.Shapes.Single(shape => shape.Name == name);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Presentation.Dispose();
    }
}

/// <summary>The source-generated context of the label operations.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AddLabelOperation))]
[JsonSerializable(typeof(RenameLabelOperation))]
[JsonSerializable(typeof(MoveLabelOperation))]
[JsonSerializable(typeof(DeleteLabelOperation))]
[JsonSerializable(typeof(BreakLabelOperation))]
internal sealed partial class LabelJsonContext : JsonSerializerContext;
