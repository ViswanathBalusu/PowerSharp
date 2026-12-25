// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent;

/// <summary>
/// The instruction files for agents name only what exists (T40.32.04, FR-ENH-301): operations and their members from the published schemas, tools and arguments from the catalog of the MCP server,
/// types and members from the public API files. The generated references hold every operation and code.
/// </summary>
/// <remarks>
/// That the generated files are byte for byte what the generator writes is checked by <c>CheckedInDocuments_EqualAFreshGeneration</c> in the tests of SchemaGen, which runs the generator. The JSON of
/// the recipes is sent to a deck by <see cref="SkillRecipeTests"/>.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-301")]
public sealed partial class InstructionDriftTests
{
    private static readonly string s_root = Testing.Corpus.Corpus.Default.RepositoryRoot;

    private static readonly string s_references = Path.Combine(s_root, "agents", "skills", "powersharp", "references");

    private static readonly Lazy<Vocabulary> s_vocabulary = new(static () => new Vocabulary(s_root));

    // Names in the files that are not ours: .NET, C#, other formats and other agents.
    private static readonly HashSet<string> s_foreign = new(StringComparer.Ordinal)
    {
        "IChatClient", "IDisposable", "Path", "Combine", "Directory", "CreateDirectory", "GetDirectoryName", "File", "WriteAllText", "WriteAllBytes", "ReadAllText", "Encoding", "FileStream", "OpenRead", "Create",
        "init", "applyTo", "TRANSLATED_FILE",
    };

    public static IEnumerable<string> Written => Directory.EnumerateFiles(Path.Combine(s_root, "agents"), "*.md", SearchOption.AllDirectories)
        .Select(static file => Path.GetRelativePath(s_root, file).Replace('\\', '/'))
        .Where(static file => !file.EndsWith("/operations.md", StringComparison.Ordinal) && !file.EndsWith("/lint-codes.md", StringComparison.Ordinal))
        .Order(StringComparer.Ordinal);

    [TestMethod]
    public void TheReference_HasEveryOperationWithItsMembers()
    {
        Dictionary<string, string> sections = Sections(File.ReadAllText(Path.Combine(s_references, "operations.md")).ReplaceLineEndings("\n"));
        string[] operations = [.. AgentSchemas.Names.Where(static name => name.StartsWith("operations/", StringComparison.Ordinal)).Select(static name => name["operations/".Length..])];

        CollectionAssert.AreEquivalent(operations, sections.Keys.ToArray(), "Generate the references: dotnet run --project tools/PowerSharp.SchemaGen -c Release -- generate");
        CollectionAssert.IsSubsetOf(OperationRegistry.Core.Operations.Select(static descriptor => descriptor.Name).ToArray(), operations);
        foreach (string operation in operations)
        {
            Assert.IsTrue(AgentSchemas.TryGetText("operations/" + operation, out string? text));
            var schema = JsonElement.Parse(text);
            string[] required = [.. schema.GetProperty("required").EnumerateArray().Select(static name => name.GetString()!).Where(static name => name != "op")];
            foreach (JsonProperty member in schema.GetProperty("properties").EnumerateObject().Where(static member => member.Name is not ("op" or "as" or "id" or "overrideLocks")))
            {
                Assert.Contains("`" + member.Name + "`" + (required.Contains(member.Name) ? "* " : " "), sections[operation], operation + " does not list " + member.Name + ".");
            }
        }
    }

