//! Which commands of the page an island draws (spec 25 FR-RAS-260, FR-RAS-261, FR-NAT-067; T26.10.01), as the managed `IslandScopePrefix` and
//! `IslandBackdrop`.
//!
//! An island is the subtree of one layer. It is drawn under the transforms and clips that are open around the layer; the layers around it are not
//! opened, because what they do applies to the page. With a backdrop, what comes before the layer is drawn first, also without the layers around the
//! island. The managed side leaves out what cannot reach the island by the bounds that the list has; this does not change a pixel, so it is
//! not done here.

use ps_dl::{Command, Commands};
use ps_raster::{Budget, BudgetError, Buffer};

/// A layer of the page.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct IslandLayer {
    /// The index of its `PushLayer` command in the stream of the page.
    pub command: u32,
    /// Whether the page content before the layer is drawn too.
    pub backdrop: bool,
}

/// What is done with a command.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Step {
    /// It is executed.
    Run,
    /// It is left out.
    Skip,
    /// It and all that follow are left out.
    End,
}

/// Where the walk over the page is.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
enum Position {
    Before,
    /// In the layer, with the number of open scopes.
    Inside(u32),
    Behind,
}

/// Goes over the commands of the page and selects those of an island.
#[derive(Debug)]
pub struct Island<'a> {
    budget: &'a Budget,
    layer: IslandLayer,
    /// The scopes around the layer, by the index of their first command, in order.
    open: Buffer<u32>,
    /// The number of `open` that were passed.
    passed: usize,
    index: u32,
    position: Position,
}

/// Whether a command opens a scope.
#[must_use]
pub const fn is_opening(command: &Command) -> bool {
    matches!(
        command,
        Command::PushTransform(_)
            | Command::PushClip { .. }
            | Command::PushClipGlyphs(_)
            | Command::PushLayer(_)
            | Command::BeginTag(_)
            | Command::BeginArtifact(_)
            | Command::BeginElement(_)
    )
}

/// Whether a command closes a scope.
#[must_use]
pub const fn is_closing(command: &Command) -> bool {
    matches!(
        command,
        Command::PopTransform
            | Command::PopClip
            | Command::PopLayer
            | Command::EndTag
            | Command::EndArtifact
            | Command::EndElement
    )
}

impl<'a> Island<'a> {
    /// Finds the scopes around a layer.
    ///
    /// # Errors
    ///
    /// The budget has no room for them.
    pub fn new(
        budget: &'a Budget,
        commands: Commands<'_>,
        layer: IslandLayer,
    ) -> Result<Self, BudgetError> {
        let mut island = Self {
            budget,
            layer,
            open: Buffer::new(),
            passed: 0,
            index: 0,
            position: Position::Before,
        };
        for (command, index) in commands.zip(0..layer.command) {
            if is_opening(&command) {
                island.open.push(budget, index)?;
            } else if is_closing(&command) {
                island.open.pop();
            }
        }
        Ok(island)
    }

    /// Tells what is done with the next command of the page.
    pub fn next(&mut self, command: &Command) -> Step {
        let index = self.index;
        self.index = index.saturating_add(1);
        if index == self.layer.command {
            self.position = Position::Inside(0);
        }
        match self.position {
            Position::Before if self.open.get(self.passed) == Some(&index) => {
                self.passed += 1;
                match command {
                    Command::PushTransform(_)
                    | Command::PushClip { .. }
                    | Command::PushClipGlyphs(_) => Step::Run,
                    _ => Step::Skip,
                }
            }
            Position::Before if self.layer.backdrop => Step::Run,
            Position::Before => Step::Skip,
            Position::Inside(depth) => {
                let depth = if is_opening(command) {
                    depth.saturating_add(1)
                } else if is_closing(command) {
                    depth.saturating_sub(1)
                } else {
                    depth
                };
                self.position = if depth == 0 {
                    Position::Behind
                } else {
                    Position::Inside(depth)
                };
                Step::Run
            }
            Position::Behind => Step::End,
        }
    }
}

impl Drop for Island<'_> {
    fn drop(&mut self) {
        self.open.release(self.budget);
    }
}
