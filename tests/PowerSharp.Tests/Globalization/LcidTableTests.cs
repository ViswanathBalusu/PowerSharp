// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Globalization;

namespace PowerSharp.Tests.Globalization;

/// <summary>The language table (T22.06.05). The expected rows come from Appendix A of [MS-LCID], which lists the locales of the Windows releases.</summary>
[TestClass]
public sealed class LcidTableTests
{
    private const string Expected =
        "0401:ar-SA 0402:bg-BG 0403:ca-ES 0404:zh-TW 0405:cs-CZ 0406:da-DK 0407:de-DE 0408:el-GR 0409:en-US 040A:es-ES_tradnl " +
        "040B:fi-FI 040C:fr-FR 040D:he-IL 040E:hu-HU 040F:is-IS 0410:it-IT 0411:ja-JP 0412:ko-KR 0413:nl-NL 0414:nb-NO " +
        "0415:pl-PL 0416:pt-BR 0417:rm-CH 0418:ro-RO 0419:ru-RU 041A:hr-HR 041B:sk-SK 041C:sq-AL 041D:sv-SE 041E:th-TH " +
        "041F:tr-TR 0420:ur-PK 0421:id-ID 0422:uk-UA 0423:be-BY 0424:sl-SI 0425:et-EE 0426:lv-LV 0427:lt-LT 0428:tg-Cyrl-TJ " +
        "0429:fa-IR 042A:vi-VN 042B:hy-AM 042C:az-Latn-AZ 042D:eu-ES 042E:hsb-DE 042F:mk-MK 0430:st-ZA 0431:ts-ZA 0432:tn-ZA " +
        "0433:ve-ZA 0434:xh-ZA 0435:zu-ZA 0436:af-ZA 0437:ka-GE 0438:fo-FO 0439:hi-IN 043A:mt-MT 043B:se-NO 043D:yi-001 " +
        "043E:ms-MY 043F:kk-KZ 0440:ky-KG 0441:sw-KE 0442:tk-TM 0443:uz-Latn-UZ 0444:tt-RU 0445:bn-IN 0446:pa-IN 0447:gu-IN " +
        "0448:or-IN 0449:ta-IN 044A:te-IN 044B:kn-IN 044C:ml-IN 044D:as-IN 044E:mr-IN 044F:sa-IN 0450:mn-MN 0451:bo-CN " +
        "0452:cy-GB 0453:km-KH 0454:lo-LA 0455:my-MM 0456:gl-ES 0457:kok-IN 045A:syr-SY 045B:si-LK 045C:chr-Cher-US 045D:iu-Cans-CA " +
        "045E:am-ET 045F:tzm-Arab-MA 0460:ks-Arab 0461:ne-NP 0462:fy-NL 0463:ps-AF 0464:fil-PH 0465:dv-MV 0467:ff-Latn-NG 0468:ha-Latn-NG " +
        "046A:yo-NG 046B:quz-BO 046C:nso-ZA 046D:ba-RU 046E:lb-LU 046F:kl-GL 0470:ig-NG 0471:kr-Latn-NG 0472:om-ET 0473:ti-ET " +
        "0474:gn-PY 0475:haw-US 0476:la-VA 0477:so-SO 0478:ii-CN 047A:arn-CL 047C:moh-CA 047E:br-FR 0480:ug-CN 0481:mi-NZ " +
        "0482:oc-FR 0483:co-FR 0484:gsw-FR 0485:sah-RU 0486:quc-Latn-GT 0487:rw-RW 0488:wo-SN 048C:prs-AF 0491:gd-GB 0492:ku-Arab-IQ " +
        "0501:qps-ploc 05FE:qps-ploca 0801:ar-IQ 0803:ca-ES-valencia 0804:zh-CN 0807:de-CH 0809:en-GB 080A:es-MX 080C:fr-BE 0810:it-CH " +
        "0813:nl-BE 0814:nn-NO 0816:pt-PT 0818:ro-MD 0819:ru-MD 081A:sr-Latn-CS 081D:sv-FI 0820:ur-IN 082C:az-Cyrl-AZ 082E:dsb-DE " +
        "0832:tn-BW 083B:se-SE 083C:ga-IE 083E:ms-BN 0843:uz-Cyrl-UZ 0845:bn-BD 0846:pa-Arab-PK 0849:ta-LK 0850:mn-Mong-CN 0859:sd-Arab-PK " +
        "085D:iu-Latn-CA 085F:tzm-Latn-DZ 0860:ks-Deva-IN 0861:ne-IN 0867:ff-Latn-SN 086B:quz-EC 0873:ti-ER 09FF:qps-plocm 0C01:ar-EG 0C04:zh-HK " +
        "0C07:de-AT 0C09:en-AU 0C0A:es-ES 0C0C:fr-CA 0C1A:sr-Cyrl-CS 0C3B:se-FI 0C50:mn-Mong-MN 0C51:dz-BT 0C6B:quz-PE " +
        "1001:ar-LY 1004:zh-SG 1007:de-LU 1009:en-CA 100A:es-GT 100C:fr-CH 101A:hr-BA 103B:smj-NO 1401:ar-DZ 1404:zh-MO " +
        "1407:de-LI 1409:en-NZ 140A:es-CR 140C:fr-LU 141A:bs-Latn-BA 143B:smj-SE 1801:ar-MA 1809:en-IE 180A:es-PA 180C:fr-MC " +
        "181A:sr-Latn-BA 183B:sma-NO 1C01:ar-TN 1C09:en-ZA 1C0A:es-DO 1C0C:fr-029 1C1A:sr-Cyrl-BA 1C3B:sma-SE 2001:ar-OM 2009:en-JM";

    [TestMethod]
    public void ToTag_LocalesOfAppendixA_AreTheirTagsAndBack()
    {
        string[] rows = Expected.Split(' ');
        Assert.IsGreaterThanOrEqualTo(200, rows.Length);
        foreach (string row in rows)
        {
            ushort lcid = ushort.Parse(row.AsSpan(0, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Assert.AreEqual(row[5..], LcidTable.ToTag(lcid));
            Assert.IsTrue(LcidTable.TryGetLcid(row[5..].ToUpperInvariant(), out ushort back), row);
            Assert.AreEqual(lcid, back);
        }
    }

    [TestMethod]
    public void ToTag_EveryIdentifier_LeadsBackToItself()
    {
        for (int lcid = 0; lcid <= ushort.MaxValue; lcid += lcid < 0x5000 ? 1 : 97)
        {
            string tag = LcidTable.ToTag((ushort)lcid);
            Assert.IsTrue(LcidTable.TryGetLcid(tag, out ushort back), tag);
            Assert.AreEqual((ushort)lcid, back, tag);
        }
    }

    [TestMethod]
    public void ToTag_UnknownIdentifier_IsAPrivateUseTag()
    {
        Assert.AreEqual("x-lcid-fade", LcidTable.ToTag(0xFADE));
        Assert.IsFalse(LcidTable.TryGetLcid("tlh", out _));
        Assert.IsFalse(LcidTable.TryGetLcid("x-lcid-12", out _));
        Assert.IsFalse(LcidTable.TryGetLcid(string.Empty, out _));
    }
}
