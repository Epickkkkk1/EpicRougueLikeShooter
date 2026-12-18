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

        const float MaxBodyRadius = BossRadius;
        const float ClosePassBand = 0.35f;
        const float EnemyShotHitRadius = 0.15f;
        const float EnemyShotDrawSize = 0.35f;
        const float EnemyShotDrawnRadius = EnemyShotDrawSize / 2f;
        static readonly Color HostileShotColor = new Color(1f, 0.3f, 0.8f);

        const float BrandRadius = 2.2f;
        const float BrandWait = 0.75f;
        const float BrandDamage = 25f;
        const float BrandInterval = 4.5f;
        const float FanDegrees = 80f;
        const int FanShots = 5;
        const float FanWait = 0.6f;
        const float FanShotSpeed = 16f;
        const float FanShotDamage = 10f;
        const float FanTravelRange = 16f;
        const float FanInterval = 5f;
        const int BrandDiscPixels = 32;
        const int FanWedgePixels = 64;
        static readonly Color BrandColor = new Color(1f, 0.45f, 0.2f, 0.75f);
        static readonly Color FanColor = new Color(1f, 0.3f, 0.8f, 0.6f);

        const float BossBarWidth = 3.2f, BossBarHeight = 0.26f, BossBarGap = 0.3f;
        const float EliteBarWidth = 1.4f, EliteBarHeight = 0.14f, EliteBarGap = 0.2f;
        static readonly Color BossBarColor = new Color(1f, 0.25f, 0.35f);
        static readonly Color EliteBarColor = new Color(0.8f, 0.55f, 1f);

        public static GameManager Instance { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            if (Instance == null) new GameObject("GameManager").AddComponent<GameManager>();
        }

        struct PathHit
        {
            public Enemy e;
            public float t;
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
        readonly List<Enemy> sweepTargets = new List<Enemy>();
        readonly List<PathHit> pathHits = new List<PathHit>();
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
        bool dashPressed;
        bool spawnsPaused;

        readonly Dictionary<WeaponId, ShotStats> shotStats = new Dictionary<WeaponId, ShotStats>();
        int enemyShots, enemyShotHits, enemyShotWouldHit, fanShotHits;
        int blasts;
        Vector2 lastBlastPos;

        bool bossWatch;
        float brandTimer, brandWaitLeft, fanTimer, fanWaitLeft;
        bool brandPending, fanPending;
        Vector2 brandCenter, fanApex, fanDir;
        SpriteRenderer brandMark, fanMark;
        int brandsLocked, brandsLanded, fanVolleys;

        bool autotest;
        string autotestDir;
        StreamWriter autotestLog;
        int autotestWaitFrames;
        float autotestNextLog;
        int autotestShot;
        readonly float[] autotestShotTimes = { 5f, 60f, 150f, 240f };
        bool autotestLevelShotTaken;
        Vector2 autoMove, autoAim;
        bool autoDash;
        bool lineupStarted, lineupActive;
        int lineupPass, lineupFail;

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
            brandMark = null;
            fanMark = null;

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
            bossWatch = false;
            ResetBossAttacks();
            ResetReadout();
            SetPhase(Phase.ClassSelect);
        }

        void ResetReadout()
        {
            shotStats.Clear();
            enemyShots = enemyShotHits = enemyShotWouldHit = fanShotHits = 0;
            blasts = 0;
            brandsLocked = brandsLanded = fanVolleys = 0;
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

        void Log(string text) => autotestLog?.WriteLine($"[{gameTime,6:0.0}s] {text}");

        ShotStats StatsFor(WeaponId id)
        {
            if (!shotStats.TryGetValue(id, out var s)) shotStats[id] = s = new ShotStats();
            return s;
        }

        // ---------------------------------------------------------------- update

        void Update()
        {
            smoothedDelta = Mathf.Lerp(smoothedDelta, Time.unscaledDeltaTime, 0.05f);
            HandleKeys();
            if (autotest) AutotestUpdate();

            if (phase == Phase.Playing && !lineupActive)
            {
                if (!autotest)
                {
                    if (Input.GetMouseButtonDown(1)) TryUltimate();
                    if (Input.GetKeyDown(KeyCode.Space)) dashPressed = true;
                }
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
            if (!bossWatch) gameTime += dt;

            Vector2 aim = autotest ? autoAim : (Vector2)cam.ScreenToWorldPoint(Input.mousePosition);
            Vector2 move = autotest ? autoMove : new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            bool dash = autotest ? autoDash : dashPressed;
            autoDash = false;
            dashPressed = false;
            player.Tick(dt, move, dash, aim, this);

            if (!bossWatch && !spawnsPaused) UpdateSpawning(dt);
            RebuildGrid();
            UpdateEnemies(dt);
            UpdateBossAttacks(dt);
            UpdateProjectiles(dt);
            UpdateGems(dt);
            UpdateFx(dt);
            ApplyFrames(dt);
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

        Enemy SpawnEnemy(EnemyKind kind, Vector2 pos)
        {
            float hpScale = 1f + gameTime / 60f * 0.35f;
            var e = new Enemy { kind = kind, pos = pos };
            Sprite sprite;
            float scale;
            switch (kind)
            {
                case EnemyKind.Elite:
                    e.maxHp = 160f; e.speed = 1.9f; e.radius = 0.8f; e.contactDamage = 20f; e.xp = 15;
                    e.color = new Color(0.65f, 0.3f, 0.9f); sprite = Art.EliteBody(); scale = 1.6f;
                    break;
                case EnemyKind.Ranged:
                    e.maxHp = 22f; e.speed = 2.3f; e.radius = 0.45f; e.contactDamage = 6f; e.xp = 3;
                    e.color = new Color(1f, 0.6f, 0.2f); sprite = Art.RangedBody(); scale = 0.9f;
                    e.shootCooldown = 1.5f + (float)rng.NextDouble();
                    break;
                case EnemyKind.Boss:
                    // The still is 1 unit wide, so scale 2.5 draws 2.5 across. Hit radius stays 1.25.
                    e.maxHp = 800f; e.speed = 1.4f; e.radius = BossRadius; e.contactDamage = 40f; e.xp = 15;
                    e.color = new Color(0.55f, 0f, 0.55f); sprite = Art.BossFront(); scale = BossRadius * 2f;
                    break;
                default:
                    e.maxHp = 10f; e.speed = 2.6f; e.radius = 0.4f; e.contactDamage = 8f; e.xp = 1;
                    e.color = new Color(0.85f, 0.25f, 0.25f); sprite = Art.NormalEnemy(); scale = 0.8f;
                    break;
            }
            if (kind != EnemyKind.Boss)
                e.maxHp *= hpScale;
            e.hp = e.maxHp;
            e.scale = scale;
            int order = kind == EnemyKind.Boss ? 11 : 10;
            e.sr = Art.MakeSprite(kind.ToString(), sprite, e.color, world, order, scale);
            e.t = e.sr.transform;
            e.t.position = pos;
            if (kind == EnemyKind.Boss)
            {
                AttachBar(e, "BossBar", BossBarWidth, BossBarHeight, e.radius + BossBarGap, BossBarColor);
                ResetBossAttacks();
            }
            else if (kind == EnemyKind.Elite)
            {
                AttachBar(e, "EliteBar", EliteBarWidth, EliteBarHeight, -(e.radius + EliteBarGap), EliteBarColor);
            }
            enemies.Add(e);
            return e;
        }

        // Bars are children of the body, so they move with it and are destroyed with it.
        void AttachBar(Enemy e, string name, float width, float height, float offsetY, Color fill)
        {
            e.barWidth = width;
            e.barBack = Art.MakeSprite(name, Art.Square(), new Color(0f, 0f, 0f, 0.75f), e.t, 26);
            e.barBack.transform.localPosition = new Vector3(0f, offsetY / e.scale, 0f);
            e.barBack.transform.localScale = new Vector3(width / e.scale, height / e.scale, 1f);
            e.barFill = Art.MakeSprite(name + "Fill", Art.Square(), fill, e.t, 27);
            e.barFill.transform.localPosition = new Vector3(0f, offsetY / e.scale, 0f);
            e.barFill.transform.localScale = new Vector3(width / e.scale, height * 0.7f / e.scale, 1f);
        }

        static void UpdateBar(Enemy e)
        {
            if (e.barFill == null) return;
            float w = e.barWidth * Mathf.Clamp01(e.hp / e.maxHp);
            var tf = e.barFill.transform;
            tf.localScale = new Vector3(w / e.scale, tf.localScale.y, 1f);
            tf.localPosition = new Vector3((w - e.barWidth) * 0.5f / e.scale, tf.localPosition.y, 0f);
        }

        static float BarFraction(Enemy e) => e.barFill.transform.localScale.x * e.scale / e.barWidth;

        public Projectile SpawnBullet(Vector2 from, Vector2 dir, float speed, float damage, float range, int pierce, float radius,
            Color color, float size, float explodeRadius = 0f, bool explodeAtEnd = false, bool hostile = false,
            WeaponId? source = null, Sprite sprite = null)
        {
            // Shot sprites are 0.5 units across, so scale size * 2 draws a circle of diameter size.
            var sr = Art.MakeSprite(hostile ? "EnemyShot" : "Shot", sprite != null ? sprite : Art.Circle(8), color, world, hostile ? 15 : 12, size * 2f);
            var d = dir.normalized;
            sr.transform.SetPositionAndRotation(from, Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg));
            var p = new Projectile
            {
                t = sr.transform,
                pos = from,
                origin = from,
                vel = d * speed,
                damage = damage,
                distanceLeft = range,
                pierce = pierce,
                radius = radius,
                explodeRadius = explodeRadius,
                explodeAtEnd = explodeAtEnd,
                hostile = hostile,
                source = source
            };
            projectiles.Add(p);
            if (hostile) enemyShots++;
            else if (source.HasValue) StatsFor(source.Value).shots++;
            return p;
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

        void Query(Vector2 p, float r, List<Enemy> results) => QueryBox(p - new Vector2(r, r), p + new Vector2(r, r), results);

        void QuerySegment(Vector2 a, Vector2 b, float margin, List<Enemy> results) =>
            QueryBox(Vector2.Min(a, b) - new Vector2(margin, margin), Vector2.Max(a, b) + new Vector2(margin, margin), results);

        void QueryBox(Vector2 min, Vector2 max, List<Enemy> results)
        {
            results.Clear();
            int x0 = Mathf.FloorToInt(min.x / CellSize), x1 = Mathf.FloorToInt(max.x / CellSize);
            int y0 = Mathf.FloorToInt(min.y / CellSize), y1 = Mathf.FloorToInt(max.y / CellSize);
            for (int x = x0; x <= x1; x++)
            for (int y = y0; y <= y1; y++)
                if (grid.TryGetValue(CellKey(x, y), out var list))
                    results.AddRange(list);
        }

        // First t in [0, 1] where a circle moving from `from` along `path` comes within `reach` of `center`.
        static bool SweepCircle(Vector2 from, Vector2 path, Vector2 center, float reach, out float t)
        {
            t = 0f;
            var f = from - center;
            float c = f.sqrMagnitude - reach * reach;
            if (c <= 0f) return true;
            float a = path.sqrMagnitude;
            if (a < 1e-12f) return false;
            float b = Vector2.Dot(f, path);
            float disc = b * b - a * c;
            if (disc < 0f) return false;
            t = (-b - Mathf.Sqrt(disc)) / a;
            return t >= 0f && t <= 1f;
        }

        static float SegmentDistance(Vector2 from, Vector2 path, Vector2 point)
        {
            float a = path.sqrMagnitude;
            float t = a < 1e-12f ? 0f : Mathf.Clamp01(Vector2.Dot(point - from, path) / a);
            return Vector2.Distance(from + path * t, point);
        }

        bool InView(Vector2 p)
        {
            float halfH = cam.orthographicSize, halfW = halfH * cam.aspect;
            var c = (Vector2)cam.transform.position;
            return Mathf.Abs(p.x - c.x) <= halfW && Mathf.Abs(p.y - c.y) <= halfH;
        }

        void UpdateEnemies(float dt)
        {
            var mechFrom = player.prevPos;
            var mechPath = player.pos - player.prevPos;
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
                        SpawnBullet(e.pos + dir * 0.5f, dir, 7f, 10f, 14f, 0, EnemyShotHitRadius, HostileShotColor, EnemyShotDrawSize, hostile: true);
                    }
                }
                else
                {
                    vel = dir * e.speed;
                }
                e.facingVel = vel;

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

                // The mech's whole step counts, so a body touched during a Dash still deals contact damage.
                if (SegmentDistance(mechFrom, mechPath, e.pos) < e.radius + Player.Radius && player.TakeDamage(e.contactDamage)) shake = 0.25f;

                e.flash -= dt;
                e.sr.color = e.flash > 0f ? Color.white : e.color;
                e.t.position = e.pos;
                UpdateBar(e);
            }
        }

        void UpdateProjectiles(float dt)
        {
            foreach (var p in projectiles)
            {
                if (p.dead) continue;
                var from = p.pos;
                float stepLen = Mathf.Min(p.vel.magnitude * dt, p.distanceLeft);
                var path = p.vel.normalized * stepLen;
                p.distanceLeft -= stepLen;

                if (p.hostile) MoveHostileShot(p, from, path);
                else MovePlayerShot(p, from, path);

                if (!p.dead && p.distanceLeft <= 0f) ExpireShot(p);
                if (p.dead && !p.hostile) FinishShot(p);
                p.t.position = p.pos;
            }
        }

        void MovePlayerShot(Projectile p, Vector2 from, Vector2 path)
        {
            QuerySegment(from, from + path, p.radius + MaxBodyRadius + ClosePassBand, sweepTargets);
            pathHits.Clear();
            foreach (var e in sweepTargets)
            {
                if (e.dead || (p.hits != null && p.hits.Contains(e))) continue;
                if (SweepCircle(from, path, e.pos, e.radius + p.radius, out float t)) pathHits.Add(new PathHit { e = e, t = t });
            }
            pathHits.Sort((a, b) => a.t.CompareTo(b.t));

            var stats = p.source.HasValue ? StatsFor(p.source.Value) : null;
            float stopT = 1f;
            foreach (var h in pathHits)
            {
                var at = from + path * h.t;
                if (!p.hitAny)
                {
                    p.hitAny = true;
                    if (stats != null) stats.hits++;
                }
                (p.hits ??= new HashSet<Enemy>()).Add(h.e);
                p.closePasses?.Remove(h.e);

                if (p.explodeRadius > 0f)
                {
                    int bodies = Explode(at, p.explodeRadius, p.damage, p);
                    if (stats != null) stats.bodies += bodies;
                    p.pos = at;
                    p.dead = true;
                    stopT = h.t;
                    break;
                }

                DamageEnemy(h.e, p.damage);
                if (stats != null) stats.bodies++;
                if (--p.pierce < 0)
                {
                    p.pos = at;
                    p.dead = true;
                    stopT = h.t;
                    break;
                }
            }
            if (!p.dead) p.pos = from + path;

            var travelled = path * stopT;
            foreach (var e in sweepTargets)
            {
                if (e.dead || (p.hits != null && p.hits.Contains(e))) continue;
                float reach = e.radius + p.radius;
                float d = SegmentDistance(from, travelled, e.pos);
                if (d > reach && d < reach + ClosePassBand) (p.closePasses ??= new HashSet<Enemy>()).Add(e);
            }
        }

        void MoveHostileShot(Projectile p, Vector2 from, Vector2 path)
        {
            if (!p.wouldHitAtDrawnRadius && SweepCircle(from, path, player.pos, Player.Radius + EnemyShotDrawnRadius, out _))
            {
                p.wouldHitAtDrawnRadius = true;
                enemyShotWouldHit++;
            }
            if (SweepCircle(from, path, player.pos, Player.Radius + p.radius, out float t))
            {
                p.pos = from + path * t;
                p.dead = true;
                enemyShotHits++;
                if (p.fan) fanShotHits++;
                if (player.TakeDamage(p.damage)) shake = 0.25f;
                return;
            }
            p.pos = from + path;
        }

        void ExpireShot(Projectile p)
        {
            p.dead = true;
            p.expired = true;
            int bodies = p.explodeAtEnd ? Explode(p.pos, p.explodeRadius, p.damage, p) : 0;
            if (p.hostile || !p.source.HasValue) return;
            var s = StatsFor(p.source.Value);
            s.bodies += bodies;
            s.expiries++;
            if (InView(p.pos)) s.inViewExpiries++;
        }

        void FinishShot(Projectile p)
        {
            if (p.source.HasValue && p.closePasses != null) StatsFor(p.source.Value).closePasses += p.closePasses.Count;
        }

        int Explode(Vector2 pos, float radius, float damage, Projectile shot)
        {
            blasts++;
            lastBlastPos = pos;
            Query(pos, radius + MaxBodyRadius, blastTargets);
            int bodies = 0;
            foreach (var e in blastTargets)
            {
                if (e.dead) continue;
                float r = radius + e.radius;
                if ((e.pos - pos).sqrMagnitude >= r * r) continue;
                DamageEnemy(e, damage);
                (shot.hits ??= new HashSet<Enemy>()).Add(e);
                shot.closePasses?.Remove(e);
                bodies++;
            }
            SpawnFx(pos, new Color(1f, 0.55f, 0.15f, 0.8f), radius * 0.6f, radius * 2f, 0.25f);
            return bodies;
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
            if (e.kind == EnemyKind.Boss) EndBossWatch();
        }

        // ---------------------------------------------------------------- boss watch, Brand and Fan

        Enemy LivingBoss()
        {
            for (int i = 0; i < enemies.Count; i++)
                if (!enemies[i].dead && enemies[i].kind == EnemyKind.Boss) return enemies[i];
            return null;
        }

        bool BossAlive() => LivingBoss() != null;

        void ResetBossAttacks()
        {
            brandPending = false;
            fanPending = false;
            brandTimer = BrandInterval;
            fanTimer = FanInterval;
            if (brandMark != null) brandMark.enabled = false;
            if (fanMark != null) fanMark.enabled = false;
        }

        void EndBossWatch()
        {
            ResetBossAttacks();
            if (!bossWatch) return;
            bossWatch = false;
            Notice("Boss down. Survival clock and spawning resume.", 2f);
            Log("Boss down: boss watch over, survival clock and spawning resume");
        }

        void UpdateBossAttacks(float dt)
        {
            var boss = LivingBoss();
            if (boss == null)
            {
                if (brandPending || fanPending) ResetBossAttacks();
                return;
            }

            if (brandPending)
            {
                brandWaitLeft -= dt;
                if (brandWaitLeft <= 0f) ResolveBrand();
            }
            brandTimer -= dt;
            if (brandTimer <= 0f)
            {
                brandTimer += BrandInterval;
                LockBrand();
            }

            if (fanPending)
            {
                fanWaitLeft -= dt;
                if (fanWaitLeft <= 0f) FireFan();
            }
            fanTimer -= dt;
            if (fanTimer <= 0f)
            {
                fanTimer += FanInterval;
                LockFan(boss);
            }
        }

        void LockBrand()
        {
            brandPending = true;
            brandWaitLeft = BrandWait;
            brandCenter = player.pos;
            brandsLocked++;
            if (brandMark == null)
            {
                float scale = BrandRadius * 2f / ((float)BrandDiscPixels / Art.PixelsPerUnit);
                brandMark = Art.MakeSprite("BrandMark", Art.Disc(BrandDiscPixels), BrandColor, world, 4, scale);
            }
            brandMark.transform.position = brandCenter;
            brandMark.enabled = true;
            Log($"Brand locked at {brandCenter} (radius {BrandRadius})");
        }

        void ResolveBrand()
        {
            brandPending = false;
            if (brandMark != null) brandMark.enabled = false;
            bool inside = (player.pos - brandCenter).sqrMagnitude <= BrandRadius * BrandRadius;
            if (inside)
            {
                brandsLanded++;
                if (player.TakeDamage(BrandDamage)) shake = 0.3f;
            }
            SpawnFx(brandCenter, new Color(1f, 0.45f, 0.2f, 0.5f), BrandRadius * 1.6f, BrandRadius * 2.2f, 0.2f);
            Log(inside ? $"Brand caught the Mech ({BrandDamage:0})" : "Brand missed: the Mech left the circle");
        }

        void LockFan(Enemy boss)
        {
            fanPending = true;
            fanWaitLeft = FanWait;
            fanApex = boss.pos;
            var to = player.pos - boss.pos;
            fanDir = to.sqrMagnitude > 1e-6f ? to.normalized : Vector2.right;
            if (fanMark == null)
            {
                float scale = FanTravelRange / ((float)FanWedgePixels / Art.PixelsPerUnit);
                fanMark = Art.MakeSprite("FanMark", Art.Wedge(FanWedgePixels, FanDegrees), FanColor, world, 4, scale);
            }
            fanMark.transform.SetPositionAndRotation(fanApex, Quaternion.Euler(0f, 0f, Mathf.Atan2(fanDir.y, fanDir.x) * Mathf.Rad2Deg));
            fanMark.enabled = true;
            Log($"Fan locked toward {player.pos} ({FanDegrees:0} degree wedge)");
        }

        void FireFan()
        {
            fanPending = false;
            if (fanMark != null) fanMark.enabled = false;
            fanVolleys++;
            for (int i = 0; i < FanShots; i++)
            {
                float angle = -FanDegrees * 0.5f + FanDegrees * i / (FanShots - 1);
                var dir = (Vector2)(Quaternion.Euler(0f, 0f, angle) * fanDir);
                var shot = SpawnBullet(fanApex + dir * BossRadius, dir, FanShotSpeed, FanShotDamage, FanTravelRange, 0,
                    EnemyShotHitRadius, HostileShotColor, EnemyShotDrawSize, hostile: true);
                shot.fan = true;
            }
            Log($"Fan fired {FanShots} shots");
        }

        // ---------------------------------------------------------------- gems, fx, cleanup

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

        void ClearEnemies()
        {
            foreach (var e in enemies) Destroy(e.t.gameObject);
            enemies.Clear();
            foreach (var list in grid.Values) list.Clear();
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
            Log($"level {level} picked: {option.title}");
            if (pendingLevelUps > 0) OpenLevelUp();
            else SetPhase(Phase.Playing);
        }

        // ---------------------------------------------------------------- frames

        // The still checks read frame 0. The lineup samples the cannon shot after it has already
        // flown, so the cycles stay on that frame until the lineup is finished.
        void ApplyFrames(float dt)
        {
            if (lineupActive) return;
            SyncWeaponHousings();
            ApplyMechFrame(dt);
            ApplyCannonFrames(dt);
            ApplyWeaponHousingFrames(dt);
            for (int i = 0; i < enemies.Count; i++)
                if (!enemies[i].dead) ApplyEnemyFrame(enemies[i], dt);
            for (int i = 0; i < projectiles.Count; i++)
                ApplyShotFrame(projectiles[i], dt);
        }

        void ApplyMechFrame(float dt)
        {
            var vel = player.pos - player.prevPos;
            var body = player.body;
            if (vel.sqrMagnitude < 1e-8f)
            {
                player.frame = 0;
                player.facing = "side +x";
                body.sprite = Art.MechBody();
                body.flipX = false;
                return;
            }
            if (Mathf.Abs(vel.y) > Mathf.Abs(vel.x))
            {
                player.frame = 0;
                bool front = vel.y < 0f;
                player.facing = front ? "front" : "back";
                body.sprite = front ? Art.MechFront() : Art.MechBack();
                body.flipX = false;
                return;
            }
            player.animTime += dt;
            player.frame = Mathf.FloorToInt(player.animTime * Art.FramesPerSecond) % Art.FrameCount;
            bool right = vel.x >= 0f;
            player.facing = right ? "side +x" : "side -x";
            body.sprite = Art.MechSide(player.frame);
            body.flipX = !right;
        }

        void ApplyCannonFrames(float dt)
        {
            int n = Mathf.Min(player.housings.Count, player.cannonCycle.Length);
            for (int i = 0; i < n; i++)
            {
                var housing = player.housings[i];
                if (player.cannonCycle[i] < 0f)
                {
                    player.cannonFrame[i] = 0;
                    housing.sprite = Art.CannonHousing();
                    continue;
                }
                player.cannonCycle[i] += dt;
                int frame = Mathf.FloorToInt(player.cannonCycle[i] * Art.FramesPerSecond);
                if (frame >= Art.FrameCount)
                {
                    player.cannonCycle[i] = -1f;
                    player.cannonFrame[i] = 0;
                    housing.sprite = Art.CannonHousing();
                    continue;
                }
                player.cannonFrame[i] = frame;
                housing.sprite = Art.CannonFire(frame);
            }
        }

        // Extra housings stay off the twin-cannon list, so the still check still sees exactly two pods.
        // The barrel tip sits at 0.6 along the aim, which is where these shots already start.
        void SyncWeaponHousings()
        {
            var wanted = new List<WeaponId>();
            foreach (var w in player.weapons)
            {
                if (w.Id == WeaponId.Cannons || wanted.Contains(w.Id)) continue;
                if (Art.WeaponHousing(w.Id) == null) continue;
                wanted.Add(w.Id);
            }
            for (int i = player.weaponHousings.Count - 1; i >= 0; i--)
            {
                if (wanted.Contains(player.weaponHousings[i].id)) continue;
                Destroy(player.weaponHousings[i].sr.gameObject);
                player.weaponHousings.RemoveAt(i);
            }
            foreach (var id in wanted)
            {
                if (player.weaponHousings.Exists(h => h.id == id)) continue;
                var sr = Art.MakeSprite(id + "Housing", Art.WeaponHousing(id), Color.white, player.AimPivot, 22);
                var housing = new WeaponHousing { id = id, sr = sr };
                PlaceWeaponHousing(housing);
                player.weaponHousings.Add(housing);
            }
            foreach (var id in player.weaponFired)
            {
                var housing = player.weaponHousings.Find(h => h.id == id);
                if (housing != null) housing.cycle = 0f;
            }
            player.weaponFired.Clear();
        }

        static void PlaceWeaponHousing(WeaponHousing housing)
        {
            float width = housing.sr.sprite.bounds.size.x;
            housing.sr.transform.localPosition = new Vector3(0.6f - width * 0.5f, 0f, 0f);
        }

        void ApplyWeaponHousingFrames(float dt)
        {
            foreach (var housing in player.weaponHousings)
            {
                if (housing.cycle < 0f)
                {
                    housing.frame = 0;
                    housing.sr.sprite = Art.WeaponHousing(housing.id);
                    housing.sr.sortingOrder = 22;
                    continue;
                }
                housing.cycle += dt;
                int frame = Mathf.FloorToInt(housing.cycle * Art.FramesPerSecond);
                if (frame >= Art.FrameCount || Art.WeaponFire(housing.id, frame) == null)
                {
                    housing.cycle = -1f;
                    housing.frame = 0;
                    housing.sr.sprite = Art.WeaponHousing(housing.id);
                    housing.sr.sortingOrder = 22;
                    continue;
                }
                housing.frame = frame;
                housing.sr.sprite = Art.WeaponFire(housing.id, frame);
                housing.sr.sortingOrder = 24;
                PlaceWeaponHousing(housing);
            }
        }

        void ApplyEnemyFrame(Enemy e, float dt)
        {
            if (e.kind == EnemyKind.Boss)
            {
                ShowBoss(e);
                return;
            }
            var vel = e.facingVel;
            if (vel.sqrMagnitude < 1e-8f)
            {
                Show(e, 0, "side +x", SideSprite(e, 0), false);
                return;
            }
            if (Mathf.Abs(vel.y) > Mathf.Abs(vel.x))
            {
                bool front = vel.y < 0f;
                Show(e, 0, front ? "front" : "back", front ? FrontSprite(e) : BackSprite(e), false);
                return;
            }
            e.animTime += dt;
            int frame = Mathf.FloorToInt(e.animTime * Art.FramesPerSecond) % Art.FrameCount;
            bool right = vel.x >= 0f;
            Show(e, frame, right ? "side +x" : "side -x", SideSprite(e, frame), !right);
        }

        void ShowBoss(Enemy e)
        {
            var vel = e.facingVel;
            if (vel.sqrMagnitude < 1e-8f || Mathf.Abs(vel.y) > Mathf.Abs(vel.x))
            {
                bool front = vel.sqrMagnitude < 1e-8f || vel.y < 0f;
                Show(e, 0, front ? "front" : "back", front ? Art.BossFront() : Art.BossBack(), false);
                return;
            }
            bool right = vel.x >= 0f;
            Show(e, 0, right ? "side +x" : "side -x", Art.BossSide(), !right);
        }

        static void Show(Enemy e, int frame, string facing, Sprite sprite, bool flip)
        {
            e.frame = frame;
            e.facing = facing;
            e.sr.sprite = sprite;
            e.sr.flipX = flip;
        }

        static Sprite SideSprite(Enemy e, int frame)
        {
            switch (e.kind)
            {
                case EnemyKind.Elite: return Art.EliteSide(frame);
                case EnemyKind.Ranged: return Art.RangedSide(frame);
                default: return Art.NormalSide(frame);
            }
        }

        static Sprite FrontSprite(Enemy e)
        {
            switch (e.kind)
            {
                case EnemyKind.Elite: return Art.EliteFront();
                case EnemyKind.Ranged: return Art.RangedFront();
                default: return Art.HostileFront();
            }
        }

        static Sprite BackSprite(Enemy e)
        {
            switch (e.kind)
            {
                case EnemyKind.Elite: return Art.EliteBack();
                case EnemyKind.Ranged: return Art.RangedBack();
                default: return Art.HostileBack();
            }
        }

        void ApplyShotFrame(Projectile p, float dt)
        {
            if (p.dead || p.hostile || !p.source.HasValue || Art.WeaponShot(p.source.Value) == null) return;
            p.age += dt;
            int frame = Mathf.FloorToInt(p.age * Art.FramesPerSecond) % Art.FrameCount;
            p.frame = frame;
            var sr = p.t.GetComponent<SpriteRenderer>();
            var sprite = Art.WeaponShotFrame(p.source.Value, frame);
            if (sr != null && sprite != null) sr.sprite = sprite;
        }

        static string SubjectName(EnemyKind kind)
        {
            switch (kind)
            {
                case EnemyKind.Elite: return "Elite";
                case EnemyKind.Ranged: return "Ranged";
                case EnemyKind.Boss: return "Boss";
                default: return "Hostile";
            }
        }

        string FrameReadout()
        {
            var lines = new List<string>
            {
                $"Frames {Art.FramesPerSecond:0}/s",
                $"Mech {player.facing} frame {player.frame}",
                $"Cannon 0 frame {player.cannonFrame[0]}    Cannon 1 frame {player.cannonFrame[1]}"
            };
            foreach (var housing in player.weaponHousings)
                lines.Add($"{Weapon.DisplayName(housing.id)} frame {housing.frame}");
            var boss = LivingBoss();
            if (boss != null) lines.Add($"Boss {boss.facing} frame {boss.frame}");
            int shown = 0, extra = 0;
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                var e = enemies[i];
                if (e.dead || e.kind == EnemyKind.Boss) continue;
                if (shown >= 5) { extra++; continue; }
                lines.Add($"{SubjectName(e.kind)} {e.facing} frame {e.frame}");
                shown++;
            }
            if (extra > 0) lines.Add($"+ {extra} more");
            int shots = 0, moreShots = 0;
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                var p = projectiles[i];
                if (p.dead || p.hostile || !p.source.HasValue) continue;
                if (shots >= 4) { moreShots++; continue; }
                lines.Add($"{Weapon.DisplayName(p.source.Value)} shot frame {p.frame}");
                shots++;
            }
            if (moreShots > 0) lines.Add($"+ {moreShots} shots");
            return string.Join("\n", lines);
        }

        // ---------------------------------------------------------------- autotest

        void AutotestUpdate()
        {
            if (Time.realtimeSinceStartup > 300f) { QuitAutotest("real-time safety limit"); return; }
            if (lineupActive) return;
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
                    if (!lineupStarted)
                    {
                        lineupStarted = true;
                        StartCoroutine(RunLineup());
                        return;
                    }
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
            if (best < 4f && player.fuel >= Player.FuelPerDash && player.dashGapLeft <= 0f) autoDash = true;
            if (player.ultCharge >= player.ultCost) TryUltimate();

            if (gameTime >= autotestNextLog)
            {
                autotestNextLog += 10f;
                autotestLog.WriteLine(
                    $"[{gameTime,6:0.0}s] fps {1f / smoothedDelta,5:0} | enemies {enemies.Count} (N {enemies.Count(e => e.kind == EnemyKind.Normal)}, R {enemies.Count(e => e.kind == EnemyKind.Ranged)}, E {enemies.Count(e => e.kind == EnemyKind.Elite)}) " +
                    $"| shots {projectiles.Count} | gems {gems.Count} | lvl {level} | kills {kills} | dmg taken {player.damageTaken:0} | ult {player.ultCharge:0}/{player.ultCost:0} od {player.OverdriveActive} " +
                    $"| Fuel {player.fuel:0.00}/{Player.FuelMax:0} dashes {player.dashes} " +
                    $"| weapons {string.Join(", ", player.weapons.Select(w => w.Name + " " + w.level))}");
            }

            if (autotestShot - 2 < autotestShotTimes.Length && gameTime >= autotestShotTimes[autotestShot - 2])
            {
                Capture($"{autotestShot + 2:00}_play_{gameTime:000}s");
                autotestShot++;
                if (autotestShot - 2 >= autotestShotTimes.Length) QuitAutotest("reached final screenshot");
            }
        }

        void Capture(string name)
        {
            var path = Path.Combine(autotestDir, name + ".png");
            ScreenCapture.CaptureScreenshot(path);
            Log($"screenshot {name}");
            autotestWaitFrames = 3;
        }

        void QuitAutotest(string reason)
        {
            autotestLog.WriteLine($"autotest done: {reason}. time {gameTime:0.0}s level {level} kills {kills} hp {player.hp:0}");
            foreach (var kv in shotStats)
                autotestLog.WriteLine($"readout {Weapon.DisplayName(kv.Key)}: shots {kv.Value.shots}, hits {kv.Value.hits}, close passes {kv.Value.closePasses}, " +
                                      $"in-view expiries {kv.Value.inViewExpiries} of {kv.Value.expiries}, bodies per shot {kv.Value.BodiesPerShot:0.00}");
            autotestLog.WriteLine($"readout enemy shots {enemyShots}: met the Mech {enemyShotHits} at Hit radius {EnemyShotHitRadius}, would meet {enemyShotWouldHit} at drawn radius {EnemyShotDrawnRadius}");
            autotest = false;
            StartCoroutine(QuitAfterCapture());
        }

        System.Collections.IEnumerator QuitAfterCapture()
        {
            yield return new WaitForSecondsRealtime(1f);
            Application.Quit();
        }

        // ---------------------------------------------------------------- autotest lineup

        const float LineupDt = 0.02f;

        System.Collections.IEnumerator RunLineup()
        {
            lineupActive = true;
            spawnsPaused = true;
            Log("lineup start: spawns paused");

            var savedWeapons = new List<Weapon>(player.weapons);
            int savedLevel = level, savedXp = xp, savedXpToNext = xpToNext, savedKills = kills;
            float savedUltCost = player.ultCost;
            bool savedShowDebug = showDebug;

            Check("fuel-starts-full", Near(player.fuel, 2f, 0.0001f), $"Fuel {player.fuel:0.000}");

            RunCase("swept-hit", LineupSweptHit);
            RunCase("close-pass", LineupClosePass);
            RunCase("pierce", LineupPierce);
            RunCase("explosive", LineupExplosive);
            RunCase("travel-range", LineupTravelAndRadius);
            RunCase("enemy-shots", LineupEnemyShots);
            RunCase("dash-fuel", LineupDashFuel);
            RunCase("dash-contact", LineupDashContact);
            RunCase("boss-watch", LineupBossWatch);
            RunCase("brand", LineupBrand);
            RunCase("fan", LineupFan);
            RunCase("bars", LineupBars);

            if (TrySetup("capture-hud-bars", SetupHudCapture))
            {
                Capture("10_hud_hp_fuel_bars");
                for (int i = 0; i < 4; i++) yield return null;
            }
            player.hp = player.stats.maxHp;

            if (TrySetup("capture-four-stills", SetupStillsCapture))
            {
                Capture("11_four_stills");
                for (int i = 0; i < 4; i++) yield return null;
            }

            if (TrySetup("capture-boss-watch", SetupBossCapture))
            {
                Capture("12_boss_bar_brand_fan");
                for (int i = 0; i < 4; i++) yield return null;
            }

            ClearArena();
            player.weapons.AddRange(savedWeapons);
            player.hp = player.stats.maxHp;
            player.damageTaken = 0f;
            player.ultCharge = 0f;
            player.ultCost = savedUltCost;
            player.dashes = 0;
            player.pierceCardOffered = false;
            level = savedLevel;
            xp = savedXp;
            xpToNext = savedXpToNext;
            kills = savedKills;
            pendingLevelUps = 0;
            ResetReadout();
            showDebug = savedShowDebug;
            notice = null;
            autotestNextLog = 0f;
            autotestWaitFrames = 0;
            spawnsPaused = false;
            lineupActive = false;
            autotestLog.WriteLine($"lineup done: {lineupPass} pass, {lineupFail} fail. Spawns resume.");
        }

        void Check(string name, bool ok, string detail)
        {
            if (ok) lineupPass++;
            else lineupFail++;
            autotestLog?.WriteLine(ok ? $"ASSERT pass {name}" : $"ASSERT fail {name} {detail}");
        }

        void RunCase(string name, Action body)
        {
            try { body(); }
            catch (Exception ex) { Check(name, false, $"exception {ex.GetType().Name}: {ex.Message}"); }
        }

        bool TrySetup(string name, Action setup)
        {
            try
            {
                setup();
                showDebug = name == "capture-hud-bars";
                notice = null;
                shake = 0f;
                cam.transform.position = new Vector3(player.pos.x, player.pos.y, -10f);
                return true;
            }
            catch (Exception ex)
            {
                Check(name, false, $"exception {ex.GetType().Name}: {ex.Message}");
                return false;
            }
        }

        static bool Near(float a, float b, float tolerance = 0.01f) => Mathf.Abs(a - b) <= tolerance;

        static float DrawnRadius(Projectile p) =>
            p.t.GetComponent<SpriteRenderer>().sprite.bounds.size.x * p.t.localScale.x * 0.5f;

        static Vector2 WorldSize(SpriteRenderer sr) =>
            Vector2.Scale(sr.sprite.bounds.size, sr.transform.lossyScale);

        void Step(float dt = LineupDt)
        {
            Simulate(dt);
            foreach (var g in gems) Destroy(g.t.gameObject);
            gems.Clear();
            if (phase != Phase.Playing)
            {
                Check("lineup-stays-in-play", false, $"phase {phase}");
                pendingLevelUps = 0;
                SetPhase(Phase.Playing);
            }
        }

        void Run(float seconds)
        {
            int n = Mathf.RoundToInt(seconds / LineupDt);
            for (int i = 0; i < n; i++) Step();
        }

        void RunUntilDead(Projectile p, float maxSeconds)
        {
            for (float t = 0f; p != null && !p.dead && t < maxSeconds; t += LineupDt) Step();
        }

        void ClearArena()
        {
            ClearEnemies();
            foreach (var p in projectiles) Destroy(p.t.gameObject);
            projectiles.Clear();
            foreach (var g in gems) Destroy(g.t.gameObject);
            gems.Clear();
            bossWatch = false;
            ResetBossAttacks();
            player.weapons.Clear();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            player.dashLeft = 0f;
            player.dashGapLeft = 0f;
            player.overdriveLeft = 0f;
            player.fuel = Player.FuelMax;
            player.pierceBonus = 0;
            autoMove = Vector2.zero;
            autoAim = new Vector2(10f, 0f);
            autoDash = false;
            spawnsPaused = true;
            gameTime = 0f;
            spawnBudget = 0f;
            nextWaveTime = 30f;
            nextEliteTime = 90f;
            shake = 0f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
        }

        void PlaceMech(Vector2 p)
        {
            player.pos = p;
            player.prevPos = p;
            player.t.position = p;
        }

        Enemy Place(EnemyKind kind, Vector2 pos, float hp = 0f)
        {
            var e = SpawnEnemy(kind, pos);
            e.speed = 0f;
            if (hp > 0f) e.hp = e.maxHp = hp;
            return e;
        }

        static void PlaceBoss(Enemy boss, Vector2 pos)
        {
            boss.pos = pos;
            boss.speed = 0f;
            boss.t.position = pos;
        }

        Projectile FireOnce(WeaponId id, Vector2 aim)
        {
            player.weapons.Clear();
            player.weapons.Add(Weapon.Create(id));
            autoAim = aim;
            Projectile shot = null;
            for (int i = 0; i < 100 && shot == null; i++)
            {
                Step();
                shot = projectiles.Find(p => p.source == id);
            }
            player.weapons.Clear();
            return shot;
        }

        void ClearShots()
        {
            foreach (var p in projectiles) Destroy(p.t.gameObject);
            projectiles.Clear();
        }

        void LineupSweptHit()
        {
            ClearArena();
            PlaceMech(new Vector2(0f, -6f));
            var body = Place(EnemyKind.Normal, new Vector2(2f, 0f), 100f);
            int hitsBefore = StatsFor(WeaponId.Cannons).hits;
            // One step carries the shot from x 0 to x 3. The end point is 1.0 from the body center,
            // past 0.4 + 0.175, so an end-point test would miss.
            var shot = SpawnBullet(Vector2.zero, Vector2.right, 150f, 7f, 20f, 0, 0.175f, Color.yellow, 0.35f, source: WeaponId.Cannons);
            Step();
            Check("swept-hit-end-past-body",
                Near(body.maxHp - body.hp, 7f) && shot.dead && !shot.expired && Near(shot.pos.x, 1.425f) && StatsFor(WeaponId.Cannons).hits == hitsBefore + 1,
                $"damage {body.maxHp - body.hp:0.###} dead {shot.dead} stopped at {shot.pos.x:0.###}");
        }

        void LineupClosePass()
        {
            ClearArena();
            PlaceMech(new Vector2(0f, -6f));
            var near = Place(EnemyKind.Normal, new Vector2(2f, 0.8f), 100f);
            var far = Place(EnemyKind.Normal, new Vector2(2f, -1.0f), 100f);
            var s = StatsFor(WeaponId.Cannons);
            int closeBefore = s.closePasses, hitsBefore = s.hits;
            // Path y = 0: the near body is 0.8 away (past 0.575, inside 0.575 + 0.35); the far body is 1.0 away.
            var shot = SpawnBullet(Vector2.zero, Vector2.right, 150f, 7f, 6f, 0, 0.175f, Color.yellow, 0.35f, source: WeaponId.Cannons);
            RunUntilDead(shot, 1f);
            Check("close-pass-no-hit",
                near.hp == 100f && far.hp == 100f && s.closePasses == closeBefore + 1 && s.hits == hitsBefore,
                $"near hp {near.hp} far hp {far.hp} close passes +{s.closePasses - closeBefore} hits +{s.hits - hitsBefore}");
        }

        void LineupPierce()
        {
            ClearArena();
            var card = Upgrades.PierceCard();
            Check("pierce-card-title", card.title == "Pierce", card.title);
            card.apply(player);
            var a = Place(EnemyKind.Normal, new Vector2(3f, 0f), 100f);
            var b = Place(EnemyKind.Normal, new Vector2(5f, 0f), 100f);
            var c = Place(EnemyKind.Normal, new Vector2(7f, 0f), 100f);
            var shot = FireOnce(WeaponId.Cannons, new Vector2(20f, 0f));
            int spawnedPierce = shot != null ? shot.pierce : -1;
            RunUntilDead(shot, 3f);
            Check("pierce-plus-one-second-body-not-third",
                spawnedPierce == 1 && a.hp < 100f && b.hp < 100f && c.hp == 100f,
                $"spawned pierce {spawnedPierce} hp {a.hp}/{b.hp}/{c.hp}");

            // Several bodies on one step, spawned far-to-near so list order is the reverse of path order.
            ClearArena();
            PlaceMech(new Vector2(0f, -6f));
            var c3 = Place(EnemyKind.Normal, new Vector2(4f, 0f), 100f);
            var c2 = Place(EnemyKind.Normal, new Vector2(3f, 0f), 100f);
            var c1 = Place(EnemyKind.Normal, new Vector2(2f, 0f), 100f);
            var fast = SpawnBullet(Vector2.zero, Vector2.right, 300f, 5f, 20f, 1, 0.15f, Color.cyan, 0.3f, source: WeaponId.Sniper);
            Step();
            Check("pierce-same-step-path-order",
                fast.dead && c1.hp == 95f && c2.hp == 95f && c3.hp == 100f,
                $"dead {fast.dead} hp {c1.hp}/{c2.hp}/{c3.hp}");

            ClearArena();
            int SpawnedPierce(WeaponId id)
            {
                var p = FireOnce(id, new Vector2(20f, 0f));
                int value = p != null ? p.pierce : -99;
                ClearShots();
                return value;
            }
            int sniperBase = SpawnedPierce(WeaponId.Sniper);
            int minigunBase = SpawnedPierce(WeaponId.Minigun);
            int cannonsBase = SpawnedPierce(WeaponId.Cannons);
            card.apply(player);
            int sniperCard = SpawnedPierce(WeaponId.Sniper);
            int minigunCard = SpawnedPierce(WeaponId.Minigun);
            int cannonsCard = SpawnedPierce(WeaponId.Cannons);
            int bolterCard = SpawnedPierce(WeaponId.Bolter);
            int rocketCard = SpawnedPierce(WeaponId.Rocket);
            Check("pierce-card-direct-hit-weapons",
                sniperCard == sniperBase + 1 && minigunCard == minigunBase + 1 && cannonsCard == cannonsBase + 1,
                $"sniper {sniperBase}->{sniperCard} minigun {minigunBase}->{minigunCard} cannons {cannonsBase}->{cannonsCard}");
            Check("pierce-card-not-explosive", bolterCard == 0 && rocketCard == 0, $"bolter {bolterCard} rocket {rocketCard}");
            Check("pierce-card-no-fuel-change", Near(player.fuel, Player.FuelMax, 0.0001f), $"Fuel {player.fuel}");

            ClearArena();
            player.pierceCardOffered = false;
            var rolls = new System.Random(7);
            int offered = 0;
            for (int i = 0; i < 300; i++)
                if (Upgrades.Roll(player, rolls).Exists(o => o.title == "Pierce")) offered++;
            Check("pierce-card-offered-at-most-once", offered == 1, $"offered {offered} times in 300 rolls");
            player.pierceCardOffered = false;
        }

        void LineupExplosive()
        {
            ClearArena();
            PlaceMech(new Vector2(0f, -6f));
            var body = Place(EnemyKind.Normal, new Vector2(3f, 0f), 100f);
            // Beside the shell, inside the blast and inside the close-pass band. A blast is a hit.
            var beside = Place(EnemyKind.Normal, new Vector2(2.4f, 0.9f), 100f);
            int blastsBefore = blasts;
            int closeBefore = StatsFor(WeaponId.Bolter).closePasses;
            // One step carries the shell from x 0 to x 3; its drawn circle first touches the body at x = 3 - 0.4 - 0.2.
            var shell = SpawnBullet(Vector2.zero, Vector2.right, 150f, 16f, 18f, 0, 0.2f, Color.red, 0.4f, 0.8f, source: WeaponId.Bolter);
            Step();
            Check("explosive-detonates-at-contact-point",
                shell.dead && blasts == blastsBefore + 1 && Near(lastBlastPos.x, 2.4f) && Near(lastBlastPos.y, 0f) && body.hp < 100f,
                $"blasts +{blasts - blastsBefore} at {lastBlastPos} body hp {body.hp}");
            Check("explosive-blast-is-not-a-close-pass",
                beside.hp < 100f && StatsFor(WeaponId.Bolter).closePasses == closeBefore,
                $"beside hp {beside.hp} close passes +{StatsFor(WeaponId.Bolter).closePasses - closeBefore}");

            ClearArena();
            blastsBefore = blasts;
            var rocket = FireOnce(WeaponId.Rocket, new Vector2(6f, 0f));
            RunUntilDead(rocket, 3f);
            Check("rocket-detonates-at-end-when-nothing-touched",
                rocket != null && rocket.expired && blasts == blastsBefore + 1 && Near(lastBlastPos.x, 6f, 0.02f) && Near(lastBlastPos.y, 0f, 0.02f),
                $"expired {rocket?.expired} blasts +{blasts - blastsBefore} at {lastBlastPos}");

            ClearArena();
            var farRocket = FireOnce(WeaponId.Rocket, new Vector2(30f, 0f));
            RunUntilDead(farRocket, 3f);
            Check("rocket-detonation-range-clamp-14", Near(lastBlastPos.x, 14f, 0.02f), $"blast at {lastBlastPos}");

            ClearArena();
            var nearRocket = FireOnce(WeaponId.Rocket, new Vector2(1f, 0f));
            RunUntilDead(nearRocket, 3f);
            Check("rocket-detonation-range-clamp-2", Near(lastBlastPos.x, 2f, 0.02f), $"blast at {lastBlastPos}");
        }

        void LineupTravelAndRadius()
        {
            var cases = new[]
            {
                (WeaponId.Cannons, 16.5f, "16.5", 0.175f),
                (WeaponId.Minigun, 13.5f, "13.5", 0.11f),
                (WeaponId.Bolter, 18f, "18", 0.2f),
                (WeaponId.Sniper, 24f, "24", 0.15f),
            };
            foreach (var (id, range, label, hitRadius) in cases)
            {
                ClearArena();
                var shot = FireOnce(id, new Vector2(40f, 0f));
                if (shot == null) { Check($"travel-range-{id}", false, "no shot fired"); continue; }
                float drawn = DrawnRadius(shot);
                Check($"hit-radius-{id}", Near(shot.radius, hitRadius, 0.0001f) && Near(drawn, hitRadius, 0.001f),
                    $"hit radius {shot.radius} drawn radius {drawn}");
                RunUntilDead(shot, 3f);
                float travelled = Vector2.Distance(shot.origin, shot.pos);
                Check($"travel-range-{id}", shot.expired && Near(travelled, range), $"expired {shot.expired} travelled {travelled:0.000}");
                string stats = Weapon.Create(id).Stats(1);
                Check($"stat-string-{id}", stats.Contains("travel range " + label), stats);
            }

            ClearArena();
            var rocket = FireOnce(WeaponId.Rocket, new Vector2(6f, 0f));
            Check("hit-radius-Rocket", rocket != null && Near(rocket.radius, 0.275f, 0.0001f) && Near(DrawnRadius(rocket), 0.275f, 0.001f),
                $"hit radius {rocket?.radius}");
            string rocketStats = Weapon.Create(WeaponId.Rocket).Stats(1);
            Check("stat-string-Rocket", rocketStats.Contains("detonation range 2-14"), rocketStats);

            ClearArena();
            var s = StatsFor(WeaponId.Sniper);
            int expiries = s.expiries, inView = s.inViewExpiries;
            var shortShot = SpawnBullet(Vector2.zero, Vector2.right, 32f, 1f, 3f, 0, 0.15f, Color.cyan, 0.3f, source: WeaponId.Sniper);
            var longShot = SpawnBullet(Vector2.zero, Vector2.up, 32f, 1f, 30f, 0, 0.15f, Color.cyan, 0.3f, source: WeaponId.Sniper);
            RunUntilDead(longShot, 2f);
            Check("in-view-expiry-counted",
                shortShot.expired && longShot.expired && s.expiries == expiries + 2 && s.inViewExpiries == inView + 1,
                $"expiries +{s.expiries - expiries} in view +{s.inViewExpiries - inView}");
        }

        void LineupEnemyShots()
        {
            ClearArena();
            var shooter = Place(EnemyKind.Ranged, new Vector2(8f, 0f));
            shooter.shootCooldown = 0f;
            Step();
            var es = projectiles.Find(p => p.hostile);
            Check("enemy-shot-hit-radius-0.15",
                es != null && Near(es.radius, 0.15f, 0.0001f) && Near(DrawnRadius(es), 0.175f, 0.001f) && Near(Vector2.Distance(es.origin, es.pos) + es.distanceLeft, 14f),
                $"radius {es?.radius}");

            ClearArena();
            float before = player.damageTaken;
            // One step carries the shot from x -2 to x 1, past the mech center.
            var fast = SpawnBullet(new Vector2(-2f, 0f), Vector2.right, 150f, 10f, 14f, 0, EnemyShotHitRadius, HostileShotColor, EnemyShotDrawSize, hostile: true);
            Step();
            Check("enemy-shot-swept-hit", fast.dead && !fast.expired && Near(player.damageTaken - before, 10f) && Near(fast.pos.x, -0.55f),
                $"dead {fast.dead} damage {player.damageTaken - before} stopped at {fast.pos.x:0.###}");

            ClearArena();
            int hits = enemyShotHits, would = enemyShotWouldHit;
            // Live reach is 0.4 + 0.15 = 0.55; at the drawn radius it would be 0.4 + 0.175 = 0.575.
            foreach (float offset in new[] { 0.5f, 0.56f, 0.6f })
            {
                PlaceMech(Vector2.zero);
                player.hurtLockout = 0f;
                var shot = SpawnBullet(new Vector2(-3f, offset), Vector2.right, 7f, 10f, 14f, 0, EnemyShotHitRadius, HostileShotColor, EnemyShotDrawSize, hostile: true);
                RunUntilDead(shot, 3f);
            }
            Check("enemy-shot-live-radius-unchanged", enemyShotHits - hits == 1, $"met the Mech {enemyShotHits - hits}");
            Check("enemy-shot-counterfactual-0.175", enemyShotWouldHit - would == 2, $"would meet {enemyShotWouldHit - would}");
        }

        void LineupDashFuel()
        {
            ClearArena();
            autoMove = Vector2.right;
            autoDash = true;
            Step();
            Check("dash-not-teleport", player.pos.x > 0f && player.pos.x < 1f, $"x {player.pos.x:0.###} after 0.02 s");
            Run(0.10f);
            Check("dash-shove-2.5", Near(player.pos.x, 2.5f, 0.02f), $"x {player.pos.x:0.###} after 0.12 s");
            Check("dash-spends-half-fuel", Near(player.fuel, 1f, 0.02f), $"Fuel {player.fuel:0.###}");
            Check("dash-no-hurt-lockout", player.hurtLockout <= 0f, $"hurt lockout {player.hurtLockout}");

            Run(0.38f);
            int dashes = player.dashes;
            float fuel = player.fuel;
            autoDash = true;
            Step();
            Check("dash-gap-blocks-at-0.5s", player.dashes == dashes && player.fuel >= fuel, $"dashes +{player.dashes - dashes} Fuel {fuel:0.###}->{player.fuel:0.###}");

            Run(0.38f);
            autoDash = true;
            Step();
            Check("dash-gap-blocks-at-0.9s", player.dashes == dashes, $"dashes +{player.dashes - dashes}");

            Run(0.14f);
            autoDash = true;
            Step();
            Check("dash-after-1s-gap", player.dashes == dashes + 1 && player.fuel < 0.5f, $"dashes +{player.dashes - dashes} Fuel {player.fuel:0.###}");

            Run(1.1f);
            dashes = player.dashes;
            autoDash = true;
            Step();
            Check("dash-blocked-below-one-dash-of-fuel", player.dashes == dashes && player.fuel < 1f, $"dashes +{player.dashes - dashes} Fuel {player.fuel:0.###}");

            autoMove = Vector2.zero;
            player.fuel = 0f;
            Run(8f);
            Check("fuel-refills-one-dash-per-8s", Near(player.fuel, 1f, 0.02f), $"Fuel {player.fuel:0.###} after 8 s");
            Run(7.5f);
            Check("fuel-not-full-before-16s", player.fuel < 2f, $"Fuel {player.fuel:0.###} after 15.5 s");
            Run(0.5f);
            Check("fuel-full-after-16s", Near(player.fuel, 2f, 0.001f), $"Fuel {player.fuel:0.###} after 16 s");

            dashes = player.dashes;
            autoDash = true;
            Step();
            Check("dash-needs-walk-input", player.dashes == dashes && Near(player.fuel, 2f, 0.0001f), $"dashes +{player.dashes - dashes}");

            ClearArena();
            player.fuel = 1f;
            player.ultCharge = player.ultCost;
            bool overdrive = player.TryUltimate();
            Check("overdrive-does-not-refill-fuel", overdrive && player.fuel == 1f, $"Overdrive {overdrive} Fuel {player.fuel}");
            autoMove = Vector2.up;
            autoDash = true;
            Step();
            Run(0.10f);
            Check("dash-during-overdrive", player.OverdriveActive && Near(player.pos.y, 2.5f, 0.02f), $"y {player.pos.y:0.###}");
            autoMove = Vector2.zero;
            float fuelBefore = player.fuel;
            Run(1f);
            Check("overdrive-does-not-change-fuel-refill", player.OverdriveActive && Near(player.fuel - fuelBefore, 0.125f, 0.005f),
                $"Fuel +{player.fuel - fuelBefore:0.####} in 1 s");
        }

        void LineupDashContact()
        {
            ClearArena();
            // The shove path y = 0 passes 1.6 from the boss center, inside 1.25 + 0.4. At 0.05 s steps the mech
            // is sampled at x 1.04 and 2.08, both outside that reach, so only the swept step catches the touch.
            var boss = Place(EnemyKind.Boss, new Vector2(1.5625f, 1.6f));
            float before = player.damageTaken;
            autoMove = Vector2.right;
            autoDash = true;
            Step(0.05f);
            Step(0.05f);
            Check("dash-body-touched-deals-contact", Near(player.damageTaken - before, 40f) && boss.contactDamage == 40f,
                $"damage {player.damageTaken - before} mech x {player.pos.x:0.###}");
        }

        void LineupBossWatch()
        {
            ClearArena();
            gameTime = 42f;
            nextWaveTime = 60f;
            Place(EnemyKind.Normal, new Vector2(5f, 0f));
            Place(EnemyKind.Elite, new Vector2(-5f, 0f));
            Place(EnemyKind.Ranged, new Vector2(0f, 5f));
            player.fuel = 0.5f;
            SpawnTestBoss();
            var boss = LivingBoss();
            Check("boss-watch-clears-enemies", enemies.Count == 1 && boss != null, $"enemies {enemies.Count}");
            if (boss == null) return;
            float d0 = Vector2.Distance(boss.pos, player.pos);
            Check("boss-watch-spawns-boss",
                boss.maxHp == 800f && boss.hp == 800f && Near(boss.speed, 1.4f, 0.0001f) && Near(boss.radius, 1.25f, 0.0001f) && boss.contactDamage == 40f && Near(d0, 8f, 0.05f),
                $"hp {boss.hp}/{boss.maxHp} speed {boss.speed} radius {boss.radius} contact {boss.contactDamage} distance {d0:0.##}");
            Check("boss-watch-keeps-fuel", Near(player.fuel, 0.5f, 0.0001f), $"Fuel {player.fuel}");
            Check("boss-bar-present",
                boss.barFill != null && boss.barFill.enabled && boss.barBack.transform.position.y > boss.pos.y + boss.radius,
                "no boss bar above the boss");

            spawnsPaused = false;
            Run(2f);
            float d1 = Vector2.Distance(boss.pos, player.pos);
            Check("boss-watch-stops-clock", gameTime == 42f, $"gameTime {gameTime}");
            Check("boss-watch-stops-spawning", enemies.Count == 1, $"enemies {enemies.Count}");
            Check("boss-chases", Near(d0 - d1, 2.8f, 0.1f), $"closed {d0 - d1:0.##} in 2 s");
            Check("boss-bar-moves-with-boss", Near(boss.barBack.transform.position.x, boss.pos.x) && boss.barBack.transform.position.y > boss.pos.y,
                $"bar {boss.barBack.transform.position} boss {boss.pos}");

            gameTime = 599.99f;
            Run(0.5f);
            Check("boss-watch-holds-boss-signal", phase == Phase.Playing && gameTime == 599.99f, $"phase {phase} gameTime {gameTime}");
            gameTime = 42f;

            float hp = boss.hp;
            SpawnTestBoss();
            Check("boss-second-press-ignored", enemies.Count == 1 && LivingBoss() == boss && boss.hp == hp && bossWatch,
                $"enemies {enemies.Count}");

            DamageEnemy(boss, 200f);
            Step();
            Check("boss-bar-fill", Near(BarFraction(boss), 0.75f), $"fill {BarFraction(boss):0.###}");

            DamageEnemy(boss, 10000f);
            Check("boss-watch-ends-on-boss-death", !bossWatch, "watch still on");
            Run(1f);
            Check("boss-watch-resumes-clock", Near(gameTime, 43f, 0.05f), $"gameTime {gameTime}");
            Check("boss-watch-resumes-spawning", enemies.Count > 0, $"enemies {enemies.Count}");
            spawnsPaused = true;
        }

        void LineupBrand()
        {
            ClearArena();
            SpawnTestBoss();
            var boss = LivingBoss();
            PlaceBoss(boss, new Vector2(12f, 0f));
            fanTimer = 999f;
            brandTimer = 0f;
            float before = player.damageTaken;
            Step();
            float drawnRadius = brandMark != null ? brandMark.sprite.bounds.size.x * brandMark.transform.localScale.x * 0.5f : 0f;
            Check("brand-locks-on-mech", brandPending && Near(brandCenter.x, 0f) && Near(brandCenter.y, 0f) && brandMark != null && brandMark.enabled,
                $"pending {brandPending} center {brandCenter}");
            Check("brand-circle-2.2", Near(drawnRadius, 2.2f), $"drawn radius {drawnRadius:0.###}");
            Run(0.70f);
            Check("brand-waits-0.75s", player.damageTaken == before && brandPending, $"damage {player.damageTaken - before} at 0.7 s");
            Run(0.10f);
            Check("brand-hits-mech-still-inside", Near(player.damageTaken - before, 25f) && !brandPending,
                $"damage {player.damageTaken - before}");

            Run(0.5f);
            before = player.damageTaken;
            brandTimer = 0f;
            Step();
            autoMove = Vector2.left;
            Run(0.80f);
            autoMove = Vector2.zero;
            Check("brand-misses-mech-that-left", player.damageTaken == before && !brandPending && player.pos.x < -2.2f,
                $"damage {player.damageTaken - before} mech x {player.pos.x:0.##}");

            int locks = brandsLocked;
            float waited = 0f;
            while (brandsLocked == locks && waited < 6f) { Step(); waited += LineupDt; }
            locks = brandsLocked;
            float period = 0f;
            while (brandsLocked == locks && period < 6f) { Step(); period += LineupDt; }
            Check("brand-repeats-every-4.5s", Near(period, 4.5f, 0.05f), $"period {period:0.###}");
        }

        void LineupFan()
        {
            ClearArena();
            SpawnTestBoss();
            var boss = LivingBoss();
            PlaceBoss(boss, new Vector2(8f, 0f));
            brandTimer = 999f;
            fanTimer = 0f;
            float before = player.damageTaken;
            int fanHits = fanShotHits;
            Step();
            Check("fan-locks-wedge-at-mech", fanPending && Vector2.Angle(fanDir, Vector2.left) < 0.5f && fanMark != null && fanMark.enabled,
                $"pending {fanPending} dir {fanDir}");
            Run(0.50f);
            Check("fan-waits-0.6s", !projectiles.Exists(p => p.fan), "Fan fired early");
            Run(0.12f);
            var shots = projectiles.FindAll(p => p.fan && !p.dead);
            Check("fan-fires-five", shots.Count == 5, $"shots {shots.Count}");
            bool statsOk = shots.Count == 5 && shots.All(p =>
            {
                var c = p.t.GetComponent<SpriteRenderer>().color;
                return Near(p.vel.magnitude, 16f) && p.damage == 10f && Near(p.radius, 0.15f, 0.0001f) && p.hostile
                       && Near(Vector2.Distance(p.origin, p.pos) + p.distanceLeft, 16f) && Near(DrawnRadius(p) * 2f, 0.35f, 0.001f)
                       && Near(c.r, 1f) && Near(c.g, 0.3f) && Near(c.b, 0.8f);
            });
            Check("fan-shot-stats", statsOk, "speed 16, damage 10, travel range 16, hit radius 0.15, draw size 0.35, color (1, 0.3, 0.8) expected");
            float spread = shots.Count == 5 ? Vector2.Angle(shots[0].vel, shots[4].vel) : 0f;
            Check("fan-wedge-80-degrees", Near(spread, 80f, 0.5f), $"spread {spread:0.##}");
            Run(1.0f);
            Check("fan-deals-10-once", Near(player.damageTaken - before, 10f) && fanShotHits - fanHits == 1,
                $"damage {player.damageTaken - before} shots met the Mech {fanShotHits - fanHits}");

            // Two Fan shots catch the mech together: it stands 2.5 from the apex on the bisector of the center
            // and +20 degree rays, 0.434 from each, inside 0.4 + 0.15.
            ClearShots();
            Run(0.5f);
            PlaceBoss(boss, new Vector2(2.5f, 0f));
            PlaceMech(Vector2.zero);
            fanTimer = 0f;
            Step();
            var bisector = (Vector2)(Quaternion.Euler(0f, 0f, 10f) * fanDir);
            PlaceMech(fanApex + bisector * 2.5f);
            before = player.damageTaken;
            fanHits = fanShotHits;
            Run(1.2f);
            Check("fan-once-under-hurt-lockout", fanShotHits - fanHits >= 2 && Near(player.damageTaken - before, 10f),
                $"shots met the Mech {fanShotHits - fanHits} damage {player.damageTaken - before}");

            // Brand lands at 0.75 s; the Fan center shot reaches the mech about 0.1 s later, inside hurt lockout.
            ClearShots();
            Run(0.5f);
            PlaceBoss(boss, new Vector2(5.8f, 0f));
            PlaceMech(Vector2.zero);
            before = player.damageTaken;
            fanHits = fanShotHits;
            brandTimer = 0f;
            fanTimer = 0f;
            Step();
            Run(1.5f);
            Check("brand-and-fan-do-not-add", Near(player.damageTaken - before, 25f) && fanShotHits - fanHits >= 1,
                $"damage {player.damageTaken - before} Fan shots met the Mech {fanShotHits - fanHits}");
        }

        void LineupBars()
        {
            ClearArena();
            var elite = Place(EnemyKind.Elite, new Vector2(4f, 0f));
            var normal = Place(EnemyKind.Normal, new Vector2(-4f, 0f));
            var ranged = Place(EnemyKind.Ranged, new Vector2(0f, 5f));
            ranged.shootCooldown = 999f;
            Step();
            Check("elite-bar-present",
                elite.barFill != null && elite.barFill.enabled && elite.barBack.transform.position.y < elite.pos.y - elite.radius,
                "no elite bar beneath the elite");
            Check("elite-bar-smaller-than-boss-bar", elite.barBack != null && WorldSize(elite.barBack).x < BossBarWidth,
                $"elite bar width {(elite.barBack != null ? WorldSize(elite.barBack).x : 0f):0.##}");
            Check("normal-bar-absent", normal.barFill == null && normal.barBack == null && normal.t.childCount == 0, "normal has a bar");
            Check("ranged-bar-absent", ranged.barFill == null && ranged.barBack == null && ranged.t.childCount == 0, "ranged has a bar");

            DamageEnemy(elite, elite.maxHp * 0.25f);
            Step();
            Check("elite-bar-fill", Near(BarFraction(elite), 0.75f), $"fill {BarFraction(elite):0.###}");
            elite.speed = 1.9f;
            Run(0.5f);
            Check("elite-bar-moves-with-elite",
                Near(elite.barBack.transform.position.x, elite.pos.x) && elite.barBack.transform.position.y < elite.pos.y,
                $"bar {elite.barBack.transform.position} elite {elite.pos}");
        }

        void SetupHudCapture()
        {
            ClearArena();
            Place(EnemyKind.Elite, new Vector2(5f, 2.5f));
            Place(EnemyKind.Normal, new Vector2(-5f, -1.5f));
            Place(EnemyKind.Normal, new Vector2(-6f, 2f));
            autoMove = Vector2.right;
            autoDash = true;
            Step();
            Run(0.2f);
            autoMove = Vector2.zero;
            player.hp = 64f;
        }

        void SetupStillsCapture()
        {
            ClearArena();
            var target = Place(EnemyKind.Normal, new Vector2(5f, 1.2f));
            var other = Place(EnemyKind.Normal, new Vector2(6.5f, -2f));
            Place(EnemyKind.Normal, new Vector2(-4.5f, 2.5f));
            player.weapons.Add(new Cannons());
            autoAim = target.pos;
            Projectile shot = null;
            for (int i = 0; i < 60 && shot == null; i++)
            {
                Step();
                shot = projectiles.Find(p => p.source == WeaponId.Cannons);
            }
            player.weapons.Clear();
            Run(0.12f);

            var mechSize = WorldSize(player.body);
            Check("still-mech", player.body.sprite == Art.MechBody() && Near(mechSize.x, 1f) && Near(mechSize.y, 1f), $"size {mechSize}");
            var enemySize = WorldSize(other.sr);
            Check("still-normal-enemy", other.sr.sprite == Art.NormalEnemy() && Near(enemySize.x, 0.8f), $"size {enemySize}");
            bool housingsOk = player.housings.Count == 2 && player.housings.All(h =>
                h.sprite == Art.CannonHousing() && Near(WorldSize(h).x, Art.CannonPodLength, 0.02f));
            Check("still-twin-housings", housingsOk, "two pod cannons expected");
            float aimAngle = Mathf.Atan2(player.aimDir.y, player.aimDir.x) * Mathf.Rad2Deg;
            Check("still-housings-turn-with-cursor", Mathf.Abs(Mathf.DeltaAngle(player.housings[0].transform.eulerAngles.z, aimAngle)) < 0.5f,
                $"housing {player.housings[0].transform.eulerAngles.z:0.#} aim {aimAngle:0.#}");
            bool shotOk = shot != null && !shot.dead && shot.t.GetComponent<SpriteRenderer>().sprite == Art.CannonShot() && Near(DrawnRadius(shot) * 2f, 0.35f, 0.001f);
            Check("still-cannon-shot", shotOk, "cannon shot in flight with draw size 0.35 expected");
            var sprites = new[] { Art.MechBody(), Art.NormalEnemy(), Art.CannonShot() };
            Check("stills-16ppu-point-filter",
                sprites.All(sp => sp.pixelsPerUnit == 16f && sp.texture.filterMode == FilterMode.Point)
                && Art.CannonHousing().texture.filterMode == FilterMode.Point,
                "point filter expected");
            var elite = Place(EnemyKind.Elite, new Vector2(-6f, -3f));
            var ranged = Place(EnemyKind.Ranged, new Vector2(-2f, -4f));
            ranged.shootCooldown = 999f;
            var eliteSize = WorldSize(elite.sr);
            var rangedSize = WorldSize(ranged.sr);
            Check("other-bodies-keep-shapes",
                elite.sr.sprite == Art.EliteBody() && ranged.sr.sprite == Art.RangedBody()
                && Near(eliteSize.x, 1.6f) && Near(eliteSize.y, 1.6f)
                && Near(rangedSize.x, 0.9f) && Near(rangedSize.y, 0.9f),
                $"elite {eliteSize} ranged {rangedSize}");
        }

        void SetupBossCapture()
        {
            ClearArena();
            SpawnTestBoss();
            var boss = LivingBoss();
            PlaceBoss(boss, new Vector2(5f, 2.5f));
            DamageEnemy(boss, 240f);
            brandTimer = 0f;
            fanTimer = 0f;
            Step();
            Run(0.3f);
        }

        // ---------------------------------------------------------------- test panel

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
            // One living boss at a time. A second press does nothing.
            if (BossAlive()) return;

            ClearEnemies();
            SpawnEnemy(EnemyKind.Boss, PointAroundPlayer(BossSpawnDistance, BossRadius));
            bossWatch = true;
            Notice("Boss watch: survival clock and spawning stopped.");
            Log("Boss watch on: enemies cleared, Boss spawned, survival clock stopped");
        }

        void SpawnTestEnemy()
        {
            float visible = cam.orthographicSize * Mathf.Min(1f, cam.aspect) * 0.65f;
            float distance = Mathf.Clamp(Mathf.Min(TestEnemyDistance, visible), 1.5f, TestEnemyDistance);
            SpawnEnemy(EnemyKind.Normal, PointAroundPlayer(distance, 0.4f));
            Notice("Enemy spawned.");
        }

        // ---------------------------------------------------------------- UI

        GUIStyle title, body, small, center, card, testTitle, testButton, debugText, debugHead, hudLabel;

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
            debugText = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = false };
            debugHead = new GUIStyle(debugText) { fontStyle = FontStyle.Bold };
            hudLabel = new GUIStyle(small) { wordWrap = false };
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
            GUI.Label(new Rect(0, 460, w, 30), "WASD walk, mouse aim, weapons auto-fire, Space Dash, Right Mouse Overdrive, Esc pause", center);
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
            Fill(new Rect(0, 0, w * xp / xpToNext, 10), new Color(0.3f, 1f, 0.5f));

            Shadowed(new Rect(16, 16, 260, 26), $"Level {level}    Kills {kills}", body);
            var timeLabel = $"{FormatTime(gameTime)} / {FormatTime(BossTime)}" + (bossWatch ? "   BOSS WATCH: clock stopped" : "");
            Shadowed(new Rect(0, 16, w, 30), timeLabel, new GUIStyle(center) { fontSize = 24, fontStyle = FontStyle.Bold });

            const float barW = 260f;
            var barBack = new Color(0, 0, 0, 0.6f);
            Shadowed(new Rect(16, 44, barW, 20), $"HP {Mathf.CeilToInt(Mathf.Max(0, player.hp))} / {player.stats.maxHp:0}", hudLabel);
            Fill(new Rect(16, 64, barW, 14), barBack);
            Fill(new Rect(16, 64, barW * Mathf.Clamp01(player.hp / player.stats.maxHp), 14), new Color(0.9f, 0.25f, 0.3f));

            string fuelLabel = $"Fuel {player.fuel:0.0} / {Player.FuelMax:0} dashes" +
                               (player.dashGapLeft > 0f ? $"   Dash gap {player.dashGapLeft:0.0}s" : "   [Space] Dash");
            Shadowed(new Rect(16, 82, barW + 10, 20), fuelLabel, hudLabel);
            Fill(new Rect(16, 102, barW, 14), barBack);
            Fill(new Rect(16, 102, barW * Mathf.Clamp01(player.fuel / Player.FuelMax), 14), new Color(0.3f, 0.9f, 1f));
            Fill(new Rect(16 + barW * Player.FuelPerDash / Player.FuelMax - 1f, 102, 2, 14), new Color(0f, 0f, 0f, 0.8f));

            bool ready = player.ultCharge >= player.ultCost;
            string ultLabel = player.OverdriveActive ? $"OVERDRIVE {player.overdriveLeft:0.0}s" : ready ? "OVERDRIVE READY [Right Mouse]" : "Overdrive";
            Shadowed(new Rect(16, h - 74, 300, 22), ultLabel, small);
            Fill(new Rect(16, h - 52, barW, 14), barBack);
            var ultColor = ready && Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.25f ? Color.white : new Color(1f, 0.85f, 0.2f);
            float ultFill = player.OverdriveActive ? player.overdriveLeft / Player.OverdriveDuration : player.ultCharge / player.ultCost;
            Fill(new Rect(16, h - 52, barW * ultFill, 14), ultColor);

            float px = w - 330f;
            Fill(new Rect(px - 10, 50, 330, 30 + player.weapons.Count * 44), new Color(0, 0, 0, 0.45f));
            Shadowed(new Rect(px, 54, 320, 24), $"Weapons {player.weapons.Count}/{Player.MaxWeapons}", body);
            for (int i = 0; i < player.weapons.Count; i++)
            {
                var wpn = player.weapons[i];
                Shadowed(new Rect(px, 80 + i * 44, 320, 20), $"{wpn.Name}  Lv {wpn.level}", small);
                Shadowed(new Rect(px, 98 + i * 44, 320, 20), wpn.Stats(wpn.level, player.pierceBonus), new GUIStyle(small) { fontSize = 12 });
            }

            if (showDebug) DrawDebugPanel();
        }

        // Sits right of the HP and Fuel bars so it never covers them, and ends above the mech at screen center.
        void DrawDebugPanel()
        {
            const float x = 300f, y = 46f, pw = 620f, lh = 14f;
            var st = player.stats;
            string top =
                "[F1] debug panel   F2 level up   F3 fill ult   F4 god mode   F5 game speed\n" +
                $"FPS {1f / smoothedDelta:0}   x{timeScaleSetting:0} speed   Shots {projectiles.Count}   Gems {gems.Count}   XP {xp}/{xpToNext}   Ult {player.ultCharge:0}/{player.ultCost:0}\n" +
                $"Enemies {enemies.Count}/{MaxEnemies}  (normal {enemies.Count(e => e.kind == EnemyKind.Normal)}, ranged {enemies.Count(e => e.kind == EnemyKind.Ranged)}, elite {enemies.Count(e => e.kind == EnemyKind.Elite)}, boss {enemies.Count(e => e.kind == EnemyKind.Boss)})\n" +
                (bossWatch
                    ? "Boss watch: survival clock and spawning stopped until the Boss dies\n"
                    : $"Spawn rate {SpawnRate:0.0}/s   next swarm {FormatTime(nextWaveTime)}   next elite {FormatTime(nextEliteTime)}\n") +
                $"Dmg x{player.DamageMult:0.00}   Fire rate x{player.FireRateMult:0.00}   Move {player.MoveSpeed:0.0}   Magnet {st.pickupRadius:0.0}   God mode {(player.godMode ? "ON" : "off")}   Damage taken {player.damageTaken:0}\n" +
                $"Fuel {player.fuel:0.00}/{Player.FuelMax:0} dashes   Dash gap {player.dashGapLeft:0.0}s   Dashes {player.dashes}   Hurt lockout {Player.HurtLockoutSeconds:0.0}s\n" +
                $"Pierce card: {(player.pierceBonus > 0 ? "taken (+1 Pierce)" : player.pierceCardOffered ? "offered, not taken" : "not offered yet")}";

            var rows = new List<WeaponId>();
            foreach (WeaponId id in Enum.GetValues(typeof(WeaponId)))
                if (player.weapons.Exists(wp => wp.Id == id) || (shotStats.TryGetValue(id, out var ss) && ss.shots > 0)) rows.Add(id);

            string bottom =
                "Direct-hit shots: cannons, minigun, sniper.  Explosive shots: bolter, rocket.  * Detonation range\n" +
                $"Enemy shots {enemyShots}: met the Mech {enemyShotHits} at Hit radius {EnemyShotHitRadius:0.00}\n" +
                $"    if Hit radius were the Drawn circle ({EnemyShotDrawnRadius:0.000}): would meet {enemyShotWouldHit} (+{enemyShotWouldHit - enemyShotHits})\n" +
                $"Boss attacks: Brand locked {brandsLocked}, caught the Mech {brandsLanded}   Fan volleys {fanVolleys}, shots met the Mech {fanShotHits}";
            if (phase == Phase.Playing)
                bottom += "\n" + FrameReadout();

            float topH = debugText.CalcHeight(new GUIContent(top), pw);
            float bottomH = debugText.CalcHeight(new GUIContent(bottom), pw);
            float tableH = (rows.Count + 1) * lh;
            Fill(new Rect(x - 8, y, pw + 16, topH + tableH + bottomH + 16), new Color(0, 0, 0, 0.5f));
            GUI.Label(new Rect(x, y + 4, pw, topH), top, debugText);

            float ty = y + 6 + topH;
            float[] cols = { 0f, 100f, 160f, 240f, 285f, 325f, 410f, 520f };
            string[] heads = { "Weapon", "Hit radius", "Travel range", "Shots", "Hits", "Close passes", "In-view expiries", "Bodies per shot" };
            for (int c = 0; c < cols.Length; c++) GUI.Label(new Rect(x + cols[c], ty, 110, lh + 2), heads[c], debugHead);
            for (int r = 0; r < rows.Count; r++)
            {
                var id = rows[r];
                shotStats.TryGetValue(id, out var s);
                s ??= new ShotStats();
                float ry = ty + (r + 1) * lh;
                string[] values =
                {
                    Weapon.DisplayName(id), Weapon.HitRadiusOf(id).ToString("0.###"), Weapon.TravelLabel(id),
                    s.shots.ToString(), s.hits.ToString(), s.closePasses.ToString(),
                    $"{s.inViewExpiries} of {s.expiries}", s.BodiesPerShot.ToString("0.00")
                };
                for (int c = 0; c < cols.Length; c++) GUI.Label(new Rect(x + cols[c], ry, 110, lh + 2), values[c], debugText);
            }

            GUI.Label(new Rect(x, ty + tableH + 4, pw, bottomH), bottom, debugText);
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
