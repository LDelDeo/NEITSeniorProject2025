# Clocked In: PostNEITRemastered changes

Everything on the `PostNEITRemastered` branch since `main`, what still needs testing, and ideas for
making the game more fun. Details on co-op setup and per-phase test steps are in `MULTIPLAYER.md`.

Nothing in this branch has been run in the Unity editor by Claude. It was checked by compiling the
scripts against stand-in Unity libraries, so the test list below is the real check.

---

## 1. Everything completed

### Cleanup, bug fixes and performance (before co-op)

- Steam achievements: one safe unlock that skips when Steam isn't running. Fixes errors without
  Steam (stuck roulette, parked car crime not clearing) and stat spam at level 15 / 1M credits.
- Player could respawn several times when hit during the death fade.
- Stim heal could overheal if you died mid-heal; Q in the car (siren) also fired the stim.
- Big XP rewards levelled you up using the old (cheaper) XP requirement.
- Pausing over a crime screen, minigame or medical bill re-enabled the player.
- Slots: winnings weren't saved, the credits display froze, and a spin with too few credits locked
  the Spin button.
- Blackjack: spamming Hit could pay out twice; blackjack vs dealer blackjack now pushes; the hidden
  card no longer duplicates.
- Ride the Bus no longer gives 1000 free credits to new saves.
- Bomb plant: a second bomb auto-completed after defusing the first; the explosion sound was cut off.
- Enemy bullets and boulders that missed were never cleaned up.
- Knockback can't push enemies through walls.
- Melee and the reticle no longer hit your own cop car.
- Goblin handcuff tag fix; NPCs could "die" repeatedly; crashed NPC cars are replaced.
- Grass culling never turned culled grass back on.
- Sprint sway on the gun dropping out mid-sprint ("sliding" bug).
- Performance: minimap camera at 30 fps without shadows, street lights only near the camera at
  night, small props don't cast shadows, NPC animators skip work off-screen, HUD text only rebuilds
  on change, options menu no longer reads the save every frame.
- Lighter URP settings for PC (own commit, easy to revert): fewer shadow cascades, SSAO half res, etc.
- NPC traffic cars no longer spawn on top of each other.

**Volume sliders (fixed, `GameAudio.cs`)**
- The Audio slider is now a true master volume: it scales every sound in the game (enemies, casino,
  shops, UI, cars, ambience, teammates, music) instead of only a handful of hand-picked sounds.
- Gun and shield sounds no longer use a different curve from the rest; both sliders use one curve.
- City music fades between districts again (the options menu was forcing the volume every frame),
  and the saved volumes apply from the start instead of only after opening Options.
- Shop music (camo shop, upgrade store) follows the Music slider.
- New Game no longer resets your settings (volume, sensitivity, fullscreen, co-op name and look).

**Menus and shops**
- Play screen: New Game, Continue and Co-op sit closer together and a little lower.
- Garage colours: a Colors/Cars button by the title swaps the car list for a scrolling colour list
  in the same style (like the camo shop). Buy a colour once ($200 plain, $500 wrap), then Select it
  for any of your cars; hover to preview; Factory puts the original paint back. Colours already on a
  car from the old paint shop count as bought.
- Upgrade screen: title and upgrade rows moved down so nothing overlaps.
- MY OFFICER (character creator) redone like the shops: SKIN / SHIRT / PANTS tabs at the top, a
  named colour list with Select buttons (all free), and a live turning 3D preview of your officer.
- Smaller, cleaner nameplates: name with a small grey level tag, thin health bar, money only within
  25 m, smaller BOUNTY label; teammates' car tags smaller too.

