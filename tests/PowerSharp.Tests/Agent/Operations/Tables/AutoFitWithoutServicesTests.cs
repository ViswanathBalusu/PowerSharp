// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-420")]
public sealed class AutoFitWithoutServicesTests
{
    [TestMethod]
    public void WithoutLayoutServices_IsRefused()
    {
        (Presentation deck, Table table) = Deck();

        OpError error = Fails(deck, new AutoFitTableOperation { Target = Ref(table) }, "PSA1311");

        StringAssert.Contains(error.Message, "PowerSharp.Rendering", StringComparison.Ordinal);
        deck.Dispose();
    }
}
