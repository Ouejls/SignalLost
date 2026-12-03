# L1 instrument resources

The HUD bundles **B612 Mono Regular**, the monospaced variant of B612.

- Source: https://github.com/polarsys/b612
- Revision: `48ac6ba67ecab8123e8e36d6aa05367db0c7b638`
- Original file: `fonts/ttf/B612Mono-Regular.ttf` (unmodified)
- License: SIL Open Font License 1.1, included in `OFL.txt`.
- Font binaries use the repository's existing Git LFS rules.

`MaintenanceArc.shader` draws analytic arcs with horizontal caps, pixel-sized
antialiasing, and a narrowly softened edge without a glow halo or connecting
strokes between the brackets. It is in Resources so runtime HUD creation keeps
the shader and font in player builds without depending on an OS font install.

The inner arcs unfold vertically only while a part is focused or held. On focus
loss the outer readout retracts before the inner arcs fold to the horizontal
midline. Hand calibration temporarily uses both rings as progress instruments,
with matching percentages on each side and a short 100% completion hold.

The task banner replaces the shared HUD's two-line header locally in L1. A
single large cyan title sits between two cyan vertical rails. After calibration,
the center block fades in, turns 180 degrees, splits and scans open to introduce
the level. After a short hold, the sequence reverses, joins, turns again and
scans open to the current stage. Subsequent stage changes reuse the same motion;
live counters update without replaying it.

Task text is bold over a translucent dark gray backing that expands and closes
with the cyan rails. L1 does not display the shared bottom hint plate or a
central completion card; completion remains in the animated task banner.

Detached/held modules reuse the outer arcs for alignment: left is absolute angle
error, right is the actual gameplay insertion tolerance. Green rises as the
error decreases and fills the arcs completely once within tolerance. Direction
and docking guidance stay beside the instrument and at the target socket.
