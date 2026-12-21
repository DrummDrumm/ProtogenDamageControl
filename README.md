# Protogen Systems Damage Control

A Space Engineers client plugin (Pulsar): a hull and damage-control panel for the ship you fly.

It draws the ship you're flying on the HUD as 3D line art, turning slowly or held as a still snapshot. The pictures are made from the blocks' own models. Damaged, offline and lost blocks are marked, and the panel keeps a damage log.

![The Hull panel in each of the six styles](docs/styles-wide.png)

It works in the plain game and with any mods: every block is drawn from its own model file, the game's or the mod's (a model that can't be read is drawn as a box). Nothing in it needs a particular server; on servers with a ship core mod the footnote shows the core's class, elsewhere "Large ship", "Small ship" or "Station".

Each picture is saved the first time it is drawn (`Storage\ProtogenDamageControl\Images\Ships`) and used again, in later sessions too, until the ship's blocks, or the look change. Pictures are saved compressed (BC7, a quarter of the size; `/hull compress off` saves new ones uncompressed). With **Save every look** on (Style tab, `/hull ahead`, on by default) the plugin also draws and saves the ship in all five looks in the background once the look on show is ready, so changing the look later only loads saved pictures. Looks that share a drawing are made together; it takes a few minutes on one core and about 75 MB a ship. The 32 most recently used sets are kept.

It only reads your own grid, which is already on your PC. It shows nothing the game doesn't already give you, and nothing runs on the server.

The line art is drawn on the graphics card, on a device of the plugin's own: a whole turning set in a second or two, where the processor takes up to a minute. `/hull gpu on|off` switches the card on and off (off, or if the card can't, the processor draws instead), and `/hull gputest` times a whole set both ways. How it works and what was measured: [docs/gpu-drawing.md](docs/gpu-drawing.md).

**Status: 0.1.4, an early version.** It builds for net48 and net10.0 and is in use under Pulsar on .NET 10 on one PC with one graphics card. Other cards and the net48 build are untested.

