using UnityEngine;
using UnityEngine.UI;

// 스탯 한 칸:     ( 아이콘 )        ← 마우스를 올리면 설명
//                  5  ▲            ← 값
// ▲(또는 숫자)를 누르면 바로 아래에 작은 칸(StatAllocPopup)이 뜸:  +3  [확인]
//   휠로 숫자를 늘리거나 줄이고, [확인]을 눌러야만 들어감
[DisallowMultipleComponent]
public class StatRowUI : MonoBehaviour
{
    [Tooltip("아이콘 뒤 원형 테두리. 스탯 이미지를 넣으면 자동으로 숨김")]
    [SerializeField] private Image iconFrame;
    [SerializeField] private Image icon;
    [SerializeField] private Text iconLetter;
    [SerializeField] private UITooltipTrigger tooltip;
    [SerializeField] private Text nameText;
    [SerializeField] private Text valueText;
    [SerializeField] private Button valueButton;
    [SerializeField] private Button plusButton;
    [SerializeField] private Button plus5Button;
    [SerializeField] private Button plus10Button;

    private PlayerStats stats;
    private int index;
    private int baseFontSize;

    public void Bind(PlayerStats target, int statIndex)
    {
        stats = target;
        index = statIndex;
        StatNoLimit.Apply(stats); // 스탯 99 제한 없애기
        PlayerStats.StatDefinition def = stats.GetDefinition(index);

        if (icon != null)
        {
            bool hasIcon = def.icon != null;
            icon.sprite = hasIcon ? def.icon : icon.sprite;
            icon.color = hasIcon ? Color.white : def.placeholderColor;
            icon.preserveAspect = hasIcon;
            if (hasIcon)
                icon.type = Image.Type.Simple;
            if (iconFrame != null)
                iconFrame.enabled = !hasIcon; // 룬 같은 모양 이미지는 테두리 없이
            if (iconLetter != null)
            {
                iconLetter.text = def.id;
                iconLetter.gameObject.SetActive(!hasIcon);
            }
        }

        if (tooltip != null)
            tooltip.SetContent($"{def.displayName} ({def.id})", def.description);

        if (nameText != null)
            nameText.text = def.id;

        Hook(plusButton, OpenPopup);
        Hook(valueButton, OpenPopup);
        Hook(plus5Button, OpenPopup);   // 예전 +5 / +10 버튼은 안 씀 (항상 숨김)
        Hook(plus10Button, OpenPopup);

        SetExpanded(false);
        Refresh();
    }

    private static void Hook(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null)
            return;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(action);
    }

    private void OpenPopup()
    {
        if (stats == null)
            return;
        Font font = valueText != null ? valueText.font : null;
        StatAllocPopup.Open(stats, index, (RectTransform)transform, font);
    }

    private void SetExpanded(bool open)
    {
        // 예전 펼침(+5 / +10)은 없앴고, 버튼만 정리합니다.
        if (plus5Button != null) plus5Button.gameObject.SetActive(false);
        if (plus10Button != null) plus10Button.gameObject.SetActive(false);
        Refresh();
    }

    public void Refresh()
    {
        if (stats == null)
            return;
        if (valueText != null)
        {
            string value = stats.GetValue(index).ToString();
            if (valueText.text != value)
                valueText.text = value;
            // 숫자가 길어지면 ▲와 겹치지 않게 글자를 조금 줄임
            if (baseFontSize == 0)
            {
                baseFontSize = valueText.fontSize;
                valueText.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            int size = value.Length <= 2 ? baseFontSize
                : Mathf.Max(18, Mathf.RoundToInt(baseFontSize * 2.3f / value.Length));
            if (valueText.fontSize != size)
                valueText.fontSize = size;
        }
        if (plusButton != null)
        {
            // 최대치까지 찍은 스탯은 ▲를 아예 숨김 (포인트가 없을 때는 흐리게만)
            bool maxed = stats.GetValue(index) >= stats.GetDefinition(index).maxValue;
            if (plusButton.gameObject.activeSelf == maxed)
                plusButton.gameObject.SetActive(!maxed);
            plusButton.interactable = stats.CanAddPoints(index, 1);
        }
    }
}

// 스탯 최대치(99) 제한을 없앱니다. PlayerStats 파일은 건드리지 않고, 게임 중에 최대값만 바꿉니다.
//  - 보통 스탯: 사실상 무한
//  - CDR(쿨타임 감소): 1포인트 = 0.5%, 효과는 100%까지, 100%가 되는 200포인트에서 더 못 찍게 막음
public static class StatNoLimit
{
    public const int Max = 999999;
    public const float CooldownCapPercent = 100f;
    // CDR 1포인트당 쿨타임 감소 %. 0.5면 200포인트를 찍어야 100%. (숫자를 줄이면 더 많이 찍어야 함)
    public const float CooldownPerPoint = 0.5f;

    public static void Apply(PlayerStats stats)
    {
        if (stats == null)
            return;

        int cdrMax = CooldownPoints(stats);
        for (int i = 0; i < stats.Count; i++)
        {
            PlayerStats.StatDefinition def = stats.GetDefinition(i);
            if (def == null)
                continue;
            bool cdr = string.Equals(def.id, "CDR", System.StringComparison.OrdinalIgnoreCase);
            int max = cdr ? cdrMax : Max;
            if (def.maxValue != max)
                def.maxValue = max;
            if (cdr)
                def.description = "1포인트당 스킬 쿨타임 -" + CooldownPerPoint.ToString("0.##")
                    + "%\n(최대 " + CooldownCapPercent.ToString("0") + "% = " + cdrMax + "포인트, 그 뒤로는 못 찍음)";
        }
    }

    // 쿨타임 감소 상한을 100%로 올리고, 100%가 되는 포인트 수를 돌려줍니다. (1포인트 = 1%면 100)
    private static int CooldownPoints(PlayerStats stats)
    {
        const System.Reflection.BindingFlags flags =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        float perPoint = 1f;
        try
        {
            System.Reflection.FieldInfo cap = typeof(PlayerStats).GetField("maxCooldownReduction", flags);
            if (cap != null && cap.FieldType == typeof(float))
                cap.SetValue(stats, CooldownCapPercent);
            System.Reflection.FieldInfo per = typeof(PlayerStats).GetField("cooldownPerPoint", flags);
            if (per != null && per.FieldType == typeof(float))
            {
                per.SetValue(stats, CooldownPerPoint);
                perPoint = CooldownPerPoint;
            }
        }
        catch (System.Exception) { }
        if (perPoint <= 0.0001f)
            return Max;
        return Mathf.Max(1, Mathf.CeilToInt(CooldownCapPercent / perPoint - 0.0001f));
    }
}
