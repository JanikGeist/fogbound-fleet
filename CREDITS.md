# Credits

Every third-party asset, tool and font is listed here with its source and licence before it is merged
(internal notes).

## Code

- Fogbound Fleet: EXPAndMore. All rights reserved (see [LICENSE](LICENSE)).

## Engine (s&box by Facepunch)

- [s&box](https://sbox.game) engine and editor, by Facepunch Studios. Used under the s&box EULA.
- The ocean shader is based on the engine's water shader, MIT License: see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
- Project template: `game.minimal` from s&box.

## Art

- None yet. Entries follow the format: asset, author, source, licence, link.

## Audio

- Entries follow the format: sound, author, source, licence, link.
- Gun fire, shell flight, impacts, sinking, UI, fire, the world layers and the weather beds and stings are our mixes below. The
  s&box engine's stock content (Facepunch Studios), used under the s&box EULA, is no longer used for sound.
- **Music** (`Assets/sounds/music/`): five pieces by **Kevin MacLeod**, licensed under
  [Creative Commons: By Attribution 4.0](https://creativecommons.org/licenses/by/4.0/). Changed by us: volume and file format (`tools/music.py`).
  - "Lost Frontier" Kevin MacLeod (incompetech.com), used as `menu.ogg`. [Original](https://incompetech.com/music/royalty-free/mp3-royaltyfree/Lost%20Frontier.mp3)
  - "Heart of Nowhere" Kevin MacLeod (incompetech.com), used as `placement.ogg`. [Original](https://incompetech.com/music/royalty-free/mp3-royaltyfree/Heart%20of%20Nowhere.mp3)
  - "The Descent" Kevin MacLeod (incompetech.com), used as `tense.ogg`. [Original](https://incompetech.com/music/royalty-free/mp3-royaltyfree/The%20Descent.mp3)
  - "Consort for Brass" Kevin MacLeod (incompetech.com), used as `victory.ogg`. [Original](https://incompetech.com/music/royalty-free/mp3-royaltyfree/Consort%20for%20Brass.mp3)
  - "Greta Sting" Kevin MacLeod (incompetech.com), used as `defeat.ogg`. [Original](https://incompetech.com/music/royalty-free/mp3-royaltyfree/Greta%20Sting.mp3)
- **Radio callouts** (`Assets/sounds/voice/`): generated voices, made by us with `tools/voice-lines.py` and
  [Qwen3-TTS](https://github.com/QwenLM/Qwen3-TTS) (Qwen team, Apache 2.0). The speakers are invented; no real person was imitated.

- **M6 sound effects and ambience** (`Assets/sounds/`, built by `tools/audio-process.py`):
  our own mixes (layered, pitched, EQ'd, looped and loudness-normalised) of recordings from the free
  **Sonniss #GameAudioGDC bundles** 2015–2019 ([sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc), downloaded
  2026-12-20). Author: each recording's publisher, as named below. Licence: the
  [Sonniss GDC bundle licence](https://sonniss.com/gdc-bundle-license/) (royalty-free, commercial use, no attribution required;
  no redistribution of the sounds as sound effects, no AI/ML training). Neither the raw library files nor our mixes of them are in this repository.
  Exceptions from Wikimedia Commons (downloaded 2026-12-27): the victory fireworks use two public-domain recordings, and the ship fires use
  "Campfire sound ambience" by **Glaneur de sons**, [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/), changed (pitched, filtered, mixed, looped).
  One entry per library file used:

| Library file | Author (publisher / pack) | Source | Licence | Link | Used in (our mixes, `Assets/sounds/...`) |
|---|---|---|---|---|---|
| light_switch_019.wav | 3maze -  Buttons and Switches | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | button_hover_02 |
| vintage_radio_button_006.wav | 3maze -  Buttons and Switches | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | button_hover_01 |
| Howitzer,M101,C1,105 mm,Distant,Right Side,Shot,Pound,Thick.wav | Airborne Sound - Battlefield Howitzers | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_star_shell_01, victory_star_shell_02, fire_medium_01, fire_large_03, battery_fire_01, battery_fire_02 |
| Howitzer,M101,C3,105 mm,Distant,Right Side,Shot,Explode,Crack,Sweetener.wav | Airborne Sound - Battlefield Howitzers | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_salute_01, victory_salute_02, victory_salute_03, fire_small_01, fire_small_03, fire_medium_02, fire_large_01, fire_large_02, fire_large_03, battery_fire_01, battery_fire_02 |
| Howitzer,M101,C3,105 mm,Medium Distant,Right Side,Shot,Firm,Heavy,EQ Version,Soft Attack.wav | Airborne Sound - Battlefield Howitzers | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_salute_01, victory_salute_02, victory_salute_03, fire_small_02, fire_medium_03 |
| Whoosh,Sound Design,Blast,Watery,Crash.wav | Airborne Sound - Eclectic Whooshes | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | miss_01, miss_02, miss_03, miss_04 |
| Steam Blast,Tube or Pipe,Distant.wav | Airborne Sound - Variety 1 Sound Effects | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_steam_02 |
| Boat,Ferry,V Class,9 Ton,8500 hp,Washroom,Vent Rattle,Pipe Hiss.wav | Airborne Sound - Vehicles Boats 1 Ferry | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | engine_hum_loop |
| dry hard metal impact with rust debris 20.wav | Alexander Kopeikin - Black Metal | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_explosion_03 |
| dry rusty metal impact with collapse 08.wav | Alexander Kopeikin - Black Metal | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | plane_crash_01, emplacement_down_01, emplacement_down_02, hit_03 |
| heavy sheet metal low groan 13.wav | Alexander Kopeikin - Black Metal | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_groan_01, sink_groan_03, sink_sequence_01, sink_sequence_02, drop_01, drop_02 |
| metal, heavy creaks, shipwreck, submarine deformation under pressure 07.wav | Alexander Kopeikin - Black Metal | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hull_creak_01, hull_creak_02 |
| steel frame dragged long 03.wav | Alexander Kopeikin - Black Metal | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hull_creak_03, sink_groan_02 |
| Bluezone_BC0251_heavy_metal_impact_factory_door_vibrating_02_03.wav | BlueZone - Heavy Metal Impact Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_02, battery_traverse_01, battery_traverse_02 |
| Bluezone_BC0251_heavy_metal_impact_large_tank_01_03.wav | BlueZone - Heavy Metal Impact Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_01, fire_large_03, mine_blast_01, mine_blast_02, battery_fire_01, battery_fire_02 |
| Bluezone_BC0251_heavy_metal_impact_metal_plate_medium.wav | BlueZone - Heavy Metal Impact Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_medium_02, rotate_01, rotate_02 |
| Bluezone_BC0251_heavy_metal_impact_steel_barrel_01.wav | BlueZone - Heavy Metal Impact Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_medium_01, fire_medium_03 |
| Bluezone_BC0252_isolated_lake_wave_01_01.wav | BlueZone - Lake Wave Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | wave_crash_03, drop_01 |
| Bluezone_BC0252_isolated_lake_wave_02_04.wav | BlueZone - Lake Wave Sound Effects | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | wave_crash_04, drop_02 |
| Bluezone_BC0236_metal_debris_055.wav | Bluezone Corporation - Metal Debris | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_01 |
| Bluezone_BC0236_metal_debris_097.wav | Bluezone Corporation - Metal Debris | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_04 |
| wind winter open space v2.wav | Borys Peter - Blowing winds | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_overcast_loop |
| Radio Static 9.wav | CFry – Shortwave | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | jamming_01, jamming_02 |
| GEY Steam release hot with medium pressure and light muddy bubbles.wav | Charlie Atanasyan - Geyser sound library by Faunethic | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_steam_01 |
| STFX Underwater Liquid very slow and low bubbles.wav | Charlie Atanasyan - Sonic Transmission by Faunethic | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_bubbles_01, sink_bubbles_02, sink_sequence_01, sink_sequence_02 |
| AMBIENCE Huge Waves 2m Away From Impact Point 1.wav | Chris Skyes - The Black Sea | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_storm_loop |
| SFX Large Wave Splash on Rocks 21.wav | Chris Skyes - The Black Sea | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | wave_crash_01 |
| SFX Medium Wave Splash on Rocks 12.wav | Chris Skyes - The Black Sea | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | wave_crash_02 |
| EFX EXT Metal Impact Drop 01 A.wav | Coll Anderson - Car Destruction | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_01, hit_04 |
| EFX EXT Metal Impact Smash Move 07 B.M.wav | Coll Anderson - Car Destruction | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | plane_crash_02, hit_02 |
| EFX EXT Mortar Explosion 08.wav | Coll Anderson - Guns | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_firework_launch_01, victory_firework_launch_02, victory_star_shell_01, victory_star_shell_02, victory_flare_01, victory_flare_02, flak_barrage_01, emplacement_down_01, flak_barrage_02, emplacement_down_02, ground_hit_01, ground_hit_02, ground_hit_03, hit_04 |
| EFX SD Sliding Whoosh By 06.wav | Coll Anderson - Sliding Whoosh By | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_firework_launch_02 |
| EFX SD Sliding Whoosh By 15.wav | Coll Anderson - Sliding Whoosh By | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_flare_01, shell_rush_03 |
| EFX SD Sliding Whoosh By 21.wav | Coll Anderson - Sliding Whoosh By | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_firework_launch_01, shell_rush_01 |
| EFX SD Sliding Whoosh By 34.wav | Coll Anderson - Sliding Whoosh By | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_flare_02, shell_rush_02 |
| Wind Gusts 2016 Lookout Snow - Biggest Gusts Long.wav | Discover Oregon - Wind and Storms | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | wind_gust_01, wind_gust_02, victory_bunting_01 |
| Pile of Scrap Metal - Metal Scrap Pile, Rustle, Drop, Long Tail 03.wav | Double Trouble Audio - Junk and Debris | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | emplacement_down_01, emplacement_down_02 |
| TAJ - Tank Battle Cannon Fire [XY Stereo]-001.wav | Double Trouble Audio - Tanks and Jet | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_small_03, fire_medium_03 |
| Small Wood Pile, Smash.wav | Double Trouble Audio - Tools and Wood | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hulk_down_01, hulk_down_02 |
| Wooden Tearing 09.wav | Double Trouble Audio - Tools and Wood | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hulk_down_01, hulk_down_02 |
| Rustles - Pile, Debris 22.wav | Double Trouble Audio - Wood Impacts and Debris | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hulk_down_01, hulk_down_02 |
| Latchlocker,steel,lever,small,close,release,squeak,snap,ring.wav | Eiravaein Sound - Latchlocker | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_searchlight_01, rotate_01, rotate_02, ready_telegraph_01 |
| Unfathomed,hydrophone,submerged,largeplastic,water,foam,gurgling,gentle.wav | Eiravaein Works - Unfathomed | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_gurgle_01, sink_gurgle_02, sink_sequence_01, sink_sequence_02, button_click_02 |
| Fireworks_in_distance_6.wav | ezwa | Wikimedia Commons | Public domain | [commons.wikimedia.org](https://commons.wikimedia.org/wiki/File:Fireworks_in_distance_6.ogg) | victory_firework_burst_01, victory_firework_burst_02, victory_firework_burst_03 |
| Automatic Cannon - MK44 - 03 - Single Shot with Report 03.wav | Fascinated Sound - The Gun Locker SFX Pack | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_salute_01, victory_salute_02, victory_salute_03, fire_small_01, fire_small_03, fire_large_01, fire_large_02, fire_large_03, fire_aa_01, fire_aa_02, fire_aa_03, flak_barrage_01, flak_barrage_02, battery_fire_01, battery_fire_02 |
| Boom 005.wav | Federico Soler Fernández - Effective Trailer Booms | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_02, mine_blast_01, battery_fire_01, hit_01, hit_03 |
| Boom 036.wav | Federico Soler Fernández - Effective Trailer Booms | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | ground_hit_01, ground_hit_02, ground_hit_03, miss_01, miss_03 |
| Boom 040.wav | Federico Soler Fernández - Effective Trailer Booms | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_medium_02, miss_02, miss_04 |
| Boom 091.wav | Federico Soler Fernández - Effective Trailer Booms | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_01, fire_large_03, mine_blast_02, battery_fire_02, hit_02, hit_04 |
| GAF SFX04 - LIQUIDS - Ocean Water Movement Close.wav | Game Audio Factory - GAFSFX04 - Liquids Materials | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_clear_loop |
| explosion_far_distant_02.wav | Gamemaster Audio -  Explosion Sound Pack | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_explosion_01 |
| explosion_large_08.wav | Gamemaster Audio -  Explosion Sound Pack | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_02, mine_blast_01, emplacement_down_01, mine_blast_02, battery_fire_02, hit_01 |
| explosion_large_no_tail_03.wav | Gamemaster Audio -  Explosion Sound Pack | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_01, fire_large_03, emplacement_down_02, battery_fire_01, hulk_down_01, hulk_down_02, sink_explosion_02 |
| explosion_med_long_tail_01.wav | Gamemaster Audio -  Explosion Sound Pack | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | plane_crash_01, plane_crash_02, hit_02 |
| Campfire_sound_ambience.wav | Glaneur de sons | Wikimedia Commons | [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/) | [commons.wikimedia.org](https://commons.wikimedia.org/wiki/File:Campfire_sound_ambience.ogg) | fire_loop_large, fire_loop_small |
| Whoosh Transition Doppler FX 002.wav | Glitchedtones - Whooshes & Transitions | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_flyover_02, shell_rush_incoming_02, plane_flyby_02 |
| Whoosh Transition Doppler FX 017.wav | Glitchedtones - Whooshes & Transitions | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_flyover_01, shell_rush_incoming_01, plane_flyby_01 |
| Hvac,Ventilation,Exhaust,Industrial,Drone,Slight rumble,Loop.wav | Hzandbits - Hvac Elements | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_searchlight_01, engine_hum_loop |
| Distant Blast 05.wav | Lukas Tvrdon - Distant Blast | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_explosion_01, sink_sequence_01 |
| Distant Blast 17.wav | Lukas Tvrdon - Distant Blast | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_small_02, fire_medium_03, sink_explosion_02, sink_sequence_01 |
| Distant Blast 26.wav | Lukas Tvrdon - Distant Blast | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_medium_01, sink_sequence_02 |
| Distant Blast 38.wav | Lukas Tvrdon - Distant Blast | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_02, sink_explosion_03, sink_sequence_02 |
| OldRadioTuningStaticNoise_001.wav | MatiasMacSD - NOISE | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | jamming_01, jamming_02 |
| Glacial Lake - Large Size Rock Splashes - 5 Meters. Water,Splash,Large,Rock,Impact,Various_06.wav | Mattia Cellotto - Rocks Momentum | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | net_catch_01, mine_blast_01, net_catch_02, mine_blast_02, miss_01, miss_02, miss_03, miss_04 |
| Bouncing Metal Rattle Scrap Debris_UC 06.wav | Mechanical Wave - Undoing-Computer | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_02 |
| Crush Rattle Metal Scrap Debris_UC 04.wav | Mechanical Wave - Undoing-Computer | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_03 |
| WAVES - Beach Medium Waves Near.wav | Nikkö Barrera-Amaya - Colombia, Caribbean Coast | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | reef_surf_loop |
| Explosion 8.wav | Olivier Girardot - Guns & Explosions | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hit_03 |
| Electric power surge protector turned on with beep and loud relay clicks, pause, relay click with buzz2.wav | Omar Alvarado - Household, kitchen and hotel sounds | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_searchlight_01, jamming_01, jamming_02 |
| chaffee_m24_t7_var_sfx_ext_hydraulic_traverse_XY_RSM191.wav | Pole Position - Chaffee M24 Light Tank | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | battery_alarm_01, battery_traverse_01, battery_alarm_02, battery_traverse_02 |
| narrowboat_t23_var_sfx_horn_various_XY_RSM191.wav | Pole Position - Narrowboat Gardner 4LW 1960 | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_fireboats_01 |
| Sherman_M4A1_t11_foley_siren_long_CMC6.wav | Pole Position - Sherman M4A1 Medium Tank | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | battery_alarm_01, battery_alarm_02 |
| Burning_House_t2_Fire_high_intensity_with_sizzling_and_some_debris_RE50_1.wav | Pole Position - The Burning House Library | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_star_shell_01, victory_star_shell_02, fire_loop_large, fire_loop_small |
| warfare_t1b_cannon_firing_forest_distant_MKH8060_2.wav | Pole Position - The Warfare Library | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_large_01, battery_fire_01, battery_fire_02 |
| tugboat_t1_onbrd_slow_drive_slight_acceleraton_engine_room_XY_DPA4021.wav | Pole Position - Tugboat Deutz VM 145 | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | engine_hum_loop |
| tugboat_t30_var_sfx_moisture_drain_air_release_steady_various_mix_RSM191.wav | Pole Position - Tugboat Deutz VM 145 | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | torpedo_launch_01, torpedo_launch_02, sink_steam_02 |
| M1919A4_Browning_Machine_Gun_.30cal_on_turret_300m_in_front_blanks_Triple_shots_x_2.wav | Pole Position Production - M1919A4 Browning Machine Gun .30cal on turret | Sonniss GDC 2016 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | fire_aa_01, fire_aa_02, fire_aa_03 |
| Metal Moans 04.wav | RDGSFX008 - The Metal Shelf | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hull_creak_04, sink_groan_03 |
| water_lapping_sea_waves_sandy_beach_5_meters_01.wav | RedSonic - Water on Rocks | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hull_lapping_loop |
| Levers_Sliders_233.wav | SoundBits - Electric Typewriters | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | rotate_01, rotate_02 |
| Typewriter_02.wav | SoundFxwizard - Textrobot | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | log_tick_01, log_tick_02, log_tick_03 |
| animals cormorants nest loud seagulls mono DPA4061.wav | SoundHolder -  Cormorants | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_gulls_01, victory_gulls_02 |
| ambient Norway Nyksund shore waves hitting rocks close perspective stereo ORTF 8040.wav | Soundholder - Harbours Of Norway | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | surf_rocks_loop |
| Elemental - Water Bubbles Big_4.wav | SoundMorph - ELEMENTAL | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | torpedo_launch_01, torpedo_launch_02, net_catch_01, net_catch_02, hulk_down_01, hulk_down_02, sonar_ping_01, sonar_ping_02, sink_bubbles_01 |
| Chain Movement_On Metal_Variety_Fienup_001.wav | Soundopolis - Heavy Metal! | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | net_catch_01, net_catch_02, pickup_01, pickup_02 |
| Metal Scrape Squeak_Long_NT4_Fienup_003.wav | Soundopolis - Heavy Metal! | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | net_catch_01, net_catch_02, sink_groan_02 |
| Rain_Heavy_Fienup_005.wav | Soundopolis - Natures Fury_Rain_01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_storm_loop, victory_fireboats_01 |
| Rain_Medium_Fienup_008.wav | Soundopolis - Natures Fury_Rain_01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_rain_loop |
| Rain_Splatty_Heavy_Fienup_002.wav | Soundopolis - Natures Fury_Rain_01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | mine_blast_01, mine_blast_02, ground_hit_01, ground_hit_02, ground_hit_03, miss_01, miss_02, miss_03, miss_04 |
| Thunder_Boom_Fienup_005.wav | Soundopolis - Natures Fury_Thunder | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | thunder_01 |
| Thunder_Crack_Fienup_016.wav | Soundopolis - Natures Fury_Thunder | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | thunder_02 |
| Wind_Heavy_Fienup_001.wav | Soundopolis - Natures Fury_Wind_01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_storm_loop, wind_gust_03 |
| Underwater_Bubbles_Deep_Fienup_016.wav | Soundopolis - Underwater | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_bubbles_02 |
| Underwater_Bubbles_Fienup_026.wav | Soundopolis - Underwater | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | torpedo_run_01, torpedo_run_02, sink_gurgle_02, button_click_02 |
| Splash_Dive_Fienup_002.wav | Soundopolis - Water 01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | torpedo_launch_01, torpedo_launch_02, plane_crash_01, plane_crash_02, hulk_down_01, hulk_down_02, miss_01, miss_02, miss_03, miss_04, drop_01, drop_02 |
| Lake_Huron_Mackinaw_Evening_Fienup_002.wav | Soundopolis - Water Ambiences 01 | Sonniss GDC 2015 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_calm_loop |
| cave_drips_05_30_loop.wav | Soundrangers - Hydrology Bubbles and Splashes | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | pickup_01, pickup_02 |
| water_bubble_19.wav | Soundrangers - Hydrology Bubbles and Splashes | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_gurgle_01 |
| lake_waves_lapping_gentle_02_60_loop.wav | Soundrangers - Hydrology Streams, Rivers And Lakes | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_calm_loop |
| explosion_underwater_blast_04.wav | Soundrangers - Hydrology Underwater | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | net_catch_01, mine_blast_01, net_catch_02, mine_blast_02, miss_01, miss_02, miss_03, miss_04 |
| torpedo_by_02.wav | Soundrangers - Hydrology Underwater | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | shell_rush_incoming_01, shell_rush_incoming_02, torpedo_run_01, torpedo_run_02 |
| wind_desert_01_60_loop.wav | Soundrangers - Wind | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_rain_loop |
| thunder_clap_04.wav | Soundrangers – Thunder | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | thunder_04 |
| thunder_strike_03.wav | Soundrangers – Thunder | Sonniss GDC 2018 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | thunder_03 |
| Part_of_fireworks.wav | stephan | Wikimedia Commons | Public domain | [commons.wikimedia.org](https://commons.wikimedia.org/wiki/File:Part_of_fireworks.ogg) | victory_firework_burst_01, victory_firework_burst_02, victory_firework_burst_03 |
| 205300 - Crazy Harbor Seagulls - Loop.wav | The Sound Pack Tree - Sonic Seaside | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | gulls_loop, victory_gulls_01, victory_gulls_02 |
| 209300 - Distant Ocean Waves - Loop.wav | The Sound Pack Tree - Sonic Seaside | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_clear_loop, sea_rain_loop, reef_surf_loop |
| 166000 - Steam Blasts.wav | The Sound Pack Tree - Trains | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sink_steam_01, sink_sequence_01, sink_sequence_02 |
| DA 03 Dock Ambience_09_ Boat, Berth, Creak, Port_T09.wav | West Wolf - Dock Ambiences and SFX | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | hull_lapping_loop |
| SNW_45_Sea Waves_Middle Distance_Beach_Rough_Winter_North Black Sea_Bulgaria.wav | West Wolf - Seaside Nature And Waves | Sonniss GDC 2019 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | sea_overcast_loop |
| W 04 Water_19_Splashing, Sailing, Ship_T03.wav | West Wolf - WATER | Sonniss GDC 2017 bundle | Sonniss GDC bundle licence | [sonniss.com/gameaudiogdc](https://sonniss.com/gameaudiogdc) | victory_fireboats_01 |

- **Synthesised sounds** (ours, generated by `tools/audio-process.py`, no third-party material): telegraph ring (bells in `ui/ready_telegraph_01`), buoy bells (`world/buoy_bell_*`), the low roar of the ship fires (`battle/fire_loop_*`),
  the whistle, hiss, crackle, cloth and wing slaps, water spray, arc-lamp hum and aero engines in the victory effects
  (`world/victory_*`),
  buzzer (`ui/invalid_01`), foghorn (`island/foghorn_*`), the shell-rush noise layer (`battle/shell_rush_*`) and the click layer of
  `ui/button_click_*`.

## Fonts

- Entries follow the format: font, author, source, licence, link.
- **Poppins** (UI text), Indian Type Foundry, shipped with the s&box engine and referenced by name (not copied into this repository):
  [Google Fonts](https://fonts.google.com/specimen/Poppins), SIL Open Font License 1.1.
- **Roboto Mono** (coordinates, shot log), Christian Robertson / Google, shipped with the s&box engine and referenced by name:
  [Google Fonts](https://fonts.google.com/specimen/Roboto+Mono), Apache License 2.0.
