// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The constraint tables of the schema export (spec 38 section 11, FR-AIX-090, FR-AIX-200, FR-AIX-211): the shared definitions that
/// replace the schema of a CLR type wherever it occurs, and the validation keywords that the export adds to a type or to one of its
/// properties. <c>tools/PowerSharp.SchemaGen</c> applies them while it runs <c>JsonSchemaExporter</c> over the source-generated
/// contracts, so every generated document is self-contained and every shared type has exactly one definition.
/// </summary>
/// <remarks>
/// <para>
/// A table is immutable. <see cref="Core"/> holds what this chapter owns: the <c>ElementRef</c> string and the generic shapes of a
/// <see cref="DeckView"/> node. An area chapter or module adds its own tables (for example the <c>Length</c>, <c>Bounds</c> and
/// <c>FillSpec</c> definitions of spec 38 section 6.6, or the range of a parameter) and joins them with <see cref="Combine"/>. Two
/// definitions for the same type or with the same name, and two constraints for the same target, are rejected: the schema export must
/// fail when a chapter defines a parallel grammar (FR-AIX-211).
/// </para>
/// </remarks>
public sealed class SchemaConstraints
{
    private static readonly SchemaConstraints s_empty = new([], []);

    private static readonly Lazy<SchemaConstraints> s_core = new(CreateCore);

    private readonly Dictionary<Type, SharedSchemaDefinition> _definitionsByType;
    private readonly Dictionary<string, SharedSchemaDefinition> _definitionsByName;
    private readonly Dictionary<(Type Type, string? Property), SchemaConstraint> _constraints;

    private SchemaConstraints(SharedSchemaDefinition[] definitions, SchemaConstraint[] constraints)
    {
        Definitions = definitions.AsReadOnly();
        Constraints = constraints.AsReadOnly();
        _definitionsByType = new Dictionary<Type, SharedSchemaDefinition>(definitions.Length);
        _definitionsByName = new Dictionary<string, SharedSchemaDefinition>(definitions.Length, StringComparer.Ordinal);
        foreach (SharedSchemaDefinition definition in definitions)
        {
            _definitionsByType.Add(definition.Type, definition);
            _definitionsByName.Add(definition.Name, definition);
        }

        _constraints = new Dictionary<(Type, string?), SchemaConstraint>(constraints.Length);
        foreach (SchemaConstraint constraint in constraints)
        {
            _constraints.Add((constraint.Type, constraint.Property), constraint);
        }
    }

    /// <summary>Gets a table without definitions or constraints.</summary>
    public static SchemaConstraints Empty => s_empty;

    /// <summary>
    /// Gets the table of the core package: the definitions <c>elementRef</c>, <c>deckViewNode</c>, <c>deckViewObject</c> and
    /// <c>deckViewValue</c>, and the constraints of the members that every <see cref="DeckView"/> has.
    /// </summary>
    public static SchemaConstraints Core => s_core.Value;

    /// <summary>Gets the shared definitions, in the order they were given.</summary>
    public IReadOnlyList<SharedSchemaDefinition> Definitions { get; }

    /// <summary>Gets the constraints, in the order they were given.</summary>
    public IReadOnlyList<SchemaConstraint> Constraints { get; }

    /// <summary>Creates a table.</summary>
    /// <param name="definitions">The shared definitions, or <see langword="null"/> for none.</param>
    /// <param name="constraints">The constraints, or <see langword="null"/> for none.</param>
    /// <returns>The table.</returns>
    /// <exception cref="ArgumentException">
    /// An entry is <see langword="null"/>; two definitions have the same name or type; two constraints have the same target; or a
    /// definition refers to a definition that the table does not have.
    /// </exception>
    public static SchemaConstraints Create(IEnumerable<SharedSchemaDefinition>? definitions, IEnumerable<SchemaConstraint>? constraints)
    {
        SharedSchemaDefinition[] definitionArray = definitions is null ? [] : [.. definitions];
        SchemaConstraint[] constraintArray = constraints is null ? [] : [.. constraints];
        var problems = new List<string>();
        Check(definitionArray, constraintArray, problems);
        if (problems.Count > 0)
        {
            throw Fail(problems);
        }

        return new SchemaConstraints(definitionArray, constraintArray);
    }

    /// <summary>Joins this table with another one, for example the core table with the table of an area module.</summary>
    /// <param name="other">The other table.</param>
    /// <returns>A table with the definitions and constraints of both.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The tables define the same name, type or target (FR-AIX-211), or a reference has no definition.</exception>
    public SchemaConstraints Combine(SchemaConstraints other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Create([.. Definitions, .. other.Definitions], [.. Constraints, .. other.Constraints]);
    }

