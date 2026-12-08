# Online co-op, Phases 1 to 6: lobby, players, combat, shared crimes, cars, shops, polish and extras

Branch: `claude/project-thread-0e619c` (based on `PostNEITRemastered`). `main` and `PostNEITRemastered` are untouched.

## What Phase 1 does

- **Rooms with codes.** On the main menu, an **ONLINE CO-OP** button (bottom right) opens a panel. You type your name, then either **Host a Room** or type a code and **Join**. The host sees the room code (with a Copy button) and the list of officers in the room, and presses **Start Patrol** to take everyone into the city. Up to 4 players. It runs on Unity Relay, so nobody has to port-forward.
- **Players in the city.** Everyone spawns side by side outside the police station. You keep your normal first-person view and arms. Everyone else sees you as the police officer model, with idle, walk and run animations driven by how fast you move.
- **Nameplates.** Above each teammate: their name (in their colour), a health bar and their money.
- **Map.** Each teammate gets a coloured arrow on the minimap and the big map.
- **Leaving.** Pause > Main Menu leaves the room. If the host leaves, everyone else goes back to the menu with a message.
- **"The player" lookups.** Scripts that searched the scene for the player now ask `LocalPlayer`, which always means *your* rig and never a teammate. See the code notes below.

## Setup in the Unity editor (one time, about 10 minutes)

1. **Open the project** in Unity 6000.0.44f1 on this branch. Unity downloads two new packages: **Netcode for GameObjects 2.9.1** and **Multiplayer Services 2.2.1**.
   - If the Package Manager reports that a version can't be found, open *Window > Package Manager > Unity Registry*. Install the newest 2.x **Netcode for GameObjects** and the newest **Multiplayer Services** it offers.
