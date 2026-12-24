// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The public API of the shapes namespaces is documented: every entry has a summary and every type names the ECMA-376 elements that it maps to
/// (IR-SHP-012, T09.27.01). A member without any comment fails the build already (CS1591); this catches a comment without a summary.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-SHP-012")]
public sealed class ShapeDocumentationTests
{
    [TestMethod]
    public void EveryShapeType_HasSummariesAndNamesItsElements()
    {
        var documented = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "PowerSharp.xml"))
            .Descendants("member")
            .ToDictionary(static member => (string)member.Attribute("name")!, StringComparer.Ordinal);
        Type[] types = [.. typeof(Shape).Assembly.GetExportedTypes().Where(static type => type.Namespace is { } name && (name == "PowerSharp.Shapes" || name.StartsWith("PowerSharp.Shapes.", StringComparison.Ordinal)))];
        Assert.IsGreaterThan(50, types.Length);
        string[] names = [.. types.Select(static type => type.FullName!.Replace('+', '.'))];

        string[] uncited = [.. names.Where(name => !documented.TryGetValue("T:" + name, out XElement? comment) || !comment.Value.Contains("ECMA-376", StringComparison.Ordinal))];
        string[] unsummarized = [.. documented
            .Where(entry => names.Any(name => entry.Key.AsSpan(2).StartsWith(name, StringComparison.Ordinal) && (entry.Key.Length == name.Length + 2 || entry.Key[name.Length + 2] == '.')))
            .Where(static entry => entry.Value.Element("summary") is null && entry.Value.Element("inheritdoc") is null)
            .Select(static entry => entry.Key)];

        Assert.IsEmpty(uncited, "Types without an ECMA-376 element: " + string.Join(", ", uncited));
        Assert.IsEmpty(unsummarized, "Entries without a summary: " + string.Join(", ", unsummarized));
    }
}
