using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 3·4차 전직 신전.
// 5분(3차) / 10분(4차)부터 1분마다 신전이 하나씩 나타남 (4종 중 하나).
//   내 직업 신전일 확률 = 장신구(신전의 부적)에 따라 25% / 에픽 50% / 레전드 90% (Items/Accessory.cs)
//   3차: 내 직업의 두 신전 중 하나 → 닿으면 그 갈래로 3차 / 4차: 내 갈래 신전 → 4차
//   내 직업 신전이 아니면 40초 뒤 사라지고 1분 뒤 다시 뽑음
// DEV '신전 소환'은 확률 없이 바로 내 직업 신전.
// 화면 밖에 있으면 가장자리에 화살표로 방향을 알려 줌.
// GameHUD가 시작할 때 자동으로 만듭니다. (씬에 따로 넣을 것 없음)
// 그림: Resources/Shrine/shrine_wind|dark|spirit|blood.png
[DisallowMultipleComponent]
public class ShrineSystem : MonoBehaviour
{
    public enum Kind { Wind, Dark, Spirit, Blood }

    private struct Info
    {
        public string title, job, desc, file;
        public Color color;
        public Info(string title, string job, string desc, string file, Color color)
        { this.title = title; this.job = job; this.desc = desc; this.file = file; this.color = color; }
    }

    // 정령·피 신전은 기사(마검사·버서커)가 들어오면 사용
    private static readonly Info[] Infos =
    {
        new Info("바람의 신전", "폭풍 궁수", "바람을 타는 궁수. 공격 속도와 이동 속도로 몰아붙여요.", "shrine_wind", new Color(0.45f, 0.95f, 0.8f)),
        new Info("어둠과 심판의 신전", "그림자 궁수", "어둠 속의 궁수. 강한 한 방으로 적을 심판해요.", "shrine_dark", new Color(0.75f, 0.5f, 1f)),
        new Info("정령의 신전", "마검사", "정령의 힘을 검에 싣는 전사.", "shrine_spirit", new Color(0.5f, 0.72f, 1f)),
        new Info("피의 신전", "버서커", "등 뒤에 떠다니는 검으로 싸우는 전사. 체력이 낮을수록 강해져요.", "shrine_blood", new Color(1f, 0.38f, 0.42f)),
    };

    [Header("나타나는 시간 (분)")]
    [SerializeField, Min(0f)] private float thirdMinute = 5f;
    [SerializeField, Min(0f)] private float fourthMinute = 10f;

    [Header("위치·크기")]
    [Tooltip("플레이어에게서 이 거리 사이 아무 곳에 나타남")]
    [SerializeField] private float minDistance = 9f;
    [SerializeField] private float maxDistance = 14f;
    [Tooltip("너무 멀어지면 (이 거리 이상) 플레이어 쪽으로 다시 옮김")]
    [SerializeField] private float leashDistance = 45f;
    [Tooltip("신전 가로 크기 (월드 단위)")]
    [SerializeField] private float shrineWidth = 2.6f;
    [Tooltip("이 거리 안에 들어오면 창이 뜸")]
    [SerializeField] private float touchRadius = 2.1f; // 신전 가장자리 근처까지 오면 됨 (바위 옆에 있어도 닿게)

    private class Shrine
    {
        public Kind kind;
        public int tier; // 3 또는 4
        public GameObject go;
        public SpriteRenderer glow;
        public SpriteRenderer body, shadow; // 신전 그림 · 바닥 그림자
        public WorldDepthSort depth;        // 팀장 앞뒤 정렬 (캐릭터·나무와 똑같이)
        public RectTransform arrow, arrowImage;
        public Text arrowLabel;
        public bool waitExit; // [나중에] 뒤에는 한 번 멀어졌다가 다시 와야 창이 뜸
        public bool wrong;    // 내 직업 신전이 아님 (40초 뒤 사라짐)
        public float expire;
    }

    [Header("확률 신전")]
    [Tooltip("내 직업 신전이 안 나왔을 때 다시 뽑기까지 (초)")]
    [SerializeField, Min(5f)] private float rerollSeconds = 60f;
    [Tooltip("내 직업이 아닌 신전이 남아 있는 시간 (초)")]
    [SerializeField, Min(5f)] private float wrongLifetime = 40f;
    private float nextRoll;

    [Header("보스 처치 신전")]
    [Tooltip("켜면 시간+확률로도 신전이 나옴 (나중에 쓸 기능 · 지금은 꺼둠)")]
    [SerializeField] private bool randomShrines = false;
    [Tooltip("이 번호의 보스를 잡으면 3차 신전 (0 = 첫 보스)")]
    [SerializeField, Min(0)] private int thirdBossIndex = 0;
    [Tooltip("이 번호의 보스를 잡으면 4차 신전 (1 = 두 번째 보스)")]
    [SerializeField, Min(0)] private int fourthBossIndex = 1;
    private bool thirdEarned, fourthEarned; // 보스를 잡아서 신전 받을 자격이 생김 (아직 그 단계가 아니면 기다렸다가 나옴)

