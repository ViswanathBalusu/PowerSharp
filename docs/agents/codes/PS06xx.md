# Diagnostic codes PS0602 to PS0692

What loading and saving says about the file as a package (spec 06). Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS0602

- Name: `NonUtf8EntryName`
- Meaning: A ZIP item name was decoded as code page 437.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. If a file name in the archive looks wrong, make the archive again with a tool that writes UTF-8 names.

## PS0603

- Name: `UnsupportedCompressionMethod`
- Meaning: A ZIP entry uses a method other than stored, Deflate or Deflate64.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The part is not read. Pack the file again with Deflate, or open and save it in the program that wrote it.

## PS0604

- Name: `EncryptedZipEntry`
- Meaning: A ZIP entry is encrypted.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The part is not read. Remove the encryption of the ZIP archive; a presentation is encrypted as a whole with `setPassword`, not by its entries.

## PS0605

- Name: `MultiDiskArchive`
- Meaning: Spanned or split archive.
- Severity: error
- Raised by: reading or writing a file

Remediation: Join the parts of the archive into one file and load that.

## PS0606

- Name: `CrcMismatch`
- Meaning: An entry's CRC-32 differs from the central directory.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The entry is damaged. Compare the slides with the source, and copy the file again if it was damaged on the way.

## PS0607

- Name: `SizeMismatch`
- Meaning: An entry's decompressed size differs from the declared size.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The entry is damaged or was changed. Compare the slides with the source, and copy the file again if it was damaged on the way.

## PS0610

- Name: `CorruptZipStructure`
- Meaning: End records, central directory or entry ranges are inconsistent.
- Severity: error
- Raised by: reading or writing a file

Remediation: The archive is damaged and could not be repaired. Copy the file again.

## PS0611

- Name: `OverlappingZipEntries`
- Meaning: Entries share or overlap data ranges and were made unreadable.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Treat the file as hostile: ordinary programs never write such entries. Ask the sender for a new file.

## PS0612

- Name: `DuplicatePartName`
- Meaning: Several items map to one part name; the first is used.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Compare the content of the part that the message names with the source, because only the first item was used.

## PS0613

- Name: `InvalidPartName`
- Meaning: An item name is not a valid part name and was ignored.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The item is ignored and a save leaves it out. Nothing to do unless content is missing.

## PS0615

- Name: `ZipRecovered`
- Meaning: The entry list was rebuilt from local headers.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the deck, because the directory of the archive was lost and the last parts can be missing. Ask for the original file if content is missing.

## PS0616

- Name: `TruncatedZipEntry`
- Meaning: The final entry is truncated and was dropped.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The file was cut off. Copy it again; what came through can be saved as a new file.

## PS0617

- Name: `LocalHeaderMismatch`
- Meaning: Local and central headers disagree.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Check the parts that the message names if the file comes from an unknown source.

## PS0620

- Name: `Zip64Required`
- Meaning: Zip64 is needed but Zip64Mode.Never was requested.
- Severity: error
- Raised by: reading or writing a file

Remediation: Leave out `zip64`, or set it to `ifNecessary`.

## PS0621

- Name: `PartNamePrefixConflict`
- Meaning: A part name is also the folder of other parts.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do unless another program refuses the file; then save it anew.

## PS0623

- Name: `MissingContentType`
- Meaning: A part has no content type; one was inferred.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Correct the program that wrote the file.

## PS0624

- Name: `DuplicateContentTypeEntry`
- Meaning: A duplicate Default or Override was ignored.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0625

- Name: `OverrideForMissingPart`
- Meaning: An Override names a part that does not exist.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0626

- Name: `ContentTypesMissing`
- Meaning: [Content_Types].xml is missing or unreadable (warning when recovered).
- Severity: error
- Raised by: reading or writing a file

Remediation: Compare the slides with the source when the deck was read, because the types of the parts were inferred. Otherwise copy the file again.

## PS0627

- Name: `NonCanonicalContentTypes`
- Meaning: Default@Extension with a dot or uppercase letters.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0630

- Name: `DuplicateRelationshipId`
- Meaning: A duplicate relationship ID was ignored.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Check the pictures and links of the part that the message names, because only the first relationship with the ID was used.

## PS0631

- Name: `InvalidTargetMode`
- Meaning: TargetMode is neither Internal nor External.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The relationship was read as internal. Check the link that the message names.

## PS0632

- Name: `InvalidRelationshipTarget`
- Meaning: An internal target does not resolve to a valid part name.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The part behind the relationship was not found. Check the slide or the picture that the message names, and insert it again if it is missing.

