// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding.Expressions;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>What the value of a path means for the place that uses it.</summary>
internal enum BindingOutcome
{
    /// <summary>There is a value.</summary>
    Bound,

    /// <summary>There is no value, and the place stays as it is written.</summary>
    Kept,

    /// <summary>There is no value or an empty one, and the place becomes empty. An error is reported then too, so nothing of it is seen.</summary>
    Empty,
}

/// <summary>What one binding shares between its parts: the options, the counters, the errors and what the result says.</summary>
/// <param name="options">The options.</param>
/// <param name="cancellationToken">Cancels the binding.</param>
internal sealed class BindingSession(BindOptions options, CancellationToken cancellationToken)
{
    /// <summary>The most errors that one binding reports.</summary>
    internal const int MaxErrors = 100;

    private readonly List<OpError> _errors = [];
    private readonly HashSet<UnresolvedBinding> _unresolvedSeen = [];
    private readonly List<UnresolvedBinding> _unresolved = [];
    private readonly HashSet<Shape> _changedSeen = [];
    private readonly List<Shape> _changed = [];

    /// <summary>Gets the options.</summary>
    public BindOptions Options => options;

    /// <summary>Gets the counters.</summary>
    public BindingLimits Limits { get; } = new(options.Limits);

    /// <summary>Gets the errors.</summary>
    public IReadOnlyList<OpError> Errors => _errors;

    /// <summary>Gets the paths without a value.</summary>
    public IReadOnlyList<UnresolvedBinding> Unresolved => _unresolved;

    /// <summary>Gets the shapes that binding changed, in the order of the changes. One of them can be removed again.</summary>
    public IReadOnlyList<Shape> ChangedShapes => _changed;

    /// <summary>Gets or sets the shape that is bound now.</summary>
    public Shape? Current { get; set; }

    /// <summary>Gets or sets the slide of the template that the bound slide was made from, or <see langword="null"/> when the slide itself is bound.</summary>
    public Slide? Template { get; set; }

    /// <summary>Gets or sets what hears of an element of the template before it changes or goes away, or <see langword="null"/>.</summary>
    public Action<ModelNode>? Changing { get; set; }

    /// <summary>Gets the refs of the shapes of the template that were removed, in the order of the removals.</summary>
    public List<ElementRef> RemovedShapes { get; } = [];

    /// <summary>Removes a shape. Those around it that hold nothing else go with it.</summary>
    /// <param name="shape">The shape.</param>
    public void Remove(Shape shape)
    {
        if (Template is null && ElementRef.TryOf(shape, out ElementRef? reference))
        {
            Changing?.Invoke(shape);
            RemovedShapes.Add(reference);
        }

        _ = shape.ParentCollection!.Remove(shape);
    }

    /// <summary>Says that a shape is about to change. A shape of a repeated slide is new as a whole.</summary>
    /// <param name="shape">The shape.</param>
    public void Touch(Shape shape)
    {
        if (!_changedSeen.Add(shape))
        {
            return;
        }

        if (Template is null)
        {
            Changing?.Invoke(shape);
        }

        _changed.Add(shape);
    }

    /// <summary>Says that a shape took the place of another one, with its ID.</summary>
    /// <param name="old">The shape that is gone.</param>
    /// <param name="replacement">The new shape.</param>
    public void Replace(Shape old, Shape replacement)
    {
        Touch(old);
        _changed[_changed.IndexOf(old)] = replacement;
        _ = _changedSeen.Add(replacement);
    }

