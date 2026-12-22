// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>The text options of <see cref="CreateOptions"/> reach the presentation (T11.03.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-140")]
public sealed class TextOptionsEntryPointTests
{
    [TestMethod]
    public void Create_WithTextOptions_AppliesThem()
    {
        var text = new TextOptions { DefaultLanguage = "de-DE" };

        using var presentation = Presentation.Create(new CreateOptions { Text = text });

        Assert.AreSame(text, presentation.TextOptions);
    }
}
