using UnityEngine;
using UnityEngine.UI;

// 스탯 창 안에 뜨는 작은 할당 칸.
//   ▲(또는 숫자)를 누르면 그 스탯 바로 아래에 작게 뜸:   +5 / [+1][+5][+10] / [확인]
//   - [+1][+5][+10]을 누르면 숫자에 더해짐
//   - 마우스 휠로 숫자를 늘리거나 줄임 (Shift를 누르고 굴리면 10씩)
//   - [확인]을 눌러야만 실제로 들어감
//   - 바깥을 누르거나, Esc, 같은 스탯을 다시 누르면 아무것도 안 넣고 닫힘
[DisallowMultipleComponent]
public class StatAllocPopup : MonoBehaviour
{
    private static StatAllocPopup current;
    private static int closedFrame = -1;

    public static bool IsOpen => current != null;
    // Esc로 이 칸을 닫은 프레임에는 다른 창(일시정지 등)이 Esc에 반응하지 않도록
    public static bool UsesEscape => current != null || closedFrame == Time.frameCount;

    private const float Width = 232f, Height = 196f;
    private const float CornerOnScreen = 36f;   // 테두리 모서리 장식 크기 (화면 픽셀)
    private static readonly Color NumberColor = new Color(1f, 0.78f, 0.36f);
    private static readonly Color BoxColor = new Color(0.13f, 0.09f, 0.07f, 0.97f);
    private static readonly Color QuickColor = new Color(0.27f, 0.19f, 0.13f, 1f);
    private static readonly Color EdgeColor = new Color(0.55f, 0.4f, 0.24f, 1f);

    private PlayerStats stats;
    private int index;
    private RectTransform row;
    private Text number;
    private Button confirm;
    private int amount;
    private float wheel;

    public static void Open(PlayerStats stats, int index, RectTransform row, Font font)
    {
        if (stats == null || row == null) return;
        StatNoLimit.Apply(stats);                        // 스탯 99 제한 없애기
        bool same = current != null && current.row == row;
        Close();
        if (same) return;                               // 같은 스탯을 다시 누르면 닫기만
        if (MaxFor(stats, index) < 1) return;           // 넣을 포인트가 없음

        Transform window = row.parent;                   // 스탯 창(없으면 캔버스) 안에 만듦
        StatPanelUI panel = row.GetComponentInParent<StatPanelUI>();
        if (panel != null) window = panel.transform;
        else
        {
            Canvas canvas = row.GetComponentInParent<Canvas>();
            if (canvas != null) window = canvas.transform;
        }

        var go = new GameObject("StatAllocPopup", typeof(RectTransform));
        go.transform.SetParent(window, false);
        go.transform.SetAsLastSibling();
        StatAllocPopup popup = go.AddComponent<StatAllocPopup>();
        popup.stats = stats;
        popup.index = index;
        popup.row = row;
        popup.Build((RectTransform)go.transform, font);
        current = popup;
    }

    public static void Close()
    {
        if (current == null) return;
        StatAllocPopup p = current;
        current = null;
        if (p != null) Destroy(p.gameObject);
    }

    private static int MaxFor(PlayerStats stats, int index)
    {
        if (stats == null || index < 0 || index >= stats.Count) return 0;
        int room = stats.GetDefinition(index).maxValue - stats.GetValue(index);
        return Mathf.Max(0, Mathf.Min(stats.AvailablePoints, room));
    }

