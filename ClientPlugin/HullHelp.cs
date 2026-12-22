namespace ProtogenHullView;

/// <summary>The settings window's Help tab: short instructions, as (heading, text) pairs.</summary>
public static class HullHelp
{
    public static readonly (string Heading, string Text)[] Topics =
    {
        ("GETTING STARTED",
            "1. Sit in a cockpit, seat or remote control. The Damage Control panel shows up in the top right.\n" +
            "2. The first time you sit in a ship, the plugin notes every block on it. That list is the ship's baseline: a block missing later counts as lost.\n" +
            "3. If the ship was already damaged, or you rebuilt it on purpose, press Reset baseline (Settings tab) or type /hull reset.\n" +
            "4. Ctrl+Shift+\\ shows or hides the panel. Place it with Place panels (Settings tab) or /hull move."),

        ("READING THE PANEL",
            "- The picture is your own ship, drawn from its blocks' models as 3D line art: turning slowly, or held as a still (a snapshot).\n" +
            "- Marks on the picture: damaged blocks (hurt but working), offline blocks (too damaged to work) and lost blocks (gone since the baseline). Their colours are in the legend.\n" +
            "- Damage labels (Style tab, /hull damagelabels) name the worst-hit system blocks on the picture, up to three (one of each kind of system first), each in its mark's colour with a dashed line to the mark.\n" +
            "- Under the picture: the worst-hit blocks, then the latest lines of the damage log.\n" +
            "- Log only (Layout on the Settings tab, /hull logonly) shows the damage log and the status board without the ship's picture. While no second screen, LCD or Virtual Displays app shows the picture either, it isn't drawn at all: lighter in a fight.\n" +
            "- Ship only (Layout on the Settings tab, /hull shiponly) takes away the panel, its title, frame, background and text: only the ship's picture is on screen, with its damage marks and labels.\n" +
            "- The footnote shows the ship's class (its ship core class on servers with ship cores, else large ship, small ship or station), when Class footnote is on.\n" +
            "- Hull intact bar (Settings tab, /hull intact) shows or leaves out the Hull intact bar and its block count."),

        ("SECOND SCREEN",
            "- On a second screen (2nd Screen tab, /hull screen) shows the panels in a window of their own on another monitor, as large as they fit. It shows what the HUD shows: your own ship.\n" +
            "- Layout and Status board on the 2nd Screen tab are the window's own (/hull screen layout two, /hull screen board own): the window can show the damage log and the status board while the HUD shows only the ship, or the other way round. Same as the HUD follows the Settings tab.\n" +
            "- Monitor picks the monitor. It needs a second monitor: with only one it stays off (the setting is kept) and opens once another is connected.\n" +
            "- Double-click the window to switch between filling the screen and a normal window you can move and size. Clicking it never takes the keyboard or mouse from the game.\n" +
            "- While the window is open the panels leave the HUD, unless On the HUD too is ticked (/hull screen hud).\n" +
            "- Share the screen puts the panels beside the SDX2 3D Star Map's own second-screen window, on the same monitor: left, right, above or below the map, taking the share you set " +
            "(/hull screen share right 30). The map makes room; while its window isn't open the panels fill the whole screen.\n" +
            "- The window closes with the world and comes back with the next one. Closing it yourself turns the setting off.\n" +
            "- The window needs Windows. On Linux it is left out; the HUD panels and the LCD apps work the same."),

        ("STATUS BOARD",
            "A row of icons, one for each critical system the ship was built with: drives, RCS (thrusters and gyros), power, tanks, helm, weapons and hull.\n" +
            "- Green: all good. Amber: some damage, but everything still works.\n" +
            "- Red: a block is lost, broken or under half its integrity (for the hull: more than a quarter of the armour hurt or gone).\n" +
            "- Grey, struck through: none of that system is left working.\n" +
            "- Board details (Settings tab, /hull details) adds a line under the board for each system with a fault: its worst block, what it needs (REBUILD for a lost block, WELD for a broken or damaged one) and how many more of that system have a fault (+2).\n" +
            "- Status board (Settings tab) puts it in the panel, makes it a slim strip of its own that you place with Place panels, or turns it off. /hull board does the same.\n" +
            "- Board style picks how it is drawn (/hull board icons, lines, badges, rings or slim):\n" +
            "    Game icons: your own blocks' pictures from the build menu, tinted. Line art: thin outlines. Solid badges: coloured tiles.\n" +
            "    Ring gauges: a ring showing how much of the system still works, with a count. Slim line: one text-high row."),

        ("BACKGROUNDS",
            "There are two backgrounds: one behind the ship's pictures and one behind the readouts (the rows of text). Any background can go on any theme.\n" +
            "- Hull view (Style tab, /hull background) sets the one behind the pictures.\n" +
            "- Readouts (Style tab; /hull infobg) sets the one behind the text. It is dimmed by a dark plate so the text is easy to read; None leaves the text on the plain panel.\n" +
            "- Theme's own: the one the theme comes with (a grid, or the noise picture of Tactical and Tactical (Alt)).\n" +
            "- None, Grid, Noise - static, Noise - blocks: no background, or one of the themes' backgrounds.\n" +
            "- Scan (fine grid), Blueprint (blue glow and drafting grid), Tactical (dots, range arcs and brackets), Radar (cross marks), Deck (edge lines): the styles' backgrounds.\n" +
            "- Strength sets how strongly a picked background shows (/hull background blueprint 40).\n" +
            "- With Transparent HUD panel on, the lines and marks stay and the solid colour is left out."),

        ("LABELS AND DRIVE OUTLINES",
            "- Labels (Style tab, /hull labels) point out three places on each picture: the command deck (the main group of cockpits), engineering (the largest group of reactors and batteries) and the main drives.\n" +
            "- Small pictures use CMD, ENG and DRV. The front and rear views have no labels."),

        ("STYLES AND LOOKS",
            "- A style sets the panel's colours, the backdrop and how damage is marked: classic, scan, blueprint, tactical, radar or deck. Auto picks one from the theme.\n" +
            "- A look is how the ship itself is drawn: lines, xray, blend, glow or streak.\n" +
            "- Picking a style also picks the look that goes with it (scan and deck lines, tactical xray, blueprint glow, radar streak). Pick another under Ship look afterwards if you want.\n" +
            "- A new look redraws the ship's pictures once; on a big ship that takes a second or two."),

        ("SIDES",
            "- The ship is drawn as 3D line art, in the ship look and theme you picked. It turns slowly while Turns is on (Style tab, /hull spin).\n" +
            "- Snapshot (Style tab, /hull snapshot) holds the angle on show as a still picture, drawn large and sharp in a few seconds. Still angle or /hull snapshot 135 picks the angle: 0 from starboard, 90 from ahead, 180 from port, 270 from astern.\n" +
            "- Ship colour (Style tab, /hull color cyan, amber, phosphor, mono, cream, red or theme) sets the colour of the ship's lines whatever the theme.\n" +
            "- The flat sides (top, side, front and the rest) were removed: a snapshot takes their place.\n" +
            "- Turn, Roll and Tilt (Style tab) set how the ship is seen: Turn about its vertical (the still's angle), Roll about its length (/hull roll 90), Tilt from above or below (/hull tilt 30, -90 to 90; 90 looks straight down). The turning view always turns like a turntable, with the roll and tilt you set. Each roll and tilt is drawn once and saved. View 1 to View 4 under the sliders (/hull view 2) are four static views: each keeps its own turn, roll and tilt; click one to show it, then the sliders change it.\n" +
            "- The turning pictures are drawn once per ship shape and look, in the background (up to a minute); the last pictures stay up until the new ones are ready.\n" +
            "- Every picture is saved the first time it is drawn (Storage\\ProtogenDamageControl\\Images\\Ships), compressed, and used again, in later sessions too, until the ship's blocks or the look change. The last 32 sets are kept. /hull compress off saves new pictures uncompressed, should compressed ones not show.\n" +
            "- Level turning (Style tab, /hull level) tilts the ship first and then turns it about the picture's upright, so the turning stays level on the screen whatever the tilt. Off: the ship turns about its own vertical and Tilt is how far above or below you watch it from.\n" +
            "- This build draws the 3D pictures on the graphics card (Style tab, /hull gpu on|off): a whole turning set in a second or two. If the card can't, the processor draws them as before. /hull gputest times a whole set both ways and says the result in chat and in the log.\n" +
            "- Save every look (Style tab, /hull ahead) draws and saves the ship in all five looks in the background once the look on show is ready: a few minutes and about 75 MB a ship, one core. Looks that share a drawing are made together. Changing the look later then only loads saved pictures.\n" +
            "- It works with any blocks: the game's own, and any mod's. Each block is drawn from its own model; one whose model can't be read is drawn as a box. Thrusters facing the way most of the thrust faces count as drives, the rest as manoeuvring (RCS) thrusters.\n" +
            "- LCDs running the Damage Control scripts show the snapshot: the still picture, with damage marks.\n" +
            "- The scripts run on your PC only. Other players see the screen blank, and a player without the plugin who can use the screen (a faction mate, say) switches it back to no script for everyone when they come near: the game does that with any script it doesn't know. Pick the script again, or use screens only you can use."),

        ("LCD VIEW APPS",
            "Damage Control - View 1 to View 4 are LCD scripts that show only the ship's pictures, with damage marks and labels, filling the screen.\n" +
            "- View 1 shows static view 1's snapshot, View 2 static view 2's, and so on (each with its own turn, roll and tilt, set with View 1 to View 4 on the Style tab). A view not set yet says so.\n" +
            "- Put them on screens like any script: Edit text, Script, then Damage Control - View 1."),

        ("PLACING THE PANELS",
            "Place panels (or /hull move) shows the panels over the game, with an example ship when you aren't flying one.\n" +
            "- Drag a panel to move it. Mouse wheel changes its size, Shift+wheel its width.\n" +
            "- In game, holding Ctrl+Alt (the mouse key all the Protogen plugins share) does the same to the panels in place.\n" +
            "- Right click hides or shows it. Enter saves, Esc cancels; both take you back to the settings window when you came from it.\n" +
            "- A panel keeps its centre when you change its size.\n" +
            "- The other Protogen plugins' HUD panels show as blue outlines with their names, and the game's own HUD parts (toolbar, status plates, chat) in grey: faint when hidden now, dashed for ones that only show for a while (a target view, a docking picture). So you can keep yours clear of them. The Settings tab's preview is the whole screen to scale, with the same outlines: drag a panel there to move it, pull its bottom right corner to size it.\n" +
            "- Layout (Settings tab) picks how many panels there are: Two panels has the hull and the damage log apart, to place each on its own; One panel has them together in Damage Control; Compact is one panel with only what is wrong, with as many lines as you pick; Ship only is just the ship's picture; Log only is the damage log without the picture."),

        ("CHAT COMMANDS",
            "/hull lists them all. The common ones:\n" +
            "- /hull settings opens this window; /hull help opens this tab.\n" +
            "- /hull reset makes the ship as it is now the baseline. /hull clear empties the log.\n" +
            "- /hull style <name> [keep], /hull <look>, /hull theme <name>, /hull snapshot [degrees], /hull spin, /hull color <name>.\n" +
            "- /hull background <name> [10-100], /hull infobg <name> [10-100], /hull intact, /hull board, /hull labels, /hull roll, /hull tilt, /hull view <1-4>.\n" +
            "- /hull on, /hull off, /hull key <keys>, /hull reload."),

        ("SERVERS AND RULES",
            "- Everything runs on your PC. The panel reads only the grid you are sitting in, which the game already has on your PC.\n" +
            "- It shows nothing the game doesn't already show you: no other ships, no hidden information. Nothing is sent to the server.\n" +
            "- The Protogen plugins tell each other where their HUD panels are (names and places only), on your PC."),

        ("IF SOMETHING'S WRONG",
            "- No panel: check Show Damage Control (Settings tab), that you are seated (or Show on foot is on), and that Ctrl+Shift+\\ hasn't hidden it.\n" +
            "- Everything shows as lost: the baseline is from an older build of the ship. Press Reset baseline.\n" +
            "- The picture is blank: the pictures are made after you sit down, and a big ship can take a few seconds. Changing the look redraws them.\n" +
            "- The settings file is Storage\\ProtogenDamageControl\\ProtogenHullView.ini in the game's AppData folder. Ship pictures and baselines are in the same folder."),

        ("BUGS, QUESTIONS AND REQUESTS",
            "- Join the Protogen Systems Discord with the Discord button below, or at discord.gg/7385kKGj8T.\n" +
            "- For a bug, say what you were doing and what happened. A screenshot or your game log helps; check the log for personal details before you post it."),
    };
}