    private void OnEnable() { BossDirector.BossKilled += OnBossKilled; }
    private void OnDisable() { BossDirector.BossKilled -= OnBossKilled; }
    private void OnBossKilled(int index)
    {
        if (index == thirdBossIndex) thirdEarned = true;
        if (index == fourthBossIndex) fourthEarned = true;
    }

    private static ShrineSystem instance;
    private static int closedFrame = -1;
    public static bool IsOpen => instance != null && instance.window != null && instance.window.activeSelf;
    public static bool UsesEscape => IsOpen || closedFrame == Time.frameCount;

    private readonly List<Shrine> shrines = new List<Shrine>();
    private bool thirdSpawned, fourthSpawned;
    private Font font;
    private RectTransform uiRoot;
    private GameObject window;
    private Image windowArt;
    private Text windowTitle, windowJob, windowDesc;
    private Button yesButton, noButton;
    private Text yesLabel;
    private Shrine current;
    private float previousTimeScale = 1f;
    private Sprite glowSprite, arrowSprite;
    private readonly Dictionary<Kind, Sprite> art = new Dictionary<Kind, Sprite>();

    public static void Ensure(GameHUD hud, Font font)
    {
        if (instance != null || hud == null) return;
        instance = hud.gameObject.AddComponent<ShrineSystem>();
        instance.font = font;
        Canvas canvas = hud.GetComponentInParent<Canvas>();
        instance.uiRoot = (RectTransform)(canvas != null ? canvas.transform : hud.transform);
    }

    // DEV 버튼: 지금 상태에 맞는 신전을 바로 소환
    public static string SpawnNow()
    {
        if (instance == null) return "신전 시스템 없음 (HUD가 아직 안 켜짐)";
        int stage = instance.Stage;
        if (stage == 0) return "1차 전직부터 하세요";
        if (stage == 2) { instance.SpawnThird(); return "3차 신전 소환"; }
        if (stage == 3) { instance.SpawnFourth(); return instance.fourthSpawned ? "4차 신전 소환" : "이 직업은 4차가 아직 없어요"; }
        return "이미 4차";
    }

    // ───────── 직업별 (궁수 = JobTierSystem / 기사 = KnightJobSystem) ─────────
    private static bool IsKnight => PlayerProgression.Instance != null && PlayerProgression.Instance.CurrentJob == PlayerJob.Warrior;

    // 0 = 아직 1차 전 / 2 = 3차 전 / 3 = 3차 / 4 = 4차
    private int Stage
    {
        get
        {
            PlayerProgression p = PlayerProgression.Instance;
            if (p == null || p.CurrentJob == PlayerJob.None) return 0;
            if (IsKnight)
            {
                KnightJobSystem k = KnightJobSystem.Instance;
                if (k == null) return 0;
                return k.Tier >= 3 ? k.Tier : 2;
            }
            JobTierSystem t = JobTierSystem.Instance;
            return t != null ? t.Tier : 0;
        }
    }

    private bool ShrinesOn
    {
        get
        {
            if (IsKnight) return KnightJobSystem.Instance != null;
            return JobTierSystem.Instance != null && JobTierSystem.Instance.UsesShrines;
        }
    }

    private static bool BusyChoosing =>
        (JobTierSystem.Instance != null && JobTierSystem.Instance.IsChoosing)
        || (SecondJobSystem.Instance != null && SecondJobSystem.Instance.IsChoosing)
        || (PlayerProgression.Instance != null && PlayerProgression.Instance.IsChoosingJob);

    private void OnDestroy()
    {
        foreach (Shrine s in shrines) Remove(s, false);
        shrines.Clear();
        if (window != null) Destroy(window);
        if (instance == this) instance = null;
    }

    private Transform Player
    {
        get
        {
            if (JobTierSystem.Instance != null) return JobTierSystem.Instance.transform;
            return PlayerProgression.Instance != null ? PlayerProgression.Instance.transform : null;
        }
    }

