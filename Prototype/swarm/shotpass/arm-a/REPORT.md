Status: PASS

Unity was not run. The notes below quote this folder only.

## Hits along the path

- `GameManager.cs` `UpdateProjectiles` builds the segment from the previous position to the new one, clamped by `distanceLeft`, then `ResolveDirect` / `ResolveHostile`.
- First body: `touched.Sort((a, b) => a.t.CompareTo(b.t))` and the explosive branch uses `touched[0]`.
- Same body twice: `p.hits.Contains(e)` plus `Listed(e)` in `ResolveDirect`.
- Direct-hit shots damage in that order. Pierce is the extra bodies: `if (--p.pierce < 0)` stops the shot, so several bodies on one step are allowed until pierce runs out.
- Close pass, no damage: `if (dist > sum && dist < sum + ClosePassExtra)` with `const float ClosePassExtra = 0.35f`.
- Hit radii in `Weapons.cs`: cannons `HitRadius = 0.175f`, minigun `0.11f`, sniper `0.15f`, bolter `0.2f`, rocket `0.275f`. Enemy shots: `EnemyShotHitRadius = 0.15f`.
- Draw sizes in `Weapons.cs`: cannons `DrawSize = 0.35f`, sniper `0.3f`, minigun `0.22f`, bolter `0.4f`, rocket `0.55f`. Enemy shots: `EnemyShotDrawSize = 0.35f`.
- Scale convention kept: `Art.MakeSprite(..., size * 2f)` in `SpawnBullet`. Cannon art is 8px so that scale still draws diameter = size. Other shots stay `Art.Circle(8)`.
- Explosive shots: `if (p.explodeRadius > 0f)` explodes at `from + (to - from) * touched[0].t`, then returns. A rocket with nothing touched falls through to `if (p.explodeAtEnd) Explode(p.pos, ...)`.
- Enemy shots use live radius `p.radius + Player.Radius` (`0.15`). The counterfactual uses `EnemyDrawnRadius = 0.175f` only to increment `enemyDrawnRadiusHits`, and does not write `p.radius`.

## Travel range

- `Weapons.cs`: cannons `TravelRange = 16.5f`, minigun `13.5f`, bolter `18f`, sniper `24f`. Rocket `DetonationMin = 2f`, `DetonationMax = 14f`, clamped in `Fire`. Enemy shots `EnemyShotTravel = 14f`.
- Stat strings print those constants: `Travel range {Num(TravelRange)}` and `Detonation range {Num(DetonationMin)}-{Num(DetonationMax)}`.
- An expiry is in view from `InCamera`: inside `cam.orthographicSize` (set to `9f` in `Awake`) by `cam.aspect`. `RecordExpiry` counts that per weapon. Camera rectangle, not a circle.

## Pierce card

- `Upgrades.cs`: offered only while `p.bonusPierce <= 0`, title `"Pierce"`, apply `pl => pl.bonusPierce += 1`. No upgrade writes `fuel`.
- Applied at spawn in `SpawnBullet`: `if (!hostile && weapon.HasValue && player.bonusPierce > 0 && IsDirectHit(weapon.Value)) pierce += player.bonusPierce`.
- `IsDirectHit` is cannons, minigun, and sniper. Bolter and rocket are not in that branch.

## F1 readout

- Toggle kept: `if (Input.GetKeyDown(KeyCode.F1)) showDebug = !showDebug`.
- Per owned weapon: `hits`, `close passes`, `in-view expiries`, `bodies per shot` (`bodies / fired`). Hits count shots that damaged at least one body (`source.connected`). Bodies per shot counts every body damaged.
- Counterfactual line: `Enemy shots that would Hit at drawn radius` plus `EnemyDrawnRadius`.
- Panel origin is `DebugPanelX = 292f` (bars occupy x 16–276). TEST panel stays `const float x = 10f` in `DrawTestPanel`.

## Boss watch

- `SpawnTestBoss`: if `BossAlive()` it returns. Otherwise `ClearEnemiesQuiet()`, `bossWatch = true`, then `SpawnEnemy(EnemyKind.Boss, PointAroundPlayer(BossSpawnDistance, BossRadius))` with `BossSpawnDistance = 8f`.
- Boss body, unchanged: `e.maxHp = 800f; e.speed = 1.4f; e.radius = BossRadius; e.contactDamage = 40f` and `BossRadius = 1.25f`. Boss HP is not multiplied by the time scale (`if (kind != EnemyKind.Boss)`).
- Clock: `if (!bossWatch) gameTime += dt` and `if (!bossWatch && gameTime >= BossTime)` for the Boss signal. Spawns: `if (!bossWatch && !holdSpawns) UpdateSpawning(dt)`. The fight still runs `Tick`, enemies, shots, gems, and fx.
- Boss death clears the watch: `if (e.kind == EnemyKind.Boss) bossWatch = false`.
- The boss still chases: non-ranged bodies, including the boss, use `vel = dir * e.speed`.

## Brand and Fan

