using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

// 장비·가방 창: 킬 수 왼쪽의 [가방] 버튼 또는 I 키로 여닫음. 왼쪽 장비 / 오른쪽 가방(아이콘). 방어구를 얻으면 알림.
// GameHUD가 시작할 때 자동으로 만듭니다. (씬에 따로 넣을 것 없음)
[DisallowMultipleComponent]
public class InventoryUI : MonoBehaviour
{
    private static InventoryUI instance;
    private static int closedFrame = -1;

    public static bool IsOpen => instance != null && instance.window != null && instance.window.activeSelf;
    // Esc로 이 창을 닫은 프레임에는 일시정지 창이 같이 열리지 않도록
    public static bool UsesEscape => IsOpen || closedFrame == Time.frameCount;

    [SerializeField] private KeyCode toggleKey = KeyCode.I;

    private const int GridCols = 6, GridRows = 4;
    private const float Cell = 74f, CellGap = 10f;
    private static readonly Color TextColor = new Color(1f, 0.96f, 0.88f);
    private static readonly Color DimColor = new Color(0.72f, 0.68f, 0.62f);
    private static readonly Color EmptyColor = new Color(0.27f, 0.23f, 0.19f, 1f);
    private static readonly Color CellColor = new Color(0.14f, 0.11f, 0.09f, 1f);

    private Font font;
    private GameObject window;
    private Button bagButton;
    private Text toastText, defenseText, penetrationText, setText;
    private Image portrait;

    // 아이콘 칸 하나 (장비 칸 / 가방 칸 공용)
    private class Slot
    {
        public Image frame, fill, art;
        public Outline edge;
        public Text letter, count, label;
        public Button button;
        public string title = "", body = "";
        public System.Action click;
    }
    private readonly Slot[] equipSlots = new Slot[ItemInfo.SlotCount];
    private Slot weaponSlot;
    private Slot accessorySlot;
    private readonly Slot[] bagSlots = new Slot[GridCols * GridRows];

    private PlayerEquipment equipment;
    private float nextRefresh;

    private struct Toast { public string text; public float until; }
    private readonly List<Toast> toasts = new List<Toast>();

    public static void Ensure(GameHUD hud, Text killText, Button pauseButton)
    {
        if (instance != null || hud == null) return;
        instance = hud.gameObject.AddComponent<InventoryUI>();
        instance.Build(hud, killText, pauseButton);
    }

    private void OnDestroy()
    {
        if (equipment != null)
        {
            equipment.Changed -= Refresh;
            equipment.Announced -= Announce;
        }
        if (instance == this) instance = null;
    }

    // ───────── 만들기 ─────────

    private void Build(GameHUD hud, Text killText, Button pauseButton)
    {
        font = killText != null ? killText.font : null;
        if (font == null)
        {
            Text any = hud.GetComponentInChildren<Text>(true);
            if (any != null) font = any.font;
        }
        Canvas canvas = hud.GetComponentInParent<Canvas>();
        Transform root = canvas != null ? canvas.transform : hud.transform;

        BuildBagButton(hud, killText);
        BuildToast(root);
        BuildWindow(root);
        window.SetActive(false);
    }