    private void Update()
    {
        if (IsOpen && Input.GetKeyDown(KeyCode.Escape)) { Close(true); return; }
        if (!ShrinesOn) return;
        int stage = Stage;
        float time = GameSession.Instance != null ? GameSession.Instance.SurvivalTime : 0f;

        // 보스를 잡으면 신전 (그 단계가 되면 바로)
        if (stage == 2 && thirdEarned && !thirdSpawned) SpawnThird();
        if (stage == 3 && fourthEarned && !fourthSpawned && FourthExists) SpawnFourth();

        // [나중에] 시간이 되면 1분마다 하나씩 (장신구 확률로 내 직업 신전)
        if (randomShrines && ((stage == 2 && time >= thirdMinute * 60f) || (stage == 3 && time >= fourthMinute * 60f && FourthExists)))
        {
            if (!HasRight(stage + 1) && !HasWrong() && time >= nextRoll)
            {
                nextRoll = time + rerollSeconds;
                Roll(stage + 1);
            }
        }

        // 이미 지난 단계의 신전은 치우기 (다른 신전으로 전직했거나, 불러오기로 단계가 바뀐 경우)
        for (int i = shrines.Count - 1; i >= 0; i--)
        {
            Shrine s = shrines[i];
            bool expired = s.wrong && Time.time >= s.expire;
            if (s.go == null || expired || stage >= s.tier || (s.tier == 4 && stage < 3)) { Remove(s, true); shrines.RemoveAt(i); }
        }

        Transform player = Player;
        if (player == null) return;
        bool canTouch = Time.timeScale > 0f && !IsOpen && !BusyChoosing && !InventoryUI.IsOpen;

        foreach (Shrine s in shrines)
        {
            Vector2 toShrine = s.go.transform.position - player.position;
            float d = toShrine.magnitude;
            if (d > leashDistance) // 너무 멀리 두고 왔으면 앞쪽으로 다시 데려옴
            {
                s.go.transform.position = FreeSpot((Vector2)player.position, Mathf.Atan2(toShrine.y, toShrine.x) * Mathf.Rad2Deg);
                d = maxDistance;
            }
            if (s.waitExit && d > touchRadius + 0.6f) s.waitExit = false; // [나중에] 뒤 조금만 떨어졌다 오면 다시 뜸
            if (canTouch && !s.waitExit && d <= touchRadius) { Open(s); canTouch = false; }

            // 은은하게 깜빡이는 빛
            if (s.glow != null)
            {
                Color c = s.glow.color;
                c.a = 0.35f + 0.2f * Mathf.Sin(Time.unscaledTime * 2.4f + (int)s.kind);
                s.glow.color = c;
            }
        }
    }

    // 신전도 캐릭터처럼 앞뒤가 바뀜: 캐릭터 발이 신전 발판 가운데보다 위(뒤)면 신전이 캐릭터를 가리고, 아래(앞)면 캐릭터가 신전을 가림
    private void SortShrines()
    {
        // 몸은 팀장 WorldDepthSort가 정렬. 바닥 빛·그림자는 바닥 층(WorldGround)에서 몸 바로 아래
        foreach (Shrine s in shrines)
        {
            if (s.go == null || s.body == null) continue;
            if (s.depth == null)
            {
                // 팀장 정렬 시스템이 없는 버전: 예전처럼 주인공 기준 앞/뒤
                Transform p = Player;
                SpriteRenderer pr = p != null ? p.GetComponent<SpriteRenderer>() : null;
                if (pr == null) continue;
                Bounds b = s.body.bounds;
                bool playerBehind = pr.bounds.min.y > b.min.y + b.size.y * 0.22f;
                s.body.sortingLayerID = pr.sortingLayerID;
                s.body.sortingOrder = pr.sortingOrder + (playerBehind ? 2 : -2);
                if (s.shadow != null) { s.shadow.sortingLayerID = pr.sortingLayerID; s.shadow.sortingOrder = pr.sortingOrder - 6; }
                if (s.glow != null) { s.glow.sortingLayerID = pr.sortingLayerID; s.glow.sortingOrder = pr.sortingOrder - 5; }
                continue;
            }
            int o = s.depth.Order;
            if (s.shadow != null) { s.shadow.sortingLayerName = "WorldGround"; s.shadow.sortingOrder = o - 3; }
            if (s.glow != null) { s.glow.sortingLayerName = "WorldGround"; s.glow.sortingOrder = o - 2; }
        }
    }

    private void LateUpdate()
    {
        SortShrines();
        FixUnderTrees();
        Camera cam = Camera.main;
        foreach (Shrine s in shrines)
        {
            if (s.arrow == null || s.go == null) continue;
            if (cam == null || IsOpen) { s.arrow.gameObject.SetActive(false); continue; }
            Vector3 v = cam.WorldToViewportPoint(s.go.transform.position);
            bool inside = v.z > 0f && v.x > 0.02f && v.x < 0.98f && v.y > 0.04f && v.y < 0.96f;
            s.arrow.gameObject.SetActive(!inside);
            if (inside) continue;

            Vector2 dir = new Vector2(v.x - 0.5f, v.y - 0.5f);
            if (v.z < 0f) dir = -dir;
            if (dir.sqrMagnitude < 0.0001f) dir = Vector2.up;
            Vector2 size = uiRoot.rect.size;
            Vector2 half = size * 0.5f - new Vector2(80f, 80f); // 가장자리에서 조금 안쪽
            Vector2 px = new Vector2(dir.x * size.x, dir.y * size.y);
            float scale = Mathf.Min(Mathf.Abs(half.x / (px.x == 0f ? 0.0001f : px.x)), Mathf.Abs(half.y / (px.y == 0f ? 0.0001f : px.y)));
            s.arrow.anchoredPosition = px * scale;
            float angle = Mathf.Atan2(px.y, px.x) * Mathf.Rad2Deg;
            s.arrowImage.localRotation = Quaternion.Euler(0f, 0f, angle - 90f);
            Vector2 n = px.normalized; // 글자는 화살표 안쪽(화면 가운데 쪽), 옆 가장자리면 더 안쪽으로
            s.arrowLabel.rectTransform.anchoredPosition = new Vector2(-n.x * 150f, -n.y * 50f);
        }
    }

