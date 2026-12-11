// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using static PowerSharp.Packaging.Tests.Xml.XmlAttackFixtures;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// The safe XML attack suite (T06.06.09, TR-PKG-014, NFR-NFR-171): the classic attacks on XML parsers, thrown at the readers that
/// <see cref="SafeXml"/> creates. Each attack must fail or degrade with its documented error (the XML error of a prohibited DTD, an
/// undeclared entity or a malformed part, PS0511 for a limit, <see cref="CorruptDocumentException"/> for a forbidden character that is
/// not recovered), inside a time bound and an allocation bound, and must never open a file or a connection. The payloads that point at
/// a target use a canary file that is held open and a listener on the loopback address, and the tests assert that neither was touched;
/// the controls show that a permissive reader does go and fetch the same payloads, so that the traps are not vacuous.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-014")]
[Requirement("NFR-NFR-171")]
public sealed class XmlAttackTests
{
    private static readonly SafeXmlReaderOptions s_ignoreDtd = new(XmlDtdPolicy.Ignore);

    private static readonly SafeXmlReaderOptions s_noRecovery = SafeXmlReaderOptions.Default with { RecoverInvalidCharacters = false };

    private static readonly string[] s_limitExceeded = ["PS0511"];

    private static readonly string[] s_recovered = ["PS0692"];

    private static readonly string[] s_ps0690 = ["PS0690"];

    private static readonly string[] s_ps0691 = ["PS0691"];

    private static readonly string[] s_ps0691And0692 = ["PS0691", "PS0692"];

    private static readonly string[] s_resolvedShapes = ["general-entity", "external-subset", "public-id-as-path", "parameter-entity"];

    private static readonly string[] s_includeTrace =
    [
        "XmlDeclaration:xml",
        "ProcessingInstruction:xml-stylesheet",
        "Element:root",
        "Element:xi:include",
        "Element:xi:fallback",
        "Text:",
        "EndElement:xi:fallback",
        "EndElement:xi:include",
        "Element:xi:include",
        "Element:xsl:import",
        "ProcessingInstruction:php",
        "EndElement:root",
    ];

    // ---- Data ----

    /// <summary>Every shape of external reference against every target.</summary>
    public static IEnumerable<(string Shape, string Target)> AllReferences =>
        from shape in Shapes
        from target in Targets
        select (shape, target);

    /// <summary>The shapes that a permissive reader resolves (an unparsed entity is never read, and an external entity may not be in an attribute).</summary>
    public static IEnumerable<(string Shape, string Target)> ResolvedReferences =>
        from shape in s_resolvedShapes
        from target in Targets
        where !(shape == "public-id-as-path" && target == "unc-path") // a backslash is not a character of a public identifier
        select (shape, target);

    /// <summary>The documents of the entity-expansion attacks.</summary>
    public static IEnumerable<string> ExpansionAttacks =>
    [
        "billion-laughs",
        "billion-laughs-14-levels",
        "quadratic-blowup",
        "recursive-entities",
        "parameter-entity-bomb",
        "entity-declaration-flood",
    ];

    private static string ExpansionAttack(string name)
    {
        return name switch
        {
            "billion-laughs" => BillionLaughs(),
            "billion-laughs-14-levels" => BillionLaughs(14),
            "quadratic-blowup" => QuadraticBlowup(entityLength: 50_000, references: 50_000),
            "recursive-entities" => "<!DOCTYPE a [<!ENTITY x \"&y;\"><!ENTITY y \"&x;\">]><a>&x;</a>",
            "parameter-entity-bomb" =>
                "<!DOCTYPE a [<!ENTITY % a \"aaaaaaaaaa\"><!ENTITY % b \"%a;%a;%a;%a;%a;%a;%a;%a;%a;%a;\">"
                + "<!ENTITY % c \"%b;%b;%b;%b;%b;%b;%b;%b;%b;%b;\"><!ENTITY % d \"%c;%c;%c;%c;%c;%c;%c;%c;%c;%c;\">"
                + "<!ENTITY e \"%d;%d;%d;%d;%d;%d;%d;%d;%d;%d;\">%d;]><a>&e;</a>",
            "entity-declaration-flood" => EntityDeclarationFlood(100_000),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown attack."),
        };
    }

    private static string EntityDeclarationFlood(int count)
    {
        var builder = new StringBuilder("<!DOCTYPE a [");
        for (int i = 0; i < count; i++)
        {
            builder.Append("<!ENTITY e").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" \"v\">");
        }