    private void Build(RectTransform root, Font font)
    {
        root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;

        // 바깥 클릭 = 취소 (화면 전체를 덮는 투명 판)
        RectTransform blocker = Child("Outside", root, new Vector2(8000f, 8000f));
        Image blockImage = blocker.gameObject.AddComponent<Image>();
        blockImage.color = new Color(0f, 0f, 0f, 0f);
        Button blockButton = blocker.gameObject.AddComponent<Button>();
        blockButton.transition = Selectable.Transition.None;
        blockButton.navigation = new Navigation { mode = Navigation.Mode.None };
        blockButton.onClick.AddListener(Close);

        // 작은 칸
        RectTransform box = Child("Box", root, new Vector2(Width, Height));
        box.pivot = new Vector2(0.5f, 1f);
        Image boxImage = box.gameObject.AddComponent<Image>();
        PixelUISprites px = PixelUISprites.Instance;
        if (px != null && px.innerFrame != null)
        {
            boxImage.sprite = px.innerFrame;
            boxImage.type = Image.Type.Sliced;
            boxImage.fillCenter = true;
            boxImage.pixelsPerUnitMultiplier = Mathf.Max(1f, px.innerFrame.border.x) / CornerOnScreen; // 작은 칸에 맞게 모서리를 작게
            boxImage.color = Color.white;
        }
        else
        {
            boxImage.color = BoxColor;
            Outline edge = box.gameObject.AddComponent<Outline>();
            edge.effectColor = EdgeColor;
            edge.effectDistance = new Vector2(3f, -3f);
        }

        // 위치: 그 스탯의 숫자 바로 아래 (지금 값은 그대로 보임). 스탯 창 밖으로 나가면 안쪽으로 밀어 넣음
        Rect r = row.rect;
        Vector3 world = row.TransformPoint(new Vector3(r.center.x, r.yMin + 4f, 0f));
        Vector3 local = root.InverseTransformPoint(world);
        Rect w = root.rect;                              // 스탯 창과 같은 크기
        if (w.width > Width + 40f && w.height > Height + 40f)
        {
            const float pad = 14f;
            local.x = Mathf.Clamp(local.x, w.xMin + pad + Width * 0.5f, w.xMax - pad - Width * 0.5f);
            local.y = Mathf.Clamp(local.y, w.yMin + pad + Height, w.yMax - pad);
        }
        local.z = 0f;
        box.localPosition = local;

        // 숫자
        RectTransform numberRect = Child("Number", box, new Vector2(Width, 60f));
        numberRect.anchorMin = numberRect.anchorMax = new Vector2(0.5f, 1f);
        numberRect.anchoredPosition = new Vector2(0f, -44f);
        number = numberRect.gameObject.AddComponent<Text>();
        number.font = font;
        number.fontSize = 44;
        number.fontStyle = FontStyle.Bold;
        number.color = NumberColor;
        number.alignment = TextAnchor.MiddleCenter;
        number.horizontalOverflow = HorizontalWrapMode.Overflow;
        number.verticalOverflow = VerticalWrapMode.Overflow;
        number.raycastTarget = false;
        JobWindowSkin.Outline(number, 2.5f);

        // +1 / +5 / +10 : 위 숫자에 더하기만 함 (실제로 넣는 건 확인)
        Quick(box, font, "+1", -68f, 1);
        Quick(box, font, "+5", 0f, 5);
        Quick(box, font, "+10", 68f, 10);

        // 확인
        RectTransform confirmRect = Child("Confirm", box, new Vector2(112f, 42f));
        confirmRect.anchorMin = confirmRect.anchorMax = new Vector2(0.5f, 0f);
        confirmRect.anchoredPosition = new Vector2(0f, 42f);
        Image confirmImage = confirmRect.gameObject.AddComponent<Image>();
        confirmImage.color = new Color(0.25f, 0.6f, 0.32f);
        confirm = confirmRect.gameObject.AddComponent<Button>();
        confirm.targetGraphic = confirmImage;
        confirm.navigation = new Navigation { mode = Navigation.Mode.None };
        confirm.onClick.AddListener(Apply);

        RectTransform labelRect = Child("Text", confirmRect, Vector2.zero);
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        Text label = labelRect.gameObject.AddComponent<Text>();
        label.font = font;
        label.text = "확인";
        label.fontSize = 24;
        label.fontStyle = FontStyle.Bold;
        label.color = Color.white;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        JobWindowSkin.SkinButton(confirm, JobWindowSkin.ButtonGreen); // 도트 그림이 있으면 초록 버튼으로

        amount = 0;
        Show();
    }

    private void Quick(RectTransform box, Font font, string caption, float x, int add)
    {
        RectTransform rect = Child(caption, box, new Vector2(62f, 38f));
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(x, -98f);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = QuickColor;
        Outline edge = rect.gameObject.AddComponent<Outline>();
        edge.effectColor = EdgeColor;
        edge.effectDistance = new Vector2(2f, -2f);
        Button button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.onClick.AddListener(() =>
        {
            amount = Mathf.Clamp(amount + add, 0, MaxFor(stats, index));
            Show();
        });

        RectTransform labelRect = Child("Text", rect, Vector2.zero);
        labelRect.anchorMin = Vector2.zero; labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        Text label = labelRect.gameObject.AddComponent<Text>();
        label.font = font;
        label.text = caption;
        label.fontSize = 22;
        label.fontStyle = FontStyle.Bold;
        label.color = JobWindowSkin.LabelColor;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        JobWindowSkin.Outline(label, 2f);
    }

    private static RectTransform Child(string name, Transform parent, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    private void Update()
    {
        if (current != this) return;
        if (stats == null || row == null || !row.gameObject.activeInHierarchy) { Close(); return; }
        if (UIKeyInput.EscapeDown) { closedFrame = Time.frameCount; Close(); return; }

        int max = MaxFor(stats, index);
        if (max < 1) { Close(); return; }

        wheel += WheelDelta();
        int steps = 0;
        while (wheel >= 1f) { wheel -= 1f; steps++; }
        while (wheel <= -1f) { wheel += 1f; steps--; }
        if (steps != 0) amount += steps * (ShiftHeld() ? 10 : 1);

        amount = Mathf.Clamp(amount, 0, max);
        Show();
    }

    private void Show()
    {
        if (number == null) return;
        string value = "+" + amount;
        if (number.text != value) number.text = value;
        if (confirm != null && confirm.interactable != (amount > 0)) confirm.interactable = amount > 0; // 0이면 확인 못 누름
    }

    // 확인을 눌렀을 때만 실제로 넣음
    private void Apply()
    {
        if (stats != null)
        {
            int give = Mathf.Clamp(amount, 0, MaxFor(stats, index));
            if (give > 0) stats.AddPoints(index, give);
        }
        Close();
    }

    private void OnDisable()
    {
        // 캐릭터 창이 닫히면(Tab을 떼면) 같이 사라짐. 넣지 않은 숫자는 버림
        if (current == this) current = null;
        Destroy(gameObject);
    }

    private static float WheelDelta()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var m = UnityEngine.InputSystem.Mouse.current;
        if (m == null) return 0f;
        float v = m.scroll.ReadValue().y;
        return Mathf.Abs(v) > 20f ? v / 120f : v;   // 윈도우는 한 칸에 120
#else
        return Input.mouseScrollDelta.y;
#endif
    }

    private static bool ShiftHeld()
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = UnityEngine.InputSystem.Keyboard.current;
        return k != null && (k.leftShiftKey.isPressed || k.rightShiftKey.isPressed);
#else
        return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#endif
    }
}
