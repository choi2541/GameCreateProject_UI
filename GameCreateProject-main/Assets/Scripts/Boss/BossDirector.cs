using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// 보스 등장 관리 + 보스 UI (임시)
//  - 생존 시간 5분 / 10분 / 15분에 보스 등장 (점점 강해짐, 15분 보스는 3페이즈)
//  - 등장 전 경고 + 화면 가장자리 화살표로 어느 방향에서 오는지 표시 (방향은 랜덤)
//  - 보스가 화면 밖에 있으면 화살표가 계속 보스 방향을 가리킴
//  - 화면 위쪽(시간 아래)에 보스 이름 + 체력바 + 페이즈, 기술 사용 시 기술 이름 표시
//  - 처치하면 경험치 + 증강 선택 창
//
// 씬의 BossSystem 오브젝트에 붙습니다. (Tools > Game UI > Setup Boss + Mob HP Bars)
// 빼려면: BossSystem 오브젝트 삭제 + Boss 폴더 삭제. 다른 파일은 이 폴더를 참조하지 않습니다.
[DisallowMultipleComponent]
public class BossDirector : MonoBehaviour
{
    [Serializable]
    public class BossTier
    {
        public string displayName = "보스";
        [Tooltip("등장 시간 (생존 시간, 초)")]
        public float spawnTime = 300f;
        [Min(1)] public int maxHealth = 250;
        [Min(0.1f)] public float moveSpeed = 1.6f;
        [Tooltip("크기 배율 (1 = 1칸)")]
        [Min(0.5f)] public float scale = 2f;
        public Color color = new Color(0.55f, 0.1f, 0.12f);
        [Tooltip("보스 이미지. 비워두면 임시 원")]
        public Sprite sprite;
        [Min(0)] public int contactDamage = 1;
        [Min(0)] public int attackDamage = 2;
        [Tooltip("공격 사이 간격 (초)")]
        [Min(0.3f)] public float attackInterval = 3f;
        [Range(1, 3)] public int phases = 1;
        [Tooltip("페이즈 이름 (1페이즈부터)")]
        public string[] phaseNames = new string[0];
        public BossController.Pattern[] patterns = { BossController.Pattern.Slam, BossController.Pattern.Charge };
        [Min(0)] public int expReward = 10;
        [Tooltip("보스 종류 (전용 기술·기술 이름)")]
        public BossTheme theme = BossTheme.Default;
        [Tooltip("그림 폴더 이름 Resources/SkillFx/<이름>/ (sprite가 비어 있을 때 사용, 칸이 여러 개면 번갈아 보여 줌)")]
        public string artId = "";
        [HideInInspector] public int tierIndex;
    }

    [SerializeField]
    private BossTier[] tiers =
    {
        new BossTier
        {
            displayName = "숲의 파수꾼", spawnTime = 300f, maxHealth = 250, moveSpeed = 1.6f, scale = 2f,
            color = new Color(0.45f, 0.3f, 0.15f), attackInterval = 3f, phases = 1, expReward = 10,
            patterns = new[] { BossController.Pattern.Slam, BossController.Pattern.Charge }
        },
        new BossTier
        {
            displayName = "붉은 송곳니", spawnTime = 600f, maxHealth = 600, moveSpeed = 1.9f, scale = 2.4f,
            color = new Color(0.65f, 0.12f, 0.12f), attackInterval = 2.4f, phases = 1, expReward = 20,
            patterns = new[] { BossController.Pattern.Slam, BossController.Pattern.Charge, BossController.Pattern.Radial }
        },
        new BossTier
        {
            displayName = "타락한 고목왕", spawnTime = 900f, maxHealth = 1400, moveSpeed = 2f, scale = 2.8f,
            color = new Color(0.3f, 0.12f, 0.35f), attackInterval = 2.2f, phases = 3, expReward = 40,
            phaseNames = new[] { "1페이즈", "2페이즈 · 분노", "3페이즈 · 광폭화" },
            patterns = new[] { BossController.Pattern.Slam, BossController.Pattern.Charge }
        },
    };

