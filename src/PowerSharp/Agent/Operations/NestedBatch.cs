// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>What an operation that holds other operations needs of the batch it is in.</summary>
/// <param name="Registry">The registry of the engine.</param>
/// <param name="VersionBefore">The version of the presentation before the batch.</param>
/// <param name="IsUntouched">Whether no operation before this one changed the presentation.</param>
internal sealed record BatchInfo(OperationRegistry Registry, long VersionBefore, bool IsUntouched);

/// <summary>Ends an operation that holds other operations with the errors of those; the engine undoes it and reports them. Their pointers begin at the outer operation.</summary>
internal sealed class NestedOperationException(IReadOnlyList<OpError> errors) : Exception("An operation inside of the operation failed.")
{
    /// <summary>Gets the errors, at least one.</summary>
    internal IReadOnlyList<OpError> Errors { get; } = errors;
}

/// <summary>
/// Applies operations inside of an operation, in the transaction of its batch: they pass the same schema, validators and appliers as in a batch of their own, and all of them apply or
/// none. What they created, changed and deleted is collected here, because one operation reports it once.
/// </summary>
internal sealed class NestedBatch(ApplyContext outer, OperationRegistry registry)
{
    private readonly List<ElementRef> _created = [];
    private readonly List<ElementRef> _changed = [];
    private readonly List<ElementRef> _deleted = [];

    /// <summary>Applies operations; when one fails, the presentation is as it was before the call.</summary>
    /// <param name="operations">The operations, whose aliases hold among them.</param>
    /// <param name="pointer">Where they are in the outer operation, for example <c>/log/2</c>.</param>
    /// <param name="what">What they are, for the texts of their warnings, for example <c>Entry 3</c>.</param>
    /// <returns>The errors; empty when all of them were applied.</returns>
    internal IReadOnlyList<OpError> TryApply(IReadOnlyList<DeckOperation> operations, string pointer, string what)
    {
        SchemaStageResult schema = SchemaStage.Validate(operations, registry);
        if (schema.Errors.Count > 0)
        {
            return [.. schema.Errors.Select(error => Below(OpError.From(error, null), pointer))];
        }

        DeckTransaction transaction = DeckTransaction.GetOpen(outer.Presentation)
            ?? throw new InvalidOperationException("Operations inside of an operation need the transaction of its batch.");
        Savepoint savepoint = transaction.CreateSavepoint("nested");
        var aliases = new BatchAliases();
        var applied = new List<ApplyContext>(operations.Count);
        for (int i = 0; i < operations.Count; i++)
        {
            outer.Scope.Cancellation.ThrowIfCancellationRequested();
            using var diagnostics = new OperationDiagnostics(cancellation: outer.Scope.Cancellation);
            IReadOnlyList<OpError> errors = Run(operations[i], i, aliases, diagnostics, transaction, applied);
            if (errors.Count > 0)
            {
                transaction.RollbackTo(savepoint);
                transaction.Release(savepoint);
                return [.. errors.Select(error => Below(error, pointer))];
            }

            foreach (OperationDiagnostic warning in diagnostics.ToList())
            {
                if (warning.Severity >= DiagnosticSeverity.Warning && warning.Code.StartsWith("PSA", StringComparison.Ordinal))
                {
                    outer.ReportWarning(warning.Code, pointer, what + ": " + warning.Message, warning.Ref, warning.Expected, warning.Found, warning.Hint);
                }
            }
        }

        transaction.Release(savepoint);
        foreach (ApplyContext context in applied)
        {
            _created.AddRange(context.Created);
            _changed.AddRange(context.Changed);
            _deleted.AddRange(context.Deleted);
        }

        return [];
    }

    /// <summary>Reports the elements in the outer operation: what was made and deleted again is left out, and what was made is not reported as changed.</summary>
    internal void Report()
    {
        var created = new HashSet<ElementRef>(_created);
        var deleted = new HashSet<ElementRef>(_deleted);
        foreach (ElementRef reference in _created.Where(reference => !deleted.Contains(reference)))
        {
            outer.ReportCreated(reference);
        }

        foreach (ElementRef reference in _changed.Where(reference => !created.Contains(reference) && !deleted.Contains(reference)))
        {
            outer.ReportChanged(reference);
        }

        foreach (ElementRef reference in _deleted.Where(reference => !created.Contains(reference)))
        {
            outer.ReportDeleted(reference);
        }
    }

    private static OpError Below(OpError error, string pointer)
    {
        return new OpError(
            error.Code, null, null, pointer + error.JsonPointer, error.Message, error.Target, error.Expected, error.Found, error.Hint, error.CorrelationId, error.Exception);
    }

    private IReadOnlyList<OpError> Run(DeckOperation operation, int index, BatchAliases aliases, OperationDiagnostics diagnostics, DeckTransaction transaction, List<ApplyContext> applied)
    {
        OperationDescriptor descriptor = registry.GetDescriptor(operation);
        var batch = new BatchInfo(registry, outer.Batch?.VersionBefore ?? outer.Presentation.Version, transaction.Changes.Count == 0);
        var validation = new ValidationContext(outer.Presentation, index, aliases, outer.Resolver, diagnostics)
        {
            Resources = outer.Resources,
            Layout = outer.Layout,
            IsAtomic = true,
            Sources = outer.Sources,
            Host = outer.Host,
            Batch = batch,
        };
        if (operation.As is { } alias && aliases.Declare(alias, index) is { } aliasError)
        {
            validation.Add(aliasError);
        }

        descriptor.Validate(operation, validation);
        if (validation.HasErrors)
        {
            return [.. validation.Errors.Select(static error => OpError.From(error, null))];
        }

        var context = new ApplyContext(outer.Presentation, index, aliases, outer.Resolver, diagnostics)
        {
            Recorder = outer.Recorder,
            IsDryRun = outer.IsDryRun,
            Layout = outer.Layout,
            Resources = outer.Resources,
            Sources = outer.Sources,
            Host = outer.Host,
            Batch = batch,
        };
        try
        {
            descriptor.Apply(operation, context);
        }
        catch (NestedOperationException exception)
        {
            return [.. exception.Errors.Select(error => error.Inside(index, null))];
        }

        if (operation.As is { } declared && aliases.IsDeclared(declared))
        {
            _ = aliases.Bind(declared, context);
        }

        applied.Add(context);
        return [];
    }
}
