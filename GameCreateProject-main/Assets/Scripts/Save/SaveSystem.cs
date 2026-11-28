using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// 저장 (팀 코드는 고치지 않고, 값만 읽고 씀).
//   - 자동 저장: 30초마다(게임 시간), 그리고 전직·보스 처치 때
//   - 일시정지 창 "저장하고 나가기"
//   - 메인 메뉴 "이어하기"로 들어오면 저장한 판을 이어서 함
//   - 죽거나 클리어하면 이어하기 저장은 지우고 "기록"에 남김 (메인 메뉴 "기록" 칸)
//   파일: Application.persistentDataPath 안의 run_save.json / records.json
[DisallowMultipleComponent]
public class SaveSystem : MonoBehaviour
{
    public const float AutoSaveSeconds = 30f;
    private const int MaxRecords = 10;
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static SaveSystem Instance { get; private set; }

    // ───────── 저장 내용 ─────────
    [Serializable] public class AugmentSave { public string id; public int count; }

    [Serializable]
    public class RunData
    {
        public int version = 1;
        public string savedAt;
        public float time;
        public int kills, level, exp, job, hp;
        public int secondIndex = -1, tier = 2, branch;
        public int knightTier, knightBranch; // 기사
        public int accessory = -1;            // 장신구 (신전의 부적 등급, -1 = 없음)
        public int bonusPoints;
        public List<int> invested = new List<int>();
        public List<AugmentSave> augments = new List<AugmentSave>();
        public int bossesKilled;
        public bool reviveUsed;
        public PlayerEquipment.SavedEquipment equipment;
    }

    [Serializable]
    public class Record
    {
        public float time;
        public int kills, level;
        public string job;
        public bool cleared;
        public string date;
    }

    [Serializable] private class RecordList { public List<Record> list = new List<Record>(); }

    private static string RunPath => Path.Combine(Application.persistentDataPath, "run_save.json");
    private static string RecordPath => Path.Combine(Application.persistentDataPath, "records.json");

    public static bool HasRun => File.Exists(RunPath);