    [Tooltip("켜면 보스 3마리를 오크 족장 / 뿌리의 고목왕 / 망령 기마대장으로 (등장 시간은 위 값 그대로)")]
    [SerializeField] private bool themedBosses = true;

    // 오크 족장 → 고목왕 → 기마대장. 1단계 몹(고블린) → 2단계(나무) → 3단계(언데드)와 짝
    private static BossTier[] ThemedTiers() => new[]
    {
        new BossTier
        {
            displayName = "오크 족장", spawnTime = 300f, maxHealth = 260, moveSpeed = 1.7f, scale = 2.3f,
            color = new Color(0.4f, 0.6f, 0.3f), attackInterval = 2.2f, phases = 1, expReward = 10,
            theme = BossTheme.Orc, artId = "boss_orc",
            // 일반 공격(멀면 휘두르기 / 가까우면 찍기)과 큰 기술(도약 강타 · 회전 베기→분쇄의 고리)을 번갈아
            patterns = new[] { BossController.Pattern.SwingSlam, BossController.Pattern.Crescendo, BossController.Pattern.WhirlDonut }
        },
        new BossTier
        {
            displayName = "뿌리 포식자", spawnTime = 600f, maxHealth = 650, moveSpeed = 1.0f, scale = 3f,
            color = new Color(0.4f, 0.5f, 0.25f), attackInterval = 1.9f, phases = 1, expReward = 20,
            theme = BossTheme.Root, artId = "boss_root",
            // 일반 공격(쓸기)과 큰 기술(땅속 뿌리 · 짓누르고 휩쓸기 · 십자 뿌리 찍기)을 번갈아
            patterns = new[] { BossController.Pattern.Sweep, BossController.Pattern.RootLine, BossController.Pattern.SlamCombo, BossController.Pattern.XStrike }
        },
        new BossTier
        {
            displayName = "망령 기마대장", spawnTime = 900f, maxHealth = 1450, moveSpeed = 2.2f, scale = 2.8f,
            color = new Color(0.3f, 0.2f, 0.4f), attackInterval = 2.1f, phases = 3, expReward = 40,
            theme = BossTheme.Rider, artId = "boss_rider",
            phaseNames = new[] { "1페이즈", "2페이즈 · 망령의 행군", "3페이즈 · 죽음의 질주" },
            patterns = new[] { BossController.Pattern.Charge, BossController.Pattern.LanceRush, BossController.Pattern.GhostSword, BossController.Pattern.Lance, BossController.Pattern.Slam, BossController.Pattern.Radial }
        },
    };

    [SerializeField, Min(0f)] private float warningSeconds = 3f;
    [SerializeField] private bool offerAugmentOnKill = true;
    [Tooltip("마지막 보스(15분)를 쓰러뜨리면 게임 클리어 (GameClear가 화면 표시)")]
    [SerializeField] private bool lastBossEndsGame = true;

    // 마지막 보스 처치 → GameClear가 받아서 클리어 화면을 띄움
    public event Action FinalBossDefeated;
    [Tooltip("비워두면 맑은 고딕 등 PC 기본 한글 폰트")]
    [SerializeField] private Font uiFont;

    [SerializeField] private AudioClip orcBattleMusic;
    [SerializeField] private AudioClip orcWarningSound;
    private BossController musicOwner;

    private void EndOrcMusic()
    {
        if (GameAudio.Instance != null) GameAudio.Instance.SetBattleMusic(null);
        musicOwner = null;
    }

    private int nextTier;
    private bool spawning;
    private BossController boss;
    private Vector2 incomingDirection;
    private bool showIncoming;

    // UI
    private GameObject canvasObject;
    private RectTransform canvasRect;
    private Font runtimeFont;
    private GameObject barRoot;
    private Text nameText;
    private Text phaseText;
    private RectTransform fill;
    private Text calloutText;
    private Text bannerTitle;
    private Text bannerSub;
    private GameObject banner;
    private RectTransform arrow;
    private RectTransform arrowLabel;
    private float calloutTimer;
    private float bannerTimer;

