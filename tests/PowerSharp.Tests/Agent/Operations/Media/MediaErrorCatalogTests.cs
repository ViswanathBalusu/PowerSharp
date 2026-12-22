// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Tests.Agent.Operations.Media;

/// <summary>PSA1501 to PSA1517 are registered operation errors (T15.17.01, spec 15 section 12.4).</summary>
[TestClass]
public sealed class MediaErrorCatalogTests
{
    [TestMethod]
    public void EveryMediaCode_IsInTheCatalog()
    {
        for (int number = 1501; number <= 1517; number++)
        {
            string code = "PSA" + number.ToString(CultureInfo.InvariantCulture);

            Assert.IsTrue(PsaCodes.TryGet(code, out _), code);
        }
    }
}
