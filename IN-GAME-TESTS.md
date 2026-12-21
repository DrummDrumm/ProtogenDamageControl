# In-game tests

## Mouse on the panels (added 2026-11-28)

- [ ] Seated with the Damage Control panels up, hold Ctrl+Alt: drag a panel (it snaps as in /hull move), mouse wheel sizes it, Shift+wheel its width, right click hides it. It stays put after a restart.
- [ ] With the Suit HUD on too and its panel overlapping one of these, one drag moves only one of them.
- [ ] Settings window: *Mouse on panels: off* stops it; *Mouse key* binds a side mouse button for all the Protogen plugins.

## Heavy damage (added 2026-12-07)

- [ ] Grind or shoot off a few armour blocks: the marks and the log follow within a second or two, and the ship's picture stays as it was. About 15 s after the last block goes, the picture is drawn again without them.
- [ ] Keep removing blocks for more than two minutes without a 15 s pause: the picture is still drawn again, about every two minutes.
- [ ] Weld the blocks back: the marks clear, and the picture comes back after the same wait.
- [ ] Lose a thruster, then a ship core (SDX2): drives against RCS on the status board and the ship class still come out right.
- [ ] More than 40 faults on one picture (a big hole): the marks show as a few lit areas with one line round each, in every style, on the HUD, an LCD and the second screen. With fewer, each block has its own box as before.
- [ ] Merge a second grid on, then split it off (merge block or connector lock is not enough): the block count on the Hull intact bar matches the grid's.
- [ ] /hull reset while damaged: nothing counts as lost afterwards.

## Log only draws no pictures (added 2026-12-21, issue #1)

- [ ] Log only, no second screen, no Damage Control LCD app: grind blocks off. The log, the marks count and the board follow as before; the settings window never shows "Drawing ship", and the Ships folder under Storage gets no new pictures.
- [ ] Switch back to Two panels: the picture is drawn for the ship as it is now (Drawing ship shows briefly), damage marks included.
- [ ] Log only with a Damage Control hull app on an LCD in view: that LCD still gets its picture, and it updates after blocks are lost.
- [ ] Log only on the HUD, second screen open with Two panels: the second screen keeps its picture.
- [ ] Log only with only a Damage Log app in view (LCD or Virtual Displays): the log follows damage, and no pictures are drawn (no "Drawing ship" in the settings window).
- [ ] Switch to Log only while the 3D pictures are being drawn: drawing stops within a few seconds, and nothing is logged as failed.