    /// <summary>Cancels the binding when the caller asks for it.</summary>
    public void ThrowIfCancelled()
    {
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Reports an error. The binding goes on to find the others, and fails at its end.</summary>
    /// <param name="message">What is wrong, in one sentence.</param>
    /// <param name="expected">What would be right.</param>
    /// <param name="found">What is there.</param>
    /// <param name="hint">What to do, or <see langword="null"/> for the hint of the code.</param>
    /// <param name="node">Where it is, or <see langword="null"/> for the current shape.</param>
    public void Fail(string message, IReadOnlyList<string>? expected = null, string? found = null, string? hint = null, ModelNode? node = null)
    {
        AddError(EnhancementCodes.UnresolvedBindingPath, message, expected, found, hint, node);
    }

    /// <summary>Reports an expression that cannot be used.</summary>
    /// <param name="exception">What the parser or a filter says.</param>
    /// <param name="node">Where it is, or <see langword="null"/> for the current shape.</param>
    public void Fail(Exception exception, ModelNode? node = null)
    {
        switch (exception)
        {
            case BindingSyntaxException syntax:
                Fail("A binding expression is not valid: " + syntax.Message, [syntax.Expected], syntax.Found, node: node);
                break;
            default:
                Fail(exception.Message, node: node);
                break;
        }
    }

    /// <summary>Ends the binding because of a limit.</summary>
    /// <param name="exception">The limit.</param>
    /// <returns>The exception that the engine reports.</returns>
    public NestedOperationException Stop(BindingLimitException exception)
    {
        // The limit comes first: it is why the binding ended.
        _errors.Insert(0, Create(
            EnhancementCodes.GenerationBoundExceeded,
            exception.Message,
            [string.Create(CultureInfo.InvariantCulture, $"{exception.LimitName} <= {exception.Limit}")],
            exception.Observed.ToString(CultureInfo.InvariantCulture),
            null,
            null));
        return new NestedOperationException([.. _errors]);
    }

    /// <summary>Ends the binding when there are errors.</summary>
    /// <exception cref="NestedOperationException">There are errors.</exception>
    public void ThrowIfFailed()
    {
        if (_errors.Count > 0)
        {
            throw new NestedOperationException([.. _errors]);
        }
    }

    /// <summary>Treats a path without a value by the policy.</summary>
    /// <param name="path">The path as a tag writes it.</param>
    /// <param name="node">Where it is, or <see langword="null"/> for the current shape.</param>
    /// <param name="message">Why there is no value, or <see langword="null"/> when the data does not have it.</param>
    /// <returns>What becomes of the place.</returns>
    public BindingOutcome Missing(string path, ModelNode? node = null, string? message = null)
    {
        if (options.Unresolved == UnresolvedPolicy.Error)
        {
            Fail(message ?? "The data has no value for the path '" + path + "'.", ["a value for " + path], "nothing", node: node);
            return BindingOutcome.Empty;
        }

        var unresolved = new UnresolvedBinding(path, ReferenceOf(node ?? Current, inOutput: true));
        if (_unresolvedSeen.Add(unresolved))
        {
            _unresolved.Add(unresolved);
        }

        return options.Unresolved == UnresolvedPolicy.Keep ? BindingOutcome.Kept : BindingOutcome.Empty;
    }

    /// <summary>Gets the text of a tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="text">The text, in which a line feed is the only line break.</param>
    /// <returns>What becomes of the tag.</returns>
    public BindingOutcome Evaluate(BindingValueNode tag, BindingScope scope, out string text)
    {
        text = string.Empty;
        string? value;
        try
        {
            value = BindingFilters.Evaluate(tag, scope, options.Culture);
        }
        catch (BindingFilterException exception)
        {
            Fail(exception);
            return BindingOutcome.Empty;
        }
        catch (InvalidOperationException)
        {
            NotUnicode(tag.Path);
            return BindingOutcome.Empty;
        }

        if (value is null)
        {
            return Missing(tag.Path.ToString());
        }

        Limits.AddCharacters(value.Length);
        text = Clean(value);
        return BindingOutcome.Bound;
    }

    /// <summary>Gets the items of a block or marker that repeats something.</summary>
    /// <param name="path">The path.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="node">Where it is, or <see langword="null"/> for the current shape.</param>
    /// <param name="scopes">A scope for each item.</param>
    /// <returns>What becomes of the block.</returns>
    public BindingOutcome GetItems(BindingPath path, BindingScope scope, ModelNode? node, out IEnumerable<BindingScope> scopes)
    {
        scopes = [];
        BindingValue value = PathResolver.Resolve(path, scope);
        if (!value.IsResolved)
        {
            return Missing(path.ToString(), node);
        }

        if (value.Kind == BindingValueKind.Json && value.Element.ValueKind == JsonValueKind.Null)
        {
            return BindingOutcome.Empty;
        }

        if (value.Kind != BindingValueKind.Json || value.Element.ValueKind != JsonValueKind.Array)
        {
            Fail("The value of the path '" + path + "' is not an array, and only an array can be repeated.", ["an array at " + path], Describe(value), node: node);
            return BindingOutcome.Empty;
        }

        int count = value.Element.GetArrayLength();
        scopes = value.Element.EnumerateArray().Select((item, index) => scope.CreateItemScope(item, index, count));
        return count == 0 ? BindingOutcome.Empty : BindingOutcome.Bound;
    }

    /// <summary>Tests a condition. A path without a value is false.</summary>
    /// <param name="path">The path.</param>
    /// <param name="scope">The scope.</param>
    /// <returns>Whether the condition holds.</returns>
    public bool IsTrue(BindingPath path, BindingScope scope)
    {
        try
        {
            return Truthiness.Evaluate(path, scope);
        }
        catch (InvalidOperationException)
        {
            NotUnicode(path);
            return false;
        }
    }

    /// <summary>Gets the text of a JSON string.</summary>
    /// <param name="element">The string.</param>
    /// <param name="path">Its path, for an error.</param>
    /// <returns>The text, or <see langword="null"/> after an error.</returns>
    public string? GetString(JsonElement element, BindingPath path)
    {
        try
        {
            return element.GetString();
        }
        catch (InvalidOperationException)
        {
            NotUnicode(path);
            return null;
        }
    }

    /// <summary>Names the kind of a value for an error.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The words.</returns>
    public static string Describe(BindingValue value)
    {
        return value.Kind switch
        {
            BindingValueKind.Unresolved => "nothing",
            BindingValueKind.Index => "a number",
            BindingValueKind.Boolean => "true or false",
            _ => Describe(value.Element),
        };
    }

    /// <summary>Names the kind of a JSON value for an error.</summary>
    /// <param name="element">The value.</param>
    /// <returns>The words.</returns>
    public static string Describe(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Array => "an array",
            JsonValueKind.Object => "an object",
            JsonValueKind.String => "a string",
            JsonValueKind.Number => "a number",
            JsonValueKind.True or JsonValueKind.False => "true or false",
            JsonValueKind.Null => "null",
            _ => "nothing",
        };
    }

