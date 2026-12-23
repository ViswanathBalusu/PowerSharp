// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Document;

/// <summary>Decides which optional content is visible (ISO 32000-2 section 8.11, spec 31 FR-IMP-106).</summary>
/// <remarks>
/// <para>
/// The state of a group comes from the default configuration: <c>/BaseState</c> (<c>Unchanged</c> is <c>ON</c>, because nothing came before), then <c>/ON</c> and
/// <c>/OFF</c>, then the usage applications (<c>/AS</c>) of the event <c>View</c>, of whose categories <c>View</c> is applied. A group whose
/// <c>/Intent</c> the configuration does not use is visible.
/// </para>
/// <para>
/// A membership dictionary is visible by its expression <c>/VE</c> when it has a valid one, otherwise by its policy <c>/P</c> over <c>/OCGs</c>. Expressions
/// are limited in depth and in the number of operands that are evaluated for one dictionary, because shared indirect operands could multiply; one beyond a limit
/// or malformed is ignored with PS3104.
/// </para>
/// </remarks>
internal sealed class OptionalContent
{
    private const int MaxExpressionDepth = 32;
    private const int MaxExpressionOperands = 10_000;

    private readonly PdfObjectStore _store;
    private readonly bool _baseVisible;
    private readonly HashSet<PdfReference> _on = [];
    private readonly HashSet<PdfReference> _off = [];
    private readonly Dictionary<PdfReference, bool> _known = [];
    private readonly PdfObject _intent;
    private readonly bool _exists;

    private OptionalContent(PdfObjectStore store, PdfDictionary? properties)
    {
        _store = store;
        _exists = properties is not null;
        PdfDictionary configuration = store.Resolve(properties?.Get("D"u8)).AsDictionary() ?? PdfDictionary.Empty;
        _baseVisible = store.Resolve(configuration.Get("BaseState"u8)).AsName() is not { } state || !state.Equals("OFF"u8);
        _intent = store.Resolve(configuration.Get("Intent"u8));
        AddGroups(configuration.Get("ON"u8), _on);
        AddGroups(configuration.Get("OFF"u8), _off);
        ApplyUsage(configuration);
    }

