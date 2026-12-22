//! The decoder's error type (docs/formats/psdl.md section 9.2).
//!
//! An [`Error`] is a small `Copy` value: a class, the place in the file, the absolute byte offset of the violating field and
//! a fixed text. Building one never allocates, so a failure can always be reported.

use core::fmt;

use crate::header::SectionKind;

/// The error class; the facade maps each one to a status of spec 26 section 6.2.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ErrorKind {
    /// The bytes violate the format (`PS_ERR_DECODE`).
    Decode,
    /// The major version is not 1 (`PS_ERR_UNSUPPORTED_VERSION`).
    UnsupportedVersion,
    /// The file uses something a newer minor version defines (`PS_ERR_UNSUPPORTED`).
    Unsupported,
    /// A size computation overflows or a count exceeds a limit (`PS_ERR_LIMIT`).
    Limit,
    /// An allocation failed (`PS_ERR_OUT_OF_MEMORY`).
    OutOfMemory,
}

/// A command stream of the file.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Stream {
    /// The stream of the page.
    Page,
    /// The stream of a sub-list.
    SubList(u32),
}

/// Where in the file an error was found.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Place {
    /// The file header or the file as a whole.
    File,
    /// An entry of the section table, by its zero-based index.
    Entry(u32),
    /// A section.
    Section(SectionKind),
    /// A command, by its zero-based index in its stream.
    Command(Stream, u32),
}

impl fmt::Display for Place {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        match self {
            Self::File => f.write_str("file header"),
            Self::Entry(index) => write!(f, "section table entry {index}"),
            Self::Section(kind) => write!(f, "section {}", kind.name()),
            Self::Command(Stream::Page, index) => {
                write!(f, "section COMMANDS, command {index} of the page")
            }
            Self::Command(Stream::SubList(list), index) => {
                write!(f, "section COMMANDS, command {index} of sub-list {list}")
            }
        }
    }
}

/// The numbers of an exceeded limit.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct LimitInfo {
    /// The name of the limit in messages, for example `max_display_list_commands`.
    pub token: &'static str,
    /// What the file asks for.
    pub requested: u64,
    /// What the limit allows.
    pub allowed: u64,
}

/// A rejected file.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Error {
    /// The class.
    pub kind: ErrorKind,
    /// The section, table entry or command.
    pub place: Place,
    /// The absolute byte offset of the violating field.
    pub offset: u64,
    /// What is wrong.
    pub what: &'static str,
    /// The numbers of an exceeded limit; `None` for an overflow and for every other class.
    pub limit: Option<LimitInfo>,
}

impl Error {
    pub(crate) const fn new(
        kind: ErrorKind,
        place: Place,
        offset: u64,
        what: &'static str,
    ) -> Self {
        Self {
            kind,
            place,
            offset,
            what,
            limit: None,
        }
    }

    pub(crate) const fn over_limit(
        place: Place,
        offset: u64,
        what: &'static str,
        limit: LimitInfo,
    ) -> Self {
        Self {
            kind: ErrorKind::Limit,
            place,
            offset,
            what,
            limit: Some(limit),
        }
    }
}

impl fmt::Display for Error {
    fn fmt(&self, f: &mut fmt::Formatter<'_>) -> fmt::Result {
        let Self {
            place,
            offset,
            what,
            ..
        } = self;
        match self.limit {
            Some(LimitInfo {
                token,
                requested,
                allowed,
            }) => write!(
                f,
                "{token}: requested {requested}, allowed {allowed} ({what}; {place}, byte offset {offset})"
            ),
            None => write!(f, "{what} ({place}, byte offset {offset})"),
        }
    }
}

impl core::error::Error for Error {}