2. **Link the project to Unity Cloud**, so Relay and Lobby work.
   - Open *Edit > Project Settings > Services*. Sign in, then link an existing cloud project or create one. The free tier is plenty for 4 players.
   - On [cloud.unity.com](https://cloud.unity.com), open that project and check that **Relay** and **Lobby** are turned on under Products. They're free up to generous limits.
3. **Run the setup tool:** *Clocked In > Multiplayer > Set Up Multiplayer*. It builds the following and shows a report when it's done:
   - Humanoid copies of `PoliceOfficer.fbx` and `HumanAnim.fbx`. The originals stay Generic, because NPCs use them.
   - The officer's Idle, Walk and Run animator.
   - The `NetworkPlayer` and `NetworkManager` prefabs in `Assets/Resources/Multiplayer`.

   If the report says Humanoid failed: select `Assets/Multiplayer/OfficerBody.fbx` (or `OfficerAnimations.fbx`), go to *Rig > Configure...*, fix any red bones, click Apply, then run the tool again.
4. **Check the body once.** Open `Assets/Resources/Multiplayer/NetworkPlayer.prefab`.
   - The officer should stand on the ground at the origin and face the blue (forward) arrow.
   - If it faces backwards, set the **Body** child's Y rotation to 180 and save.
5. **Commit** the generated files in `Assets/Multiplayer` and `Assets/Resources/Multiplayer`, plus the `.meta` files Unity created, so every build has them.

**After pulling the Phase 1 fixes, run the setup tool again.** It recolours the human models and rebuilds the officer prefab. The first time, Unity may spend a few minutes reimporting models because of the new skin-colour import fix.

### Tuning

- **Body size.** The body is sized at runtime to the player's 2 m capsule. That's about as tall as the city's human NPCs. To make it bigger or smaller, change **Height Multiplier** on the `NetworkPlayer` prefab (default 1.02).
- **Skin and clothes colours.** These come from the original Maya colours (`Assets/Editor/HumanMaterialColorFix.cs`). Human_02's skin uses the editable materials in `Humans/Materials`.
- **Co-op UI look.** `Assets/Resources/Multiplayer/MultiplayerUIStyle.asset` points at the main menu's button sprite and the `crimesyndicate` and `PoliceFont` fonts. Change it in the Inspector to restyle the menu, toasts and nameplates.

Nothing in the scenes needs wiring. The menu, nameplates and map arrows are built in code.

## Testing with one PC

You need two copies of the game running. Either:

- **Multiplayer Play Mode** (easiest). Install `com.unity.multiplayer.playmode` from the Package Manager. Open *Window > Multiplayer > Multiplayer Play Mode* and tick Player 2. Pressing Play starts both.
- **Or make a build** (File > Build And Run), and run it alongside the editor.

Each copy signs in as its own anonymous player, so two copies on one PC can join each other.

## Test checklist

- [ ] The main menu shows **ONLINE CO-OP** in the bottom right. It hides on the Options, Credits and Play screens.
- [ ] Host a room. A short room code appears, and **Copy** puts it on the clipboard.
- [ ] Second copy: type the code and Join. Both copies list 2 officers, with "(you)" and "host" marked.
- [ ] A wrong code shows an error under the Join button and nothing breaks. A 5th player can't get in.
- [ ] Host presses **Start Patrol**. Both copies load the city, side by side at the station.
- [ ] Each copy sees the other officer's body, not their own. Your own body only shows as a shadow.
- [ ] Walk, then sprint. The teammate goes idle, then walk, then run, and moves smoothly.
- [ ] The teammate's nameplate shows their name, a health bar and their money.
  - [ ] Get hurt: their health bar on the other screen drops.
  - [ ] Earn money: the amount updates.
- [ ] Both maps (minimap, and Tab for the big map) show a coloured arrow for the teammate that moves and turns with them.
- [ ] Get in your car. Your body disappears for the other player, but your map arrow keeps moving. Get out: the body is back.
- [ ] Die and respawn. The body snaps to the respawn point instead of sliding across the map.
- [ ] Walk into a casino, shop or upgrade trigger and press E. It shows "Not available in online co-op yet" and nothing loads.
- [ ] Pause: the game keeps running (online only) and you stay put, without sliding. Pause > Main Menu leaves the room.
- [ ] Host quits to the menu. The other copy returns to the menu with "Disconnected from the room".
- [ ] **Single-player still works exactly as before:** Continue and New Game, crimes, the car, the casino, shops and saving.

## Phase 2: combat

**What it adds**

- Teammates see the weapon you're holding (pistol or baton) in your avatar's right hand, and it swaps when you swap.
- Your shots play on everyone's screen, with an aiming pose, a recoil animation, the gunshot sound (3D, so you hear where it came from), a muzzle flash and bullet impacts. Baton swings play a swing animation.
- **Friendly fire.** The reticle turns red over a teammate. A pistol hit does 20 damage and a baton hit does 15, scaled by the shooter's damage upgrades and capped at 80 per hit. You get a hitmarker on a teammate hit.
- **Per-player death and respawn.** Each player dies and respawns on their own, using the normal death screen. Teammates see your death animation, and your body can't be hit while you're dead. Online, players respawn about 1.5 m apart so you don't spawn inside each other.
- A kill feed toast shows who died, and who got the kill if a teammate hit them in the last 5 seconds.

**After pulling, rerun the setup.** Choose *Clocked In > Multiplayer > Set Up Multiplayer* again. It rebuilds the player animator (adds an upper-body layer for aiming and swinging, and a death state) and puts the pistol and baton in the avatar's right hand.

**Tuning the grip.** If the gun or baton sits wrong in the hand, open the `NetworkPlayer` prefab and move or rotate `WeaponHold_Gun` and `WeaponHold_Baton` (under the RightHand bone). Rerunning the setup keeps your changes.

**Phase 2 test checklist**

1. Swap weapons and check that your teammate sees the gun or baton in your hand change.
2. Shoot at a wall. Your teammate should see the aim pose, hear the shot from your direction and see the impact.
3. Aim at a teammate. The reticle should turn red. Shoot them and check that their health drops by about 20 and you get a hitmarker.
4. Hit a teammate with the baton and check that it does about 15 damage.
5. Kill a teammate. They should get the death screen, everyone should see the death animation and a kill feed toast, and they should respawn and be shootable again.
6. Shoot at a dead teammate's body. Bullets should pass through.

## Phase 3: shared crimes

The host's game picks when and where crimes spawn, and every player gets the same crime at the same spot. Teammates' own crime spawners stay quiet.

- **Shared enemies.** The host runs the street fighters, drug dealers and orcs (their AI, health and attacks). Everyone else sees copies that follow the host's 10 times a second. Your hits on an enemy are sent to the host, so a teammate and you can wear down the same orc.
- **Enemies go after anyone.** An enemy chases the nearest player who is on foot and alive. If it hits a teammate, the teammate takes the damage on their own machine. Bullets and boulders also hit teammates.
- **Rogue cops: only helpers get paid.** When anyone clears a crime, it ends for everyone. The player who cleared it is paid as usual. Teammates are paid the same reward only if they helped, meaning they landed at least one hit on one of that crime's enemies (so for the bomb, everyone who fought the orcs is paid, not just whoever cut the wire). Everyone else gets nothing and sees no message; the crime just disappears for them. Parking and graffiti are solo: only whoever finished them is paid. Doing it wrong (like shooting a street fighter) fails it for the whole team.
- **Betrayal pays.** Killing a teammate takes a random 10% to 50% of their credits and gives it to you. The kill feed shows how much.
- **Engaging.** Walking into a crime sets its enemies off for everybody.
- **Crime levels.** The highest level in the room decides which crimes can spawn. A player below a crime's level (parking 1, graffiti 2, vandalism 3, street fight 4, drug deal 5, armed robbery 6, bomb 7) can still fight in it, but isn't paid and gets "You need level X to get paid for this crime".
- **Still per machine:** NPCs, traffic, and the tier 1 graffiti goblin you chase and cuff (it's the same crime for everyone, but each of you has your own goblin).

### Phase 3 test checklist (host + one teammate)

1. Wait for a crime on the host. The teammate should get the same one, at the same spot, with the spawn sound.
2. Have the teammate join after a crime already spawned. They should still get it.
3. Street fight: the teammate walks in first. The fighters should turn hostile on both screens and go for whoever is closer.
4. Both of you hit the same fighter with batons. It should go down after the combined hits, ragdoll on both screens, and the crime should end for both of you with the reward screen on both.
4b. Have only the host fight a street fight while the teammate stands back. When it's cleared, the crime should vanish for the teammate with no message and no credits.
4c. Kill your teammate. Their credits should drop by 10% to 50% and yours go up by the same amount, with the amount in the kill feed.
5. Shoot a street fighter. The crime should end as failed (no credits) for both of you.
6. Drug deal: the dealer's shots should be visible on both screens, and only hurt the player they hit.
7. Tier 3 (orcs): check the boulders, the damage (50 a hit) and that it takes a lot of shots. The reward should be 750 credits for each player who helped.
8. Leave and rejoin a room. Crimes from the old room shouldn't carry over.

## Phase 4: cars, shops and money

- **Shared cop cars.** Everyone sees everyone's car, parked or driving, with the right model, paint and light bar. A teammate's car is solid and has a name tag above it ("Luke's car"). You can only drive your own car. Online, each player gets one of four spots at the station: their car 7 m from the next one, and the player right by their own car (`CoopSpawns.cs`). To place the spots yourself, add empty GameObjects to MainScene named `CoopSpawn_1`-`CoopSpawn_4` (players) and `CoopCarSpawn_1`-`CoopCarSpawn_4` (cars, rotation used too).
- **Casino, upgrade store and shops work online.** They open on top of the city instead of loading a new scene, so you stay in the room. The city keeps going underneath. While you're inside, your character stays standing where you went in (at the table, the store counter...), still visible to everyone, but immune to all damage: teammates' shots, enemies and bombs. Enemies ignore you. When you leave, your money, XP, upgrades, car, paint and camo are picked up straight away.
- **A crime reward that comes in while you're in a shop** (a teammate cleared a crime you helped with) shows when you come out.
- **Separate co-op save.** Co-op has its own save (money, XP, level, upgrades, cars, paint, camos, stats), kept in `coop_save.json` in the game's data folder. It carries over from one co-op game to the next and never touches the single-player save, which works exactly as before (PlayerPrefs). A single-player New Game doesn't wipe it. Settings (volume, sensitivity, fullscreen, online name) are shared. All game code now saves through `GameSave` instead of PlayerPrefs.

### Phase 4 test checklist (host + one teammate)

1. Both of you start a room. Your two cars should be parked side by side, and each of you should see both, with the owner's name above the other one.
1b. First co-op game: you should start fresh (0 credits, level 1). Earn some credits, leave, and start another co-op game: they should still be there. Then play single player: your single-player money and level should be as they were.
2. Drive around. The teammate should see your car move smoothly, with the light bar when you press Q. Bump into their car: it should be solid.
3. Buy a different car and a paint job in the car shop (online). Back in the city, the teammate should see the new car and colour within a second or two.
4. Open each casino game, the upgrade store, the car shop and the camo shop while online. Each should open, work and return you to where you were, with the city as you left it (HUD, map, controls, lights).
5. Buy a max health or damage upgrade online. Back in the city it should apply right away (no restart).
6. While one of you is in a shop or casino game, the other should still see them standing where they went in. Shooting them should do nothing, and enemies should go for the other player only.
7. Have the host stay in a shop for a minute. Crimes and enemies should keep running for the teammate.

## Phase 5: polish

- **Join a game in progress, or rejoin.** The room stays open with the same code while you play. A friend (or someone who dropped) joins with the code and lands in the city at the station with their co-op save. They get the crimes already running, without the enemies that are already down, plus everyone's cars.
- **Room panel.** Hold **P** in the city (Tab is the map), or open the pause menu, to see the room code and every player's level, name, health and money, plus who is down or in a shop.
- **Kick.** While paused, the host has a Kick button next to each player. The kicked player goes back to the menu with "You were removed from the room by the host" and can rejoin with the code.
- **Host leaving.** When the host quits, everyone else gets "The host ended the game. Your co-op progress was saved." instead of a generic disconnect. Co-op progress is saved on every way out of a room (leaving, kicked, dropped).
- **Enemy hit feedback.** When a teammate hits an enemy, everyone sees the blood and hears the hurt sound, and the knockback pushes the enemy away from whoever hit it (it used to push away from the host).
- **Less network traffic.** Enemies that are standing still are only re-sent once a second instead of 10 times.

### Phase 5 test checklist (host + one teammate)

1. Host starts a game alone. The teammate then joins with the code mid-game. They should arrive in the city with the running crimes and the host's car visible.
2. Kill some enemies in a crime, then have the teammate leave and rejoin. The dead enemies shouldn't be standing there for them.
3. Hold P: the room panel should show the code and both players. Pause as host: Kick buttons appear. Kick the teammate: they get the message on the menu.
4. Host quits to the menu. The teammate should get "The host ended the game".
5. Teammate hits a street fighter with the baton: both screens show blood, and it's knocked back away from the teammate.

## Not in Phase 5 (on purpose)

These are the next phases:

- **Running people over** doesn't hurt teammates, and teammates can't ride in your car.
- Your saved single-player position and car spot aren't overwritten by co-op.
- **Polish** (Phase 5): players leaving and rejoining, lobby extras, performance with 4 players.

### Phase 3 extras (single-player game changes, moved up from Phase 6). Done:

- **Blackjack fix.** The dealer must keep hitting below 17. Right now they can stand on less than 17 when they're already ahead of the player.
- **Ride the Bus** pays out too much in the later stages, so lower those multipliers.
- **More player upgrades**, starting with max health, all able to keep scaling up.
- **Harder tier 3 crimes.** Enemies get more health and deal more damage, so you need upgrades to compete. Tier 3 also pays a lot more (a big payday).
- **Car paint in the car shop.** 200 credits per colour change. Many solid colours plus the animated gun-wrap ones.

### Phase 6: multiplayer extras (done)

- **Kills pay out.** Killing another player takes a random 10% to 50% of their credits.
- **Bounty.** Once someone has 3 PvP kills (teammates killed since they last died), the player with the most has a bounty: a big red BOUNTY over their head and "BOUNTY: name (kills, worth $...)" at the top of everyone's screen. On a tie, whoever reached that number first keeps it; passing them takes it over. Killing the bounty holder pays the killer the holder's balance x 1.3 (3 kills), 1.4 (4 kills), 1.5 (5)... capped at 2x, instead of the usual 10-50% steal. The holder loses their whole balance and the game adds the rest. Claiming a bounty doesn't count as a PvP kill, and any death resets your streak.
- **Character customiser.** On the co-op menu, MY OFFICER: skin tone, shirt colour and pants colour, seen by everyone. The uniform is one material on the model, so the game splits it at the waist the first time (needs Read/Write on `Assets/Multiplayer/OfficerBody.fbx`, now on; the setup tool keeps it on).
- **Weapon camos synced.** Teammates' guns show the camo they picked in the camo shop.
- **Teammates' shields.** While a teammate has their riot shield up, you see a copy of the same shield held in front of their officer and hear it open and close from where they are (`NetworkPlayer.Shield.cs`). Blocking itself still works on their own machine, so it stops your bullets exactly like it stops enemies'. The copy is sized and turned automatically from the first-person model; tweak `ShieldSide/ShieldUp/ShieldForward/ShieldTall` if it sits wrong.
- **Co-op on the Play screen.** CO-OP is now under New Game and Continue (same look, slides in with them), instead of a corner button on the main menu.
- **Readable co-op font.** The co-op UI (menus, room panel, nameplates, toasts) uses Liberation Sans instead of the Crime Syndicate font. Change `mainFont` in `Resources/Multiplayer/MultiplayerUIStyle` to try another.
- **Crime cash on the ground.** Online, a crime's credits drop at the scene as a spinning "$" with the owner's name; first to walk over it gets it (host decides, so it can't be taken twice). XP is still paid straight away. `CashBags.cs`, RPCs in `NetworkPlayer.Social.cs`.
- **Coin flips.** Pause > room panel > Flip next to a teammate > amount. Y/N to answer (15 s). Host flips, the loser's game pays the winner what it can. `CoinFlip.cs`.
- **Text chat.** T/Enter, Enter to send, Esc to cancel. Movement, shooting, car and E/Q/Tab/F3/P/Esc shortcuts are ignored while typing (`ChatBox.IsTyping` / `ChatBox.BlocksKeys`). `ChatBox.cs`.

## Code notes

All new code is in `Assets/Scripts/Multiplayer/`.

| File | What it does |
|---|---|
| `LocalPlayer.cs` | The single place to get your own rig: `LocalPlayer.Health`, `.Shooting`, `.Controller`, `.Car`, `.Data`, `.Stats`, `.Map`, `.GameObject`. The rig scripts register in `Awake`, so lookups are free. |
| `MultiplayerSession.cs` | Host, join and leave through the Multiplayer Services Sessions API (Lobby + Relay). Starts the game for everyone, detects disconnects, and blocks other scenes while online. |
| `MultiplayerMenu.cs` | The online panel on the main menu, built in code. |
| `NetworkPlayer.cs` | The networked body. The owner copies its first-person rig's position and syncs it with an owner-authority NetworkTransform. Name, health, money and in-car state are NetworkVariables. |
| `PlayerNameplate.cs` | The floating name, health bar and money. |
| `RemoteMapMarker.cs` | Teammate map arrows, which are tinted copies of your own marker. |
| `MultiplayerToast.cs`, `RuntimeUI.cs` | A small on-screen message, and helpers for building UI in code. |
| `CrimeNet.cs`, `CrimeInstance.cs` | Phase 3 shared crimes: ids, spawning the host's crimes on every machine, ending them for the team and sharing the reward. |
| `EnemySync.cs` | Phase 3 shared enemies: the host sends positions and animations; other machines' copies follow and forward their hits to the host. |
| `EnemyTargets.cs` | Which player an enemy goes after, and hurting a teammate on their own machine. |
| `NetworkPlayer.Car.cs`, `RemoteCar.cs` | Phase 4 shared cars: each player's car model, paint, lights and position, and the stripped-down copy other players see. |
| `../Generic/GameSave.cs` | The save used everywhere instead of PlayerPrefs: single player uses PlayerPrefs as before, co-op uses its own file. |
| `CoopRoster.cs` | Phase 5 room panel (hold P or pause): room code, players, host kick. |
| `OfficerLook.cs`, `NetworkPlayer.Look.cs` | Phase 6 customiser (skin, shirt, pants) and synced gun camos. |
| `OnlineOverlay.cs` | Phase 4: opens casino, upgrade and shop scenes on top of the city while online, and reloads the save when they close. |
| `NetworkPlayer.World.cs` | The Phase 3 network messages (crimes and enemies). |
| `Editor/MultiplayerSetup.cs` | The *Clocked In > Multiplayer > Set Up Multiplayer* tool. |

### How "find the player" was replaced

The first-person rig stays a normal local object in MainScene, and each machine has its own copy. Teammates are separate `NetworkPlayer` objects that are never tagged "Player" and have none of the rig's components.

- **Changed to use `LocalPlayer`:** the 16 scripts that searched the scene for the player:
  - all 5 enemies
  - bomb, wire and parked-car crimes
  - `FPShooting`, `FPController` and `WeaponSway`
  - options, `DestroyOnClick`, NPC cars and `SceneHelper`
- **Unchanged on purpose:** the ~15 trigger scripts that check `CompareTag("Player")`, such as crime zones, the car door, the casino and upgrades. They now only react to you, never to a teammate walking in.

Phase 3 will make enemies target the nearest player through `NetworkPlayer.All`.

### Single-player safety

Every online-only behaviour checks `MultiplayerSession.IsOnline`, which is false unless you're in a room. Single-player code paths are unchanged.