    private void Awake()
    {
        if (themedBosses)
        {
            BossTier[] themed = ThemedTiers();
            for (int i = 0; i < themed.Length && i < tiers.Length; i++)
                themed[i].spawnTime = tiers[i].spawnTime; // 등장 시간은 씬에 저장된 값 유지
            tiers = themed;
        }
        for (int i = 0; i < tiers.Length; i++)
            tiers[i].tierIndex = i;

        BuildUI();
    }

    private void OnDestroy()
    {
        if (musicOwner != null) EndOrcMusic();
        if (canvasObject != null) Destroy(canvasObject);
        if (runtimeFont != null) Destroy(runtimeFont);
    }

    private void Update()
    {
        GameSession session = GameSession.Instance;
        if (session != null && !session.IsGameOver && !spawning
            && nextTier < tiers.Length && session.SurvivalTime >= tiers[nextTier].spawnTime)
        {
            StartCoroutine(SpawnRoutine(nextTier));
            nextTier++;
        }
    }

    private void LateUpdate()
    {
        UpdateBar();
        UpdateArrow();
        UpdateTexts();
    }

    // ───────── 테스트 (플레이 중 컴포넌트 ⋮ 메뉴) ─────────
    [ContextMenu("테스트: 5분 보스 지금 소환")] private void Test1() => TestSpawn(0);
    [ContextMenu("테스트: 10분 보스 지금 소환")] private void Test2() => TestSpawn(1);
    [ContextMenu("테스트: 15분 보스(3페이즈) 지금 소환")] private void Test3() => TestSpawn(2);

    private void TestSpawn(int index)
    {
        if (Application.isPlaying && !spawning && index < tiers.Length)
            StartCoroutine(SpawnRoutine(index));
    }

    // ───────── 등장 ─────────

    private IEnumerator SpawnRoutine(int index)
    {
        spawning = true;
        BossTier tier = tiers[index];
        PlayerHealth player = BossUtil.Player();
        Vector2 center = player != null ? (Vector2)player.transform.position : Vector2.zero;

        incomingDirection = SkillUtil.Rotate(Vector2.right, UnityEngine.Random.Range(0f, 360f));
        showIncoming = true;
        if (tier.theme == BossTheme.Orc) SkillSound.Play(orcWarningSound);
        ShowBanner("WARNING", $"{tier.displayName} 이(가) {BossUtil.CompassName(incomingDirection)}에서 다가옵니다", warningSeconds + 1f);
        yield return new WaitForSeconds(warningSeconds);

        // 카메라 바로 바깥, 정해진 방향에 생성
        if (player != null) center = player.transform.position;
        Camera cam = GameCamera.Get(); // Tag가 MainCamera가 아니어도 동작
        float distance = cam != null && cam.orthographic
            ? Mathf.Max(cam.orthographicSize * cam.aspect, cam.orthographicSize) + tier.scale + 1f
            : 12f;
        Vector2 position = center + incomingDirection * distance;

        Transform container = SkillUtil.EnemyContainer(null);
        int layer = 0;
        if (container != null && container.childCount > 0)
            layer = container.GetChild(0).gameObject.layer; // 일반 몹과 같은 레이어 (평타가 맞도록)

        // 보스 본체는 적 목록 밖에 둠 (스킬 판정은 판정점이 담당 → 중복 피해 방지)
        GameObject obj = new GameObject($"Boss_{tier.displayName}");
        obj.transform.position = position;
        BossController.FxW("boss_entrance", position + Vector2.up * tier.scale * 0.4f, tier.scale * 2.6f, 1.0f, 40); // 땅에서 어둠이 솟으며 등장

        boss = obj.AddComponent<BossController>();
        Sprite[] look = tier.sprite == null && !string.IsNullOrEmpty(tier.artId) ? SkillFx.Frames(tier.artId) : null;
        boss.Init(tier, tier.sprite != null ? tier.sprite : (look != null ? look[0] : null), layer, container);
        if (look != null && look.Length > 1) obj.AddComponent<BossLook>().Init(look, tier.artId);
        if (player != null && player.TryGetComponent<CharacterGroundShadow>(out var groundShadow))
            groundShadow.AddBossShadow(obj.GetComponent<SpriteRenderer>());
        boss.SkillAnnounced += name => ShowCallout($"【 {name} 】");
        boss.PhaseChanged += (phase, title) =>
        {
            ShowBanner(title, $"{tier.displayName} 의 힘이 강해집니다", 2f);
            ShowCallout(title);
        };
        boss.Died += OnBossDied;
        if (tier.theme == BossTheme.Orc && orcBattleMusic != null)
        {
            musicOwner = boss;
            GameAudio.Instance?.SetBattleMusic(orcBattleMusic);
        }

        showIncoming = false;
        spawning = false;
    }

