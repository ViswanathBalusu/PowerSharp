//! `LINKS`, `TAGS` and `ELEMENTS` (docs/formats/psdl.md section 5.10).
//!
//! They have no effect on pixels, so the records are validated and dropped. The associated content of a tag is in optional
//! sections, which this decoder skips.

use crate::error::Error;
use crate::header::{LINK_RECORD_1_0, Layout, SectionKind, TAG_RECORD_1_0};
use crate::reader::Reader;
use crate::strings::Strings;

pub(crate) fn check(layout: &Layout<'_>, strings: &mut Strings<'_>) -> Result<(), Error> {
    const RESERVED: &str = "a reserved field is not 0";
    const UNUSED: &str = "a field that the record does not use is not 0";

    let links = layout.section(SectionKind::Links);
    for record in links.iter() {
        let record = record?;
        let kind = record.member_up_to(0, 3, "the value is not a known LinkKind")?;
        record.zero(2, 2, RESERVED)?;
        record.zero(12, 4, RESERVED)?;
        if kind == 2 {
            record.member_up_to(1, 4, "the value is not a known NamedAction")?;
        } else {
            record.zero(1, 1, UNUSED)?;
        }
        match kind {
            0 | 3 => strings.required(&record, 4)?,
            1 => {
                record.int31(4)?;
            }
            _ => record.zero(4, 4, UNUSED)?,
        }
        if kind == 3 {
            strings.optional(&record, 8)?;
        } else {
            record.zero(8, 4, UNUSED)?;
        }
        if links.stride > LINK_RECORD_1_0 && strings.plus_one(&record, 16)? && layout.minor < 2 {
            return Err(record.malformed(16, "a file of this minor version has no screen tips"));
        }
    }

    let tags = layout.section(SectionKind::Tags);
    for record in tags.iter() {
        let record = record?;
        record.member_up_to(0, 24, "the value is not a known StructureRole")?;
        record.zero(1, 1, RESERVED)?;
        let flags = record.u16(2)?;
        if flags & !3 != 0 {
            return Err(record.unknown(2, "a tag flag that is not defined is set"));
        }
        for text in [4, 8, 12, 16] {
            strings.optional(&record, text)?;
        }
        if flags & 1 == 0 {
            record.zero(20, 16, UNUSED)?;
        } else {
            record.sized_rect(20, "the bounding box is not finite or has a negative size")?;
        }
        if flags & 2 == 0 {
            record.zero(36, 4, UNUSED)?;
        }
        if tags.stride > TAG_RECORD_1_0 {
            check_table_attributes(&record, layout.minor)?;
        }
    }

    for record in layout.section(SectionKind::Elements).iter() {
        strings.required(&record?, 0)?;
    }
    Ok(())
}
/// The attributes of table cells and lists that minor version 2 appended to a tag; 0 means that one is not given.
fn check_table_attributes(record: &Reader<'_>, minor: u16) -> Result<(), Error> {
    let scope = record.member_up_to(48, 3, "the value is not a known TableHeaderScope")?;
    let numbering = record.member_up_to(49, 9, "the value is not a known ListNumbering")?;
    record.zero(50, 2, "a reserved field is not 0")?;
    let rows = record.int31(52)?;
    let columns = record.int31(56)?;
    if minor < 2 && (scope != 0 || numbering != 0 || rows != 0 || columns != 0) {
        return Err(record.malformed(
            48,
            "a file of this minor version has no attributes of table cells and lists",
        ));
    }
    Ok(())
}
