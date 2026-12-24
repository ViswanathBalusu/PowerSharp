# Enhancement diagnostic codes PS4001 and PS4020 to PS4024

The diagnostics of the comparison of decks and of the template source generator (spec 40 section 12). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)).

## PS4001

- Name: `DiffLimitReached`
- Meaning: The comparison exceeded the limit {limit}; slides and shapes were matched by ID only.
- Severity: warning
- Raised by: the comparison of decks
- Cause: The decks have more slides, or a slide has more shapes, than the comparison by content allows.
- Example: Two decks of 3,000 slides each are compared.

Remediation: Compare smaller decks, or raise the diff limits in the options.

## PS4020

- Name: `TemplateUnreadable`
- Meaning: The template file {path} could not be read.
- Severity: error
- Raised by: the template source generator
- Cause: The file is missing, is not included as an additional file, or is no presentation.
- Example: `Quarterly.potx` was renamed and the project still names the old file.

Remediation: Check that the file exists and is a valid presentation.

## PS4021

- Name: `DuplicateLayoutNames`
- Meaning: Two layouts have the same name {name} after sanitizing it for use as an identifier.
- Severity: warning
- Raised by: the template source generator
- Cause: Characters that an identifier cannot have are dropped, so two names become one.
- Example: The layouts `Title 1` and `Title-1`.

Remediation: Rename one of the layouts in the template.

## PS4022

- Name: `PlaceholderNameCollision`
- Meaning: Two placeholders of the layout {layout} have the same name {name} after sanitizing it.
- Severity: warning
- Raised by: the template source generator
- Cause: Characters that an identifier cannot have are dropped, so two names become one.
- Example: The placeholders `Sub title` and `Sub-title` of one layout.

Remediation: Rename one of the placeholders in the template.

## PS4023

- Name: `TemplateTooLarge`
- Meaning: The template file {path} is larger than the limit of {maxBytes} bytes.
- Severity: error
- Raised by: the template source generator
- Cause: The generator reads a template on every build and refuses large files.
- Example: A template with embedded videos.

Remediation: Use a smaller template, or raise the limit.

## PS4024

- Name: `TemplateHasNoLayouts`
- Meaning: The template file {path} contains no layouts.
- Severity: warning
- Raised by: the template source generator
- Cause: The file has a master without layouts, or its layouts could not be read.
- Example: A file that another program wrote with a master only.

Remediation: Add at least one layout to the template.
