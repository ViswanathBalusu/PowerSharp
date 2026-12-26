using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.SchemaGen;

/// <summary>
/// Writes <c>docs/llms.txt</c> and <c>docs/llms-full.txt</c> (FR-AIX-092, spec 38 section 11) in the <c>llms.txt</c> format: a title, a
/// summary, and sections of links. The summary file lists what exists, with links; the full file adds the schema documents, every
/// member of the public API and every operation error and lint rule with its remediation text. Both are generated from
/// <see cref="AgentDocsContent"/> only, in ordinal order, with LF line ends, so the same sources give the same bytes and the drift check
/// (<c>generate --check</c>) can compare them.
/// </summary>
internal static class LlmsTxtWriter
{
    /// <summary>The path of the summary file below the docs directory.</summary>
    public const string SummaryPath = "llms.txt";

    /// <summary>The path of the full file below the docs directory.</summary>
    public const string FullPath = "llms-full.txt";

    private const string OperationPrefix = "operations/";

    private static readonly JsonSerializerOptions s_compact = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Writes <c>llms.txt</c>.</summary>
    /// <param name="content">What the file lists.</param>
    /// <returns>The text: LF line ends and a final line end.</returns>
    public static string WriteSummary(AgentDocsContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var text = new Lines();
        Introduction(text, "PowerSharp", full: false);
        Documentation(text);
        SchemaLinks(text, content);
        OperationLinks(text, content);
        text.Add("## Public API");
        text.Add();
        if (content.Api.Count == 0)
        {
            text.Add("No type of the agent interface is public in this build.");
            text.Add();
        }

        foreach (ApiNamespace api in content.Api)
        {
            text.Add("### " + api.Name);
            text.Add();
            text.Add(string.Join(", ", api.Types.Select(static type => type.Name)));
            text.Add();
        }

        text.Add("## Optional");
        text.Add();
        text.Add("- [llms-full.txt](llms-full.txt): the schema documents, every member of the public API listed above, and the "
            + content.Codes.Count.ToString(CultureInfo.InvariantCulture) + " operation errors and lint rules with their messages and remediation text.");
        return text.ToString();
    }

    /// <summary>Writes <c>llms-full.txt</c>.</summary>
    /// <param name="content">What the file lists.</param>
    /// <returns>The text: LF line ends and a final line end.</returns>
    public static string WriteFull(AgentDocsContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        var text = new Lines();
        Introduction(text, "PowerSharp (full text)", full: true);
        Documentation(text);

        text.Add("## Schemas");
        text.Add();
        text.Add("Every schema is JSON Schema 2020-12 and self-contained. A document is written below as one line of JSON.");
        text.Add();
        foreach (SchemaEntry schema in content.Schemas)
        {
            text.Add("### " + schema.Name + " " + schema.Version);
            text.Add();
            text.Add("`" + schema.Id + "`");
            if (schema.Description.Length > 0)
            {
                text.Add();
                text.Add(schema.Description);
            }

            text.Add();
            if (schema.Name == SchemaGenerator.CombinedOperationName)
            {
                text.Add("It combines the operation documents below: one of them, chosen by the `op` member.");
            }
            else
            {
                text.Add("```json");
                text.Add(JsonNode.Parse(schema.Text)!.ToJsonString(s_compact));
                text.Add("```");
            }

            text.Add();
        }

        OperationLinks(text, content);

        text.Add("## Public API");
        text.Add();
        text.Add(
            "Members are listed under their type. The namespace of the heading and the name of the type are left out of a member; "
            + "`static`, `override` and `const` mark what they say, and a property is written as `Name { get; init; } -> Type`. "
            + "`Equals`, `GetHashCode`, `Deconstruct`, the equality operators and the clone method that every record has are omitted.");
        text.Add();
        foreach (ApiNamespace api in content.Api)
        {
            text.Add("### " + api.Name);
            text.Add();
            foreach (ApiType type in api.Types)
            {
                text.Add("#### " + type.Name);
                text.Add();
                if (type.Members.Count > 0)
                {
                    text.Add("```text");
                    foreach (string member in type.Members)
                    {
                        text.Add(member);
                    }

                    text.Add("```");
                    text.Add();
                }
            }
        }

        ExportSection(text, content);
        CodeSection(text, content, isLintRule: false, "Operation errors (PSA)", "An operation error comes back in the result of an apply with its code, a JSON Pointer to the place, what was expected and found, and a hint (spec 38 section 6.3).");
        CodeSection(text, content, isLintRule: true, "Lint rules (PSL)", "A lint finding carries the rule code, its severity, the ref, measured values and, for some rules, operations that fix it (spec 38 section 7).");
        return text.ToString();
    }

