using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LastCoordinate.Prototype
{
    public enum Phase { ClassSelect, UltSelect, Playing, LevelUp, Paused, Dead, BossSignal }

    public class GameManager : MonoBehaviour
    {
        public const float ArenaHalf = 60f;
        public const float BossTime = 600f;
        public const int MaxEnemies = 400;
        const int MaxGems = 600;
        const float CellSize = 2f;
        const float SpawnDistance = 20f;
        const float BossSpawnDistance = 8f;
        const float BossRadius = 1.25f;
        const float TestEnemyDistance = 5f;

        public static GameManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance == null) new GameObject("GameManager").AddComponent<GameManager>();
        }

        Camera cam;
        Transform world;
        Player player;
        readonly List<Enemy> enemies = new List<Enemy>();
        readonly List<Projectile> projectiles = new List<Projectile>();
        readonly List<Gem> gems = new List<Gem>();
        readonly List<Fx> fxs = new List<Fx>();
        readonly Dictionary<long, List<Enemy>> grid = new Dictionary<long, List<Enemy>>();
        readonly List<Enemy> nearby = new List<Enemy>();
        readonly List<Enemy> blastTargets = new List<Enemy>();
        readonly System.Random rng = new System.Random();

        Phase phase;
        float gameTime, spawnBudget, nextWaveTime, nextEliteTime;
        int level, xp, xpToNext, kills, pendingLevelUps;
        List<UpgradeOption> levelOptions = new List<UpgradeOption>();
        string notice;
        float noticeUntil;
        bool showDebug = true;
        float timeScaleSetting = 1f;
        float shake;
        float smoothedDelta = 1f / 60f;

        bool autotest;
        string autotestDir;
        StreamWriter autotestLog;
        int autotestWaitFrames;
        float autotestNextLog;
        int autotestShot;
        readonly float[] autotestShotTimes = { 5f, 60f, 150f, 240f };
        bool autotestLevelShotTaken;
        Vector2 autoMove, autoAim;

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            cam = Camera.main;
            if (cam == null)
            {
                cam = new GameObject("Main Camera").AddComponent<Camera>();
                cam.tag = "MainCamera";
            }
            cam.orthographic = true;
            cam.orthographicSize = 9f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.06f, 0.09f);
            cam.transform.position = new Vector3(0f, 0f, -10f);

            autotest = Environment.GetCommandLineArgs().Contains("-autotest");
            if (autotest)
            {
                autotestDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "autotest");
                Directory.CreateDirectory(autotestDir);
                autotestLog = new StreamWriter(Path.Combine(autotestDir, "autotest.log"), false) { AutoFlush = true };
                autotestLog.WriteLine($"autotest start {DateTime.Now:O} screen {Screen.width}x{Screen.height}");
                timeScaleSetting = 3f;
            }

            StartNewRun();
        }

        void OnDestroy()
        {
            autotestLog?.Dispose();
        }

        void StartNewRun()
        {
            if (world != null) Destroy(world.gameObject);
            enemies.Clear();
            projectiles.Clear();
            gems.Clear();
            fxs.Clear();
            grid.Clear();

            world = new GameObject("World").transform;
            var floor = Art.MakeSprite("Floor", Art.Checker(), Color.white, world, -100);
            floor.drawMode = SpriteDrawMode.Tiled;
            floor.size = new Vector2(ArenaHalf * 2f, ArenaHalf * 2f);
            var borderColor = new Color(0.6f, 0.15f, 0.2f);
            foreach (var (p, s) in new[]
                     {
                         (new Vector2(0f, ArenaHalf), new Vector2(ArenaHalf * 2f + 1f, 0.5f)),
                         (new Vector2(0f, -ArenaHalf), new Vector2(ArenaHalf * 2f + 1f, 0.5f)),
                         (new Vector2(ArenaHalf, 0f), new Vector2(0.5f, ArenaHalf * 2f + 1f)),
                         (new Vector2(-ArenaHalf, 0f), new Vector2(0.5f, ArenaHalf * 2f + 1f))
                     })
            {
                var wall = Art.MakeSprite("Border", Art.Square(), borderColor, world, -90);
                wall.transform.position = p;
                wall.transform.localScale = new Vector3(s.x, s.y, 1f);
            }

            player = new Player(world) { godMode = autotest };
            level = 1;
            xp = 0;
            xpToNext = XpFor(level);
            kills = 0;
            pendingLevelUps = 0;
            gameTime = 0f;
            spawnBudget = 0f;
            nextWaveTime = 30f;
            nextEliteTime = 90f;
            notice = null;
            SetPhase(Phase.ClassSelect);
        }

        void SetPhase(Phase next)
        {
            phase = next;
            Time.timeScale = phase == Phase.Playing ? timeScaleSetting : 0f;
        }

        static int XpFor(int lvl) => 2 + 3 * lvl + Mathf.FloorToInt(0.25f * lvl * lvl);

        public Vector2 ClampToArena(Vector2 p, float radius)
        {
            float lim = ArenaHalf - radius - 0.25f;
            return new Vector2(Mathf.Clamp(p.x, -lim, lim), Mathf.Clamp(p.y, -lim, lim));
        }

        void Notice(string text, float seconds = 2.5f)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + seconds;
        }

        // ---------------------------------------------------------------- update

        void Update()
        {
            smoothedDelta = Mathf.Lerp(smoothedDelta, Time.unscaledDeltaTime, 0.05f);
            HandleKeys();
            if (autotest) AutotestUpdate();

            if (phase == Phase.Playing)
            {
                if (!autotest && Input.GetKeyDown(KeyCode.Space)) TryUltimate();
                Simulate(Mathf.Min(Time.deltaTime, 0.05f));
            }

            var target = player.pos;
            var camPos = Vector2.Lerp(cam.transform.position, target, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
            shake = Mathf.Max(0f, shake - Time.unscaledDeltaTime);
            var jitter = shake > 0f ? UnityEngine.Random.insideUnitCircle * shake * 0.6f : Vector2.zero;
            cam.transform.position = new Vector3(camPos.x + jitter.x, camPos.y + jitter.y, -10f);
        }

        void HandleKeys()
        {
            if (Input.GetKeyDown(KeyCode.F1)) showDebug = !showDebug;

            switch (phase)
            {
                case Phase.ClassSelect:
                    if (Input.GetKeyDown(KeyCode.Alpha2)) ChooseSharpshooter();
                    if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Alpha3)) Notice("Only Sharpshooter is in the prototype.");
                    break;
                case Phase.UltSelect:
                    if (Input.GetKeyDown(KeyCode.Alpha1)) ChooseOverdrive();
                    if (Input.GetKeyDown(KeyCode.Alpha2)) Notice("Supply Crate is not in the prototype.");
                    break;
                case Phase.LevelUp:
                    for (int i = 0; i < levelOptions.Count; i++)
                        if (Input.GetKeyDown(KeyCode.Alpha1 + i)) PickUpgrade(i);
                    break;
                case Phase.Playing:
                    if (Input.GetKeyDown(KeyCode.Escape)) SetPhase(Phase.Paused);
                    if (Input.GetKeyDown(KeyCode.F2)) AddXp(xpToNext - xp);
                    if (Input.GetKeyDown(KeyCode.F3)) player.ultCharge = player.ultCost;
                    if (Input.GetKeyDown(KeyCode.F4)) { player.godMode = !player.godMode; Notice("God mode " + (player.godMode ? "ON" : "OFF")); }
                    if (Input.GetKeyDown(KeyCode.F5))
                    {
                        timeScaleSetting = timeScaleSetting >= 4f ? 1f : timeScaleSetting * 2f;
                        Time.timeScale = timeScaleSetting;
                        Notice($"Time scale x{timeScaleSetting:0}");
                    }
                    break;
                case Phase.Paused:
                    if (Input.GetKeyDown(KeyCode.Escape)) SetPhase(Phase.Playing);
                    if (Input.GetKeyDown(KeyCode.R)) StartNewRun();
                    break;
                case Phase.Dead:
                case Phase.BossSignal:
                    if (Input.GetKeyDown(KeyCode.R)) StartNewRun();
                    break;
            }
        }

        void ChooseSharpshooter() => SetPhase(Phase.UltSelect);

        void ChooseOverdrive()
        {
            SetPhase(Phase.Playing);
            Notice("Survive. Boss signal at 10:00.", 3f);
        }

        void TryUltimate()
        {
            if (player.TryUltimate())
            {
                Notice("OVERDRIVE!", 1.5f);
                shake = 0.2f;
            }
        }

        void Simulate(float dt)
        {
            gameTime += dt;

            Vector2 aim = autotest ? autoAim : (Vector2)cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 move = autotest ? autoMove : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            player.Tick(dt, move, aim, this);

            UpdateSpawning(dt);
            RebuildGrid();
            UpdateEnemies(dt);
            UpdateProjectiles(dt);
            UpdateGems(dt);
            UpdateFx(dt);
            RemoveDead();

            if (player.hp <= 0f)
            {
                SetPhase(Phase.Dead);
                return;
            }
            if (gameTime >= BossTime)
            {
                SetPhase(Phase.BossSignal);
                return;
            }
            if (pendingLevelUps > 0) OpenLevelUp();
        }

        // ---------------------------------------------------------------- spawning

        float SpawnRate => Mathf.Min(1.2f + 0.05f * gameTime, 14f);

        void UpdateSpawning(float dt)
        {
            spawnBudget += SpawnRate * dt;
            while (spawnBudget >= 1f)
            {
                spawnBudget -= 1f;
                if (enemies.Count >= MaxEnemies) { spawnBudget = 0f; break; }
                var kind = gameTime > 45f && rng.NextDouble() < 0.15 ? EnemyKind.Ranged : EnemyKind.Normal;
                SpawnEnemy(kind, RandomSpawnPoint());
            }

            if (gameTime >= nextWaveTime)
            {
                nextWaveTime += 30f;
                int count = 16 + Mathf.FloorToInt(gameTime / 60f) * 4;
                float offset = (float)rng.NextDouble() * Mathf.PI * 2f;
                for (int i = 0; i < count && enemies.Count < MaxEnemies; i++)
                {
                    float a = offset + i * Mathf.PI * 2f / count;
                    SpawnEnemy(EnemyKind.Normal, ClampToArena(player.pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * SpawnDistance, 1f));
                }
                Notice("Swarm incoming!", 1.5f);
            }

            if (gameTime >= nextEliteTime)
            {
                nextEliteTime += 40f;
                SpawnEnemy(EnemyKind.Elite, RandomSpawnPoint());
                Notice("Elite detected!", 1.5f);
            }
        }

        Vector2 RandomSpawnPoint()
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            return ClampToArena(player.pos + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * SpawnDistance, 1f);
        }

        void SpawnEnemy(EnemyKind kind, Vector2 pos)
        {
            float hpScale = 1f + gameTime / 60f * 0.35f;
            var e = new Enemy { kind = kind, pos = pos };
            Sprite sprite;
            float scale;
            switch (kind)
            {
                case EnemyKind.Elite:
                    e.maxHp = 160f; e.speed = 1.9f; e.radius = 0.8f; e.contactDamage = 20f; e.xp = 15;
                    e.color = new Color(0.65f, 0.3f, 0.9f); sprite = Art.Square(); scale = 1.6f;
                    break;
                case EnemyKind.Ranged:
                    e.maxHp = 22f; e.speed = 2.3f; e.radius = 0.45f; e.contactDamage = 6f; e.xp = 3;
                    e.color = new Color(1f, 0.6f, 0.2f); sprite = Art.Diamond(); scale = 0.9f;
                    e.shootCooldown = 1.5f + (float)rng.NextDouble();
                    break;
                case EnemyKind.Boss:
                    // Circle sprite is 1 unit across, so scale 2.5 has radius 1.25. HP stays ~800 (no time scale).
                    e.maxHp = 800f; e.speed = 1.4f; e.radius = BossRadius; e.contactDamage = 40f; e.xp = 15;
                    e.color = new Color(0.55f, 0f, 0.55f); sprite = Art.Circle(); scale = BossRadius * 2f;
                    break;
                default:
                    e.maxHp = 10f; e.speed = 2.6f; e.radius = 0.4f; e.contactDamage = 8f; e.xp = 1;
                    e.color = new Color(0.85f, 0.25f, 0.25f); sprite = Art.Circle(); scale = 0.8f;
                    break;
            }
            if (kind != EnemyKind.Boss)
                e.maxHp *= hpScale;
            e.hp = e.maxHp;
            int order = kind == EnemyKind.Boss ? 11 : 10;
            e.sr = Art.MakeSprite(kind.ToString(), sprite, e.color, world, order, scale);
            e.t = e.sr.transform;
            e.t.position = pos;
            enemies.Add(e);
        }

        public void SpawnBullet(Vector2 from, Vector2 dir, float speed, float damage, float range, int pierce, float radius,
            Color color, float size, float explodeRadius = 0f, bool explodeAtEnd = false, bool hostile = false)
        {
            var sr = Art.MakeSprite(hostile ? "EnemyBullet" : "Bullet", Art.Circle(8), color, world, hostile ? 15 : 12, size * 2f);
            sr.transform.position = from;
            projectiles.Add(new Projectile
            {
                t = sr.transform,
                pos = from,
                vel = dir.normalized * speed,
                damage = damage,
                distanceLeft = range,
                pierce = pierce,
                radius = radius,
                explodeRadius = explodeRadius,
                explodeAtEnd = explodeAtEnd,
                hostile = hostile
            });
        }

        // ---------------------------------------------------------------- simulation

        static long CellKey(int x, int y) => ((long)x << 32) ^ (uint)y;

        void RebuildGrid()
        {
            foreach (var list in grid.Values) list.Clear();
            foreach (var e in enemies)
            {
                if (e.dead) continue;
                long key = CellKey(Mathf.FloorToInt(e.pos.x / CellSize), Mathf.FloorToInt(e.pos.y / CellSize));
                if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Enemy>();
                list.Add(e);
            }
        }

        void Query(Vector2 p, float r, List<Enemy> results)
        {
            results.Clear();
            int x0 = Mathf.FloorToInt((p.x - r) / CellSize), x1 = Mathf.FloorToInt((p.x + r) / CellSize);
            int y0 = Mathf.FloorToInt((p.y - r) / CellSize), y1 = Mathf.FloorToInt((p.y + r) / CellSize);
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                if (grid.TryGetValue(CellKey(x, y), out var list))
                    results.AddRange(list);
        }

        void UpdateEnemies(float dt)
        {
            foreach (var e in enemies)
            {
                if (e.dead) continue;
                var toPlayer = player.pos - e.pos;
                float dist = toPlayer.magnitude;
                var dir = dist > 0.001f ? toPlayer / dist : Vector2.zero;

                Vector2 vel;
                if (e.kind == EnemyKind.Ranged)
                {
                    if (dist > 8f) vel = dir * e.speed;
                    else if (dist < 6f) vel = -dir * e.speed * 0.8f;
                    else vel = new Vector2(-dir.y, dir.x) * e.speed * 0.4f;

                    e.shootCooldown -= dt;
                    if (dist < 11f && e.shootCooldown <= 0f)
                    {
                        e.shootCooldown = 2.2f;
                        SpawnBullet(e.pos + dir * 0.5f, dir, 7f, 10f, 14f, 0, 0.15f, new Color(1f, 0.3f, 0.8f), 0.35f, hostile: true);
                    }
                }
                else
                {
                    vel = dir * e.speed;
                }

                Query(e.pos, e.radius + 0.9f, nearby);
                var push = Vector2.zero;
                foreach (var o in nearby)
                {
                    if (o == e || o.dead) continue;
                    var d = e.pos - o.pos;
                    float min = e.radius + o.radius;
                    float sq = d.sqrMagnitude;
                    if (sq >= min * min) continue;
                    if (sq < 1e-6f) { push += UnityEngine.Random.insideUnitCircle * 0.05f; continue; }
                    float m = Mathf.Sqrt(sq);
                    push += d / m * (min - m) * (o.radius / min);
                }
                e.pos = ClampToArena(e.pos + vel * dt + Vector2.ClampMagnitude(push, 0.5f), e.radius);

                if (dist < e.radius + Player.Radius && player.TakeDamage(e.contactDamage)) shake = 0.25f;

                e.flash -= dt;
                e.sr.color = e.flash > 0f ? Color.white : e.color;
                e.t.position = e.pos;
            }
        }

        void UpdateProjectiles(float dt)
        {
            foreach (var p in projectiles)
            {
                if (p.dead) continue;
                var step = p.vel * dt;
                p.pos += step;
                p.distanceLeft -= step.magnitude;
                p.t.position = p.pos;

                if (p.hostile)
                {
                    float r = p.radius + Player.Radius;
                    if ((p.pos - player.pos).sqrMagnitude < r * r)
                    {
                        if (player.TakeDamage(p.damage)) shake = 0.25f;
                        p.dead = true;
                        continue;
                    }
                }
                else
                {
                    Query(p.pos, p.radius + 0.8f, nearby);
                    foreach (var e in nearby)
                    {
                        if (e.dead || (p.hits != null && p.hits.Contains(e))) continue;
                        float r = e.radius + p.radius;
                        if ((e.pos - p.pos).sqrMagnitude >= r * r) continue;
                        if (p.explodeRadius > 0f)
                        {
                            Explode(p.pos, p.explodeRadius, p.damage);
                            p.dead = true;
                            break;
                        }
                        DamageEnemy(e, p.damage);
                        (p.hits ??= new HashSet<Enemy>()).Add(e);
                        if (--p.pierce < 0) { p.dead = true; break; }
                    }
                }

                if (!p.dead && p.distanceLeft <= 0f)
                {
                    if (p.explodeAtEnd) Explode(p.pos, p.explodeRadius, p.damage);
                    p.dead = true;
                }
            }
        }

        void Explode(Vector2 pos, float radius, float damage)
        {
            Query(pos, radius + 0.8f, blastTargets);
            foreach (var e in blastTargets)
            {
                if (e.dead) continue;
                float r = radius + e.radius;
                if ((e.pos - pos).sqrMagnitude < r * r) DamageEnemy(e, damage);
            }
            SpawnFx(pos, new Color(1f, 0.55f, 0.15f, 0.8f), radius * 0.6f, radius * 2f, 0.25f);
        }

        void DamageEnemy(Enemy e, float damage)
        {
            if (e.dead) return;
            e.hp -= damage;
            e.flash = 0.06f;
            if (e.hp > 0f) return;

            e.dead = true;
            kills++;
            float charge = e.kind == EnemyKind.Elite || e.kind == EnemyKind.Boss ? 12f : e.kind == EnemyKind.Ranged ? 2f : 1f;
            player.ultCharge = Mathf.Min(player.ultCost, player.ultCharge + charge);
            SpawnGem(e.pos, e.xp);
            SpawnFx(e.pos, new Color(e.color.r, e.color.g, e.color.b, 0.7f), e.radius * 1.5f, e.radius * 3f, 0.2f);
        }

        void SpawnGem(Vector2 pos, int value)
        {
            bool big = value >= 10;
            var sr = Art.MakeSprite("Gem", Art.Diamond(8), big ? new Color(0.3f, 0.6f, 1f) : new Color(0.3f, 1f, 0.5f), world, 5, big ? 1.4f : 0.9f);
            sr.transform.position = pos;
            gems.Add(new Gem { t = sr.transform, pos = pos, value = value });

            if (gems.Count > MaxGems)
            {
                gems[1].value += gems[0].value;
                gems[0].dead = true;
            }
        }

        void UpdateGems(float dt)
        {
            float pickup = player.stats.pickupRadius;
            foreach (var g in gems)
            {
                if (g.dead) continue;
                var d = player.pos - g.pos;
                float sq = d.sqrMagnitude;
                if (!g.magnetized && sq < pickup * pickup) g.magnetized = true;
                if (!g.magnetized) continue;
                if (sq < 0.35f * 0.35f)
                {
                    AddXp(g.value);
                    g.dead = true;
                    continue;
                }
                float dist = Mathf.Sqrt(sq);
                g.pos += d / dist * Mathf.Min(dist, 14f * dt);
                g.t.position = g.pos;
            }
        }

        void SpawnFx(Vector2 pos, Color color, float startScale, float endScale, float duration)
        {
            var sr = Art.MakeSprite("Fx", Art.Circle(), color, world, 30, startScale);
            sr.transform.position = pos;
            fxs.Add(new Fx { sr = sr, color = color, startScale = startScale, endScale = endScale, duration = duration });
        }

        void UpdateFx(float dt)
        {
            for (int i = fxs.Count - 1; i >= 0; i--)
            {
                var f = fxs[i];
                f.age += dt;
                float k = f.age / f.duration;
                if (k >= 1f)
                {
                    Destroy(f.sr.gameObject);
                    fxs.RemoveAt(i);
                    continue;
                }
                float s = Mathf.Lerp(f.startScale, f.endScale, k);
                f.sr.transform.localScale = new Vector3(s, s, 1f);
                f.sr.color = new Color(f.color.r, f.color.g, f.color.b, f.color.a * (1f - k));
            }
        }

        void RemoveDead()
        {
            for (int i = enemies.Count - 1; i >= 0; i--)
                if (enemies[i].dead) { Destroy(enemies[i].t.gameObject); enemies.RemoveAt(i); }
            for (int i = projectiles.Count - 1; i >= 0; i--)
                if (projectiles[i].dead) { Destroy(projectiles[i].t.gameObject); projectiles.RemoveAt(i); }
            for (int i = gems.Count - 1; i >= 0; i--)
                if (gems[i].dead) { Destroy(gems[i].t.gameObject); gems.RemoveAt(i); }
        }

        // ---------------------------------------------------------------- progression

        void AddXp(int amount)
        {
            xp += amount;
            while (xp >= xpToNext)
            {
                xp -= xpToNext;
                level++;
                xpToNext = XpFor(level);
                pendingLevelUps++;
            }
        }

        void OpenLevelUp()
        {
            pendingLevelUps--;
            levelOptions = Upgrades.Roll(player, rng);
            SetPhase(Phase.LevelUp);
        }

        void PickUpgrade(int index)
        {
            if (index < 0 || index >= levelOptions.Count) return;
            var option = levelOptions[index];
            option.apply(player);
            autotestLog?.WriteLine($"[{gameTime,6:0.0}s] level {level} picked: {option.title}");
            if (pendingLevelUps > 0) OpenLevelUp();
            else SetPhase(Phase.Playing);
        }

        // ---------------------------------------------------------------- autotest

        void AutotestUpdate()
        {
            if (autotestWaitFrames > 0) { autotestWaitFrames--; return; }

            switch (phase)
            {
                case Phase.ClassSelect:
                    if (autotestShot == 0) { Capture("01_class_select"); autotestShot = 1; return; }
                    ChooseSharpshooter();
                    return;
                case Phase.UltSelect:
                    if (autotestShot == 1) { Capture("02_ult_select"); autotestShot = 2; return; }
                    ChooseOverdrive();
                    return;
                case Phase.LevelUp:
                    if (!autotestLevelShotTaken) { Capture("03_level_up"); autotestLevelShotTaken = true; return; }
                    int pick = levelOptions.FindIndex(o => o.title.StartsWith("NEW"));
                    PickUpgrade(pick >= 0 ? pick : 0);
                    return;
                case Phase.Playing:
                    break;
                default:
                    Capture("99_end_" + phase);
                    QuitAutotest("ended in phase " + phase);
                    return;
            }

            Enemy nearest = null;
            float best = float.MaxValue;
            var away = Vector2.zero;
            foreach (var e in enemies)
            {
                float sq = (e.pos - player.pos).sqrMagnitude;
                if (sq < best) { best = sq; nearest = e; }
                if (sq < 9f) away += (player.pos - e.pos) / Mathf.Max(0.3f, sq);
            }
            autoAim = nearest != null ? nearest.pos : player.pos + Vector2.right;
            float a = gameTime * 0.4f;
            var orbit = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 10f;
            autoMove = ((orbit - player.pos).normalized + away).normalized;
            if (player.ultCharge >= player.ultCost) TryUltimate();

            if (gameTime >= autotestNextLog)
            {
                autotestNextLog += 10f;
                autotestLog.WriteLine(
                    $"[{gameTime,6:0.0}s] fps {1f / smoothedDelta,5:0} | enemies {enemies.Count} (N {enemies.Count(e => e.kind == EnemyKind.Normal)}, R {enemies.Count(e => e.kind == EnemyKind.Ranged)}, E {enemies.Count(e => e.kind == EnemyKind.Elite)}) " +
                    $"| bullets {projectiles.Count} | gems {gems.Count} | lvl {level} | kills {kills} | dmg taken {player.damageTaken:0} | ult {player.ultCharge:0}/{player.ultCost:0} od {player.OverdriveActive} " +
                    $"| weapons {string.Join(", ", player.weapons.Select(w => w.Name + " " + w.level))}");
            }

            if (autotestShot - 2 < autotestShotTimes.Length && gameTime >= autotestShotTimes[autotestShot - 2])
            {
                Capture($"{autotestShot + 2:00}_play_{gameTime:000}s");
                autotestShot++;
                if (autotestShot - 2 >= autotestShotTimes.Length) QuitAutotest("reached final screenshot");
            }

            if (Time.realtimeSinceStartup > 300f) QuitAutotest("real-time safety limit");
        }

        void Capture(string name)
        {
            var path = Path.Combine(autotestDir, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            autotestLog.WriteLine($"[{gameTime,6:0.0}s] screenshot {name}");
            autotestWaitFrames = 3;
        }

        void QuitAutotest(string reason)
        {
            autotestLog.WriteLine($"autotest done: {reason}. time {gameTime:0.0}s level {level} kills {kills} hp {player.hp:0}");
            autotest = false;
            StartCoroutine(QuitAfterCapture());
        }

        System.Collections.IEnumerator QuitAfterCapture()
        {
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        // ---------------------------------------------------------------- test panel

        bool BossAlive()
        {
            for (int i = 0; i < enemies.Count; i++)
                if (!enemies[i].dead && enemies[i].kind == EnemyKind.Boss) return true;
            return false;
        }

        Vector2 PointAroundPlayer(float distance, float radius)
        {
            float a = (float)rng.NextDouble() * Mathf.PI * 2f;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var pos = ClampToArena(player.pos + dir * distance, radius);
            float minKeep = distance * 0.6f;
            if ((pos - player.pos).sqrMagnitude < minKeep * minKeep)
                pos = ClampToArena(player.pos - dir * distance, radius);
            return pos;
        }

        void GrantTestLevel()
        {
            AddXp(xpToNext - xp);
            if (phase == Phase.Playing && pendingLevelUps > 0) OpenLevelUp();
            Notice("Level up.", 1.2f);
        }

        void ChargeTestUlt()
        {
            player.ultCharge = player.ultCost;
            Notice("Ultimate charged.");
        }

        void SpawnTestBoss()
        {
            // One living boss at a time. A second click does nothing.
            if (BossAlive())
            {
                Notice("Boss already active.");
                return;
            }

            SpawnEnemy(EnemyKind.Boss, PointAroundPlayer(BossSpawnDistance, BossRadius));
            Notice("Boss spawned.");
        }

        void SpawnTestEnemy()
        {
            float visible = cam.orthographicSize * Mathf.Min(1f, cam.aspect) * 0.65f;
            float distance = Mathf.Clamp(Mathf.Min(TestEnemyDistance, visible), 1.5f, TestEnemyDistance);
            SpawnEnemy(EnemyKind.Normal, PointAroundPlayer(distance, 0.4f));
            Notice("Enemy spawned.");
        }

        // ---------------------------------------------------------------- UI

        GUIStyle title, body, small, center, card, testTitle, testButton;

        void EnsureStyles()
        {
            if (title != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
            small = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            center = new GUIStyle(body) { alignment = TextAnchor.MiddleCenter };
            card = new GUIStyle(GUI.skin.button) { fontSize = 16, wordWrap = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(14, 14, 12, 12) };
            testTitle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold };
            testButton = new GUIStyle(GUI.skin.button) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
        }

        void OnGUI()
        {
            EnsureStyles();
            float s = Screen.height / 720f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s;
            const float h = 720f;

            switch (phase)
            {
                case Phase.ClassSelect: DrawClassSelect(w, h); break;
                case Phase.UltSelect: DrawUltSelect(w, h); break;
                default:
                    DrawHud(w, h);
                    if (phase == Phase.Playing) DrawTestPanel();
                    if (phase == Phase.LevelUp) DrawLevelUp(w, h);
                    if (phase == Phase.Paused) DrawOverlay(w, h, "PAUSED", "Esc to resume, R to restart");
                    if (phase == Phase.Dead) DrawOverlay(w, h, "MC DOWN", $"Survived {FormatTime(gameTime)}, level {level}, {kills} kills\n\nR to restart");
                    if (phase == Phase.BossSignal) DrawOverlay(w, h, "BOSS SIGNAL DETECTED", $"You held out for 10:00 (level {level}, {kills} kills).\nThe boss fight is not in the prototype yet.\n\nR to restart");
                    break;
            }

            if (notice != null && Time.unscaledTime < noticeUntil)
                Shadowed(new Rect(0, h * 0.2f, w, 40), notice, center);
        }

        void DrawClassSelect(float w, float h)
        {
            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.85f));
            GUI.Label(new Rect(0, 60, w, 50), "LAST COORDINATE  (prototype)", title);
            GUI.Label(new Rect(0, 115, w, 30), "Choose a class", center);

            var classes = new[]
            {
                ("[1] FIGHTER  (close range)", "Power sword, power hammer, shield.\nUlts: Rage / Hammer Slam.\n\nNot in prototype.", false),
                ("[2] SHARPSHOOTER  (long range)", "Sniper, minigun, bolt rifle, rocket launcher.\nUlts: Overdrive / Supply Crate.\n\nPlayable.", true),
                ("[3] SUPPORT  (summon)", "Precision strike, laser strike, railgun, turret.\nUlts: Suppressive Fire / Deploy Titan.\n\nNot in prototype.", false)
            };
            float cw = 300f, ch = 240f, gap = 24f;
            float x0 = (w - (cw * 3 + gap * 2)) / 2f;
            for (int i = 0; i < classes.Length; i++)
            {
                var (name, desc, enabled) = classes[i];
                GUI.enabled = enabled;
                if (GUI.Button(new Rect(x0 + i * (cw + gap), 180, cw, ch), name + "\n\n" + desc, card) && enabled) ChooseSharpshooter();
                GUI.enabled = true;
            }
            GUI.Label(new Rect(0, 460, w, 30), "WASD move, mouse aim, weapons auto-fire, Space ultimate, Esc pause", center);
        }

        void DrawUltSelect(float w, float h)
        {
            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.85f));
            GUI.Label(new Rect(0, 60, w, 50), "SHARPSHOOTER", title);
            GUI.Label(new Rect(0, 115, w, 30), "Choose an ultimate", center);
            float cw = 340f, ch = 200f, gap = 30f;
            float x0 = (w - (cw * 2 + gap)) / 2f;
            if (GUI.Button(new Rect(x0, 180, cw, ch), "[1] OVERDRIVE\n\nFor 8 s: +50% damage, +75% fire rate, +30% move speed.\nCharges from kills. Press Space when full.", card))
                ChooseOverdrive();
            GUI.enabled = false;
            GUI.Button(new Rect(x0 + cw + gap, 180, cw, ch), "[2] SUPPLY CRATE\n\nCall in a free upgrade.\n\nNot in prototype.", card);
            GUI.enabled = true;
        }

        void DrawHud(float w, float h)
        {
            Fill(new Rect(0, 0, w, 10), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(0, 0, w * xp / xpToNext, 10), new Color(0.3f, 1f, 0.5f));

            Shadowed(new Rect(16, 16, 300, 26), $"Level {level}    Kills {kills}", body);
            var timeLabel = $"{FormatTime(gameTime)} / {FormatTime(BossTime)}";
            Shadowed(new Rect(0, 16, w, 30), timeLabel, new GUIStyle(center) { fontSize = 24, fontStyle = FontStyle.Bold });

            float barW = 260f;
            Shadowed(new Rect(16, h - 74, 300, 22), $"HP {Mathf.CeilToInt(Mathf.Max(0, player.hp))} / {player.stats.maxHp:0}", small);
            Fill(new Rect(16, h - 52, barW, 14), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(16, h - 52, barW * Mathf.Clamp01(player.hp / player.stats.maxHp), 14), new Color(0.9f, 0.25f, 0.3f));
            bool ready = player.ultCharge >= player.ultCost;
            string ultLabel = player.OverdriveActive ? $"OVERDRIVE {player.overdriveLeft:0.0}s" : ready ? "OVERDRIVE READY [Space]" : "Overdrive";
            Shadowed(new Rect(16 + barW + 20, h - 74, 300, 22), ultLabel, small);
            Fill(new Rect(16 + barW + 20, h - 52, barW, 14), new Color(0, 0, 0, 0.6f));
            var ultColor = ready && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? Color.white : new Color(1f, 0.85f, 0.2f);
            float ultFill = player.OverdriveActive ? player.overdriveLeft / Player.OverdriveDuration : player.ultCharge / player.ultCost;
            Fill(new Rect(16 + barW + 20, h - 52, barW * ultFill, 14), ultColor);

            float px = w - 330f;
            Fill(new Rect(px - 10, 50, 330, 30 + player.weapons.Count * 44), new Color(0, 0, 0, 0.45f));
            Shadowed(new Rect(px, 54, 320, 24), $"Weapons {player.weapons.Count}/{Player.MaxWeapons}", body);
            for (int i = 0; i < player.weapons.Count; i++)
            {
                var wpn = player.weapons[i];
                Shadowed(new Rect(px, 80 + i * 44, 320, 20), $"{wpn.Name}  Lv {wpn.level}", small);
                Shadowed(new Rect(px, 98 + i * 44, 320, 20), wpn.Stats(wpn.level), new GUIStyle(small) { fontSize = 12 });
            }

            if (!showDebug) return;
            var st = player.stats;
            string dbg =
                $"[F1] debug panel\n" +
                $"FPS {1f / smoothedDelta:0}   x{timeScaleSetting:0} speed\n" +
                $"Enemies {enemies.Count}/{MaxEnemies}  (normal {enemies.Count(e => e.kind == EnemyKind.Normal)}, ranged {enemies.Count(e => e.kind == EnemyKind.Ranged)}, elite {enemies.Count(e => e.kind == EnemyKind.Elite)}, boss {enemies.Count(e => e.kind == EnemyKind.Boss)})\n" +
                $"Bullets {projectiles.Count}   Gems {gems.Count}\n" +
                $"Spawn rate {SpawnRate:0.0}/s   next swarm {FormatTime(nextWaveTime)}   next elite {FormatTime(nextEliteTime)}\n" +
                $"XP {xp}/{xpToNext}   Ult {player.ultCharge:0}/{player.ultCost:0}\n" +
                $"Dmg x{player.DamageMult:0.00}   Fire rate x{player.FireRateMult:0.00}   Move {player.MoveSpeed:0.0}   Magnet {st.pickupRadius:0.0}\n" +
                $"God mode {(player.godMode ? "ON" : "off")}   Damage taken {player.damageTaken:0}\n" +
                $"F2 level up   F3 fill ult   F4 god mode   F5 game speed";
            Fill(new Rect(10, 46, 470, 200), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(18, 50, 460, 200), dbg, new GUIStyle(small) { fontSize = 13 });
        }

        void DrawTestPanel()
        {
            const float x = 10f;
            const float y = 254f;
            const float bw = 160f;
            const float bh = 28f;
            const float gap = 4f;
            const float pad = 8f;
            float panelH = pad + 22f + 4f * (bh + gap);
            Fill(new Rect(x, y, bw + pad * 2f, panelH), new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(new Rect(x + pad, y + 4f, bw, 22f), "TEST", testTitle);
            float by = y + 26f;
            if (GUI.Button(new Rect(x + pad, by, bw, bh), "+1 Level", testButton)) GrantTestLevel();
            by += bh + gap;
            if (GUI.Button(new Rect(x + pad, by, bw, bh), "Spawn Boss", testButton)) SpawnTestBoss();
            by += bh + gap;
            if (GUI.Button(new Rect(x + pad, by, bw, bh), "Charge Ult", testButton)) ChargeTestUlt();
            by += bh + gap;
            if (GUI.Button(new Rect(x + pad, by, bw, bh), "Spawn Enemy", testButton)) SpawnTestEnemy();
        }

        void DrawLevelUp(float w, float h)
        {
            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.6f));
            GUI.Label(new Rect(0, 110, w, 50), $"LEVEL {level - pendingLevelUps}", title);
            GUI.Label(new Rect(0, 160, w, 30), "Choose an upgrade (click or press 1 / 2 / 3)", center);
            float cw = 300f, ch = 190f, gap = 24f;
            int n = levelOptions.Count;
            float x0 = (w - (cw * n + gap * (n - 1))) / 2f;
            for (int i = 0; i < n; i++)
            {
                var o = levelOptions[i];
                if (GUI.Button(new Rect(x0 + i * (cw + gap), 220, cw, ch), $"[{i + 1}] {o.title}\n\n{o.description}", card))
                    PickUpgrade(i);
            }
        }

        void DrawOverlay(float w, float h, string heading, string text)
        {
            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.7f));
            GUI.Label(new Rect(0, h * 0.32f, w, 50), heading, title);
            GUI.Label(new Rect(0, h * 0.32f + 60, w, 160), text, center);
        }

        static string FormatTime(float t) => $"{Mathf.FloorToInt(t / 60f):0}:{Mathf.FloorToInt(t % 60f):00}";

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        static void Shadowed(Rect r, string text, GUIStyle style)
        {
            var old = GUI.color;
            GUI.color = new Color(0, 0, 0, 0.8f);
            GUI.Label(new Rect(r.x + 1, r.y + 1, r.width, r.height), text, style);
            GUI.color = old;
            GUI.Label(r, text, style);
        }
    }
}