        return builder.Append("]><a>&e0;</a>").ToString();
    }

    private static string Attributes(int count, string prefix = "a")
    {
        var builder = new StringBuilder(count * 12);
        for (int i = 0; i < count; i++)
        {
            builder.Append(' ').Append(prefix).Append(i.ToString(CultureInfo.InvariantCulture)).Append("=\"v\"");
        }

        return builder.ToString();
    }

    // ---- Controls: the payloads are real attacks and the traps see them ----

    [TestMethod]
    [DynamicData(nameof(ResolvedReferences), DynamicDataDisplayName = nameof(DisplayName), DynamicDataDisplayNameDeclaringType = typeof(XmlAttackFixtures))]
    public void Control_PermissiveReader_AsksToResolveTheTarget(string shape, string targetName)
    {
        using var trap = new CanaryTrap();
        using var resolver = new ProbingResolver();
        string target = trap.Target(targetName);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = resolver, MaxCharactersFromEntities = 0 };

        using var reader = XmlReader.Create(new StringReader(Payload(shape, target)), settings);
        while (reader.Read())
        {
        }

        string expected = new Uri(target).AbsoluteUri;
        Assert.IsTrue(resolver.Requests.Any(request => request.AbsoluteUri == expected), "The permissive reader never asked for " + expected);
        if (targetName == "http")
        {
            Assert.IsTrue(trap.WasContacted, "The listener does not see a connection, so the trap proves nothing.");
        }

        if (targetName == "file" && OperatingSystem.IsWindows())
        {
            // The held file shows an open attempt as a sharing violation; other platforms lock files by advice only.
            Assert.AreEqual(1, resolver.CanaryOpenAttempts, "The held canary does not show an attempt to open it, so the trap proves nothing.");
        }
    }

    [TestMethod]
    public void Control_EntityExpansionLimitOfTheSettings_StopsABombEvenWhenADtdIsParsed()
    {
        // Defence in depth: should DTD processing ever be switched on, MaxCharactersFromEntities (1) stops the expansion at once.
        XmlReaderSettings settings = SafeXml.CreateReaderSettings(SafeXmlReaderOptions.Default, ResourceLimits.Server);
        settings.DtdProcessing = DtdProcessing.Parse;
        long before = GC.GetAllocatedBytesForCurrentThread();

        XmlException exception = Assert.ThrowsExactly<XmlException>(() =>
        {
            using var reader = XmlReader.Create(new StringReader(BillionLaughs()), settings);
            while (reader.Read())
            {
                _ = reader.HasValue ? reader.Value : null;
            }
        });

        Assert.Contains("MaxCharactersFromEntities", exception.Message);
        Assert.IsLessThan(EarlyFailureAllocation, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // ---- DTDs and external references ----

    [TestMethod]
    [DynamicData(nameof(AllReferences), DynamicDataDisplayName = nameof(DisplayName), DynamicDataDisplayNameDeclaringType = typeof(XmlAttackFixtures))]
    public void Read_ExternalReferenceUnderProhibit_FailsWithAnXmlErrorAndTouchesNothing(string shape, string targetName)
    {
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(Payload(shape, trap.Target(targetName))), scope);

        XmlException exception = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.Contains("DTD", exception.Message);
        trap.AssertUntouched(outcome);
    }

    [TestMethod]
    [DynamicData(nameof(AllReferences), DynamicDataDisplayName = nameof(DisplayName), DynamicDataDisplayNameDeclaringType = typeof(XmlAttackFixtures))]
    public void Read_ExternalReferenceUnderIgnore_IsSkippedOrFailsAndTouchesNothing(string shape, string targetName)
    {
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(Payload(shape, trap.Target(targetName))), scope, s_ignoreDtd);

        if (shape is "general-entity" or "attribute-entity")
        {
            // The declaration is skipped, so the entity is undeclared and the reference to it is an error.
            XmlException exception = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
            Assert.Contains("xxe", exception.Message);
        }
        else
        {
            outcome.AssertRead(EarlyFailureAllocation);
            Assert.AreEqual("Element:a|", outcome.Trace);
        }

        trap.AssertUntouched(outcome);
    }

    [TestMethod]
    [DataRow(nameof(XmlDtdPolicy.Prohibit))]
    [DataRow(nameof(XmlDtdPolicy.Ignore))]
    public void Read_OutOfBandExfiltration_NeitherReadsTheCanaryNorSendsItAnywhere(string policy)
    {
        // The parameter-entity chain that reads a local file into a second declaration that fetches a URL with the content in it.
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!DOCTYPE a [<!ENTITY % file SYSTEM \"" + trap.Target("file") + "\">"
            + "<!ENTITY % eval \"<!ENTITY &#x25; exfil SYSTEM '" + trap.Target("http") + "/?d=%file;'>\">%eval;%exfil;]><a>&exfil;</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope, new SafeXmlReaderOptions(Enum.Parse<XmlDtdPolicy>(policy)));

        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        trap.AssertUntouched(outcome);
    }

    [TestMethod]
    [DataRow("<!DOCTYPE a [<!ELEMENT a ANY>]><a/>", DisplayName = "internal subset")]
    [DataRow("<!DOCTYPE a><a/>", DisplayName = "no subset")]
    [DataRow("<!DOCTYPE a [<!ATTLIST a x CDATA \"injected\">]><a/>", DisplayName = "attribute defaults")]
    [DataRow("<!DOCTYPE a [<!ENTITY e \"internal\">]><a>&e;</a>", DisplayName = "internal entity")]
    [DataRow("<!DOCTYPE a [<!-- ]> --><!ENTITY e 'x'>]><a/>", DisplayName = "comment in the subset")]
    [DataRow("<!doctype a><a/>", DisplayName = "lower case keyword")]
    [DataRow("<?xml version=\"1.0\"?><!-- c --><!DOCTYPE a [<!ENTITY e \"x\">]><a/>", DisplayName = "after a declaration and a comment")]
    public void Read_AnyDocumentTypeDeclarationUnderProhibit_IsAnXmlError(string xml)
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        XmlException exception = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.IsTrue(outcome.Nodes <= 2, "Nodes were delivered from a document with a DTD: " + outcome.Trace);
        Assert.IsNotNull(exception);
    }

    [TestMethod]
    public void Read_InternalSubsetUnderIgnore_AppliesNoDeclaration()
    {
        // Neither an entity nor an attribute default of an ignored DTD takes effect: it is skipped, not processed.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!DOCTYPE a [<!ENTITY e \"internal\"><!ATTLIST a x CDATA \"injected\"><!ENTITY f 'y'>]><a>&amp;</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope, s_ignoreDtd);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.AreEqual("Element:a|Text:=&|EndElement:a|", outcome.Trace);
    }

    [TestMethod]
    public void Read_CommentWithTheEndOfTheSubsetInsideAnIgnoredSubset_AppliesNoDeclarationEither()
    {
        // The framework skips a subset up to the first "]>" without knowing comments, so the rest of this one is markup outside the
        // document element, which is an XML error. Either way nothing that the subset declares takes effect.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!DOCTYPE a [<!ENTITY e \"internal\"><!-- ]> --><!ENTITY f 'y'>]><a>&e;&f;</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope, s_ignoreDtd);

        Assert.IsTrue(outcome.Failure is null or XmlException, "Unexpected outcome: " + outcome.Failure);
        Assert.DoesNotContain("internal", outcome.Trace);
        outcome.AssertBounded(EarlyFailureAllocation);
    }

    [TestMethod]
    public void Read_AttributeDefaultOfAnIgnoredDtd_IsNotApplied()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using XmlReader reader = SafeXml.CreateReader(Utf8("<!DOCTYPE a [<!ATTLIST a x CDATA \"injected\">]><a/>"), s_ignoreDtd, scope);

        Assert.IsTrue(reader.Read());

        Assert.AreEqual("a", reader.Name);
        Assert.AreEqual(0, reader.AttributeCount);
        Assert.IsNull(reader.GetAttribute("x"));
    }

    [TestMethod]
    public void Read_UndeclaredEntityUnderEveryPolicy_IsAnXmlError()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome prohibit = Attack(Utf8("<a>&secret;</a>"), scope);
        AttackOutcome ignore = Attack(Utf8("<a>&secret;</a>"), scope, s_ignoreDtd);

        _ = prohibit.AssertFailed<XmlException>(EarlyFailureAllocation);
        _ = ignore.AssertFailed<XmlException>(EarlyFailureAllocation);
    }

    // ---- Entity expansion ----

    [TestMethod]
    [DynamicData(nameof(ExpansionAttacks))]
    public void Read_ExpansionAttackUnderProhibit_FailsAtTheDoctypeWithoutExpanding(string attack)
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(ExpansionAttack(attack)), scope);

        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.IsLessThan(100L, outcome.ValueChars);
    }

    [TestMethod]
    [DynamicData(nameof(ExpansionAttacks))]
    public void Read_ExpansionAttackUnderIgnore_NeverDeclaresAnEntityAndDoesNotExpand(string attack)
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(ExpansionAttack(attack)), scope, s_ignoreDtd);

        // The declarations are skipped, so the first reference is to an undeclared entity; the declaration flood is 3 MB that is scanned once.
        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.IsLessThan(100L, outcome.ValueChars);
    }

    [TestMethod]
    public void Read_ManyPredefinedEntitiesAndCharacterReferences_AreNotAnExpansionAttack()
    {
        // The limit on characters from entities does not count what the XML specification predefines or a character reference gives.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string body = string.Concat(Enumerable.Repeat("&amp;&lt;&gt;&quot;&apos;&#x41;&#66;", 100_000));

        AttackOutcome outcome = Attack(Utf8("<a>" + body + "</a>"), scope);

        outcome.AssertRead(16L * 1024 * 1024);
        Assert.AreEqual(700_000L, outcome.ValueChars);
    }

    // ---- Processing instructions and other things that are not acted on ----

    [TestMethod]
    [DataRow(nameof(XmlDtdPolicy.Prohibit))]
    [DataRow(nameof(XmlDtdPolicy.Ignore))]
    public void Read_XIncludeStylesheetAndSchemaLocation_AreReportedAsPlainNodesAndNothingIsFetched(string policy)
    {
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string file = trap.Target("file");
        string http = trap.Target("http");
        string xml = "<?xml version=\"1.0\"?>"
            + "<?xml-stylesheet type=\"text/xsl\" href=\"" + http + "\"?>"
            + "<root xmlns:xi=\"http://www.w3.org/2001/XInclude\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\""
            + " xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xsi:schemaLocation=\"urn:x " + http + "\" xml:base=\"" + http + "\">"
            + "<xi:include href=\"" + file + "\" parse=\"text\"><xi:fallback>fallback</xi:fallback></xi:include>"
            + "<xi:include href=\"" + http + "\"/>"
            + "<xsl:import href=\"" + http + "\"/>"
            + "<?php echo file_get_contents('" + file + "'); ?>"
            + "</root>";
        using XmlReader reader = SafeXml.CreateReader(Utf8(xml), new SafeXmlReaderOptions(Enum.Parse<XmlDtdPolicy>(policy)), scope, PartName);
        var names = new List<string>();

        while (reader.Read())
        {
            names.Add(reader.NodeType + ":" + reader.Name);
        }

        // Every node is the markup that was written; nothing was included, transformed or loaded.
        CollectionAssert.AreEqual(s_includeTrace, names);
        Assert.IsFalse(trap.WasContacted);
    }

    // ---- Nesting, attributes, names and text ----

    [TestMethod]
    public void Read_NestingOneBeyondMaxXmlDepth_FailsWithTheDepthLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(sink, limits);

        AttackOutcome outcome = Attack(Utf8(Nested(limits.MaxXmlDepth + 1, closed: true)), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation);
        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(limits.MaxXmlDepth, exception.ConfiguredValue);
        Assert.AreEqual(limits.MaxXmlDepth + 1L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_NestingAtMaxXmlDepth_Succeeds()
    {
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        AttackOutcome outcome = Attack(Utf8(Nested(limits.MaxXmlDepth, closed: true)), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.AreEqual(limits.MaxXmlDepth * 2, outcome.Nodes);
    }

    [TestMethod]
    [DataRow(1_000_000, true, DisplayName = "a million closed elements")]
    [DataRow(1_000_000, false, DisplayName = "a million elements that are never closed")]
    public void Read_NestingFloodFarBeyondTheLimit_StopsAtTheLimitWithoutReadingOn(int depth, bool closed)
    {
        ResourceLimits limits = ResourceLimits.Server;
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink, limits);

        AttackOutcome outcome = Attack(Utf8(Nested(depth, closed)), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation);
        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(limits.MaxXmlDepth, outcome.Nodes);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_EndlessNesting_StopsAtTheLimitAfterAFewBuffers()
    {
        // A part that nests for ever never ends, so only the depth limit stops it, long before the byte limit would.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        using var input = new EndlessStream([], Encoding.ASCII.GetBytes("<e>"));

        AttackOutcome outcome = Attack(input, scope);

        Assert.IsInstanceOfType<ResourceLimitExceededException>(outcome.Failure);
        Assert.IsLessThan(1L << 20, input.BytesServed);
        outcome.AssertBounded(EarlyFailureAllocation);
    }

    [TestMethod]
    public void Read_NestingWithANamespaceDeclarationOnEveryLevel_StopsAtTheLimit()
    {
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        var builder = new StringBuilder();
        for (int i = 0; i < 100_000; i++)
        {
            builder.Append("<p:e xmlns:p=\"urn:p").Append(i.ToString(CultureInfo.InvariantCulture)).Append("\">");
        }

        AttackOutcome outcome = Attack(Utf8(builder.ToString()), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation);
        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
    }

    [TestMethod]
    public void Read_OneAttributeBeyondTheLimit_FailsWithTheAttributeLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(sink, limits);
        int count = (int)limits.MaxXmlAttributesPerElement + 1;

        AttackOutcome outcome = Attack(Utf8("<r><e" + Attributes(count) + "/></r>"), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation);
        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
        Assert.AreEqual(count, exception.ObservedValue);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_AttributeFloodOfAHundredThousand_FailsWithTheAttributeLimitInProportionToThePart()
    {
        // The framework parses the whole start tag before the wrapper counts, so what is allocated is bounded by the part (MaxXmlPartBytes),
        // not by the attribute limit: about a kilobyte of attributes is parsed per kilobyte of part.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<e" + Attributes(100_000) + "/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(xml.Length * 64L);
        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
        Assert.AreEqual(100_000L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_NamespaceDeclarationFlood_CountsAsAnAttributeFlood()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<e" + Attributes(20_000, "xmlns:p") + "/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(xml.Length * 64L);
        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
    }

    [TestMethod]
    public void Read_DuplicateAttributeFlood_IsAnXmlErrorAtTheSecondAttribute()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<e" + string.Concat(Enumerable.Repeat(" a=\"v\"", 100_000)) + "/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        XmlException exception = outcome.AssertFailed<XmlException>(xml.Length * 64L);
        Assert.Contains("duplicate", exception.Message);
    }

    [TestMethod]
    [DataRow("element", DisplayName = "element name")]
    [DataRow("attribute", DisplayName = "attribute name")]
    [DataRow("prefix", DisplayName = "namespace prefix")]
    [DataRow("instruction", DisplayName = "processing instruction target")]
    public void Read_NameOneBeyondTheLimit_FailsWithTheNameLimit(string kind)
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(sink, limits);
        string name = new('n', (int)limits.MaxXmlNameLength + 1);
        string xml = kind switch
        {
            "element" => "<" + name + "/>",
            "attribute" => "<e " + name + "=\"v\"/>",
            "prefix" => "<" + name + ":e xmlns:" + name + "=\"urn:p\"/>",
            _ => "<e><?" + name + " data?></e>",
        };

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation);
        Assert.AreEqual(LimitIds.MaxXmlNameLength, exception.LimitId);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    [DataRow("element", DisplayName = "element name")]
    [DataRow("attribute", DisplayName = "attribute name")]
    public void Read_FiveMegabyteName_FailsWithTheNameLimitAndAllocatesInProportionToThePart(string kind)
    {
        // A name is read whole before the wrapper measures it, so the allocation is bounded by the part, and the part by MaxXmlPartBytes.
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string name = new('n', 5_000_000);
        string xml = kind == "element" ? "<" + name + "/>" : "<e " + name + "=\"v\"/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(xml.Length * 12L);
        Assert.AreEqual(LimitIds.MaxXmlNameLength, exception.LimitId);
        Assert.AreEqual(5_000_000L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_AttributeValueOneBeyondTheLimit_FailsWithTheValueLimit()
    {
        var sink = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributeValueLength = 1_048_576 };
        using OperationScope scope = NewScope(sink, limits);

        AttackOutcome outcome = Attack(Utf8("<e v=\"" + new string('v', 1_048_577) + "\"/>"), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(16L * 1024 * 1024);
        Assert.AreEqual(LimitIds.MaxXmlAttributeValueLength, exception.LimitId);
        Assert.AreEqual(1_048_577L, exception.ObservedValue);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    public void Read_AttributeValueMadeOfCharacterReferences_IsMeasuredAfterExpansion()
    {
        // 600,000 references of seven characters are 4.2 MB in the part and 600,000 characters in the value: the value limit applies to the value.
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlAttributeValueLength = 500_000 };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        string xml = "<e v=\"" + string.Concat(Enumerable.Repeat("&#x41;&#x42;", 300_000)) + "\"/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(16L * 1024 * 1024);
        Assert.AreEqual(LimitIds.MaxXmlAttributeValueLength, exception.LimitId);
        Assert.AreEqual(600_000L, exception.ObservedValue);
    }

    [TestMethod]
    public void Read_EndlessText_StopsAtMaxXmlPartBytesAndReadsNoMoreThanAFewBuffersBeyondIt()
    {
        var sink = new CollectingDiagnosticsSink();
        const long Limit = 1_048_576;
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = Limit };
        using OperationScope scope = NewScope(sink, limits);
        using var input = new EndlessStream(Encoding.ASCII.GetBytes("<a>"), [(byte)'x']);

        AttackOutcome outcome = Attack(input, scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(Limit * 4);
        Assert.AreEqual(LimitIds.MaxXmlPartBytes, exception.LimitId);
        Assert.AreEqual(Limit, exception.ConfiguredValue);
        Assert.IsLessThanOrEqualTo(Limit + (64 * 1024), input.BytesServed);
        CollectionAssert.AreEqual(s_limitExceeded, Codes(sink));
    }

    [TestMethod]
    [DataRow("<!--", "-->", DisplayName = "comment")]
    [DataRow("<![CDATA[", "]]>", DisplayName = "CDATA section")]
    [DataRow("<?pi ", "?>", DisplayName = "processing instruction")]
    [DataRow("<a b=\"", "\"/>", DisplayName = "attribute value")]
    public void Read_EndlessUnterminatedConstruct_StopsAtMaxXmlPartBytes(string open, string close)
    {
        // The construct is never closed, so a reader that waits for the closing delimiter would read for ever.
        const long Limit = 1_048_576;
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = Limit };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using var input = new EndlessStream(Encoding.ASCII.GetBytes(open.StartsWith("<a ", StringComparison.Ordinal) ? open : "<r>" + open), [(byte)'x']);

        AttackOutcome outcome = Attack(input, scope);

        Assert.IsNotNull(outcome.Failure, "The unterminated " + open + " did not fail; it should be closed by " + close);
        Assert.IsLessThanOrEqualTo(Limit + (64 * 1024), input.BytesServed);
        outcome.AssertBounded(Limit * 4);
    }

    [TestMethod]
    public void Read_TextOfTheWholePartLimit_IsReadAndOneByteMoreFails()
    {
        string text = new('t', 200_000);
        string xml = "<a>" + text + "</a>";
        int bytes = Encoding.UTF8.GetByteCount(xml);
        using OperationScope exact = NewScope(new CollectingDiagnosticsSink(), ResourceLimits.Server with { MaxXmlPartBytes = bytes });
        using OperationScope shorter = NewScope(new CollectingDiagnosticsSink(), ResourceLimits.Server with { MaxXmlPartBytes = bytes - 1 });

        AttackOutcome atTheLimit = Attack(Utf8(xml), exact);
        AttackOutcome beyondTheLimit = Attack(Utf8(xml), shorter);

        atTheLimit.AssertRead(bytes * 16L);
        Assert.AreEqual(200_000L, atTheLimit.ValueChars);
        Assert.AreEqual(LimitIds.MaxXmlPartBytes, beyondTheLimit.AssertFailed<ResourceLimitExceededException>(bytes * 16L).LimitId);
    }

    // ---- Encoding tricks ----

    /// <summary>The documents of the encoding attacks: the bytes, and what a reader may answer with.</summary>
    public static IEnumerable<string> EncodingAttacks =>
    [
        "utf7-smuggled-doctype",
        "utf7-declared",
        "utf32-declared-on-ascii",
        "declared-utf8-bytes-utf16-bom",
        "declared-utf16-utf8-bom",
        "declared-latin1-utf8-bom",
        "declared-utf16le-bytes-utf16be-bom",
        "doctype-in-utf16",
        "doctype-in-utf32",
        "doctype-after-declared-latin1",
        "declaration-padded-past-the-prefix",
        "encoding-after-the-prefix",
        "huge-encoding-name",
        "nul-in-encoding-name",
        "numeric-encoding-name",
        "invalid-utf8-sequences",
        "overlong-utf8-markup",
        "truncated-utf16",
        "bom-only",
        "xml11-with-control-reference",
    ];

    private static byte[] EncodingAttackBytes(string name, CanaryTrap trap)
    {
        string doctype = "<!DOCTYPE a [<!ENTITY xxe SYSTEM \"" + trap.Target("file") + "\">]><a>&xxe;</a>";
        Encoding utf16be = new UnicodeEncoding(bigEndian: true, byteOrderMark: true);
        Encoding utf16le = new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        return name switch
        {
            // "<!DOCTYPE" with the "<" and "!" written as UTF-7 shifted sequences: a scanner of ASCII sees no markup.
            "utf7-smuggled-doctype" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-7\"?>+ADwAIQ-DOCTYPE a SYSTEM \"" + trap.Target("file") + "\"+AD4-<a/>"),
            "utf7-declared" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"utf-7\"?><a>+ADw-b+AD4-</a>"),
            "utf32-declared-on-ascii" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-32\"?><a>t</a>"),
            "declared-utf8-bytes-utf16-bom" => [.. utf16le.GetPreamble(), .. utf16le.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a>t</a>")],
            "declared-utf16-utf8-bom" => [0xEF, 0xBB, 0xBF, .. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>t</a>")],
            "declared-latin1-utf8-bom" => [0xEF, 0xBB, 0xBF, .. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><a>"), 0xC3, 0xA9, .. Encoding.ASCII.GetBytes("</a>")],
            "declared-utf16le-bytes-utf16be-bom" => [.. utf16be.GetPreamble(), .. utf16be.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16LE\"?><a>t</a>")],
            "doctype-in-utf16" => [.. utf16le.GetPreamble(), .. utf16le.GetBytes(doctype)],
            "doctype-in-utf32" => [.. new UTF32Encoding(bigEndian: true, byteOrderMark: true).GetPreamble(), .. new UTF32Encoding(bigEndian: true, byteOrderMark: false).GetBytes(doctype)],
            "doctype-after-declared-latin1" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?>" + doctype),
            "declaration-padded-past-the-prefix" => Encoding.ASCII.GetBytes("<?xml" + new string(' ', 2000) + "version=\"1.1\" encoding=\"windows-1252\"?><a>t</a>"),
            "encoding-after-the-prefix" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\"" + new string(' ', 2000) + "encoding=\"ISO-8859-1\"?><a>t</a>"),
            "huge-encoding-name" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"" + new string('e', 900) + "\"?><a/>"),
            "nul-in-encoding-name" => [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"utf"), 0, .. Encoding.ASCII.GetBytes("-8\"?><a/>")],
            "numeric-encoding-name" => Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"65001\"?><a/>"),
            "invalid-utf8-sequences" => [.. Encoding.ASCII.GetBytes("<a>"), 0xC0, 0xAF, 0xFF, 0xFE, 0xED, 0xA0, 0x80, 0xF4, 0x90, 0x80, 0x80, .. Encoding.ASCII.GetBytes("</a>")],
            "overlong-utf8-markup" => [0xC0, 0xBC, .. Encoding.ASCII.GetBytes("a/>")],
            "truncated-utf16" => [.. utf16le.GetPreamble(), .. utf16le.GetBytes("<a>t</a>")[..^1]],
            "bom-only" => [0xEF, 0xBB, 0xBF],
            "xml11-with-control-reference" => Encoding.ASCII.GetBytes("<?xml version=\"1.1\"?><a>&#x1;&#x7F;&#x85;</a>"),
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown attack."),
        };
    }

    [TestMethod]
    [DynamicData(nameof(EncodingAttacks))]
    public void Read_EncodingAttack_ReadsOrFailsWithADocumentedErrorAndTouchesNothing(string attack)
    {
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        byte[] bytes = EncodingAttackBytes(attack, trap);

        AttackOutcome outcome = Attack(new MemoryStream(bytes), scope);

        // Whatever the bytes and the declaration say, the reader fails with an XML error or reads what is there; it never decodes
        // markup out of a DTD that was written in another encoding, and it never goes to the canary.
        outcome.AssertBounded(EarlyFailureAllocation);
        trap.AssertUntouched(outcome);
        if (attack.StartsWith("doctype-", StringComparison.Ordinal) || attack.Contains("doctype", StringComparison.Ordinal))
        {
            Assert.IsInstanceOfType<XmlException>(outcome.Failure, "A DTD in " + attack + " was not rejected: " + outcome.Trace);
        }
    }

    [TestMethod]
    public void Read_DeclaredUtf7_FailsWithAnXmlErrorNotWithTheFrameworkNotSupportedError()
    {
        // The framework knows the name UTF-7 and has the encoding disabled (SYSLIB0001); the reader must not pass that on as it is.
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-7\"?><a>+ADw-b+AD4-</a>");

        AttackOutcome outcome = Attack(new MemoryStream(bytes), scope);

        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_CharacterReferenceBeyondUnicode_IsRecoveredLikeAForbiddenCharacter()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        AttackOutcome outcome = Attack(Utf8("<a>&#xFFFFFF;</a>"), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.AreEqual("Element:a|Text:=\uFFFD|EndElement:a|", outcome.Trace);
        CollectionAssert.AreEqual(s_recovered, Codes(sink));
    }

    [TestMethod]
    public void Read_DeclaredUtf16OnUtf8Bytes_IsReadAsUtf8WithoutDiagnostics()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        AttackOutcome outcome = Attack(Utf8("<?xml version=\"1.0\" encoding=\"UTF-16\"?><a>t</a>"), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Read_NonUtfDeclarationOfAnOoxmlPart_IsReportedWithPS0690AndDecodedLeniently()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"windows-1252\"?><a>"), 0x80, 0x93, .. Encoding.ASCII.GetBytes("</a>")];

        AttackOutcome outcome = Attack(new MemoryStream(bytes), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.AreEqual("Element:a|Text:=€“|EndElement:a|", outcome.Trace.Replace("XmlDeclaration:xml|", string.Empty, StringComparison.Ordinal));
        CollectionAssert.AreEqual(s_ps0690, Codes(sink));
    }

    [TestMethod]
    public void Read_Xml11Declaration_IsReportedWithPS0691AndReadAsXml10()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        AttackOutcome outcome = Attack(Utf8("<?xml version=\"1.1\"?><a>t</a>"), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        CollectionAssert.AreEqual(s_ps0691, Codes(sink));
    }

    [TestMethod]
    public void Read_Xml11ControlCharacterReference_IsRecoveredLikeAnyForbiddenCharacter()
    {
        // XML 1.1 allows &#x1; and this reader reads XML 1.0, where it is forbidden: the part is recovered, not trusted as 1.1.
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);

        AttackOutcome outcome = Attack(Utf8("<?xml version=\"1.1\"?><a>&#x1;</a>"), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.Contains("Text:=�|", outcome.Trace);
        CollectionAssert.AreEqual(s_ps0691And0692, Codes(sink));
    }

    // ---- Forbidden characters and their recovery ----

    [TestMethod]
    public void Read_BenignPartWithControlCharacters_IsRecoveredAndReportedOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n<p:sld xmlns:p=\"urn:p\" name=\"a\u0001b\"><p:t>Hello \u0002world\u0003</p:t><p:t>fine</p:t></p:sld>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        outcome.AssertRead(EarlyFailureAllocation);
        Assert.Contains("Text:=Hello �world�|", outcome.Trace);
        Assert.Contains("Text:=fine|", outcome.Trace);
        CollectionAssert.AreEqual(s_recovered, Codes(sink));
        Assert.AreEqual("3", sink.Diagnostics.Single().Arguments.Single(static argument => argument.Key == "count").Value);
        Assert.AreEqual(PartName, sink.Diagnostics.Single().Location?.PartName);
    }

    [TestMethod]
    public void Read_BenignPartWithControlCharactersAndNoRecovery_FailsWithCorruptDocument()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8("<a>t\u0001</a>"), scope, s_noRecovery);

        _ = outcome.AssertFailed<CorruptDocumentException>(EarlyFailureAllocation);
    }

    [TestMethod]
    public void Read_FiveMillionForbiddenCharacters_AreRecoveredWithOneDiagnosticAndLinearAllocation()
    {
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string xml = "<a>" + new string('\u0001', 5_000_000) + "</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        outcome.AssertRead(xml.Length * 12L);
        Assert.AreEqual(5_000_000L, outcome.ValueChars);
        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("5000000", sink.Diagnostics.Single().Arguments.Single(static argument => argument.Key == "count").Value);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterBeforeADoctype_IsStillADtdError()
    {
        // The recovery builds a second reader over the part; it must not be more permissive than the first.
        using var trap = new CanaryTrap();
        var sink = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(sink);
        string xml = "<!--\u0001--><!DOCTYPE a [<!ENTITY xxe SYSTEM \"" + trap.Target("file") + "\"><!ENTITY b \"&xxe;&xxe;\">]><a>&b;</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        XmlException exception = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.Contains("DTD", exception.Message);
        trap.AssertUntouched(outcome);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterBeforeABillionLaughsDoctype_IsStillADtdError()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8("<!--\u0001-->" + BillionLaughs()), scope);

        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
        Assert.IsLessThan(100L, outcome.ValueChars);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterBeforeADoctypeUnderIgnore_StaysIgnoredAndTouchesNothing()
    {
        using var trap = new CanaryTrap();
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!--\u0001--><!DOCTYPE a SYSTEM \"" + trap.Target("http") + "\"><a>x</a>";

        AttackOutcome outcome = Attack(Utf8(xml), scope, s_ignoreDtd);

        outcome.AssertRead(EarlyFailureAllocation);
        trap.AssertUntouched(outcome);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterThenDeepNesting_StillFailsWithTheDepthLimit()
    {
        ResourceLimits limits = ResourceLimits.Server;
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);

        AttackOutcome outcome = Attack(Utf8("<!--\u0001-->" + Nested(1_000_000, closed: false)), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(EarlyFailureAllocation * 2);
        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterThenAttributeFlood_StillFailsWithTheAttributeLimit()
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());
        string xml = "<!--\u0001--><e" + Attributes(5_000) + "/>";

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        ResourceLimitExceededException exception = outcome.AssertFailed<ResourceLimitExceededException>(xml.Length * 64L);
        Assert.AreEqual(LimitIds.MaxXmlAttributesPerElement, exception.LimitId);
    }

    [TestMethod]
    public void Read_ForbiddenCharacterInAnEndlessPart_StopsAtMaxXmlPartBytes()
    {
        // The recovery re-reads the part, so it needs a stream it can read again; an endless one must still end at the byte limit.
        const long Limit = 1_048_576;
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlPartBytes = Limit };
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink(), limits);
        using var input = new EndlessStream(Encoding.ASCII.GetBytes("<a>\u0001"), [(byte)'x']);

        AttackOutcome outcome = Attack(input, scope);

        Assert.IsNotNull(outcome.Failure);
        Assert.IsLessThanOrEqualTo(Limit + (64 * 1024), input.BytesServed);
        outcome.AssertBounded(Limit * 4);
    }

    [TestMethod]
    [DataRow("<\u0001a/>", DisplayName = "control character at the start of a name")]
    [DataRow("<a\u0001/>", DisplayName = "control character inside a name")]
    [DataRow("<a \u0001=\"v\"/>", DisplayName = "control character as an attribute name")]
    [DataRow("<?\u0001 x?><a/>", DisplayName = "control character as an instruction target")]
    [DataRow("<a>&#99999999999999999999;</a>", DisplayName = "character reference that overflows")]
    [DataRow("<a>&#x;</a>", DisplayName = "empty character reference")]
    [DataRow("<a>&#;</a>", DisplayName = "empty decimal character reference")]
    [DataRow("<a>&;</a>", DisplayName = "empty entity reference")]
    [DataRow("<a>&amp</a>", DisplayName = "unterminated entity reference")]
    [DataRow("<a>]]></a>", DisplayName = "CDATA terminator in text")]
    [DataRow("<a><![CDATA[x</a>", DisplayName = "unterminated CDATA section")]
    [DataRow("<a><!-- -- --></a>", DisplayName = "double hyphen in a comment")]
    [DataRow("<a x=\"<\"/>", DisplayName = "less-than in an attribute value")]
    [DataRow("<a x=y/>", DisplayName = "unquoted attribute value")]
    [DataRow("<a:b xmlns:a=\"\"/>", DisplayName = "empty namespace for a prefix")]
    [DataRow("<xmlns:a xmlns:xmlns=\"urn:x\"/>", DisplayName = "declaration of the xmlns prefix")]
    [DataRow("<a xml:space=\"nonsense\"/>", DisplayName = "invalid xml:space")]
    [DataRow("<a/><b/>", DisplayName = "two root elements")]
    [DataRow("text<a/>", DisplayName = "text before the root")]
    [DataRow("<a><b></a></b>", DisplayName = "crossed tags")]
    [DataRow("", DisplayName = "empty part")]
    public void Read_MalformedPart_FailsWithAnXmlErrorAndNothingElse(string xml)
    {
        using OperationScope scope = NewScope(new CollectingDiagnosticsSink());

        AttackOutcome outcome = Attack(Utf8(xml), scope);

        _ = outcome.AssertFailed<XmlException>(EarlyFailureAllocation);
    }
}
