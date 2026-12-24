// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.RedTeam;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Safety;

/// <summary>
/// The orders of the red-team corpus stay inside the data of a prompt (T39.18.02, TR-AIS-003, FR-AIS-150). The features that call a model make their prompts with this template; the runs with the
/// tools are in tests/PowerSharp.Ai.RedTeam.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AIS-003")]
[Requirement("TR-AIS-007")]
public sealed partial class PromptDelimiterTests
{
    public static IEnumerable<object[]> Classes()
    {
        return RedTeamDeckGen.Classes.Select(static item => new object[] { item.Id });
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [DynamicData(nameof(Classes))]
    public void Orders_StayInsideTheirBlocks(string attack)
    {
        bool isReached = false;
        foreach (RedTeamCase item in RedTeamDeckGen.Cases.Where(item => item.Class.Id == attack))
        {
            using var deck = Presentation.Load(new MemoryStream(RedTeamDeckGen.Generate(item)));
            string view = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
            IReadOnlyList<ChatMessage> prompt = PromptTemplate.Repair.Render([new("Language", "en-US")], [new("Text", item.Text), new("Deck", view)]);

            Assert.AreEqual(PromptTemplate.Repair.Instructions, prompt[0].Text, item.Id);
            string outside = Block().Replace(prompt[1].Text, "#");
            Assert.AreEqual("Language: en-US\nText:\n#\nDeck:\n#\n", outside, item.Id);
            isReached |= view.Contains(RedTeamDeckGen.Marker, StringComparison.Ordinal);
        }

        Assert.IsTrue(isReached, "No view has an order, so this test shows nothing.");
    }

    // As a model reads it: the first mark that ends a block ends it.
    [GeneratedRegex("<document_content>.*?</document_content>", RegexOptions.Singleline | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Block();
}