    // ───────── 소환 ─────────

    private bool FourthExists => !IsKnight || (KnightJobSystem.Instance != null && KnightJobSystem.Instance.HasFourth);
    private bool HasRight(int tier) { foreach (Shrine s in shrines) if (!s.wrong && s.tier == tier && s.go != null) return true; return false; }
    private bool HasWrong() { foreach (Shrine s in shrines) if (s.wrong && s.go != null) return true; return false; }

    private Kind MyFourthKind()
    {
        if (IsKnight) return KnightJobSystem.Instance != null && KnightJobSystem.Instance.Branch == KnightBranch.Spellblade ? Kind.Spirit : Kind.Blood;
        return JobTierSystem.Instance != null && JobTierSystem.Instance.Branch == ArcherBranch.Storm ? Kind.Wind : Kind.Dark;
    }

    // 확률 신전 하나
    private void Roll(int tier)
    {
        bool knight = IsKnight;
        Kind[] mine = tier == 3 ? (knight ? new[] { Kind.Spirit, Kind.Blood } : new[] { Kind.Wind, Kind.Dark }) : new[] { MyFourthKind() };
        float chance = Accessory.ShrineChance;
        if (Random.value < chance)
        {
            Kind k = mine[Random.Range(0, mine.Length)];
            if (tier == 3) thirdSpawned = true; else fourthSpawned = true;
            Add(k, tier, Random.Range(0f, 360f));
            InventoryUI.ShowToast(Infos[(int)k].title + "이 나타났어요!  " + (tier == 3 ? "3차" : "4차") + " 전직 (확률 " + Mathf.RoundToInt(chance * 100f) + "%)", Infos[(int)k].color);
            return;
        }
        var others = new System.Collections.Generic.List<Kind>();
        foreach (Kind k in System.Enum.GetValues(typeof(Kind))) if (System.Array.IndexOf(mine, k) < 0) others.Add(k);
        Kind w = others[Random.Range(0, others.Count)];
        Add(w, tier, Random.Range(0f, 360f));
        Shrine last = shrines[shrines.Count - 1];
        last.wrong = true;
        last.expire = Time.time + wrongLifetime;
        InventoryUI.ShowToast(Infos[(int)w].title + "이 나타났어요 (내 직업 신전 아님 · 1분 뒤 다시)", new Color(0.8f, 0.8f, 0.8f));
    }

    private void SpawnThird()
    {
        thirdSpawned = true;
        float a = Random.Range(0f, 360f);
        // 두 신전은 서로 반대쪽 근처에 (한 번에 둘 다 보이지 않게)
        bool knight = IsKnight;
        Add(knight ? Kind.Spirit : Kind.Wind, 3, a);
        Add(knight ? Kind.Blood : Kind.Dark, 3, a + Random.Range(140f, 220f));
        InventoryUI.ShowToast("신전 2개가 나타났어요!  화살표를 따라가 3차 전직", new Color(1f, 0.85f, 0.45f));
    }

    private void SpawnFourth()
    {
        Kind k;
        if (IsKnight)
        {
            KnightJobSystem kn = KnightJobSystem.Instance;
            if (kn == null || !kn.HasFourth) return; // 이 갈래는 4차가 아직 없음
            k = kn.Branch == KnightBranch.Spellblade ? Kind.Spirit : Kind.Blood;
        }
        else
        {
            JobTierSystem tier = JobTierSystem.Instance;
            if (tier == null) return;
            k = tier.Branch == ArcherBranch.Storm ? Kind.Wind : Kind.Dark;
        }
        fourthSpawned = true;
        Add(k, 4, Random.Range(0f, 360f));
        InventoryUI.ShowToast(Infos[(int)k].title + "이 다시 나타났어요!  4차 전직", Infos[(int)k].color);
    }

