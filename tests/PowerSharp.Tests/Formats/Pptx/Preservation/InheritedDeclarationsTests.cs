// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>The declarations that kept XML repeats are left out, and nothing else changes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-414")]
public sealed class InheritedDeclarationsTests
{
    private static readonly Dictionary<string, string> s_scope = new() { ["a"] = "urn:a", ["e"] = "urn:x&y" };

    [TestMethod]
    [DataRow("<a:b/>", "<a:b/>", DisplayName = "no declaration")]
    [DataRow("<a:b xmlns:a=\"urn:a\" c=\"1\"/>", "<a:b c=\"1\"/>", DisplayName = "in scope")]
    [DataRow("<a:b xmlns:a=\"urn:other\"/>", "<a:b xmlns:a=\"urn:other\"/>", DisplayName = "another namespace")]
    [DataRow("<a:b xmlns:a='urn:a'\n  c = '>' />", "<a:b\n  c = '>' />", DisplayName = "quotes and white space")]
    [DataRow("<n:b xmlns:n=\"urn:n\"><n:c xmlns:n=\"urn:n\"/><n:c xmlns:n=\"urn:n\">t</n:c></n:b>", "<n:b xmlns:n=\"urn:n\"><n:c/><n:c>t</n:c></n:b>", DisplayName = "repeated on children")]
    [DataRow("<x><n:c xmlns:n=\"urn:n\"/><n:c xmlns:n=\"urn:n\"/></x>", "<x><n:c xmlns:n=\"urn:n\"/><n:c xmlns:n=\"urn:n\"/></x>", DisplayName = "siblings do not inherit")]
    [DataRow("<x xmlns:a=\"urn:o\"><a:c xmlns:a=\"urn:a\"/></x><a:d xmlns:a=\"urn:a\"/>", "<x xmlns:a=\"urn:o\"><a:c xmlns:a=\"urn:a\"/></x><a:d/>", DisplayName = "a prefix that is bound again and back")]
    [DataRow("<x xmlns=\"\"><y xmlns=\"urn:d\"><z xmlns=\"urn:d\"/><w xmlns=\"\"/></y></x>", "<x><y xmlns=\"urn:d\"><z/><w xmlns=\"\"/></y></x>", DisplayName = "the default namespace")]
    [DataRow("<e:x xmlns:e=\"urn:x&amp;y\"/>", "<e:x/>", DisplayName = "an escaped name")]
    [DataRow("<x><!-- <y xmlns:a=\"urn:a\"> --><![CDATA[<y xmlns:a=\"urn:a\">]]><?p <y xmlns:a=\"urn:a\"?></x>", "<x><!-- <y xmlns:a=\"urn:a\"> --><![CDATA[<y xmlns:a=\"urn:a\">]]><?p <y xmlns:a=\"urn:a\"?></x>", DisplayName = "text that looks like a tag")]
    [DataRow("<x xmlnsa=\"urn:a\" b=\"xmlns:a='urn:a'\"/>", "<x xmlnsa=\"urn:a\" b=\"xmlns:a='urn:a'\"/>", DisplayName = "attributes that look like a declaration")]
    public void OnlyInheritedDeclarations_AreLeftOut(string text, string expected)
    {
        Assert.AreEqual(expected, InheritedDeclarations.Remove(text, static prefix => s_scope.GetValueOrDefault(prefix)));
        Assert.AreEqual(expected, InheritedDeclarations.Remove(expected, static prefix => s_scope.GetValueOrDefault(prefix)));
    }
}