    // 킬 수 상자 바로 왼쪽에 [가방] 버튼
    private void BuildBagButton(GameHUD hud, Text killText)
    {
        RectTransform box = killText != null ? killText.rectTransform : null;
        // 킬 수 글자 뒤의 판(KillPlate)이 있으면 그 판의 왼쪽 끝을 기준으로
        if (box != null && box.parent != null)
        {
            RectTransform plate = box.parent.Find("KillPlate") as RectTransform;
            if (plate == null)
            {
                foreach (Transform sibling in box.parent)
                {
                    RectTransform r = sibling as RectTransform;
                    if (r == null || r == box || r.GetComponent<Image>() == null || !r.gameObject.activeSelf) continue;
                    if (r.anchorMin != box.anchorMin || r.anchorMax != box.anchorMax || r.pivot != box.pivot) continue;
                    bool covers = r.anchoredPosition.x >= box.anchoredPosition.x - 1f
                        && r.anchoredPosition.x - r.sizeDelta.x <= box.anchoredPosition.x - box.sizeDelta.x + 1f
                        && Mathf.Abs(r.anchoredPosition.y - box.anchoredPosition.y) < 30f;
                    if (covers) { plate = r; break; }
                }
            }
            if (plate != null) box = plate;
        }

        Transform holder = box != null ? box.parent : hud.transform;
        bagButton = MakeButton("BagButton", holder, "가방 (" + toggleKey + ")", 22, new Vector2(132f, 46f), Toggle);
        RectTransform rt = (RectTransform)bagButton.transform;
        if (box != null && box.anchorMin == box.anchorMax)
        {
            rt.anchorMin = rt.anchorMax = box.anchorMin;
            rt.pivot = new Vector2(1f, box.pivot.y);
            rt.sizeDelta = new Vector2(132f, Mathf.Clamp(box.sizeDelta.y, 40f, 60f));
            float left = box.anchoredPosition.x - box.sizeDelta.x * box.pivot.x; // 킬 수 판의 왼쪽 끝
            rt.anchoredPosition = new Vector2(left - 16f, box.anchoredPosition.y);
        }
        else
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-346f, -36f);
        }
        JobWindowSkin.SkinButton(bagButton, JobWindowSkin.ButtonNormal);
    }

    // 방어구를 얻으면 화면 위쪽 가운데에 잠깐 뜨는 글
    private void BuildToast(Transform root)
    {
        RectTransform rt = Node("ItemToast", root, new Vector2(900f, 120f));
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
        rt.pivot = new Vector2(0.5f, 1f);
        rt.anchoredPosition = new Vector2(0f, -130f);
        toastText = AddText(rt, "", 30, TextColor, TextAnchor.UpperCenter);
        toastText.supportRichText = true;
        toastText.lineSpacing = 1.1f;
        JobWindowSkin.Outline(toastText, 2.5f);
        toastText.gameObject.SetActive(false);
    }

    // 한 창:  왼쪽 = 장비 (캐릭터 양옆에 투구·상의 / 하의·신발, 아래에 무기·장신구 자리)
    //         오른쪽 = 가방 (가진 것들이 아이콘 칸에 쌓임. 누르면 장착)
    private void BuildWindow(Transform root)
    {
        RectTransform win = Node("InventoryWindow", root, Vector2.zero);
        win.anchorMin = Vector2.zero; win.anchorMax = Vector2.one;
        win.offsetMin = win.offsetMax = Vector2.zero;
        window = win.gameObject;

        // 바깥(어두운 부분)을 누르면 닫힘
        Image dim = win.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.45f);
        Button dimButton = win.gameObject.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dimButton.navigation = new Navigation { mode = Navigation.Mode.None };
        dimButton.onClick.AddListener(Close);

        PixelUISprites px = PixelUISprites.Instance;
        RectTransform panel = Node("Panel", win, new Vector2(1240f, 700f));
        Image panelImage = panel.gameObject.AddComponent<Image>(); // 창 안쪽 클릭은 닫히지 않게 막음
        if (px != null && px.panel != null)
        {
            panelImage.sprite = px.panel;
            panelImage.type = px.panelTiled ? Image.Type.Tiled : Image.Type.Sliced;
            panelImage.fillCenter = true;
            panelImage.pixelsPerUnitMultiplier = px.panelMultiplier;
            panelImage.color = Color.white;
        }
        else panelImage.color = new Color(0.12f, 0.09f, 0.07f, 0.97f);

        Text title = AddText(Node("Title", panel, new Vector2(600f, 60f)), "장비 · 가방", 44,
            px != null ? px.titleColor : new Color(1f, 0.78f, 0.36f), TextAnchor.MiddleCenter);
        title.rectTransform.anchoredPosition = new Vector2(0f, 270f);
        JobWindowSkin.Outline(title, 3f);

        BuildEquipArea(Frame("EquipFrame", panel, new Vector2(-310f, -15f), new Vector2(440f, 470f), "장비", px));
        BuildBagArea(Frame("BagFrame", panel, new Vector2(230f, -15f), new Vector2(560f, 470f), "가방", px));

        Button close = MakeButton("Close", panel, "닫기", 26, new Vector2(170f, 56f), Close);
        ((RectTransform)close.transform).anchoredPosition = new Vector2(0f, -284f);
        JobWindowSkin.SkinButton(close, JobWindowSkin.ButtonNormal);
    }

    private RectTransform Frame(string name, RectTransform parent, Vector2 position, Vector2 size, string caption, PixelUISprites px)
    {
        RectTransform frame = Node(name, parent, size);
        frame.anchoredPosition = position;
        Image image = frame.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        if (px != null && px.innerFrame != null)
        {
            image.sprite = px.innerFrame;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = Mathf.Max(1f, px.innerFrame.border.x) / 40f;
            image.color = Color.white;
        }
        else image.color = new Color(0.18f, 0.14f, 0.11f, 1f);

        Text label = AddText(Node("Caption", frame, new Vector2(size.x, 36f)), caption, 26, TextColor, TextAnchor.MiddleCenter);
        label.rectTransform.anchoredPosition = new Vector2(0f, size.y * 0.5f - 34f);
        JobWindowSkin.Outline(label, 2f);
        return frame;
    }

    private void BuildEquipArea(RectTransform frame)
    {
        // 캐릭터 (뒤에 깔고, 칸이 위에 그려짐)
        RectTransform pic = Node("Portrait", frame, new Vector2(360f, 300f));
        pic.anchoredPosition = new Vector2(0f, 10f);
        portrait = pic.gameObject.AddComponent<Image>();
        portrait.preserveAspect = true;
        portrait.raycastTarget = false;

        Vector2[] spots = { new Vector2(-150f, 105f), new Vector2(-150f, -20f), new Vector2(150f, 105f), new Vector2(150f, -20f) };
        for (int s = 0; s < ItemInfo.SlotCount; s++)
        {
            int slot = s;
            equipSlots[s] = MakeSlot(frame, "Equip_" + ItemInfo.SlotKeys[s], spots[s], 82f, true);
            equipSlots[s].letter.text = ItemInfo.SlotNames[s];
        }

        // 무기 칸 (왼쪽 아래) / 장신구 자리 (오른쪽 아래, 예정)
        weaponSlot = MakeSlot(frame, "Equip_weapon", new Vector2(-150f, -140f), 70f, true);
        weaponSlot.letter.text = "무기";
        accessorySlot = MakeSlot(frame, "Equip_accessory", new Vector2(150f, -140f), 70f, true);
        accessorySlot.letter.text = "장신구";

        defenseText = AddText(Node("Defense", frame, new Vector2(240f, 32f)), "", 24, TextColor, TextAnchor.MiddleCenter);
        defenseText.rectTransform.anchoredPosition = new Vector2(0f, -166f);
        JobWindowSkin.Outline(defenseText, 2.5f);
        penetrationText = AddText(Node("Penetration", frame, new Vector2(240f, 26f)), "", 18, new Color(1f, 0.78f, 0.36f), TextAnchor.MiddleCenter);
        penetrationText.rectTransform.anchoredPosition = new Vector2(0f, -190f);
        JobWindowSkin.Outline(penetrationText, 2f);
        setText = AddText(Node("Sets", frame, new Vector2(400f, 24f)), "", 16, TextColor, TextAnchor.MiddleCenter);
        setText.rectTransform.anchoredPosition = new Vector2(0f, -213f);
        setText.supportRichText = true;
        JobWindowSkin.Outline(setText, 1.5f);
    }

    private void BuildBagArea(RectTransform frame)
    {
        float width = GridCols * Cell + (GridCols - 1) * CellGap;
        for (int i = 0; i < bagSlots.Length; i++)
        {
            int c = i % GridCols, r = i / GridCols;
            Vector2 at = new Vector2(-width * 0.5f + Cell * 0.5f + c * (Cell + CellGap), 128f - r * (Cell + CellGap));
            bagSlots[i] = MakeSlot(frame, "Bag_" + i, at, Cell, false);
        }
        Text hint = AddText(Node("Hint", frame, new Vector2(520f, 26f)),
            "같은 장비 3개 = 자동 합성  ·  누르면 장착  ·  마우스를 올리면 이름", 17, DimColor, TextAnchor.MiddleCenter);
        hint.rectTransform.anchoredPosition = new Vector2(0f, -205f);
        JobWindowSkin.Outline(hint, 1.5f);
    }

    // 칸:  [테두리(등급 색) + 안쪽 색 / 그림 + 글자 + 개수]  (+ 아래 이름표)
    private Slot MakeSlot(RectTransform parent, string name, Vector2 position, float size, bool withLabel)
    {
        Slot slot = new Slot();
        RectTransform rect = Node(name, parent, new Vector2(size, size));
        rect.anchoredPosition = position;
        slot.frame = rect.gameObject.AddComponent<Image>();
        slot.frame.color = CellColor;
        slot.edge = rect.gameObject.AddComponent<Outline>();
        slot.edge.effectDistance = new Vector2(3f, -3f);
        slot.edge.useGraphicAlpha = false;

        RectTransform fill = Node("Fill", rect, new Vector2(size - 18f, size - 18f));
        slot.fill = fill.gameObject.AddComponent<Image>();
        slot.fill.raycastTarget = false;

        RectTransform art = Node("Art", rect, new Vector2(size - 10f, size - 10f));
        slot.art = art.gameObject.AddComponent<Image>();
        slot.art.raycastTarget = false;
        slot.art.preserveAspect = true;

        slot.letter = AddText(Node("Letter", rect, new Vector2(size, size)), "", size > 76f ? 22 : 18, TextColor, TextAnchor.MiddleCenter);
        JobWindowSkin.Outline(slot.letter, 2f);

        RectTransform countRect = Node("Count", rect, new Vector2(size - 8f, 24f));
        countRect.anchoredPosition = new Vector2(0f, -size * 0.5f + 14f);
        slot.count = AddText(countRect, "", 18, TextColor, TextAnchor.LowerRight);
        JobWindowSkin.Outline(slot.count, 2f);

        if (withLabel)
        {
            RectTransform labelRect = Node("Label", parent, new Vector2(170f, 24f));
            labelRect.anchoredPosition = position + new Vector2(0f, -size * 0.5f - 18f);
            slot.label = AddText(labelRect, "", 17, DimColor, TextAnchor.MiddleCenter);
            JobWindowSkin.Outline(slot.label, 2f);
        }

        slot.button = rect.gameObject.AddComponent<Button>();
        slot.button.targetGraphic = slot.frame;
        slot.button.navigation = new Navigation { mode = Navigation.Mode.None };
        slot.button.onClick.AddListener(() => slot.click?.Invoke());

        ItemHover hover = rect.gameObject.AddComponent<ItemHover>();
        hover.Content = () => (slot.title, slot.body);
        return slot;
    }

    // 칸 모양 바꾸기. grade < 0 이면 빈 칸
    private void Paint(Slot slot, int grade, Sprite sprite, string letter, int count)
    {
        bool has = grade >= 0;
        Color color = has ? ItemInfo.GradeColors[grade] : EmptyColor;
        slot.edge.effectColor = has ? color : new Color(0.35f, 0.27f, 0.2f, 1f);
        slot.fill.enabled = has && sprite == null;
        slot.fill.color = color * 0.55f + new Color(0f, 0f, 0f, 0.45f);
        slot.art.sprite = sprite;
        slot.art.enabled = sprite != null;
        slot.letter.text = letter;
        slot.letter.gameObject.SetActive(sprite == null && !string.IsNullOrEmpty(letter));
        slot.letter.color = has ? TextColor : new Color(0.45f, 0.4f, 0.35f);
        slot.count.text = count > 1 ? count.ToString() : (count == 1 && has && slot.label == null ? "1" : "");
    }

    // ───────── 동작 ─────────

    private void Update()
    {
        if (equipment == null)
        {
            equipment = PlayerEquipment.Instance;
            if (equipment != null)
            {
                equipment.Changed += Refresh;
                equipment.Announced += Announce;
                Refresh();
            }
        }

        UpdateToast();

        bool gameOver = GameSession.Instance != null && GameSession.Instance.IsGameOver;
        if (bagButton != null && bagButton.interactable == gameOver) bagButton.interactable = !gameOver;

        if (IsOpen)
        {
            if (gameOver) { Close(); return; }
            if (UIKeyInput.EscapeDown) { closedFrame = Time.frameCount; Close(); return; }
            if (Time.unscaledTime >= nextRefresh) Refresh(); // 관통이 시간에 따라 바뀜
        }
        if (!gameOver && !SettingsExtras.IsCapturing && !StatAllocPopup.IsOpen && Input.GetKeyDown(toggleKey))
            Toggle();
    }

    private void Toggle()
    {
        if (IsOpen) Close();
        else Open();
    }

    private void Open()
    {
        if (window == null) return;
        window.transform.SetAsLastSibling();
        window.SetActive(true);
        Refresh();
    }

    private void Close()
    {
        if (window != null) window.SetActive(false);
        UITooltip.Hide();
    }

    private void Refresh()
    {
        nextRefresh = Time.unscaledTime + 0.5f;
        if (window == null || !window.activeSelf) return;
        PlayerEquipment e = equipment != null ? equipment : PlayerEquipment.Instance;

        // 캐릭터
        GameSession session = GameSession.Instance;
        PlayerHealth player = session != null ? session.Player : null;
        Sprite standing = CharacterWindowUI.StandingSprite(player);
        if (portrait.sprite != standing) portrait.sprite = standing;
        portrait.enabled = standing != null;

        // 왼쪽: 입고 있는 방어구
        for (int s = 0; s < ItemInfo.SlotCount; s++)
        {
            Slot slot = equipSlots[s];
            ItemKey? k = e != null ? e.EquippedArmor((ArmorSlot)s) : null;
            if (k.HasValue)
            {
                Paint(slot, (int)k.Value.grade, ItemInfo.Icon(k.Value), ItemInfo.SlotNames[s], 0);
                slot.label.text = ItemInfo.Name(k.Value);
                slot.label.fontSize = slot.label.text.Length > 9 ? 14 : 17; // 긴 이름은 작게
                slot.label.color = ItemInfo.GradeColor(k.Value.grade);
                slot.title = ItemInfo.Name(k.Value);
                slot.body = "입고 있음\n" + Describe(e, k.Value);
            }
            else
            {
                Paint(slot, -1, null, ItemInfo.SlotNames[s], 0);
                slot.label.text = ItemInfo.SlotNames[s] + " 없음";
                slot.label.color = DimColor;
                slot.title = ItemInfo.SlotNames[s];
                slot.body = "아직 없어요. 상자나 보스에서 나와요.";
            }
            slot.click = null;
        }

        // 무기
        ItemKey? w = e != null ? e.EquippedWeapon : null;
        if (w.HasValue)
        {
            Paint(weaponSlot, (int)w.Value.grade, ItemInfo.Icon(w.Value), ItemInfo.WeaponShort(w.Value.slot), 0);
            weaponSlot.label.text = ItemInfo.Name(w.Value);
            weaponSlot.label.fontSize = weaponSlot.label.text.Length > 9 ? 14 : 17;
            weaponSlot.label.color = ItemInfo.GradeColor(w.Value.grade);
            weaponSlot.title = ItemInfo.Name(w.Value);
            weaponSlot.body = "들고 있음\n" + Describe(e, w.Value);
        }
        else
        {
            Paint(weaponSlot, -1, null, "무기", 0);
            weaponSlot.label.text = "무기 없음";
            weaponSlot.label.color = DimColor;
            weaponSlot.title = "무기";
            weaponSlot.body = "아직 없어요. 상자나 보스에서 나와요.\n궁수 = 활, 미전직·기사 = 검";
        }
        weaponSlot.click = null;

        // 장신구 (신전의 부적)
        int ag = Accessory.Grade;
        if (ag >= 0)
        {
            Paint(accessorySlot, ag, Accessory.Icon(ag), "장신구", 0);
            accessorySlot.label.text = Accessory.Name(ag);
            accessorySlot.label.fontSize = accessorySlot.label.text.Length > 9 ? 14 : 17;
            accessorySlot.label.color = ItemInfo.GradeColor((ItemGrade)ag);
            accessorySlot.title = Accessory.Name(ag);
            accessorySlot.body = "끼고 있음\n내 직업 신전이 나올 확률 " + Mathf.RoundToInt(Accessory.ShrineChance * 100f) + "%";
        }
        else
        {
            Paint(accessorySlot, -1, null, "장신구", 0);
            accessorySlot.label.text = "장신구 없음";
            accessorySlot.label.color = DimColor;
            accessorySlot.title = "장신구";
            accessorySlot.body = "아직 없어요. 보스를 잡으면 나와요.\n오크 족장 = 에픽 (신전 50%) · 뿌리 포식자 = 레전드 (90%)";
        }
        accessorySlot.click = null;

        // 오른쪽: 가방 (입고 있지 않은 것들)
        int index = 0;
        if (e != null)
        {
            foreach (var item in e.BagItems())
            {
                ItemKey key = item.key;
                int count = item.count;
                if (index >= bagSlots.Length) break;
                Slot slot = bagSlots[index++];
                ItemKey k = key;
                Paint(slot, (int)k.grade, ItemInfo.Icon(k), ItemInfo.ShortLabel(k), count);
                ItemKey? now = k.IsArmor ? e.EquippedArmor(k.ArmorSlot) : e.EquippedWeapon;
                slot.title = ItemInfo.Name(k) + (count > 1 ? "  x" + count : "");
                slot.body = Describe(e, k) + "\n<color=#FFC75C>누르면 장착</color>"
                    + (now.HasValue ? " (지금: " + ItemInfo.Name(now.Value) + ")" : "");
                slot.click = () => e.Equip(k);
                slot.button.interactable = true;
                // 지금 직업이 못 쓰는 무기는 흐리게
                if (!k.IsArmor && !ItemInfo.CanUse(k.WeaponType, PlayerEquipment.Job))
                    slot.fill.color = slot.fill.color * 0.5f + new Color(0f, 0f, 0f, 0.5f);
            }
        }
        for (int i = index; i < bagSlots.Length; i++)
        {
            Slot slot = bagSlots[i];
            Paint(slot, -1, null, "", 0);
            slot.title = slot.body = "";
            slot.click = null;
            slot.button.interactable = false;
        }

        PlayerDefense d = PlayerDefense.Instance;
        int defense = d != null ? d.Defense : 0;
        int pen = d != null ? Mathf.RoundToInt(d.Penetration) : 0;
        int cut = d != null ? Mathf.RoundToInt(d.Reduction * 100f) : 0;
        defenseText.text = "방어력 " + defense;
        penetrationText.text = "관통 " + pen + "  →  피해 -" + cut + "%";

        // 켜진 세트
        var sb = new StringBuilder();
        for (int s = 0; s < ItemInfo.SetNames.Length && e != null; s++)
        {
            int n = e.SetCount((GearSet)s);
            if (n <= 0) continue;
            if (sb.Length > 0) sb.Append("  ·  ");
            sb.Append("<color=#").Append(ItemInfo.Hex(ItemInfo.SetColors[s])).Append('>')
              .Append(ItemInfo.SetNames[s]).Append(' ').Append(n).Append("/4</color>");
        }
        setText.text = sb.ToString();
    }

    // 마우스를 올렸을 때 설명 (능력, 세트, 합성)
    private static string Describe(PlayerEquipment e, ItemKey k)
    {
        var sb = new StringBuilder();
        int need = e != null ? e.MergeCount : 3;
        // 첫 줄: 등급 · 부위
        sb.Append("<color=#").Append(ItemInfo.Hex(ItemInfo.GradeColor(k.grade))).Append('>').Append(ItemInfo.GradeNames[(int)k.grade]).Append("</color>  ·  ")
          .Append(k.IsArmor ? ItemInfo.SlotNames[k.slot] : "무기").Append('\n');
        if (k.IsArmor)
        {
            sb.Append("방어력 +").Append(e != null ? e.DefenseOf(k.grade) : 0);
            if (k.set != GearSet.None)
            {
                int s = (int)k.set;
                int worn = e != null ? e.SetCount(k.set) : 0;
                string on = ItemInfo.Hex(ItemInfo.SetColors[s]), off = "8A8278";
                sb.Append("\n<color=#").Append(on).Append(">세트: ").Append(ItemInfo.SetNames[s])
                  .Append(ItemInfo.IsLegendSet(k.set) ? " (레전드)" : " (에픽)").Append("  ").Append(worn).Append("/4</color>");
                sb.Append("\n이 부위: ").Append(ItemInfo.SetText[s, k.slot]);
                sb.Append("\n<color=#").Append(worn >= 2 ? on : off).Append(">2세트: ").Append(ItemInfo.SetText[s, 4]).Append("</color>");
                sb.Append("\n<color=#").Append(worn >= 4 ? on : off).Append(">4세트: ").Append(ItemInfo.SetText[s, 5]).Append("</color>");
            }
        }
        else
        {
            sb.Append("공격 속도 +").Append(ItemInfo.WeaponSpeedByGrade[(int)k.grade]).Append('%');
            if (k.WeaponType == WeaponType.Common)
                sb.Append("\n모든 직업: 기본 공격 피해 +").Append(e != null ? e.CommonDamagePercent : 5f).Append('%');
            else
                sb.Append("\n").Append(ItemInfo.JobLabel(k.WeaponType)).Append("와 맞으면 기본 공격 피해 +").Append(e != null ? e.MatchDamagePercent : 10f).Append('%');
            if (!ItemInfo.CanUse(k.WeaponType, PlayerEquipment.Job))
                sb.Append("\n<color=#FF7F72>지금 직업은 못 써요</color>");
        }
        if (k.grade < ItemGrade.Legend && e != null)
        {
            ItemGrade up = k.grade + 1;
            string next = k.IsArmor
                ? (up >= ItemGrade.Epic ? ItemInfo.GradeNames[(int)up] + " " + ItemInfo.SlotNames[k.slot] + " (세트 무작위)" : ItemInfo.Name(ItemKey.Armor(k.ArmorSlot, up, GearSet.None)))
                : ItemInfo.Name(ItemKey.Weapon(k.WeaponType, up));
            sb.Append("\n").Append(e.Total(k.kind, k.slot, k.grade)).Append(" / ").Append(need).Append("개 모이면 ").Append(next).Append("(으)로 합성");
        }
        return sb.ToString();
    }

    // 다른 코드가 화면 위쪽 알림을 띄울 때 (예: 이어하기)
    public static void ShowToast(string text, Color color) { if (instance != null) instance.Announce(text, color); }

    private void Announce(string text, Color color)
    {
        toasts.Add(new Toast { text = "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + text + "</color>", until = Time.unscaledTime + 2.2f });
        while (toasts.Count > 3) toasts.RemoveAt(0);
        ShowToasts();
    }

    private void UpdateToast()
    {
        if (toasts.Count == 0) return;
        int before = toasts.Count;
        toasts.RemoveAll(t => Time.unscaledTime >= t.until);
        if (toasts.Count != before) ShowToasts();
    }

    private void ShowToasts()
    {
        if (toastText == null) return;
        if (toasts.Count == 0) { toastText.gameObject.SetActive(false); return; }
        var sb = new StringBuilder();
        for (int i = 0; i < toasts.Count; i++)
        {
            if (i > 0) sb.Append('\n');
            sb.Append(toasts[i].text);
        }
        toastText.text = sb.ToString();
        toastText.gameObject.SetActive(true);
        toastText.transform.SetAsLastSibling();
    }

    // ───────── 도우미 ─────────

    private static RectTransform Node(string name, Transform parent, Vector2 size)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }

    private Text AddText(RectTransform rect, string value, int size, Color color, TextAnchor anchor)
    {
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = font;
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
        AddText(labelRect, caption, fontSize, TextColor, TextAnchor.MiddleCenter);
        return button;
    }
}


// 마우스를 올리면 팀 설명창(UITooltip)에 이름·설명을 띄움
public class ItemHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    public System.Func<(string title, string body)> Content;
    private bool shown;

    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData eventData)
    {
        if (Content == null) return;
        var (title, body) = Content();
        if (string.IsNullOrEmpty(title)) return;
        UITooltip.Show(this, title, body);
        shown = true;
    }

    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData eventData) => HideMine();
    private void OnDisable() => HideMine();

    private void HideMine()
    {
        if (!shown) return;
        shown = false;
        UITooltip.Hide(this);
    }
}
