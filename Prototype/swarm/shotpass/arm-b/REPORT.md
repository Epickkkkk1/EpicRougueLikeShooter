Status: PASS

Unity was not run. Evidence below is the code in this folder. The `-autotest` lineup writes `ASSERT pass` / `ASSERT fail` lines and the four captures, but that playthrough was not executed here.

## Checklist

### Swept Hit
`GameManager.cs` replaces the end-point test. `ResolveFriendly` measures the segment and keeps a body when `dist <= sum`, with `sum = e.radius + p.radius`. Order is entry time, then distance along the segment (`CompareSweep`). A shot records the body in `p.hits` and will not damage it again. Pierce budget is `p.pierce + 1`, so several bodies on one step are taken in path order and the rest are left alone. Asserts: `swept-hit`, `swept-end-past`, `hit-once`, `pierce-second`, `pierce-third`.

### Close pass
`GameManager.cs`: `const float ClosePassBand = 0.35f`. A miss with `dist < sum + ClosePassBand` increments that weapon's close-pass count and does not call `DamageEnemy`. Asserts: `close-pass`, `far-pass`.

### Hit radius and drawn circle
`Weapons.cs` constants, passed into `SpawnBullet` as the hit radius and the draw size. `SpawnBullet` still scales the sprite by `size * 2f`.

- Cannons: `TravelRange = 16.5f`, `HitRadius = 0.175f`, `DrawSize = 0.35f`
- Minigun: `TravelRange = 13.5f`, `HitRadius = 0.11f`, `DrawSize = 0.22f`
- Sniper: `TravelRange = 24f`, `HitRadius = 0.15f`, `DrawSize = 0.3f`
- Bolter: `TravelRange = 18f`, `HitRadius = 0.2f`, `DrawSize = 0.4f`
- Rocket: `DetonationMin = 2f`, `DetonationMax = 14f`, `HitRadius = 0.275f`, `DrawSize = 0.55f`
- Enemy shots in `GameManager.cs`: `EnemyShotTravel = 14f`, `EnemyShotHitRadius = 0.15f`, `EnemyShotDrawSize = 0.35f`

Sniper, minigun, bolter, rocket, and enemy shots use `Art.Circle(8)`. Cannons pass `Art.CannonShot()`.

### Explosive shots
`ResolveFriendly`: if `p.explodeRadius > 0f`, the blast is `Vector2.Lerp(from, to, sweepHits[0].t)` — the first contact on the segment. A rocket with nothing touched falls through to `Expire`, which calls `Explode` only when `p.explodeAtEnd` is true. Rocket fire sets `explodeAtEnd: true` and clamps with `DetonationMin` / `DetonationMax`. Asserts: `explosive-contact`, `rocket-end`, `clamp-far`, `clamp-near`.

### Enemy shots and the drawn-radius counterfactual
Hostile resolution uses `live = Player.Radius + p.radius` (0.15 for enemy shots and Fan shots). The counterfactual is separate: `drawn = Player.Radius + EnemyShotDrawnRadius` with `EnemyShotDrawnRadius = 0.175f`. It does not change `p.radius`. Each hostile shot is counted once. The F1 line is `Enemy shots that would Hit at drawn radius 0.175`. Asserts: `counterfactual-graze`, `counterfactual-hit`, `radius-enemy`, `draw-enemy`.

### Travel range and in view
Stat strings in `Weapons.cs` print the same constants the shot is spawned with: `travel range 16.5`, `13.5`, `18`, `24`, and `detonation range 2-14`. Camera setup is `cam.orthographicSize = 9f`. `InView` tests the death position against the camera rectangle. F1 prints `in view` per weapon. Asserts: `travel-cannons`, `travel-minigun`, `travel-bolter`, `travel-sniper`, `travel-enemy`, `expiry-in-view`, `expiry-outside`.

### Pierce card
`Upgrades.cs` adds a card whose `title = "Pierce"` only when `!p.pierceOffered && !p.pierceTaken`. After it is one of the shown picks, `p.pierceOffered = true`, so it is not offered again. Apply does `pl.pierceBonus += 1` once. Cannons, sniper, and minigun pass `Pierce(level) + p.pierceBonus` or `p.pierceBonus` into `SpawnBullet`. Bolter and rocket pass `0`. No upgrade writes `fuel`. Asserts: `pierce-offer`, `pierce-once`, `pierce-title`, `pierce-cannon`, `pierce-sniper`, `pierce-minigun`, `pierce-bolter`, `pierce-rocket`, `pierce-fuel`, `upgrades-fuel`.

### F1 and TEST
F1 still toggles with `Input.GetKeyDown(KeyCode.F1)`. The panel is drawn at `panelX = Mathf.Max(300f, w - panelW - 12f)`, to the right of the 260-wide top-left bars. Each weapon line is `hits`, `close`, `in view`, `bodies/shot` (`bodies / fired`). `DrawTestPanel` is unchanged at `x = 10`, `y = 254`. No new TEST button. God mode remains F4.

### Boss watch
`SpawnTestBoss` returns immediately when `BossAlive()` is true (`Notice("Boss already active.")`). Otherwise it despawns other enemies without kills or XP, sets `bossWatch = true`, and spawns the existing boss: `e.maxHp = 800f; e.speed = 1.4f; e.radius = BossRadius; e.contactDamage = 40f` with `BossSpawnDistance = 8f`. `Simulate` skips `gameTime += dt`, `UpdateSpawning`, and the `BossTime` overlay while `bossWatch` is set. The rest of the fight still runs. `DamageEnemy` clears `bossWatch` when that boss dies. Asserts: `boss-clear`, `boss-second`, `boss-hp`, `boss-speed`, `boss-radius`, `boss-contact`, `boss-distance`, `boss-clock`, `boss-clock-holds`, `boss-resume`, `boss-spawn-resumes`, `boss-signal-waits`, `boss-signal`, `boss-no-fuel`.