    private static void Introduction(Lines text, string title, bool full)
    {
        text.Add("# " + title);
        text.Add();
        text.Add(
            "> PowerSharp is an MIT-licensed .NET library for creating, reading, editing, converting and rendering presentations (PPTX, PPT, ODP; PDF, XPS, SVG, images, HTML, Markdown). "
            + "Its agent interface is the JSON that a model reads and writes: a description of a deck, batches of operations that change it, schemas for both, and error and lint codes with remediation text.");
        text.Add();
        text.Add(
            full
                ? "This file is generated by tools/PowerSharp.SchemaGen from the schemas, the public API files and the code catalog of the repository, and it lists only what exists in this build. Do not edit it; llms.txt is the short form."
                : "This file is generated by tools/PowerSharp.SchemaGen from the schemas, the public API files and the code catalog of the repository, and it lists only what exists in this build. Do not edit it; llms-full.txt is the long form.");
        text.Add();
        text.Add("- An element of a deck is addressed by an `ElementRef` string such as `slide:257/shape:4`; the grammar is in spec 38 section 4.1.");
        text.Add("- A request that changes a deck is a JSON object with the members `ifMatchVersion`, `atomic`, `dryRun`, `returnDiff`, `lint` and `ops`; each entry of `ops` is an object whose `op` member names the operation.");
        text.Add("- Codes are `PSA` and four digits for operation errors, `PSL` and four digits for lint rules, and `PS` and four digits for other diagnostics.");
        text.Add("- Schema versions follow a policy: additions raise the minor version, removals and type changes the major version.");
        text.Add();
    }

    private static void Documentation(Lines text)
    {
        text.Add("## Documentation");
        text.Add();
        text.Add("- [AI agent interface (spec 38)](spec/38-ai-agent-interface.md): the element refs, views, operations, lint rules, rendering for vision, builder and chunker.");
        text.Add("- [Schema versioning](agents/schema-versioning.md): how schema versions change and how CI checks it.");
        text.Add("- [Published schemas](agents/schemas/README.md): every schema with its versioned address.");
        text.Add("- [Document model operations](agents/document-model-operations.md): every operation on the deck, slides, sections, layouts, comments and links with a request and its result.");
        text.Add("- [Shape operations](agents/operations/shapes.md): every shape operation with an example, its value types, error codes and lint rules.");
        text.Add("- [Formatting operations](agents/operations/formatting.md): every formatting operation with an example, its value types, error codes and lint rules.");
        text.Add("- [Table operations](agents/operations/tables.md): every table operation with an example, its value types, error codes and lint rules.");
        text.Add("- [Animation and transition operations](agents/operations/animation.md): every animation and transition operation with an example, the requests that are refused, the error codes and the lint rules.");
        text.Add("- [Media and object operations](agents/operations/media-and-objects.md): every media, OLE, control, zoom, ink and 3D operation with an example, the error codes and the lint rules.");
        text.Add("- [Rendering operations and measured fields](agents/operations/rendering.md): setBlackWhiteMode, setBackgroundGraphicsVisible, the measured fields of the view and the lint rules about what is drawn.");
        text.Add("- [PowerPoint 97-2003 formats](ai/formats-ppt.md): previewConversion, pptSaveOptions and the PPT lint rules, with examples.");
        text.Add("- [OpenDocument formats](ai/formats-odf.md): previewConversion, odpSaveOptions and the loss codes, with examples.");
        text.Add("- [Export requests](ai/export-requests.md): the request of export_presentation, the PDF parameters, the error codes and the preflight rules.");
        text.Add("- [Security operations](ai/security-operations.md): protection, signatures, labels and hidden data, secret references and approvals, with examples.");
        text.Add("- [Diagnostic code catalog](reference/codes.md): every PS, PSA and PSL code.");
        text.Add("- [Resource limits](reference/limits.md): every limit of `ResourceLimits`.");
        text.Add();
    }