    private void Add(Kind kind, int tier, float angle)
    {
        Transform player = Player;
        Vector2 center = player != null ? (Vector2)player.position : Vector2.zero;
        Vector2 pos = FreeSpot(center, angle);

        Shrine s = new Shrine { kind = kind, tier = tier };
        s.go = new GameObject("Shrine_" + kind + "_" + tier);
        s.go.transform.position = pos;

        Sprite sprite = Art(kind);
        float width = sprite != null ? sprite.bounds.size.x : 1f;
        float scale = width > 0f ? shrineWidth / width : 1f;

        // 바닥 빛
        var glowGo = new GameObject("Glow");
        glowGo.transform.SetParent(s.go.transform, false);
        glowGo.transform.localPosition = new Vector3(0f, -shrineWidth * 0.22f, 0f);
        glowGo.transform.localScale = new Vector3(shrineWidth * 1.5f, shrineWidth * 0.6f, 1f);
        s.glow = glowGo.AddComponent<SpriteRenderer>();
        s.glow.sprite = GlowSprite();
        Color gc = Infos[(int)kind].color; gc.a = 0.4f;
        s.glow.color = gc;
        s.glow.sortingOrder = -2;

        var body = new GameObject("Body");
        body.transform.SetParent(s.go.transform, false);
        body.transform.localScale = Vector3.one * scale;
        SpriteRenderer sr = body.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        if (sprite == null) { sr.sprite = GlowSprite(); sr.color = Infos[(int)kind].color; }
        sr.sortingOrder = -1;
        s.body = sr;

        // 팀장 앞뒤 정렬에 연결: 발판 가운데쯤이 "발밑"
        //  - 캐릭터가 신전 뒤로 가면 신전이 가리고 캐릭터는 실루엣 (신전 = 나무 같은 장애물)
        //  - 신전이 나무·바위 뒤에 있으면 가려진 부분이 캐릭터처럼 하늘색 실루엣
        if (sprite != null)
        {
            Bounds lb = sprite.bounds; // 몸 그림 기준(로컬) 크기
            Vector2 foot = new Vector2(lb.center.x, lb.min.y + lb.size.y * 0.22f);
            s.depth = WorldSortUtil.AddDepth(body, new[] { sr }, foot, true);
            if (s.depth != null) WorldSortUtil.AddSilhouette(body, sr, s.depth, WorldSortUtil.PlayerLook());
        }

        // 바닥 그림자 (신전 발판 아래 납작한 검은 타원)
        var shGo = new GameObject("Shadow");
        shGo.transform.SetParent(s.go.transform, false);
        s.shadow = shGo.AddComponent<SpriteRenderer>();
        s.shadow.sprite = GlowSprite();
        s.shadow.color = new Color(0f, 0f, 0f, 0.45f);
        s.shadow.sortingOrder = -3;
        if (sprite != null)
        {
            Bounds b = sr.bounds;
            shGo.transform.position = new Vector3(b.center.x, b.min.y + b.size.y * 0.06f, 0f);
            shGo.transform.localScale = new Vector3(b.size.x * 1.15f, b.size.x * 0.32f, 1f);
        }

        BuildArrow(s);
        shrines.Add(s);
    }

    // 바위·나무·벽(막히는 콜라이더) 위가 아닌 빈 땅을 찾음. 못 찾으면 처음 자리
    private Vector2 FreeSpot(Vector2 center, float angle)
    {
        Vector2 first = Vector2.zero;
        // 나무 그림(잎이 넓게 퍼짐) 목록: 나무 아래에 신전이 묻히지 않게
        var trees = TreeBounds(null);
        for (int tryN = 0; tryN < 24; tryN++)
        {
            float a = (angle + tryN * 47f) * Mathf.Deg2Rad;
            float r = Random.Range(minDistance, maxDistance);
            Vector2 p = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
            if (tryN == 0) first = p;
            if (IsFree(p, shrineWidth * 0.75f) && !UnderTree(p, trees)) return p;
        }
        return first;
    }

    // 맵의 나무(잎 = Tree_*, 기둥 = 나무_기둥_*)와 바위(Rock_*, 돌_본체_*) — 그림자는 빼고
    private static bool IsTreeOrRock(string n) =>
        !n.Contains("그림자") && (n.StartsWith("나무_") || n.StartsWith("Tree") || n.StartsWith("Rock") || n.StartsWith("돌_"));

