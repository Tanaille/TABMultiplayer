THEY ARE BILLIONS UNOFFICIAL MULTIPLAYER MOD (TABMP)
====================================================
A fan-made co-op multiplayer mod for They Are Billions. It is not made, affiliated with or endorsed by Numantian
Games. "They Are Billions" is a trademark of Numantian Games.

You need your own copy of They Are Billions (GOG V1.1.4 or the Steam version), and so does every other player.
The mod contains none of the game's code or files: it uses the game installed on your PC.

Start "They Are Billions Unofficial Multiplayer Mod.exe". Source code and bug reports:
https://github.com/Tanaille/TABMultiplayer

TABMP 0.20.2: multi-colony games no longer desync when the second player pauses, or after a reload once a colony
has picked up supply crates. Each player now sees only their own colony's announcements (buildings finished, units
trained, attacks, veterans, desertions) and army counters, and desertion takes only the broke colony's own units.
Tesla towers and power plants show the area they'd power again before you place them. New maps have no trees on or
right next to supply wrecks, crates and oil pools. The launcher can leave the LAN address out of invite links.

TABMP 0.20.1: fixes for co-op desyncs (GitHub issue #2). Buildings placed on a farm's field (e.g. hunting lodges) no
longer desync the game, or cause a resync loop after loading a save. A player whose game had already played a game
before joining no longer desyncs at the start. Games with 3 or more players now write a desync report too.

TABMP 0.20.0: MULTI-COLONY. Each player can have a colony of their own: in the launcher, Game setup > Multi-colony
(tick the box; 2 colonies). Every colony has its own command center, resources, research, buildings, power grid and
mayors, its own safe zone like the game's, and a band of zombies between the colonies. A colony that falls leaves its
player watching; the game goes on while one colony stands. Multi-colony saves keep the colonies.
BUG REPORTS: every co-op game keeps its logs in a folder of its own (logs\<map>_<date>), with every player's logs in
it - the players' games send their logs to each other while they play - so either player can send a complete report,
and a game's logs survive the next games (the newest 10 are kept). In the launcher, Diagnostics > Bug report: pick the
game, and the zip has its logs without the large recordings ("Include recordings" adds them, when asked for).

TABMP 0.19.7: the launcher keeps its own log, logs\TABMP_launcher.log (or %TEMP%\TABMP_launcher.log if the mod
folder can't be written): Windows and .NET versions, the folders and whether they can be written, the game's key
files, every step of starting the game and any error on the way, which is also shown in a message instead of the
launcher just closing. It is included in bug reports. Mod files marked by Windows as downloaded from the internet
(extracting the ZIP with Explorer does that) are unblocked automatically, since .NET refuses to load them into the game.

TABMP 0.19.6: test switch --show-full-map turns on the game's "show the full map" flag (the Great Telescope's
effect): the whole map and every zombie are shown, e.g. to check the zombie density (not for co-op play).

TABMP 0.19.5: test switch --no-fog shows the whole map without the fog of war, to look at a new map's terrain
(for looking at a map alone - not for co-op play).

TABMP 0.19.4: the launcher's map size slider stops at x1.25 and x1.75 again when clicked beside the thumb. "More
villages, giants, mutants" rounds at random (by the map seed): on x1.5, a theme's 1 village becomes 1 or 2, so some
maps are a little harder and some a little easier, 1.5 on average.

TABMP 0.19.3: "Zombie types: stretched" with "fewer far" no longer makes larger maps easier: the type distances
now stretch with the number of zombies kept (about x1.2 on a x2 map) instead of the map's width (x1.41), so the mix of
weak, medium, strong and powerful zombies matches a normal map.

TABMP 0.19.2: test support for the zombie options - --quit-after-map closes the game once the new map is made and
reported, and the map report's name includes the instance. tools\zombie-test.ps1 (in the source) makes one map with
every combination of the options and sums up the populations.

TABMP 0.19.1: zombies on larger maps. Game setup > Map settings has three new choices for maps above x1:
- Zombies on larger maps: normal density near the colony and fewer further out (default; x2 has about 1.4x a normal
  map's zombies), a normal map's total spread evenly, or the normal density everywhere (the game's own: about 2x).
- Zombie types: the distances at which medium, strong and powerful zombies start stretch with the map's width
  (default: the same mix of types as a normal map), or stay the game's own (big maps are then mostly strong and
  powerful zombies).
- Villages, giants, mutants: more on larger maps (default, with the area) or the game's own numbers.
x1 maps are always the game's own. The map report (logs folder) now has the theme and options in its name.

TABMP 0.19.0: the host writes a report on each new map's zombie population (map-report-<seed>-<size>.txt in the
logs folder): the map theme's generation values, and the zombies by type and distance from the command center.
For working out how to scale zombies with the map size. Nothing in the game changes.

TABMP 0.18.2: same as 0.17.8 for players. 0.18.0/0.18.1 tried setting plain scenery aside between ticks; it measured
slower than visiting it (the scenery was never the cost), so it is gone. Kept: units already in id order are no longer
re-sorted each tick (no measurable gain, no cost).

TABMP 0.17.8: units are drawn 33 ms behind by default (the smoothest in testing; Ctrl+Shift+M still cycles 0 / 8 /
16 / 25 / 33). The log's stats+ line now says how often the drawing ran ahead of or held behind the physics.

TABMP 0.17.7: the drawing-delay key is Ctrl+Shift+M (Ctrl+Shift+D is a desync test).

TABMP 0.17.6: units are drawn 16 ms behind (0.17.5: 33 ms), a middle ground between overshooting on sharp turns
and gliding while their facing has already turned. Ctrl+Shift+M cycles the delay in game (0 / 8 / 16 / 25 / 33 ms)
for comparing; --smooth-delay <ms> sets it at launch. Display only.

TABMP 0.17.5: fast units turning sharply are drawn smoothly. The between-ticks drawing could run up to 40% of a
physics step past the newest known position, guessing along the old direction, then corrected itself when the
next step arrived. Units are now drawn about one tick (33 ms) behind, always between two known positions.
Display only.

TABMP 0.17.4: fast units (soldiers, rangers, ravens) no longer hitch. A tick delayed a frame by the physics step
made the between-ticks drawing fall a frame behind and then jump ahead. Drawing now counts from when each tick was
due. Display only: the simulation is the same as 0.17.2/0.17.3.

TABMP 0.17.3: the moving-unit jitter is fixed at its source. The smoothing that draws units between ticks timed
them from the newest physics step, which since 0.17.0 starts a frame before its positions arrive; for that frame
units were drawn one step back. It now times them from the last step whose positions are in. Display only: the
simulation is the same as 0.17.2 (every player still needs the same version).

TABMP 0.17.2: moving units really no longer jitter. While the physics step ran beside the frame, the game clock was
already one tick ahead, so the game drew moving units slightly ahead of where they were; the next tick pulled them
back. The frame now keeps the previous tick's clock. Every player needs 0.17.2.

TABMP 0.17.1: moving units no longer jitter. 0.17.0 put the physics step's new positions into the units just before
a frame drew them, ahead of where they should be shown; the next tick put them back. That now happens inside the
tick, as before. Every player needs 0.17.1 (0.17.0 recordings no longer replay as a match). Connection attempts
from internet port scanners (the port is open by UPnP) are logged once per address, then summed up every 10 minutes.

TABMP 0.17.0: smoother big maps. The physics step (12 times a second; about 12 ms on a x2 map) ran inside every
second or third tick, and the game draws no frame while a tick runs, so frames were uneven. It now runs between
ticks, its heavy native part on its own thread while the frame draws. This moves the physics step before the tick's
orders instead of after them, so every player needs 0.17.0, and recordings made with older versions no longer
replay as a match. --no-async-physics runs it in place (for comparing; the result is the same).

TABMP 0.16.2: the map size goes up to x2 (362 x 362 cells), not x4: plenty for four colonies.

TABMP 0.16.1: bigger maps no longer desync at the start: the host captured the start state while some units' physics
bodies were still waiting to be made (a safety limit stopped after 100000 queued physics actions; a x2 map has more).

TABMP 0.16.0: map size. Game setup > Map settings has a "Map size" slider: x1 (the normal survival map) to x4 its
area, in steps of x0.25 (x2 = 362 x 362 cells, x4 = 512 x 512). Also --map-scale. Recent maps remember their size.
Note: the game's zombie density grows with the distance from the map's centre, so bigger maps have many more
zombies for now; spreading them like the normal map is the next step.

TABMP 0.15.1: a test bot (--bot, see COMMAND-LINE.txt) and tools\multi-test.ps1 in the source: starts a host and
several joining games on one PC, lets the bot play them for a few minutes and summarises the logs (desyncs, repairs,
resyncs, errors). A joining game started with --instance keeps its recording in its own folder.

TABMP 0.15.0: the mod is for multiplayer only: the game's single-player entries are gone from its main menu while
TABMP runs (New Game: Campaign, Survival Game, Challenge of the Week and, on Steam, Custom Level; and Continue last
game). New Game > Multiplayer is where you host or join; the survival map window opens from there. The solo
recording tools on the launcher's Diagnostics page still show the full menu.

TABMP 0.14.9: pasting an invite link fills in the port even when the port box was empty. "Copy invite link" is now
under your addresses on the host card.

TABMP 0.14.8: launcher tidy-up. A desync is always repaired or resynced automatically (the "Resync automatically"
checkbox is gone). Game setup: the host's game card is now "Map settings". Diagnostics: the "Bug report" card is
laid out in rows. About / install: the game folder line reads e.g. "They Are Billions found - GOG v1.1.4", and the
"Playing over the internet" card is gone.

TABMP 0.14.7: the Join page no longer says "update first" in red for the first few seconds of a host's game (its
status didn't carry the version yet), and a host on the other game build (GOG/Steam) shows as cross-play instead
of "different game version".

TABMP 0.14.6: GOG/Steam cross-play is on by default - a GOG player and a Steam player can play together with no
setting. --no-crossplay turns it off (for testing).

TABMP 0.14.5: the 0.14.4 wall fix now actually installs (its patch failed to load).

TABMP 0.14.4: walls, gates and towers that another player built while they were off your screen no longer stay
half-transparent. (Their placement fade-in only plays while on screen; it now ends when the building is finished.)
The log says "Placement animation ended for a structure finished off screen" when this happens.

TABMP 0.14.3: two games on one PC (e.g. the GOG and the Steam game, which share the game's save folder): a resync
failed because the joining game overwrote the host's start save (TABMP_Rec) while the host was loading it. The
joining game now leaves the file alone when the identical save is already there. (0.14.2 used a save slot per
game instead, but the game only loads a save under the name it was saved with.)

TABMP 0.14.1: cross-play fix - the random-number streams of units' update handlers and of delayed actions were keyed
by the methods' metadata tokens, which differ between the GOG and the Steam build; they are now keyed by names that
are the same on both. The log also lists "Behaviour nodes: N, table hash X" (must match on both PCs). Every player
needs 0.14.1 (the streams changed for all games).

TABMP 0.14.0: GOG/STEAM CROSS-PLAY (EXPERIMENTAL, OFF BY DEFAULT). A GOG player and a Steam player can play together
when BOTH start the launcher with --crossplay (e.g. a shortcut to the launcher with --crossplay after the exe
path). Without it a different game build is refused, as before. A comparison of the two builds found no difference in the simulation, the game data
or the save format; the mod now names game types and fields the same way on both builds in everything the PCs
compare or send (checksums, sort orders, repairs). The log and the co-op notes say "cross-play" when the other
player is on the other build. Both players still need the same TABMP version.

TABMP 0.13.10 (Steam build): the Steam version's physics DLL checks that it runs inside the genuine
TheyAreBillions.exe and, if not, slows or breaks the physics after about 2 minutes, differently on each PC. Under
the mod the game runs inside the launcher, so the check always failed and Steam co-op games would desync. The mod
now shows the check the real TheyAreBillions.exe (nothing in the game folder is changed). The log says
"Steam physics integrity check: clear" when it passed. GOG is not affected. A/B: --no-steam-physics-path.

TABMP 0.13.9: the mod has a new name, "They Are Billions Unofficial Multiplayer Mod", and so does its launcher
("They Are Billions Unofficial Multiplayer Mod.exe"; the in-launcher update moves the old exe aside). Windows may
ask again to let the launcher through the firewall. Every player needs 0.13.9.

The notes below are the version history, newest topics first (roughly).

TABMP 0.9.21: no on-screen notice when someone pings (the marker and the sound remain).

TABMP 0.9.20: hold ` (the key left of 1) for the player list - every player's name and colour, host / you, the
  connection (round trip) and the sync state. Ctrl+Shift+P moves the camera to the latest ping; pressed again within
  4 s, to the one before (the last 5 are kept). Both are listed under Game options > Controls.
  While Ctrl+Shift are held the game's own hotkeys stay quiet (they ignore Ctrl and Shift: Ctrl+Shift+P also
  ordered a patrol, Ctrl+Shift+R a repair).

TABMP 0.9.19: pasting an invite link into the host address box works (it was replaced by the last host's address);
  "Paste invite link" on the Join card and "Copy invite link" on the host card, in each card's top-right corner;
  more room at the bottom of the Updates card.

TABMP 0.9.18: INVITES AND UPDATES
  Invite links: the host card's "Copy invite" copies a tabmp:// link with your addresses (internet and LAN), the port
  and the game password. Your friend pastes it into the launcher's host address box - or clicks it: the launcher
  registers tabmp:// links for this Windows user - and the address that answers, the port and the password are filled
  in. Whoever has the link can join.
  Updates: the launcher asks GitHub (github.com/Tanaille/TABMultiplayer, latest release) at start-up and shows
  "TABMP x.y.z is available" with Install update in the left bar. Installing downloads the release's .zip, checks its
  SHA-256 (GitHub's own checksum of the file, or a sha256 line in the release notes), replaces the program files
  (settings, logs, recordings and maps stay; the old files go to _old\ until the next start) and restarts.
  About / install: turn the check off, or check now.
  Publishing a release: attach the TABMP-<version>.zip that build.sh makes (the files at the top of the zip),
  tag it v<version>.

TABMP 0.9.17: the launcher opens with nothing focused (the in-game name was selected and easy to overwrite).

TABMP 0.9.16: the host card's router and firewall settings are two small cards; the firewall's Add rule / Remove
  rule button sits next to its status.

TABMP 0.9.15: launcher tidy-up - the name box lines up with the Host / Join buttons; the host card's right column
  has a "Router" part (Open the port with UPnP, Test UPnP) and a "Windows firewall" part (status, Add rule /
  Remove rule), with the buttons in one column.

TABMP 0.9.14: the launcher's host card is rearranged - players, port, connection and game password on one row;
  the game to start under it; then your addresses on the left and UPnP and the firewall on the right. The notes
  under the player count and the port are now tooltips.

TABMP 0.9.13: "Test UPnP" on the host card - asks the router to forward the port now, says whether it worked, and
  removes the forwarding again (details in logs\TABMP_upnp_test.log).

TABMP 0.9.12: Shift + middle mouse button (the ping) no longer toggles the game's flat mode; the middle button
  alone still does.

TABMP 0.9.11: ONE PORT (network protocol 10 - every player needs 0.9.11)
  The launcher's lobby now asks the host on the game port itself (part of the connection handshake: the host
  answers with its status and closes, without the password and without taking a player slot). So hosts forward,
  open in the firewall and map with UPnP only the one port. A 2-player host also tells a third joiner "the game is
  full" instead of leaving them hanging. "Allow through firewall" now makes a one-port rule (press it once again).

TABMP 0.9.10: UPnP fix - the router search goes out on every network adapter that has a gateway, as multicast and
  straight to the gateway (the router's answers to a multicast were dropped by the Windows firewall, and PCs with
  virtual adapters sent it out of the wrong one); Windows' own UPnP client is tried second. The log lists the
  adapters searched and who answered.

TABMP 0.9.9: UPnP AND SECURITY (network protocol 9 - every player needs 0.9.9)
  UPnP: the host card's "Open router ports (UPnP)" (on by default) asks the router to forward the port and the next
  one to the host's PC while hosting, and removes the forwarding when the game closes. The game says whether it
  worked (and warns when the router itself is behind another router or the provider's NAT, where UPnP can't help).
  Security:
  - Every connection starts with a handshake before any game message: only a program speaking the TABMP protocol
    (and knowing the game password, if the host set one) gets in. The password never goes over the network; the
    joiner also checks that the host knows it. Port scans and strangers no longer take the 2-player slot.
  - Game password (optional): host card and join card in the launcher; the lobby shows "This game has a password".
  - Connections that don't finish the handshake in 5 s are dropped; an address with 5 failed attempts in a minute is
    refused for a minute; at most 16 handshakes at once.
  - The host's save is loaded with an allow-list of types (game, engine and plain .NET data types): a crafted save
    can't make the game create other kinds of objects. Files from the host: only the 5 start-state files, only into
    its runs\coop-... folder (no other paths). Names, notices and other text from the network are length-limited
    and stripped of control characters; player slots and ping positions are checked.
  - The lobby status is capped (the launcher reads at most 64 KB).
  Still true: only play with people you trust as the host - the host's game decides what happens in the game.

TABMP 0.9.8
  Game setup works before the game has ever run: the launcher knows the map names (English) and the game's save
  folder; the game's own list (your language, which maps your account has unlocked) replaces them once it has run.
  Fixed: 0.9.7's launcher moved the map list (TABMP_seeds.txt) and TABMP_gameinfo.txt into the logs folder at every
  start, so maps were lost; 0.9.8 moves them back and only moves logs and reports.

TABMP 0.9.7: GAME SETUP AND MAPS
  Launcher > Game setup: what the host starts by itself as soon as the game is up - a new survival game (map,
  duration, infected population, a random or a chosen seed), one of your saves, or nothing (choose in the game, as
  before). The Play tab's host card shows the choice. Recent and favourite maps: every co-op game's map (on the host
  and every client) is kept in TABMP_seeds.txt - the last 10 games plus favourites; name them, star them, copy the
  seed, or "Use for my next game". The lobby shows the host's map. The map names, their locks and the save folder
  come from the game (TABMP_gameinfo.txt, written at its main menu): start the game once after updating.

TABMP 0.9.6: SEAMLESS HOST RELOAD
  The host (and a solo recording) reloads its start save straight from the level - one loading screen, no trip
  through the main menu - with a fresh game system exactly as the menu trip made. --menu-reload = the old way (A/B).
  Header key "reload" says which way a recording was made.

TABMP 0.9.5: FASTER CO-OP START
  The host sends its save to the other players the moment it's written, so they load the game while the host
  reloads it; the rest of the start state (captured after the host's reload) follows and is applied while they
  wait, paused. Also for resyncs and rejoins. Network protocol 8: every player needs 0.9.5.

TABMP 0.9.4: THE BAT FILES ARE GONE
  Everything a player needs is in the launcher. The testing and diagnostics options are documented in
  COMMAND-LINE.txt, with the command line of every former bat file. (The history below still mentions the bats
  by number; COMMAND-LINE.txt has their recipes.) A command-line run with --auto now ignores the per-run settings
  the launcher saved last time (quick start etc.), so it does exactly what its options say.

TABMP 0.9.2: every log and report (TABMP_*.log, ZXLog_*.txt, TABMP_compare.txt, TABMP_hunt.txt, ...) goes to the
  logs folder next to the launcher; the launcher moves the old ones there on its first start. Settings
  (TABMP*.ini, TABMP_gamedir.txt) and the runs folder stay where they are. Diagnostics > "Open logs folder".

TABMP 0.9.0 - THE TABMP FILES CAN BE ANYWHERE
  Put the TABMP files in any folder (for example C:\Games\TABMP) and start "They Are Billions Unofficial Multiplayer Mod.exe".
  The first time, it finds the game by itself (the folders above it, GOG's install entries, Windows' installed
  programs, the usual folders) or asks you to pick the folder They Are Billions is installed in. Nothing is copied
  or linked into the game folder. The folder is kept in TABMP_gamedir.txt (the bats use it too); change it on
  About / install (Change... or Find automatically), or for one run with --game-dir "<folder>".
  The mod needs the GOG V1.1.4 64-bit build: the launcher says so if the folder has another build.

TABMP 0.8.2
  In game: the TABMP info text is now small and dim in the top left corner (two lines: mode, tick, sim time; then
  the co-op link and sync). Ctrl+Shift+I shows / hides it; Game options > "Show the TABMP info text when the game
  starts" decides whether it starts shown. Notices (reconnecting, resync...) still show in gold at the top centre.
  Main menu: Campaign and Challenge of the week are disabled (they aren't supported and crashed the game).
  Launcher: a long list of firewall rules ends in "..." (the tooltip lists them all); more room around the Copy buttons.

THEY ARE BILLIONS MULTIPLAYER (TABMP) 0.8.1
  The mod is now called "They Are Billions Multiplayer" (short name TABMP): the launcher is
  "They Are Billions Multiplayer.exe", the mod is TABMP.Multiplayer.dll, the bats are "TABMP NN ...", the settings
  are TABMP.ini / TABMP_launcher.ini (the old TABMP_LS2*.ini settings are copied over on the first start), and the
  firewall rule is "They Are Billions Multiplayer" (Remove rule also deletes the old "TABMP LS2 co-op" rule).
  Everyone needs 0.8.1 (network protocol 7).
  Launcher changes: the layout follows Windows' display scaling (no more hidden text); new check boxes; Quick start
  moved to Diagnostics > Co-op diagnostics; Your address shows the public (internet) and LAN addresses; the
  firewall's Remove rule shows only when the launcher's rule exists, and says so if another rule still opens the
  port; tooltips on the Diagnostics buttons; bug reports go to https://github.com/Tanaille/TABMultiplayer (Issues).

TABMP - THE LAUNCHER (0.8.0)
  Double-click "They Are Billions Unofficial Multiplayer Mod.exe". It remembers your settings (TABMP_launcher.ini).
  PLAY: your in-game name; Host (players 2 = the proven 2-player mode, 3-8 = the 3+ player mode; port; connection
    LAN / Internet; quick start; auto-resync; your address with a Copy button; firewall check with a button that
    adds the rule - Windows asks for admin rights) or Join (host address with recent hosts, port, and a lobby that
    shows the host's players, their TABMP versions and warns about a different TABMP or game version). Display: window
    size and monitor. Play logs only what is cheap.
  GAME OPTIONS: what YOU see - other players' move markers, building markers, pings (on/off, sound, duration). Also
    the co-op controls.
  DIAGNOSTICS: record a solo game (full diagnostics), replay & compare, profile, find the first difference; full
    diagnostic logging for co-op games; end-of-game test keys; CREATE BUG REPORT (a zip on the desktop with the logs
    and the latest recordings - send it); runs folder size and cleanup.
  ABOUT: install check (game version and fingerprint, mod files).
  The lobby asks the host's game on its port + 1, so the firewall rule opens both ports. The bats still work.

AUTOTEST (0.4.0): "TABMP 19 Autotest - live-like replays without playing.bat"
-----------------------------------------------------------------------------
Replays a medium-population recording at real-time speed while the mouse is moved and clicked over the game window
the way a player does (it ignores the orders those clicks make), and compares each run with a plain replay of the same
recording. Three runs with ticks overlapping the interface, three with the frame waiting for each tick. It moves your
mouse: leave the PC alone until the summary window appears (about 30-35 minutes). Options: --autotest <recording>
--runs N --max-ticks M; for single runs --live-input, --reference <run folder>, --no-stop, --max-ticks N.


0.13.8: a repair also makes both games forget their recent paths. A unit's path found on one PC only (the unit that
went out of step) was reused there for the next nearby path request but worked out afresh on the other PC, so units
near it drifted apart again a few seconds after the repair and the game resynced.
0.13.7: the automatic input delay no longer jumps to 400 ms after a desync. A desync's dumps and a repair stop both
games for a couple of seconds, and the round trips and waits measured then were taken for a slow network. They are
now ignored from the desync until a few seconds after the repair (or the resync) is done.
0.13.6 (built on 0.13.0; 0.13.1-0.13.5 were tried and set aside): a repair now also sends the moving units within 3
tiles of each unit that differs - they touch it, so they can carry a difference too small to show yet (seen after a
Ctrl+Shift+O test: a second desync a few seconds after the repair, then a full resync). --no-repair-neighbours: only
the units that differ, as before. The launcher's quick start now also updates the command center's food and workers
supply, so its 999 extra food and workers count from the start (before, only after a reload or resync).
0.13.0: QUICKER GAME START (1) AND THE MAP TEST. When you host (or record) a new map, its 6-second opening camera
flight is skipped: the map is saved for the other player straight away (--no-intro-skip: as before). With the
launcher's "Test keys" on, every new game also runs the map test, for a later, bigger speed-up: it compares the
freshly made map with the same game after its save is loaded again, and with that game once corrected the way the
joining player is corrected. It writes map-test.txt into the recording folder and shows a summary when the game
starts. Starting the same map (the same seed) again - on this PC or the other one - also compares the two makings
of the map. The test adds a few seconds to the start.
0.12.0: DESYNC REPAIR (EXPERIMENT). When the two games go out of step, the host first tries to repair it in place
instead of reloading: both games stop for a moment at the same tick, compare every unit, and the host sends the
state of just the units that differ (plus the colony's numbers and the map grid). If the games then match, play
goes on - usually within a couple of seconds and without any reload. If they don't (or a unit exists on one PC
only, or it takes more than 12 s, or it is the second desync within 20 s of a repair), the full resync runs as
before. The desync report is written either way. --no-repair always uses the full resync.
0.12.1: the repair is tried again for a desync 20 s after the last repair (was a minute), and always for desyncs made
with the test keys. Presentation-only differences (sprites, building animation scripts) are no longer "repaired".
0.12.2: the presentation-only filter really leaves building animation scripts alone now (0.12.1 missed them, so
about 20 buildings were "repaired" every time for nothing).
0.12.3: a third desync test key, Ctrl+Shift+O: one of your units (a ranger or soldier) is told to walk 4 tiles on
that PC only, so the unit's orders, behaviour and path finding go out of step - closer to a real desync.
0.12.4: FIXES. (1) After a full resync, colonists that had been inside a building when it happened walked on the
spot once they came out: their physics body couldn't be copied into the game's rebuilt physics world and was left
behind in the old one. Such bodies are now made again in the new world (--no-body-fix: as before). (2) The repair
now copies a unit's current order (it copied the order's target but not the order itself, so a repaired unit
stopped and the games drifted apart again), and after a repair both games rebuild their physics world the same way.
0.11.2: QUICKER RESYNC AND DESYNC TEST KEYS. After a desync the resync starts sooner (about 1 s instead of 3, still
waiting for the desync report), and once both players are back in, the game resumes by itself after a 3 s countdown
(pausing during the countdown keeps it paused; --no-resync-resume turns this off). The log now shows how long each
step of a resync takes ("[resync +x s]"). Test keys (launcher: Diagnostics > "Test keys"): during a co-op game,
Ctrl+Shift+D moves a zombie and Ctrl+Shift+G adds 10 wood - on that PC only, so the games go out of step on purpose.
Use them to try the desync report and the resync.
0.11.3: the start state's unit capture, which took about 11 s at every game start and every resync, now uses all
cores but one (--serial-capture: one core, as before). Ctrl+Shift+D now really moves the zombie (its physics body
too; in 0.11.2 the next physics step put it back).
0.11.4: in a resync the joining player's game reloads straight from the level, like the host's, instead of going
back to the main menu first (about 6 s quicker). The game no longer logs an error about the end-of-game save
deletion at start-up.
0.11.5: the desync report's detailed copy is taken 0.7 s after the desync instead of 1.5 s, so the resync starts about
a second sooner. (0.11.4's other way of handling the end-of-game save deletion didn't work either; the game's own
behaviour is kept and no error is logged.)
0.11.1: AUTOMATIC DESYNC REPORT. When a desync happens, both games note which units first moved apart and, 0.7 s
later (1.5 s before 0.11.5), take a detailed copy of every unit's state; the other player's copy goes to the host, which writes
desync-report-<tick>.txt into its recording folder (and the log). The automatic resync waits for it (a few seconds
at most). Send that file (or the host's recording folder) with a bug report: it shows what went out of step.
0.11.0: THE STEAM VERSION. TABMP runs with the Steam build of They Are Billions as well as the GOG V1.1.4 one.
The launcher finds a Steam install by itself (Steam's library folders) and says which build it found. Both players
need the same build: a GOG game and a Steam game can't play together (the two builds' code differs a little), and
the launcher and the game say so when they meet. Steam can be running or not; nothing is written into the game
folder. --watch (a diagnostic) works with the GOG build only.
0.10.41: recordings of games that had a desync are never deleted by the automatic clean-up (the newest 10 of them
are kept): they're what's needed to find a desync's cause. Instant order feedback now also works for right-click
moves and attacks (a type mix-up had silently switched it off for them).
0.10.40: the ghosts' cells show the game's tile, not its whole texture sheet (the hatched pattern).
0.10.39: the other players' building ghosts look like the game's own placement cursor (green cells, red where a
cell is blocked), not a coloured footprint with a picture.
0.10.38: the ghosts' footprint is drawn above the ground (it was under the terrain: only visible over water), and
the building's picture comes from its template.
0.10.37: building ghosts - while another player has a building on their cursor you see where they're about to put
it, drawn like the game's own placement cursor. Game options > Indicators: "Show the other players' building ghosts" (on by default; each player's own choice).
Both players need 0.10.37.
0.10.36: no false "the game's graphics were reset by Windows" after a long game: the check counted every harmless
drawing error since the game started, and sent the resync's reload the long way round the main menu (which then
desynced again at once).
0.10.33: Diagnostics > "Anonymize logs" (on by default since 0.10.34): the bug
report's logs and text files get <user> / <pc> / x.x.x.x instead (LAN addresses and player names stay).
0.10.32: Diagnostics: "Delete older recordings automatically" is on by default, keeping the newest 3. The bug
report zip is named after your role in the last game (host / client / solo) instead of the PC's name.
0.10.31: a smaller Performance card; the "Start straight into the game" option is gone (start the game with the
launcher's "Start game (in-game menu)" button).
0.10.30: the multi-core simulation and smooth movement are always on (Game options > Performance keeps "Threads on
this PC"); test switches --no-multicore / --no-smooth remain. The Quick start option is just "Quick start" (the
details are in its tooltip).
0.10.29: launcher clean-up - no engine choice on the Diagnostics page (the launcher always uses the woven engine,
made from your own game), and one Quick start setting (Diagnostics >
Co-op: it covers co-op games you host and solo recordings).
0.10.28: a client whose game closes mid-game (window closed, game killed) can come back: the host keeps the game
and sends it again when the client reconnects, as for a dropped connection (before, the closing game's goodbye
ended the co-op session). Quitting to the menu still ends it.
0.10.27: the host menu is just Copy the invite link, Choose the map and start, Host a saved game, Leave
multiplayer and Back.
0.10.26: the host menu's "Copy the invite link" is a row of its own (the menu shows one item per row); clicking
the invite line copies too.

0.10.25 IN-GAME MENU FIXES
--------------------------
Joining from the in-game menu loads the host's game by itself (it waited for a "main menu shown" it had missed).
Host a new game now shows the host menu first: the invite with a Copy button, then "Choose the map and start".
Shorter menus (the saved games list ran into the View Changes corner). Two games on one PC in the menu mode log to
TABMP_menu_... and TABMP_menu2_... instead of one file.

0.10.24 HOST OR JOIN FROM THE MENU WITHOUT A RESTART
---------------------------------------------------
New Game > Multiplayer now hosts or joins in the running game: the mod's multiplayer part is switched on at that
moment instead of when the game starts. Host a new game opens the Survival Game window and Start Game is the co-op
game; Host a saved game loads it as the co-op game; Join connects straight away. While hosting, Multiplayer shows
"Copy the invite link". Once a role is chosen the game stays in it: picking the other role, or "Leave
multiplayer", restarts the game (as 0.10.23 did for every choice). A/B: --menu-restart = always restart.

0.10.23 MULTIPLAYER IN THE GAME'S OWN MENU
------------------------------------------
The launcher's new "Start game (in-game menu)" button starts They Are Billions with a Multiplayer entry under
New Game. From there: Host a new game (the game's own Survival Game window: pick the map, duration and infected
as usual, then Start Game hosts it), Host a saved game (the 8 latest saves), Join a game (paste the invite link -
one on the clipboard is filled in - or type host or host:port), or open the TABMP launcher. The mod decides at
start-up whether a PC hosts or joins, so each choice restarts the game in that role (about the time of a load);
everything else comes from the launcher's settings (your name, password, port, input delay, multi-core...).
Single-player games started this way are the normal game.

0.10.21 AUTOMATIC INPUT DELAY
-----------------------------
The launcher's new default input delay is "Automatic" (the host's choice; the other player follows it). Each PC
measures the round trip twice a second and sets its own delay to cover half of it (its 90th percentile, so the
usual spikes are covered) plus a tick, in 33 ms steps from 67 ms to 400 ms. It goes up at once when the connection
gets worse (and when the other player reports waiting for us), and down one step at a time after 8 s of needing
less, so it doesn't bounce. Changing it is safe mid-game: every batch of orders names the tick it runs on. The
co-op status line shows the current delay; the fixed 100/200/300 ms choices are still there (--delay N).
0.10.22: the first 5 s of a game are not measured (a PC still finishing its load answers late, which made the
host start at the 400 ms maximum and take a minute and a half to come down).

0.10.20 INSTANT ORDER FEEDBACK
------------------------------
In co-op an order runs on both PCs a few ticks after the click (the input delay), and the game's marker where you
clicked and the unit's "yes sir" ran with it, so clicks felt late. Like classic multiplayer RTS games, the marker
and the voice now answer the click at once; the units still start moving when the order runs on both PCs. Moves,
attacks on an enemy and targeted commands (attack-move, grenades...) answer at once; other right clicks (pickups,
entering buildings...) work as before. Only the presentation changes (A/B: --no-instant-feedback).

0.10.19 "THE HOST'S GAME IS FULL" WHEN JOINING AGAIN
---------------------------------------------------
A joining player whose connection died without the host noticing (mobile data is prone to this) kept its player
slot on the host, so every new try was refused with "the host's game is full". Now the host drops the old
connection when the same player connects again (or the old one has been silent for 5 s, or never said hello within
15 s), and the next try gets in. Connections also use TCP keep-alive, so a vanished player is noticed sooner.

0.10.18 EVEN MOVEMENT WHEN UNITS START, STOP AND TURN
----------------------------------------------------
Physics moves units 12 times a second, and the drawing spreads each step's movement over the time between steps.
In single player the steps are always 83 ms apart. In co-op a step can only happen on a game tick (every 33 ms), so
the steps fell alternately 67 and 100 ms apart, and drawn units sped up and slowed down by about 20% six times a
second - most visible when they start, stop or turn. The drawing now uses the even 83 ms timing. Only the drawing
changes (A/B: --uneven-physics).

0.10.16 SMOOTH MOVEMENT
----------------------
The single-player game moves its clock every 4 ms and every frame draws the units where physics has them at that
moment. In co-op the clock moved only with the game ticks (30 a second), so at any frame rate units moved and
animated in 30-a-second steps. Now each frame is drawn at the moment between ticks (the last tick plus the time since),
and everything the drawing changes in the game is put back before the next tick: the game itself is unchanged, only
what is drawn is smoother. Game options > Performance > "Smooth movement..." (on by default) or --no-smooth.

0.10.15 MULTI-CORE SIMULATION
-----------------------------
Launcher > Game options > Performance > "Multi-core simulation in games I host or record". The zombies' and units'
updates run on several CPU cores, in a way that gives exactly the same game on every PC: the map is cut into tiles,
and tiles far enough apart to not affect each other within a tick run at the same time (tested: 18,876 ticks of a
three-wave fight, identical with 1, 2, 4, 8 and 14 threads; a tick took 6.9 ms instead of about 15). The host
decides for the game and the other players follow; each PC picks its own number of threads (same box, default 4).
A multi-core game is a slightly different simulation from a single-core one, so a recording replays in the mode it
was made in (automatically). Off by default until it has passed a two-PC test.

0.10.4 PERFORMANCE: CHECKSUM GARBAGE, MORE STATS
------------------------------------------------
The per-tick state checksum made about 1.5 MB of garbage on every tick (a new list of every entity, two small arrays
per unit), most of it on the large object heap: ~45 MB a second, which is what made the managed heap swing between
300 and 800 MB and forced full garbage collections during play. It now reuses its buffers (same hash, so older
recordings replay as before). Every 10 seconds the log also has a "stats+" line: average and longest tick, how long
ticks waited for the frame's scene update, checksum time, frames spent waiting for the other player, and garbage
collections - enough to see which PC limits a co-op game and why, without --profile.

0.10.3 TERRAIN RESOURCE MAP (two-PC co-op desync)
-------------------------------------------------
The game builds its map of resource cells (wood, stone, grass... - what sawmills, quarries, farms and hunters count)
while it draws the terrain decorations, which every PC regenerates with its own randomness. So two PCs had slightly
different maps, and a sawmill could count one more wood cell on one of them (desync on WoodProduction). The host's
map now travels with the start state, the client copies it, and while a game runs the drawing can't change it.

0.10.0 WOVEN ENGINE
-------------------
The mod takes the engine (DXVision) out of YOUR TheyAreBillions.exe and adds its hook calls to it with Mono.Cecil.
Nothing of the game's code is shipped with the mod: only TABMP.Multiplayer.dll (which carries the hook API,
TABMP.SimShim) and Mono.Cecil.dll. The result is cached as engine\DXVision.TABMP.dll with engine\DXVision.TABMP.txt
(what it was made from); it is made again when the game, the mod or the weaver changes, and is safe to delete.
The same game exe + the same mod version always gives byte-identical engines, so co-op players match. If weaving
fails the log says why and the game runs on the original engine (no co-op).
The window title shows "WOVEN engine".

0.3.6 DIAGNOSTICS: every session (recording or replay) now notes what code OUTSIDE the
simulation (interface, input, drawing) does to the world the simulation uses - entities added or removed, physics
bodies created / changed / queried, path cells set, units moved between grid cells. The log has the first few with
where they came from ("OUTSIDE THE SIMULATION: ..."), the session end has the totals, and a recording keeps them in
runs\rec-...\touches.txt. Nothing is changed by this.


PHASE 2: record / replay / compare  (new in 0.2)
------------------------------------------------
This is the test bench for everything that follows. A replay re-runs a recorded game from the same
start, with the same commands at the same ticks, and checks after every tick (30 per game second)
that the simulation is exactly the same as in the recording. Later engine changes must keep replays
matching, and lockstep co-op needs two PCs to match the same way.

Note: while recording or replaying, the game simulates on ONE core (as the old lockstep build did),
so a medium map runs at about 30 fps. Use a small map for the first tests.

1. RECORD   double-click "TABMP 1 Record.bat"
   - Start a new survival game (small map) or load a save, as usual.
   - When the level is ready, the harness saves it, reloads it and pauses: the top of the screen says
     "TABMP RECORDING". Press Space and play normally for 3-5 minutes: build, train, attack, choose
     a mayor if offered.
   - Quit to the main menu (or exit the game) to finish. The recording is in runs\rec-<date-time>\.

2. REPLAY   double-click "TABMP 2 Replay latest.bat"
   - It loads the recording by itself and runs it as fast as it can, with the camera following what
     you saw while recording. Don't click in the window:
     input is ignored. The top line shows "matching (n of m ticks)" or "DIVERGED at tick n".
   - At the end, or 2 snapshots (2 game seconds) after a divergence, it shows the result in a message
     box and closes when you press OK.
   - The result is in runs\rec-...\replay-...\report.txt (and in the replay's log).

3. REPLAY WITH A DIFFERENT CAMERA AND ONE CORE   double-click "TABMP 3 Replay latest - camera jitter, ..."
   - The same, but the camera jumps to a random spot every 3 s, the game may only use 1 CPU core, and
     the window is 1280x720. Anything that depends on what's on screen, or on threads, shows up here.

4. COMPARE THE TWO REPLAYS   double-click "TABMP 4 Compare the last two replays.bat"
   - No game: shows (and saves to TABMP_compare.txt) whether replays 2 and 3 agree with each other.

5. DIAGNOSE   double-click "TABMP 5 Diagnose - 4 replays and compare.bat"
   - Runs 4 replays one after the other by itself (2 identical fast ones, one paced at 30 ticks/s like
     the recording, one with camera jitter on 1 core), then shows a summary of all of them against the
     recording and against each other (saved to TABMP_compare.txt). Takes a few minutes.

6. DIAGNOSE DETAIL   double-click "TABMP 6 Diagnose detail - 3 verbose replays.bat"
   - Three verbose replays (two with the world grid copied from the recording, one without), then a
     comparison down to the field: the first tick, unit and field where they differ, which random
     numbers were drawn differently, and whether the world grids differ.
   - Needs a recording made with TABMP 0.2.5 or later (older ones don't save the world grid).
   - SLOW on big maps (it reads every field of every unit, every tick): use a recording of a small
     map with few zombies. Bat 5 is fine on any map.

7. CAMERA TEST   double-click "TABMP 7 Camera test - recorded camera vs base camera.bat"
   - Two replays: one that follows your camera from the recording (the default since 0.2.8) and one
     that leaves the camera on the base. If only the first matches the recording, the simulation
     depends on what's on screen.

8. CAMERA DETAIL   double-click "TABMP 8 Camera detail - which on-screen code changes the simulation.bat"
   - Bat 7 with the field dump: shows the first unit and field that differ when only the camera
     differs, i.e. which on-screen-only game code changes the simulation. LOW-POPULATION maps only.

9. JITTER DETAIL   double-click "TABMP 9 Jitter detail - camera jitter vs recorded camera, field dump.bat"
   - Recorded camera vs camera jitter on 1 core in a small window, both with the field dump.

10. RECORD WITH FIELD DUMP   double-click "TABMP 10 Record with field dump.bat"
   - A recording that also dumps every field of YOUR units and buildings on every tick (0.2.20: zombies
     and scenery are left out, so it works on big maps too). Use it when a hunt says the replays agree
     with each other but not with the recording.
11. REPLAY DETAIL VS RECORDING   double-click "TABMP 11 Replay detail vs recording.bat"
   - Replays the latest recording with the same dump and compares the two field by field.

12. HUNT (0.2.20, the quick way on big maps)   double-click "TABMP 12 Hunt - find and zoom in on the first divergence.bat"
   - Runs by itself: a fast plain replay and a camera-jitter/1-core replay (4 ticks per frame, no
     detail, each stops right after a divergence). If one diverges at tick T, two more replays run fast
     to T-150 and then dump your units and buildings field by field until T+30. Then the summary
     (TABMP_hunt.txt). Works on any recording; with a bat-10 recording it also compares against the
     recording field by field.

13. QUICK-START RECORDING (0.2.21)   double-click "TABMP 13 Record - quick start (999 resources, wave at 1 minute).bat"
   - Like bat 1, but as the recording starts you get 5000 gold (0.6.4) and 999 wood, stone, iron and oil plus 999 extra
     food and workers (0.2.23) (the storage limit
     is held at 999 so building doesn't clamp it), and the first three announced zombie waves (the ones with the
     countdown) come at 1, 3 and 6 minutes; building, training and upgrades are 5x faster (0.2.27). Replays (bat 5, bat 12) start from the same state and apply the same storage limit.
14. QUICK START WITH FIELD DUMP   "TABMP 14 Record - quick start with field dump.bat": bat 13 plus the detail
   dump of your units and buildings and of every unit that is moving (zombies included). The hunt uses the
   same scope for its detail replays.

15. QUICK START, LIGHT FIELD DUMP (0.3.2)   "TABMP 15 Record - quick start, light field dump.bat": bat 14, but the
    field dump only every 30th tick (--fields-every 30) and zombies dumped lean (no deep list/behaviour data). Then bat 12.
16. A/B: "TABMP 16 Record - same as 15 with the old Harmony engine patches (AB).bat": bat 15 with --harmony-engine
    (the engine fixed by Harmony patches instead of the DXSim hooks). Then bat 12.
17. A/B, PLAYABLE: "TABMP 17 Record - quick start with the old Harmony engine patches (AB, playable).bat": bat 13
    with --harmony-engine. Then bat 12.

What to send back: the whole runs\rec-...\ folder of the recording you tested (it's small: the start
save plus a few MB), the record and replay logs, TABMP_compare.txt,
and a few words on what you did in the recording.

Verbose variants ("... (verbose, slower).bat"): also hash every unit's angle and animation and every
random number drawn, per tick. Recording gets slower. Only needed if the normal runs don't show
enough.


Flags (for the .bat files or a shortcut)
----------------------------------------
  --woven | --original        engine (default: woven)
  --record                    record
  --replay [folder|latest]    replay a recording (folder name under runs\, or latest)
  --compare-all [recording]   every replay of the recording vs the recording and vs the first replay
  --compare A B               compare two run folders (also latest, latest:1 = newest replay, latest:2, ...)
  --verbose                   trace hashes too (random draws per unit, positions, animation)
  --fields                    verbose + every field of every unit each tick (slow on big maps)
  --camera-base               replay: don't follow the recorded camera (leave it where the load put it)
  --camera-jitter S           replay: move the camera every S seconds (instead of following the recording)
  --affinity HEX              CPU affinity mask (1 = one core, 3 = two, F = four)
  --window WxH  --monitor N   window size / monitor
  --slow                      replay at 30 ticks/s instead of as fast as possible
  --no-grid-fix               replay: don't replace the world grid with the recording's
  --frame-stats               record/replay: recompute colony stats every frame like the original game
                              (default: once per tick; a replay follows its recording unless this is given)
  --no-between-flush          record/replay: leave the deferred work of a between-ticks event (mayor choice)
                              for the next frame instead of running it right away (default: run it)
  --ticks-per-frame N         replay: run N ticks per drawn frame (fast replays; the hunt uses 4)
  --fields-player             detail dump of your own units and buildings only (cheap on big maps)
  --fields-active             ... plus every unit that moved since the previous tick (zombies included)
  --detail-window A B         verbose/field detail only for ticks A..B (the rest runs at full speed)
  --hunt [recording]          the hunt (bat 12)
  --quick-start               record: 20000 gold, all technologies, 999 of the other resources, first wave at 1 minute (bat 13)
  --fields-every N            record: verbose detail / field dump only on every Nth tick (bats 15/16 use 30)
  --frames-per-tick N         replay: draw N frames for every tick (0.3.6 test: made no difference)
  --preload N                 replay: load and leave the start state N times before the real load (the hunt uses 1)
  --two-process               EXPERIMENT (0.4.1, off since 0.4.2): after the start save the game restarts and the
                              recording continues in the new process. Broke the level in its first test (no waves).
  --serialize-ticks           the frame waits for each tick (0.3.9 test; didn't stop the divergences, off since 0.4.2)
  --keep-pools                A/B (0.3.7): don't empty the game's object pools at the session start (a replay
                              otherwise does what its recording did)
  --harmony-engine            A/B (0.3.0): fix the engine with the old Harmony patches instead of the woven hooks
  --no-quit                   replay: stay in the game at the end
  --unattended                replay: no result message box (for scripted runs)
  --delay N                   record: input delay in ticks (default 2)
  --instance X                adds X to the log and run folder names
  --auto                      no dialog

0.4.4: bat 13 also records every random-number draw per entity per tick (draws.bin, cheap). "TABMP 12 Hunt"
replays it the same way and its summary names the first entity or system whose random draws differ.

0.4.6: "TABMP 20 Record - quick start with the runtime watch" is bat 13 plus a watch on ~300 game methods that
write simulation state and that the interface can reach (from a static scan of the game). Calls made outside the
simulation go to watch.txt in the recording folder, with call stacks. Run "TABMP 12 Hunt" afterwards as usual.

0.6.0 - PHASE 4, CO-OP (two players in lockstep):
  TABMP 21 Co-op test - host and client on this PC: opens two 960x540 game windows side by side. Start a new game
    in the LEFT (host) window; the RIGHT (client) window joins and loads the host's game by itself. Both control
    the same colony; Space in either window pauses both; the mayor is a vote (below). The top bar of each window
    shows the link (round trip) and whether the two simulations are still in sync (the state checksum of every
    tick is exchanged). Windows may ask to allow the launcher through the firewall: allow it (private networks).
  MAYOR VOTE (0.6.4): when a mayor is offered, the window opens on both PCs; each player clicks a mayor (the
    window stays open, the top bar shows who has voted). When both have voted the window closes on both: the mayor
    with the most votes wins, a tie is a coin flip, and a notice says which. Every mayor window works this way.
  END OF THE GAME (0.6.5): the win / loss screen opens on both PCs at the same tick. To test it without playing
    to the end, bats 21, 24 and 25 start with --end-test: Ctrl+Shift+F11 wins and Ctrl+Shift+F12 loses the game,
    a few ticks later, on both PCs (it is an order like any other, so the recording replays it). After an end test
    no save is deleted; after a real end the client never deletes its own saves.
  NEXT GAME (0.6.6): after a game ends, both players go back to the main menu and the host starts the next game;
    the client joins it without restarting (a notice reminds a client still on the end screen). If the connection
    drops (one player closed the game), the other keeps waiting and the player can start the bat again to rejoin.
  PING (0.6.8): Shift + middle mouse button on the map or the minimap marks the spot for every player: a pulsing
    ring on the ground and on the minimap, with the game's map notification sound. Each player has a colour
    (player 1 = host blue, 2 orange, 3 green, 4 pink, 5 yellow, 6 red, 7 teal, 8 purple).
  REJOIN AND RESYNC (0.6.12): the host's game is the reference. If the connection drops (or the client's game
    closes), the host pauses, saves the game as it is and waits; the client reconnects by itself (or start bat 25
    again) and loads the host's game - both continue from there. After a desync the host does the same by itself
    3 s later (--no-auto-resync turns that off). Ctrl+Shift+R asks for a resync at any time (either player).
    Each resync starts a new recording (runs\rec-...) from that point.
  ORDER MARKERS (0.6.17): the other player's orders show on your map in their colour - the game's own move marker
    (0.6.18) at the target of a move / attack / targeted order, and a glow around a building they place. Presentation
    only (your own orders look as usual). --no-order-markers turns them off.
  3+ PLAYERS (0.7.0): the host chooses the mode. TABMP 24 (or --players 2, the default) is the 2-player co-op, as
    before. TABMP 26 (--host --players N, 3 to 8) is the 3+ player mode: everyone else runs TABMP 25 with the host's
    address; the host relays every player's orders. The game starts when N players are in, or with Ctrl+Shift+Enter
    (in the host's game) with those connected. A player who leaves is dropped and the others carry on; a player who
    connects during a game (new or back) gets in with a resync of everyone. TABMP 27 tests 3 players with two
    windows on this PC plus the second PC. The game runs at the pace of the slowest PC.
  TABMP 22 Co-op compare: after the session, compares the host's recording with the client's run tick by tick.
  The host's recording (runs\rec-...) holds both players' commands, so bat 12 (hunt) works on it as on any other.
  Command line: --host [port] / --join <address>[:port] (default port 27077), --window WxH --window-pos X,Y.
  TABMP 23 Profile (0.6.2/0.6.3): two unattended replays of the latest recording with --profile. Each writes profile.txt
    in its run folder: ms per tick for each phase of the tick, every entity type's update cost and every system's.
    The second run uses --no-fast-paths (0.6.1's per-entity code) as an A/B; both record draws.bin too.
  TABMP 24 / 25 Co-op LAN (0.6.3): co-op between two PCs. Copy this TABMP folder (without runs\, repo\, _to_delete\ and
    the logs) to a folder on the second PC; the game version must be the same on
    both (the bats print an MD5 of TheyAreBillions.exe to compare). Run 24 on the host PC: it shows the PC's address
    and opens the host game. Run 25 on the other PC and type that address; it keeps trying until the host is up.
    The host's firewall must let the launcher in on TCP port 27077 (allow it on private networks when asked).
    Both PCs write coop.txt in their run folder: "ALL MATCHED" there is the result. For bat 22 on the host, copy
    the second PC's runs\coop-rec-... folder into the host's runs\ folder first.
