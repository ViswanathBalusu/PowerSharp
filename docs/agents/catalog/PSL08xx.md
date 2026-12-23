# Theme lint rules PSL0801 to PSL0806

The theme lint rules of spec 08 section 12.3, in `src/PowerSharp/Agent/Lint/Rules/ThemeRules.cs`. A finding carries suggested operations where the fix is mechanical.

## PSL0801

- Name: `EffectiveThemePairsTx1Bg1`
- Meaning: Effective theme pairs tx1/bg1 and tx2/bg2 below 4.5:1 contrast (WCAG 1.4.3).
- Severity: warning

Remediation: setThemeColors with colors adjusted by chapter 04 AdjustForContrast

## PSL0802

- Name: `AccentColorsCloserThanCIEDE200010`
- Meaning: Accent colors closer than CIEDE2000 10 (configurable) to each other.
- Severity: info

Remediation: Choose accent colors that are farther apart with setThemeColors, so that series and shapes that use them can be told apart.

## PSL0803

- Name: `TextInScriptWhoseEffectiveTheme`
- Meaning: Text in a script whose effective theme font is empty and has no script entry (script from the chapter 11 UCD tables).
- Severity: warning

Remediation: setThemeFonts adding a script font from FontOptions defaults

## PSL0804

- Name: `LiteralColorsWithinCIEDE20002`
- Meaning: Literal colors within CIEDE2000 2 of a theme color.
- Severity: info

Remediation: convertColorsToTheme

## PSL0805

- Name: `SlidesUseMastersWithMore`
- Meaning: Slides use masters with more than one distinct theme.
- Severity: info

Remediation: applyTheme with the most used theme

## PSL0806

- Name: `ThemeOverridesOnSlidesOrLayouts`
- Meaning: Theme overrides on slides or layouts.
- Severity: info

Remediation: clearThemeOverride