    private static System.Collections.Generic.List<Bounds> TreeBounds(System.Collections.Generic.List<int> orders)
    {
        var list = new System.Collections.Generic.List<Bounds>();
        foreach (SpriteRenderer r in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            if (r != null && r.enabled && r.gameObject.activeInHierarchy && IsTreeOrRock(r.name))
            {
                list.Add(r.bounds);
                if (orders != null) orders.Add(r.sortingOrder);
            }
        return list;
    }

    // 맵 조각이 나중에 생겨서 신전이 나무 밑에 깔리면: 화면 밖일 때 빈 땅으로 옮김
    private float nextTreeCheck;
    private readonly System.Collections.Generic.List<int> treeOrders = new System.Collections.Generic.List<int>();
    private System.Collections.Generic.List<Bounds> treeCache = new System.Collections.Generic.List<Bounds>();
    private void FixUnderTrees()
    {
        if (shrines.Count == 0) return;
        if (Time.unscaledTime >= nextTreeCheck)
        {
            nextTreeCheck = Time.unscaledTime + 0.5f;
            treeOrders.Clear();
            treeCache = TreeBounds(treeOrders);
            Transform player = Player;
            Camera cam = Camera.main;
            foreach (Shrine s in shrines)
            {
                if (s.go == null || IsOpen) continue;
                Vector2 pos = s.go.transform.position;
                if (!UnderTree(pos, treeCache)) continue;
                Vector3 v = cam != null ? cam.WorldToViewportPoint(pos) : Vector3.zero;
                bool onScreen = cam != null && v.z > 0f && v.x > -0.15f && v.x < 1.15f && v.y > -0.15f && v.y < 1.15f;
                if (!onScreen && player != null)
                {
                    Vector2 to = pos - (Vector2)player.position;
                    s.go.transform.position = FreeSpot((Vector2)player.position, Mathf.Atan2(to.y, to.x) * Mathf.Rad2Deg);
                }
            }
        }
    }

    private bool UnderTree(Vector2 p, System.Collections.Generic.List<Bounds> trees)
    {
        var mine = new Bounds(new Vector3(p.x, p.y + shrineWidth * 0.3f, 0f), new Vector3(shrineWidth * 1.1f, shrineWidth * 1.0f, 10f));
        foreach (Bounds b in trees)
        {
            Bounds t = b; t.size = new Vector3(t.size.x, t.size.y, 10f);
            t.center = new Vector3(t.center.x, t.center.y, 0f);
            if (t.Intersects(mine)) return true;
        }
        return false;
    }

    private static bool IsFree(Vector2 p, float radius)
    {
        foreach (Collider2D c in Physics2D.OverlapCircleAll(p, radius))
        {
            if (c == null || c.isTrigger) continue;
            if (c.GetComponentInParent<EnemyHealth>() != null) continue; // 몹은 움직이니 상관없음
            if (JobTierSystem.Instance != null && c.transform.IsChildOf(JobTierSystem.Instance.transform)) continue;
            if (PlayerProgression.Instance != null && c.transform.IsChildOf(PlayerProgression.Instance.transform)) continue;
            if (c.attachedRigidbody != null && c.attachedRigidbody.bodyType == RigidbodyType2D.Dynamic) continue; // 플레이어 등 움직이는 것
            return false; // 바위·나무·벽
        }
        return true;
    }

    private void Remove(Shrine s, bool fade)
    {
        if (s.go != null) Destroy(s.go);
        if (s.arrow != null) Destroy(s.arrow.gameObject);
        if (current == s) Close(true);
    }

    // 창에 띄울 직업 그림 (Resources/JobArt/shrine_spellblade · shrine_berserker) — 없으면 신전 그림
    private Sprite WinArt(Kind kind)
    {
        string id = kind == Kind.Spirit ? "shrine_spellblade" : kind == Kind.Blood ? "shrine_berserker" : null;
        if (id != null)
        {
            Texture2D tex = Resources.Load<Texture2D>("JobArt/" + id);
            if (tex != null) return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        return Art(kind);
    }

    private Sprite Art(Kind kind)
    {
        if (art.TryGetValue(kind, out Sprite cached) && cached != null) return cached;
        string path = "Shrine/" + Infos[(int)kind].file;
        Sprite s = Resources.Load<Sprite>(path);
        if (s == null)
        {
            Texture2D tex = Resources.Load<Texture2D>(path);
            if (tex != null) s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.2f), 100f);
        }
        if (s != null && s.texture != null) s.texture.filterMode = FilterMode.Point; // 도트가 번지지 않게
        art[kind] = s;
        return s;
    }