    [TestMethod]
    public void TheReference_HasEveryCode()
    {
        string text = File.ReadAllText(Path.Combine(s_references, "lint-codes.md"));
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(s_root, "eng", "diagnostics", "registry.json")));
        string[] codes =
        [
            .. registry.RootElement.GetProperty("codes").EnumerateArray()
                .Where(static code => code.GetProperty("kind").GetString() is "operationError" or "lintRule" && code.GetProperty("status").GetString() == "active")
                .Select(static code => "- `" + code.GetProperty("code").GetString() + "` " + code.GetProperty("name").GetString()),
        ];

        Assert.IsGreaterThan(100, codes.Length);
        Assert.AreEqual(string.Empty, string.Join("; ", codes.Where(code => !text.Contains(code, StringComparison.Ordinal))));
    }

    [TestMethod]
    [DynamicData(nameof(Written))]
    public void AFile_NamesOnlyWhatExists(string file)
    {
        string text = File.ReadAllText(Path.Combine(s_root, file)).ReplaceLineEndings("\n");

        Assert.AreEqual(string.Empty, string.Join("; ", Unknown(text, Path.GetDirectoryName(Path.Combine(s_root, file))!)), file);
    }

    [TestMethod]
    public void EveryFile_IsChecked()
    {
        Assert.Contains("agents/skills/powersharp/SKILL.md", Written.ToArray());
        Assert.Contains("agents/copilot/powersharp.instructions.md", Written.ToArray());
        Assert.IsGreaterThanOrEqualTo(10, Written.Count());
    }

    // The check finds a renamed operation, member, tool, type, method, package and file, and nothing in what is right.
    [TestMethod]
    [DataRow("Use `setTextt`.", "setTextt")]
    [DataRow("Send `\"dryRunn\": true`.", "dryRunn")]
    [DataRow("Send `{\"hints\":\"bullets\"}`.", "hints")]
    [DataRow("Call `render_slides`.", "render_slides")]
    [DataRow("Write `Length.FromInch(2)`.", "Length.FromInch")]
    [DataRow("Write `new SaveOption { ... }`.", "SaveOption")]
    [DataRow("Write `deck.Describes()`.", "Describes")]
    [DataRow("It needs `PowerSharp.Export.Pdfs`.", "PowerSharp.Export.Pdfs")]
    [DataRow("See `docs/llms-all.txt`.", "docs/llms-all.txt")]
    [DataRow("See [this](references/none.md).", "references/none.md")]
    [DataRow("```csharp\nvar agent = AgentSkills.Files;\n```", "AgentSkills.Files")]
    [DataRow("`setText` with `expectText`, `\"dryRun\": true`, `render_slide`, `Length.FromInches(2)`, `deck.Describe().ToJson()` and `PowerSharp.Export.Pdf`.", "")]
    public void TheCheck_FindsWhatDoesNotExist(string text, string unknown)
    {
        Assert.AreEqual(unknown, string.Join("; ", Unknown(text, s_root)));
    }

    private static Dictionary<string, string> Sections(string text)
    {
        return text.Split("\n### ").Skip(1).ToDictionary(static section => section[..section.IndexOf('\n', StringComparison.Ordinal)], static section => section, StringComparer.Ordinal);
    }

    private static IEnumerable<string> Unknown(string text, string folder)
    {
        Vocabulary known = s_vocabulary.Value;
        var unknown = new List<string>();
        foreach (Match fence in Fence().Matches(text))
        {
            if (fence.Groups["language"].Value == "csharp")
            {
                unknown.AddRange(known.UnknownInCode(CSharpText().Replace(fence.Groups["code"].Value, " ")));
            }
        }

        string prose = Fence().Replace(text, string.Empty);
        unknown.AddRange(Link().Matches(prose)
            .Select(static link => link.Groups["target"].Value.Split('#')[0])
            .Where(target => target.Length > 0 && !target.Contains("://", StringComparison.Ordinal) && !Path.Exists(Path.Combine(folder, target))));
        foreach (Match span in Span().Matches(prose))
        {
            unknown.AddRange(known.UnknownIn(span.Groups["code"].Value, folder));
        }

        return unknown.Distinct(StringComparer.Ordinal);
    }

    [GeneratedRegex("^```(?<language>\\w*)[^\\n]*\\n(?<code>.*?)^?```[ ]*$", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex Fence();

    [GeneratedRegex(@"`(?<code>[^`\n]+)`")]
    private static partial Regex Span();

    [GeneratedRegex(@"\]\((?<target>[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex("\"(\\\\.|[^\"\\\\])*\"|//[^\\n]*")]
    private static partial Regex CSharpText();

    /// <summary>The names that the instructions can use.</summary>
    private sealed partial class Vocabulary
    {
        private readonly string _root;

        // Members and values of every published schema, and the arguments and tools of the server.
        private readonly HashSet<string> _json = new(StringComparer.Ordinal);
        private readonly HashSet<string> _tools = new(StringComparer.Ordinal);

        // Types and members by their names, and each member with its type.
        private readonly HashSet<string> _api = new(StringComparer.Ordinal);
        private readonly HashSet<string> _pairs = new(StringComparer.Ordinal);

        public Vocabulary(string root)
        {
            _root = root;
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, "schemas"), "*.json", SearchOption.AllDirectories))
            {
                using var schema = JsonDocument.Parse(File.ReadAllText(file));
                AddSchema(schema.RootElement);
            }

            string catalog = File.ReadAllText(Path.Combine(root, "docs", "mcp", "tool-catalog.md"));
            _tools.UnionWith(ToolHeading().Matches(catalog).Select(static match => match.Groups[1].Value));
            _json.UnionWith(ToolArgument().Matches(catalog).Select(static match => match.Groups[1].Value));
            foreach (string file in Directory.EnumerateDirectories(Path.Combine(root, "src")).SelectMany(static folder => Directory.EnumerateFiles(folder, "PublicAPI.*.txt")))
            {
                foreach (string line in File.ReadLines(file))
                {
                    AddApi(line);
                }
            }
        }

        public IEnumerable<string> UnknownIn(string span, string folder)
        {
            if (s_foreign.Contains(span) || Reference().IsMatch(span) || span.StartsWith("dotnet ", StringComparison.Ordinal))
            {
                return [];
            }

            // An install target is on the computer of the reader.
            if (PathName().IsMatch(span))
            {
                string[] places = [folder, _root, Path.Combine(_root, "docs"), Path.Combine(_root, "agents"), Path.Combine(_root, "agents", "skills", "powersharp", "references")];
                return span[0] is '.' or '~' || places.Any(place => Path.Exists(Path.Combine(place, span))) ? [] : [span];
            }

            if (span[0] is '"' or '{')
            {
                return JsonMember().Matches(span).Select(static match => match.Groups[1].Value).Where(name => !_json.Contains(name));
            }

            return SnakeCase().IsMatch(span) ? _tools.Contains(span) ? [] : [span]
                : Word().IsMatch(span) ? _json.Contains(span) ? [] : [span]
                : UnknownInCode(span);
        }

        // Only names that start with a capital are looked at: the others are variables and keywords.
        public IEnumerable<string> UnknownInCode(string code)
        {
            foreach (Match match in Name().Matches(code))
            {
                string name = match.Value;
                string[] parts = name.Split('.');
                if (parts[0] == "PowerSharp")
                {
                    if (!Directory.Exists(Path.Combine(_root, "src", name)))
                    {
                        yield return name;
                    }
                }
                else if (!s_foreign.Contains(parts[0]) && (parts.Length == 1 ? !_api.Contains(name) : !_pairs.Contains(parts[0] + "." + parts[1])))
                {
                    yield return name;
                }
            }
        }

        private void AddSchema(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in element.EnumerateArray())
                {
                    AddSchema(item);
                }
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    switch (property.Name)
                    {
                        case "properties" when property.Value.ValueKind == JsonValueKind.Object:
                            _json.UnionWith(property.Value.EnumerateObject().Select(static member => member.Name));
                            break;
                        case "enum" when property.Value.ValueKind == JsonValueKind.Array:
                            _json.UnionWith(property.Value.EnumerateArray().Where(static value => value.ValueKind == JsonValueKind.String).Select(static value => value.GetString()!));
                            break;
                        case "const" when property.Value.ValueKind == JsonValueKind.String:
                            _ = _json.Add(property.Value.GetString()!);
                            break;
                        default:
                            break;
                    }

                    AddSchema(property.Value);
                }
            }
        }

        // "static A.B.Type.Member(string! x) -> void": the name ends before its parameters, its type arguments or its result.
        private void AddApi(string line)
        {
            string name = ApiModifier().Replace(line.Replace("~", string.Empty, StringComparison.Ordinal), string.Empty);
            int end = name.AsSpan().IndexOfAny("( ");
            name = TypeArguments().Replace(end < 0 ? name : name[..end], string.Empty);
            string[] parts = [.. name.Split('.').Where(static part => part is not ("get" or "set" or "init"))];
            if (parts.Length > 1)
            {
                _ = _api.Add(parts[^1]);
                _ = _api.Add(parts[^2]);
                _ = _pairs.Add(parts[^2] + "." + parts[^1]);
            }
        }

        [GeneratedRegex("^### `([a-z_]+)`", RegexOptions.Multiline)]
        private static partial Regex ToolHeading();

        [GeneratedRegex(@"^\| `(\w+)` \|", RegexOptions.Multiline)]
        private static partial Regex ToolArgument();

        [GeneratedRegex("^((static|const|abstract|virtual|override|readonly|implicit|explicit) )+")]
        private static partial Regex ApiModifier();

        [GeneratedRegex("<[^.]*?>")]
        private static partial Regex TypeArguments();

        // A ref, an alias or a tag of another format.
        [GeneratedRegex(@"^(\$\w+|#|</?\w+>|""\d+(in|pt|cm)""|(slide|layout|master|notes)[:#].+)$")]
        private static partial Regex Reference();

        [GeneratedRegex(@"^[.~]?[\w./-]*(/[\w./-]*|\.(md|txt|json))$")]
        private static partial Regex PathName();

        [GeneratedRegex(@"""(\w+)""\s*:")]
        private static partial Regex JsonMember();

        [GeneratedRegex("^[a-z]+(_[a-z]+)+$")]
        private static partial Regex SnakeCase();

        [GeneratedRegex(@"^[a-z]\w*$")]
        private static partial Regex Word();

        [GeneratedRegex(@"(?<![\w.])[A-Z]\w*(\.[A-Z]\w*)*|(?<=\.)[A-Z]\w*(\.[A-Z]\w*)*")]
        private static partial Regex Name();
    }
}
