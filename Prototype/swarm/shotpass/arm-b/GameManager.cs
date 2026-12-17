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
        const float ClosePassBand = 0.35f;
        const float EnemyShotTravel = 14f;
        const float EnemyShotHitRadius = 0.15f;
        const float EnemyShotDrawSize = 0.35f;
        const float EnemyShotDrawnRadius = 0.175f;
        const float BrandRadius = 2.2f;
        const float BrandWindup = 0.75f;
        const float BrandEvery = 4.5f;
        const float BrandDamage = 25f;
        const float FanWindup = 0.6f;
        const float FanEvery = 5f;
        const float FanArcDegrees = 80f;
        const int FanCount = 5;
        const float FanShotSpeed = 16f;
        const float FanShotDamage = 10f;
        const float FanShotTravel = 16f;
        const float FanShotHitRadius = 0.15f;
        const float FanShotDrawSize = 0.35f;
        const float BossBarWidth = 2.6f;
        const float BossBarHeight = 0.18f;
        const float EliteBarWidth = 1.05f;
        const float EliteBarHeight = 0.12f;

        static readonly Color HostileShotColor = new Color(1f, 0.3f, 0.8f);
        static readonly string[] WeaponStatNames = { "Twin Cannons", "Sniper", "Minigun", "Bolt Rifle", "Rocket Launcher" };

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
        readonly List<SweepHit> sweepHits = new List<SweepHit>();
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
        bool bossWatch;
        bool spawnsPaused;

        struct ShotStats
        {
            public int fired, hits, closePasses, inViewExpiries, bodies;
        }

        struct SweepHit
        {
            public Enemy enemy;
            public float t, along;
        }

        readonly ShotStats[] weaponStats = new ShotStats[5];
        ShotStats enemyStats;
        int enemyDrawnRadiusHits;
        int explodeCount;
        Vector2 lastExplodePos;

        bool brandActive;
        Vector2 brandPos;
        float brandWind;
        float brandTimer = BrandEvery;
        SpriteRenderer brandSr;

        bool fanActive;
        Vector2 fanOrigin, fanDir;
        float fanWind;
        float fanTimer = FanEvery;
        LineRenderer fanLine;

        bool autotest;
        bool autotestDrive;
        bool autotestSpace;
        bool autotestUlt;
        string autotestDir;
        StreamWriter autotestLog;
        int autotestWaitFrames;
        int bootStep;
        int lineupStep;
        int assertsPassed, assertsFailed;
        Vector2 autoMove, autoAim;
        int pierceBeforeCannon, pierceBeforeSniper, pierceBeforeMinigun, pierceBeforeBolter, pierceBeforeRocket;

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
                autotestDrive = true;
                spawnsPaused = true;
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
            bossWatch = false;
            brandActive = false;
            fanActive = false;
            brandTimer = BrandEvery;
            fanTimer = FanEvery;
            brandSr = null;
            fanLine = null;
            if (!autotest) spawnsPaused = false;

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

            if (phase == Phase.Playing && !(autotest && autotestDrive))
                Simulate(Mathf.Min(Time.deltaTime, 0.05f));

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
            if (!bossWatch) gameTime += dt;

            bool space = autotest ? autotestSpace : Input.GetKeyDown(KeyCode.Space);
            bool ult = autotest ? autotestUlt : Input.GetMouseButtonDown(1);
            if (autotest)
            {
                autotestSpace = false;
                autotestUlt = false;
            }
            if (ult) TryUltimate();

            Vector2 aim = autotest ? autoAim : (Vector2)cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 move = autotest ? autoMove : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            player.Tick(dt, move, aim, this, space);

            if (!bossWatch && !spawnsPaused) UpdateSpawning(dt);
            RebuildGrid();
            UpdateEnemies(dt);
            UpdateBossAttacks(dt);
            UpdateProjectiles(dt);
            UpdateGems(dt);
            UpdateFx(dt);
            RemoveDead();

            if (player.hp <= 0f)
            {
                SetPhase(Phase.Dead);
                return;
            }
            if (!bossWatch && gameTime >= BossTime)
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
                    // Circle sprite is 1 unit across, so scale 2.5 has radius 1.25. HP stays 800 (no time scale).
                    e.maxHp = 800f; e.speed = 1.4f; e.radius = BossRadius; e.contactDamage = 40f; e.xp = 15;
                    e.color = new Color(0.55f, 0f, 0.55f); sprite = Art.Circle(); scale = BossRadius * 2f;
                    break;
                default:
                    e.maxHp = 10f; e.speed = 2.6f; e.radius = 0.4f; e.contactDamage = 8f; e.xp = 1;
                    e.color = new Color(0.85f, 0.25f, 0.25f); sprite = Art.NormalEnemy(); scale = 0.8f;
                    break;
            }
            if (kind != EnemyKind.Boss)
                e.maxHp *= hpScale;
            e.hp = e.maxHp;
            int order = kind == EnemyKind.Boss ? 11 : 10;
            e.sr = Art.MakeSprite(kind.ToString(), sprite, e.color, world, order, scale);
            e.t = e.sr.transform;
            e.t.position = pos;
            if (kind == EnemyKind.Boss)
                AttachBar(e, BossBarWidth, BossBarHeight, e.radius + 0.12f + BossBarHeight * 0.5f, new Color(0.9f, 0.25f, 0.95f));
            else if (kind == EnemyKind.Elite)
                AttachBar(e, EliteBarWidth, EliteBarHeight, -(e.radius + 0.1f + EliteBarHeight * 0.5f), new Color(0.72f, 0.4f, 0.95f));
            enemies.Add(e);
        }

        void AttachBar(Enemy e, float width, float height, float yWorld, Color fillColor)
        {
            e.barWidth = width;
            e.barHeight = height;
            e.barY = yWorld;
            var bg = Art.MakeSprite("BarBg", Art.Square(), new Color(0f, 0f, 0f, 0.85f), e.t, 40);
            var fg = Art.MakeSprite("BarFill", Art.Square(), fillColor, e.t, 41);
            e.barBg = bg.transform;
            e.barFill = fg.transform;
            LayoutBar(e);
        }

        void LayoutBar(Enemy e)
        {
            if (e.barFill == null || e.t == null) return;
            float parent = Mathf.Abs(e.t.localScale.x);
            if (parent < 0.0001f) parent = 1f;
            float inv = 1f / parent;
            float pct = e.maxHp <= 0f ? 0f : Mathf.Clamp01(e.hp / e.maxHp);
            float w = e.barWidth * pct;
            if (e.barBg != null)
            {
                e.barBg.localScale = new Vector3(e.barWidth * inv, e.barHeight * inv, 1f);
                e.barBg.localPosition = new Vector3(0f, e.barY * inv, 0f);
            }
            e.barFill.localScale = new Vector3(w * inv, e.barHeight * inv, 1f);
            e.barFill.localPosition = new Vector3((-e.barWidth * 0.5f + w * 0.5f) * inv, e.barY * inv, 0f);
        }

        public void SpawnBullet(Vector2 from, Vector2 dir, float speed, float damage, float range, int pierce, float radius,
            Color color, float size, float explodeRadius = 0f, bool explodeAtEnd = false, bool hostile = false,
            WeaponId source = WeaponId.Cannons, Sprite sprite = null)
        {
            // Circle(8) is 0.5 units across, so scale size*2 draws a diameter of size.
            var visual = sprite != null ? sprite : Art.Circle(8);
            var sr = Art.MakeSprite(hostile ? "EnemyShot" : "Shot", visual, color, world, hostile ? 15 : 12, size * 2f);
            Vector2 n = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            sr.transform.position = from;
            sr.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(n.y, n.x) * Mathf.Rad2Deg);
            projectiles.Add(new Projectile
            {
                t = sr.transform,
                pos = from,
                vel = n * speed,
                damage = damage,
                distanceLeft = range,
                spawnRange = range,
                pierce = pierce,
                radius = radius,
                explodeRadius = explodeRadius,
                explodeAtEnd = explodeAtEnd,
                hostile = hostile,
                source = source
            });
            if (hostile) enemyStats.fired++;
            else if ((int)source >= 0 && (int)source < weaponStats.Length) weaponStats[(int)source].fired++;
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
                        SpawnBullet(e.pos + dir * 0.5f, dir, 7f, 10f, EnemyShotTravel, 0, EnemyShotHitRadius, HostileShotColor, EnemyShotDrawSize, hostile: true);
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
                if (e.barFill != null) LayoutBar(e);
            }
        }

        Enemy LiveBoss()
        {
            for (int i = 0; i < enemies.Count; i++)
                if (!enemies[i].dead && enemies[i].kind == EnemyKind.Boss) return enemies[i];
            return null;
        }

        void UpdateBossAttacks(float dt)
        {
            var boss = LiveBoss();
            if (boss == null)
            {
                if (brandActive || fanActive) HideTelegraphs();
                brandTimer = BrandEvery;
                fanTimer = FanEvery;
                return;
            }

            brandTimer += dt;
            if (!brandActive && brandTimer >= BrandEvery)
            {
                brandTimer -= BrandEvery;
                LockBrand();
            }
            if (brandActive)
            {
                brandWind += dt;
                if (brandSr != null) brandSr.transform.position = brandPos;
                if (brandWind >= BrandWindup) ResolveBrand();
            }

            fanTimer += dt;
            if (!fanActive && fanTimer >= FanEvery)
            {
                fanTimer -= FanEvery;
                LockFan(boss);
            }
            if (fanActive)
            {
                fanWind += dt;
                if (fanWind >= FanWindup) FireFan();
            }
        }

        void LockBrand()
        {
            if (brandSr == null)
            {
                brandSr = Art.MakeSprite("Brand", Art.Circle(), new Color(1f, 0.42f, 0.12f, 0.38f), world, 2, BrandRadius * 2f);
                brandSr.enabled = false;
            }
            brandPos = player.pos;
            brandActive = true;
            brandWind = 0f;
            brandSr.enabled = true;
            brandSr.transform.position = brandPos;
        }

        void ResolveBrand()
        {
            brandActive = false;
            if (brandSr != null) brandSr.enabled = false;
            if (Vector2.Distance(player.pos, brandPos) <= BrandRadius)
            {
                if (player.TakeDamage(BrandDamage)) shake = 0.25f;
            }
        }

        void LockFan(Enemy boss)
        {
            fanOrigin = boss.pos;
            var to = player.pos - boss.pos;
            fanDir = to.sqrMagnitude > 0.0001f ? to.normalized : Vector2.right;
            fanActive = true;
            fanWind = 0f;
            DrawFan();
        }

        void FireFan()
        {
            fanActive = false;
            if (fanLine != null) fanLine.enabled = false;
            float baseAng = Mathf.Atan2(fanDir.y, fanDir.x);
            float half = FanArcDegrees * 0.5f * Mathf.Deg2Rad;
            float span = FanArcDegrees * Mathf.Deg2Rad;
            for (int i = 0; i < FanCount; i++)
            {
                float ang = baseAng - half + span * (i / (float)(FanCount - 1));
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                SpawnBullet(fanOrigin, dir, FanShotSpeed, FanShotDamage, FanShotTravel, 0, FanShotHitRadius, HostileShotColor, FanShotDrawSize, hostile: true);
            }
        }

        void DrawFan()
        {
            if (fanLine == null)
            {
                var go = new GameObject("Fan");
                go.transform.SetParent(world, false);
                fanLine = go.AddComponent<LineRenderer>();
                fanLine.useWorldSpace = true;
                fanLine.loop = false;
                fanLine.widthMultiplier = 0.12f;
                fanLine.numCapVertices = 1;
                fanLine.sortingOrder = 4;
                fanLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fanLine.receiveShadows = false;
                var shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    fanLine.material = new Material(shader);
                    fanLine.material.mainTexture = Texture2D.whiteTexture;
                    if (fanLine.material.HasProperty("_Cull")) fanLine.material.SetInt("_Cull", 0);
                }
                var c = new Color(HostileShotColor.r, HostileShotColor.g, HostileShotColor.b, 0.9f);
                fanLine.startColor = c;
                fanLine.endColor = c;
            }

            const int arc = 10;
            fanLine.positionCount = arc + 3;
            fanLine.SetPosition(0, fanOrigin);
            float baseAng = Mathf.Atan2(fanDir.y, fanDir.x);
            float half = FanArcDegrees * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i <= arc; i++)
            {
                float ang = Mathf.Lerp(baseAng - half, baseAng + half, i / (float)arc);
                Vector2 p = fanOrigin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * FanShotTravel;
                fanLine.SetPosition(i + 1, p);
            }
            fanLine.SetPosition(arc + 2, fanOrigin);
            fanLine.enabled = true;
        }

        void HideTelegraphs()
        {
            brandActive = false;
            fanActive = false;
            if (brandSr != null) brandSr.enabled = false;
            if (fanLine != null) fanLine.enabled = false;
        }

        void UpdateProjectiles(float dt)
        {
            for (int i = 0; i < projectiles.Count; i++)
            {
                var p = projectiles[i];
                if (p.dead) continue;
                Vector2 from = p.pos;
                Vector2 step = p.vel * dt;
                float stepLen = step.magnitude;
                if (stepLen > p.distanceLeft && stepLen > 0.0000001f)
                {
                    step *= p.distanceLeft / stepLen;
                    stepLen = p.distanceLeft;
                }
                Vector2 to = from + step;
                p.distanceLeft -= stepLen;

                bool killed = p.hostile ? ResolveHostile(p, from, to, out Vector2 stop) : ResolveFriendly(p, from, to, out stop);
                if (killed)
                {
                    p.pos = stop;
                    p.t.position = stop;
                    p.dead = true;
                    continue;
                }

                p.pos = to;
                p.t.position = to;
                if (p.distanceLeft <= 0.0001f) Expire(p, to);
            }
        }

        bool ResolveHostile(Projectile p, Vector2 from, Vector2 to, out Vector2 stop)
        {
            stop = to;
            float dist = SegmentDistance(from, to, player.pos, out _);
            float live = Player.Radius + p.radius;
            float drawn = Player.Radius + EnemyShotDrawnRadius;
            if (!p.cfCounted && dist <= drawn)
            {
                p.cfCounted = true;
                enemyDrawnRadiusHits++;
            }
            if (dist <= live)
            {
                if (p.playerGrazed)
                {
                    p.playerGrazed = false;
                    AddClose(p, -1);
                }
                bool blocked = player.hurtLockout > 0f;
                if (player.TakeDamage(p.damage)) shake = 0.25f;
                if (!blocked) BumpBodies(p, 1);
                stop = Vector2.Lerp(from, to, EntryT(from, to, player.pos, live));
                return true;
            }
            if (dist < live + ClosePassBand && !p.playerGrazed)
            {
                p.playerGrazed = true;
                AddClose(p, 1);
            }
            return false;
        }

        bool ResolveFriendly(Projectile p, Vector2 from, Vector2 to, out Vector2 stop)
        {
            stop = to;
            sweepHits.Clear();
            Vector2 mid = (from + to) * 0.5f;
            float reach = (to - from).magnitude * 0.5f + 2.5f;
            Query(mid, reach, nearby);
            Vector2 delta = to - from;
            for (int i = 0; i < nearby.Count; i++)
            {
                var e = nearby[i];
                if (e.dead) continue;
                if (p.hits != null && p.hits.Contains(e)) continue;
                bool seen = false;
                for (int s = 0; s < sweepHits.Count; s++)
                    if (sweepHits[s].enemy == e) { seen = true; break; }
                if (seen) continue;
                float sum = e.radius + p.radius;
                float dist = SegmentDistance(from, to, e.pos, out _);
                if (dist <= sum)
                {
                    sweepHits.Add(new SweepHit
                    {
                        enemy = e,
                        t = EntryT(from, to, e.pos, sum),
                        along = Vector2.Dot(e.pos - from, delta)
                    });
                }
                else if (dist < sum + ClosePassBand)
                {
                    p.grazed ??= new HashSet<Enemy>();
                    if (p.grazed.Add(e)) AddClose(p, 1);
                }
            }
            if (sweepHits.Count == 0) return false;
            sweepHits.Sort(CompareSweep);

            if (p.explodeRadius > 0f)
            {
                float t = sweepHits[0].t;
                stop = Vector2.Lerp(from, to, t);
                if (p.grazed != null && p.grazed.Remove(sweepHits[0].enemy)) AddClose(p, -1);
                Explode(stop, p.explodeRadius, p.damage, p);
                return true;
            }

            int budget = p.pierce + 1;
            int used = 0;
            float lastT = 0f;
            for (int i = 0; i < sweepHits.Count; i++)
            {
                if (used >= budget) break;
                var e = sweepHits[i].enemy;
                if (e.dead) continue;
                if (p.grazed != null && p.grazed.Remove(e)) AddClose(p, -1);
                DamageEnemy(e, p.damage);
                (p.hits ??= new HashSet<Enemy>()).Add(e);
                BumpBodies(p, 1);
                lastT = sweepHits[i].t;
                used++;
            }
            if (used >= budget)
            {
                stop = Vector2.Lerp(from, to, lastT);
                return true;
            }
            return false;
        }

        static int CompareSweep(SweepHit a, SweepHit b)
        {
            int c = a.t.CompareTo(b.t);
            if (c != 0) return c;
            return a.along.CompareTo(b.along);
        }

        static float SegmentDistance(Vector2 a, Vector2 b, Vector2 p, out float t)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 0.00000001f) { t = 0f; return Vector2.Distance(p, a); }
            t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }

        static float EntryT(Vector2 a, Vector2 b, Vector2 c, float radius)
        {
            Vector2 d = b - a;
            Vector2 f = a - c;
            float A = Vector2.Dot(d, d);
            if (A < 0.00000001f) return 0f;
            float B = 2f * Vector2.Dot(f, d);
            float C = Vector2.Dot(f, f) - radius * radius;
            float disc = B * B - 4f * A * C;
            if (disc < 0f)
            {
                SegmentDistance(a, b, c, out float closest);
                return closest;
            }
            float t0 = (-B - Mathf.Sqrt(disc)) / (2f * A);
            if (t0 <= 0f) return 0f;
            if (t0 >= 1f) return 1f;
            return t0;
        }

        void Expire(Projectile p, Vector2 pos)
        {
            p.pos = pos;
            if (p.t != null) p.t.position = pos;
            if (p.explodeAtEnd) Explode(pos, p.explodeRadius, p.damage, p);
            if (InView(pos))
            {
                if (p.hostile) enemyStats.inViewExpiries++;
                else if ((int)p.source >= 0 && (int)p.source < weaponStats.Length) weaponStats[(int)p.source].inViewExpiries++;
            }
            p.dead = true;
        }

        bool InView(Vector2 p)
        {
            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;
            Vector2 c = cam.transform.position;
            return p.x >= c.x - halfW && p.x <= c.x + halfW && p.y >= c.y - halfH && p.y <= c.y + halfH;
        }

        void BumpBodies(Projectile p, int n)
        {
            if (n <= 0) return;
            if (p.hostile)
            {
                enemyStats.hits += n;
                enemyStats.bodies += n;
                p.countedHit = true;
            }
            else if ((int)p.source >= 0 && (int)p.source < weaponStats.Length)
            {
                weaponStats[(int)p.source].hits += n;
                weaponStats[(int)p.source].bodies += n;
                p.countedHit = true;
            }
        }

        void AddClose(Projectile p, int sign)
        {
            if (p.hostile) enemyStats.closePasses += sign;
            else if ((int)p.source >= 0 && (int)p.source < weaponStats.Length) weaponStats[(int)p.source].closePasses += sign;
        }

        void Explode(Vector2 pos, float radius, float damage, Projectile shot)
        {
            lastExplodePos = pos;
            explodeCount++;
            Query(pos, radius + 1.6f, blastTargets);
            int hitBodies = 0;
            for (int i = 0; i < blastTargets.Count; i++)
            {
                var e = blastTargets[i];
                if (e.dead) continue;
                float r = radius + e.radius;
                if ((e.pos - pos).sqrMagnitude >= r * r) continue;
                DamageEnemy(e, damage);
                hitBodies++;
            }
            if (shot != null && hitBodies > 0) BumpBodies(shot, hitBodies);
            SpawnFx(pos, new Color(1f, 0.55f, 0.15f, 0.8f), Mathf.Max(0.2f, radius * 0.6f), Mathf.Max(0.4f, radius * 2f), 0.25f);
        }

        void DamageEnemy(Enemy e, float damage)
        {
            if (e.dead) return;
            e.hp -= damage;
            e.flash = 0.06f;
            if (e.hp > 0f) return;

            e.dead = true;
            if (e.kind == EnemyKind.Boss) bossWatch = false;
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

            if (bootStep == 0 && phase == Phase.ClassSelect)
            {
                Capture("01_class_select");
                bootStep = 1;
                return;
            }
            if (bootStep == 1 && phase == Phase.ClassSelect)
            {
                ChooseSharpshooter();
                bootStep = 2;
                return;
            }
            if (bootStep == 2 && phase == Phase.UltSelect)
            {
                Capture("02_ult_select");
                bootStep = 3;
                return;
            }
            if (bootStep == 3 && phase == Phase.UltSelect)
            {
                ChooseOverdrive();
                bootStep = 4;
                return;
            }
            if (phase == Phase.LevelUp)
            {
                if (levelOptions.Count > 0) PickUpgrade(0);
                return;
            }
            if (bootStep >= 4 && (phase == Phase.Playing || phase == Phase.BossSignal))
            {
                RunLineup();
                return;
            }
            if (bootStep >= 4) QuitAutotest("ended in phase " + phase);
        }

        void RunLineup()
        {
            if (lineupStep == 0)
            {
                showDebug = false;
                BuildTableau();
                Capture("03_bars");
                lineupStep = 1;
                return;
            }
            if (lineupStep == 1)
            {
                Capture("04_stills");
                lineupStep = 2;
                return;
            }
            showDebug = true;
            try { RunAsserts(); }
            catch (Exception ex)
            {
                assertsFailed++;
                autotestLog.WriteLine("ASSERT fail exception " + ex.Message);
            }
            QuitAutotest(assertsFailed == 0 ? "lineup passed" : "lineup failed");
        }

        void RunAsserts()
        {
            AssertStills();
            CleanupFight();
            player.stats.fireRateMult = 0f;
            player.overdriveLeft = 0f;
            autoMove = Vector2.zero;
            autoAim = new Vector2(30f, 0f);
            PlacePlayer(Vector2.zero);
            AssertGeometry();
            AssertTravel();
            AssertFuel();
            AssertBrandFan();
            AssertPierce();
            AssertUpgradesKeepFuel();
            player.stats.fireRateMult = 0f;
            player.overdriveLeft = 0f;
            AssertBars();
            AssertExpiry();
            AssertCounterfactual();
            AssertBossWatch();
        }

        void AssertTrue(string name, bool ok, string detail)
        {
            if (ok)
            {
                assertsPassed++;
                autotestLog.WriteLine("ASSERT pass " + name);
            }
            else
            {
                assertsFailed++;
                autotestLog.WriteLine("ASSERT fail " + name + " " + (detail ?? ""));
            }
        }

        static bool Near(float a, float b, float tol = 0.02f) => Mathf.Abs(a - b) <= tol;

        void Sim(float seconds)
        {
            float left = seconds;
            while (left > 0.00001f)
            {
                float dt = left > 0.05f ? 0.05f : left;
                Simulate(dt);
                left -= dt;
            }
        }

        void PlacePlayer(Vector2 p)
        {
            player.pos = p;
            player.t.position = p;
        }

        void ReadyPlayer(Vector2 move)
        {
            PlacePlayer(Vector2.zero);
            player.fuel = Player.MaxFuel;
            player.dashGap = 0f;
            player.dashTimeLeft = 0f;
            player.hurtLockout = 0f;
            player.overdriveLeft = 0f;
            autoMove = move;
            autoAim = new Vector2(30f, 0f);
            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(30f, 0f);
        }

        Enemy SpawnDummy(EnemyKind kind, Vector2 pos, float hp = 1000f)
        {
            SpawnEnemy(kind, pos);
            var e = enemies[enemies.Count - 1];
            e.maxHp = hp;
            e.hp = hp;
            e.speed = 0f;
            e.xp = 0;
            e.shootCooldown = 1000f;
            LayoutBar(e);
            return e;
        }

        Projectile FireFresh(Weapon w)
        {
            int before = projectiles.Count;
            float saved = player.stats.fireRateMult;
            float savedOd = player.overdriveLeft;
            player.stats.fireRateMult = 1f;
            player.overdriveLeft = 0f;
            w.Tick(1f, player, this);
            player.stats.fireRateMult = saved;
            player.overdriveLeft = savedOd;
            if (projectiles.Count <= before) return null;
            return projectiles[projectiles.Count - 1];
        }

        void ClearProjectiles()
        {
            for (int i = projectiles.Count - 1; i >= 0; i--)
                Destroy(projectiles[i].t.gameObject);
            projectiles.Clear();
        }

        void DespawnAllEnemies()
        {
            for (int i = enemies.Count - 1; i >= 0; i--)
                Destroy(enemies[i].t.gameObject);
            enemies.Clear();
        }

        void CleanupFight()
        {
            DespawnAllEnemies();
            ClearProjectiles();
            bossWatch = false;
            HideTelegraphs();
            brandTimer = BrandEvery;
            fanTimer = FanEvery;
        }

        void BuildTableau()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(5f, 0f);
            player.fuel = Player.MaxFuel;
            player.hp = player.stats.maxHp;
            player.hurtLockout = 0f;
            player.overdriveLeft = 0f;
            autoMove = Vector2.zero;
            autoAim = new Vector2(5f, 0f);
            var pivot = player.t.Find("Cannons");
            if (pivot != null) pivot.rotation = Quaternion.identity;
            var e = SpawnDummy(EnemyKind.Normal, new Vector2(1.7f, 0.35f));
            e.sr.color = e.color;
            SpawnBullet(new Vector2(1.15f, -0.5f), Vector2.right, 0f, 10f, 16.5f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons, sprite: Art.CannonShot());
        }

        void AssertStills()
        {
            var bodyTr = player.t.Find("Body");
            var body = bodyTr != null ? bodyTr.GetComponent<SpriteRenderer>() : null;
            AssertTrue("still-mech", body != null && body.sprite == Art.Mech() && body.sprite.texture.width == 16 && body.sprite.pixelsPerUnit == 16f && body.sprite.texture.filterMode == FilterMode.Point && Near(body.bounds.size.x, 1f, 0.03f) && Near(body.bounds.size.y, 1f, 0.03f), body == null ? "missing" : "w " + body.bounds.size.x);
            AssertTrue("still-mech-cyan", body != null && body.color.b > 0.8f && body.color.r < 0.55f, body == null ? "missing" : body.color.ToString());

            var guns = player.t.Find("Cannons");
            bool gunsOk = guns != null && guns.childCount == 2;
            if (gunsOk)
            {
                for (int i = 0; i < guns.childCount; i++)
                {
                    var sr = guns.GetChild(i).GetComponent<SpriteRenderer>();
                    if (sr == null || sr.sprite != Art.TwinGun() || sr.sprite.texture.width != 10 || sr.sprite.texture.height != 4 || sr.sprite.pixelsPerUnit != 16f || sr.sprite.texture.filterMode != FilterMode.Point || !Near(sr.bounds.size.x, 0.625f, 0.03f) || !Near(sr.bounds.size.y, 0.25f, 0.03f))
                        gunsOk = false;
                }
            }
            AssertTrue("still-guns", gunsOk, guns == null ? "missing" : "children " + guns.childCount);

            Enemy normal = null;
            for (int i = 0; i < enemies.Count; i++)
                if (enemies[i].kind == EnemyKind.Normal) normal = enemies[i];
            AssertTrue("still-enemy", normal != null && normal.sr.sprite == Art.NormalEnemy() && normal.sr.sprite.texture.width == 16 && normal.sr.sprite.pixelsPerUnit == 16f && normal.sr.sprite.texture.filterMode == FilterMode.Point && Near(normal.sr.bounds.size.x, 0.8f, 0.03f), normal == null ? "missing" : "w " + normal.sr.bounds.size.x);
            AssertTrue("still-enemy-red", normal != null && normal.sr.color.r > 0.7f && normal.sr.color.g < 0.45f, normal == null ? "missing" : normal.sr.color.ToString());

            Projectile shot = projectiles.Count > 0 ? projectiles[0] : null;
            var shotSr = shot != null ? shot.t.GetComponent<SpriteRenderer>() : null;
            AssertTrue("still-shot", shotSr != null && shotSr.sprite == Art.CannonShot() && shotSr.sprite.texture.width == 8 && shotSr.sprite.texture.height == 8 && shotSr.sprite.pixelsPerUnit == 16f && shotSr.sprite.texture.filterMode == FilterMode.Point && Near(shotSr.bounds.size.x, 0.35f, 0.03f) && shot.radius == 0.175f, shotSr == null ? "missing" : "w " + shotSr.bounds.size.x);
            AssertTrue("still-shot-yellow", shotSr != null && shotSr.color.r > 0.9f && shotSr.color.g > 0.8f && shotSr.color.b < 0.7f, shotSr == null ? "missing" : shotSr.color.ToString());
        }

        void AssertGeometry()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            autoMove = Vector2.zero;
            var hit = SpawnDummy(EnemyKind.Normal, new Vector2(5f, 0f));
            float hp0 = hit.hp;
            SpawnBullet(new Vector2(3f, 0f), Vector2.right, 120f, 10f, 30f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            float endDist = Vector2.Distance(new Vector2(9f, 0f), new Vector2(5f, 0f));
            AssertTrue("swept-end-past", endDist > hit.radius + 0.175f, "endDist " + endDist);
            AssertTrue("swept-hit", Near(hit.hp, hp0 - 10f, 0.01f), "hp " + hit.hp);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            var close = SpawnDummy(EnemyKind.Normal, new Vector2(5f, 0.75f));
            float closeHp = close.hp;
            int close0 = weaponStats[(int)WeaponId.Cannons].closePasses;
            int hits0 = weaponStats[(int)WeaponId.Cannons].hits;
            SpawnBullet(new Vector2(3f, 0f), Vector2.right, 120f, 10f, 30f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            AssertTrue("close-pass", close.hp == closeHp && weaponStats[(int)WeaponId.Cannons].closePasses == close0 + 1 && weaponStats[(int)WeaponId.Cannons].hits == hits0, "hp " + close.hp + " close " + weaponStats[(int)WeaponId.Cannons].closePasses);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            var far = SpawnDummy(EnemyKind.Normal, new Vector2(5f, 1.1f));
            float farHp = far.hp;
            int farClose = weaponStats[(int)WeaponId.Cannons].closePasses;
            SpawnBullet(new Vector2(3f, 0f), Vector2.right, 120f, 10f, 30f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            AssertTrue("far-pass", far.hp == farHp && weaponStats[(int)WeaponId.Cannons].closePasses == farClose, "hp " + far.hp + " close " + weaponStats[(int)WeaponId.Cannons].closePasses);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            var once = SpawnDummy(EnemyKind.Normal, new Vector2(5f, 0f));
            float onceHp = once.hp;
            SpawnBullet(new Vector2(5f, 0f), Vector2.right, 1f, 10f, 30f, 5, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            Simulate(0.05f);
            AssertTrue("hit-once", Near(once.hp, onceHp - 10f, 0.01f), "hp " + once.hp);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            var first = SpawnDummy(EnemyKind.Normal, new Vector2(4f, 0f));
            var second = SpawnDummy(EnemyKind.Normal, new Vector2(6f, 0f));
            var third = SpawnDummy(EnemyKind.Normal, new Vector2(8f, 0f));
            float h1 = first.hp, h2 = second.hp, h3 = third.hp;
            SpawnBullet(new Vector2(1f, 0f), Vector2.right, 220f, 10f, 40f, 1, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            AssertTrue("pierce-second", Near(first.hp, h1 - 10f, 0.01f) && Near(second.hp, h2 - 10f, 0.01f), "hp " + first.hp + " " + second.hp);
            AssertTrue("pierce-third", third.hp == h3, "hp " + third.hp);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            var primary = SpawnDummy(EnemyKind.Normal, new Vector2(5f, 0f));
            var witness = SpawnDummy(EnemyKind.Normal, new Vector2(4.4f, 1f));
            float pHp = primary.hp, wHp = witness.hp;
            int blasts = explodeCount;
            SpawnBullet(new Vector2(3f, 0f), Vector2.right, 120f, 10f, 40f, 0, 0.2f, new Color(1f, 0.5f, 0.3f), 0.4f, 0.8f, source: WeaponId.Bolter);
            Simulate(0.05f);
            AssertTrue("explosive-contact", Near(lastExplodePos.x, 4.4f, 0.05f) && Near(lastExplodePos.y, 0f, 0.05f) && explodeCount == blasts + 1, "pos " + lastExplodePos + " blasts " + (explodeCount - blasts));
            AssertTrue("explosive-bodies", Near(primary.hp, pHp - 10f, 0.01f) && Near(witness.hp, wHp - 10f, 0.01f), "hp " + primary.hp + " " + witness.hp);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            blasts = explodeCount;
            SpawnBullet(new Vector2(0f, 30f), Vector2.right, 200f, 40f, 4f, 0, 0.275f, new Color(1f, 0.35f, 0.2f), 0.55f, 2f, true, source: WeaponId.Rocket);
            Simulate(0.05f);
            AssertTrue("rocket-end", Near(lastExplodePos.x, 4f, 0.02f) && Near(lastExplodePos.y, 30f, 0.02f) && explodeCount == blasts + 1, "pos " + lastExplodePos);
        }

        void AssertTravel()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(100f, 0f);
            ClearProjectiles();

            var cannon = FireFresh(new Cannons());
            AssertTrue("travel-cannons", cannon != null && cannon.spawnRange == 16.5f && cannon.distanceLeft == 16.5f, cannon == null ? "missing" : "travel " + cannon.spawnRange);
            AssertTrue("radius-cannons", cannon != null && cannon.radius == 0.175f, cannon == null ? "missing" : "r " + cannon.radius);
            AssertTrue("draw-cannons", cannon != null && Near(cannon.t.localScale.x, 0.7f, 0.001f), cannon == null ? "missing" : "scale " + cannon.t.localScale.x);
            AssertTrue("sprite-cannons", cannon != null && cannon.t.GetComponent<SpriteRenderer>().sprite == Art.CannonShot(), "sprite");
            AssertTrue("cannon-stat", new Cannons().Stats(1).Contains("travel range 16.5"), new Cannons().Stats(1));
            pierceBeforeCannon = cannon != null ? cannon.pierce : -999;

            ClearProjectiles();
            var sniper = FireFresh(new Sniper());
            AssertTrue("travel-sniper", sniper != null && sniper.spawnRange == 24f, sniper == null ? "missing" : "travel " + sniper.spawnRange);
            AssertTrue("radius-sniper", sniper != null && sniper.radius == 0.15f, sniper == null ? "missing" : "r " + sniper.radius);
            AssertTrue("draw-sniper", sniper != null && Near(sniper.t.localScale.x, 0.6f, 0.001f) && sniper.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), sniper == null ? "missing" : "scale " + sniper.t.localScale.x);
            AssertTrue("sniper-stat", new Sniper().Stats(1).Contains("travel range 24"), new Sniper().Stats(1));
            pierceBeforeSniper = sniper != null ? sniper.pierce : -999;

            ClearProjectiles();
            var mini = FireFresh(new Minigun());
            AssertTrue("travel-minigun", mini != null && mini.spawnRange == 13.5f, mini == null ? "missing" : "travel " + mini.spawnRange);
            AssertTrue("radius-minigun", mini != null && mini.radius == 0.11f, mini == null ? "missing" : "r " + mini.radius);
            AssertTrue("draw-minigun", mini != null && Near(mini.t.localScale.x, 0.44f, 0.001f) && mini.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), mini == null ? "missing" : "scale " + mini.t.localScale.x);
            AssertTrue("minigun-stat", new Minigun().Stats(1).Contains("travel range 13.5"), new Minigun().Stats(1));
            pierceBeforeMinigun = mini != null ? mini.pierce : -999;

            ClearProjectiles();
            var bolter = FireFresh(new Bolter());
            AssertTrue("travel-bolter", bolter != null && bolter.spawnRange == 18f, bolter == null ? "missing" : "travel " + bolter.spawnRange);
            AssertTrue("radius-bolter", bolter != null && bolter.radius == 0.2f, bolter == null ? "missing" : "r " + bolter.radius);
            AssertTrue("draw-bolter", bolter != null && Near(bolter.t.localScale.x, 0.8f, 0.001f) && bolter.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), bolter == null ? "missing" : "scale " + bolter.t.localScale.x);
            AssertTrue("bolter-stat", new Bolter().Stats(1).Contains("travel range 18"), new Bolter().Stats(1));
            pierceBeforeBolter = bolter != null ? bolter.pierce : -999;

            ClearProjectiles();
            player.aimPoint = new Vector2(100f, 0f);
            player.aimDir = Vector2.right;
            var rocketFar = FireFresh(new RocketLauncher());
            AssertTrue("clamp-far", rocketFar != null && rocketFar.spawnRange == 14f && rocketFar.explodeAtEnd, rocketFar == null ? "missing" : "travel " + rocketFar.spawnRange);
            AssertTrue("radius-rocket", rocketFar != null && rocketFar.radius == 0.275f, rocketFar == null ? "missing" : "r " + rocketFar.radius);
            AssertTrue("draw-rocket", rocketFar != null && Near(rocketFar.t.localScale.x, 1.1f, 0.001f) && rocketFar.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), rocketFar == null ? "missing" : "scale " + rocketFar.t.localScale.x);
            AssertTrue("rocket-stat", new RocketLauncher().Stats(1).Contains("detonation range 2-14"), new RocketLauncher().Stats(1));
            pierceBeforeRocket = rocketFar != null ? rocketFar.pierce : -999;

            ClearProjectiles();
            player.aimPoint = new Vector2(0.5f, 0f);
            player.aimDir = Vector2.right;
            var rocketNear = FireFresh(new RocketLauncher());
            AssertTrue("clamp-near", rocketNear != null && rocketNear.spawnRange == 2f, rocketNear == null ? "missing" : "travel " + rocketNear.spawnRange);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            autoMove = Vector2.zero;
            SpawnEnemy(EnemyKind.Ranged, new Vector2(5f, 0f));
            var ranged = enemies[enemies.Count - 1];
            ranged.speed = 0f;
            ranged.shootCooldown = 0f;
            ranged.xp = 0;
            ClearProjectiles();
            Simulate(0.05f);
            Projectile enemyShot = null;
            for (int i = 0; i < projectiles.Count; i++)
                if (projectiles[i].hostile) enemyShot = projectiles[i];
            AssertTrue("travel-enemy", enemyShot != null && enemyShot.spawnRange == 14f, enemyShot == null ? "missing" : "travel " + enemyShot.spawnRange);
            AssertTrue("radius-enemy", enemyShot != null && enemyShot.radius == 0.15f, enemyShot == null ? "missing" : "r " + enemyShot.radius);
            AssertTrue("draw-enemy", enemyShot != null && Near(enemyShot.t.localScale.x, 0.7f, 0.001f) && enemyShot.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), enemyShot == null ? "missing" : "scale " + enemyShot.t.localScale.x);
            CleanupFight();
        }

        void AssertFuel()
        {
            CleanupFight();
            ReadyPlayer(Vector2.zero);
            autotestSpace = true;
            Simulate(0.05f);
            AssertTrue("dash-needs-walk", player.dashTimeLeft <= 0f && player.fuel >= Player.MaxFuel - 0.001f, "fuel " + player.fuel + " t " + player.dashTimeLeft);

            ReadyPlayer(Vector2.right);
            autotestSpace = true;
            Simulate(0.05f);
            AssertTrue("fuel-spend", Near(player.fuel, 1f, 0.001f), "fuel " + player.fuel);
            AssertTrue("dash-started", player.dashTimeLeft > 0f, "t " + player.dashTimeLeft);

            autotestSpace = true;
            float fuelMid = player.fuel;
            Simulate(0.05f);
            AssertTrue("dash-gap", player.dashTimeLeft > 0f && player.fuel > fuelMid && player.fuel < fuelMid + 0.05f, "fuel " + player.fuel);

            Simulate(0.02f);
            AssertTrue("dash-distance", Near(player.pos.x, 2.5f, 0.02f), "x " + player.pos.x);
            AssertTrue("dash-no-lockout", player.hurtLockout <= 0f, "lock " + player.hurtLockout);

            Sim(0.90f);
            autotestSpace = true;
            float beforeFail = player.fuel;
            Simulate(0.02f);
            AssertTrue("dash-gap-holds", player.fuel > beforeFail - 0.001f && player.dashGap > 0f, "fuel " + player.fuel + " gap " + player.dashGap);

            autotestSpace = true;
            float beforeOk = player.fuel;
            Simulate(0.02f);
            AssertTrue("dash-after-gap", player.dashTimeLeft > 0.05f && player.fuel < beforeOk - 0.5f, "fuel " + player.fuel + " t " + player.dashTimeLeft);

            ReadyPlayer(Vector2.right);
            player.fuel = 0.5f;
            player.dashGap = 0f;
            autotestSpace = true;
            Simulate(0.05f);
            AssertTrue("fuel-low", player.dashTimeLeft <= 0f && player.fuel < 1f, "fuel " + player.fuel);

            ReadyPlayer(Vector2.zero);
            player.fuel = 0f;
            Sim(8f);
            AssertTrue("fuel-8s", Near(player.fuel, 1f, 0.02f), "fuel " + player.fuel);
            Sim(8f);
            AssertTrue("fuel-16s", Near(player.fuel, 2f, 0.02f), "fuel " + player.fuel);

            player.fuel = 0f;
            player.overdriveLeft = 8f;
            Sim(8f);
            AssertTrue("overdrive-fuel", Near(player.fuel, 1f, 0.02f), "fuel " + player.fuel);
            player.overdriveLeft = 0f;

            ReadyPlayer(Vector2.right);
            player.ultCharge = player.ultCost;
            autotestSpace = true;
            Simulate(0.05f);
            AssertTrue("space-not-ult", player.overdriveLeft <= 0f && player.dashTimeLeft > 0f, "od " + player.overdriveLeft);

            ReadyPlayer(Vector2.zero);
            player.ultCharge = player.ultCost;
            autotestUlt = true;
            Simulate(0.05f);
            AssertTrue("mouse-ult", player.OverdriveActive && player.overdriveLeft > 7.9f && player.overdriveLeft <= 8f, "od " + player.overdriveLeft);
            player.overdriveLeft = 0f;

            CleanupFight();
            ReadyPlayer(Vector2.right);
            var body = SpawnDummy(EnemyKind.Normal, new Vector2(1.2f, 0f));
            body.contactDamage = 8f;
            float d0 = player.damageTaken;
            float hp0 = player.hp;
            autotestSpace = true;
            Sim(0.12f);
            AssertTrue("dash-contact", Near(player.damageTaken - d0, 8f, 0.01f), "dmg " + (player.damageTaken - d0));
            AssertTrue("dash-contact-hp", player.hp == hp0, "hp " + player.hp);
            CleanupFight();
            autoMove = Vector2.zero;
        }

        Enemy SpawnStillBoss()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            player.hurtLockout = 0f;
            player.stats.fireRateMult = 0f;
            player.overdriveLeft = 0f;
            autoMove = Vector2.zero;
            autoAim = new Vector2(30f, 0f);
            var boss = SpawnDummy(EnemyKind.Boss, new Vector2(8f, 0f));
            boss.contactDamage = 40f;
            return boss;
        }

        void AssertBrandFan()
        {
            SpawnStillBoss();
            int guard = 0;
            while (!brandActive && guard++ < 10) Simulate(0.05f);
            AssertTrue("brand-locked", brandActive, "wind " + brandWind);
            PlacePlayer(new Vector2(6f, 6f));
            float outside = player.damageTaken;
            guard = 0;
            while (brandActive && guard++ < 40) Simulate(0.05f);
            AssertTrue("brand-outside", !brandActive && player.damageTaken == outside, "dmg " + (player.damageTaken - outside) + " active " + brandActive);

            SpawnStillBoss();
            guard = 0;
            while (!brandActive && guard++ < 10) Simulate(0.05f);
            float inside = player.damageTaken;
            float hp0 = player.hp;
            guard = 0;
            while (brandActive && guard++ < 40) Simulate(0.05f);
            AssertTrue("brand-inside", Near(player.damageTaken - inside, 25f, 0.01f), "dmg " + (player.damageTaken - inside));
            AssertTrue("brand-inside-hp", player.hp == hp0, "hp " + player.hp);

            SpawnStillBoss();
            guard = 0;
            while (!brandActive && guard++ < 10) Simulate(0.05f);
            guard = 0;
            while (brandActive && brandWind < 0.75f - 0.051f && guard++ < 40) Simulate(0.05f);
            player.hurtLockout = 0f;
            ClearProjectiles();
            SpawnBullet(new Vector2(-0.15f, 0f), Vector2.right, 5f, 10f, 16f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            float both = player.damageTaken;
            Simulate(0.05f);
            AssertTrue("brand-fan-once", Near(player.damageTaken - both, 25f, 0.01f), "dmg " + (player.damageTaken - both));

            SpawnStillBoss();
            ClearProjectiles();
            guard = 0;
            int seen = 0;
            while (seen < 5 && guard++ < 40)
            {
                Simulate(0.05f);
                seen = 0;
                for (int i = 0; i < projectiles.Count; i++)
                    if (projectiles[i].hostile && !projectiles[i].dead) seen++;
            }
            var fanShots = new List<Projectile>();
            for (int i = 0; i < projectiles.Count; i++)
                if (projectiles[i].hostile) fanShots.Add(projectiles[i]);
            AssertTrue("fan-count", fanShots.Count == 5, "count " + fanShots.Count);
            bool fanOk = fanShots.Count == 5;
            if (fanOk)
            {
                float ang = Vector2.Angle(fanShots[0].vel, fanShots[4].vel);
                if (!Near(ang, 80f, 0.5f)) fanOk = false;
                for (int i = 0; i < fanShots.Count; i++)
                {
                    var s = fanShots[i];
                    var sr = s.t.GetComponent<SpriteRenderer>();
                    if (s.spawnRange != 16f || s.damage != 10f || s.radius != 0.15f || !Near(s.vel.magnitude, 16f, 0.05f) || !Near(s.t.localScale.x, 0.7f, 0.001f))
                        fanOk = false;
                    if (sr == null || !Near(sr.color.r, 1f, 0.01f) || !Near(sr.color.g, 0.3f, 0.01f) || !Near(sr.color.b, 0.8f, 0.01f))
                        fanOk = false;
                }
            }
            AssertTrue("fan-shot", fanOk, fanShots.Count == 5 ? "ang " + Vector2.Angle(fanShots[0].vel, fanShots[4].vel) : "count " + fanShots.Count);

            CleanupFight();
            PlacePlayer(Vector2.zero);
            player.hurtLockout = 0f;
            autoMove = Vector2.zero;
            ClearProjectiles();
            float d0 = player.damageTaken;
            SpawnBullet(new Vector2(-0.2f, 0f), Vector2.right, 20f, 10f, 16f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            SpawnBullet(new Vector2(-0.2f, 0.05f), Vector2.right, 20f, 10f, 16f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            Simulate(0.05f);
            AssertTrue("fan-lockout", Near(player.damageTaken - d0, 10f, 0.01f), "dmg " + (player.damageTaken - d0));
            AssertTrue("hurt-lockout", Near(player.hurtLockout, 0.4f, 0.001f), "lock " + player.hurtLockout);
            CleanupFight();
        }

        void AssertPierce()
        {
            UpgradeOption found = null;
            int rolls = 0;
            var rollRng = new System.Random(1);
            for (int i = 0; i < 200 && found == null; i++)
            {
                rolls++;
                var opts = Upgrades.Roll(player, rollRng);
                found = opts.Find(o => o.title == "Pierce");
            }
            AssertTrue("pierce-offer", found != null, "rolls " + rolls);
            AssertTrue("pierce-title", found != null && found.title == "Pierce", found == null ? "missing" : found.title);
            int again = 0;
            for (int i = 0; i < 40; i++)
            {
                var opts = Upgrades.Roll(player, rollRng);
                if (opts.Exists(o => o.title == "Pierce")) again++;
            }
            AssertTrue("pierce-once", again == 0, "again " + again);
            float fuelBefore = player.fuel;
            if (found != null) found.apply(player);
            AssertTrue("pierce-fuel", Near(player.fuel, fuelBefore, 0.001f), "fuel " + player.fuel);
            AssertTrue("pierce-bonus", player.pierceBonus == 1 && player.pierceTaken, "bonus " + player.pierceBonus);

            PlacePlayer(Vector2.zero);
            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(100f, 0f);
            ClearProjectiles();
            var cannon = FireFresh(new Cannons());
            var sniper = FireFresh(new Sniper());
            var mini = FireFresh(new Minigun());
            var bolter = FireFresh(new Bolter());
            var rocket = FireFresh(new RocketLauncher());
            AssertTrue("pierce-cannon", cannon != null && cannon.pierce == pierceBeforeCannon + 1, cannon == null ? "missing" : cannon.pierce + " before " + pierceBeforeCannon);
            AssertTrue("pierce-sniper", sniper != null && sniper.pierce == pierceBeforeSniper + 1, sniper == null ? "missing" : sniper.pierce + " before " + pierceBeforeSniper);
            AssertTrue("pierce-minigun", mini != null && mini.pierce == pierceBeforeMinigun + 1, mini == null ? "missing" : mini.pierce + " before " + pierceBeforeMinigun);
            AssertTrue("pierce-bolter", bolter != null && bolter.pierce == pierceBeforeBolter, bolter == null ? "missing" : bolter.pierce.ToString());
            AssertTrue("pierce-rocket", rocket != null && rocket.pierce == pierceBeforeRocket, rocket == null ? "missing" : rocket.pierce.ToString());
            if (found != null) found.apply(player);
            AssertTrue("pierce-no-stack", player.pierceBonus == 1, "bonus " + player.pierceBonus);
            ClearProjectiles();
        }

        void AssertUpgradesKeepFuel()
        {
            player.fuel = 1.25f;
            var rollRng = new System.Random(2);
            for (int n = 0; n < 25; n++)
            {
                var opts = Upgrades.Roll(player, rollRng);
                for (int i = 0; i < opts.Count; i++) opts[i].apply(player);
            }
            AssertTrue("upgrades-fuel", Near(player.fuel, 1.25f, 0.001f), "fuel " + player.fuel);
        }

        void AssertBars()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            autoMove = Vector2.zero;
            player.stats.fireRateMult = 0f;
            var normal = SpawnDummy(EnemyKind.Normal, new Vector2(12f, 3f));
            var ranged = SpawnDummy(EnemyKind.Ranged, new Vector2(12f, 1f));
            var elite = SpawnDummy(EnemyKind.Elite, new Vector2(12f, -1f));
            var boss = SpawnDummy(EnemyKind.Boss, new Vector2(12f, -4f));
            AssertTrue("normal-bar", normal.barFill == null, "");
            AssertTrue("ranged-bar", ranged.barFill == null, "");
            AssertTrue("elite-bar", elite.barFill != null && elite.barBg != null && elite.barFill.parent == elite.t, "");
            AssertTrue("elite-below", elite.barFill != null && elite.barFill.position.y < elite.pos.y, elite.barFill == null ? "missing" : "y " + elite.barFill.position.y);
            AssertTrue("boss-bar", boss.barFill != null && boss.barFill.parent == boss.t, "");
            AssertTrue("boss-bar-above", boss.barFill != null && boss.barFill.position.y > boss.pos.y, boss.barFill == null ? "missing" : "y " + boss.barFill.position.y);
            AssertTrue("boss-bar-wider", boss.barWidth > elite.barWidth, boss.barWidth + " vs " + elite.barWidth);
            AssertTrue("sprite-normal", normal.sr.sprite == Art.NormalEnemy(), "");
            AssertTrue("sprite-elite", elite.sr.sprite == Art.Square(), "");
            AssertTrue("sprite-ranged", ranged.sr.sprite == Art.Diamond(), "");
            AssertTrue("sprite-boss", boss.sr.sprite == Art.Circle(), "");
            float full = elite.barFill.lossyScale.x;
            elite.hp = elite.maxHp * 0.5f;
            Simulate(0.05f);
            AssertTrue("elite-fill", elite.barFill != null && Near(elite.barFill.lossyScale.x, full * 0.5f, Mathf.Max(0.05f, full * 0.1f)), "fill " + elite.barFill.lossyScale.x + " full " + full);
            CleanupFight();
        }

        void AssertExpiry()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            player.stats.fireRateMult = 0f;
            autoMove = Vector2.zero;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            int before = weaponStats[(int)WeaponId.Cannons].inViewExpiries;
            SpawnBullet(Vector2.zero, Vector2.right, 100f, 1f, 1f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            AssertTrue("expiry-in-view", weaponStats[(int)WeaponId.Cannons].inViewExpiries == before + 1, "n " + weaponStats[(int)WeaponId.Cannons].inViewExpiries);

            float halfW = cam.orthographicSize * cam.aspect;
            int mid = weaponStats[(int)WeaponId.Cannons].inViewExpiries;
            SpawnBullet(new Vector2(halfW + 4f, 0f), Vector2.right, 100f, 1f, 1f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
            Simulate(0.05f);
            AssertTrue("expiry-outside", weaponStats[(int)WeaponId.Cannons].inViewExpiries == mid, "n " + weaponStats[(int)WeaponId.Cannons].inViewExpiries);
            CleanupFight();
        }

        void AssertCounterfactual()
        {
            CleanupFight();
            PlacePlayer(new Vector2(0f, 0.56f));
            player.hurtLockout = 0f;
            autoMove = Vector2.zero;
            int c0 = enemyDrawnRadiusHits;
            float d0 = player.damageTaken;
            int close0 = enemyStats.closePasses;
            SpawnBullet(new Vector2(-2f, 0f), Vector2.right, 200f, 10f, 30f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            Simulate(0.05f);
            AssertTrue("counterfactual-graze", player.damageTaken == d0 && enemyDrawnRadiusHits == c0 + 1, "dmg " + (player.damageTaken - d0) + " cf " + enemyDrawnRadiusHits);
            AssertTrue("counterfactual-close", enemyStats.closePasses == close0 + 1, "close " + enemyStats.closePasses);

            ClearProjectiles();
            PlacePlayer(Vector2.zero);
            player.hurtLockout = 0f;
            c0 = enemyDrawnRadiusHits;
            d0 = player.damageTaken;
            SpawnBullet(new Vector2(-2f, 0f), Vector2.right, 200f, 10f, 30f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            Simulate(0.05f);
            AssertTrue("counterfactual-hit", Near(player.damageTaken - d0, 10f, 0.01f) && enemyDrawnRadiusHits == c0 + 1, "dmg " + (player.damageTaken - d0) + " cf " + enemyDrawnRadiusHits);
            CleanupFight();
        }

        void AssertBossWatch()
        {
            CleanupFight();
            PlacePlayer(Vector2.zero);
            autoMove = Vector2.zero;
            autoAim = new Vector2(30f, 0f);
            player.stats.fireRateMult = 0f;
            player.overdriveLeft = 0f;
            player.hurtLockout = 0f;
            int killsBefore = kills;
            float timeBefore = gameTime;
            player.fuel = 0.4f;
            SpawnDummy(EnemyKind.Normal, new Vector2(6f, 2f));
            SpawnDummy(EnemyKind.Elite, new Vector2(6f, -2f));
            AssertTrue("boss-setup", enemies.Count >= 2, "count " + enemies.Count);

            SpawnTestBoss();
            AssertTrue("boss-clear", enemies.Count == 1 && enemies[0].kind == EnemyKind.Boss, "count " + enemies.Count);
            AssertTrue("boss-kills", kills == killsBefore, "kills " + kills);
            var boss = enemies.Count == 1 ? enemies[0] : null;
            AssertTrue("boss-hp", boss != null && boss.maxHp == 800f && boss.hp == 800f, boss == null ? "missing" : "hp " + boss.maxHp);
            AssertTrue("boss-speed", boss != null && boss.speed == 1.4f, boss == null ? "missing" : "speed " + boss.speed);
            AssertTrue("boss-radius", boss != null && boss.radius == 1.25f, boss == null ? "missing" : "r " + boss.radius);
            AssertTrue("boss-contact", boss != null && boss.contactDamage == 40f, boss == null ? "missing" : "contact " + boss.contactDamage);
            float dist = boss != null ? Vector2.Distance(boss.pos, player.pos) : -1f;
            AssertTrue("boss-distance", Near(dist, 8f, 0.05f), "dist " + dist);
            AssertTrue("boss-watch", bossWatch, "");
            AssertTrue("boss-no-fuel", Near(player.fuel, 0.4f, 0.001f), "fuel " + player.fuel);
            AssertTrue("boss-bar-life", boss != null && boss.barFill != null, "");

            if (boss != null)
            {
                float full = boss.barFill != null ? boss.barFill.lossyScale.x : 0f;
                boss.hp = 400f;
                Simulate(0.05f);
                AssertTrue("boss-bar-half", boss.barFill != null && Near(boss.barFill.lossyScale.x, full * 0.5f, Mathf.Max(0.05f, full * 0.1f)), boss.barFill == null ? "missing" : "fill " + boss.barFill.lossyScale.x);
            }
            else AssertTrue("boss-bar-half", false, "missing");
            AssertTrue("boss-clock", gameTime == timeBefore && phase == Phase.Playing, "t " + gameTime + " " + phase);

            SpawnTestBoss();
            AssertTrue("boss-second", enemies.Count == 1 && enemies[0] == boss && boss != null && boss.hp == 400f, "count " + enemies.Count + " hp " + (boss != null ? boss.hp : -1f));

            Sim(0.5f);
            AssertTrue("boss-clock-holds", gameTime == timeBefore && phase == Phase.Playing && bossWatch, "t " + gameTime + " " + phase);

            if (boss != null)
            {
                boss.xp = 0;
                boss.hp = 10f;
                SpawnBullet(boss.pos, Vector2.right, 10f, 50f, 8f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
                Simulate(0.05f);
            }
            AssertTrue("boss-dead", !BossAlive() && !bossWatch, "watch " + bossWatch);
            AssertTrue("boss-no-signal-yet", phase == Phase.Playing, phase.ToString());
            float resumed = gameTime;
            Simulate(0.5f);
            AssertTrue("boss-resume", Near(gameTime, resumed + 0.5f, 0.02f) && phase == Phase.Playing, "t " + gameTime + " " + phase);

            spawnsPaused = false;
            int spawned = enemies.Count;
            Sim(1f);
            AssertTrue("boss-spawn-resumes", enemies.Count > spawned, "enemies " + enemies.Count);
            spawnsPaused = true;

            CleanupFight();
            PlacePlayer(Vector2.zero);
            autoMove = Vector2.zero;
            player.stats.fireRateMult = 0f;
            SpawnTestBoss();
            gameTime = 600f;
            Sim(0.3f);
            AssertTrue("boss-signal-waits", phase == Phase.Playing && gameTime == 600f && bossWatch, phase + " t " + gameTime);
            var boss2 = LiveBoss();
            if (boss2 != null)
            {
                boss2.xp = 0;
                boss2.hp = 10f;
                SpawnBullet(boss2.pos, Vector2.right, 10f, 80f, 8f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, source: WeaponId.Cannons);
                Simulate(0.05f);
            }
            AssertTrue("boss-signal", phase == Phase.BossSignal, phase.ToString());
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
            autotestLog.WriteLine($"autotest done: {reason}. passed {assertsPassed} failed {assertsFailed}");
            autotest = false;
            autotestDrive = false;
            StartCoroutine(QuitAfterCapture());
        }

        System.Collections.IEnumerator QuitAfterCapture()
        {
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        // ---------------------------------------------------------------- test panel

        bool BossAlive() => LiveBoss() != null;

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
            if (BossAlive())
            {
                Notice("Boss already active.");
                return;
            }

            DespawnAllEnemies();
            bossWatch = true;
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
            GUI.Label(new Rect(0, 460, w, 30), "WASD move, mouse aim, weapons auto-fire, Space dash, Right Mouse overdrive, Esc pause", center);
        }

        void DrawUltSelect(float w, float h)
        {
            Fill(new Rect(0, 0, w, h), new Color(0, 0, 0, 0.85f));
            GUI.Label(new Rect(0, 60, w, 50), "SHARPSHOOTER", title);
            GUI.Label(new Rect(0, 115, w, 30), "Choose an ultimate", center);
            float cw = 340f, ch = 200f, gap = 30f;
            float x0 = (w - (cw * 2 + gap)) / 2f;
            if (GUI.Button(new Rect(x0, 180, cw, ch), "[1] OVERDRIVE\n\nFor 8 s: +50% damage, +75% fire rate, +30% move speed.\nCharges from kills. Press Right Mouse when full.", card))
                ChooseOverdrive();
            GUI.enabled = false;
            GUI.Button(new Rect(x0 + cw + gap, 180, cw, ch), "[2] SUPPLY CRATE\n\nCall in a free upgrade.\n\nNot in prototype.", card);
            GUI.enabled = true;
        }

        void DrawHud(float w, float h)
        {
            Fill(new Rect(0, 0, w, 10), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(0, 0, w * xp / Mathf.Max(1, xpToNext), 10), new Color(0.3f, 1f, 0.5f));

            Shadowed(new Rect(16, 16, 420, 24), $"Level {level}    Kills {kills}", body);
            var timeLabel = $"{FormatTime(gameTime)} / {FormatTime(BossTime)}";
            Shadowed(new Rect(0, 16, w, 30), timeLabel, new GUIStyle(center) { fontSize = 24, fontStyle = FontStyle.Bold });

            const float barW = 260f;
            Shadowed(new Rect(16, 42, barW, 18), $"HP {Mathf.CeilToInt(Mathf.Max(0, player.hp))} / {player.stats.maxHp:0}", small);
            Fill(new Rect(16, 62, barW, 14), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(16, 62, barW * Mathf.Clamp01(player.hp / player.stats.maxHp), 14), new Color(0.9f, 0.22f, 0.28f));
            Shadowed(new Rect(16, 84, barW, 18), $"Fuel {player.fuel:0.0}/{Player.MaxFuel:0}", small);
            Fill(new Rect(16, 104, barW, 14), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(16, 104, barW * Mathf.Clamp01(player.fuel / Player.MaxFuel), 14), new Color(0.2f, 0.95f, 1f));

            bool ready = player.ultCharge >= player.ultCost;
            string ultLabel = player.OverdriveActive ? $"OVERDRIVE {player.overdriveLeft:0.0}s" : ready ? "OVERDRIVE READY  Right Mouse" : "Overdrive";
            Shadowed(new Rect(16, h - 74, 420, 22), ultLabel, small);
            Fill(new Rect(16, h - 52, barW, 14), new Color(0, 0, 0, 0.6f));
            var ultColor = ready && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? Color.white : new Color(1f, 0.85f, 0.2f);
            float ultFill = player.OverdriveActive ? player.overdriveLeft / Player.OverdriveDuration : player.ultCharge / player.ultCost;
            Fill(new Rect(16, h - 52, barW * ultFill, 14), ultColor);

            float px = w - 330f;
            Fill(new Rect(px - 10, 50, 330, 30 + player.weapons.Count * 44), new Color(0, 0, 0, 0.45f));
            Shadowed(new Rect(px, 54, 320, 24), $"Weapons {player.weapons.Count}/{Player.MaxWeapons}", body);
            for (int i = 0; i < player.weapons.Count; i++)
            {
                var wpn = player.weapons[i];
                string extra = "";
                if (player.pierceBonus > 0 && (wpn.Id == WeaponId.Cannons || wpn.Id == WeaponId.Sniper || wpn.Id == WeaponId.Minigun))
                    extra = "  +" + player.pierceBonus + " Pierce";
                Shadowed(new Rect(px, 80 + i * 44, 320, 20), $"{wpn.Name}  Lv {wpn.level}", small);
                Shadowed(new Rect(px, 98 + i * 44, 320, 20), wpn.Stats(wpn.level) + extra, new GUIStyle(small) { fontSize = 12 });
            }

            if (!showDebug) return;
            var st = player.stats;
            string dbg =
                $"[F1] readout\n" +
                $"FPS {1f / smoothedDelta:0}   x{timeScaleSetting:0} speed\n" +
                $"Enemies {enemies.Count}/{MaxEnemies}  (normal {enemies.Count(e => e.kind == EnemyKind.Normal)}, ranged {enemies.Count(e => e.kind == EnemyKind.Ranged)}, elite {enemies.Count(e => e.kind == EnemyKind.Elite)}, boss {enemies.Count(e => e.kind == EnemyKind.Boss)})\n" +
                $"Shots {projectiles.Count}   Gems {gems.Count}\n" +
                $"Spawn rate {SpawnRate:0.0}/s   next swarm {FormatTime(nextWaveTime)}   next elite {FormatTime(nextEliteTime)}\n" +
                $"XP {xp}/{xpToNext}   Ult {player.ultCharge:0}/{player.ultCost:0}\n" +
                $"Dmg x{player.DamageMult:0.00}   Fire rate x{player.FireRateMult:0.00}   Move {player.MoveSpeed:0.0}   Magnet {st.pickupRadius:0.0}\n" +
                $"God mode {(player.godMode ? "ON" : "off")}   Damage taken {player.damageTaken:0}\n" +
                $"Fuel {player.fuel:0.00}/{Player.MaxFuel:0}   Dash gap {player.dashGap:0.00}\n";
            for (int i = 0; i < WeaponStatNames.Length && i < weaponStats.Length; i++)
                dbg += StatLine(WeaponStatNames[i], weaponStats[i]) + "\n";
            dbg += StatLine("Enemy shots", enemyStats) + "\n";
            dbg += $"Enemy shots that would Hit at drawn radius 0.175: {enemyDrawnRadiusHits}\n";
            dbg += "Space dash   Right Mouse overdrive\n";
            dbg += "F2 level up   F3 fill ult   F4 god mode   F5 game speed";
            float panelW = 500f;
            float panelH = 390f;
            float panelX = Mathf.Max(300f, w - panelW - 12f);
            float panelY = 300f;
            Fill(new Rect(panelX, panelY, panelW, panelH), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(panelX + 8, panelY + 6, panelW - 16, panelH - 12), dbg, new GUIStyle(small) { fontSize = 12, wordWrap = false });
        }

        static string StatLine(string name, ShotStats s)
        {
            float bps = s.fired == 0 ? 0f : (float)s.bodies / s.fired;
            return $"{name}  hits {s.hits}  close {s.closePasses}  in view {s.inViewExpiries}  bodies/shot {bps:0.00}";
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