    /// <summary>
    /// Gets the ref of a node for the result or for an error. An error leaves the template as it was, so it names the shape of the template and not the one of the copy that is
    /// gone by then.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="inOutput">Whether the ref is for the bound deck.</param>
    /// <returns>The ref.</returns>
    public string ReferenceOf(ModelNode? node, bool inOutput)
    {
        ModelNode? named = node;
        if (!inOutput && Template is { } template)
        {
            named = node switch
            {
                Shape { Tree.Parent: NotesSlide } shape => template.Notes?.Shapes.FindById(shape.Id) ?? (ModelNode)template,
                Shape shape => template.Shapes.FindById(shape.Id) ?? (ModelNode)template,
                _ => template,
            };
        }

        for (ModelNode? current = named; current is not null; current = current.Parent)
        {
            if (ElementRef.TryOf(current, out ElementRef? reference))
            {
                return reference.ToString();
            }
        }

        return ElementRef.Deck.ToString();
    }

    /// <summary>Makes a text of the data one line that every element can hold.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text with a space for each line break.</returns>
    public static string CleanLine(string text)
    {
        return Clean(text).Replace('\n', ' ');
    }

    private static string Clean(string text)
    {
        int first = 0;
        while (first < text.Length && text[first] is (>= ' ' and < '\u2028') or '\t' or '\n')
        {
            first++;
        }

        if (first == text.Length)
        {
            return text;
        }

        // What a run cannot hold: other line breaks become line feeds, and characters that XML does not allow become U+FFFD.
        StringBuilder builder = new StringBuilder(text.Length).Append(text, 0, first);
        for (int i = first; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r')
            {
                if (i + 1 >= text.Length || text[i + 1] != '\n')
                {
                    _ = builder.Append('\n');
                }
            }
            else if (TextValidation.IsLineBreak(c) || c == TextValidation.ParagraphSeparator)
            {
                _ = builder.Append('\n');
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
            }
            else
            {
                _ = builder.Append(c is '\t' or '\n' || (c >= ' ' && !char.IsSurrogate(c) && c is not ('\uFFFE' or '\uFFFF')) ? c : '\uFFFD');
            }
        }

        return builder.ToString();
    }

    private void NotUnicode(BindingPath path)
    {
        Fail("The value of the path '" + path + "' has a character that is not valid Unicode.", ["valid Unicode text"], "half of a surrogate pair");
    }

    private void AddError(string code, string message, IReadOnlyList<string>? expected, string? found, string? hint, ModelNode? node)
    {
        OpError error = Create(code, message, expected, found, hint, node);
        if (_errors.Exists(other => other.Message == error.Message && other.Target == error.Target))
        {
            return;
        }

        _errors.Add(error);
        if (_errors.Count >= MaxErrors)
        {
            ThrowIfFailed();
        }
    }

    private OpError Create(string code, string message, IReadOnlyList<string>? expected, string? found, string? hint, ModelNode? node)
    {
        return new OpError(code, null, null, "/data", message, ReferenceOf(node ?? Current, inOutput: false), expected ?? [], found, hint);
    }
}

/// <summary>The codes of template binding.</summary>
internal static class EnhancementCodes
{
    /// <summary>Repetition or nesting is more than a limit allows.</summary>
    internal const string GenerationBoundExceeded = "PSA4002";

    /// <summary>A path has no value, or an expression cannot be used.</summary>
    internal const string UnresolvedBindingPath = "PSA4003";
}