- Only while `UpdateBossAttacks` has a living boss. Separate clocks. A lock does not cancel the other.
- Brand: `BrandRadius = 2.2f`, `BrandFuseTime = 0.75f`, `BrandDamage = 25f`, `BrandPeriod = 4.5f`. Damage only if `Vector2.Distance(player.pos, brandPos) <= BrandRadius`. Circle is drawn while `brandArmed` via `ShowBrand` at scale `BrandRadius * 2f`.
- Fan: `FanArc = 80f`, `FanShots = 5`, `FanFuseTime = 0.6f`, `FanPeriod = 5f`, `FanSpeed = 16f`, `FanDamage = 10f`, `FanTravel = 16f`, `FanHitRadius = 0.15f`, `FanDrawSize = 0.35f`, `hostile: true`, color `HostileShotColor = (1, 0.3, 0.8)`. Wedge is drawn while `fanArmed`.
- First telegraph waits one period after the boss appears, then repeats lock-to-lock. The fuse sits inside that period.
- Hurt lockout: `Player.HurtLockoutTime = 0.4f`, assigned in `TakeDamage` before the god-mode return. A second `TakeDamage` while `hurtLockout > 0f` returns without adding `damageTaken`. Dash never assigns `hurtLockout`.

## Dash and Fuel

- Space is only the dash. `Simulate` reads Space into `dashPressed`. Overdrive is `Input.GetMouseButtonDown(1)`.
- Ready prompt: `"OVERDRIVE READY  Right Mouse"`. Ult card: `"Press Right Mouse when full."` Class line: `"Space Dash, Right Mouse Overdrive"`.
- Dash: `DashDistance = 2.5f`, `DashDuration = 0.12f`, along `move.normalized`, only if `walking && dashGapLeft <= 0f && fuel >= DashCost`. Movement is `dashDir * (DashDistance / DashDuration) * step` over the remaining time. No teleport branch. No Overdrive guard.
- Fuel: `fuel = FuelCapacity` (`2f`) at construction. `DashCost = 1f` (half). Refill `dt * (DashCost / FuelPerDashSeconds)` with `FuelPerDashSeconds = 8f` (empty to full is 16s). Gap: `DashGap = 1f`. `TryUltimate` does not write `fuel`. `SpawnTestBoss` does not write `fuel`.
- Contact during the shove: after the mech moves, `dist < touch || ClosestDistance(player.prevPos, player.pos, e.pos) < touch`, then `TakeDamage(e.contactDamage)`. Boss contact stays 40.

## HUD, Boss bar, Elite bar

- XP strip is `y = 0`, height 10. Level / Kills at `y = 16`. HP label at `y = 42`, red fill at `y = 60`, width `barW = 260f`. Fuel label at `y = 82`, cyan fill at `y = 100`, same width. Overdrive bar stays bottom left at `y = h - 52`, x 16, width 260.
- Boss bar: `CreateBar(..., BossBarWidth = 2.2f, ..., e.radius + 0.28f)` for the whole life, child of the body so it moves with it. Elite bar: `EliteBarWidth = 0.9f` at `-(e.radius + 0.22f)`. Fill width is `barWidth * hp / maxHp`. Normals and ranged never call `CreateBar`. `DrawHud` has no second boss plate.

## Four stills

- `Art.PixelsPerUnit = 16`. `FromRows` sets `FilterMode.Point`. No 32px sources.
- Mech: `Art.Mech()` 16×16, `Player` body scale 1, tint `BodyColor` cyan. One frame.
- Normal enemy: `Art.NormalEnemy()` 16×16, spawn scale `0.8f`.
- Twin housings: `Art.Gun()` 10×4 (0.625×0.25 world units, the old stretched square), parented to `aimPivot`, which still turns with the cursor.
- Cannon shot: `Art.CannonShot()` 8×8, selected when `weapon == WeaponId.Cannons`, drawn with the same `size * 2f` scale at draw size 0.35.
- Elite stays `Art.Square()`, ranged stays `Art.Diamond()`, boss stays `Art.Circle()`. Sniper, minigun, bolter, rocket, and enemy shots stay `Art.Circle(8)`.

## Autotest seam

- Same `-autotest` path. No test assembly. After play starts, `holdSpawns = true` and `RunLineup` calls `Simulate` / `Tick` / `SpawnBullet` / `SpawnTestBoss`.
- Log lines are `ASSERT pass <name>` or `ASSERT fail <name> <detail>`.
- Covered: swept Hit whose end point is past the body, close pass with no damage, Pierce +1 hitting a second body and not a third, explosive contact at x = -0.6 rather than the end, rocket detonation at x = 10 when nothing is touched, travel ranges 16.5 / 13.5 / 18 / 24 and rocket clamp 2 / 14 / 5, enemy shot travel 14 and radius 0.15, Fuel spend to 1, the 1-second gap, refill at 8s and 16s, Brand damage 25 only inside radius 2.2, Fan damage 10 once under hurt lockout, Brand and Fan together staying at 25, Boss watch clearing enemies and ignoring a second press, Elite bar present and normal bar absent.
- `player.godMode = autotest` in `StartNewRun`. `TakeDamage` adds `damageTaken` before `if (godMode) return false`. Mech asserts use `damageTaken`.
- Captures kept: `01_class_select`, `02_ult_select`. Added: `03_top_left_bars`, `04_fight_stills`.

## Defects

- Unity was not run, so these asserts have not executed.
- `Player.Radius` remains `0.4f` while the drawn Mech is 1 unit across. That was already true of the old circle; the still asked to keep the world size.
- The weapon stat line shows the weapon's own Pierce. The Pierce card adds its +1 in `SpawnBullet` and does not rewrite that line. Minigun's line says `Pierce 0`; after the card, the spawned shot's pierce is 1.
- The drawn Fan wedge is 6 units long (`length = 6f` in `ShowFan`). The shots still use `FanTravel = 16f`.