    // ───────── 자동 설치 (게임 씬에만) ─────────
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        SceneManager.sceneLoaded -= OnLoaded;
        SceneManager.sceneLoaded += OnLoaded;
        Install();
    }

    private static void OnLoaded(Scene s, LoadSceneMode m) => Install();

    private static void Install()
    {
        if (FindAnyObjectByType<GameSession>() != null && FindAnyObjectByType<SaveSystem>() == null)
            new GameObject("SaveSystem (auto)").AddComponent<SaveSystem>();
        if (FindAnyObjectByType<MainMenuUI>() != null && FindAnyObjectByType<MainMenuRecords>() == null)
            new GameObject("MainMenuRecords (auto)").AddComponent<MainMenuRecords>();
    }

    // ───────── 게임 중 ─────────
    private float nextAutoSave = AutoSaveSeconds;
    private bool restoring, ended;
    private int bossesKilled;
    private int lastTier = -1;
    private bool lastSecond;
    private bool saveSoon;

    private void Awake() { Instance = this; }

    private void Start()
    {
        BossController.AnyDied += OnBossDied;
        BossDirector director = FindAnyObjectByType<BossDirector>();
        if (director != null) director.FinalBossDefeated += OnCleared;
        if (GameSession.Instance != null) GameSession.Instance.GameOver += OnGameOver;
        if (PlayerProgression.Instance != null) PlayerProgression.Instance.JobChanged += OnJobChanged;

        bool resume = MainMenuUI.ContinueRequested && HasRun;
        SetContinueRequested(false); // 다시 시작(재도전)하면 새 판
        if (resume) StartCoroutine(Restore());
        else DeleteRun(); // 새 판 시작 → 예전 이어하기는 지움

        StartCoroutine(AddPauseButton());
    }

    private void OnDestroy()
    {
        BossController.AnyDied -= OnBossDied;
        if (GameSession.Instance != null) GameSession.Instance.GameOver -= OnGameOver;
        if (PlayerProgression.Instance != null) PlayerProgression.Instance.JobChanged -= OnJobChanged;
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        GameSession session = GameSession.Instance;
        if (session == null || restoring || ended || session.IsGameOver) return;

        // 전직(2·3·4차)이 바뀌면 저장
        SecondJobSystem second = SecondJobSystem.Instance;
        bool secondDone = second != null && second.HasAdvanced;
        int tier = JobTierSystem.Instance != null ? JobTierSystem.Instance.Tier : 2;
        if (KnightJobSystem.Instance != null) tier += KnightJobSystem.Instance.Tier * 10; // 기사 단계가 바뀌어도 저장
        if (lastTier >= 0 && (tier != lastTier || secondDone != lastSecond)) saveSoon = true;
        lastTier = tier;
        lastSecond = secondDone;

        if (saveSoon || session.SurvivalTime >= nextAutoSave)
        {
            saveSoon = false;
            nextAutoSave = session.SurvivalTime + AutoSaveSeconds;
            Save();
        }
    }

    private void OnJobChanged(PlayerJob job) => saveSoon = true;

    private void OnBossDied(BossController boss)
    {
        bossesKilled++;
        saveSoon = true;
    }

    private void OnGameOver()
    {
        if (ended) return;
        ended = true;
        AddRecord(false);
        DeleteRun();
    }

    private void OnCleared()
    {
        if (ended) return;
        ended = true;
        AddRecord(true);
        DeleteRun();
    }

    // ───────── 저장 ─────────

    public static void SaveNow() { if (Instance != null) Instance.Save(); }

    private void Save()
    {
        GameSession session = GameSession.Instance;
        PlayerProgression prog = PlayerProgression.Instance;
        if (session == null || prog == null || ended || restoring) return;
        if (session.IsGameOver || (session.Player != null && session.Player.IsDead)) return;

        var data = new RunData
        {
            savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
            time = session.SurvivalTime,
            kills = session.Kills,
            level = prog.Level,
            exp = prog.Experience,
            job = (int)prog.CurrentJob,
            hp = session.Player != null ? session.Player.CurrentHealth : 0,
            bossesKilled = bossesKilled,
        };

        SecondJobSystem second = SecondJobSystem.Instance;
        if (second != null) data.secondIndex = second.ChosenIndex;
        JobTierSystem tier = JobTierSystem.Instance;
        if (tier != null) { data.tier = tier.Tier; data.branch = (int)tier.Branch; }
        KnightJobSystem knight = KnightJobSystem.Instance;
        if (knight != null) { data.knightTier = knight.Tier; data.knightBranch = (int)knight.Branch; }
        data.accessory = Accessory.Grade;

        PlayerStats stats = PlayerStats.Instance;
        if (stats != null)
        {
            if (Get(stats, "invested") is int[] invested) data.invested.AddRange(invested);
            if (Get(stats, "bonusPoints") is int bonus) data.bonusPoints = bonus;
        }

        AugmentSystem aug = AugmentSystem.Instance;
        if (aug != null)
            foreach (var owned in aug.Owned())
                if (owned.augment != null && owned.count > 0) data.augments.Add(new AugmentSave { id = owned.augment.id, count = owned.count });

        PlayerEquipment eq = PlayerEquipment.Instance;
        if (eq != null) data.equipment = eq.Save();
        if (GearEffects.Instance != null) data.reviveUsed = GearEffects.Instance.ReviveUsed;

        try
        {
            File.WriteAllText(RunPath, JsonUtility.ToJson(data));
            PlayerPrefs.SetInt(MainMenuUI.SaveFlagKey, 1);
            PlayerPrefs.Save();
        }
        catch (Exception e) { Debug.LogWarning("[저장] 저장하지 못했어요: " + e.Message); }
    }

    public static void DeleteRun()
    {
        try { if (File.Exists(RunPath)) File.Delete(RunPath); }
        catch (Exception e) { Debug.LogWarning("[저장] 지우지 못했어요: " + e.Message); }
        PlayerPrefs.SetInt(MainMenuUI.SaveFlagKey, 0);
        PlayerPrefs.Save();
    }

    // ───────── 불러오기 ─────────

    private IEnumerator Restore()
    {
        restoring = true;
        yield return null; // 다른 스크립트의 Start가 끝날 때까지
        yield return null;

        RunData d = null;
        try { d = JsonUtility.FromJson<RunData>(File.ReadAllText(RunPath)); }
        catch (Exception e) { Debug.LogWarning("[저장] 불러오지 못했어요: " + e.Message); }
        if (d == null) { restoring = false; yield break; }

        GameSession session = GameSession.Instance;
        PlayerProgression prog = PlayerProgression.Instance;
        if (Time.timeScale <= 0f) Time.timeScale = 1f;

        // 1. 시간·처치 수
        if (session != null)
        {
            SetAuto(session, "SurvivalTime", d.time);
            SetAuto(session, "Kills", d.kills);
        }

        // 2. 레벨·경험치 (스탯 경험치 보너스가 붙지 않게 스탯보다 먼저)
        if (prog != null && Get(prog, "progress") is ExperienceProgress progress)
        {
            SetAuto(progress, "Level", Mathf.Max(1, d.level));
            SetAuto(progress, "Experience", Mathf.Max(0, d.exp));
            Raise(prog, "Changed");
        }

        Accessory.Restore(d.accessory);

        // 3. 1차 → 2차 → 3차 → 4차 (DEV 치트와 같은 방법)
        if (prog != null && d.job == (int)PlayerJob.Archer && prog.CurrentJob == PlayerJob.None)
        {
            prog.OpenJobSelection();
            prog.ConfirmJob(PlayerJob.Archer);
        }
        if (prog != null && d.job == (int)PlayerJob.Warrior && prog.CurrentJob == PlayerJob.None)
        {
            KnightJobSystem.Ensure();
            prog.OpenJobSelection();
            JobChoice.Confirm(prog, PlayerJob.Warrior);
            if (KnightJobSystem.Instance != null) KnightJobSystem.Instance.Restore(d.knightTier, (KnightBranch)d.knightBranch);
        }
        SecondJobSystem second = SecondJobSystem.Instance;
        if (second != null && d.secondIndex >= 0 && !second.HasAdvanced)
        {
            Call(second, "BeginChoosing");
            Call(second, "Select", d.secondIndex);
            Call(second, "Confirm");
        }
        JobTierSystem tier = JobTierSystem.Instance;
        if (tier != null && d.tier >= 3 && tier.Tier < 3) Call(tier, "Advance3", (ArcherBranch)d.branch);
        if (tier != null && d.tier >= 4 && tier.Tier == 3) Call(tier, "Advance4");

        // 4. 증강
        AugmentSystem aug = AugmentSystem.Instance;
        if (aug != null && d.augments.Count > 0)
        {
            var stacks = Get(aug, "stacks") as Dictionary<string, int>;
            var list = Get(aug, "augments") as AugmentSystem.Augment[];
            MethodInfo apply = typeof(AugmentSystem).GetMethod("Apply", Any);
            if (stacks != null && list != null && apply != null)
            {
                foreach (AugmentSave s in d.augments)
                {
                    AugmentSystem.Augment a = Array.Find(list, x => x != null && x.id == s.id);
                    if (a == null) continue;
                    int have = stacks.TryGetValue(s.id, out int n) ? n : 0;
                    for (int i = have; i < s.count; i++) apply.Invoke(aug, new object[] { a });
                    stacks[s.id] = Mathf.Max(have, s.count);
                }
                Raise(aug, "OwnedChanged");
            }
        }

        // 5. 스탯 (찍은 숫자 + 보너스 포인트)
        PlayerStats stats = PlayerStats.Instance;
        if (stats != null && Get(stats, "invested") is int[] invested)
        {
            int spent = 0;
            for (int i = 0; i < invested.Length; i++)
            {
                invested[i] = i < d.invested.Count ? Mathf.Max(0, d.invested[i]) : 0;
                spent += invested[i];
            }
            Set(stats, "spent", spent);
            Set(stats, "bonusPoints", d.bonusPoints);
            for (int i = 0; i < stats.Count; i++) Raise(stats, "StatChanged", stats.GetDefinition(i).id, stats.GetValue(i));
            Raise(stats, "Changed");
        }

        // 6. 장비
        PlayerEquipment eq = PlayerEquipment.Ensure();
        if (eq != null) eq.Load(d.equipment);
        if (GearEffects.Instance != null) GearEffects.Instance.ReviveUsed = d.reviveUsed;
        StatEffects.Refresh();

        // 7. 보스 (잡은 다음 보스부터)
        bossesKilled = d.bossesKilled;
        BossDirector director = FindAnyObjectByType<BossDirector>();
        if (director != null) Set(director, "nextTier", d.bossesKilled);

        yield return null; // 최대 체력이 스탯·장비로 바뀐 뒤 체력 넣기
        PlayerHealth player = session != null ? session.Player : null;
        if (player != null && d.hp > 0) Set(player, "currentHealth", Mathf.Clamp(d.hp, 1, player.MaxHealth));

        if (session != null) nextAutoSave = session.SurvivalTime + AutoSaveSeconds;
        lastTier = -1;
        restoring = false;
        InventoryUI.ShowToast("이어하기  " + GameSession.FormatTime(d.time) + "  ·  Lv." + d.level, new Color(1f, 0.85f, 0.45f));
    }

    // ───────── 기록 ─────────

    public static void AddRecord(bool cleared)
    {
        GameSession session = GameSession.Instance;
        PlayerProgression prog = PlayerProgression.Instance;
        var r = new Record
        {
            time = session != null ? session.SurvivalTime : 0f,
            kills = session != null ? session.Kills : 0,
            level = prog != null ? prog.Level : 1,
            job = JobName(),
            cleared = cleared,
            date = DateTime.Now.ToString("MM/dd HH:mm"),
        };
        List<Record> list = LoadRecords();
        list.Add(r);
        // 클리어 먼저, 그다음 오래 버틴 순
        list.Sort((a, b) => a.cleared != b.cleared ? b.cleared.CompareTo(a.cleared) : b.time.CompareTo(a.time));
        if (list.Count > MaxRecords) list.RemoveRange(MaxRecords, list.Count - MaxRecords);
        try { File.WriteAllText(RecordPath, JsonUtility.ToJson(new RecordList { list = list })); }
        catch (Exception e) { Debug.LogWarning("[기록] 저장하지 못했어요: " + e.Message); }
    }

    public static List<Record> LoadRecords()
    {
        try
        {
            if (File.Exists(RecordPath))
            {
                RecordList l = JsonUtility.FromJson<RecordList>(File.ReadAllText(RecordPath));
                if (l != null && l.list != null) return l.list;
            }
        }
        catch (Exception e) { Debug.LogWarning("[기록] 불러오지 못했어요: " + e.Message); }
        return new List<Record>();
    }

    private static string JobName()
    {
        if (!string.IsNullOrEmpty(CharacterWindowUI.JobNameOverride)) return CharacterWindowUI.JobNameOverride;
        PlayerProgression p = PlayerProgression.Instance;
        return p != null && p.CurrentJob == PlayerJob.Archer ? "1차 궁수" : p != null && p.CurrentJob == PlayerJob.Warrior ? "기사" : "초보자";
    }

    // ───────── 일시정지 창에 "저장하고 나가기" ─────────

    private IEnumerator AddPauseButton()
    {
        yield return null;
        GameHUD hud = FindAnyObjectByType<GameHUD>();
        Button source = hud != null ? Get(hud, "mainMenuButton") as Button : null;
        if (source == null && hud != null) source = Get(hud, "quitButton") as Button;
        if (source == null) yield break;

        Transform parent = source.transform.parent;
        Button button = Instantiate(source, parent);
        button.name = "SaveExitButton";
        button.gameObject.SetActive(true);
        button.transform.SetSiblingIndex(source.transform.GetSiblingIndex());
        button.onClick.RemoveAllListeners();
        GameSession session = GameSession.Instance;
        bool menu = session != null && session.HasMainMenu;
        foreach (Text t in button.GetComponentsInChildren<Text>(true)) t.text = menu ? "저장하고 나가기" : "저장하고 끝내기";
        button.onClick.AddListener(() =>
        {
            Save();
            if (session == null) return;
            if (session.HasMainMenu) session.LoadMainMenu();
            else session.QuitGame();
        });

        // 버튼이 하나 늘어난 만큼 조금씩 줄여서 창 안에 맞춤
        VerticalLayoutGroup layout = parent.GetComponent<VerticalLayoutGroup>();
        if (layout != null)
        {
            RectTransform box = (RectTransform)parent;
            int count = 0;
            foreach (Transform c in parent) if (c.gameObject.activeSelf || c == button.transform) count++;
            float h = Mathf.Max(48f, (box.rect.height - layout.spacing * (count - 1)) / Mathf.Max(1, count));
            h = Mathf.Min(h, ((RectTransform)source.transform).sizeDelta.y);
            foreach (Transform c in parent)
            {
                RectTransform r = (RectTransform)c;
                r.sizeDelta = new Vector2(r.sizeDelta.x, h);
            }
        }
    }

    // ───────── 리플렉션 도우미 ─────────

    private static object Get(object o, string field) => o?.GetType().GetField(field, Any)?.GetValue(o);

    private static void Set(object o, string field, object value)
    {
        FieldInfo f = o?.GetType().GetField(field, Any);
        if (f != null) f.SetValue(o, value);
        else Debug.LogWarning("[저장] " + o?.GetType().Name + "." + field + " 를 찾지 못했어요.");
    }

    // { get; private set; } 속성의 숨은 변수
    private static void SetAuto(object o, string property, object value) => Set(o, "<" + property + ">k__BackingField", value);

    private static void Call(object o, string method, params object[] args)
    {
        MethodInfo m = o?.GetType().GetMethod(method, Any);
        if (m != null) m.Invoke(o, args);
        else Debug.LogWarning("[저장] " + o?.GetType().Name + "." + method + "() 를 찾지 못했어요.");
    }

    // 다른 스크립트의 이벤트를 대신 울려 줌 (화면 갱신용)
    private static void Raise(object o, string evt, params object[] args)
    {
        if (Get(o, evt) is Delegate d) d.DynamicInvoke(args);
    }

    private static void SetContinueRequested(bool value)
    {
        FieldInfo f = typeof(MainMenuUI).GetField("<ContinueRequested>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic);
        if (f != null) f.SetValue(null, value);
    }
}