    /// <summary>Reads the optional content of a document.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="catalog">The catalog.</param>
    /// <returns>The optional content; without <c>/OCProperties</c> everything is visible.</returns>
    public static OptionalContent Read(PdfObjectStore store, PdfDictionary catalog)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(catalog);
        return new OptionalContent(store, store.Resolve(catalog.Get("OCProperties"u8)).AsDictionary());
    }

    /// <summary>Tells whether content is visible.</summary>
    /// <param name="membership">The value of an <c>/OC</c> entry or property: a group or a membership dictionary.</param>
    /// <returns><see langword="true"/> when it is visible, also when the value is neither of the two.</returns>
    public bool IsVisible(PdfObject? membership)
    {
        if (!_exists || membership is null)
        {
            return true;
        }

        if (membership is PdfReference reference)
        {
            if (!_known.TryGetValue(reference, out bool visible))
            {
                visible = Evaluate(membership);
                _known[reference] = visible;
            }

            return visible;
        }

        return Evaluate(membership);
    }

    /// <summary>Reports content that is not imported because it is hidden (PS3116).</summary>
    public void ReportHidden()
    {
        _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfOptionalContentHidden);
    }

    private bool Evaluate(PdfObject membership)
    {
        if (_store.Resolve(membership) is not PdfDictionary dictionary)
        {
            return true;
        }

        if (_store.Resolve(dictionary.Get("Type"u8)).AsName() is not { } type || !type.Equals("OCMD"u8))
        {
            return membership is not PdfReference group || GroupState(group);
        }

        PdfObject expression = _store.Resolve(dictionary.Get("VE"u8));
        if (!expression.IsNull)
        {
            int operands = MaxExpressionOperands;
            if (EvaluateExpression(expression, 0, ref operands) is { } visible)
            {
                return visible;
            }

            _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return EvaluatePolicy(dictionary);
    }

    private bool EvaluatePolicy(PdfDictionary dictionary)
    {
        // Groups that are null or deleted have no effect; without any the content is visible (table 97).
        int on = 0;
        int off = 0;
        PdfObject? entry = dictionary.Get("OCGs"u8);
        PdfObject groups = _store.Resolve(entry);
        int count = groups is PdfArray list ? list.Count : 1;
        for (int i = 0; i < count; i++)
        {
            _store.Guard.Tick();
            PdfObject? item = groups is PdfArray array ? array[i] : entry;
            if (item is PdfReference group && _store.Resolve(group) is PdfDictionary)
            {
                if (GroupState(group))
                {
                    on++;
                }
                else
                {
                    off++;
                }
            }
        }

        if (on + off == 0)
        {
            return true;
        }

        return _store.Resolve(dictionary.Get("P"u8)).AsName()?.Text switch
        {
            "AllOn" => off == 0,
            "AnyOff" => off > 0,
            "AllOff" => on == 0,
            _ => on > 0,
        };
    }

    // The value of [/And ...], [/Or ...], [/Not ...] or of a group; null when it is malformed or too large.
    private bool? EvaluateExpression(PdfObject? value, int depth, ref int operands)
    {
        if (depth > MaxExpressionDepth || --operands < 0)
        {
            return null;
        }

        _store.Guard.Tick();
        PdfObject resolved = _store.Resolve(value);
        if (resolved is PdfDictionary)
        {
            return value is PdfReference group ? GroupState(group) : null;
        }

        if (resolved is not PdfArray { Count: >= 2 } array || _store.Resolve(array[0]).AsName()?.Text is not { } operation)
        {
            return null;
        }

        if (operation == "Not")
        {
            return array.Count == 2 ? !EvaluateExpression(array[1], depth + 1, ref operands) : null;
        }

        if (operation is not ("And" or "Or"))
        {
            return null;
        }

        bool and = operation == "And";
        bool result = and;
        for (int i = 1; i < array.Count; i++)
        {
            // All operands are evaluated, so that a malformed one is found wherever it is.
            if (EvaluateExpression(array[i], depth + 1, ref operands) is not { } operand)
            {
                return null;
            }

            result = and ? result && operand : result || operand;
        }

        return result;
    }

    private bool GroupState(PdfReference group)
    {
        PdfDictionary? dictionary = _store.Resolve(group).AsDictionary();
        if (dictionary is null || !SharesIntent(_store.Resolve(dictionary.Get("Intent"u8))))
        {
            return true;
        }

        return _baseVisible ? !_off.Contains(group) : _on.Contains(group);
    }

    private bool SharesIntent(PdfObject intent)
    {
        return HasIntent(_intent, "All"u8) || Any(intent, name => HasIntent(_intent, name.Bytes));
    }

    // An intent is a name or an array of names, View when it is absent.
    private bool HasIntent(PdfObject intent, ReadOnlySpan<byte> name)
    {
        if (intent is PdfArray array)
        {
            foreach (PdfObject item in array.Items)
            {
                if (_store.Resolve(item).AsName() is { } own && own.Equals(name))
                {
                    return true;
                }
            }

            return false;
        }

        return intent.AsName() is { } single ? single.Equals(name) : name.SequenceEqual("View"u8);
    }

    private bool Any(PdfObject intent, Func<PdfName, bool> matches)
    {
        if (intent is PdfArray array)
        {
            foreach (PdfObject item in array.Items)
            {
                if (_store.Resolve(item).AsName() is { } name && matches(name))
                {
                    return true;
                }
            }

            return false;
        }

        return matches(intent.AsName() ?? new PdfName("View"u8.ToArray()));
    }

    private void AddGroups(PdfObject? value, HashSet<PdfReference> groups)
    {
        if (_store.Resolve(value) is PdfArray array)
        {
            foreach (PdfObject item in array.Items)
            {
                _store.Guard.Tick();
                if (item is PdfReference group)
                {
                    _ = groups.Add(group);
                }
            }
        }
    }

    // Section 8.11.4.4: the usage of the groups that an application for viewing lists replaces their state.
    private void ApplyUsage(PdfDictionary configuration)
    {
        if (_store.Resolve(configuration.Get("AS"u8)) is not PdfArray applications)
        {
            return;
        }

        foreach (PdfObject item in applications.Items)
        {
            if (_store.Resolve(item) is not PdfDictionary application
                || _store.Resolve(application.Get("Event"u8)).AsName() is not { } name || !name.Equals("View"u8)
                || _store.Resolve(application.Get("Category"u8)) is not PdfArray categories || !HasIntent(categories, "View"u8)
                || _store.Resolve(application.Get("OCGs"u8)) is not PdfArray groups)
            {
                continue;
            }

            foreach (PdfObject entry in groups.Items)
            {
                _store.Guard.Tick();
                if (entry is PdfReference group && ViewState(group) is { } visible)
                {
                    _ = visible ? _off.Remove(group) : _off.Add(group);
                    _ = visible ? _on.Add(group) : _on.Remove(group);
                }
            }
        }
    }

    private bool? ViewState(PdfReference group)
    {
        PdfDictionary? usage = _store.Resolve(_store.Resolve(group).AsDictionary()?.Get("Usage"u8)).AsDictionary();
        PdfDictionary? view = _store.Resolve(usage?.Get("View"u8)).AsDictionary();
        return _store.Resolve(view?.Get("ViewState"u8)).AsName() is { } state ? !state.Equals("OFF"u8) : null;
    }
}