    /// <summary>Looks up the shared definition of a CLR type.</summary>
    /// <param name="type">The type, exactly.</param>
    /// <param name="definition">The definition, or <see langword="null"/> when the type has none.</param>
    /// <returns><see langword="true"/> when the type has a shared definition.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public bool TryGetDefinition(Type type, [NotNullWhen(true)] out SharedSchemaDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(type);
        return _definitionsByType.TryGetValue(type, out definition);
    }

    /// <summary>Looks up a shared definition by its name in <c>$defs</c>.</summary>
    /// <param name="name">The name.</param>
    /// <param name="definition">The definition, or <see langword="null"/> when there is none of that name.</param>
    /// <returns><see langword="true"/> when the table has a definition of that name.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public bool TryGetDefinition(string name, [NotNullWhen(true)] out SharedSchemaDefinition? definition)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _definitionsByName.TryGetValue(name, out definition);
    }

    /// <summary>Looks up the constraint of a type or of one of its properties.</summary>
    /// <param name="type">The declaring type.</param>
    /// <param name="property">The JSON name of the property, or <see langword="null"/> for the type itself.</param>
    /// <param name="constraint">The constraint, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when the table constrains the target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public bool TryGetConstraint(Type type, string? property, [NotNullWhen(true)] out SchemaConstraint? constraint)
    {
        ArgumentNullException.ThrowIfNull(type);
        return _constraints.TryGetValue((type, property), out constraint);
    }

    private static void Check(SharedSchemaDefinition[] definitions, SchemaConstraint[] constraints, List<string> problems)
    {
        var names = new Dictionary<string, SharedSchemaDefinition>(StringComparer.Ordinal);
        var types = new Dictionary<Type, SharedSchemaDefinition>();
        foreach (SharedSchemaDefinition? definition in definitions)
        {
            if (definition is null)
            {
                problems.Add("A shared definition is null.");
                continue;
            }

            if (!names.TryAdd(definition.Name, definition))
            {
                problems.Add("The definition name '" + definition.Name + "' is defined twice: for " + names[definition.Name].Type.Name + " and for " + definition.Type.Name + ".");
            }

            if (!types.TryAdd(definition.Type, definition))
            {
                problems.Add(
                    "The type " + definition.Type.Name + " has two shared definitions, '" + types[definition.Type].Name + "' and '" + definition.Name
                        + "'; a shared type has one definition and one grammar (FR-AIX-211).");
            }
        }

        foreach (SharedSchemaDefinition definition in names.Values)
        {
            foreach (string reference in definition.References)
            {
                if (!names.ContainsKey(reference))
                {
                    problems.Add("The definition '" + definition.Name + "' refers to #/$defs/" + reference + ", which the table does not define.");
                }
            }
        }

        var targets = new HashSet<(Type, string?)>();
        foreach (SchemaConstraint? constraint in constraints)
        {
            if (constraint is null)
            {
                problems.Add("A constraint is null.");
            }
            else if (!targets.Add((constraint.Type, constraint.Property)))
            {
                problems.Add("The target '" + constraint + "' has two constraints; give all its keywords in one.");
            }
        }
    }

    private static ArgumentException Fail(List<string> problems)
    {
        var message = new StringBuilder("The schema constraint tables do not combine:");
        foreach (string problem in problems)
        {
            _ = message.Append('\n').Append(problem);
        }

        return new ArgumentException(message.ToString());
    }

    private static SchemaConstraints CreateCore()
    {
        SharedSchemaDefinition[] definitions =
        [
            new(
                "elementRef",
                typeof(ElementRef),
                """
                {
                  "type": "string",
                  "minLength": 1,
                  "description": "The address of an element: a scope (deck, slide:id, layout:id, master:id, notes:id, notesMaster, handoutMaster, section:id, image:hash or theme:name), then steps separated by slashes (shape:id, text, para:index, run:index, cell:rRcC and the steps of the area chapters), then an optional text range @start..end (spec 38 section 4.1). Output is canonical; input also accepts the aliases slide#n, shape#n and shape[name=\"...\"]."
                }
                """),
            new(
                "deckViewValue",
                typeof(DeckViewValue),
                """
                {
                  "description": "The value of a DeckView field: null, a boolean, a number, a string (a token, document text or a ref), an array of values or an object of values.",
                  "anyOf": [
                    { "type": "null" },
                    { "type": "boolean" },
                    { "type": "number" },
                    { "type": "string" },
                    { "type": "array", "items": { "$ref": "#/$defs/deckViewValue" } },
                    { "$ref": "#/$defs/deckViewObject" }
                  ]
                }
                """),
            new(
                "deckViewObject",
                typeof(DeckViewObject),
                """
                {
                  "type": "object",
                  "description": "An object value of a DeckView field; its members are values.",
                  "additionalProperties": { "$ref": "#/$defs/deckViewValue" }
                }
                """),
            new(
                "deckViewNode",
                typeof(DeckViewNode),
                """
                {
                  "type": "object",
                  "description": "A node of a DeckView: the ref of the element it describes, then its fields, whose names the contributors of the detail level define (spec 38 section 5.1).",
                  "required": [ "ref" ],
                  "properties": { "ref": { "$ref": "#/$defs/elementRef" } },
                  "additionalProperties": { "$ref": "#/$defs/deckViewValue" }
                }
                """),
            .. OperationValueSchemas.Definitions,
            new(
                "guardValue",
                typeof(GuardValue),
                """
                {
                  "type": [ "number", "string", "boolean", "null" ],
                  "description": "The value the target is expected to hold, as the deck view shows it; null expects that it holds none. A different actual value rejects the operation with PSA3802 and is reported in found (spec 38 section 6.4)."
                }
                """),
        ];

        SchemaConstraint[] constraints =
        [
            new(typeof(DeckView), null, """{ "required": [ "detail", "layout", "deck", "version", "etag" ] }"""),
            new(typeof(DeckView), "detail", """{ "type": "string", "description": "The detail level of the view (spec 38 section 5.1)." }"""),
            new(
                typeof(DeckView),
                "layout",
                """{ "type": "string", "enum": [ "available", "unavailable" ], "description": "Whether a layout provider supplied the layout-derived fields (FR-AIX-213)." }"""),
            new(typeof(DeckView), "version", """{ "minimum": 0, "description": "The presentation version the view shows; pass it back as ifMatchVersion." }"""),
            new(typeof(DeckView), "etag", """{ "type": "string", "minLength": 1, "description": "The entity tag of the presentation identity and version." }"""),
        ];

        return Create(definitions, constraints);
    }
}
