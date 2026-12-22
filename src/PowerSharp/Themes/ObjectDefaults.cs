// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Themes;

/// <summary>
/// The default formatting that new objects get from a theme (<c>a:objectDefaults</c>, ECMA-376 part 1 section 20.1.4.1.24, spec 08
/// sections 3.3 and 4.5, FR-THM-080): the defaults for shapes (<c>a:spDef</c>), lines (<c>a:lnDef</c>) and text boxes
/// (<c>a:txDef</c>), each of which is absent unless the theme declares it.
/// </summary>
/// <remarks>
/// <para>
/// A theme owns its defaults for its whole life: <see cref="Theme.ObjectDefaults"/> is never <see langword="null"/> and never
/// replaced, and a new object has no default. Content of <c>a:objectDefaults</c> that is not modelled, such as its extension list,
/// is in <see cref="ModelNode.Preserved"/>.
/// </para>
/// </remarks>
public sealed class ObjectDefaults : ModelNode
{
    private ShapeDefaults? _shape;
    private ShapeDefaults? _line;
    private ShapeDefaults? _text;

    /// <summary>Initializes an object defaults node that declares no default.</summary>
    public ObjectDefaults()
    {
    }

    /// <summary>Gets or sets the default for shapes (<c>a:spDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="InvalidOperationException">The value is owned elsewhere; assign a <see cref="ShapeDefaults.Clone"/>.</exception>
    public ShapeDefaults? Shape
    {
        get => _shape;
        set => Set(ref _shape, value, "spDef");
    }

    /// <summary>Gets or sets the default for lines (<c>a:lnDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="InvalidOperationException">The value is owned elsewhere; assign a <see cref="ShapeDefaults.Clone"/>.</exception>
    public ShapeDefaults? Line
    {
        get => _line;
        set => Set(ref _line, value, "lnDef");
    }

    /// <summary>Gets or sets the default for text boxes (<c>a:txDef</c>), or <see langword="null"/> when the theme declares none.</summary>
    /// <exception cref="InvalidOperationException">The value is owned elsewhere; assign a <see cref="ShapeDefaults.Clone"/>.</exception>
    public ShapeDefaults? Text
    {
        get => _text;
        set => Set(ref _text, value, "txDef");
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "the object defaults of a theme";

    /// <summary>
    /// Creates a detached node with copies of the defaults and the same preserved content (FR-THM-002).
    /// </summary>
    /// <returns>The copy, which has no owner.</returns>
    public ObjectDefaults Clone()
    {
        var copy = new ObjectDefaults();
        copy._shape = _shape is null ? null : copy.Adopt(_shape.Clone());
        copy._line = _line is null ? null : copy.Adopt(_line.Clone());
        copy._text = _text is null ? null : copy.Adopt(_text.Clone());
        ThemeCloning.CopyPreserved(this, copy);
        return copy;
    }

    /// <summary>Gets the elements of the defaults that are declared, in the order of the schema.</summary>
    internal IEnumerable<PreservedPayload> Payloads()
    {
        if (_shape is not null)
        {
            yield return _shape.ToPayload("spDef");
        }

        if (_line is not null)
        {
            yield return _line.ToPayload("lnDef");
        }

        if (_text is not null)
        {
            yield return _text.ToPayload("txDef");
        }
    }

    private void Set(ref ShapeDefaults? field, ShapeDefaults? value, string elementName)
    {
        ThemeTargetSet? carried = null;
        if (value is not null && value.Parent is null)
        {
            _ = ThemeRelationshipTargets.TryGet(value, out carried);
        }

        if (!SetChild(ref field, value))
        {
            return;
        }

        value?.Bind(elementName);
        if (carried is not null)
        {
            TakeTargets(value!, carried);
        }

        ThemeEdits.Note(this);
    }

    // The relationships of a default that came from another theme join the ones of this node, under new identifiers where the old ones are taken.
    private void TakeTargets(ShapeDefaults value, ThemeTargetSet carried)
    {
        _ = ThemeRelationshipTargets.TryGet(this, out ThemeTargetSet? own);
        var targets = new Dictionary<string, ThemeRelationshipTarget>(StringComparer.Ordinal);
        foreach ((string id, ThemeRelationshipTarget target) in own?.Targets ?? carried.Targets)
        {
            targets[id] = target;
        }

        var renamed = new Dictionary<string, string>(StringComparer.Ordinal);
        int number = 1;
        foreach ((string id, ThemeRelationshipTarget target) in carried.Targets)
        {
            if (targets.TryGetValue(id, out ThemeRelationshipTarget taken) && !taken.Equals(target))
            {
                string other;
                do
                {
                    other = "rIdD" + (number++).ToString(CultureInfo.InvariantCulture);
                }
                while (targets.ContainsKey(other) || carried.Targets.ContainsKey(other));

                renamed[id] = other;
                targets[other] = target;
            }
            else
            {
                targets[id] = target;
            }
        }

        if (renamed.Count > 0)
        {
            value.RenameRelationships(id => renamed.GetValueOrDefault(id));
        }

        // With a target that the part does not have, the node no longer matches the part it was read from, so the save names every relationship again.
        bool matchesPart = own is not null && targets.Count == own.Targets.Count;
        ThemeRelationshipTargets.Set(this, new ThemeTargetSet(targets, matchesPart ? own!.Load : new object(), matchesPart ? own!.Part : string.Empty));
        ThemeRelationshipTargets.AttachNode(ThemeRelationshipTargets.PresentationOf(this), this);
    }
}