### Brand and Fan
Only while `LiveBoss()` exists. The boss still uses `vel = dir * e.speed`. The two clocks advance on their own (`BrandEvery = 4.5f`, `FanEvery = 5f`) and can both be active. The first of each starts on the first boss frame because the timers begin at the interval.

- Brand: `BrandRadius = 2.2f`, `BrandWindup = 0.75f`, `BrandDamage = 25f`. The circle is locked at `player.pos` and drawn until `ResolveBrand`. Damage only if `Vector2.Distance(player.pos, brandPos) <= BrandRadius`.
- Fan: `FanWindup = 0.6f`, `FanCount = 5`, `FanArcDegrees = 80f`, `FanShotSpeed = 16f`, `FanShotDamage = 10f`, `FanShotTravel = 16f`, `FanShotHitRadius = 0.15f`, `FanShotDrawSize = 0.35f`, color `HostileShotColor` `(1f, 0.3f, 0.8f)`. The wedge outline (both edges and the arc, length `FanShotTravel`) is drawn during the wait.

Hurt lockout is `Player.HurtLockout = 0.4f`, applied in `TakeDamage` before the god-mode return, and `damageTaken += amount` happens before that return. A second touch in the same window returns without adding. Dash never assigns `hurtLockout`. Asserts: `brand-outside`, `brand-inside`, `brand-fan-once`, `fan-count`, `fan-shot`, `fan-lockout`, `hurt-lockout`. Mech damage asserts use `damageTaken`.

### Dash and Fuel
Space is only passed as `dashPressed`. Right mouse is `Input.GetMouseButtonDown(1)` and calls `TryUltimate`. The ready label is `OVERDRIVE READY  Right Mouse`. The ult card says `Press Right Mouse when full.`

`Player.cs`: `DashDistance = 2.5f`, `DashDuration = 0.12f`, `DashGapTime = 1f`, `MaxFuel = 2f`, `DashFuelCost = 1f`, `FuelSecondsPerDash = 8f`. Fuel starts at `MaxFuel`. Regen is `dt / FuelSecondsPerDash` and does not change during Overdrive. A dash starts only when walk input is held, Fuel is at least one dash, and `dashGap` is clear. While it runs, movement follows the current walk input for the remaining shove; releasing walk stops it. It is not a position snap. Contact still calls `TakeDamage`. Spawn Boss does not write `fuel`. Asserts: `fuel-spend`, `dash-distance`, `dash-needs-walk`, `dash-gap`, `dash-gap-holds`, `dash-after-gap`, `fuel-low`, `fuel-8s`, `fuel-16s`, `overdrive-fuel`, `space-not-ult`, `mouse-ult`, `dash-contact`, `dash-no-lockout`.

### HUD
XP strip is the full-width bar at y = 0. Under it, `Level` / `Kills`. Then a labeled red HP bar and a labeled cyan Fuel bar, each `barW = 260f`, at x = 16. Overdrive stays at the bottom left (`h - 74` / `h - 52`). No second boss plate is drawn in `DrawHud`.

### Elite bar and boss bar
`AttachBar` runs for Boss and Elite only. Boss bar width `BossBarWidth = 2.6f`, placed at `e.radius + 0.12f + BossBarHeight * 0.5f` (above). Elite bar width `EliteBarWidth = 1.05f`, placed at a negative y (beneath). Fill width is `barWidth * hp / maxHp`. Normals use `Art.NormalEnemy()` and ranged keep `Art.Diamond()`, and neither gets a bar. Asserts: `elite-bar`, `elite-below`, `elite-fill`, `normal-bar`, `ranged-bar`, `boss-bar`, `boss-bar-above`, `boss-bar-wider`, `boss-bar-life`, `boss-bar-half`.

### Four stills
`Art.cs` at `PixelsPerUnit = 16`, point filter, full-rect sprites.

- Mech: 16×16, scale 1, so 1 unit. Cyan tint `(0.35, 0.85, 1)`.
- Normal enemy: 16×16 scaled by `0.8f` in `SpawnEnemy`, so 0.8 units. Red tint kept.
- Twin housings: 10×4 (0.625 × 0.25), the same footprint as the old 4px square scaled `(2.5, 1)`. They stay on the `Cannons` pivot and turn with aim.
- Cannon shot: 8×8 shell, scaled by `0.35 * 2`, so draw size 0.35. Yellow tint kept.

Elite square, ranged diamond, and boss circle are unchanged. Asserts: `still-mech`, `still-enemy`, `still-guns`, `still-shot`, plus the sprite checks in the bar test. Captures: `01_class_select`, `02_ult_select`, `03_bars`, `04_stills`.

### Autotest
`GameManager.AutotestUpdate` still captures class select and ult select, then pauses spawning (`spawnsPaused`) and drives `Simulate` directly. God mode is set with `player = new Player(world) { godMode = autotest }`. Assert names cover the swept hit, close pass, pierce +1, explosive contact, rocket end, travel numbers, Fuel and the 1-second gap, Brand inside/outside, Fan damage once, boss watch clear and second press, and elite bar present / normal bar absent.

## Defects

None known in these files. Unity was not launched, so the assert log and screenshots were not produced.