## PS0633

- Name: `DanglingRelationship`
- Meaning: An internal target part does not exist; the relationship is kept.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do if the content is complete; otherwise insert the missing part again.

## PS0634

- Name: `RelationshipTypeCaseMismatch`
- Meaning: A relationship type matched a known type only case-insensitively.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0635

- Name: `RelationshipsOfRelationshipsPart`
- Meaning: A relationships part has its own relationships part, which was ignored.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; the part has no meaning and a save leaves it out.

## PS0636

- Name: `InvalidRelationshipsPart`
- Meaning: A relationships part has the wrong root element or namespace.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The relationships of the part were not read. Compare its content with the source.

## PS0637

- Name: `InvalidInterleavedPart`
- Meaning: Interleaved pieces are incomplete or inconsistent.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Copy the file again, because a part of it is missing.

## PS0640

- Name: `ForbiddenMarkupInCoreProperties`
- Meaning: Markup compatibility or a DTD in the core properties part.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do; check title and author with `setProperties` if they are missing.

## PS0650

- Name: `UndeclaredMcePrefix`
- Meaning: An MCE attribute names an undeclared prefix.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The attribute was ignored. Nothing to do unless content is missing; then correct the program that wrote the file.

## PS0651

- Name: `MustUnderstandNotUnderstood`
- Meaning: mc:MustUnderstand names a namespace PowerSharp does not understand.
- Severity: error
- Raised by: reading or writing a file

Remediation: Open the file in the program that wrote it and save it without the extension that the message names.

## PS0652

- Name: `InvalidAlternateContent`
- Meaning: Malformed mc:AlternateContent.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The alternate content was read as far as possible. Check the element that the message names.

## PS0653

- Name: `NonIgnorableUnknownNamespace`
- Meaning: Content in an unknown, non-ignorable namespace was preserved.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do; the content is kept and written again.

## PS0654

- Name: `AlternateContentBranchDropped`
- Meaning: A branch of mc:AlternateContent was dropped after an edit.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do if the edited element looks right. The branch that was dropped described the element as it was before the edit.

## PS0660

- Name: `TransitionalOnlyContentDropped`
- Meaning: Content not allowed in Strict was omitted.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Save with the conformance `transitional` to keep the content.

## PS0670

- Name: `CfbHeaderDeviation`
- Meaning: A CFB header field deviates without preventing reading.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0671

- Name: `CfbChainCorrupt`
- Meaning: A CFB sector chain loops or leaves the file.
- Severity: error
- Raised by: reading or writing a file

Remediation: The compound file is damaged. Copy the file again.

## PS0672

- Name: `CfbUnreachableEntry`
- Meaning: A CFB directory entry is not reachable from the root.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; the entry was deleted earlier.

## PS0673

- Name: `CfbDuplicateName`
- Meaning: Two entries in one storage share a name.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the objects of the file, because only one of the entries was used.

## PS0674

- Name: `CfbShortChain`
- Meaning: A CFB stream's chain is shorter than its size.
- Severity: warning
- Raised by: reading or writing a file

Remediation: The stream was cut off. Copy the file again and compare the content.

## PS0675

- Name: `CfbTruncatedSector`
- Meaning: The file ends inside a sector.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do unless content is missing; then copy the file again.

## PS0676

- Name: `CfbVersion4Used`
- Meaning: The writer switched to version 4 because of size.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do. The programs that read version 3 also read version 4, except very old ones.

## PS0680

- Name: `ExtensionMismatch`
- Meaning: The file-name extension contradicts the detected format.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Rename the file to the extension of its format.

## PS0681

- Name: `ContentTypeSignatureMismatch`
- Meaning: A part's declared content type {declared} contradicts its signature {signature}.
- Severity: info
- Raised by: reading or writing a file

Remediation: Nothing to do; the picture or the media file was read by its signature.

## PS0690

- Name: `NonUtfXmlEncoding`
- Meaning: An OOXML part uses an encoding other than UTF-8 or UTF-16.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly. Correct the program that wrote the file.

## PS0691

- Name: `Xml11Document`
- Meaning: A part declares XML 1.1.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Nothing to do for this deck: the next save writes it correctly.

## PS0692

- Name: `InvalidXmlCharactersReplaced`
- Meaning: {count} forbidden XML characters were replaced with U+FFFD.
- Severity: warning
- Raised by: reading or writing a file

Remediation: Check the text that the message names and type the lost characters again.
