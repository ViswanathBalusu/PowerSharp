// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding.Expressions;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>
/// Binds a deck to data. It is the applier of <c>bindTemplate</c>, so it always runs inside of a transaction of the operations engine, which undoes everything when it throws (FR-ENH-053).
/// </summary>
internal static class TemplateBinder
{
    /// <summary>Binds the deck.</summary>
    /// <param name="presentation">The deck, which is changed.</param>
    /// <param name="data">The data, an object or an array.</param>
    /// <param name="options">The options.</param>
    /// <param name="changing">Hears of each slide and shape of the deck before it changes or goes away, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the binding.</param>
    /// <returns>What was done.</returns>
    /// <exception cref="NestedOperationException">The binding failed. The deck can be changed in part, and the transaction must be rolled back.</exception>
    public static BindingReport Bind(Presentation presentation, JsonElement data, BindOptions options, Action<ModelNode>? changing, CancellationToken cancellationToken)
    {
        var session = new BindingSession(options, cancellationToken) { Changing = changing };
        var slides = new SlideRepeater(presentation, session);
        try
        {
            CheckSchema(data, options.Schema, session);
            session.ThrowIfFailed();
            slides.BindAll(BindingScope.CreateRoot(data));
            session.ThrowIfFailed();
        }
        catch (BindingLimitException exception)
        {
            throw session.Stop(exception);
        }

        var created = new HashSet<Slide>(slides.Created);
        Shape[] changed = [.. session.ChangedShapes.Where(static shape => shape.Tree is not null)];
        List<ElementRef> overflowed = [];
        if (options.Layout.TextFit is { } service)
        {
            foreach (Shape shape in changed)
            {
                if (shape is AutoShape { TextBody: not null, Tree.Parent: Slide } && service.Measure(shape, cancellationToken).Overflows)
                {
                    overflowed.Add(ElementRef.Of(shape));
                }
            }
        }

        return new BindingReport(
            [.. slides.Created.Select(static slide => ElementRef.Of(slide))],
            slides.Removed,
            [.. changed.Where(shape => PageOf(shape) is not { } page || !created.Contains(page)).Select(static shape => ElementRef.Of(shape))],
            session.RemovedShapes,
            session.Unresolved,
            overflowed,
            options.Layout.TextFit is not null);
    }

    /// <summary>Reports the first error to the diagnostics of the deck and throws all of them (FR-DIA-112).</summary>
    /// <param name="presentation">The template.</param>
    /// <param name="errors">The errors, at least one.</param>
    /// <exception cref="BindingException">Always.</exception>
    [DoesNotReturn]
    public static void Fail(Presentation presentation, IReadOnlyList<OpError> errors)
    {
        var exception = new BindingException(errors);
        DiagnosticsReporter reporter = presentation.EditDiagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null);
        reporter.ReportAndThrow(
            new Diagnostic
            {
                Code = exception.Code,
                Severity = DiagnosticSeverity.Error,
                Category = errors[0].Code == EnhancementCodes.GenerationBoundExceeded ? DiagnosticCategory.Limits : DiagnosticCategory.UnexpectedContent,
                Message = exception.Message,
                ElementRef = errors[0].Target?.ToString(),
            },
            exception);
    }

    /// <summary>Looks for a text or a name with half of a surrogate pair, which JSON can write as an escape and no other text can hold.</summary>
    /// <param name="json">The data or the schema.</param>
    /// <param name="pointer">Where it is in the operation.</param>
    /// <returns>The error, or <see langword="null"/>.</returns>
    public static OpError? FindBrokenText(JsonElement json, string pointer)
    {
        try
        {
            using var writer = new Utf8JsonWriter(Stream.Null);
            json.WriteTo(writer);
            return null;
        }
        catch (InvalidOperationException)
        {
            return new OpError(EnhancementCodes.UnresolvedBindingPath, null, null, pointer, "A text of the JSON has half of a surrogate pair.", null, ["texts of whole characters"], null, null);
        }
    }

    /// <summary>Copies a deck by saving and reading it, so that nothing of the copy belongs to the template. The copy of an encrypted deck has its password and is encrypted when it is saved.</summary>
    /// <param name="template">The deck. It does not change.</param>
    /// <returns>The copy.</returns>
    public static Presentation Copy(Presentation template)
    {
        return InMemoryCopy.Of(template);
    }

    private static Slide? PageOf(Shape shape)
    {
        return shape.Tree?.Parent switch
        {
            Slide slide => slide,
            NotesSlide notes => notes.Slide,
            _ => null,
        };
    }

    private static void CheckSchema(JsonElement data, JsonElement? schema, BindingSession session)
    {
        if (schema is not { } given)
        {
            return;
        }

        JsonSchemaValidator validator;
        try
        {
            validator = JsonSchemaValidator.Create(given);
        }
        catch (ArgumentException exception)
        {
            session.Fail("The schema of the data cannot be used: " + MessageText.Sanitize(exception.Message), ["a schema as extractBindingSchema gives it"]);
            return;
        }

        foreach (JsonSchemaViolation violation in validator.Validate(data).Violations)
        {
            session.Fail(
                "The data does not follow the schema at '" + MessageText.Sanitize(violation.InstancePointer) + "': " + violation.Message,
                hint: "Give data that follows the schema. A path that it requires must have a value.");
        }
    }
}
