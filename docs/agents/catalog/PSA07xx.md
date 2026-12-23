# Document model operation error codes PSA0701 to PSA0726

The errors of the document model operations (spec 07 section 12). The operation sets `hint` from the facts of the request, so the hint of a real error is more specific than the remediation here. The full entries are in [the code reference](../../reference/codes.md).

## PSA0701

- Name: `InvalidCustomPropertyName`
- Meaning: A custom property name breaks the naming rules of FR-DOM-183.
- Severity: error

Remediation: Give a name that is not empty, has at most 255 characters and is not already used by another custom property, comparing without case.

## PSA0702

- Name: `CustomPropertyValueNotConvertible`
- Meaning: A custom property value cannot be converted to the declared type.
- Severity: error

Remediation: Give a value of the declared type: a number for numeric types, an ISO 8601 date and time for dates, true or false for yes-or-no, or declare the property as text.

## PSA0703

- Name: `ReadOnlyDocumentProperty`
- Meaning: Statistics and the application version are read-only.
- Severity: error

Remediation: Leave statistics and the application version out of setProperties; they are computed when the deck is saved.

## PSA0704

- Name: `SlideSizeSpecInvalid`
- Meaning: Exactly one of preset or width and height must be given for the slide size.
- Severity: error

Remediation: Give either `preset`, or both `width` and `height`, and not a mixture of the two.

## PSA0705

- Name: `HeaderFooterItemUnavailable`
- Meaning: The header item applies to notes and handouts only, or the layout lacks the requested header or footer item.
- Severity: error

Remediation: Ask only for items that the page has: header text exists on notes and handouts only, and a slide shows a footer, number or date only when its layout has the placeholder. Choose another layout or leave the item out.

## PSA0706

- Name: `InvalidSlideShowRange`
- Meaning: The slide show range is invalid or names an unknown custom show.
- Severity: error

Remediation: Give a range inside the slide count with the first slide not after the last, or name a custom show that exists.

## PSA0707

- Name: `UnknownCustomShow`
- Meaning: No custom show has this ID.
- Severity: error

Remediation: Read the custom shows from the deck and use one of their IDs, or add the show first.

## PSA0708

- Name: `DuplicateCustomShowName`
- Meaning: Another custom show already has this name.
- Severity: error

Remediation: Give the custom show a name that no other custom show has, or change the existing one.

## PSA0709

- Name: `InvalidTagName`
- Meaning: A tag name is empty or too long.
- Severity: error

Remediation: Give a tag name that is not empty and within the length limit.

## PSA0710

- Name: `CustomXmlNotWellFormed`
- Meaning: The custom XML part is not well-formed.
- Severity: error

Remediation: Give one well-formed XML document with a single root element; escape markup characters in text.

## PSA0711

- Name: `DuplicateCustomXmlItemId`
- Meaning: Another custom XML part already has this item ID.
- Severity: error

Remediation: Give an item ID that no other custom XML part has, or leave it out to have one assigned.

## PSA0712

- Name: `LayoutNotFound`
- Meaning: No layout matches the request.
- Severity: error

Remediation: Use one of the layout names, types or refs that the error lists, or `{ "hint": "bullets" }` to choose by purpose.

## PSA0713

- Name: `PlaceholderRoleNotOnLayout`
- Meaning: The layout has no placeholder with the requested role.
- Severity: error

Remediation: Use one of the roles that the error lists for the layout, such as `title` or `body`, name a placeholder once, or choose a layout that has the role.

## PSA0714

- Name: `ImportSourceUnavailable`
- Meaning: The source of the slide import is not available.
- Severity: error

Remediation: Make the source deck available to the batch under the name that the operation uses before the batch is applied.

## PSA0715

- Name: `ImportRefNotInSource`
- Meaning: A ref of the slide import does not exist in the source.
- Severity: error

Remediation: Take slide refs from a view of the source deck, not of the target deck.

## PSA0716

- Name: `SectionPositionAmbiguous`
- Meaning: Both firstSlide and index were given for a new section.
- Severity: error

Remediation: Give either `firstSlide` or `index`.

## PSA0717

- Name: `UnknownLayoutType`
- Meaning: The layout type token is unknown.
- Severity: error

Remediation: Use a layout type token as a DeckView shows it, such as `obj`, `titleOnly` or `blank`.

## PSA0718

- Name: `LayoutOrMasterInUse`
- Meaning: The layout or master is in use and no reassignTo target was given.
- Severity: error

Remediation: Give `reassignTo`, or delete the slides that use the layout or master first. The last layout of a master and the last master cannot be removed.

## PSA0719

- Name: `TargetNotALayout`
- Meaning: The target of the placeholder operation is not a layout.
- Severity: error

Remediation: Target a layout ref in the placeholder operation; slides and masters are changed with other operations.

## PSA0720

- Name: `CommentAnchorNotOnSlide`
- Meaning: The comment anchor is not on the slide.
- Severity: error

Remediation: Anchor the comment to a shape or text that is on the slide that holds the comment.

## PSA0721

- Name: `EmptyCommentText`
- Meaning: The comment text is empty.
- Severity: error

Remediation: Give a comment text that is not empty.

## PSA0722

- Name: `LegacyCommentNotResolvable`
- Meaning: A legacy comment cannot be resolved.
- Severity: error

Remediation: Run `convertComments` first, then resolve the modern comment.

## PSA0723

- Name: `UnsafeHyperlinkScheme`
- Meaning: The hyperlink scheme is unsafe and allowUnsafeScheme is not set.
- Severity: error

Remediation: Use an https, http or mailto link, or set `allowUnsafeScheme` only when the user asked for the link as it is.

## PSA0724

- Name: `HyperlinkJumpTargetMissing`
- Meaning: The jump target of the hyperlink does not exist.
- Severity: error

Remediation: Point the link to a slide or custom show that exists, or add it first.

## PSA0725

- Name: `HyperlinkParametersDoNotFitAction`
- Meaning: The hyperlink parameters do not fit the action.
- Severity: error

Remediation: Give only the parameters that the action takes, such as a slide for a jump and a URL for a web link.

## PSA0726

- Name: `SectionSlidesChanged`
- Meaning: The section {section} {change}.
- Severity: warning

Remediation: Check the named section. Move slides with `moveSlidesToSection`, or remove an empty section with `deleteSection`, if the change is not wanted.
