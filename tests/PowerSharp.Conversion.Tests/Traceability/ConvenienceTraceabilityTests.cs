// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Conversion.Tests.Traceability;

/// <summary>
/// Requirement traceability of chapter 34 (T34.12.01, TR-LOW-001): each FR, RR and IR row of the sections 4, 7 and 12 is cited by the <c>[Requirement]</c> attribute of a test. A row may be uncited only
/// while a task that names it is open in the backlog. The rows about the shape of the API, which no test of a feature covers, are checked here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-LOW-001")]
public sealed partial class ConvenienceTraceabilityTests
{
    private const string Chapter = "34-convenience-apis.md";

    private static readonly Assembly s_conversion = typeof(Converter).Assembly;

    // The public classes that are neither static nor records. The probe implements an interface of the import with a cache of its own.
    private static readonly Type[] s_classes = [typeof(PresentationText), typeof(ExportOperations), typeof(RenderingFidelityProbe)];

    [GeneratedRegex(@"^\| (?<id>(FR|RR|IR)-LOW-\d{3}) \|")]
    private static partial Regex Row();

    [GeneratedRegex("Requirement\\(\"(?<id>(FR|RR|IR)-LOW-\\d{3})\"")]
    private static partial Regex Citation();

    [GeneratedRegex(@"(?<area>(FR|RR|IR)-LOW)-(?<from>\d{3})(\.\.((FR|RR|IR)-LOW-)?(?<to>\d{3}))?")]
    private static partial Regex Ids();

    [TestMethod]
    [Timeout(30_000, CooperativeCancellation = true)]
    public void EveryRowOfTheChapter_IsCited_OrHasAnOpenTask()
    {
        string root = CorpusApi.Default.RepositoryRoot;
        List<string> rows = Rows(File.ReadLines(Path.Combine(root, "docs", "spec", Chapter)));
        var cited = new HashSet<string>(StringComparer.Ordinal);
        foreach (string file in Sources(Path.Combine(root, "tests")))
        {
            cited.UnionWith(Citation().Matches(File.ReadAllText(file)).Select(static match => match.Groups["id"].Value));
        }

        HashSet<string> open = OpenRows(Directory.GetFiles(Path.Combine(root, "docs", "backlog"), "E*.md").SelectMany(File.ReadLines));

        Assert.IsGreaterThan(80, rows.Count);
        Assert.AreEqual(string.Empty, string.Join(' ', rows.Where(id => !cited.Contains(id) && !open.Contains(id))));
    }

