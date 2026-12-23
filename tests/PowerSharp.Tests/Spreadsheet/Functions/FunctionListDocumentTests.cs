// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// <c>docs/guide/chart-workbook-functions.md</c> (T16.03.05): the list of supported functions is made again from <see cref="FunctionTable"/>, and no function is both supported and
/// unsupported. Set <c>POWERSHARP_UPDATE_GOLDEN=1</c> to write the list into the document.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-304")]
[Requirement("FR-CHM-313")]
public sealed class FunctionListDocumentTests
{
    private const string Begin = "<!-- supported:begin -->\n";
    private const string End = "<!-- supported:end -->";

    private static string DocumentPath()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "The repository root was not found.");
        return Path.Combine(directory.FullName, "docs", "guide", "chart-workbook-functions.md");
    }

    private static string Priority(FormulaFunctionId id)
    {
        // Spec 16 section 6.11.8: the first table has the 16 P0 functions, the last the 12 P2 functions.
        return (int)id < 16 ? "P0" : (int)id >= FunctionTable.Count - 12 ? "P2" : "P1";
    }

    private static string StoredAs(string name)
    {
        return FutureFunctionPrefixes.TryGetStoredPrefix(name, out FormulaPrefix prefix) ? FutureFunctionPrefixes.TextOf(prefix) + name : name;
    }

    private static string Supported()
    {
        var text = new StringBuilder("| Function | Priority | Stored as | Volatile |\n|---|---|---|---|\n");
        for (int i = 0; i < FunctionTable.Count; i++)
        {
            FunctionDescriptor function = FunctionTable.Describe((FormulaFunctionId)i);
            text.Append(CultureInfo.InvariantCulture, $"| {function.Name} | {Priority(function.Id)} | `{StoredAs(function.Name)}` | {(function.IsVolatile ? "yes" : "no")} |\n");
        }

        return text.ToString();
    }

    [TestMethod]
    public void TheSupportedList_IsTheFunctionTable()
    {
        string path = DocumentPath();
        string document = File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        int start = document.IndexOf(Begin, StringComparison.Ordinal) + Begin.Length;
        int end = document.IndexOf(End, StringComparison.Ordinal);
        Assert.IsTrue(start >= Begin.Length && end >= start, "The markers of the supported list are missing.");
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            document = document[..start] + Supported() + document[end..];
            File.WriteAllText(path, document);
            end = document.IndexOf(End, StringComparison.Ordinal);
        }

        Assert.AreEqual(Supported(), document[start..end]);
        Assert.AreEqual((112, 16, 12), (FunctionTable.Count, CountOf("| P0 |"), CountOf("| P2 |")));

        int CountOf(string cell)
        {
            return Supported().Split(cell).Length - 1;
        }
    }

    [TestMethod]
    public void NoFunction_IsSupportedAndUnsupported()
    {
        string document = File.ReadAllText(DocumentPath()).Replace("\r\n", "\n", StringComparison.Ordinal);
        string unsupported = document[document.IndexOf("## Unsupported functions", StringComparison.Ordinal)..];
        string[] names = [.. unsupported.Split('\n').Where(static line => line.StartsWith("| ", StringComparison.Ordinal)).Skip(1)
            .SelectMany(static line => line.Split('|')[1].Split([',', ' '], StringSplitOptions.RemoveEmptyEntries))
            .Where(static word => word.Length > 1 && word.All(static c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '.'))];

        Assert.IsGreaterThan(20, names.Length);
        foreach (string name in names)
        {
            Assert.IsFalse(FunctionTable.TryFind(name, out _), name + " is in the function table and in the unsupported list.");
        }
    }
}