    private Sprite GlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                float t = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, t * t));
            }
        tex.Apply();
        glowSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), n);
        return glowSprite;
    }

    private Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;
        const int w = 16, h = 16;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                // 위를 가리키는 삼각형 + 어두운 테두리
                float half = (h - 1 - y) * 0.5f;
                float c = (w - 1) * 0.5f;
                bool inTri = Mathf.Abs(x - c) <= half && y >= 1;
                bool inner = Mathf.Abs(x - c) <= half - 1.2f && y >= 2 && y <= h - 3;
                tex.SetPixel(x, y, inner ? Color.white : inTri ? new Color(0.1f, 0.06f, 0.04f, 1f) : new Color(0, 0, 0, 0));
            }
        tex.Apply();
        arrowSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
        return arrowSprite;
    }

    private void BuildArrow(Shrine s)
    {
        if (uiRoot == null) return;
        Info info = Infos[(int)s.kind];
        RectTransform a = Node("ShrineArrow", uiRoot, new Vector2(46f, 46f));
        a.SetAsFirstSibling(); // 다른 창보다 뒤
        RectTransform pointer = Node("Pointer", a, new Vector2(46f, 46f));
        Image img = pointer.gameObject.AddComponent<Image>();
        img.sprite = ArrowSprite();
        img.color = info.color;
        img.raycastTarget = false;
        RectTransform labelRect = Node("Label", a, new Vector2(260f, 34f));
        Text t = AddText(labelRect, info.title, 22, info.color, TextAnchor.MiddleCenter);
        JobWindowSkin.Outline(t, 2f);
        s.arrow = a;
        s.arrowImage = pointer;
        s.arrowLabel = t;
        a.gameObject.SetActive(false);
    }

    // ───────── 창 ─────────

    private void Open(Shrine s)
    {
        Info info = Infos[(int)s.kind];
        s.waitExit = true;

        if (s.wrong)
        {
            ShowWindow(info.title, info.color, Art(s.kind), "내 직업 신전이 아니에요",
                info.job + "의 신전이에요. 곧 사라지고 1분 뒤 다른 신전이 나타나요.\n" + Accessory.Summary +
                "\n(보스가 떨어뜨리는 신전의 부적을 끼면 확률이 올라가요)", null, null);
            current = s;
            return;
        }

        if (IsKnight)
        {
            KnightJobSystem k = KnightJobSystem.Instance;
            if (k == null) return;
            if (s.tier == 4)
            {
                ShowWindow(info.title, info.color, WinArt(s.kind), "4차 전직  →  " + k.FourthName, k.FourthDescription,
                    "4차 전직", () => { if (k.Advance4()) Done(k.FourthName, info.color); });
                current = s;
                return;
            }
            KnightBranch kb = s.kind == Kind.Spirit ? KnightBranch.Spellblade : KnightBranch.Berserker;
            bool kReady = k.Tier >= 2;
            ShowWindow(info.title, info.color, WinArt(s.kind),
                kReady ? "3차 전직  →  " + info.job : "아직 전직할 수 없어요",
                kReady ? info.desc : "2차 전직을 먼저 마치고 다시 오세요.\n(신전은 그대로 남아 있어요)",
                kReady ? JobWindowSkin.WithRo(info.job) + " 전직" : null,
                () => { if (k.Advance3(kb)) Done(info.job, info.color); });
            current = s;
            return;
        }

        JobTierSystem tier = JobTierSystem.Instance;
        if (tier == null) return;
        if (s.tier == 4) // 4차는 원래 4차 창(스킬 목록)을 신전 이름으로 띄움
        {
            tier.ShrineFourth(info.title);
            return;
        }
        ArcherBranch branch = s.kind == Kind.Wind ? ArcherBranch.Storm : ArcherBranch.Shadow;
        bool ready = tier.SecondJobDone;
        ShowWindow(info.title, info.color, Art(s.kind),
            ready ? "3차 전직  →  " + info.job : "아직 전직할 수 없어요",
            ready ? info.desc : "2차 전직을 먼저 마치고 다시 오세요.\n(신전은 그대로 남아 있어요)",
            ready ? JobWindowSkin.WithRo(info.job) + " 전직" : null,
            () => { if (tier.ShrineThird(branch)) Done(info.job, info.color); });
        current = s;
    }

    private static void Done(string job, Color color)
    {
        InventoryUI.ShowToast(job + "(으)로 전직했어요!", color);
        SaveSystem.SaveNow();
    }

    // 다른 곳(기사 2차 전직 등)에서도 쓰는 확인 창. yesText가 null이면 [닫기]만 나옴
    public static bool Prompt(string title, Color color, Sprite art, string line, string desc, string yesText, System.Action onYes)
    {
        if (instance == null || IsOpen) return false;
        instance.current = null;
        instance.ShowWindow(title, color, art, line, desc, yesText, onYes);
        return true;
    }

    private System.Action onYes;

    private void ShowWindow(string title, Color color, Sprite art, string line, string desc, string yesText, System.Action yes)
    {
        if (window == null) BuildWindow();
        onYes = yes;
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        window.SetActive(true);
        window.transform.SetAsLastSibling();

        windowArt.sprite = art;
        windowArt.enabled = art != null;
        RectTransform job = windowJob.rectTransform, d = windowDesc.rectTransform;
        float x = art != null ? 140f : 0f; // 그림이 없으면 글자를 가운데로
        job.anchoredPosition = new Vector2(x, job.anchoredPosition.y);
        d.anchoredPosition = new Vector2(x, d.anchoredPosition.y);
        job.sizeDelta = new Vector2(art != null ? 450f : 720f, job.sizeDelta.y);
        d.sizeDelta = new Vector2(art != null ? 450f : 720f, d.sizeDelta.y);
        windowTitle.text = title;
        windowTitle.color = color;
        windowJob.text = line;
        windowDesc.text = desc;
        bool ready = !string.IsNullOrEmpty(yesText);
        yesButton.gameObject.SetActive(ready);
        yesLabel.text = ready ? yesText : "";
        noButton.GetComponentInChildren<Text>().text = ready ? "나중에" : "닫기";
        JobWindowSkin.FitRow(-170f, 28f, ready ? new[] { yesButton, noButton } : new[] { noButton });
    }

    private void Confirm()
    {
        System.Action yes = onYes;
        onYes = null;
        Close(true);
        yes?.Invoke();
    }

    private void Close(bool resume)
    {
        if (current != null) current.waitExit = true;
        current = null;
        if (window != null && window.activeSelf)
        {
            window.SetActive(false);
            closedFrame = Time.frameCount;
            if (resume) Time.timeScale = previousTimeScale;
        }
    }

    private void Later() => Close(true);

    private void BuildWindow()
    {
        RectTransform win = Node("ShrineWindow", uiRoot, Vector2.zero);
        win.anchorMin = Vector2.zero; win.anchorMax = Vector2.one;
        win.offsetMin = win.offsetMax = Vector2.zero;
        window = win.gameObject;
        Image dim = win.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.55f);

        PixelUISprites px = PixelUISprites.Instance;
        RectTransform panel = Node("Panel", win, new Vector2(860f, 520f));
        Image panelImage = panel.gameObject.AddComponent<Image>();
        if (px != null && px.panel != null)
        {
            panelImage.sprite = px.panel;
            panelImage.type = px.panelTiled ? Image.Type.Tiled : Image.Type.Sliced;
            panelImage.fillCenter = true;
            panelImage.pixelsPerUnitMultiplier = px.panelMultiplier;
            panelImage.color = Color.white;
        }
        else panelImage.color = new Color(0.12f, 0.09f, 0.07f, 0.97f);

        windowTitle = AddText(Node("Title", panel, new Vector2(760f, 64f)), "", 46, Color.white, TextAnchor.MiddleCenter);
        windowTitle.rectTransform.anchoredPosition = new Vector2(0f, 196f);
        JobWindowSkin.Outline(windowTitle, 3f);

        RectTransform artRect = Node("Art", panel, new Vector2(270f, 220f));
        artRect.anchoredPosition = new Vector2(-235f, 10f);
        windowArt = artRect.gameObject.AddComponent<Image>();
        windowArt.preserveAspect = true;
        windowArt.raycastTarget = false;

        windowJob = AddText(Node("Job", panel, new Vector2(450f, 50f)), "", 34, new Color(1f, 0.85f, 0.45f), TextAnchor.MiddleLeft);
        windowJob.rectTransform.anchoredPosition = new Vector2(140f, 60f);
        JobWindowSkin.Outline(windowJob, 2f);
        windowDesc = AddText(Node("Desc", panel, new Vector2(450f, 120f)), "", 24, new Color(0.93f, 0.88f, 0.8f), TextAnchor.UpperLeft);
        windowDesc.rectTransform.anchoredPosition = new Vector2(140f, -35f);
        windowDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        windowDesc.lineSpacing = 1.15f;
        // 설명이 길면 글자를 줄여서 칸 안에 (버튼과 겹치지 않게)
        windowDesc.verticalOverflow = VerticalWrapMode.Truncate;
        windowDesc.resizeTextForBestFit = true;
        windowDesc.resizeTextMinSize = 14;
        windowDesc.resizeTextMaxSize = 24;

        yesButton = MakeButton("Yes", panel, "", 28, new Vector2(300f, 70f), Confirm);
        yesLabel = yesButton.GetComponentInChildren<Text>();
        JobWindowSkin.SkinButton(yesButton, JobWindowSkin.ButtonGreen);
        noButton = MakeButton("Later", panel, "나중에", 28, new Vector2(220f, 70f), Later);
        JobWindowSkin.SkinButton(noButton, JobWindowSkin.ButtonNormal);
        ((RectTransform)yesButton.transform).anchoredPosition = new Vector2(-130f, -170f);
        ((RectTransform)noButton.transform).anchoredPosition = new Vector2(170f, -170f);

        window.SetActive(false);
    }

    // ───────── UI 도우미 ─────────

    private static RectTransform Node(string name, Transform parent, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        RectTransform r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size;
        r.anchoredPosition = Vector2.zero;
        return r;
    }

    private Text AddText(RectTransform rect, string value, int size, Color color, TextAnchor anchor)
    {
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.color = color;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    private Button MakeButton(string name, Transform parent, string caption, int fontSize, Vector2 size, UnityEngine.Events.UnityAction onClick)
    {
        RectTransform rect = Node(name, parent, size);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(0.32f, 0.24f, 0.17f, 0.95f);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(onClick);
        RectTransform labelRect = Node("Text", rect, Vector2.zero);
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        Text t = AddText(labelRect, caption, fontSize, new Color(1f, 0.96f, 0.88f), TextAnchor.MiddleCenter);
        JobWindowSkin.Outline(t, 2f);
        return button;
    }
}