**Bugs, questions and feature requests:** join the [Protogen Systems Discord](https://discord.gg/7385kKGj8T), or open an
[issue on GitHub](https://github.com/DrummDrumm/ProtogenDamageControl/issues). For a bug, say what you were doing and what happened, and
add a screenshot or your game log if you can (check the log for personal details before posting it).

## Use
- Sit in a cockpit and the panel shows up. With the defaults, the hull and the damage log share one **Damage Control** panel in the top right.
- **Ctrl+Shift+\\** shows or hides the panel.
- **Settings window:** press **Config** next to the plugin in Pulsar, or type `/hull settings` in game. It has four tabs:
  - **Settings:** on/off, the layout (two panels, one panel, compact, ship only or log only), the status board and its details, the number of damage and log lines, the LCD apps and their transparent background, when the panel shows, the show/hide key, the mouse key, and buttons for Place panels, Reset baseline and Clear log. Its preview is the whole screen to scale: drag a panel to move it, its corner to size it.
  - **Style:** style, ship look, ship colour, theme, backgrounds, drawing options, turning or a snapshot still, turn, roll and tilt sliders, four static views, labels and damage labels. Its preview shows the panels alone, as large as they fit.
  - **2nd Screen:** the panels on a second screen, alone or beside the System Map (see **Second screen**). Its preview shows what that window shows, the status board's own strip included.
  - **Help:** how to use the plugin (`/hull help` opens it straight away).
  - Changes apply and save at once. The previews use your ship when you're seated and an example ship otherwise. **Defaults** resets every option but keeps panel places, custom themes and ship baselines.
- **Mouse:** hold **Ctrl+Alt** in game for the mouse cursor all the Protogen Systems plugins share, then drag a panel to move it, mouse wheel to size it (Shift+wheel: width), right click to hide it. The settings window changes the held key (a side mouse button works) or switches this off.
- `/hull move` lets you place the panels:
  - drag a panel to move it
  - mouse wheel to resize it (it keeps its centre)
  - Shift+wheel to change its width
  - right click to hide or show it
  - Enter to save, Esc to cancel (from the settings window's Place panels button, both go back to the settings window)
  - The other Protogen plugins' HUD panels show as blue outlines with their names, and the game's own HUD parts (toolbar, status plates, chat) in grey: faint when hidden now, dashed for ones that only show for a while (a target view, a docking picture). So you can keep the panels apart. The Settings tab's **preview** is the whole screen to scale, with the panels as they look and the same outlines: drag a panel there to move it, or pull its bottom right corner to size it. Virtual Displays' HUD tab can move and size them too. The plugins pass each other only names and places, on your PC.
  - When you aren't flying a ship, it shows an example ship.

### `/hull` commands
| Command | What it does |
|---|---|
| `/hull` | Lists the commands and shows the current settings. |
| `settings` / `help` | Opens the settings window, or its Help tab. |
| `reset` | Makes the ship as it is now the baseline, so nothing counts as lost. Also clears the log. |
| `clear` | Empties the damage log. |
| `on` / `off` | Turns the panel on or off. This is saved. |
| `one` / `two` | Shows one combined Damage Control panel, or the hull view and the damage log as two panels. |
| `minimal` | Shows only the picture, with no damage lines. |
| `board [off / panel / own]` | The status board: off, a row in the panel, or a slim strip of its own. With no word it steps through the three. |
| `board icons / lines / badges / rings / slim` | The status board's style. |
| `intact` | Shows or hides the "Hull intact" bar with its block count (`[Hull] HullBar`; also **Hull intact bar** on the Settings tab). |
| `labels` | Labels the command deck, engineering and the main drives on the pictures, or not. |
| `damagelabels` | Names the worst-hit system blocks on the pictures, or not. |
| `details` | Under the status board, a line for each faulty system with what it needs, or not. |
| `snapshot [degrees]` | Holds the 3D line art as a still, drawn large and sharp: the angle on show, or the one given (0 = from starboard, 90 = from ahead). |
| `color <name>` | The ship's line colour: `theme`, `cyan`, `amber`, `phosphor`, `mono`, `cream` (the Scan style's own) or `red` (the MCRN theme's own). `[Hull] ShipColor`. |
| `shiponly` | Only the ship's picture on screen: no panel, title, frame, background or text. |
| `logonly` | Only the damage log and the status board: no ship picture. While nothing else shows the picture (the second screen, an LCD or Virtual Displays app), the pictures aren't drawn at all, which saves the work while the ship is being hit. |
| `view <1-4>` | Shows that static view: a still with its own turn, roll and tilt, kept as you change it. `[Hull] StaticView`, `StaticViews`. |
| `roll <degrees>` | Rolls the ship about its length in the 3D line art, -180 to 180 in steps of 6. The turning view always turns like a turntable. `[Hull] TurnRoll`. |
| `tilt <degrees>` | Tilts the 3D view, -90 to 90 in steps of 6. |
| `spin` | Turns the 3D line art, or holds it still. |
| `3d spin` | Turns the 3D line art again (as `spin` does). |
| `background <name> [10-100]` | The background behind the ship's pictures: theme, none, grid, static, blocks, scan, blueprint, tactical, radar or deck, and how strongly it shows. |
| `infobg <name> [10-100]` | The same for the background behind the readouts (the text rows). |
| `style <name>` | Sets the damage panel's style (see **Styles**). It also switches the pictures to the look that suits that style. Add `keep` to leave the look alone, e.g. `style deck keep`. |
| `lines` / `blend` / `xray` / `glow` / `streak` | Sets the look of the ship pictures (see **Looks**). The default is `blend`. |
| `compress [on\|off]` | Saves new pictures compressed (default) or uncompressed. `[Hull] CompressPictures`. |
| `theme <name>` | Uses a built-in theme or a custom one. |
| `key <keys>` | Changes the toggle key, e.g. `key Alt+H`. Use `key none` to have no toggle key. |
| `screen [on / off]` | Shows the panels in a window on a second screen (see **Second screen**). With no word it switches. |
| `screen share off / left / right / top / bottom [10-70]` | Shares that monitor with the System Map: the side the panels take, and how much of it in percent. |
| `screen hud [on / off]` | Keeps the panels on the HUD too while they are on the second screen. |
| `screen monitor <n>` | Which monitor the window fills (0 = the last one it was on). |
| `screen layout hud / two / one / compact / ship / log` | The second screen's own layout: the HUD's, two panels, one panel, compact, the ship only or the log only. |
| `screen board hud / off / panel / own` | The second screen's own status board: the HUD's, none, in the panel or a strip of its own. |
| `gpu [on / off]` | Draws the line art on the graphics card (default) or on the processor. With no word it says which. |
| `gputest` | Times a whole turning set of the ship you fly both ways and says the result in chat. |
| `reload` | Reads the ini file again. |

## Second screen
**On a second screen** (2nd Screen tab, or `/hull screen`) shows the panels in a window of their own on another monitor, drawn as large as they fit. It shows what the HUD shows: your own ship, with the same style, look and theme, and the same panels unless you give it its own.

- **Screen** picks the monitor. Auto uses the one the window was last on, else the first that isn't the main one. With only one monitor it opens as a normal window.
- Double-click the window to switch between filling the screen and a normal window you can move and size. Clicking it never takes the keyboard or mouse from the game.
- It opens the way you left it: on the same monitor, filling the screen or as a normal window, and a normal window at the same place and size (maximised too). A monitor picked under **Screen** wins over the last one it was on.
- While the window is open the panels leave the HUD, unless **On the HUD too** is ticked.
- **Layout** and **Status board** on the 2nd Screen tab are the window's own, apart from the HUD's: the window can show the damage log and the status board while the HUD shows only the ship, or the other way round. **Same as the HUD** follows the Settings tab.
- The window closes with the world and comes back with the next one. Closing it yourself turns the setting off.
- **Share the screen** puts the panels on the same monitor as the SDX2 System Map's own second-screen window: left, right, above or below the map, taking 10 to 70 percent of the monitor. The map makes room for them, and the panels go to the monitor the map is on. While the map's window isn't open, or isn't filling its screen, the panels fill the whole monitor. This needs a System Map build that knows about sharing; with an older one the two windows overlap.
- Settings: `[Hull] SecondScreen`, `SecondScreenMonitor`, `SecondScreenShare`, `SecondScreenSharePercent`, `SecondScreenHud`, `SecondScreenLayout`, `SecondScreenBoard`.

The window is drawn outside the game (Windows GDI+), on its own thread, from a list the game thread records only when something on the panels changed.

The window needs Windows. On Linux (Pulsar's native build) it is left out: the 2nd Screen tab and `/hull screen` say so, and the HUD panels and the LCD apps are unchanged.

## Status board
An optional row of icons, one for each critical system the ship was built with: drives, RCS (thrusters and gyros), power, tanks, helm, weapons and hull. The colours are the same in every theme:

| Colour | Meaning |
|---|---|
| Green | All good. |
| Amber | Some damage, but everything still works. |
| Red | A block is lost, broken or under half its integrity. For the hull: more than a quarter of the armour hurt or gone. |
| Grey, struck through | None of that system is left working. |

**Board style** (`[Hull] StatusStyle`, or `/hull board <style>`) picks how it is drawn:

| Style | What it shows |
|---|---|
| `icons` | Your own blocks' pictures from the build menu (the commonest block of each system), tinted. A drawn icon stands in when a block has no picture. |
| `lines` | Thin line-art icons. |
| `badges` (default) | Solid coloured tiles with the icon cut out. |
| `rings` | A ring showing how much of the system still works, with a count such as DRV 1/2. |
| `slim` | One text-high row: the lowest profile. |

The four drawn styles are previewed in `docs\status-board-styles.png`. The icons are sprites in `Images\Status`, which you can replace.

![The status board styles](docs/status-board-styles.png)

**Status board** on the Settings tab (`[Hull] StatusBoard=off / panel / own`) turns it off, puts it in the panel above the damage lines (the default), or makes it a slim strip of its own (`[Panel hull.status]`) that you place with Place panels. The LCD damage log shows it too unless it is off.

## Labels
- **Damage labels** (`DamageLabels`) name the worst-hit system blocks on each picture, up to three, one of each kind of system first: lost ones first, then ones too damaged to work, then the most damaged. A leading tag in square brackets is left off the name, and a long name is cut in the middle. Each name is in its mark's colour, with a dashed leader to the mark: over a wide picture, beside a tall one. Names that don't fit side by side are left out, the least bad first.
- **Labels** (`Labels`) point out the command deck (the main group of cockpits), engineering (the largest group of reactors and batteries) and the main drives on each picture, with dashed leaders. Small pictures use CMD, ENG and DRV; the front and rear views have none.

## LCD apps
Damage Control adds six scripts to the script list of every LCD, cockpit screen and programmable block screen (**Edit text → Script**):
- **Damage Control - Hull:** the ship picture with its damage marks, in the panel's style.
- **Damage Control - Damage Log:** hull intact, systems, the worst-hit blocks and the damage log.
- **Damage Control - View 1** to **View 4:** only the ship's pictures, with damage marks and labels, filling the screen. View 1 shows static view 1's snapshot, View 2 static view 2's, and so on: each with its own turn, roll and tilt, set with **View 1** to **View 4** on the Style tab (`/hull view 2`). Each is drawn once in the background and saved; a view that isn't set yet says so.

Each shows the grid the screen is on, and only to a player who can use that screen. Each one is sized to fit the screen. These apps run on your PC only, so other players see the screen blank. A player without the plugin who can use the screen (a faction mate, say) also switches it back to no script for everyone when they come near it: the game does that with any script it doesn't know. Pick the script again afterwards, or keep the apps to screens only you can use. Turn them off with **LCD apps** in the settings window (`[Hull] LcdApps=false`). Previews on square, wide and cockpit screens are in `docs\lcd-apps.png`.

![The Hull and Damage Log apps on square, wide and cockpit screens](docs/lcd-apps.png)

### On Virtual Displays' screens

With the **Protogen Systems - Virtual Displays** plugin loaded, the same apps are offered on its in-cockpit screens
as *DMG - Hull*, *DMG - Damage log* and *DMG - View 1* to *View 4*, for the ship you sit in. View 1-4 show static
views 1-4 the same way. Like the LCD apps they never turn: they show the saved snapshot (the still view)
even while the HUD's picture turns. Each screen is drawn once and redrawn when the ship's damage, the theme or the
screen's size changes. Without Virtual Displays nothing changes.

It also hands Virtual Displays the ship's picture for its own orange screens (*SHIP - Hull console (orange)* and *SHIP -
Power distribution*): the snapshot or static view whose shape best fits the screen, with its damage marks and
callouts and where the reactors, batteries and drives fall in it. Those screens recolour it; nothing new is drawn.

## Snapshot

The ship is always drawn as 3D line art. **Turns** (Style tab, `/hull spin`) turns it slowly; **Snapshot** (`/hull snapshot`) holds the angle on show as a still, which is then drawn at full size (2048 pixels) in a few seconds. **Still angle** or `/hull snapshot 135` picks the angle. The flat sides of earlier versions were removed, and their saved pictures are deleted the first time this version draws a ship.

- **HUD panel:** the turning picture, or the snapshot when it is held.
- **LCD apps and Virtual Displays screens:** always the snapshot, never turning, even while the HUD turns. The `HullSides` Custom Data lines of earlier versions no longer do anything.

## Transparent backgrounds
- **Transparent HUD panel** (`TransparentHud`) leaves out the panel's dark backing and the panel background's solid colour. The lines, text and ship are still drawn, and so are the grids, arcs and marks.
- **Transparent LCD background** (`TransparentLcd`) does the same for the LCD apps. On a transparent LCD you see through the screen; on other LCDs the screen's own background colour shows.
- Both are on the settings window's Settings tab.

## Styles
Every style draws your ship's own line art, made from its blocks' models. A style sets the colours and how damage is marked (it draws no background of its own; see **Panel background**), and it switches the pictures to a look of its own (see **Looks**). Previews of each style on the Eclipse Barge, with made-up damage: the whole Damage Control panel in `docs\styles-tall.png`, the Hull panel alone in `docs\styles-wide.png`.

| Style | Look | Damage | Suits |
|---|---|---|---|
| `classic` | The theme's colours (the original look). | Lit boxes. | any look |
| `scan` | Pale gold lines, with the hull shaded dark. Labelled ANALYSIS. | The damaged section is flooded red and ringed. | `lines` |
| `blueprint` | White lines, with the ship's name in spaced capitals. | Orange, yellow and red outlined boxes. | `glow` |
| `tactical` | Olive plates with bright edges. | Outlined boxes. | `xray` |
| `radar` | Mint-white lines. Labelled COMPOSITE SCAN. | Outlined boxes. | `streak` |
| `deck` | A cyan outline with dashed deck lines (12 decks, counted from the nose). | Orange bars across the hull, with callouts such as "HULL DAMAGE / DECK 06-08". | `lines` |
| `auto` (default) | Picks from the theme: UNN and Corporate get `deck`, MCRN `tactical`, OPA `radar`, the rest `classic`. | | |

Ini key: `[Hull] Style=auto`.

## Backgrounds
There are two backgrounds: one behind the ship's pictures (**Hull view**) and one behind the readouts, the rows of text (**Readouts**). The themes' and the styles' backgrounds are all choices for either, and any of them can go on any theme. A preview is in `docs\panel-backgrounds.png`.

| Background | What it draws |
|---|---|
| `theme` (default) | The background the theme comes with: a faint grid, or the noise picture of Tactical and Tactical (Alt). |
| `none` | Nothing. |
| `grid` | The themes' faint grid. |
| `static` | The Tactical theme's noise: fine static with scan lines. |
| `blocks` | The Tactical (Alt) theme's noise: blocky digital noise. |
| `scan` | A fine square grid on black. |
| `blueprint` | A deep blue glow over a drafting grid. |
| `tactical` | A dot grid, range arcs, cross hairs and corner brackets. |
| `radar` | Yellow + marks on black. |
| `deck` | Edge lines in the theme's colour. |

- **Hull view** and its **Strength** are on the settings window's Style tab (`[Hull] Background=theme`, `BackgroundStrength=0.6`). `/hull background blueprint 40` sets both.
- **Readouts** and its **Strength** are on the Style tab (`[Hull] InfoBackground=theme`, `InfoBackgroundStrength=0.6`). `/hull infobg none` sets it from chat.
- The readouts' background is dimmed by a dark plate in the theme's background colour, so the text stands clear of it. `none` leaves the text on the plain panel.
- Strength runs from 0.1 to 1 and applies to a picked background, not the theme's own.
- In a panel with pictures and text, the split is just under the pictures' legend. A panel with only text (the damage log on its own, the LCD damage log) uses the readouts' background throughout.
- The slim status strip and the LCD view apps are not affected. Theme logos and emblems (UNN, MCRN, OPA) are not backgrounds and stay with their themes.

## Looks
The look is how the ship itself is drawn. All of them are made from the same models; the last two were added for the styles. A preview of every look on the Eclipse Barge is in `docs\looks.png`.

![The five looks](docs/looks.png)

| Look | How the ship is drawn | Used by |
|---|---|---|
| `lines` | Shape and structure lines. | `scan`, `deck` |
| `xray` | Every block's edges, through the whole ship. | `tactical` |
| `blend` (default) | Lines shaded by height, outside fittings brighter, a faint x-ray inside. | `classic` |
| `glow` | The x-ray with a soft glow around every line. | `blueprint` |
| `streak` | The x-ray with its bright lines streaked along the ship's length. | `radar` |

Ini key: `[Hull] ShipLook=blend`. A new look redraws the pictures once.

## Themes
Built in: Amber, Cyan, Classic, Phosphor, Mono, UNN, MCRN, OPA, Corporate (each of those four with an Alt), Tactical and Tactical (Alt), which come with noise backgrounds, and six templates in the SDX2 System Map's colours: Map Classic, Map Tachi, Map UNN, Map Belter, Map Protogen and Map OPA. Custom themes go in `[Theme …]` sections of the ini.

## Files
Everything is in `Storage\ProtogenDamageControl\` under the game's user data folder (normally `%AppData%\SpaceEngineers`; with `-appdata`, the folder you gave):
- `ProtogenHullView.ini` holds the settings:
  - `[General]`: Enabled, Theme, ToggleKey, HideWithGameHud, ShowInFirstPerson, ShowOnFoot, ShowOnFootRange
  - `[Hull]`: Combined, Minimal, ShipOnly, LogOnly, BoardDetail, DamageLabels, StatusBoard, StatusStyle, Background, BackgroundStrength, InfoBackground, InfoBackgroundStrength, HullBar, DamageLines, LogLines, Pictures, ShipLook, Labels, OutlineDrives, Spin, Yaw, TurnAxis, TurnTilt, ClassFootnote, TransparentHud, LcdApps, TransparentLcd, LcdView1 to LcdView4
  - `[Panel hull.view]`, `[Panel hull.log]` and `[Panel hull.status]`: where each panel goes
  - `[Theme …]`: custom themes
  - The plugin reloads the file when it changes on disk.
- `Hull\<entityId>.txt` holds each ship's baseline. This is the list of blocks the ship should have, so the panel can show which ones are lost.
- `Images\Ships\HullView_Turn_*.dds/.png` are the ship pictures, one set per ship shape and look. They're redrawn when the ship's blocks change, and only the 32 most recently used sets are kept.
- `Images\` and `Images\Sprites\` are optional. Put theme logos or frame sprites here to override the built-in ones.

## Build / deploy
`.\Deploy-LocalDev.ps1` does three things:
- builds net10.0
- copies the result to `%AppData%\Pulsar\Legacy\Local\ProtogenDamageControl` as `plugin.dll`, `plugin.pdb` and `plugin.xml` (with `<Runtimes>CoreCLR</Runtimes>`)
- backs up the old files to `artifacts\local-backups`

It never creates `Pulsar\Interim`. In Pulsar, select **Protogen Systems Damage Control** under local plugins, then restart the game.

`Tools\ScreenTest` tries the second screen outside the game: it reads DDS pictures with the plugin's own reader, draws the example panels to a PNG the way the window does, and opens the window for a moment. Its `previews` mode draws the pictures in `docs\` from a local blueprint. `Tools\GpuTest` runs the graphics-card drawing beside the processor drawing on a local blueprint and times both.

The project also builds for net48 (Pulsar Legacy): `dotnet build ClientPlugin\ProtogenDamageControl.csproj -c Release -f net48`.

## Source
- `ClientPlugin\Shared\` has the hull model, renderer, wireframe, labels and theme code.
- `ClientPlugin\Art\` has the built-in frame sprites and logos.
- `HullMonitor.cs` reads the grid and makes the pictures.
- `HullOverlay.cs` handles the draw hook, the `/hull` commands and the toggle key.
- `MoveScreen.cs` is the screen behind `/hull move`.
- `LcdApps.cs` holds the LCD scripts and their sprite canvas.
- `SettingsScreen.cs` is the settings window, and `HullHelp.cs` holds its Help text.
- `HullConfig.cs` and `HullSettings.cs` handle the ini.
- `ImageResolver.cs` finds images.

## Disclaimer

Protogen Systems is an unofficial fan project. I made these plugins for my own personal use on the Sigma Draconis
Expanse 2 server; they are free, and anyone is welcome to use and enjoy them. The name is a nod to *The Expanse*.
This project is not affiliated with, endorsed by or sponsored by the creators or rights holders of *The Expanse*,
Keen Software House (Space Engineers), or the Sigma Draconis server. All trademarks belong to their respective owners.
