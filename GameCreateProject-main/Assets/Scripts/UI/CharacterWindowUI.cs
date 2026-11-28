using UnityEngine;
using UnityEngine.UI;

// 캐릭터 창 왼쪽: 캐릭터 모습, 직업, 레벨, 체력, 경험치, 생존 시간, 처치 수
[DisallowMultipleComponent]
public class CharacterWindowUI : MonoBehaviour
{
    // 다른 시스템(예: 2차 전직)이 직업 이름을 바꿔 표시하고 싶을 때 설정합니다. null이면 기본 이름.
    public static string JobNameOverride;

    [Tooltip("캐릭터 그림. 비워두면 플레이어의 현재 스프라이트를 가져옵니다.")]
    [SerializeField] private Sprite portraitOverride;
    [SerializeField] private Image portrait;
    [SerializeField] private Text jobText;
    [SerializeField] private Text levelText;
    [SerializeField] private Text hpText;
    [SerializeField] private Text expText;
    [SerializeField] private Text timeText;
    [SerializeField] private Text killText;

    [Tooltip("Tab 창 오른쪽에 스탯 창(StatWindow)을 같이 보여줄지")]
    [SerializeField] private bool showStatWindow = true;

    private void Awake()
    {
        // 씬에서 스탯 창이 꺼져 있어도(병합 때 꺼둔 상태) 실행하면 자동으로 켜고 좌우로 나란히 놓음
        if (!showStatWindow || transform.parent == null) return;
        Transform stat = transform.parent.Find("StatWindow");
        if (stat == null) return;
        stat.gameObject.SetActive(true);
        ((RectTransform)transform).anchoredPosition = new Vector2(-380f, 20f);
        ((RectTransform)stat).anchoredPosition = new Vector2(380f, 20f);
    }

    private void OnEnable()
    {
        UpdatePortrait();
        Refresh();
    }

    private void Update()
    {
        UpdatePortrait(); // 고정 그림이라 움직이지 않음 (전직하면 바뀐 모습으로만 바뀜)
        Refresh();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetJobName() { JobNameOverride = null; }

    private static readonly System.Reflection.BindingFlags Any = System.Reflection.BindingFlags.Instance
        | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
    private static readonly System.Reflection.FieldInfo downField = typeof(PlayerAttackVisual).GetField("down", Any);
    private static readonly System.Reflection.FieldInfo noviceDownField = typeof(PlayerAttackVisual).GetField("noviceDown", Any);

    // 팀 PlayerAttackVisual에서 지금 외형(미전직/궁수)의 서 있는 그림을 읽기만 함 (팀 코드는 안 고침)
    internal static Sprite StandingSprite(PlayerHealth player) // 가방 창도 같이 씀
    {
        PlayerAttackVisual visual = player != null ? player.GetComponent<PlayerAttackVisual>() : null;
        if (visual == null) return null;
        Sprite knight = KnightLook.Standing(); // 기사면 기사 그림 (1차 견습 · 2차 · 버서커 · 마검사)
        if (knight != null) return knight;
        System.Reflection.FieldInfo f = visual.IsNoviceVisual ? noviceDownField : downField;
        var frames = f != null ? f.GetValue(visual) as PlayerAttackVisual.DirectionFrames : null;
        return frames != null && frames.idle != null && frames.idle.Length > 0 ? frames.idle[0] : null;
    }

    private void UpdatePortrait()
    {
        if (portrait == null)
            return;

        Sprite sprite = portraitOverride;
        if (sprite == null)
        {
            GameSession session = GameSession.Instance;
            PlayerHealth player = session != null ? session.Player : null;
            sprite = StandingSprite(player); // 서 있는 모습 고정 (팀장님 4방향 모션의 아래 방향 첫 칸)
            if (sprite == null && player != null)
            {
                foreach (SpriteRenderer sr in player.GetComponentsInChildren<SpriteRenderer>())
                {
                    if (sr.sprite != null && sr.enabled)
                    {
                        sprite = sr.sprite;
                        break;
                    }
                }
            }
        }

        if (portrait.sprite == sprite && portrait.enabled == (sprite != null)) return;
        portrait.sprite = sprite;
        portrait.enabled = sprite != null;
        portrait.preserveAspect = true;
    }

    private void Refresh()
    {
        GameSession session = GameSession.Instance;
        PlayerProgression progression = PlayerProgression.Instance;
        PlayerHealth player = session != null ? session.Player : null;

        string job = !string.IsNullOrEmpty(JobNameOverride) ? JobNameOverride
            : progression != null ? JobName(progression.CurrentJob) : "-";
        Set(jobText, job);
        Set(levelText, progression != null ? $"Lv. {progression.Level}" : "-");
        PlayerDefense defense = PlayerDefense.Instance;
        string def = defense != null && defense.Defense > 0 ? $"   DEF {defense.Defense} (-{Mathf.RoundToInt(defense.Reduction * 100f)}%)" : ""; // 관통을 뺀 실제 감소
        Set(hpText, player != null ? $"{player.CurrentHealth} / {player.MaxHealth}{def}" : "-");
        Set(expText, progression != null ? $"{progression.Experience} / {progression.RequiredExperience}" : "-");
        Set(timeText, session != null ? GameSession.FormatTime(session.SurvivalTime) : "-");
        Set(killText, session != null ? session.Kills.ToString() : "-");
    }

    private static void Set(Text text, string value)
    {
        if (text != null && text.text != value)
            text.text = value;
    }

    public static string JobName(PlayerJob job)
    {
        switch (job)
        {
            case PlayerJob.Warrior: return "WARRIOR";
            case PlayerJob.Archer: return "1차 궁수";
            default: return "NOVICE";
        }
    }
}