    private static void ExportSection(Lines text, AgentDocsContent content)
    {
        if (!ExportRequestsWriter.Applies(content))
        {
            return;
        }

        var body = new StringBuilder();
        ExportRequestsWriter.Body(body, content, "###");
        text.Add("## Export requests");
        text.Add();
        text.Add(body.ToString().TrimEnd('\n'));
        text.Add();
    }

    private static void SchemaLinks(Lines text, AgentDocsContent content)
    {
        text.Add("## Schemas");
        text.Add();
        foreach (SchemaEntry schema in content.Schemas)
        {
            text.Add("- [" + schema.Name + " " + schema.Version + "](" + schema.Id + ")" + (schema.Description.Length > 0 ? ": " + FirstSentence(schema.Description) : string.Empty));
        }

        text.Add();
    }

    private static void OperationLinks(Lines text, AgentDocsContent content)
    {
        text.Add("## Operations");
        text.Add();
        SchemaEntry[] operations = [.. content.Schemas.Where(static schema => schema.Name.StartsWith(OperationPrefix, StringComparison.Ordinal))];
        if (operations.Length == 0)
        {
            text.Add("No operation is registered in this build.");
            text.Add();
            return;
        }

        text.Add("The operation named by the `op` member; its schema is the document `operations/{op}`, and `deck-operation` combines them all.");
        text.Add();
        foreach (SchemaEntry operation in operations)
        {
            text.Add("- [" + operation.Name[OperationPrefix.Length..] + "](" + operation.Id + ")" + (operation.Description.Length > 0 ? ": " + operation.Description : string.Empty));
        }

        text.Add();
    }

    private static void CodeSection(Lines text, AgentDocsContent content, bool isLintRule, string heading, string introduction)
    {
        text.Add("## " + heading);
        text.Add();
        text.Add(introduction);
        text.Add();
        CatalogCode[] codes = [.. content.Codes.Where(code => code.IsLintRule == isLintRule)];
        if (codes.Length == 0)
        {
            text.Add("No code is registered in this build.");
            text.Add();
            return;
        }

        foreach (CatalogCode code in codes)
        {
            string severity = code.Severity is null ? string.Empty : " (" + code.Severity + ")";
            string retired = code.IsRetired ? " Retired: never raised, never reused." : string.Empty;
            text.Add("- `" + code.Code + "` " + code.Name + severity + ": " + code.Message + retired);
            text.Add("  Remediation: " + (code.Remediation.Length > 0 ? code.Remediation : "none written yet."));
        }

        text.Add();
    }

    private static string FirstSentence(string description)
    {
        int end = description.IndexOf(". ", StringComparison.Ordinal);
        return end < 0 ? description : description[..(end + 1)];
    }

    // LF line ends on every platform, and no blank line at the end.
    private sealed class Lines
    {
        private readonly StringBuilder _text = new();

        public void Add(string line = "")
        {
            _ = _text.Append(line).Append('\n');
        }

        public override string ToString()
        {
            string text = _text.ToString().TrimEnd('\n');
            return text + "\n";
        }
    }
}
