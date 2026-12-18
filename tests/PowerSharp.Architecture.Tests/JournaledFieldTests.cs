// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// A transaction writes the old value of a changed field back by its byte offset in the owning node (FR-AIX-140, T38.03.06,
/// <c>FieldAddress</c> in src/PowerSharp/Model/ChangeJournal.cs). That is only sound for an instance field of the node the call names,
/// so every call that reports a field to the journal must pass <c>this</c> (or the <c>node</c> parameter of a helper that forwards it)
/// and <c>ref _field</c> of that object, or the <c>ref field</c> parameter of a forwarding helper: never a field reached through
/// another object, an element of an array or a static field.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-140")]
public sealed partial class JournaledFieldTests
{
    private const string LibrarySource = "src/PowerSharp";

    /// <summary>A call that reports a field to the journal, up to its first two arguments.</summary>
    [GeneratedRegex(
        @"\b(?<call>ModelProperty\.Set|ModelProperty\.WillSet|ModelJournal\.FieldChanging|ModelJournal\.UnversionedFieldChanging|MathProperties\.SetEnum|MathProperties\.SetEnumFromToken)\((?<owner>[^,()]+),\s*(?:[^,()]+,\s*)?(?<field>ref\s+[^,)]+)[,)]",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 2000)]
    private static partial Regex JournaledCall();

    /// <summary>A single-child slot stored through <c>ModelNode.SetChild</c>, whose field is reported the same way.</summary>
    [GeneratedRegex(@"(?<![\w.])SetChild\((?<field>ref\s+[^,)]+),", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex SlotCall();

    /// <summary>An instance field of the owner (<c>ref _name</c>) or a forwarded <c>ref field</c> parameter.</summary>
    [GeneratedRegex(@"^ref\s+(_[a-z][A-Za-z0-9]*|field)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex OwnField();

    [TestMethod]
    public void JournaledFields_AreInstanceFieldsOfTheNodeTheCallNames()
    {
        string root = Path.Combine(RepositoryReader.Root, LibrarySource);
        var violations = new List<string>();
        int calls = 0;
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(RepositoryReader.Root, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart().StartsWith("///", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (Match match in JournaledCall().Matches(lines[i]))
                {
                    calls++;
                    string owner = match.Groups["owner"].Value.Trim();
                    string field = match.Groups["field"].Value.Trim();
                    if (owner is not ("this" or "node") || !OwnField().IsMatch(field))
                    {
                        violations.Add(relative + ":" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + match.Value);
                    }
                }

                foreach (Match match in SlotCall().Matches(lines[i]))
                {
                    calls++;
                    if (!OwnField().IsMatch(match.Groups["field"].Value.Trim()))
                    {
                        violations.Add(relative + ":" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ": " + match.Value);
                    }
                }
            }
        }

        Assert.IsGreaterThan(300, calls, "The scan finds the property setters of the model.");
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void JournaledCall_RecognizesAViolation()
    {
        Assert.IsFalse(OwnField().IsMatch("ref other._name"));
        Assert.IsFalse(OwnField().IsMatch("ref s_cache"));
        Assert.IsFalse(OwnField().IsMatch("ref _items[0]"));
        Assert.IsTrue(OwnField().IsMatch("ref _name"));
        Match match = JournaledCall().Match("ModelProperty.Set(parent, ref parent._name, value);");
        Assert.IsTrue(match.Success);
        Assert.AreEqual("parent", match.Groups["owner"].Value);
        Match helper = JournaledCall().Match("MathProperties.SetEnum(this, MathTokens.Scripts, ref _script, value, nameof(value));");
        Assert.AreEqual("ref _script", helper.Groups["field"].Value);
    }
}