**Every cop for themselves**
- Crime cash on the ground: online, your cut of a crime drops at the scene as a spinning green "$"
  with your name and amount. Whoever walks over it first gets it (yours or a teammate's). Toasts say
  who stole whose cut. Piles stay until taken; late joiners see them too (`CashBags`).
- Coin flips: pause, press Flip next to a teammate in the room panel, pick an amount (only what both
  of you have). They press Y/N within 15 s; the host flips; the loser pays the winner (`CoinFlip`).
- Text chat: T or Enter to type, Enter to send, Esc to cancel. Bottom-left, sender's colour, fades
  after 12 s. Your officer ignores keys while you type (`ChatBox`).

**Crime payouts in ranges**: credits are rolled per crime instead of fixed (Tier 1 $20-35, Tier 2
$80-120, Tier 3 $600-900; editable as min/max on CrimeCompletion). XP stays fixed (100 / 250 / 600).

**Performance (city)**
- GPU occlusion culling on (things behind buildings aren't drawn) and tiny far-away meshes skipped
  (under 1% of the screen) in the PC render settings.
- Draw distance 450 m instead of 1000 m, with light linear fog (260-440 m) so the edge fades
  (`CityPerformance`, sets itself up in MainScene).
- Looping smoke/steam effects capped at 200 particles and paused while off screen.
- Editor tool: Tools > Clocked In > Merge Sidewalks and Fences combines ~3,000 sidewalk/fence pieces
  into a few big meshes per 100 m (colliders untouched; Unmerge undoes it). Run it once and save.
- City name banner shows at most once every 30 s per city (no replays on a border); the ambience
  no longer restarts when crossing back and forth.

- Big map (Tab): each teammate's name is written above their arrow, in their colour.

**Settings screen (Options > More, main menu and pause menu)**
- Five tabs, everything saves on change and survives New Game (`GameSettings`, `SettingsScreen`):
  - Display: window mode (fullscreen / borderless / windowed), resolution, V-Sync, max frame rate,
    field of view (60-100), brightness, FPS counter on/off.
  - Graphics: quality preset (Low / Medium / High / Ultra / Custom), render resolution, anti-aliasing
    (FXAA, SMAA, MSAA 2x/4x), shadow quality and distance, draw distance (250-1000 m, fog follows),
    texture quality, anisotropic filtering, post-processing, motion blur.
  - Audio: master and music (same sliders as the Options panel), mute when the game is in the background.
  - Controls: mouse sensitivity, invert Y, camera shake, head bob.
  - Gameplay: crosshair on/off and size, teammate name tags, text chat on/off.
- Reset Tab, Back, and Escape to return. The old fullscreen toggle and the new window mode stay in step.

**Fixes after the settings screen**
- Big map was all grey: the map camera sits ~800 m up, past where the city fog is solid. Fog now
  only applies to the cameras you look through (`CityPerformance`).
  The first fix only switched the fog setting per camera, which wasn't enough (map still grey); the
  fog shader switch is now flipped per camera as well. The real cause: the big map is its own perspective camera
  (MapCamera, ~800 m up), which the 450 m draw-distance limit cut off entirely. Map cameras are now
  left out of the draw distance, fog and camera settings.
- Main menu version text: v2.0.0 BETA.
- Car paint list: a draggable scroll bar down its right edge (the mouse wheel scrolls it too); the
  Colors/Cars toggle moved 45 px right.
- Teammate shield stretched 35% taller (same width).
- Font: every text that used LiberationSans SDF (menus, HUD, crime screens, co-op menus, nameplates,
  the TMP default) now uses Policemen SDF. Policemen has no `$ - % / ( ) < >` and similar, so it falls
  back to LiberationSans for just those characters.

**Living city (respawns out of sight)**
- Pedestrians that die come back 30 s later at their start or one of their waypoints, walking their
  usual route (`NPCRespawner`, sets itself up).
- Crashed traffic: the wreck stays until nobody's looking, then a replacement car appears on a free
  road spot out of sight.
- Nothing appears or vanishes where any player can see it or within 25 m of a player (`SpawnVisibility`:
  your camera, teammates' facing, buildings blocking the view).

### Online co-op (up to 4 players, room codes)

**Phase 1: lobby and players**
- Host a room or join with a code (Unity Lobby + Relay, no port forwarding).
- Networked police officer bodies with walk/run/idle animation, nameplates (level, name, health
  bar, money) and teammate arrows on the map.
- Game-styled co-op UI built in code; one-click setup tool (Clocked In > Multiplayer > Set Up Multiplayer).
- Many smoothness fixes: body size, grounding, no hovering, jitter or bobbing while standing,
  network smoothing reset after spawning or teleporting.

**Phase 2: combat**
- Teammates see your weapon (pistol or baton), shots (muzzle flash, sound) and baton swings.
- Friendly fire on, with per-player death, kill feed and respawn.
- Mouse is freed properly when paused or dead online (medical bill).

**Phase 3: shared crimes, plus single-player game changes**
- The host picks crimes; everyone gets the same crime in the same spot, late joiners included.
- The host runs the fighting enemies (street fighters, drug dealers, orcs); everyone else sees them
  follow along, and everyone's hits count. Enemies go after the nearest player on foot.
- Rogue cop rules: only players who helped (hit one of the crime's enemies) get paid when a crime is
  cleared; no message if you didn't help. Graffiti and parking are solo. Doing it wrong fails it
  for everyone. Killing a teammate steals 10% to 50% of their credits.
- Level shown on nameplates.
- Single player too: blackjack dealer always hits below 17; Ride the Bus payouts lowered
  (2x, 3x, 4.5x, 15x); new Max Health upgrade and upgrades scale up to level 10; tougher tier 3
  orcs with a 750-credit payday; car paint shop (20 colours + 10 animated wraps, 200 credits each).

**Phase 4: cars, shops and saves**
- Everyone sees everyone's cop car (model, paint, light bar), with the owner's name above it.
- Casino games, upgrade store and shops work online: they open on top of the city, you stay
  visible where you went in, and you're immune to damage while inside.
- Separate co-op save (`coop_save.json`): co-op progress carries over between co-op games and never
  touches the single-player save.

**Phase 5: polish**
- Join a game already in progress, or rejoin, with the room code.
- Room panel: hold P (or pause) to see the code and every player; host can kick.
- "The host ended the game" message; co-op progress saved on every way out.
- Teammates' hits on enemies show blood, play the hurt sound, and knock back the right way.
- Less network traffic for enemies standing still.

**Phase 6: extras**
- Bounty on the player with the most PvP kills (from 3 kills): red BOUNTY label over their head, their name at the
  top of everyone's screen. Killing them takes their whole balance and pays it x1.3 (3 kills), x1.4,
  x1.5... up to x2, with the game adding the extra.
- Character customiser (skin, shirt, pants), seen by everyone. On the co-op menu: MY OFFICER.
- Teammates' guns show their real camo.
- Teammates' riot shields show in front of them while up, with the open and close sounds.
- CO-OP moved onto the Play screen under New Game and Continue, sliding in with them.
- Easier-to-read font for the co-op UI.

**Playtest round (Dec 2026)**
- Map: teammate names smaller, teammate car icon and planted bomb icon upright; car name tags higher.
- HUD: chat lower, stim icon smaller, crimes list smaller and grouped by tier; stim flash no longer
  freezes on screen after opening the map; "Grab your credits" text fits inside its box.
- Pause menu: co-op room panel is a vertical column so it no longer overlaps the pause buttons.
- Co-op button slides in a little after the one above it.
- Upgrade screen layout: background and title up, rows down, credits and exit unchanged.
- Car paint shop: smaller text, plain colours above textured ones (same order as gun camos).
- Mouse wheel and scroll bar on the camo and car shop lists, and on any scroll view.
- Seamless engine loop; cash pickup sound; cash bags sit on the real ground.
- Tyre tracks under the rear tyres.
- Crashed cars only vanish once nobody can see them (a wreck used to count its own body as
  "blocking the view" and disappeared in front of you).
- Online, the city's sounds pause while you're in a casino game or shop, so blackjack card sounds
  and upgrade button sounds are no longer drowned out of the voice limit.
- Player model parts no longer static (top of the gun left at spawn).
- Bomb win screen can't get stuck; tier 2 enemies tougher; head bob keeps going over curbs.
- Co-op spawns: host at the station, each other player in their own town on a clear road.
- Baton camos: Pistol/Baton toggle in the camo shop, each camo bought separately per weapon,
  teammates see your baton camo.
- Teammate animation: walk and run clips match real speed, legs turn toward strafing while the
  chest keeps facing the aim.

**Feature round (Dec 2026)**
- Headshots: double gun damage, 1.5x baton. Hit marker is white on the body, yellow on the head,
  red on a kill, and pops in and fades.
- Slow motion for a moment when you take down the last enemy of a tier 2 or 3 crime (single player).
- THIS SHIFT card on the left of the pause menu: time on duty, crimes, arrests, kills, headshots,
  accuracy, credits and XP since you came in from the main menu, plus your rank and perks.
- Every button grows on hover and squashes on click.
- Ranks from your level: Officer, Detective (5, faster reloads), Sergeant (10, medical bills half
  price), Chief (15, better roulette and slots odds). A message pops up when you're promoted.
- City events every 6 to 9 minutes (first after 4 to 6): Crime Wave (crimes 2.5x faster), Double XP,
  Payday (+50% credits), Most Wanted (a tier 3 crime starts, tier 3 pays double). Banner when one
  starts and a countdown at the top. Online the host runs them. F6 starts one now (editor and
  development builds only).
- Pursuit (tier 2, level 4): a getaway car waits somewhere out of sight. Get within 45 m and it
  flees through the streets away from you, with two roadblocks going up ahead of it. Tail it in
  your car with the sirens on (within 14 m) or ram it to fill the BUSTED meter at the top of the
  screen; lose it (250 m away for 15 s, or 4 minutes) and it escapes. Pays 1.5x tier 2. Online the
  host drives it; everyone who chased it in their car gets paid.
- Police officers: one officer per tier, hired on their own POLICE OFFICERS screen (MANAGE SQUAD in
  the upgrade store). Tier I officer $1,500 (illegal parking, graffiti, 8 s on scene), Tier II
  $4,000 from level 3 (street fight, drug deal, vandalism, 15 s), Tier III $9,000 from level 6
  (armed robbery, bomb plant, 25 s). Each has its own duty switch. On duty they drive out to the
  nearest crime of their tier, clear it and pay you half. They leave it if you're within 25 m.
  Online only the host's officers work. Old saves keep what they paid for (each old officer
  becomes the next tier's).
- Tier 4 Casino Heist (level 10, rare): three waves of orcs around the casino (4, 6, then 8), the
  next storming in when the last falls. Pays 2.5x tier 3 XP and 2x credits.
- Testing keys (editor and development builds): F6 city event, F7 casino heist, F8 pursuit.
- Steam invites: while in a room your Steam status carries the room code, so friends can pick
  Join Game in their friends list, and INVITE STEAM FRIENDS in the room panel opens Steam's
  invite window. Accepting opens co-op and joins. Without Steam nothing changes.
- Races in the character customiser (new RACE tab): Human (balanced), Elf (-10% health, +10% speed,
  15% faster reloads), Orc (+30% health, -10% speed, +25% baton damage), Goblin (-25% health, +20%
  speed, better roulette and slots odds). Each race has its own skin tones: humans and elves share
  the usual tones, goblins get shades of green, orcs get green, red or dark purple. Shirt and pants
  are the officer uniform, so they're for humans only. Teammates see your race: the race model
  (the enemies' own elf and orc models; goblins are the elf painted green) copies the officer's
  animation every frame through humanoid retargeting, and your gun and baton follow its hand.
- Pursuit map icon is now normal size (it was inheriting the car model's scale), and the getaway
  car has a big red/blue flashing arrow bobbing above it that grows with distance so you can spot
  it from far away. The casino heist map marker got the same size fix.
- Hired officers now drive a real cop car (your car's standard model and paint) with the light bar
  flashing red and blue and the siren going, instead of a painted traffic car.
- New ACTIVE CRIMES card on the HUD (replaces the old crime list that ran off the screen): each crime
  gets a coloured tier badge (I green, II yellow, III orange, IV red), its name and a live distance.
  New crimes slide in with a flash, finished ones slide out, nearby ones (under 60 m) pulse, and
  crimes an officer is handling say "officer". It hides in menus, the map and the pause screen.
- Tier colours everywhere: I green, II yellow, III orange, IV red.
- New crimes (Pursuit, Casino Heist) show as flashing text on the map ("PURSUIT", "HEIST") instead
  of a borrowed icon, until they get their own icons.
- CAREER screen (button under your rank in the pause menu): level and XP bar, every rank with its
  perk (current one highlighted, locked ones show the level), every crime with the level it
  unlocks at and its tier, your active perks (ranks and race) and what the next levels bring.
- Loading screen rebuilt so it can't get stuck: it exists even if you start in a scene other than
  the main menu, sits above every other UI, shows a real progress bar, percentage and a random tip,
  refuses scenes that aren't in the build instead of hanging on black, unpauses time and audio
  when leaving a paused game, waits for the new scene's first frames before fading out, and a
  watchdog finishes or clears the load if anything goes wrong (60 s limit). The host starting an
  online game now shows it on every player's screen too.
- Fixed: the crime complete screen (XP, credits, level) stopped showing. Hiding the old crime list
  switched off its whole canvas, which is also where the complete screen goes. Now only the old
  list is hidden.
- C opens the CAREER screen in the city as a quick look, without pausing (the game keeps going;
  C or Escape closes it). The pause menu button still works.
- HUD restyled in the ACTIVE CRIMES card style: PROFILE card top left (level badge that pops on
  level up, rank, credits that count up, XP bar, TAB Map / C Career hints), VITALS bottom left
  (health bar that changes colour with a white trail for damage taken and a red flash and shake
  when hit, shield charges and cooldown, Q stim with its recharge), WEAPON bottom right (ammo that
  pops per shot and flashes when low, LETHAL / NON-LETHAL badge, reload hint). The original HUD
  scripts still run underneath; their old texts and icons are just made invisible.
- FPS counter back: it was on the same canvas as the old crime list, so it vanished with it. It's
  now a small chip next to PROFILE (green, yellow under 55, red under 30), still controlled by
  Settings > Show FPS Counter.
- Loading screen tip, progress bar and percent moved to the bottom left, clear of the artwork's
  "Loading..." text and animation at the bottom right.
- Elf, orc and goblin animations fixed (idle, walking, everything): their models rest with arms
  down, and humanoid retargeting needs a T-pose, so the limbs are straightened into one before
  the model's avatar is built.
- RACE STATS card in the customiser: a bar for health, speed, reload speed, baton damage and
  casino luck, with gains in green and losses in red. It shows your race against a human; point
  at another race to see what you'd gain and lose by switching. The customiser is wider for it.
- Shirt and pants for every race: on elves, orcs and goblins the colours go on the model's own top
  and trousers (picked by where each part sits on the body).
- Hired officers' cop car faces the way it drives and sits on the road (snapped to the ground as
  it goes).
- Pursuit getaway car could drop through the road while parked (only its marker and arrow were
  left on the street). It's now held on the road surface the whole time, parked or fleeing.
- Compass across the top of the screen: N/E/S/W and ticks scroll as you turn, every active crime
  sits on it as its tier badge with its name and distance; crimes behind you wait at the edge.
  The city event countdown, bounty banner, BUSTED meter and coin flip moved down to make room.
- Level-up popup removed. Instead "+250 XP", "+$120" and "LEVEL UP!" pop out of the PROFILE card
  whenever you earn something (crimes, officers), after the crime complete screen closes.
- Race models: they now take the melee orc's T-pose (the one enemy rig set up as a humanoid; same
  rig tool, same bone orientations) before their avatar is built, falling back to straightening
  the limbs if that doesn't fit. The console logs which was used, and which of the model's parts
  got the shirt and pants colours ("RaceBody ... clothes:").
- Main menu: the CO-OP button no longer flashes at its old spot before sliding in, and the three
  Play buttons cascade in one after another (each 0.12 s after the one above).
- Race clothes: small parts (eyes, teeth, buttons) are never coloured, so the orc's eyes stay as
  they are.
- CRIME STOPPED results are now a card in the HUD style (transparent rows like ACTIVE CRIMES):
  the crime and its tier badge, XP and credits counting up (online: "dropped at the scene: grab
  them!"), total credits, your level with the XP bar filling and rolling over with LEVEL UP!, and
  the "do it this way" hint when it was done wrong. Rows slide in one by one with the old screen's
  sounds. CONTINUE, Space or Enter closes it and hands the controls back.
- "E to Enter", "E to Play", "[E] to Shop", "[E] to Upgrade" and "Press [E] to Handcuff" now show
  as one HUD-style chip under the crosshair: a white E key and the action, popping in when it
  appears. Prompts floating over enemies in the world are left as they are.
- BUSTED meter: pushing or pinning the getaway car with your car now fills it steadily (full in
  3 s of contact); rams count from a lighter hit; tailing within 14 m fills it at half speed
  without sirens, full speed with them. (Since the getaway car is held on the road it's
  kinematic, so a push is one long contact, which the old code only counted once.)
- Pursuit arrow over twice the size, higher, glowing, and it grows more with distance (up to 5x)
  so it isn't dropped by the small-far-object culling. Falls back to a tinted standard material if
  the unlit shader isn't in the build.
- Crime stopped card sounds: win jingle on arrival (jackpot for tier 3 and 4, a dull tick if it was
  the wrong approach), a tick per row, XP sound plus rising ticks as XP counts up, rising ticks for
  credits then the cash register when they land (with a pop), the level-up sound when the bar rolls
  over, a click on CONTINUE. All set on the MultiplayerUIStyle asset (Crime stopped results) so they
  can be swapped.
- Race clothes: each part is now measured against the whole body (eyes and hair are often separate
  meshes, which were measured against themselves and got coloured). Head parts, small parts and
  shoes are left alone; upper body is the shirt, hips to ankles the pants.
- Upgrade store is now a skill tree: four branches (Firearm, Baton, Vitality, Ammo) grow up from
  your badge, one node per level (ammo nodes hold ten levels each and fill as you buy). Hover a
  node to see now / next / cost, click the glowing next node (or BUY, or Enter) to buy it, with a
  punch, a flash and a "-$cost" pop; too-poor clicks shake the node. Same costs, saves and stats as
  before (it buys through UpgradeManager); the old sliders are hidden underneath.
- Officers have their own NPC: a copy of the upgrade store desk is placed beside it (on whichever
  side is clear) with a uniformed officer behind it. E opens the POLICE OFFICERS screen on top of the
  city (works online too). The officers card is gone from the upgrade store.
- Officers are human and customisable: each tier has a named officer (Ofc. Reyes, Sgt. Walsh,
  Lt. Okafor) with their own skin, shirt and pants, picked on a turning 3D preview (or RANDOMIZE).
  When they reach a crime they step out of the car and stand by it in their chosen look.
- Co-op squad officers: only one officer per tier for the whole squad. Whoever buys it keeps it
  (it's in their save); teammates see "OWNED BY name" and can't buy that tier. The host runs every
  player's on-duty officers, and when one clears a crime the officer's pay (half the crime's reward)
  is split evenly between everyone in the session: 100 alone, 50 each for 2, 33 each for 3, 25 each
  for 4 (XP too).
- Teammates now see the squad officers: the host sends each squad car's position (10 times a
  second) and whether its officer is out, so everyone sees the car drive with lights and siren and
  the officer standing at the crime in their look. Late joiners catch up within 2 seconds.
- Camo shop: it's now obvious which weapon you're buying for. The title reads PISTOL CAMOS or
  BATON CAMOS (orange or blue), the button says SWITCH TO BATON / SWITCH TO PISTOL, the showcase
  swaps the spinning pistol for a baton (camos preview on it, Default shows it dark), and the
  purchase pop says "(baton)" or "(pistol)".
- Squad pings: middle-click marks what you're looking at for everyone: ENEMY (followed as it
  moves), the crime's name, SUSPECT CAR, VEHICLE, or LOOK HERE for a spot. Shows in your player
  colour with your name and the distance, pinned to the screen edge when off screen, for 8
  seconds, with a tick sound. One ping per player (a new one replaces your last). Works in single
  player too.
- Revives (online): when you'd die and a teammate is in the city and up, you go DOWN instead:
  red screen, no moving or shooting, 15 seconds to bleed out (hold Space to give up). Teammates
  see a pulsing "DOWNED: NAME" marker over you from anywhere; standing next to you and holding E
  for 3 seconds picks you up with 35% health (your bleed-out clock pauses while they hold). If
  nobody comes, it's the usual respawn and medical bill. Alone, dying is unchanged.
- Buildings vanishing (main menu and city): GPU occlusion culling is off again in the PC render
  settings. It hides whatever it thinks is behind something using the last frame's depth, and the
  extra cameras (character preview, officer preview, map) confuse it. Small-mesh culling stays on.
- Your race now shows on teammates' screens: the race was saved in the single-player save only, so
  co-op read "Human". It's shared like skin, shirt and pants now (pick it again once if needed).
- The character customiser opens on the RACE tab.
- Elf and goblin shirt and pants colours: the elf model's outfit is one material from shoulders
  to boots, so it could only be coloured all or nothing. Clothing is now sorted triangle by
  triangle (upper body = shirt, hips to ankles = pants, head and boots untouched) into its own
  parts. Needs Read/Write on the elf and orc model files (turned on in their import settings).
- Big-map names sit exactly centred over the arrow and read upright, facing the map camera.
- Shirt and pants for every race now come from the skeleton (feet, hips, neck): each clothing
  material is broken into its pieces, and a piece between the waist and neck is the shirt, between
  the ankles and waist the pants; head and shoes are left alone; a one-piece outfit (the elf's) is
  cut at the waist. Fixes the human's pants colour landing on the shoes and the bottom of the
  shirt (the officer's shirt and shoes share a material, his trousers are another one), and the
  elf/goblin shirt doing nothing. The Console prints "Officer clothes" and "RaceBody ... clothes"
  lines saying what went where.
- Car HUD in the HUD style: PROFILE stays up while driving; a CRUISER card (bottom right) with the
  speed counting smoothly, a speed bar and a SIREN ON/OFF badge that flashes red and blue; a
  DRIVING card (bottom left) with key chips for gas, steer, brake, lights/siren, get out, and the
  "get out to pause" note. The old car texts are hidden (they still update underneath).
- Big map in the HUD style: a CITY MAP card (top left) with the TAB key chip and a legend (you,
  teammates, tier I-IV crime colours) replaces the old "[Tab] to Minimize" text.
- Illegal parking: walk up and press E ("E WRITE TICKET" chip) instead of the ticket popping up
  as soon as you touch the car.
- Weapon sway stops while your controls are off (ticket, crime complete card, menus); it kept
  swaying with your last walking direction.
- Elves and goblins swapped perks: elves get the better casino odds, goblins the 15% faster
  reloads (health and speed unchanged).
- A teammate who gets revived no longer floats: getting up resets their body like a respawn does.
- Teammates' names on the big map are much smaller and sit just above their arrow.
- Pedestrians and traffic are shared online: the host runs them and sends where each one is ten
  times a second. Teammates' pedestrians follow (their own walking AI is off), their traffic is
  copies of the host's cars (same model and paint, solid, moved only by the host), and a
  pedestrian killed on any machine dies everywhere. Host respawns and replacement cars show up
  for everyone. NPC cars now get one paint for the whole car.
- Elf and goblin shirt and pants colours really work now: the elf's pants, jacket and head are
  separate meshes, and each one only keeps the bones that move it (the pants have no neck bone),
  so the skeleton lookup gave up and nothing was coloured. Parts missing a bone now take the
  hips, neck and feet from the whole model. Thin bands on those parts (wristbands, a badge) stay
  as they are. Elf boots are unchanged. Orc and skin tones untouched.
- The human officer's boots take the pants colour.
- One NPC for player upgrades: E at the upgrade store asks SKILL TREE or POLICE OFFICERS (BACK or
  ESC to leave). The separate officer desk next to it is gone.
- Text chat sits a bit higher on the screen.
- Big map: the legend box with the coloured diamonds is gone; the CITY MAP card only shows TAB to
  close the map.
- Headshots on the orcs (the city orcs that fight back): their rig has no humanoid avatar and the
  shot usually lands on the ragdoll's small head collider, so a headshot never counted. The head
  is now found by bone name, and hitting the head collider always counts.
- Crime complete card while driving: you stay in the car (the car lets go of the pedals and brakes
  gently to a stop while the card is up, and you drive on after CONTINUE). Getting into a car while the card is up
  is blocked; doing that used to leave you stuck in the car.
- Pause works in the car: Escape opens the pause menu while driving (the car lets go of the pedals
  until you resume). The pause menu lived on the on-foot HUD, which is switched off in the car, so
  a small helper now listens for Escape. The DRIVING card shows ESC Pause instead of "Get out of
  the car to pause".
- Hit markers: a small X at the crosshair (white body shot, yellow headshot, bigger red on a kill)
  with a short ARREST (baton takedown, handcuffs) or DOWN (gun) tag under it.
- Damage direction: a red arc at the screen edge points at whoever hit you (enemies, and a
  teammate's friendly fire), and keeps pointing there as you turn.
- Crime feed in the text chat, from POLICE DEPT: "Luke cleared an Armed Robbery +$700 +600 XP",
  botched crimes, and your officers' clears ("Officer Reyes cleared a Graffiti +$12 each"). Online
  everyone sees each line once; offline the lines show too (no typing offline).
- Hit-stop: a couple of frames' freeze on baton hits, headshots and takedowns (single player only).
  The existing shot shake stays.
- Slow motion for half a second on the arrest that ends a crime (handcuffs or baton), as well as
  the existing slow-mo on the last kill (single player only).
- Coins and XP orbs burst from the suspect and fly into the PROFILE card when you close the results
  card; the card bumps as they land (no coins online when the cash drops as a bag).
- Car: speed lines at the screen edges above about 28 mph; sparks, a thud and a camera knock on
  crashes; the screen edges flash red and blue while the siren is on. The car already widens its
  view with speed (CarCameraEffects), so that's left as it is.
- Sounds made in code: a deep tail under each gunshot, a cuff click on handcuffs, and an arrest
  chime that climbs in pitch for each arrest within 8 seconds of the last.
- Handcuff prompt: always the same E chip as "E to Enter" under the crosshair. The text only gets
  its words while you're next to the goblin, so the twice-a-second scan could miss it and the old
  text showed; the goblin now hands it to the HUD straight away.
- Car behind the crime complete card: it used to keep accelerating (switching the car script off
  left the last throttle on the wheels). Now the car stays on, lets go of the pedals and brakes
  gently to a stop while the card (or the pause menu) is up.
- Skill tree is cheaper: damage and health levels cost 50, 100, 175, 275, 400, 600, 850, 1,200,
  1,650, 2,250 (was 300 up to 8,550; a whole branch is 7,550 instead of about 28,500). Ammo is 50
  then 20 more per level (was 300 then 100 more).
- Camo shop back to the original: one camo for the pistol and the baton together, no Pistol/Baton
  button. The showcase shows the pistol with the baton under it, both in the camo you hover or
  pick. Separate baton camos bought before are no longer used.
- Race stats (health, speed, reload, baton damage, casino luck) only count in co-op. In single
  player every race plays like a human; the RACE STATS card says CO-OP ONLY.
- The HUD no longer fades when things are calm: the cards stay solid.
- Pursuit is now called Reckless Driving everywhere you read it (crime list, results card, chat
  feed, career screen, map label, messages). The car is a random traffic paint (the same on every
  screen online) and has the crimes' "!" under its red/blue arrow. Busted, it stops, smokes like
  crashed traffic, blows up (fireball, flash, the bomb's bang), goes dark, and the wreck goes once
  nobody's looking (a minute at most). It leaves the crimes list and meter straight away.
- Crime enemies (assault, drug deal, vandalism, armed robbery, bomb plant, graffiti) get a random
  shirt and pants colour each, the same on every screen online. Skin keeps its colour. The enemy
  models are now Read/Write so their clothes can be found, like the race models.
- Assault (melee elf) enemies have eyes: the model was exported without them, so two are added on
  the face in code and move with the head.
- Drug dealers only shoot when they can see you: with a wall or building in the way they walk
  closer instead. Their bullets stop at walls, buildings and cars, and look like thin glowing
  tracers instead of a big oval.
- Hit boxes fit the bodies: every pedestrian and crime enemy's body capsule (what shots, the
  baton and cars hit while it's alive) is measured from its skeleton when it spawns: soles to top
  of the head, as wide as the shoulders, centred on the body. Before, the melee elf and melee orc
  shared one capsule about 1.6 m wide, and pedestrians' sat about 25 cm to the side. The first of
  each kind logs its old and new size in the Console ("BodyFit ..."). The ragdoll limb colliders
  (only on after death) are unchanged. The baton is a little forgiving to make up for the slimmer
  boxes: a swing just beside the crosshair still lands.
- City look (first step toward a Schedule I style): a global post-processing volume made in code in
  MainScene (CityLook): neutral tonemapping, a bit more contrast and colour, slightly warm white
  balance, warm highlights and cool shadows, gentle bloom, a light vignette. Brightness and the
  Post-Processing setting still apply on top. CityLook.Enabled = false turns it off.
- Sky and sun (LightingManager, "Sky Look" on by default, untick to go back): the fog now takes the
  sky's colour through the day (blue by day, orange at dusk, deep blue at night) so the far edge
  melts into the sky instead of flat grey. Daytime ambient is a touch brighter and sky-tinted. The
  sun is warmer, orange near the horizon, and follows a tilted arc that peaks at 58 degrees instead
  of straight overhead, so buildings get longer shadows and more shape (Noon Sun Height slider).
  Cloudy and rainy weather ease in greyer fog, a dimmer sun and softer shadows. Screen-space AO a
  bit stronger and wider (0.6 intensity, 0.5 radius) for soft contact shadows.
- Palette pass (materials, no code): every city material that was a flat colour with 0.5
  smoothness is now matte (0.05) so nothing looks like plastic, and the loudest colours are muted
  onto one palette: roads (Materials/Black, which was pure black) are dark asphalt, parking lots a
  lighter asphalt, sidewalks warm concrete, Building / Building 1 / Building 2 terracotta, brick and
  mustard, pure whites are off-white (they blew out with bloom), the Rainbow and Morgan colours are
  softer versions of themselves, ground and tree greens are fresher. Picked without asking:
  StreetLight was magenta and is now dark green, Zone5 purple is now a soft lavender, Farms
  near-black purple is now barn brown. Each is one material file, so any single colour can be
  changed back in the Inspector.
- Ready for hills and ramps: traffic cars, the Reckless Driving car and the police squad cars now
  tilt with the road under them (flat roads behave exactly as before). Anything steeper than 35
  degrees is treated as a wall, not a slope. (Teammates online still see the Reckless Driving car
  level; it follows the height, it just doesn't pitch.)
- Tools > Clocked In > Elevation > Raise Hills Around the City (editor menu): raises rolling hills on
  the terrain outside the road network, fading in over 80 m so there's no cliff, and leaves
  anything standing on the terrain (buildings, farms, props) at its height. Saves a copy of the
  terrain first; Remove Hills puts it back. Run again for a different shape. Afterwards press Bake
  on the NavMesh object.
- Crime pacing (CrimeSpawner): crimes were piling up (a new small crime every 15 s, each tier on
  its own timer with no limit). Now: only so many crimes run at once (1 at levels 1-2, 2 from
  level 3, 3 from level 6; online +1 per extra player; +1 during a Crime Wave; max 5), at least
  25 s between new crimes (shorter with more players), and 15 s of calm after you finish one.
  Tier timers are 40 / 70 / 110 s with a little randomness, and a due crime waits for room
  instead of being skipped. Bigger crimes get first pick. The Most Wanted event still forces its
  crime. All numbers are on the Crime Spawner in MainScene.
- Districts, station and officers (the Schedule I style "something that grows"):
  - Districts (Districts.cs): you start with Hannara on your beat; crimes only spawn at spawn points
    in districts you've unlocked (each spawn point belongs to the district trigger it's in, or the
    nearest one). Order: Hannara, DelDedria, Morgatelis, Colezaria. Hannara and DelDedria only get
    Tier I-II crimes; Tier III needs Morgatelis or Colezaria. Reckless Driving needs DelDedria, the
    Casino Heist needs Morgatelis. Locked districts are still open to drive around.
  - Heat 0-100 per district (starts at 80): clearing a crime there cools it (-6 / -10 / -16 by tier,
    half if done the wrong way), a crime left sitting over 3 minutes warms it, and with no officer
    on duty there it creeps back up to 60 (1 a minute). Hotter districts get more of the crimes. At 0
    a district is Cleaned Up: one-time bonus ($400 / $800 / $1,500 / $2,500).
  - The next district opens by itself once the previous one is under 40 Heat and the station is
    the right level.
  - Station levels (Station.cs) 1-5: Rookie Office, Precinct ($600, player level 2), Division HQ
    ($2,000, level 4), Metro HQ ($6,000, level 6), City Command ($15,000, level 8). Officer slots
    1/2/3/4/6, opens districts 2-4, Metro HQ adds +20% pay for crimes you stop, City Command halves
    officers' time on scene.
  - PRECINCT screen (StationScreen.cs): a third card at the upgrade NPC next to Skill Tree and
    Police Officers: station level, perks, the upgrade button, and the four districts with Heat
    bars and what opens each one.
  - The "entering district" banner shows the district's Heat under its name (or "Not on your beat
    yet"); the map tints each district by Heat (grey when locked).
  - Officers: each officer is assigned to a district (arrows on their card) and only takes crimes
    there, now any tier up to their own (pay follows the crime's tier). They leave Tier III crimes in
    a district above 50 Heat to you. Hiring needs a free station slot. Wages each in-game day (5 min)
    for officers on duty: $40 / $90 / $180; if you can't pay, they go off duty.
  - Online: the host's districts and station are the squad's (NetworkPlayer.PrecinctState); each
    officer's district is shared with the squad. Anyone can upgrade the station (see below).
  - Old saves: districts your level already reached are opened and the station is set to match, so
    nobody loses crimes they had. A new career starts in Hannara.
- First 10 minutes and settings:
  - FIRST SHIFT briefing (FirstShift.cs): a small card on the right for new careers that walks
    through six steps and ticks each off when you actually do it: walk around, open the map, get to
    the crime, stop it, get in a car, visit the upgrade officer. Then a last tip about Heat and
    DelDedria. Old saves skip it; a new career sees it again.
  - Rebindable keys (GameInput.cs, Settings > Controls > KEY BINDINGS): click a key, press the new
    one (Esc cancels). A key already in use swaps over. Reset Tab puts the defaults back. The HUD key
    chips, the E prompt, "[R] to Reload" and the career screen follow the bindings. Arrow keys
    always move/drive too.
  - Controller support for playing (Xbox / PlayStation via the Input System): left stick move,
    right stick look, RT shoot / gas, LT aim / brake-reverse, A jump / handbrake, X interact, Y
    stim / siren, B reload, L3 sprint, R3 ping, LB/RB switch weapon, D-pad up career, D-pad down
    squad, View map, Menu pause, A to continue the crime card. Prompts switch to controller buttons
    when you use it. Menus still use the mouse (that's "Partial Controller Support" on Steam).
  - Steam review ask (ReviewPrompt.cs): once, on the crime card the first time you reach level 3, a
    LEAVE A REVIEW button that opens the review page in the Steam overlay. Never shown again.
  - Field of view was already in Settings > Display.
- Officer names: on the Police Officers screen, click the name above the 3D preview to rename
  your officer (up to 20 characters; empty puts the default back). The name shows on their card,
  in the "joined your squad" toast and in the chat when they clear a crime. Online, teammates see
  the names you gave your officers (NetworkPlayer.OfficerNames). Looks (skin, shirt, pants) work as
  before.
- District banner (DistrictBanner.cs): the "entering city" text is now a HUD-style card under the
  compass: district colour stripe, ENTERING over the name, and the district's Heat with a small
  bar on the right (or LOCKED / NOT ON YOUR BEAT, or CLEANED UP). It slides down and fades in, the
  stripe grows and the Heat bar fills, holds about 2.5 s, then slides up and fades out. Hidden
  behind the pause menu, the big map and the crime card. The old animated text is left empty.
- Shops overhaul (TechShop.cs): the camo shop ("ARMORY") and the garage ("GARAGE") share one
  code-built screen styled like the skill tree and the HUD. Header bar with gold credits (red
  "-$X" pop when you buy, shake when you can't afford it), a list of rows down the left that slide
  in one after another (colour stripe, name, status line, and a chip: price in gold or red, OWNED,
  EQUIPPED or LOCKED), and a details card bottom right with one big BUY / EQUIP button and, for
  special cars, a progress bar toward the unlock. The 3D showcase stays visible in the middle.
  Click a row (or Up/Down, W/S, stick) to show it on the showcase, click it again (or the button,
  Enter, pad A) to buy or equip it; buying equips it straight away. Hover previews without
  picking. Q/E or the shoulder buttons switch tabs, Esc or pad B leaves. The garage has CARS and
  PAINT tabs (paint has colour swatches; replaces CarPaintShop.cs, removed). Same save keys,
  prices, level/goal locks and Steam achievements as before; the scenes' old canvases are hidden.
- Pause menu overhaul (PauseScreen.cs): PAUSED with a gold stripe (subtitle says the city keeps
  running when online), then RESUME / SETTINGS / MAIN MENU (LEAVE ROOM online) / QUIT GAME as HUD
  rows that slide in one after another and nudge right with a coloured outline when picked.
  Quit asks once more ("CLICK AGAIN TO QUIT"). On the right an ON DUTY card: level and XP bar,
  credits, station, the district you're in with its Heat bar (or LOCKED / CLEANED UP), open
  crimes and hired officers. Up/Down + Enter, stick + A work. PauseMenu still does the pausing;
  the prefab's old menu is kept but invisible.
- Options: SETTINGS (pause) and Options (main menu) now go straight to the full settings screen.
  The old sliders panel is switched on invisibly underneath so the volume and sensitivity rows
  stay hooked to it (OptionsMenuManager.Init makes sure it's set up even if it was never shown).
- Main menu look (MainMenuStyle.cs): every menu button (the scene's and the co-op ones) becomes a
  dark HUD row with an orange stripe on the left that widens on hover. Positions, text, sounds and
  the slide-in animations are untouched. A YOUR SAVE card (level, credits, station) fades in at the
  top right when there's a game to continue.
- Parking ticket (TicketSkin.cs): a PARKING CITATION card in the HUD style with a ticket number,
  a random plate, the district you're in, the violation, the time and a fine, then a paper
  signature box (navy ink). CLEAR wipes it; SUBMIT TICKET only lights up once you've signed.
  WriteTicket still draws and completes the crime (it now draws on the card's box, UseDrawArea).
- Bomb wires (WireSkin.cs): a DEFUSE THE BOMB card with a blinking ARMED light, "CUT THE RED WIRE"
  in the wire's colour, and the bomb's box with three thick wires in a new order every time.
  Hovered wires thicken and glow; a cut wire snaps in two and the ends droop. Right wire: the card
  turns green (DEFUSED). Wrong wire: red screen flash and shake. Clicking presses WireCut's own
  wire buttons, so the outcome logic is unchanged.
- Death and hospital bill (DeathSkin.cs): while the screen fades to black, OFFICER DOWN in red
  with "Taking you to the hospital. Open crimes are cleared." and a thin bar that fills through
  the fade. Then a HOSPITAL BILL card: ambulance ride and treatment lines, the Sergeant discount
  when you have it, the TOTAL in gold, what you'll have left, and one PAY button (Enter / pad A
  works too, and it can't charge twice). PlayerHealth and MedicalBill still do the work; the
  prefab's bill is invisible and PAY calls MedicalBill.PayFee. MedicalBill.Fee exposes the price.
- Big map (MapOverlay.cs): while the big map is open, each district's name is written in big
  letters across its area with its Heat (or LOCKED / CLEANED UP) under it in the Heat colour
  (MapMarker layer, so only the map cameras see it; hidden on the minimap). Down the left, under
  the HUD's CITY MAP card, a DISTRICTS card: where you are, the four districts with their type, a Heat bar and status, and a key
  for the map tint colours (calm / busy / hot / not on your beat yet). Slides in with the map.
- Casino games (CasinoSkin.cs): Blackjack, Roulette, Slots and Ride the Bus share one look. A HUD
  header across the top with the game's name in its colour (green / red / gold / purple) and a
  one-line pitch, your credits in gold with a +$ / -$ pop whenever they change, a SESSION total
  (won or lost since you sat down) and an EXIT button (Esc too). Every text button becomes a flat
  dark HUD button with the game's colour stripe (red/hearts/diamonds bets get a red stripe,
  black/spades/clubs a white one), bet boxes become dark fields outlined in the game's colour, and
  the scenes' own credits counters and exit buttons are hidden. Rules, payouts, cards, the wheel
  and the reels are untouched. The header is 80 px tall at the top: anything the scenes had right
  at the top edge may need nudging down in the editor.
- Shops and casino in single player open on top of the city too, like online (no loading screen
  either way). Walking up to the camo shop, garage, upgrade store or a casino table loads it over
  the city; leaving drops you back where you were. The game saves first so the scene sees your
  latest credits, and reloads money, upgrades, camo and car on the way out. While one is open in
  single player the city waits: no new crimes, no Heat drift, and enemies ignore you. Turn it off
  with OnlineOverlay.SinglePlayerOverlays = false. (Tutorial is unchanged.)
- Anyone in the squad can upgrade the station online, not just the host. A teammate pays from
  their own credits (their own player level must meet the requirement) and the host's game raises
  the squad's station; everyone gets "NAME upgraded the station to Precinct!". If two people buy
  the same level at the same moment, the second is refunded with a message.
- Named, public or private co-op rooms: the ONLINE CO-OP screen is wider. Left: your name, a
  ROOM NAME (default "Name's patrol", remembered), a PUBLIC / PRIVATE switch (remembered), HOST A
  ROOM, and join with a code under it. Right: PUBLIC ROOMS, a list of open public rooms with space
  (name, players 2/4, JOIN), newest first, refreshing every 15 s or with REFRESH. Private rooms
  only work with the code, as before; public rooms work both ways (and still allow joining a game
  in progress). The room screen shows the room's name (and PUBLIC / PRIVATE for the host).
  Uses Multiplayer Services QuerySessionsAsync / JoinSessionByIdAsync.

### Playtest fixes (first shift, 2.0 test build)

Made in the cloud without Unity, so not compiled or run yet.

- Hitboxes: gun and baton hits on humans, elves, goblins and pedestrians now have to touch the
  body itself. The body capsule is still the first check, then the shot is tested against the
  skeleton as it's posed right now (a fat line along each limb and the spine, a ball for the
  head), so shots past the shoulder or between the legs miss, and headshots are judged by the
  head itself. Weapon rays also ignore trigger colliders (crime zones, the goblin's catch radius),
  which used to swallow shots because Physics "Queries Hit Triggers" is on. Orcs keep their own
  check. (BodyFit.Test, FPShooting.GunRaycast / MeleeRaycast)
- Hitboxes far from the body (the real cause): the melee elf and drug dealer models (and some
  pedestrians) carry an unused control rig next to the real skeleton ("QuickRigCharacter_Ctrl_Hips",
  listed first in the file), sitting metres away. BodyFit matched bones by name and fitted the hit
  capsule to that rig, so it ended up nowhere near the model. Bones now come from the skeleton
  the visible mesh is skinned to, and anything named "Ctrl" is skipped (also for headshots and
  the elf's eyes). The capsule is also moved onto the body a few times a second while the enemy is
  on screen, so it follows lunges and crouches. The first enemy of each kind logs "BodyFit ..." in
  the Console with the old and new capsule.
- District music hiccup: the four district ambiance loops and the rain were "Decompress On Load"
  with no preload, so the first time you entered a district the whole MP3 (up to 7 MB) was
  decoded on the main thread. They now stream and load in the background, like the music.
- Sounds: car crashes play the recorded crash (moved to Resources/SFX/CarCrash, same GUID, so the
  NPC cars keep it) over the old thud. Stopping a crime plays a "case closed" sting the moment
  it's over (a flat two-note drop for a wrong-force stop), before the results card's jingle. The
  results and button sounds preload so their first play isn't late.
- First-person pistol pointed back at the player: the pistol model inside the first-person gun is
  turned 180 degrees around its own centre (same spot on screen), in the player prefab, the
  PlayerStats copy and the reload animation's keys.
- First-shift briefing: bigger card with a gold outline that slides in and pulses for a few
  seconds on each new step, a big "NEW ORDERS" call-out across the screen with a chime, a TIP line
  under each step, and a new step 2 "Know your gear" (pistol vs baton, shield, reload, stim, and
  which force each tier wants). It ticks off once you've held both weapons (or after 30 s). A
  player partway through the old briefing lands one step earlier than before.
  The end of the briefing now has three steps instead of "Spend your pay": "Cool down the district"
  (what Heat is, what cools and warms it, the 60 drift with no officer, Hannara under 40 + station
  level 2 opens DelDedria, the Cleaned Up bonus; ticks off when you look at the map or after 40 s),
  "Upgrade your station" (PRECINCT: credits + player level, officer slots, next district; ticks off
  on the PRECINCT screen) and "Hire police officers" (tiers, their district, half pay, stops the Heat
  creeping up, daily wages; ticks off on the officers list).

---

### Black screen after changing the quality preset (v14 player report)

- Cause: below 100% render resolution, the game always switched URP to STP upscaling. The Low and
  Medium presets set 70% / 85%, and on some PCs STP leaves the screen black or frozen (Unity has
  several open STP + render scale bugs). Clicking > on "Custom" wraps to Low, so that one click did
  it, and because the setting is saved and applied before the first frame, every launch after was
  black too (the menu still worked underneath, hence the hover sounds).
- Below 100% the game now uses standard (linear) upscaling. STP is a new "Upscaler" row on the
  Graphics tab, off by default, never set by a preset, and only used when the GPU supports compute
  shaders. Players already stuck on v14 are fixed by updating: their saved Low/Medium settings
  now start with standard upscaling.
- Keep-or-revert: changing window mode, resolution, the preset, render resolution, upscaler,
  anti-aliasing, shadows, ambient occlusion or post-processing shows "Keep these settings?
  Reverting in 12s". Waiting, Escape or REVERT puts the old settings back. If the game freezes or
  is closed before KEEP (or Back), the next launch reverts the change by itself.
- Settings loader: a saved value that isn't a number or is outside its range now reads as the
  default, and if applying the saved settings throws at startup, the display and graphics
  settings fall back to defaults instead of stopping the game.
- New Steam launch option `-safe-graphics`: resets the display and graphics settings to defaults
  on that launch (remove it afterwards).

## 2. Still to test or check (needs Unity)

- Quality preset fix: on Custom press > (Low): the game stays visible and the keep-or-revert bar
  shows; let it count down and check it reverts; pick Low again and press KEEP. Set Upscaler to
  STP, close the game from Task Manager before pressing KEEP, relaunch: it should be back to
  Standard. Launch with `-safe-graphics` and check the Graphics tab is back to defaults.

0. **Playtest fixes**: the project compiles; shoot an elf, a human and a goblin enemy and a
   pedestrian just past the shoulder (miss), in the chest (hit) and in the head (yellow marker);
   baton still lands on a near-miss; walk into each district (no hitch); crash a car (crunch);
   stop a crime right and wrong (sting / drop); the pistol points away from you, also while
   reloading and sprinting; start a new career and watch the briefing card and
   call-outs.

Highest risk first.

0. **Newest**: co-op with two machines: your orc/elf/goblin shows on the other screen; pedestrians
   and traffic match on both screens and move smoothly (watch for cars stuttering or sliding, and
   pedestrians killed by either player); revived teammate stands on the ground; big-map names.
   **Then**: pings (middle-click on an enemy, crime, car and a wall; teammates see them and
   enemies are followed); revives with 2 players (go down, teammate holds E, get up with 35%;
   bleed out after 15 s; Space gives up; pausing while downed); buildings stay put in the menu
   and the city (if they still vanish, note where and whether a preview or map was open).
   **Before that**: the upgrade skill tree (nodes line up, hover/click/Enter buy, EXIT returns to the
   city, online too); E at the upgrade NPC shows SKILL TREE / POLICE OFFICERS and each one goes to
   the right screen; the POLICE OFFICERS screen (Escape closes
   it without the pause menu, look changes show on the preview); officers standing by their car at
   a crime; online: a teammate can't buy a tier you own, an officer's pay splits evenly, and
   teammates see the squad cars and officers. Camo shop: the baton in the showcase sits where the
   pistol was at a sensible size, and the title and switch button read clearly.
   **Latest**: pursuit car visible on the road; compass markers; XP/credit pops; race idle (check
   the console "RaceBody" lines if it's still off).
   **Races**: elf/orc/goblin idle and walk look right in the customiser and in co-op; shirt and
   pants colours land on the right parts of each race (if a colour lands on the wrong part, say
   which race). The RACE STATS card and hover comparison. Officer car orientation and height.
   **New HUD**: the three cards don't overlap the minimap, ACTIVE CRIMES or the city event banner;
   health, shields, stim, ammo and credits all follow the game; the crime complete screen shows
   again; C opens CAREER without pausing.
   **Newest screens**: the loading screen (every scene change, plus the host starting online),
   the CAREER screen from the pause menu (Escape closes it, not the pause menu), the level-up
   popup, the POLICE OFFICERS screen in the store, and the PURSUIT/HEIST map text size. Tier II and
   III officers clearing fights, robberies and bombs (enemies vanish with the crime).
   **Latest HUD fixes**: the ACTIVE CRIMES card sits nicely at top left without covering the
   minimap or money; the pursuit arrow looks right; the officer car's lights flash and its siren
   is not too loud.

1. **Shops and casino online** (Phase 4): each opens on top of the city and returns cleanly (HUD,
   map, controls, lights, cursor). Upgrades, money, car and camo bought there apply immediately.
2. **Shared enemies** (Phase 3): enemies move smoothly on the teammate's screen, attacks land on the
   right player, deaths and ragdolls show for everyone, crimes end for everyone.
3. **Crime payouts**: helpers paid, non-helpers silent, failed crimes fail for all, bomb pays fighters.
4. **Separate co-op save**: fresh start the first time, carries over, single player untouched.
5. **Teammate cars**: visible, solid, name tag, correct paint, no stray scripts on the copy (watch the
   Console for errors when a teammate joins).
6. **Character customiser**: shirt and pants split at the waist in the right place on the model.
7. **Co-op button on the Play screen**: position, slide-in animation, Back returns to the Play screen.
7b. **Bounty**: label, banner, tie-break, payout, streak reset on death.
7c. **Teammate shields**: shield shows in front of the officer (right size, facing forward, not
    inside the body), hides when lowered, in a car or dead; open and close sounds play.
8. **Join in progress / kick / host leaving** messages.
9. **Idle bobbing** on teammates (not yet confirmed fixed).
10. **Single-player regression pass**: new game, continue, every crime, casino, shops, upgrades,
    car paint, death and medical bill. A lot of shared code changed (e.g. every save call now goes
    through `GameSave`).
11. **4-player session**: frame rate and network with four players, crimes and cars at once.
11b. **Settings screen**: every row in each tab (window mode and resolution need a built game, not
    the editor), presets switch the graphics rows, Escape in the pause menu closes only the settings.
    Field of view on foot and in the car; brightness needs post-processing on.
11c. **Playtest round**: all of the above; especially wrecks vanishing only out of sight, the new co-op
    spawn spots, baton camo on teammates, strafing teammates' legs and chest, blackjack and
    upgrade sounds online.
11d. **Feature round**: headshot detection on each enemy type (yellow marker only on the head),
    slow motion returns to normal speed (also if you pause during it), the THIS SHIFT card doesn't
    cover the pause buttons, reload speed at Detective, the medical bill shows $75 at Sergeant,
    city events online (a teammate who joins mid-event sees the countdown).
11e. **New crimes and officers**: pursuit (car spawns on a road, flees, roadblocks block a road
    and don't trap traffic forever, meter fills, bust and escape both end cleanly, online
    teammates see the car move smoothly), casino heist (orcs stand on the navmesh around the
    casino, waves activate, online clients see later waves), officers' car follows the roads and
    the crime disappears for everyone, Steam invite between two Steam accounts (app 480 works).
11f. **Races**: each race model shows on a teammate and in the customiser preview, walks and runs
    properly (no twisted limbs), stands on the ground at the right height, skin tones colour the
    skin only, gun and baton sit in the hand, health and speed change in co-op (not in single player).
    If a model shows in a T-pose or twisted, the Console will say its bones couldn't be mapped.
12. **Known gaps**: late joiners spawn at the station rather than near the team; you can't ride in
    or drive a teammate's car; running over a teammate doesn't hurt them.

---

## 3. Ideas to make it super fun

Pinned
- **In-game achievements** (not Steam): a list in the career screen for things like reviving 10
  teammates, losing $10,000 at blackjack, pinging 100 things, paying 10 medical bills, hiring all
  three officers, maxing the skill tree, busting a getaway car, stopping the casino heist.

Co-op and rogue cop
- **Wanted level** on top of the bounty: police NPCs start shooting at the bounty holder.
- **Dirty cop jobs**: optional shady missions (take a bribe, let a dealer go, plant evidence) that
  pay more but raise your wanted level or cost XP.
- **Partner bonus**: crimes cleared within 20 m of a teammate pay +25%, so working together is
  worth it even with betrayal on the table.
- **Pursuits**: a getaway car crime where suspects drive off and you chase them, with sirens and
  roadblocks. The driving and the cop cars are already there.
- **Riding along**: a passenger seat, so one player drives and the other leans out and shoots.
- **Shared heists for the bad guys**: a tier 4 bank robbery where enemies come in waves, needing the
  whole team.

Progression and replay
- **Daily and weekly challenges** ("clear 3 drug deals without firing", "win 5 blackjack hands")
  with credit or cosmetic rewards.
- **Ranks**: Officer > Detective > Sergeant > Chief, each unlocking a car, a camo or a perk.
- **Perks**: small passive upgrades (faster reload, cheaper medical bills, better casino odds).
- **Police station hub**: a trophy wall, a garage to show off painted cars, a shooting range.

Moment-to-moment
- **Dispatch radio**: a voice or text line announcing crimes ("10-31 in progress on Main Street")
  with the distance shown.
- **Combo and style XP**: bonus for headshot-free arrests, no-damage clears, or clearing back to back.
- **Dynamic events**: city-wide blackout, orc invasion night, festival with more NPCs and pickpockets.
- **Hills and ramps** on some roads (the elevation idea, on hold) to make driving more exciting.
