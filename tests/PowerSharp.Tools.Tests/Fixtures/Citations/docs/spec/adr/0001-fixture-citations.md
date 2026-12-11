# ADR-0001 Fixture citations

Valid citations, with and without section suffixes: ECMA-376-1:2016 §20.1.2.3.14, `ISO 32000-2 §8.7.4.5`,
ISO/IEC 29500:2016 with amendments, ISO/CIE 11664-4:2019, [MS-PPTX] §2.3.4 and ECMA-376-1:2021 (an edition suffix).

Citations that match no key:

- ECMA-376-9:2016 is not a part of the standard.
- ISO 32000-3 names a part that the index does not list.
- ISO 99999-1 is not in the index.
- [MS-NOSUCH] is not in the index.
- ISO/IEC 29500-5 is a part number, not an edition.

```text
Fenced text is skipped: ECMA-999 ISO 12345 [MS-FENCED]
```

Not citations: AISO 12345, XECMA-376 and the word ISO alone.