    // The negative fixture: rows of other sections do not count, and only a task that is not done excuses a row.
    [TestMethod]
    public void TheReaders_FindTheRowsOfThreeSectionsAndOfOpenTasks()
    {
        string[] chapter = ["## 4. Functional", "| FR-LOW-001 | a |", "| NFR-LOW-001 | a |", "## 7. Rendering", "| RR-LOW-001 | a |", "## 10. Test", "| FR-LOW-009 | a |", "## 12. AI", "| FR-LOW-200 | a |"];
        string[] backlog = ["#### T1", "- Status: done", "- Spec: FR-LOW-001..003", "#### T2", "- Status: todo", "- Spec: FR-LOW-003, RR-LOW-001..RR-LOW-002", "### S1", "- Status: todo", "- Spec: FR-LOW-200"];

        Assert.AreEqual("FR-LOW-001 RR-LOW-001 FR-LOW-200", string.Join(' ', Rows(chapter)));
        Assert.AreEqual("FR-LOW-003 RR-LOW-001 RR-LOW-002", string.Join(' ', OpenRows(backlog).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    [Requirement("IR-LOW-001")]
    public void EntryPoints_AreStaticClasses_AndTheModelDoesNotReferToThem()
    {
        // A public type is a static class, or data: a value, a record, or the text that an extraction gives. ExportOperations is no entry point: it is what an agent host gets for the
        // interface of chapter 38.
        string[] others =
        [
            .. PublicTypes().Where(static type => !IsStatic(type) && !type.IsValueType && !type.IsSubclassOf(typeof(Delegate)) && !IsRecord(type) && !s_classes.Contains(type))
                .Select(static type => type.FullName!),
        ];
        Assert.IsEmpty(others, string.Join(' ', others));

        Assembly[] below = [typeof(Presentation).Assembly, typeof(Primitives.Length).Assembly, typeof(Rendering.RenderOptions).Assembly];
        foreach (Assembly assembly in below)
        {
            Assert.DoesNotContain(s_conversion.GetName().Name, assembly.GetReferencedAssemblies().Select(static name => name.Name).ToArray(), assembly.GetName().Name);
        }
    }

    [TestMethod]
    [Requirement("IR-LOW-002")]
    public void OptionsAndResults_AreSealedRecords_AndTheContextsAreReadOnlyRecordStructs()
    {
        Type[] contexts = [typeof(SlideSelection), typeof(SlideOutputContext), typeof(SlideItem), typeof(PageItem<SlideMaster>).GetGenericTypeDefinition(), typeof(ShapeItem), typeof(ParagraphItem), typeof(RunItem)];
        foreach (Type type in PublicTypes().Where(static type => !type.IsEnum && !IsStatic(type) && !type.IsSubclassOf(typeof(Delegate)) && !s_classes.Contains(type)))
        {
            bool isContext = contexts.Contains(type);
            Assert.AreEqual(isContext, type.IsValueType, type.Name);
            Assert.IsTrue(type.IsSealed && IsRecord(type), type.Name + " is not a sealed record.");
            Assert.AreEqual(isContext, type.GetCustomAttributes().Any(static attribute => attribute.GetType().Name == "IsReadOnlyAttribute"), type.Name);
        }
    }

    [TestMethod]
    [Requirement("IR-LOW-003")]
    public void OutputNamer_IsTheOnlyDelegateType()
    {
        Assert.AreEqual(nameof(OutputNamer), string.Join(' ', PublicTypes().Where(static type => type.IsSubclassOf(typeof(Delegate))).Select(static type => type.Name)));

        foreach (Type type in PublicTypes().Where(static type => !type.IsSubclassOf(typeof(Delegate))))
        {
            foreach (ParameterInfo parameter in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).SelectMany(static method => method.GetParameters()))
            {
                if (parameter.ParameterType.IsSubclassOf(typeof(Delegate)) && parameter.ParameterType != typeof(OutputNamer))
                {
                    Assert.IsTrue(
                        parameter.ParameterType.Namespace == "System" && Regex.IsMatch(parameter.ParameterType.Name, "^(Action|Func)(`|$)", RegexOptions.CultureInvariant),
                        type.Name + "." + parameter.Member.Name + ": " + parameter.ParameterType.Name);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("IR-LOW-004")]
    public void OptionsOfAnExporter_AreTheRecordOfItsAssembly()
    {
        // What the chapter defines itself: the text extraction has no exporter.
        string[] own =
        [
            .. typeof(ConvertOptions).GetProperties().Select(static property => Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType)
                .Where(static type => type.Name.EndsWith("Options", StringComparison.Ordinal) && type.Assembly == s_conversion)
                .Select(static type => type.Name),
        ];
        Assert.AreEqual(nameof(TextExtractionOptions), string.Join(' ', own));

        var elsewhere = AppDomain.CurrentDomain.GetAssemblies()
            .Where(static assembly => assembly != s_conversion && assembly.GetName().Name is { } name && (name.StartsWith("PowerSharp.Export.", StringComparison.Ordinal) || name == "PowerSharp.Rendering") && !name.Contains("Test", StringComparison.Ordinal))
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.Name.EndsWith("Options", StringComparison.Ordinal))
            .Select(static type => type.Name)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("PdfExportOptions", elsewhere);
        Assert.AreEqual(string.Empty, string.Join(' ', PublicTypes().Select(static type => type.Name).Where(elsewhere.Contains)));
    }

    // Nothing of the assembly refers to a type that draws: the pages come from the exporters and from the renderer.
    [TestMethod]
    [Requirement("RR-LOW-001")]
    public void TheAssembly_RefersToNoTypeThatDraws()
    {
        using var file = new PEReader(File.OpenRead(s_conversion.Location));
        MetadataReader metadata = file.GetMetadataReader();
        string[] graphics =
        [
            .. metadata.TypeReferences.Select(metadata.GetTypeReference)
                .Select(type => metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name))
                .Where(static name => name.StartsWith("PowerSharp.Graphics.", StringComparison.Ordinal) || name.StartsWith("PowerSharp.Rendering.Scene", StringComparison.Ordinal))
                .Where(static name => !name.StartsWith("PowerSharp.Graphics.Paths.", StringComparison.Ordinal)),
        ];

        // The paths belong to ShapePathConversions (FR-LOW-107), which draws nothing.
        Assert.AreEqual(string.Empty, string.Join(' ', graphics));
    }

    private static List<string> Rows(IEnumerable<string> lines)
    {
        var rows = new List<string>();
        bool counts = false;
        foreach (string line in lines)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                counts = line[3..].Split('.')[0] is "4" or "7" or "12";
            }
            else if (counts && Row().Match(line) is { Success: true } row)
            {
                rows.Add(row.Groups["id"].Value);
            }
        }

        return rows;
    }

    private static HashSet<string> OpenRows(IEnumerable<string> backlog)
    {
        var open = new HashSet<string>(StringComparer.Ordinal);
        bool isTask = false;
        string? status = null;
        foreach (string line in backlog)
        {
            if (line.StartsWith('#'))
            {
                isTask = line.StartsWith("#### T", StringComparison.Ordinal);
                status = null;
            }
            else if (isTask && line.StartsWith("- Status: ", StringComparison.Ordinal))
            {
                status = line["- Status: ".Length..];
            }
            else if (isTask && status is not (null or "done") && line.StartsWith("- Spec: ", StringComparison.Ordinal))
            {
                foreach (Match match in Ids().Matches(line))
                {
                    int from = int.Parse(match.Groups["from"].Value, CultureInfo.InvariantCulture);
                    int to = match.Groups["to"].Success ? int.Parse(match.Groups["to"].Value, CultureInfo.InvariantCulture) : from;
                    open.UnionWith(Enumerable.Range(from, to - from + 1).Select(number => match.Groups["area"].Value + "-" + number.ToString("D3", CultureInfo.InvariantCulture)));
                }
            }
        }

        return open;
    }

    private static IEnumerable<string> Sources(string folder)
    {
        char separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(separator + "obj" + separator, StringComparison.Ordinal) && !file.Contains(separator + "bin" + separator, StringComparison.Ordinal));
    }

    private static Type[] PublicTypes()
    {
        return s_conversion.GetExportedTypes();
    }

    private static bool IsStatic(Type type)
    {
        return type.IsAbstract && type.IsSealed;
    }

    private static bool IsRecord(Type type)
    {
        return type.GetMethod("PrintMembers", BindingFlags.NonPublic | BindingFlags.Instance) is not null;
    }
}
