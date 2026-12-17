using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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

        const float ClosePassExtra = 0.35f;
        const float EnemyShotTravel = 14f;
        const float EnemyShotHitRadius = 0.15f;
        const float EnemyShotDrawSize = 0.35f;
        const float EnemyDrawnRadius = 0.175f;

        const float BrandRadius = 2.2f;
        const float BrandDamage = 25f;
        const float BrandFuseTime = 0.75f;
        const float BrandPeriod = 4.5f;
        const float FanArc = 80f;
        const int FanShots = 5;
        const float FanFuseTime = 0.6f;
        const float FanPeriod = 5f;
        const float FanSpeed = 16f;
        const float FanDamage = 10f;
        const float FanTravel = 16f;
        const float FanHitRadius = 0.15f;
        const float FanDrawSize = 0.35f;

        const float BossBarWidth = 2.2f;
        const float BossBarHeight = 0.16f;
        const float EliteBarWidth = 0.9f;
        const float EliteBarHeight = 0.1f;
        const float DebugPanelX = 292f;

        static readonly Color HostileShotColor = new Color(1f, 0.3f, 0.8f);

        struct ShotTouch
        {
            public Enemy enemy;
            public float t;
        }

        struct ShotReadout
        {
            public int fired;
            public int hits;
            public int bodies;
            public int closePasses;
            public int inViewExpiries;
        }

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
        readonly List<ShotTouch> touched = new List<ShotTouch>();
        readonly Dictionary<long, List<Enemy>> grid = new Dictionary<long, List<Enemy>>();
        readonly List<Enemy> nearby = new List<Enemy>();
        readonly List<Enemy> blastTargets = new List<Enemy>();
        readonly System.Random rng = new System.Random();
        readonly ShotReadout[] shotReadout = new ShotReadout[5];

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
        bool holdSpawns;
        float brandCooldown = BrandPeriod;
        float brandFuse;
        bool brandArmed;
        Vector2 brandPos;
        SpriteRenderer brandMark;
        float fanCooldown = FanPeriod;
        float fanFuse;
        bool fanArmed;
        Vector2 fanOrigin;
        float fanAim;
        LineRenderer fanLine;
        int enemyDrawnRadiusHits;

        bool autotest;
        string autotestDir;
        StreamWriter autotestLog;
        int autotestWaitFrames;
        float autotestNextLog;
        int autotestShot;
        readonly float[] autotestShotTimes = { 5f, 60f, 150f, 240f };
        bool autotestLevelShotTaken;
        bool lineupDone;
        bool stillsCaptured;
        bool debugRestored;
        bool skipSimulate;
        Vector2 autoMove, autoAim;
        bool autoDash;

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
            fanLine = null;
            bossWatch = false;
            holdSpawns = false;
            brandArmed = false;
            fanArmed = false;
            brandCooldown = BrandPeriod;
            fanCooldown = FanPeriod;
            enemyDrawnRadiusHits = 0;
            for (int i = 0; i < shotReadout.Length; i++) shotReadout[i] = default;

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
                if (!autotest && Input.GetMouseButtonDown(1)) TryUltimate();
                if (!skipSimulate) Simulate(Mathf.Min(Time.deltaTime, 0.05f));
            }
            skipSimulate = false;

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
            bool dashPressed = autotest ? autoDash : Input.GetKeyDown(KeyCode.Space);
            autoDash = false;
            player.Tick(dt, move, aim, this, dashPressed);

            if (!bossWatch && !holdSpawns) UpdateSpawning(dt);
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

            var holder = new GameObject(kind.ToString());
            holder.transform.SetParent(world, false);
            holder.transform.position = pos;
            e.t = holder.transform;
            int order = kind == EnemyKind.Boss ? 11 : 10;
            e.sr = Art.MakeSprite("Body", sprite, e.color, e.t, order, scale);
            if (kind == EnemyKind.Boss)
            {
                CreateBar(e, BossBarWidth, BossBarHeight, e.radius + 0.28f, new Color(0.95f, 0.15f, 0.2f));
                ResetBossAttacks();
            }
            else if (kind == EnemyKind.Elite)
            {
                CreateBar(e, EliteBarWidth, EliteBarHeight, -(e.radius + 0.22f), new Color(0.75f, 0.35f, 0.95f));
            }
            enemies.Add(e);
            return e;
        }

        void CreateBar(Enemy e, float width, float height, float y, Color fill)
        {
            e.barWidth = width;
            e.barHeight = height;
            e.barY = y;
            e.barBg = Art.MakeSprite(e.kind == EnemyKind.Boss ? "BossBar" : "EliteBar", Art.Square(), new Color(0f, 0f, 0f, 0.8f), e.t, 18).transform;
            e.barFill = Art.MakeSprite("Fill", Art.Square(), fill, e.t, 19).transform;
            UpdateHealthBar(e);
        }

        void UpdateHealthBar(Enemy e)
        {
            if (e.barFill == null) return;
            float k = e.maxHp <= 0f ? 0f : Mathf.Clamp01(e.hp / e.maxHp);
            float w = Mathf.Max(0.02f, e.barWidth * k);
            e.barBg.localScale = new Vector3(e.barWidth + 0.08f, e.barHeight + 0.05f, 1f);
            e.barBg.localPosition = new Vector3(0f, e.barY, 0f);
            e.barFill.localScale = new Vector3(w, e.barHeight, 1f);
            e.barFill.localPosition = new Vector3(-e.barWidth * 0.5f + w * 0.5f, e.barY, 0f);
        }

        public void SpawnBullet(Vector2 from, Vector2 dir, float speed, float damage, float range, int pierce, float radius,
            Color color, float size, float explodeRadius = 0f, bool explodeAtEnd = false, bool hostile = false, WeaponId? weapon = null)
        {
            if (!hostile && weapon.HasValue && player.bonusPierce > 0 && IsDirectHit(weapon.Value))
                pierce += player.bonusPierce;
            if (!hostile && weapon.HasValue)
                shotReadout[(int)weapon.Value].fired++;

            // 8px shot art is 0.5 units across. Scale size * 2 draws diameter = size. Do not change this.
            Sprite sprite = !hostile && weapon == WeaponId.Cannons ? Art.CannonShot() : Art.Circle(8);
            var sr = Art.MakeSprite(hostile ? "EnemyShot" : "Shot", sprite, color, world, hostile ? 15 : 12, size * 2f);
            Vector2 n = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector2.right;
            sr.transform.position = from;
            projectiles.Add(new Projectile
            {
                t = sr.transform,
                pos = from,
                vel = n * speed,
                damage = damage,
                distanceLeft = range,
                travelRange = range,
                pierce = pierce,
                radius = radius,
                explodeRadius = explodeRadius,
                explodeAtEnd = explodeAtEnd,
                hostile = hostile,
                weapon = weapon
            });
        }

        static bool IsDirectHit(WeaponId id) =>
            id == WeaponId.Cannons || id == WeaponId.Minigun || id == WeaponId.Sniper;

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
            Enemy boss = null;
            foreach (var e in enemies)
            {
                if (e.dead) continue;
                if (e.kind == EnemyKind.Boss) boss = e;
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

                float touch = e.radius + Player.Radius;
                bool contacted = dist < touch || ClosestDistance(player.prevPos, player.pos, e.pos) < touch;
                if (contacted && player.TakeDamage(e.contactDamage)) shake = 0.25f;

                e.flash -= dt;
                e.sr.color = e.flash > 0f ? Color.white : e.color;
                e.t.position = e.pos;
                UpdateHealthBar(e);
            }
            UpdateBossAttacks(dt, boss);
        }

        void ResetBossAttacks()
        {
            brandArmed = false;
            fanArmed = false;
            brandCooldown = BrandPeriod;
            fanCooldown = FanPeriod;
            HideBrand();
            HideFan();
        }

        void UpdateBossAttacks(float dt, Enemy boss)
        {
            if (boss == null || boss.dead)
            {
                if (brandArmed || fanArmed)
                {
                    brandArmed = false;
                    fanArmed = false;
                    HideBrand();
                    HideFan();
                }
                return;
            }

            if (!brandArmed)
            {
                brandCooldown -= dt;
                if (brandCooldown <= 0f)
                {
                    brandArmed = true;
                    brandFuse = BrandFuseTime;
                    brandPos = player.pos;
                    brandCooldown = BrandPeriod;
                    ShowBrand(brandPos);
                }
            }
            else
            {
                brandFuse -= dt;
                ShowBrand(brandPos);
                if (brandFuse <= 0f)
                {
                    brandArmed = false;
                    HideBrand();
                    if (Vector2.Distance(player.pos, brandPos) <= BrandRadius)
                    {
                        if (player.TakeDamage(BrandDamage)) shake = 0.25f;
                    }
                }
            }

            if (!fanArmed)
            {
                fanCooldown -= dt;
                if (fanCooldown <= 0f)
                {
                    fanArmed = true;
                    fanFuse = FanFuseTime;
                    fanOrigin = boss.pos;
                    Vector2 to = player.pos - boss.pos;
                    fanAim = to.sqrMagnitude > 0.0001f ? Mathf.Atan2(to.y, to.x) : 0f;
                    fanCooldown = FanPeriod;
                    ShowFan(fanOrigin, fanAim);
                }
            }
            else
            {
                fanFuse -= dt;
                ShowFan(fanOrigin, fanAim);
                if (fanFuse <= 0f)
                {
                    fanArmed = false;
                    HideFan();
                    FireFan();
                }
            }
        }

        void ShowBrand(Vector2 pos)
        {
            if (brandMark == null)
                brandMark = Art.MakeSprite("Brand", Art.Circle(), new Color(1f, 0.22f, 0.15f, 0.45f), world, 4, BrandRadius * 2f);
            brandMark.enabled = true;
            brandMark.transform.position = pos;
            brandMark.transform.localScale = new Vector3(BrandRadius * 2f, BrandRadius * 2f, 1f);
        }

        void HideBrand()
        {
            if (brandMark != null) brandMark.enabled = false;
        }

        void EnsureFanLine()
        {
            if (fanLine != null) return;
            var go = new GameObject("Fan");
            go.transform.SetParent(world, false);
            fanLine = go.AddComponent<LineRenderer>();
            fanLine.useWorldSpace = true;
            fanLine.loop = false;
            fanLine.positionCount = 0;
            fanLine.startWidth = 0.08f;
            fanLine.endWidth = 0.08f;
            fanLine.numCapVertices = 0;
            fanLine.sortingOrder = 5;
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) fanLine.material = new Material(shader);
            fanLine.startColor = fanLine.endColor = new Color(HostileShotColor.r, HostileShotColor.g, HostileShotColor.b, 0.9f);
            fanLine.enabled = false;
        }

        void ShowFan(Vector2 origin, float aimRadians)
        {
            EnsureFanLine();
            const int arc = 10;
            fanLine.enabled = true;
            fanLine.positionCount = arc + 3;
            fanLine.SetPosition(0, origin);
            float half = FanArc * 0.5f * Mathf.Deg2Rad;
            const float length = 6f;
            for (int i = 0; i <= arc; i++)
            {
                float a = aimRadians - half + half * 2f * (i / (float)arc);
                var p = origin + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * length;
                fanLine.SetPosition(i + 1, p);
            }
            fanLine.SetPosition(arc + 2, origin);
        }

        void HideFan()
        {
            if (fanLine != null) fanLine.enabled = false;
        }

        void FireFan()
        {
            float start = fanAim * Mathf.Rad2Deg - FanArc * 0.5f;
            float step = FanArc / (FanShots - 1);
            for (int i = 0; i < FanShots; i++)
            {
                float rad = (start + step * i) * Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                SpawnBullet(fanOrigin, dir, FanSpeed, FanDamage, FanTravel, 0, FanHitRadius, HostileShotColor, FanDrawSize, hostile: true);
            }
        }

        void UpdateProjectiles(float dt)
        {
            foreach (var p in projectiles)
            {
                if (p.dead) continue;
                Vector2 from = p.pos;
                Vector2 step = p.vel * dt;
                float stepLen = step.magnitude;
                Vector2 to = from + step;
                float travel = stepLen;
                bool expires = p.distanceLeft <= stepLen;
                if (expires)
                {
                    if (stepLen > 1e-6f)
                    {
                        float k = Mathf.Max(0f, p.distanceLeft) / stepLen;
                        to = from + step * k;
                        travel = Mathf.Max(0f, p.distanceLeft);
                    }
                    else
                    {
                        to = from;
                        travel = 0f;
                    }
                }

                if (p.hostile) ResolveHostile(p, from, to);
                else ResolveDirect(p, from, to);

                if (p.dead)
                {
                    p.t.position = p.pos;
                    continue;
                }

                p.distanceLeft -= travel;
                p.pos = to;
                p.t.position = p.pos;
                if (!expires) continue;
                if (p.explodeAtEnd) Explode(p.pos, p.explodeRadius, p.damage, p);
                RecordExpiry(p);
                p.dead = true;
            }
        }

        void ResolveHostile(Projectile p, Vector2 from, Vector2 to)
        {
            float liveR = p.radius + Player.Radius;
            float drawnR = EnemyDrawnRadius + Player.Radius;
            if (!p.wideCounted && FirstContact(from, to, player.pos, drawnR, out _))
            {
                p.wideCounted = true;
                enemyDrawnRadiusHits++;
            }
            if (!FirstContact(from, to, player.pos, liveR, out float t)) return;
            p.pos = from + (to - from) * t;
            p.dead = true;
            if (player.TakeDamage(p.damage)) shake = 0.25f;
        }

        void ResolveDirect(Projectile p, Vector2 from, Vector2 to)
        {
            float reach = Vector2.Distance(from, to) * 0.5f + p.radius + 1.3f + ClosePassExtra;
            Query((from + to) * 0.5f, reach, nearby);
            touched.Clear();
            for (int i = 0; i < nearby.Count; i++)
            {
                var e = nearby[i];
                if (e.dead || Listed(e) || (p.hits != null && p.hits.Contains(e))) continue;
                float sum = e.radius + p.radius;
                if (FirstContact(from, to, e.pos, sum, out float t))
                    touched.Add(new ShotTouch { enemy = e, t = t });
                else
                {
                    float dist = ClosestDistance(from, to, e.pos);
                    if (dist > sum && dist < sum + ClosePassExtra) RecordClosePass(p, e);
                }
            }
            if (touched.Count > 1) touched.Sort((a, b) => a.t.CompareTo(b.t));
            if (touched.Count == 0) return;

            if (p.explodeRadius > 0f)
            {
                var contact = from + (to - from) * touched[0].t;
                Explode(contact, p.explodeRadius, p.damage, p);
                p.pos = contact;
                p.dead = true;
                return;
            }

            for (int i = 0; i < touched.Count; i++)
            {
                var hit = touched[i];
                DamageEnemy(hit.enemy, p.damage, p);
                (p.hits ??= new HashSet<Enemy>()).Add(hit.enemy);
                if (--p.pierce < 0)
                {
                    p.pos = from + (to - from) * hit.t;
                    p.dead = true;
                    return;
                }
            }
        }

        bool Listed(Enemy e)
        {
            for (int i = 0; i < touched.Count; i++)
                if (touched[i].enemy == e) return true;
            return false;
        }

        static bool FirstContact(Vector2 a, Vector2 b, Vector2 c, float radius, out float t)
        {
            Vector2 d = b - a;
            Vector2 f = a - c;
            float aa = Vector2.Dot(d, d);
            float bb = 2f * Vector2.Dot(f, d);
            float cc = Vector2.Dot(f, f) - radius * radius;
            if (aa < 1e-8f)
            {
                t = 0f;
                return cc <= 0f;
            }
            float disc = bb * bb - 4f * aa * cc;
            if (disc < 0f) { t = 0f; return false; }
            float s = Mathf.Sqrt(disc);
            float t0 = (-bb - s) / (2f * aa);
            float t1 = (-bb + s) / (2f * aa);
            if (t0 >= 0f && t0 <= 1f) { t = t0; return true; }
            if (t0 < 0f && t1 >= 0f) { t = 0f; return true; }
            t = 0f;
            return false;
        }

        static float ClosestDistance(Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq < 1e-8f ? 0f : Mathf.Clamp(Vector2.Dot(c - a, ab) / lenSq, 0f, 1f);
            return Vector2.Distance(a + ab * t, c);
        }

        void RecordClosePass(Projectile p, Enemy e)
        {
            if (!p.weapon.HasValue) return;
            p.passed ??= new HashSet<Enemy>();
            if (!p.passed.Add(e)) return;
            shotReadout[(int)p.weapon.Value].closePasses++;
        }

        void RecordExpiry(Projectile p)
        {
            if (p.hostile || !p.weapon.HasValue) return;
            if (!InCamera(p.pos)) return;
            shotReadout[(int)p.weapon.Value].inViewExpiries++;
        }

        bool InCamera(Vector2 p)
        {
            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;
            Vector2 c = cam.transform.position;
            return p.x >= c.x - halfW && p.x <= c.x + halfW && p.y >= c.y - halfH && p.y <= c.y + halfH;
        }

        void Explode(Vector2 pos, float radius, float damage, Projectile source)
        {
            Query(pos, radius + 0.8f, blastTargets);
            foreach (var e in blastTargets)
            {
                if (e.dead) continue;
                float r = radius + e.radius;
                if ((e.pos - pos).sqrMagnitude < r * r) DamageEnemy(e, damage, source);
            }
            SpawnFx(pos, new Color(1f, 0.55f, 0.15f, 0.8f), radius * 0.6f, radius * 2f, 0.25f);
        }

        void DamageEnemy(Enemy e, float damage, Projectile source)
        {
            if (e.dead) return;
            e.hp -= damage;
            e.flash = 0.06f;
            if (source != null && source.weapon.HasValue)
            {
                int id = (int)source.weapon.Value;
                if (!source.connected)
                {
                    source.connected = true;
                    shotReadout[id].hits++;
                }
                shotReadout[id].bodies++;
            }
            UpdateHealthBar(e);
            if (e.hp > 0f) return;

            e.dead = true;
            if (e.kind == EnemyKind.Boss)
            {
                bossWatch = false;
                brandArmed = false;
                fanArmed = false;
                HideBrand();
                HideFan();
            }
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
                    if (!lineupDone)
                    {
                        skipSimulate = true;
                        RunLineup();
                        lineupDone = true;
                        PrepareBarsCapture();
                        Capture("03_top_left_bars");
                        return;
                    }
                    if (!stillsCaptured)
                    {
                        skipSimulate = true;
                        PrepareStillsCapture();
                        Capture("04_fight_stills");
                        stillsCaptured = true;
                        holdSpawns = false;
                        gameTime = 0f;
                        spawnBudget = 0f;
                        nextWaveTime = 30f;
                        nextEliteTime = 90f;
                        return;
                    }
                    if (!debugRestored)
                    {
                        showDebug = true;
                        debugRestored = true;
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
            if (player.ultCharge >= player.ultCost) TryUltimate();

            if (gameTime >= autotestNextLog)
            {
                autotestNextLog += 10f;
                autotestLog.WriteLine(
                    $"[{gameTime,6:0.0}s] fps {1f / smoothedDelta,5:0} | enemies {enemies.Count} (N {enemies.Count(en => en.kind == EnemyKind.Normal)}, R {enemies.Count(en => en.kind == EnemyKind.Ranged)}, E {enemies.Count(en => en.kind == EnemyKind.Elite)}) " +
                    $"| shots {projectiles.Count} | gems {gems.Count} | lvl {level} | kills {kills} | dmg taken {player.damageTaken:0} | ult {player.ultCharge:0}/{player.ultCost:0} od {player.OverdriveActive} " +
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

        int lineupFails;

        void AssertLine(bool ok, string name, string detail)
        {
            if (ok) autotestLog.WriteLine("ASSERT pass " + name);
            else
            {
                lineupFails++;
                autotestLog.WriteLine("ASSERT fail " + name + " " + detail);
            }
        }

        void RunLineup()
        {
            lineupFails = 0;
            holdSpawns = true;
            autoMove = Vector2.zero;
            autoDash = false;
            autoAim = Vector2.right;
            gameTime = 0f;
            player.godMode = true;
            player.bonusPierce = 0;
            player.weapons.Clear();
            player.overdriveLeft = 0f;
            player.hurtLockout = 0f;

            AssertArt();
            AssertSweptHit();
            AssertClosePass();
            AssertPiercePath();
            AssertExplosiveContact();
            AssertRocketEnd();
            AssertTravel();
            AssertInViewExpiry();
            AssertFuel();
            AssertBrand();
            AssertFan();
            AssertBossWatch();
            AssertBars();
            AssertCounterfactual();
            AssertPierceCard();

            pendingLevelUps = 0;
            if (phase != Phase.Playing) SetPhase(Phase.Playing);
            autotestLog.WriteLine("lineup asserts done fails " + lineupFails);
        }

        void PlaceMech(Vector2 p)
        {
            player.pos = p;
            player.t.position = p;
            autoAim = p + Vector2.right * 8f;
            autoMove = Vector2.zero;
            autoDash = false;
            player.dashTimeLeft = 0f;
        }

        void ClearShots()
        {
            for (int i = projectiles.Count - 1; i >= 0; i--)
            {
                Destroy(projectiles[i].t.gameObject);
                projectiles.RemoveAt(i);
            }
        }

        void WipeActors()
        {
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                Destroy(enemies[i].t.gameObject);
                enemies.RemoveAt(i);
            }
            ClearShots();
            for (int i = gems.Count - 1; i >= 0; i--)
            {
                Destroy(gems[i].t.gameObject);
                gems.RemoveAt(i);
            }
            for (int i = fxs.Count - 1; i >= 0; i--)
            {
                Destroy(fxs[i].sr.gameObject);
                fxs.RemoveAt(i);
            }
            bossWatch = false;
            brandArmed = false;
            fanArmed = false;
            HideBrand();
            HideFan();
        }

        Enemy SpawnStill(EnemyKind kind, Vector2 pos)
        {
            var e = SpawnEnemy(kind, pos);
            e.speed = 0f;
            return e;
        }

        void ResetDash()
        {
            player.dashTimeLeft = 0f;
            player.dashGapLeft = 0f;
        }

        Vector2 FarAim() => player.pos + Vector2.right * 12f;

        bool Near(float a, float b) => Mathf.Abs(a - b) < 0.001f;

        void AssertArt()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            var body = player.t.Find("Body").GetComponent<SpriteRenderer>();
            AssertLine(body.sprite == Art.Mech() && body.sprite.texture.width == 16 && body.sprite.texture.height == 16, "Mech still", body.sprite.texture.width + "px");
            AssertLine(Mathf.Abs(body.transform.localScale.x - 1f) < 0.001f && body.sprite.pixelsPerUnit == Art.PixelsPerUnit && body.sprite.texture.filterMode == FilterMode.Point, "Mech world size", "scale " + body.transform.localScale.x);

            var pivot = player.t.Find("Cannons");
            AssertLine(pivot != null && pivot.childCount == 2, "twin housings", pivot == null ? "missing" : "count " + pivot.childCount);
            var gun = pivot.GetChild(0).GetComponent<SpriteRenderer>();
            AssertLine(gun.sprite == Art.Gun() && gun.sprite.texture.width == 10 && gun.sprite.texture.height == 4, "gun still", gun.sprite.texture.width + "x" + gun.sprite.texture.height);
            AssertLine(Mathf.Abs(gun.transform.localScale.x - 1f) < 0.001f && gun.sprite.pixelsPerUnit == Art.PixelsPerUnit && gun.sprite.texture.filterMode == FilterMode.Point, "gun world size", "scale " + gun.transform.localScale.x);

            var foe = SpawnStill(EnemyKind.Normal, new Vector2(3f, 0f));
            var elite = SpawnStill(EnemyKind.Elite, new Vector2(-3f, 0f));
            var ranged = SpawnStill(EnemyKind.Ranged, new Vector2(0f, 3f));
            var boss = SpawnStill(EnemyKind.Boss, new Vector2(0f, -6f));
            AssertLine(foe.sr.sprite == Art.NormalEnemy() && Mathf.Abs(foe.sr.transform.localScale.x - 0.8f) < 0.001f, "enemy still", "scale " + foe.sr.transform.localScale.x);
            AssertLine(foe.sr.sprite.texture.filterMode == FilterMode.Point && foe.sr.sprite.pixelsPerUnit == Art.PixelsPerUnit, "enemy pixels", foe.sr.sprite.pixelsPerUnit.ToString());
            AssertLine(elite.sr.sprite == Art.Square(), "Elite keeps its square", elite.sr.sprite.name);
            AssertLine(ranged.sr.sprite == Art.Diamond(), "ranged keeps its diamond", ranged.sr.sprite.name);
            AssertLine(boss.sr.sprite == Art.Circle(), "Boss keeps its circle", boss.sr.sprite.name);

            ClearShots();
            SpawnBullet(new Vector2(1f, 0f), Vector2.right, 0f, 1f, 16.5f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, weapon: WeaponId.Cannons);
            var shotSr = projectiles[0].t.GetComponent<SpriteRenderer>();
            AssertLine(shotSr.sprite == Art.CannonShot() && shotSr.sprite != Art.Circle(8) && shotSr.sprite.texture.width == 8, "cannon shot still", shotSr.sprite.texture.width + "px");
            AssertLine(Near(projectiles[0].t.localScale.x, 0.7f) && shotSr.sprite.texture.filterMode == FilterMode.Point && shotSr.sprite.pixelsPerUnit == Art.PixelsPerUnit, "cannon shot draw size", "scale " + projectiles[0].t.localScale.x);
            WipeActors();
        }

        void AssertSweptHit()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            player.bonusPierce = 0;
            var body = SpawnStill(EnemyKind.Normal, Vector2.zero);
            float hp = body.hp;
            Vector2 at = body.pos;
            SpawnBullet(new Vector2(-3f, 0f), Vector2.right, 120f, 1f, 100f, 0, 0.175f, Color.white, 0.35f, weapon: WeaponId.Cannons);
            Simulate(0.05f);
            float endDist = Vector2.Distance(new Vector2(3f, 0f), at);
            AssertLine(endDist > 0.4f + 0.175f, "swept end point is past the body", "endDist " + endDist);
            AssertLine(body.hp < hp, "swept Hit past the body", "hp " + body.hp);
        }

        void AssertClosePass()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            player.bonusPierce = 0;
            var body = SpawnStill(EnemyKind.Normal, new Vector2(0f, 0.75f));
            float hp = body.hp;
            int before = shotReadout[(int)WeaponId.Cannons].closePasses;
            SpawnBullet(new Vector2(-3f, 0f), Vector2.right, 120f, 1f, 100f, 0, 0.175f, Color.white, 0.35f, weapon: WeaponId.Cannons);
            Simulate(0.05f);
            AssertLine(Mathf.Abs(body.hp - hp) < 0.001f, "close pass does not Hit", "hp " + body.hp);
            AssertLine(shotReadout[(int)WeaponId.Cannons].closePasses == before + 1, "close pass recorded", "closes " + shotReadout[(int)WeaponId.Cannons].closePasses);
        }

        void AssertPiercePath()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            player.bonusPierce = 1;
            var a = SpawnStill(EnemyKind.Normal, new Vector2(0f, 0f));
            var b = SpawnStill(EnemyKind.Normal, new Vector2(1.2f, 0f));
            var c = SpawnStill(EnemyKind.Normal, new Vector2(2.4f, 0f));
            float ha = a.hp, hb = b.hp, hc = c.hp;
            SpawnBullet(new Vector2(-2f, 0f), Vector2.right, 200f, 1f, 100f, 0, 0.175f, Color.white, 0.35f, weapon: WeaponId.Cannons);
            var shot = projectiles[projectiles.Count - 1];
            AssertLine(shot.pierce == 1, "Pierce +1 applied when the shot is spawned", "pierce " + shot.pierce);
            Simulate(0.05f);
            AssertLine(a.hp < ha && b.hp < hb && Mathf.Abs(c.hp - hc) < 0.001f, "Pierce +1 second body not third", "hp " + a.hp + " " + b.hp + " " + c.hp);
            player.bonusPierce = 0;
        }

        void AssertExplosiveContact()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            var target = SpawnStill(EnemyKind.Normal, Vector2.zero);
            var bystander = SpawnStill(EnemyKind.Normal, new Vector2(5f, 0f));
            float ht = target.hp, hb = bystander.hp;
            SpawnBullet(new Vector2(-3f, 0f), Vector2.right, 200f, 1f, 100f, 0, 0.2f, new Color(1f, 0.5f, 0.3f), 0.4f, 0.8f, weapon: WeaponId.Bolter);
            Simulate(0.05f);
            Fx boom = null;
            for (int i = 0; i < fxs.Count; i++)
                if (fxs[i].color.r > 0.9f && fxs[i].color.g > 0.4f && fxs[i].color.g < 0.7f) boom = fxs[i];
            float x = boom != null ? boom.sr.transform.position.x : 999f;
            AssertLine(target.hp < ht, "Explosive shot damages the body it touches", "hp " + target.hp);
            AssertLine(Mathf.Abs(bystander.hp - hb) < 0.001f, "Explosive shot does not go off at the end", "hp " + bystander.hp);
            AssertLine(boom != null && Mathf.Abs(x - (-0.6f)) < 0.05f, "Explosive shot detonates at the contact point", "x " + x);
        }

        void AssertRocketEnd()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            var off = SpawnStill(EnemyKind.Normal, new Vector2(10f, 4f));
            float hp = off.hp;
            SpawnBullet(Vector2.zero, Vector2.right, 20f, 40f, 10f, 0, 0.275f, new Color(1f, 0.35f, 0.2f), 0.55f, 2f, explodeAtEnd: true, weapon: WeaponId.Rocket);
            Simulate(0.5f);
            Fx boom = null;
            for (int i = 0; i < fxs.Count; i++)
                if (fxs[i].color.r > 0.9f && fxs[i].color.g > 0.4f && fxs[i].color.g < 0.7f) boom = fxs[i];
            float x = boom != null ? boom.sr.transform.position.x : 999f;
            AssertLine(Mathf.Abs(off.hp - hp) < 0.001f, "rocket touches nothing", "hp " + off.hp);
            AssertLine(boom != null && Mathf.Abs(x - 10f) < 0.05f, "rocket Detonation range when nothing is touched", "x " + x);
        }

        void AssertTravel()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.bonusPierce = 0;
            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(100f, 0f);

            ExpectShot(new Cannons(), 16.5f, 0.175f, 0.7f, true, "cannon");
            AssertLine(new Cannons().Stats(1).Contains("16.5"), "cannon stat string", new Cannons().Stats(1));
            ExpectShot(new Minigun(), 13.5f, 0.11f, 0.44f, false, "minigun");
            AssertLine(new Minigun().Stats(1).Contains("13.5"), "minigun stat string", new Minigun().Stats(1));
            ExpectShot(new Bolter(), 18f, 0.2f, 0.8f, false, "bolter");
            AssertLine(new Bolter().Stats(1).Contains("18"), "bolter stat string", new Bolter().Stats(1));
            ExpectShot(new Sniper(), 24f, 0.15f, 0.6f, false, "sniper");
            AssertLine(new Sniper().Stats(1).Contains("24"), "sniper stat string", new Sniper().Stats(1));

            var rocket = new RocketLauncher();
            player.aimPoint = player.pos + Vector2.right * 100f;
            ExpectShot(rocket, 14f, 0.275f, 1.1f, false, "rocket far");
            player.aimPoint = player.pos;
            ExpectShot(rocket, 2f, 0.275f, 1.1f, false, "rocket near");
            player.aimPoint = player.pos + Vector2.right * 5f;
            ExpectShot(rocket, 5f, 0.275f, 1.1f, false, "rocket mid");
            AssertLine(new RocketLauncher().Stats(1).Contains("2-14"), "rocket stat string", new RocketLauncher().Stats(1));

            WipeActors();
            PlaceMech(Vector2.zero);
            var ranged = SpawnStill(EnemyKind.Ranged, new Vector2(8f, 0f));
            ranged.shootCooldown = 0f;
            ClearShots();
            Simulate(0.05f);
            Projectile hostile = null;
            for (int i = 0; i < projectiles.Count; i++)
                if (projectiles[i].hostile) hostile = projectiles[i];
            AssertLine(hostile != null && Near(hostile.travelRange, 14f) && Near(hostile.radius, 0.15f), "enemy shot Travel range", hostile == null ? "no shot" : "range " + hostile.travelRange + " r " + hostile.radius);
            AssertLine(hostile != null && Near(hostile.t.localScale.x, 0.7f) && hostile.t.GetComponent<SpriteRenderer>().sprite == Art.Circle(8), "enemy shot draw size", hostile == null ? "no shot" : "scale " + hostile.t.localScale.x);
        }

        void ExpectShot(Weapon w, float range, float radius, float scale, bool cannon, string name)
        {
            ClearShots();
            w.Tick(10f, player, this);
            bool has = projectiles.Count >= 1;
            Projectile shot = has ? projectiles[0] : null;
            AssertLine(has && Near(shot.travelRange, range), name + " Travel range", has ? "range " + shot.travelRange : "no shot");
            AssertLine(has && Near(shot.radius, radius), name + " Hit radius", has ? "r " + shot.radius : "no shot");
            AssertLine(has && Near(shot.t.localScale.x, scale), name + " draw size", has ? "scale " + shot.t.localScale.x : "no shot");
            if (!has) return;
            var sprite = shot.t.GetComponent<SpriteRenderer>().sprite;
            if (cannon) AssertLine(sprite == Art.CannonShot(), name + " sprite", "not the cannon shot");
            else AssertLine(sprite == Art.Circle(8), name + " stays a tinted circle", sprite.name);
        }

        void AssertInViewExpiry()
        {
            WipeActors();
            PlaceMech(new Vector2(-40f, -40f));
            Vector2 here = cam.transform.position;
            int before = shotReadout[(int)WeaponId.Cannons].inViewExpiries;
            SpawnBullet(here, Vector2.right, 0f, 1f, 0f, 0, 0.175f, Color.white, 0.35f, weapon: WeaponId.Cannons);
            Simulate(0.02f);
            AssertLine(shotReadout[(int)WeaponId.Cannons].inViewExpiries == before + 1, "in-view expiry", "count " + shotReadout[(int)WeaponId.Cannons].inViewExpiries);
            int mid = shotReadout[(int)WeaponId.Cannons].inViewExpiries;
            SpawnBullet(here + new Vector2(0f, 40f), Vector2.right, 0f, 1f, 0f, 0, 0.175f, Color.white, 0.35f, weapon: WeaponId.Cannons);
            Simulate(0.02f);
            AssertLine(shotReadout[(int)WeaponId.Cannons].inViewExpiries == mid, "expiry outside the camera is not In view", "count " + shotReadout[(int)WeaponId.Cannons].inViewExpiries);
        }

        void AssertFuel()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            player.overdriveLeft = 0f;

            ResetDash();
            player.fuel = 2f;
            player.Tick(0f, Vector2.zero, FarAim(), this, true);
            AssertLine(Near(player.fuel, 2f), "Dash needs walk input", "fuel " + player.fuel);

            ResetDash();
            player.fuel = 2f;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(Near(player.fuel, 1f), "Dash spends half Fuel", "fuel " + player.fuel);
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(Near(player.fuel, 1f), "Dash gap blocks a second Dash", "fuel " + player.fuel);

            ResetDash();
            player.fuel = 2f;
            PlaceMech(Vector2.zero);
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            float x0 = player.pos.x;
            player.Tick(0.06f, Vector2.right, FarAim(), this, false);
            AssertLine(Mathf.Abs((player.pos.x - x0) - 1.25f) < 0.001f, "Dash is a shove not a teleport", "dx " + (player.pos.x - x0));
            player.Tick(0.06f, Vector2.zero, FarAim(), this, false);
            AssertLine(Mathf.Abs((player.pos.x - x0) - 2.5f) < 0.001f, "Dash covers 2.5", "dx " + (player.pos.x - x0));
            AssertLine(player.hurtLockout <= 0f, "Dash grants no Hurt lockout", "lockout " + player.hurtLockout);

            ResetDash();
            player.fuel = 2f;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            player.dashTimeLeft = 0f;
            player.Tick(0.99f, Vector2.zero, FarAim(), this, false);
            float blocked = player.fuel;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(Near(player.fuel, blocked), "Space does nothing during the gap", "fuel " + player.fuel);
            player.Tick(0.01f, Vector2.zero, FarAim(), this, false);
            float before = player.fuel;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(Near(player.fuel, before - 1f), "Dash after the 1 second gap spends half", "fuel " + player.fuel + " before " + before);

            ResetDash();
            player.fuel = 0.5f;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(Near(player.fuel, 0.5f), "Space does nothing below one Dash", "fuel " + player.fuel);

            ResetDash();
            player.fuel = 0f;
            player.Tick(8f, Vector2.zero, FarAim(), this, false);
            AssertLine(Near(player.fuel, 1f), "one Dash refills in 8 seconds", "fuel " + player.fuel);
            player.Tick(8f, Vector2.zero, FarAim(), this, false);
            AssertLine(Near(player.fuel, 2f), "empty Fuel is full after 16 seconds", "fuel " + player.fuel);

            float charge = player.ultCharge;
            float cost = player.ultCost;
            float fuelNow = player.fuel;
            player.ultCharge = player.ultCost;
            player.overdriveLeft = 0f;
            bool started = player.TryUltimate();
            AssertLine(started && Near(player.fuel, fuelNow), "Overdrive does not change Fuel", "fuel " + player.fuel);
            player.ultCharge = charge;
            player.ultCost = cost;
            player.overdriveLeft = 0f;

            ResetDash();
            player.fuel = 2f;
            player.ultCharge = player.ultCost;
            player.overdriveLeft = 0f;
            player.Tick(0f, Vector2.right, FarAim(), this, true);
            AssertLine(player.overdriveLeft <= 0f, "Space does not start Overdrive", "overdrive " + player.overdriveLeft);
            player.ultCharge = charge;
            player.ultCost = cost;

            ResetDash();
            player.fuel = 2f;
            player.overdriveLeft = 5f;
            player.hurtLockout = 0f;
            PlaceMech(Vector2.zero);
            player.Tick(0.12f, Vector2.right, FarAim(), this, true);
            AssertLine(Mathf.Abs(player.pos.x - 2.5f) < 0.02f, "Dash works during Overdrive", "x " + player.pos.x);
            AssertLine(player.hurtLockout <= 0f, "Dash during Overdrive grants no Hurt lockout", "lockout " + player.hurtLockout);
            player.overdriveLeft = 0f;

            WipeActors();
            PlaceMech(Vector2.zero);
            ResetDash();
            player.fuel = 2f;
            player.hurtLockout = 0f;
            SpawnStill(EnemyKind.Normal, new Vector2(1f, 0f));
            float d0 = player.damageTaken;
            autoMove = Vector2.right;
            autoDash = true;
            Simulate(0.05f);
            autoMove = Vector2.zero;
            autoDash = false;
            AssertLine(Near(player.damageTaken - d0, 8f), "contact during Dash", "delta " + (player.damageTaken - d0));
        }

        void AssertBrand()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            var boss = SpawnStill(EnemyKind.Boss, new Vector2(18f, 0f));
            boss.speed = 0f;
            fanArmed = false;
            fanCooldown = 100f;
            brandArmed = false;
            brandCooldown = 0.02f;
            float d0 = player.damageTaken;
            Simulate(0.05f);
            AssertLine(brandMark != null && brandMark.enabled, "Brand circle is drawn during the wait", brandMark == null ? "missing" : "enabled " + brandMark.enabled);
            AssertLine(brandMark != null && Mathf.Abs(brandMark.transform.localScale.x - 4.4f) < 0.01f, "Brand circle radius 2.2", brandMark == null ? "missing" : "scale " + brandMark.transform.localScale.x);
            PlaceMech(brandPos + new Vector2(3f, 0f));
            float outside = player.damageTaken;
            Simulate(0.75f);
            AssertLine(Near(player.damageTaken, outside) && Near(outside, d0), "Brand misses when the Mech is outside", "delta " + (player.damageTaken - d0));

            player.hurtLockout = 0f;
            PlaceMech(Vector2.zero);
            brandArmed = false;
            brandCooldown = 0.02f;
            Simulate(0.05f);
            float inside = player.damageTaken;
            Simulate(0.75f);
            AssertLine(Near(player.damageTaken - inside, 25f), "Brand damages the Mech still inside", "delta " + (player.damageTaken - inside));
        }

        void AssertFan()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            var boss = SpawnStill(EnemyKind.Boss, new Vector2(-8f, 0f));
            boss.speed = 0f;
            brandArmed = false;
            brandCooldown = 100f;
            fanArmed = false;
            fanCooldown = 0.02f;
            Simulate(0.05f);
            AssertLine(fanArmed && fanLine != null && fanLine.enabled, "Fan wedge is drawn during the wait", fanLine == null ? "missing" : "armed " + fanArmed);
            fanFuse = 0.02f;
            ClearShots();
            Simulate(0.02f);
            int n = 0;
            Projectile first = null, last = null;
            bool paramsOk = projectiles.Count == 5;
            for (int i = 0; i < projectiles.Count; i++)
            {
                var p = projectiles[i];
                if (!p.hostile) paramsOk = false;
                if (!Near(p.travelRange, 16f) || !Near(p.radius, 0.15f) || !Near(p.damage, 10f) || !Near(p.vel.magnitude, 16f) || !Near(p.t.localScale.x, 0.7f)) paramsOk = false;
                var c = p.t.GetComponent<SpriteRenderer>().color;
                if (Mathf.Abs(c.r - 1f) > 0.01f || Mathf.Abs(c.g - 0.3f) > 0.01f || Mathf.Abs(c.b - 0.8f) > 0.01f) paramsOk = false;
                if (p.t.GetComponent<SpriteRenderer>().sprite != Art.Circle(8)) paramsOk = false;
                if (n == 0) first = p;
                last = p;
                n++;
            }
            float span = 0f;
            if (first != null && last != null)
            {
                float a0 = Mathf.Atan2(first.vel.y, first.vel.x) * Mathf.Rad2Deg;
                float a1 = Mathf.Atan2(last.vel.y, last.vel.x) * Mathf.Rad2Deg;
                span = Mathf.Abs(Mathf.DeltaAngle(a0, a1));
            }
            AssertLine(paramsOk, "Fan fires five shots", "count " + projectiles.Count);
            AssertLine(Mathf.Abs(span - 80f) < 0.5f, "Fan wedge is 80 degrees", "span " + span);

            player.hurtLockout = 0f;
            float d0 = player.damageTaken;
            for (int i = 0; i < 30 && player.damageTaken <= d0; i++) Simulate(0.05f);
            AssertLine(Near(player.damageTaken - d0, 10f), "Fan damage applied once", "delta " + (player.damageTaken - d0));

            Projectile extra = null;
            for (int i = 0; i < projectiles.Count; i++)
                if (!projectiles[i].dead && projectiles[i].hostile) extra = projectiles[i];
            AssertLine(extra != null, "Fan leaves another shot", extra == null ? "none" : "ok");
            if (extra != null)
            {
                PlaceMech(extra.pos);
                float locked = player.damageTaken;
                Simulate(0.05f);
                AssertLine(Near(player.damageTaken, locked), "Fan Hurt lockout", "delta " + (player.damageTaken - locked));
            }

            WipeActors();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            boss = SpawnStill(EnemyKind.Boss, new Vector2(-2.5f, 0f));
            boss.speed = 0f;
            brandArmed = true;
            brandFuse = 0.2f;
            brandPos = player.pos;
            brandCooldown = 100f;
            fanArmed = true;
            fanFuse = 0.2f;
            fanOrigin = boss.pos;
            fanAim = 0f;
            fanCooldown = 100f;
            float both = player.damageTaken;
            Simulate(0.2f);
            AssertLine(Near(player.damageTaken - both, 25f), "Brand and Fan together do not add", "delta " + (player.damageTaken - both));
        }

        void AssertBossWatch()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.weapons.Clear();
            gameTime = 599f;
            int k0 = kills;
            player.fuel = 0.4f;
            SpawnStill(EnemyKind.Normal, new Vector2(4f, 1f));
            SpawnStill(EnemyKind.Elite, new Vector2(-4f, 1f));
            SpawnStill(EnemyKind.Ranged, new Vector2(0f, 4f));
            AssertLine(enemies.Count == 3, "enemies stand before the watch", "count " + enemies.Count);
            SpawnTestBoss();
            Enemy boss = enemies.Count == 1 ? enemies[0] : null;
            float dist = boss != null ? Vector2.Distance(boss.pos, player.pos) : -1f;
            AssertLine(boss != null && boss.kind == EnemyKind.Boss && enemies.Count == 1, "Boss watch clears enemies", "count " + enemies.Count);
            AssertLine(kills == k0, "Boss watch clear is not a string of kills", "kills " + kills);
            AssertLine(Near(player.fuel, 0.4f), "Spawn Boss does not refill Fuel", "fuel " + player.fuel);
            AssertLine(boss != null && Near(boss.maxHp, 800f) && Near(boss.speed, 1.4f) && Near(boss.radius, 1.25f) && Near(boss.contactDamage, 40f), "Boss body", boss == null ? "missing" : "hp " + boss.maxHp + " spd " + boss.speed + " r " + boss.radius + " contact " + boss.contactDamage);
            AssertLine(boss != null && Mathf.Abs(dist - 8f) < 0.05f, "Boss spawns about 8 units away", "dist " + dist);
            AssertLine(boss != null && boss.barFill != null, "Boss bar present for the whole life", boss == null || boss.barFill == null ? "missing" : "ok");
            int n = enemies.Count;
            SpawnTestBoss();
            AssertLine(enemies.Count == n && BossAlive(), "Boss watch ignores a second press", "count " + enemies.Count);
            AssertLine(Near(player.fuel, 0.4f), "second press does not refill Fuel", "fuel " + player.fuel);
            float t = gameTime;
            Simulate(2f);
            AssertLine(Mathf.Abs(gameTime - t) < 0.0001f, "Boss watch stops the survival clock", "t " + gameTime);
            AssertLine(phase == Phase.Playing, "Boss signal stays down while the watch is on", phase.ToString());

            if (boss != null)
            {
                boss.hp = 1f;
                DamageEnemy(boss, 5f, null);
            }
            AssertLine(boss != null && boss.dead && !bossWatch, "Boss death ends the watch", "watch " + bossWatch);
            gameTime = 40f;
            Simulate(0.25f);
            AssertLine(gameTime > 40f && phase == Phase.Playing, "clock resumes after the Boss dies", "t " + gameTime + " " + phase);
        }

        void AssertBars()
        {
            WipeActors();
            bossWatch = false;
            var elite = SpawnStill(EnemyKind.Elite, new Vector2(2f, 0f));
            var normal = SpawnStill(EnemyKind.Normal, new Vector2(-2f, 0f));
            var ranged = SpawnStill(EnemyKind.Ranged, new Vector2(0f, 2f));
            var boss = SpawnStill(EnemyKind.Boss, new Vector2(0f, -6f));
            AssertLine(elite.barFill != null, "Elite bar present", "missing");
            AssertLine(normal.barFill == null, "normal bar absent", normal.barFill == null ? "ok" : "has a bar");
            AssertLine(ranged.barFill == null, "ranged draws no bar", ranged.barFill == null ? "ok" : "has a bar");
            AssertLine(boss.barFill != null && boss.barWidth > elite.barWidth, "Boss bar is wider", boss.barWidth + " vs " + elite.barWidth);
            AssertLine(boss.barY > 0f && elite.barY < 0f, "Boss bar above and Elite bar beneath", "bossY " + boss.barY + " eliteY " + elite.barY);
        }

        void AssertCounterfactual()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.hurtLockout = 0f;
            float d0 = player.damageTaken;
            int before = enemyDrawnRadiusHits;
            SpawnBullet(new Vector2(-2f, 0.56f), Vector2.right, 80f, 10f, 20f, 0, 0.15f, HostileShotColor, 0.35f, hostile: true);
            Simulate(0.05f);
            Projectile shot = projectiles.Count > 0 ? projectiles[projectiles.Count - 1] : null;
            AssertLine(Near(player.damageTaken, d0), "enemy shot Hit radius 0.15 misses the graze", "delta " + (player.damageTaken - d0));
            AssertLine(enemyDrawnRadiusHits == before + 1, "enemy shot counterfactual drawn radius 0.175", "count " + enemyDrawnRadiusHits);
            AssertLine(shot != null && Near(shot.radius, 0.15f), "enemy shot live radius stays 0.15", shot == null ? "missing" : "r " + shot.radius);
        }

        void AssertPierceCard()
        {
            WipeActors();
            PlaceMech(Vector2.zero);
            player.weapons.Clear();
            player.weapons.Add(new Cannons());
            player.bonusPierce = 0;
            float dmg = player.stats.damageMult;
            float rate = player.stats.fireRateMult;
            float move = player.stats.moveSpeed;
            float max = player.stats.maxHp;
            float hp = player.hp;
            float magnet = player.stats.pickupRadius;
            float fuel = player.fuel;

            bool offered = false;
            UpgradeOption pierce = null;
            for (int i = 0; i < 100 && !offered; i++)
            {
                var opts = Upgrades.Roll(player, rng);
                for (int j = 0; j < opts.Count; j++)
                    if (opts[j].title == "Pierce") { offered = true; pierce = opts[j]; }
            }
            AssertLine(offered && pierce != null, "Pierce card offered", offered ? "ok" : "never rolled");
            if (pierce != null) pierce.apply(player);
            AssertLine(player.bonusPierce == 1, "Pierce card adds 1", "bonus " + player.bonusPierce);
            AssertLine(Near(player.fuel, fuel), "Pierce card does not change Fuel", "fuel " + player.fuel);

            bool again = false;
            for (int i = 0; i < 100; i++)
            {
                var opts = Upgrades.Roll(player, rng);
                for (int j = 0; j < opts.Count; j++)
                    if (opts[j].title == "Pierce") again = true;
            }
            AssertLine(!again, "Pierce card offered at most once", again ? "offered again" : "ok");

            player.aimDir = Vector2.right;
            player.aimPoint = new Vector2(100f, 0f);
            ClearShots();
            new Cannons().Tick(10f, player, this);
            AssertLine(projectiles.Count > 0 && projectiles[0].pierce == 1, "cannon Pierce +1 at spawn", projectiles.Count == 0 ? "no shot" : "pierce " + projectiles[0].pierce);
            ClearShots();
            new Minigun().Tick(10f, player, this);
            AssertLine(projectiles.Count > 0 && projectiles[0].pierce == 1, "minigun Pierce +1 at spawn", projectiles.Count == 0 ? "no shot" : "pierce " + projectiles[0].pierce);
            ClearShots();
            new Sniper().Tick(10f, player, this);
            AssertLine(projectiles.Count > 0 && projectiles[0].pierce == 4, "sniper Pierce +1 at spawn", projectiles.Count == 0 ? "no shot" : "pierce " + projectiles[0].pierce);
            ClearShots();
            new Bolter().Tick(10f, player, this);
            AssertLine(projectiles.Count > 0 && projectiles[0].pierce == 0, "bolter stays off the Pierce card", projectiles.Count == 0 ? "no shot" : "pierce " + projectiles[0].pierce);
            ClearShots();
            player.aimPoint = player.pos + Vector2.right * 3f;
            new RocketLauncher().Tick(10f, player, this);
            AssertLine(projectiles.Count > 0 && projectiles[0].pierce == 0, "rocket stays off the Pierce card", projectiles.Count == 0 ? "no shot" : "pierce " + projectiles[0].pierce);

            var seen = new HashSet<string>();
            for (int i = 0; i < 40; i++)
            {
                var opts = Upgrades.Roll(player, rng);
                for (int j = 0; j < opts.Count; j++)
                    if (seen.Add(opts[j].title)) opts[j].apply(player);
            }
            AssertLine(Near(player.fuel, fuel), "no upgrade changes Fuel", "fuel " + player.fuel);

            player.stats.damageMult = dmg;
            player.stats.fireRateMult = rate;
            player.stats.moveSpeed = move;
            player.stats.maxHp = max;
            player.stats.pickupRadius = magnet;
            player.hp = hp;
            player.bonusPierce = 0;
            player.weapons.Clear();
            player.weapons.Add(new Cannons());
            player.fuel = Player.FuelCapacity;
        }

        void PrepareBarsCapture()
        {
            WipeActors();
            bossWatch = false;
            holdSpawns = true;
            showDebug = true;
            player.weapons.Clear();
            player.weapons.Add(new Cannons());
            player.bonusPierce = 0;
            player.overdriveLeft = 0f;
            player.hurtLockout = 0f;
            ResetDash();
            player.hp = 60f;
            player.fuel = 1f;
            PlaceMech(Vector2.zero);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            shake = 0f;
            kills = 0;
            level = 1;
            xp = 0;
            xpToNext = XpFor(1);
            pendingLevelUps = 0;
            gameTime = 12f;
        }

        void PrepareStillsCapture()
        {
            WipeActors();
            bossWatch = false;
            holdSpawns = true;
            showDebug = false;
            player.weapons.Clear();
            player.weapons.Add(new Cannons());
            player.bonusPierce = 0;
            player.overdriveLeft = 0f;
            player.hurtLockout = 0f;
            ResetDash();
            player.hp = player.stats.maxHp;
            player.fuel = Player.FuelCapacity;
            PlaceMech(Vector2.zero);
            player.Tick(0f, Vector2.zero, Vector2.right, this, false);
            cam.transform.position = new Vector3(0f, 0f, -10f);
            shake = 0f;
            SpawnEnemy(EnemyKind.Normal, new Vector2(1.7f, 0.85f));
            ClearShots();
            SpawnBullet(new Vector2(1.35f, -0.75f), Vector2.right, 14f, 10f, 16.5f, 0, 0.175f, new Color(1f, 0.95f, 0.5f), 0.35f, weapon: WeaponId.Cannons);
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

        void ClearEnemiesQuiet()
        {
            for (int i = enemies.Count - 1; i >= 0; i--)
            {
                Destroy(enemies[i].t.gameObject);
                enemies.RemoveAt(i);
            }
        }

        void SpawnTestBoss()
        {
            // A second press while the Boss is alive does nothing.
            if (BossAlive())
            {
                Notice("Boss already active.");
                return;
            }

            ClearEnemiesQuiet();
            bossWatch = true;
            brandArmed = false;
            fanArmed = false;
            HideBrand();
            HideFan();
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
            GUI.Label(new Rect(0, 460, w, 30), "WASD move, mouse aim, weapons auto-fire, Space Dash, Right Mouse Overdrive, Esc pause", center);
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
            const float barW = 260f;
            Fill(new Rect(0, 0, w, 10), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(0, 0, w * xp / xpToNext, 10), new Color(0.3f, 1f, 0.5f));

            Shadowed(new Rect(16, 16, 420, 22), $"Level {level}    Kills {kills}", body);
            var timeLabel = $"{FormatTime(gameTime)} / {FormatTime(BossTime)}";
            Shadowed(new Rect(0, 16, w, 30), timeLabel, new GUIStyle(center) { fontSize = 24, fontStyle = FontStyle.Bold });

            Shadowed(new Rect(16, 42, barW, 18), $"HP {Mathf.CeilToInt(Mathf.Max(0, player.hp))} / {player.stats.maxHp:0}", small);
            Fill(new Rect(16, 60, barW, 14), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(16, 60, barW * Mathf.Clamp01(player.hp / player.stats.maxHp), 14), new Color(0.9f, 0.25f, 0.3f));

            float fuelFrac = player.fuel / Player.FuelCapacity;
            Shadowed(new Rect(16, 82, barW, 18), $"Fuel {player.fuel:0.00}/{Player.FuelCapacity:0}", small);
            Fill(new Rect(16, 100, barW, 14), new Color(0, 0, 0, 0.6f));
            Fill(new Rect(16, 100, barW * Mathf.Clamp01(fuelFrac), 14), new Color(0.25f, 0.95f, 1f));

            bool ready = player.ultCharge >= player.ultCost;
            string ultLabel = player.OverdriveActive ? $"OVERDRIVE {player.overdriveLeft:0.0}s" : ready ? "OVERDRIVE READY  Right Mouse" : "Overdrive";
            Shadowed(new Rect(16, h - 74, 320, 22), ultLabel, small);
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
                Shadowed(new Rect(px, 80 + i * 44, 320, 20), $"{wpn.Name}  Lv {wpn.level}", small);
                Shadowed(new Rect(px, 98 + i * 44, 320, 20), wpn.Stats(wpn.level), new GUIStyle(small) { fontSize = 12 });
            }

            if (!showDebug) return;
            var st = player.stats;
            var dbg = new StringBuilder();
            dbg.AppendLine("[F1] debug panel");
            dbg.AppendLine($"FPS {1f / smoothedDelta:0}   x{timeScaleSetting:0} speed");
            dbg.AppendLine($"Enemies {enemies.Count}/{MaxEnemies}  (normal {enemies.Count(e => e.kind == EnemyKind.Normal)}, ranged {enemies.Count(e => e.kind == EnemyKind.Ranged)}, elite {enemies.Count(e => e.kind == EnemyKind.Elite)}, boss {enemies.Count(e => e.kind == EnemyKind.Boss)})");
            dbg.AppendLine($"Shots {projectiles.Count}   Gems {gems.Count}");
            dbg.AppendLine($"Spawn rate {SpawnRate:0.0}/s   next swarm {FormatTime(nextWaveTime)}   next elite {FormatTime(nextEliteTime)}");
            dbg.AppendLine($"XP {xp}/{xpToNext}   Ult {player.ultCharge:0}/{player.ultCost:0}");
            dbg.AppendLine($"Dmg x{player.DamageMult:0.00}   Fire rate x{player.FireRateMult:0.00}   Move {player.MoveSpeed:0.0}   Magnet {st.pickupRadius:0.0}");
            dbg.AppendLine($"God mode {(player.godMode ? "ON" : "off")}   Damage taken {player.damageTaken:0}");
            dbg.AppendLine("F2 level up   F3 fill ult   F4 god mode   F5 game speed");
            dbg.AppendLine("Enemy shots that would Hit at drawn radius " + EnemyDrawnRadius.ToString("0.###", CultureInfo.InvariantCulture) + ": " + enemyDrawnRadiusHits);
            for (int i = 0; i < player.weapons.Count; i++)
            {
                var wpn = player.weapons[i];
                var read = shotReadout[(int)wpn.Id];
                float bodies = read.fired > 0 ? (float)read.bodies / read.fired : 0f;
                dbg.AppendLine($"{wpn.Name}: hits {read.hits}, close passes {read.closePasses}, in-view expiries {read.inViewExpiries}, bodies per shot {bodies:0.00}");
            }
            Fill(new Rect(DebugPanelX, 46, 560, 400), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(DebugPanelX + 8, 50, 544, 390), dbg.ToString(), new GUIStyle(small) { fontSize = 13, wordWrap = true });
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
