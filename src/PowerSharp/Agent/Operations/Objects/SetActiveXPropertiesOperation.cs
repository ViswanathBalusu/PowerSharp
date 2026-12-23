// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Objects;

namespace PowerSharp.AgentInterface.Operations.Objects;

/// <summary><c>setActiveXProperties</c>: sets properties of a property-bag control (spec 15 section 12.3). Nothing is run.</summary>
public sealed record SetActiveXPropertiesOperation() : DeckOperation("setActiveXProperties")
{
    /// <summary>Gets the control, such as <c>slide:256/control:1</c>.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the new values by property name; a null value removes the property.</summary>
    public required IReadOnlyDictionary<string, string?> Properties { get; init; }
}

internal static class SetActiveXPropertiesOperations
{
    internal static void Validate(SetActiveXPropertiesOperation operation, ValidationContext context)
    {
        if (!context.TryResolveTarget(operation.Target, "/target", out object? node))
        {
            return;
        }

        if (node is not ActiveXControl control)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.WrongKind, "/target", "Give the ref of an ActiveX control.", operation.Target, ["an ActiveX control"], node.GetType().Name);
            return;
        }

        if (control.Persistence != ActiveXPersistence.PropertyBag)
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.ActiveXNotEditable, "/target", "The control has " + control.Persistence + " persistence; only property-bag controls can be edited.", operation.Target, ["property bag"], control.Persistence.ToString());
            return;
        }

        string[] known = [.. control.Properties.Where(static property => !property.IsReadOnly).Select(static property => property.Name)];
        foreach (string name in operation.Properties.Keys.Where(name => !known.Contains(name, StringComparer.Ordinal)).Order(StringComparer.Ordinal))
        {
            ObjectOperationSupport.Report(context, ObjectOperationSupport.ActiveXNotEditable, "/properties", "The control has no editable property of that name.", operation.Target, known, MessageText.Sanitize(name));
        }
    }

    internal static void Apply(SetActiveXPropertiesOperation operation, ApplyContext context)
    {
        ActiveXControl control = context.ResolveTarget<ActiveXControl>(operation.Target);
        foreach ((string name, string? value) in operation.Properties.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            control.SetProperty(name, value);
        }

        context.ReportChanged(ElementRef.Of(control));
    }
}