    // 보스 처치 알림 (0 = 1번째 보스, 1 = 2번째 보스 …) — 신전이 이걸 듣고 나타남
    public static System.Action<int> BossKilled;

    private void OnBossDied(BossController dead)
    {
        BossKilled?.Invoke(dead.TierIndex);
        ShowBanner("BOSS DEFEATED", $"{dead.DisplayName} 처치!", 2.5f);
        if (dead == musicOwner) EndOrcMusic();
        if (boss == dead) boss = null;

        bool final = lastBossEndsGame && dead.TierIndex == tiers.Length - 1;
        if (final)
        {
            FinalBossDefeated?.Invoke();
            return; // 마지막 보스는 증강 대신 클리어
        }
        if (offerAugmentOnKill)
            AugmentSystem.Offer();
    }

    // ───────── UI ─────────

    private void UpdateBar()
    {
        bool show = boss != null && !boss.IsDead;
        if (barRoot.activeSelf != show)
            barRoot.SetActive(show);
        if (!show)
            return;

        float ratio = Mathf.Clamp01((float)boss.CurrentHp / boss.MaxHp);
        fill.anchorMax = new Vector2(ratio, 1f);
        nameText.text = boss.DisplayName;
        phaseText.text = boss.PhaseCount > 1 ? $"PHASE {boss.Phase} / {boss.PhaseCount}" : "";
        fill.GetComponent<Image>().color = boss.IsTransitioning
            ? Color.Lerp(new Color(1f, 0.85f, 0.4f), Color.white, Mathf.PingPong(Time.time * 4f, 1f))
            : new Color(0.85f, 0.15f, 0.18f);
    }

    private void UpdateArrow()
    {
        Camera cam = GameCamera.Get(); // Tag가 MainCamera가 아니어도 동작
        Vector2 target = Vector2.zero;
        bool show = false;
        PlayerHealth player = BossUtil.Player();

        if (showIncoming && player != null)
        {
            target = (Vector2)player.transform.position + incomingDirection * 50f;
            show = true;
        }
        else if (boss != null && !boss.IsDead)
        {
            target = boss.transform.position;
            show = !SkillUtil.IsInsideCamera(target, -0.5f);
        }

        if (cam == null || !show)
        {
            arrow.gameObject.SetActive(false);
            return;
        }

        arrow.gameObject.SetActive(true);
        Vector2 screenCenter = new Vector2(Screen.width, Screen.height) * 0.5f;
        Vector2 screenPos = cam.WorldToScreenPoint(target);
        Vector2 dir = (screenPos - screenCenter).normalized;
        if (dir == Vector2.zero) dir = Vector2.up;

        // 화면 가장자리 안쪽에 고정
        Vector2 half = canvasRect.rect.size * 0.5f - new Vector2(90f, 90f);
        float t = Mathf.Min(Mathf.Abs(half.x / (dir.x == 0f ? 0.0001f : dir.x)),
                            Mathf.Abs(half.y / (dir.y == 0f ? 0.0001f : dir.y)));
        arrow.anchoredPosition = dir * t;
        arrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        float pulse = 1f + 0.12f * Mathf.Sin(Time.unscaledTime * 8f);
        arrow.localScale = new Vector3(pulse, pulse, 1f);
        arrowLabel.rotation = Quaternion.identity; // 글자는 항상 똑바로
    }

