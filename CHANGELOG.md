# Changelog

All notable, user-visible changes. Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
versioning: [SemVer](https://semver.org/).

## [Unreleased]

## [1.1.0] - 2026-12-29

Two new ships, a fleet of your own choice, three more emplacements and six skins. Both players need this version to play online.

### Added
- Choose your ships in every rule set, against the AI and online: the arrow beside a ship in the tray (or X) lists every ship of that length. The game remembers your fleet. The enemy knows only the
  lengths until a ship gives its order or sinks, and so do you.
- Two new ships with their own models, sounds and radio lines. The battlecruiser (4 cells) fires a bracket: up to 5 shells outwards along a line, over cells already hit. The frigate (3 cells) has a
  sonar: instead of a shot it tells how far away the nearest ship is. Outside Fleet Orders they only change the look of your fleet.
- Six skins for the new ships in the shop: Tiger and Wildfire for the battlecruiser, Echo Sounder and Frigatebird for the frigate, Tartan and Stained Glass for both. Tiger and Echo Sounder have an extra
  colour each: White Tiger and Amber Scope.
- Three more emplacements to choose from in Fleet Orders. The jamming station keeps your next order from giving anything away, the coastal battery answers a nearby broadside with
  two shots of its own at the battleship, and the decoy hulk looks like a ship to a spotter plane.
  Each has its own model, movement and sounds: the station's aerial turns, and the battery's turret swings to its target.
- The developer has test tools. If they use one in an online match, both players see a note and the match does not count. They can also give or correct a player's anchors, unlocks and stats.
- While you play, the game publishes your Steam name and whether you are in the menu, against the AI or online, so the developer can see who is playing. The credits explain it.

### Changed
- Chat opens with T instead of Enter. Enter also readied the fleet and fired shots.

### Fixed
- Online: you can take Ready back and move your ships again, until the other player is ready too.
- Credits: long lines no longer run into each other.
- Placement: the Ready button stays on the screen with all emplacements listed. If the list doesn't fit it scrolls, and a scrollbar shows it.

### Removed
- The dummy emplacement: it hardly ever fooled anyone. The decoy hulk does that job now.

## [1.0.0] - 2026-12-27

First public release.

### Removed
- The pin in the crater of a shell that hit empty land. The crater stays.
- The ship's bell at the start of your turn and the alarm bell when you are hit: the radio calls announce both.
- The Calm weather: Clear is the default sea on every map (a saved Calm choice plays as the map default).

### Changed
- Shop: what you buy is yours at once. There is no more waiting for the confirmation, which could take a minute or not come at all.
- Steam friends see "gathering the fleet" while you are in the menu and "hunting ships in the fog" during a battle.
- Battleship guns and the victory salute have a clear, hard crack, and burning ships sound fuller, with less echo.
- Victory fireworks sound like real ones: a hard bang with a low rumble instead of crackling static.
- Match setup and new lobbies start with Fleet Orders on Archipelago at midday in clear weather. Archipelago's own time of day is now midday, not golden hour.
- Shop: each category is sorted by price and can be folded.
- Daily challenges can be exchanged once a day (those you haven't started) and minimized.
- Result screen: outcome, battle report and what you earned stand side by side.
- Controls page: keys and mouse as pictures, and a tab for the Fleet Orders rules.
- Esc opens the game's pause menu while placing too, and the menu has a button for the s&box menu.
- Match setup: the map's own time of day and weather are preselected.
- UI scale goes from 75 to 125 %, and every screen fits at each step. 150 % is gone because screens overlapped.
- Placement: small huts show how many emplacements are left to choose.
- Anchors come faster at the start: more for the first win and for wins with Salvo, and 15 instead of 10 per daily challenge.
- Shop: new prices. Regatta and Kintsugi are cheaper; Barracuda, Orca, Phantom Deck, Compass Rose, Manta and Fleet Review cost more.
- Online: a real lobby. Both players see who is there, the fleets, the rules and a live preview of map, time of day and weather. The guest readies up, the host starts, and a changed setup asks for a new Ready. The host can remove a guest.
- Online: after a match both players can go back to the lobby, change the setup and play again from there.
- Match setup: the rule sets are listed as Classic, Fleet Orders, Salvo, Full Fleet, and a tooltip describes each one.
- Camera: when zoomed in, moving the mouse to the edge of the screen moves the view that way.
- Camera: the mouse wheel zooms much closer, right up to a ship's bridge or the houses on an island.
- Fog: the banks over enemy waters now roll over the islands too. Beaches lie in the fog, summits and lighthouses stand out of it.
- Islands: storm waves run out on the beaches instead of rolling over the islands.
- Archipelago and Atoll: the pale patches that drifted across open water are gone.
- Fleet Orders: orders can be given again and again while the ship is afloat. Every order has its own cooldown: 8 turns, 12 for air strike and rapid fire, with at least two turns between any two. An enemy turn that hits you takes one off, and losing a ship recharges all your other orders. The cards show how long until the next.
- Fleet Orders: the area a spotter plane scanned is marked only until the plane leaves at your next turn. Remember what it found.
- Fleet Orders: each repeat of a ship's order shows the enemy a smaller area around the ship.
- Fleet Orders: resting the mouse on an order card shows which of your ships gives it, on the water and in the fleet list.
- Fleet Orders: online matches on Archipelago and Atoll are played with emplacements too, as against the AI. What both players built is checked at the end like the fleets.
- Online matches need the same game version on both sides again (new network protocol).
- The achievement for winning with the Salvo rules is now called **Full Salvo** (DE *Volle Salve*).
- Battle: the line under the turn banner no longer comments on the camera, the enemy's aim or shells in flight; it only counts the shots left in a salvo.
- The grid stays still while the waves roll through it, instead of heaving with the swell.
- Fog: the fog over enemy waters now has real depth: banks drift with the wind and shade each other, buoys and ships stand in them, and fires light them from inside.
- Fog: foam, glints and ripples no longer show through the fog over enemy waters, and wave crests no longer cut holes into it.
- Menu: the sea in the map preview, the Shipyard and the main menu reaches the horizon instead of ending in a grey strip.
- The menu no longer freezes when opening Play vs AI or the Shipyard, changing the map or going back: the camera glides smoothly and comes back the way it went.
- Placement: clicking a placed ship in the Fleet card selects it where it lies instead of pulling it to the mouse; drag it out of the card or use the arrow keys to move it, R turns it in place.
- Every weather now has the storm's tall waves and whitecaps, with a little less foam in clear and overcast weather; the grid is a little brighter in clear weather so it stays readable over the foam.
- Waves have visible volume from the player's view: swells show a lit and a shaded side, most of all in clear weather.
- Rain looks natural in every view: zooming out to both waters no longer fills the screen with specks, gusts bend and swing the rain, and heavy showers with thinner rain between them drift across the sea. Clouds and their shadows now drift with the wind.
- Battle: your shots now come from a random ship that is still afloat instead of always the largest one.
- Battle: the mouse can't pick a cell while the camera is still moving to enemy waters, so an early click no longer fires at the wrong cell.
- All five ship classes have new, detailed models with planked decks and plated, weathered paint, in every livery: the Battleship with shaped turrets and a tall bridge, the Carrier with aircraft on deck, the Cruiser with torpedo tubes and a floatplane, the Destroyer with torpedo tubes and depth charges, the Submarine with a deck gun and a proper conning tower.
- Placement: Shift+Tab (previous ship) is gone because the Steam overlay takes it; Tab picks the next ship. Arrow keys move the held ship (also right after Tab) and aim in battle, read from the held key state under both key names.
- The German-school rule set is now called **Full Fleet** (DE *Volle Flotte*, id `full_fleet`).
- The game is now called **Fogbound Fleet** (title screen: *Fogbound*, with *Fleet* under it).
- The pause menu looks cleaner (blurred backdrop, consistent buttons with hover and press states), and the menu button is an icon at the bottom right.
- Battle HUD tidied: nothing overlaps from 1024x600 to 2560x1440, the aim card is gone, the shot log is a compact chat-style log at the bottom right (newest at the bottom, older lines fade, an icon opens and closes it), subtitles sit at the bottom centre clear of the log, and the Surrender button leaves the HUD.

### Added
- A coin toss shows who fires first.
- Online: the radio warns you when 10 seconds are left for your shot.
- Online lobby: Esc opens a menu of its own.
- Music in the menu, while placing ships, in tense moments of a battle and for victory and defeat. It takes breaks, so the sea can be heard.
- Spoken radio calls in English and German: hits, misses, sunk ships, enemy orders and your turn.
- **Cabin** in the main menu: make your own flag from 18 patterns, 24 colours and 21 emblems (or fly none), wear a title and choose a victory effect. Try everything first; some emblems, titles and effects are bought with anchors, others come with achievements.
- Flags and titles of both players in the online lobby, and the winner's on the result screen. The result screen and the Records show what an achievement brings.
- Victory effects over the winning fleet, seen by both players: fireworks, star shells, searchlights, signal flares, a gun salute, a flock of gulls, ships dressed in signal flags, fireboats and a flyover.
- Every ship flies its player's flag on a staff, to scale and waving in the wind: zoom in to see it. The opponent's is seen once a ship is revealed. In the Shipyard your ship flies yours too.
- Sounds for the victory effects (fireworks, star shells, flares, searchlights, salute, gulls, bunting, fireboats, flyover).
- Fleet Orders tutorial: a short guided match, offered before your first Fleet Orders match against the AI. Skip it at any time, or play it later from the list of rule sets. It explains the screen, the controls and where to build emplacements. Finishing the lessons unlocks an achievement worth 50 anchors.
- Emplacements can be seen and heard at work: anti-air guns fire tracers and flak and planes go down burning, a torpedo goes off in the net, a listening post sends out a ping, and a sea mine throws up a wall of water. A shell on an island throws up earth, or snow on Drift Ice, and a destroyed emplacement smokes for a while. There are captions for the new sounds.
- Eleven new achievements, from the first match to 500 sunk ships.
- Three new maps for every rule set, drawn with Fleet Orders and emplacements in mind: **The Strait** (long islands along a channel that no single torpedo net closes), **Drift Ice** (twelve icebergs and flat ice sheets to hide emplacements on, with penguins, gulls and polar bears; rain falls as snow there, and flakes melt on the lens) and **Three Brothers** (only three islands, so the question is which one holds what). Each has its place in the daily challenges and the Records, and *Lighthouse Keeper* now asks for a win on all six maps.
- Fleet Orders against the AI, on maps with islands: build two emplacements before the battle. Anti-air stops planes, a torpedo net stops torpedoes, a listening post hears more about the ship that gives an order, and a mine in the water makes all orders of whoever hits it take 2 turns longer. You can add a free dummy that only looks real. The enemy has the same; shell an island cell to destroy what stands there and learn what it was. As the first hit of the battle, both a mine and a destroyed emplacement unlock the orders.
- Emplacements have detailed models in the style of the ships. Trees and huts make room for them, and a shell on an island leaves a crater.
- Records in the main menu, in place of Achievements: leaderboards for online wins, fewest shots, ships sunk and wins against the Hard AI (world, your country or friends, this week or all time), and your own record against every opponent. Every rule set has its own column; click one to sort by it. The achievements are a tab there.
- Shop: nine new full schemes. **Jubilee**, **Kintsugi**, **Woodcut**, **Grand Saloon**, **Koi** and **Lightship** fit every ship, **Compass Rose** and **Manta** are for the Carrier and **Orca** for the Submarine. Kintsugi, Grand Saloon and Koi each have a second colour to buy.
- **Shop** in the Shipyard, also opened from the anchor balance in the main menu: 16 new ship skins to buy with anchors. Colours and camouflages that combine with the ones you have, and full schemes with their own colours, some made for a single ship class. Try each on your ships before buying.
- **Fleet Orders**, a new rule set against the AI and online: every ship has its own special order. The carrier sends an air strike along a row or column, the battleship fires a broadside, the cruiser sends a spotter plane, the submarine launches a torpedo and the destroyer fires several shots at once. Damage weakens an order, and most orders tell the enemy which quarter the ship is in. The bombers take off from the carrier's flight deck and the cruiser catapults a radar scout that circles the area it scans for a whole turn, and the torpedo runs all the way from the submarine to its target, all modelled in detail and to the scale of the ships.
- **Launch camera:** the camera follows your aircraft as they take off for a Fleet Order. Space or a click goes back to the overview, and it can be switched off in the settings.
- **Anchors**, a currency for ship skins: every achievement pays some, and the main menu, the achievements screen and the result screen show them.
- **Daily challenges:** three a day for 10 anchors each, shown in the main menu, new at midnight UTC.
- Camera lock in battle: press L (or click the lock icon at the bottom right) to keep the current view, enemy waters or both zones, and play without waiting for the camera.
- **Shipyard** in the main menu: give each ship its own camouflage (splinter, dazzle, patches or plain) and colour, on the ship itself, afloat, and turn it to see it from every side. This replaces the fleet colours of the online screen. Your ships wear their paint in every match, against the AI too, and an online opponent sees it once a ship is revealed.
- Surrender is back, in the pause menu (Esc) during the battle, with a confirmation step; offline and online.
- A Controls page in the pause menu lists every mouse and keyboard control (aim, fire, salvo marks, skip, camera turn, zoom, reset, overview, placement keys, menu).
- A short controls hint at your first placement and first battle; once you click *Got it* it never shows again (the Controls page stays).
- Hold Tab in battle to pull the camera out to the overview of both waters; let go and it eases back to your view.
- The battlefield grid stays readable in overcast, rain, storm and at dusk: lines and floats brighten with the weather and gain a faint dark outline, while clear weather keeps the subtle look.
- A redesigned match setup: each option (rule set, map, AI difficulty, time of day, weather) is a dropdown, also on the online host screen, and the setup works with the keyboard (arrow keys move and change, Enter opens a list, Esc goes back). Beside it a live preview shows the chosen map's islands on the sea under the chosen time of day and weather, and changes with every choice; a *Random* condition cycles through the presets. *Map default* names the preset it stands for. The main menu's sea is now the battle's sea.
- Islands with real relief: each island has its own height and character (peaks, craggy ridges, sea cliffs, coves and beaches), finer terrain whose sand, grass, rock and cliffs blend into each other, and wet sand at the waterline. Rocks crowd the cliffs and summits, pines and groves, grass, driftwood, hamlets of small cottages, fishermen's huts and boats fill the islands, and the atoll's islets rise to dunes and knolls with palms, tropical plants, villages of stilt, straw and plank huts with canoes, a lighthouse and a harbour light across the lagoon; the lighthouse lamp no longer shows magenta. The grid no longer paints land cells sand-coloured. The sea now meets them: the swell calms around the islands instead of rolling over them, and surf runs up the beaches and drains with every wave, with lines of breakers rolling in, heavier in a storm.
- Waves now break on the ships themselves: the foam follows each hull's real shape, rises and falls as the bow digs into a wave or the ship rolls, bursts where a wave slaps the side and rolls outward, with a bow wave and stern wash; heavier and more broken in a storm.
- A livelier ocean: swells of different speeds cross each other, crests break and leave foam streaks in the wind, a current carries the foam, and each match turns the sea to its own heading, so the waves no longer all come from the same corner. Wave faces are smooth and less glossy.
- Audio accessibility settings: *Mono audio* (every sound from all speakers), *Dynamic range* Full / Reduced (loud events quieter, quiet ones louder, for late-night headphones) and *Captions* (on-screen `[incoming shell]`, `[our ship is hit]`, `[ship sinking]`, `[thunder]`, EN + DE), all in the settings screen.
- Polished shot effects: bigger, brighter muzzle flashes that grow with the gun, taller water columns with a double ring wave, hit fireballs with a flash and debris, and fires whose flames and smoke read on a sunlit sea and in rain, storm and dawn mist. Lower graphics quality keeps fewer fires burning (Low 10, Medium 16, High 20 emitters per side), the rest smoulder as smoke only. With Reduce motion the effect lights are softer and fires glow steadily instead of flickering.
- Final islands: Archipelago's rocky islands have sandy beaches, grass, cliffs and trees, gulls circling them and a real lighthouse whose lamp glows brighter as the sky darkens; Atoll's reef is a ring of sandy islets with palms around a turquoise lagoon; shallow water and a line of surf run around every shore. Islands stay inside their cells, so the grid stays clear.
- All times of day and weathers: Dawn (a low, cool sun and mist on the water) joins Midday and Golden hour, and Overcast (flat grey light), Rain (rain showers, haze, short waves) and Storm (dark sky, heavy rain, rough sea, lightning and thunder) join Calm and Clear, in any combination (EN + DE). With Reduce motion the lightning is a soft glow instead of a flash.
- Final sounds for the battle, the UI and the world: gun blasts by ship size (small, medium, large, carrier AA), a shell rush timed to the flight, thump or crunch on impact, an alarm bell when your ship is hit, fire loops on burning ships, the sinking (explosions, groans, steam, bubbles), placement, telegraph and turn-bell sounds, a shot-log tick, your ships' hum, creaks and lapping, island surf and gulls per map, a lighthouse foghorn and buoy bells.
- Weather sounds: each weather has its own sea sound (calm lapping, clear swell, overcast with wind, rain on the water, storm with whitecaps) that fades into the next when the conditions change, plus waves that crash and gusts of wind at random intervals, more often and louder in rough weather.
- Colour-blind mode in the settings (Protanopia, Deuteranopia, Tritanopia): hit, miss and sunk markers, placement and aim highlights, salvo picks and the HUD's fleet pips, shot log, turn banner and verdict switch to colour-blind-safe colours; markers still differ by shape too.
- Language selector in the settings (English, Deutsch): the game switches at once and remembers it; it starts in your s&box language if that is German, otherwise English.
- Subtitles on/off in the settings, and a Credits screen in the main menu (code, engine, art, audio, fonts).
- Reduce motion now also holds the main menu's camera still.

### Changed
- Weather fills the whole screen: rain falls through the air over the whole battlefield, near drops big and fast, far ones fine, leaning with the wind, with curtains of heavier rain drifting over the sea and splashes on the water; while it rains, a few water drops gather on the edges of the screen, run down and dry up afterwards. Overcast is no longer just grey: cloud shadows drift over the sea with the wind, the sun breaks through in places and low cloud passes beneath the camera; Rain and Storm have them too, Clear a few small cloud shadows. Lightning lights up the clouds and the rain. Low graphics quality uses lighter versions.
- The sea fog now covers the whole enemy side out to the horizon and thins out toward your own waters. A shot no longer opens a hole in it: the fog over the cell thins to a light veil, and a little more over a hit. Miss buoys carry a blinking white lamp, and lamps and fires light up the fog around them.
- The camera no longer chases the shell from one grid to the other: when a shot is fired it pulls back to show both grids, so you see the shell leave and land in one view. It stays on both grids through the enemy's turn, and when your turn comes back it holds a moment on the last impact before returning to the enemy waters.
- Enemy shells all rise out of the fog at the middle of the enemy grid, so their path no longer gives away which ship fired.
- The floats and buoys no longer have a ghostly copy in the water (it sat beside or above them and jumped in size with every wave): the sea reflects only the sky, and nothing shows through it. High quality is a little faster for it.
- A livelier sea: waves are much more pronounced (a storm now heaves and breaks into whitecaps and wind streaks), swells come from several directions and now and then pile into each other, the sun glare is a smooth glittering path instead of blocks, and the water no longer looks uniform. Foam around your ships is alive: it gathers where waves slap and climb the hull, trails off as a bow wave and short wake, drifts with the sea and wind, and a sinking ship churns the water. Lower graphics settings use fewer wave layers and a coarser foam simulation.
- A real sea in every weather: big, readable swells that heave the whole grid (a storm is now far rougher than a clear day), crests that bend and meet from changing directions instead of marching in from one corner, teal light through the wave crests, darker troughs, and no more woven pattern or black streaks in the reflections. The board letters and numbers ride high enough that crests never hide them.
- German texts reviewed: clearer settings and callout wording ("Kamerafahrten", "Achtung, Beschuss!"), gender-neutral online messages and German quotation marks.
- Achievements (EN + DE): eight to earn, such as First Victory, Perfect Admiral and Hundred Hulls. Newly unlocked ones appear on the result screen, the main menu lists all of them with their state, and your progress is saved. Match stats and achievements go to the s&box backend; online only verified results count.
- Ships are now proper 1930s–40s steel warships instead of boxes: a Carrier with flight deck, island and parked aircraft, a Battleship with four triple turrets, a tiered bridge, funnels and a tripod mast, a Cruiser, a Destroyer and a Submarine, each sized to its cells. Hit sections show scorched decks and torn hull plating, a damaged ship lists a little more with each hit, and your shells now leave the real gun turrets. Against the AI your fleet is painted Nordmark (dark grey) and the opponent's Südwacht (warm grey, teak deck); online, the four fleet colour schemes (Steel, Rust, Forest, Sand) are full paint schemes for hull, deck and superstructure.
- Online 1v1 (EN + DE): host a public or friends-only lobby or join one from the list or a Steam invite, with rules, map and conditions chosen by the host; a different game version is refused with a clear message.
  Placement (90 s) and turn (45 s) timers are shown, a lost connection gets a 30 s grace period before it counts as a forfeit, the result screen says whether the opponent's answers verified, and Rematch needs both players.
  Steam names appear in the HUD and you pick one of four fleet colour schemes.
- Fires on a sunk ship now die down to a thin wisp of wreck smoke after it goes under. Calm is now a glassy sea with light haze, Clear a choppier, crisper one with sun glitter.
- Graphics quality setting (Low, Medium, High; Medium by default) for slower PCs: it trades water reflections, anti-aliasing, shadows, fog layers and particle density for speed, without changing how readable the grid is.
- The grid is now floats on the sea: beads along the cell lines, a yellow boom and corner buoys around each zone, and coordinate
  buoys with the letters and numbers, all riding the waves. The high-contrast grid setting also makes the floats luminous and the labels larger.
- Lighter sea fog, and a warmer fog at golden hour.
- Shot effects: your largest surviving ship fires (muzzle flash, smoke, recoil), shells fly on a visible arc with a trail (enemy shells come out of the fog), misses throw a water column, leave a ring and a bobbing buoy, hits explode and leave fire and smoke
  (limited per zone), and a sunk ship is revealed as it lists and goes down over 4 to 6 s (shorter with Short, at once with Off; Space or a click skips) and leaves an oil slick and debris.
- Golden hour now has a warm screen grade; battle sounds are mixed by role (own fire, incoming shell, results), weather adds a wind layer to the sea ambience, and results are called out over a radio-filtered voice channel with subtitles (EN + DE).
- Sea fog over enemy waters, cleared cell by cell with a short dissolve as shots land (never from the hidden fleet), with
  Full and Light density; a stacked battlefield layout (enemy waters beyond yours) next to side by side, each with its own
  camera presets; limited camera orbit and zoom (right-drag, wheel, Home to reset), a shot cam that follows the shell under
  Full cinematics, and impact shake that Reduce motion turns off.
- A real settings screen (main menu and the battle's Menu / Esc pause menu, EN + DE): volumes per bus, cinematics, battlefield
  layout, fog density, high-contrast grid, reduce motion and UI scale. Settings are saved and apply in the next session.
- Living ocean: the sea now has waves, ships float on them while staying on their cells and wear foam around the hull, and maps with land
  show simple islands (rocks, a lighthouse on Archipelago, a low reef on Atoll).
- Time of day (Midday, Golden hour) and weather (Calm, Clear) in the play setup, each with *Map default* and *Random*; EN + DE.
- Battle UI (EN + DE): drag-and-drop fleet placement with a lifted preview, green/red highlight and the reason a position is
  illegal (R / right-click rotates, Randomize, Clear, Ready, full keyboard control); a battle HUD with whose turn it is, the
  aimed coordinate, shots left in a salvo, both fleets' status, a shot log and keyboard aiming; and a result screen with
  accuracy, shots, longest hit streak and turns plus Rematch and Back to menu.
- Main menu over an animated ocean (Play vs AI, Online as "coming soon", Settings, Quit) and a play setup with rule set,
  map (only playable combinations), AI difficulty and conditions; Start loads the battle. English and German.
- Placeholder battle audio: fire, shell flight, splash, explosion and sinking sounds, sea ambience and menu clicks, on a
  Master → Music, Voice, Effects → Battle, World, UI mixer tree with the default volumes.
- Rule sets and maps now come from the data assets (`Assets/data`) in the game.
- Playable greybox match vs AI in `battle.scene`: flat water, two zones side by side with the grid on the water,
  box ships, a random fleet to start, hover and click to fire on enemy waters, shells on a
  ballistic arc, miss rings, hit crosses with fire, sunk ships revealed, the camera following the turn, and the whole enemy
  fleet revealed at the end. Classic, Full Fleet and Salvo rules; Easy, Normal and Hard AI.
- Design documentation: game design, art direction, architecture, engineering process, roadmap, ADRs 0001–0006.
- s&box project `schiffe_versenken` (from the `game.minimal` template).
- Living Ocean proof of concept (`Code/Poc`, `scenes/poc_ocean.scene`): engine ocean, grid on the waves, greybox
  fleet, markers, fire and smoke, wreck, islands, shell arc. Nine in-engine renders in `docs/images/poc`, plus
  `tools/poc-render.sh` to reproduce them.
- Documentation plan (docs as code): docs index, devlog, templates, ADR-0007 and ADR-0008, PR template, Markdown link check in CI.

### Fixed
- Online: when the host left from the lobby while the guest was still at the results, the menu and the battle were drawn on top of each other.
- Online: the note that your fleet was placed automatically goes away after a few seconds.
- Emplacements: one you are moving no longer stays visible at its old place.
- Camera: dragging with the right mouse button turns the view, while placing too. Only a right click without dragging rotates a ship or removes an emplacement.
- A new match no longer starts with the last subtitle of the match before.
- Online: when the host leaves, the other player stays in the game: with the win and the result screen in a match, back in the menu with a message from the lobby. Before, the whole game closed.
- Shop: the ship icons above the skins show in the published game again.
- Fires and smoke on enemy cells you hit read clearly through the sea fog: the fog thins around each hit (Full and Light), and nothing else about the fog changes.
