# Drawing the ship on the graphics card

Damage Control draws the ship's 3D line art on the graphics card. The pictures, their sizes (48 turning pictures at 560 px, the snapshot at 2048 px), the five looks, the saved files (BC7 DDS) and the `Picture` data the panel uses are the same as when the processor draws them. Only the costly part moved: the depth pass and the line drawing.

Written 2026-11-25, before the first run in game. Since then it has drawn and saved ships' sets in game (Pulsar on .NET 10, one PC, one card); the point under "What is not tested" that this settles is marked there.

## What was measured

Outside the game, on one PC (an RTX 2070), with the test program in `Tools\GpuTest`, on the largest local blueprint (1653 blocks, 519 of them armour):

| | Graphics card | Processor |
|---|---|---|
| A turning set: 48 angles, all three basis drawings (which make all five looks) | 1.7 s | 107 s on one core (2.2 s an angle) |
| A turning set, one look | 0.7 s | — |
| First picture of a new ship (device, shaders, placing the ship) | 0.9 s more, once | — |
| The snapshot at 2048 px, three drawings | 0.04 s | 3.3 s |

The processor figure is for one core. The plugin spreads a set over up to half the cores, so in game the processor drawing takes roughly 107 s divided by the cores in use. These times are drawing only: finishing each look, compressing to BC7 and writing the files still happen on the processor in both builds, and are not in the table.

How alike the pictures are (processor against card, brightness 0 to 255, averaged over the picture):

| Look | Mean brightness | Mean difference | Lit pixels more than 64 apart |
|---|---|---|---|
| Lines | 29.8 against 28.3 | 2.6 | 4 % |
| X-ray | 23.2 against 21.4 | 3.1 | 7 % |
| Blend | 34.7 against 33.3 | 2.7 | 4 % |

The card's pictures are a little dimmer where a model has many very short lines. Side by side (processor, card, difference ×2): [lines](gpu-compare-lines.png), [x-ray](gpu-compare-xray.png), [blend](gpu-compare-blend.png). The five finished looks from the card's drawing: [gpu-five-looks.png](gpu-five-looks.png). Glow and streak are made from the x-ray drawing by the same processor code as before.

## How it works

**A device of its own.** `GpuHull` (`ClientPlugin\Shared\GpuHull.cs`) makes its own Direct3D 11 device with SharpDX, the library the game ships and uses, on the same graphics card as the game. It never draws with the game's device or context and never runs on the render thread. The game's immediate context belongs to the render thread alone, and anything queued there would cost frame time. With a separate device the two only share the card's time, and the plugin's drawing threads do all the waiting. The game itself makes a short-lived second device at start-up (`MyPlatformRender.CreateRenderDevice`), so a second device in the process is nothing new. The only contact with the game's renderer is one read: `HullDraw` asks `MyRender11.DeviceInstance` (by reflection, it is internal) which card it is on. If that fails, the system's default card is used.

**The ship is placed once.** `ShipSurface.Bake` (`ShipSurface.Bake.cs`) turns the ship's parts into triangles and line segments in grid cells, which do not depend on the angle, and they are kept on the card until the ship's blocks change. Each line carries its kind (plate seam, model detail, box), how crowded its model's lines are, and whether its block is on the outside.

**Each angle** is then a handful of draw calls:
1. The surfaces into a depth buffer and a float picture holding the depth towards the viewer and the face's direction. The triangles' edges are drawn again as lines, slightly behind, to close the pin holes the card leaves where triangles meet without sharing corners.
2. For the blend look only: the far side of the ship (how thick it is at each pixel) and the nearest and farthest depth in view.
3. Per look, the lines added up into a float picture. The pixel shader compares each line pixel with the depth picture, so one pass draws the lines in view and a second, fainter pass draws those behind the hull (x-ray, and the outside fittings in blend). Each line's two end points are drawn as well, because the card leaves out a line's last pixel and drops lines shorter than a pixel, where the processor drawing counts both ends.
4. A finishing pass finds the outline, steps and folds from the depth picture, adds the look's fill or shading, scales down (2×2 samples per pixel at 560 px) through the same light curve, and writes one byte per pixel. That small picture is read back.

All the weights and thresholds are the processor drawing's constants, taken from `ShipSurface`. Anti-aliasing comes from the same scaling down as before.

**Falling back.** `HullDraw` (`ClientPlugin\HullDraw.cs`) is where `HullMonitor` now asks for pictures. With the setting on it tries the card; a picture the card can't draw is drawn on the processor at once. After two failures in a row the card is left alone, with one line in the log, until `/hull gpu on` or a restart. Looks the card doesn't draw (the flat views, outline) always go to the processor.

**Controls.**
- Settings, Pictures tab: **Draw on the graphics card** (`GpuDraw` in the ini, on by default).
- `/hull gpu` says the state; `/hull gpu on|off` switches it.
- `/hull gputest` times a whole turning set of the ship you fly both ways, in the background, and says the result in chat and in the game log. It saves and shows nothing. The processor half keeps several cores busy for up to a minute.
- Every set the plugin draws and saves is logged with its time and where it was drawn: `Hull: 48 angles in 1 look drawn and saved in … s (graphics card)`.

## What is not tested

Checked by building only: the plugin compiles for net48 and net10.0 with no errors. Checked by running outside the game: the drawing itself, the timings and the comparison above, on one card and one ship.

Needs the game:
- Loading under Pulsar (Interim, CoreCLR), and `SharpDX.D3DCompiler.dll` compiling the shaders from inside the game process: **done since**, the game log shows whole sets drawn on the graphics card and saved.
- Finding the game's card through `MyRender11.DeviceInstance`. On a PC with two cards a wrong guess would still draw, on the other card.
- Whether drawing a set causes a visible hitch in the game's frame rate. A set is about 150 short bursts of card work spread over a second or two, and the blend look's finishing pass is cut into strips so no single call is long, but this has not been watched in game.
- The setting's checkbox, `/hull gpu` and `/hull gputest` in game.
- A lost device (driver restart, card unplugged): the code drops everything and falls back, but this was not provoked.
- Other cards (AMD, Intel, older ones) and much larger ships. Pictures over 8192 px a side on the card are refused and go to the processor.

Known differences from the processor drawing: the card's lines are slightly dimmer in dense models (see the table), and single pixels differ along lines and edges.

## Trying it

1. Close the game. Run `.\Deploy-LocalDev.ps1` in this folder (it builds net10.0 and copies to `%AppData%\Pulsar\Legacy\Local\ProtogenDamageControl`).
2. In Pulsar, tick **Protogen Systems Damage Control**.
3. In a cockpit: `/hull gputest`, and look for `ProtogenDamageControl:` lines in the game log.

Settings and saved pictures are in `Storage\ProtogenDamageControl`.

To run the comparison outside the game: `dotnet build -c Release` in `Tools\GpuTest`, then `dotnet bin\Release\net10.0\GpuTest.dll "" <output folder>` (the first argument is part of a blueprint's name, or blank for the largest).