    private void UpdateTexts()
    {
        if (calloutTimer > 0f)
        {
            calloutTimer -= Time.unscaledDeltaTime;
            SetAlpha(calloutText, Mathf.Clamp01(calloutTimer / 0.4f));
        }
        else if (calloutText.gameObject.activeSelf)
        {
            calloutText.gameObject.SetActive(false);
        }

        if (bannerTimer > 0f)
        {
            bannerTimer -= Time.unscaledDeltaTime;
            float blink = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f));
            SetAlpha(bannerTitle, Mathf.Clamp01(bannerTimer / 0.5f) * blink);
            SetAlpha(bannerSub, Mathf.Clamp01(bannerTimer / 0.5f));
        }
        else if (banner.activeSelf)
        {
            banner.SetActive(false);
        }
    }

    private void ShowCallout(string text)
    {
        calloutText.text = text;
        calloutText.gameObject.SetActive(true);
        calloutTimer = 1.3f;
    }

    private void ShowBanner(string title, string sub, float seconds)
    {
        bannerTitle.text = title;
        bannerSub.text = sub;
        banner.SetActive(true);
        bannerTimer = seconds;
    }

    private static void SetAlpha(Text text, float a)
    {
        Color c = text.color;
        c.a = a;
        text.color = c;
    }

    private void BuildUI()
    {
        Font font = uiFont;
        if (font == null)
        {
            runtimeFont = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 32);
            font = runtimeFont;
        }

        canvasObject = new GameObject("BossCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5; // HUD(10) 아래 → 일시정지/Tab 창이 보스 UI를 덮음
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasRect = (RectTransform)canvasObject.transform;

        // 보스 체력바 (시간 아래쪽)
        RectTransform bar = Rect("BossBar", canvasRect, new Vector2(0.5f, 1f), new Vector2(0f, -205f), new Vector2(900f, 90f));
        barRoot = bar.gameObject;
        nameText = Label("Name", bar, font, "BOSS", 34, new Color(1f, 0.85f, 0.6f), new Vector2(0f, 26f), new Vector2(900f, 44f));
        phaseText = Label("Phase", bar, font, "", 22, new Color(1f, 0.6f, 0.5f), new Vector2(360f, 26f), new Vector2(200f, 40f));
        phaseText.alignment = TextAnchor.MiddleRight;
        RectTransform track = Rect("Track", bar, new Vector2(0.5f, 0.5f), new Vector2(0f, -14f), new Vector2(900f, 26f));
        AddImage(track, new Color(0.05f, 0.05f, 0.07f, 0.9f));
        fill = new GameObject("Fill", typeof(RectTransform)).GetComponent<RectTransform>();
        fill.SetParent(track, false);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = new Vector2(3f, 3f);
        fill.offsetMax = new Vector2(-3f, -3f);
        AddImage(fill, new Color(0.85f, 0.15f, 0.18f));
        barRoot.SetActive(false);

        // 기술 이름 (체력바 아래)
        calloutText = Label("Callout", canvasRect, font, "", 32, new Color(1f, 0.55f, 0.3f),
            new Vector2(0f, -270f), new Vector2(900f, 50f), new Vector2(0.5f, 1f));
        calloutText.gameObject.SetActive(false);

        // 경고 배너 (화면 가운데 위쪽)
        RectTransform bannerRect = Rect("Banner", canvasRect, new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(1400f, 140f));
        banner = bannerRect.gameObject;
        bannerTitle = Label("Title", bannerRect, font, "WARNING", 72, new Color(1f, 0.25f, 0.2f), new Vector2(0f, 24f), new Vector2(1400f, 90f));
        bannerSub = Label("Sub", bannerRect, font, "", 30, Color.white, new Vector2(0f, -44f), new Vector2(1400f, 44f));
        banner.SetActive(false);

        // 화면 가장자리 화살표
        arrow = Rect("Arrow", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
        Image arrowImage = AddImage(arrow, new Color(1f, 0.25f, 0.2f, 0.95f));
        arrowImage.sprite = BossUtil.Triangle();
        arrowLabel = Label("Label", arrow, font, "BOSS", 22, Color.white, new Vector2(0f, -52f), new Vector2(120f, 30f)).rectTransform;
        arrow.gameObject.SetActive(false);
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static Text Label(string name, Transform parent, Font font, string value, int size, Color color,
        Vector2 position, Vector2 boxSize, Vector2? anchor = null)
    {
        RectTransform rect = Rect(name, parent, anchor ?? new Vector2(0.5f, 0.5f), position, boxSize);
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        rect.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
        return text;
    }
}

// 보스 그림 칸 번갈아 보여 주기 + 플레이어 쪽 보기
// 보스 그림: Resources/SkillFx/<id>/ (서기) · <id>_move/ (이동) · <id>_atk/ (공격) · <id>_die/ (죽음), 오른쪽을 보는 그림
//   이동·공격·죽음 그림이 있으면 캔버스가 몸 폭의 1.6배인 큰 그림 → 몸이 1칸(x 보스 크기)이 되게 다시 만듦
//   없으면 예전처럼 서기 그림만 돌림
public class BossLook : MonoBehaviour
{
    private const float Span = 1.6f;
    private Sprite[] idle, move, atk, die;
    private SpriteRenderer sr;
    private BossController boss;
    private float t, atkT = -1f;
    private bool wasBusy;
    private Vector3 last;
    private string artId;
    // 큰 기술 동작 (Resources/SkillFx/<id>_leap · _spin · _cry · _burrow · _sweep · _seed · _charge · _thrust · _summon)
    private Sprite[] pose;
    private float poseT, poseSeconds;
    private bool poseLoop;
    private int poseFrom, poseTo;

    // 기술 동작 재생. 그림이 없으면 아무 일 없음. 기술이 끝나면(공격 중이 아니게 되면) 자동으로 끝남
    // 그림 from~to 장만 seconds 동안 재생하고 마지막 장에서 멈춤 (공격 준비 → 내려치는 순간을 따로 맞출 때)
    public void PlaySeq(string suffix, int from, int to, float seconds)
    {
        PlayPose(suffix, seconds, false);
        if (pose == null) return;
        poseFrom = Mathf.Clamp(from, 0, pose.Length - 1);
        poseTo = Mathf.Clamp(to, poseFrom, pose.Length - 1);
    }

    public void PlayPose(string suffix, float seconds, bool loop = false)
    {
        if (string.IsNullOrEmpty(artId)) return;
        Sprite[] f = SkillFx.Frames(artId + suffix);
        if (f == null || f.Length == 0) return;
        pose = Rebuild(f); poseT = 0f; poseSeconds = Mathf.Max(0.05f, seconds); poseLoop = loop;
        poseFrom = 0; poseTo = pose.Length - 1;
        atkT = -1f;
    }

    public void Init(Sprite[] f, string id = null)
    {
        sr = GetComponent<SpriteRenderer>();
        boss = GetComponent<BossController>();
        last = transform.position;
        artId = id;
        bool full = !string.IsNullOrEmpty(id) && SkillFx.Frames(id + "_move") != null;
        if (!full) { idle = f; return; }
        idle = Rebuild(f);
        move = Rebuild(SkillFx.Frames(id + "_move"));
        atk = Rebuild(SkillFx.Frames(id + "_atk"));
        die = Rebuild(SkillFx.Frames(id + "_die"));
        if (sr != null && idle != null) sr.sprite = idle[0];
    }

    private static readonly Dictionary<Sprite, Sprite> remade = new Dictionary<Sprite, Sprite>();
    private static Sprite[] Rebuild(Sprite[] src)
    {
        if (src == null || src.Length == 0) return null;
        var r = new Sprite[src.Length];
        for (int i = 0; i < src.Length; i++)
        {
            if (remade.TryGetValue(src[i], out Sprite s) && s != null) { r[i] = s; continue; }
            Texture2D tex = src[i].texture;
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width / Span);
            remade[src[i]] = s;
            r[i] = s;
        }
        return r;
    }

    private void LateUpdate()
    {
        if (sr == null || idle == null || idle.Length == 0) return;
        float dt = Time.deltaTime;
        Vector3 p = transform.position;
        float speed = dt > 0f ? (p - last).magnitude / dt : 0f;
        last = p;

        bool busy = boss != null && boss.Busy;
        if (!busy && wasBusy) pose = null; // 기술이 끝나면 기술 동작도 끝
        // (예전: 기술을 시작하자마자 공격 그림을 재생 → 실제로 맞는 순간보다 먼저 내려쳐서 어긋남. 이제 기술마다 준비·내려치기를 직접 맞춤)
        wasBusy = busy;
        if (pose != null)
        {
            poseT += dt;
            int n = poseTo - poseFrom + 1;
            int pi = poseLoop ? Mathf.FloorToInt(poseT * 9f) % pose.Length
                              : poseFrom + Mathf.Min(n - 1, Mathf.FloorToInt(poseT / poseSeconds * n));
            sr.sprite = pose[pi];
            PlayerHealth pp = BossUtil.Player();
            if (pp != null) sr.flipX = pp.transform.position.x < transform.position.x;
            if (!poseLoop && !busy && poseT > poseSeconds) pose = null;
            return;
        }

        Sprite[] use = null;
        int i = 0;
        if (atkT >= 0f)
        {
            atkT += dt;
            i = Mathf.FloorToInt(atkT * 7f);
            if (i < atk.Length) use = atk; else atkT = -1f;
        }
        if (use == null)
        {
            bool moving = move != null && speed > 0.25f;
            use = moving ? move : idle;
            t += dt * (moving ? 7f : (move != null ? 5f : 3f));
            i = (int)t % use.Length;
        }
        sr.sprite = use[i];
        PlayerHealth pl = BossUtil.Player();
        if (pl != null) sr.flipX = pl.transform.position.x < transform.position.x;
    }

    // 보스가 죽을 때: 그 자리에 쓰러지는 그림을 남겨 재생 → 서서히 사라짐
    public void PlayDeath()
    {
        if (die == null || sr == null) return;
        var go = new GameObject("BossDeath");
        go.transform.position = transform.position;
        go.transform.localScale = transform.lossyScale;
        SpriteRenderer r = go.AddComponent<SpriteRenderer>();
        r.sprite = die[0];
        r.flipX = sr.flipX;
        r.sortingLayerID = sr.sortingLayerID;
        r.sortingOrder = sr.sortingOrder;
        if (TryGetComponent<CharacterGroundShadow>(out var groundShadow))
            groundShadow.AddBossShadow(r, fadeWithBody: true);
        go.AddComponent<BossDeathAnim>().frames = die;
    }
}

public class BossDeathAnim : MonoBehaviour
{
    public Sprite[] frames;
    private SpriteRenderer sr;
    private float t;
    private void Awake() { sr = GetComponent<SpriteRenderer>(); }
    private void Update()
    {
        if (sr == null || frames == null) { Destroy(gameObject); return; }
        t += Time.deltaTime;
        int i = Mathf.FloorToInt(t * 5f);
        if (i < frames.Length) { sr.sprite = frames[i]; return; }
        float k = (t - frames.Length / 5f) / 0.8f; // 마지막 그림(먼지)이 0.8초 동안 사라짐
        if (k >= 1f) { Destroy(gameObject); return; }
        sr.color = new Color(1f, 1f, 1f, 1f - k);
    }
}
