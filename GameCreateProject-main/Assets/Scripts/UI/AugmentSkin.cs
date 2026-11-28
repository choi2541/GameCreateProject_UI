using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

// 증강 선택 화면 꾸미기 (팀 AugmentSystem / AugmentCardUI는 고치지 않고 위에 덧씌움)
//   - 제목: 나무 판 위 "증강 선택"
//   - 카드: 나무 판 + 위쪽 그림 칸, 등급 띠(일반/레어/에픽), 스탯 룬 아이콘, ◆◇◇ 보유 칸, 등급 색 빛
//   - 1 · 2 · 3 키로도 고르기
[DisallowMultipleComponent]
[DefaultExecutionOrder(500)]
public class AugmentSkin : MonoBehaviour
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Color Cream = new Color(0.96f, 0.93f, 0.88f);
    private static readonly Color Dim = new Color(0.78f, 0.74f, 0.69f);
    private static readonly Color Empty = new Color(0.24f, 0.19f, 0.16f);

    private AugmentSystem system;
    private GameObject panel;
    private AugmentCardUI[] cards;
    private List<AugmentSystem.Augment> offered;
    private readonly List<AugmentSystem.Augment> shown = new List<AugmentSystem.Augment>();
    private bool skinned;
    private float openedAt;
    private Font font;

    private class Card
    {
        public AugmentCardUI ui;
        public RectTransform rect;
        public Image frame, glow, picture, banner, iconGlow, icon;
        public Text bannerText, name, desc, letter, stackLabel;
        public Image[] pips;
        public Color color;
    }
    private readonly List<Card> skins = new List<Card>();

    public static void Ensure()
    {
        AugmentSystem s = FindAnyObjectByType<AugmentSystem>(FindObjectsInactive.Include);
        if (s != null && s.GetComponent<AugmentSkin>() == null) s.gameObject.AddComponent<AugmentSkin>();
    }

    private void Awake()
    {
        system = GetComponent<AugmentSystem>();
        panel = typeof(AugmentSystem).GetField("panel", Any)?.GetValue(system) as GameObject;
        cards = typeof(AugmentSystem).GetField("cards", Any)?.GetValue(system) as AugmentCardUI[];
        offered = typeof(AugmentSystem).GetField("offered", Any)?.GetValue(system) as List<AugmentSystem.Augment>;
    }

    private void LateUpdate()
    {
        if (system == null || panel == null || cards == null) return;
        if (!panel.activeInHierarchy) { shown.Clear(); return; }
        if (!skinned) Skin();

        // 새로 열렸으면 내용 채우기 (팀 코드가 카드 내용을 넣은 다음)
        if (offered != null && !Same(offered, shown))
        {
            shown.Clear();
            shown.AddRange(offered);
            openedAt = Time.unscaledTime;
            for (int i = 0; i < skins.Count; i++)
                if (i < offered.Count && skins[i].ui.gameObject.activeSelf) Fill(skins[i], offered[i]);
        }

        for (int i = 0; i < skins.Count; i++) Animate(skins[i]);

        // 1 · 2 · 3 키 (LateUpdate라서 물약(1번) 키와 겹치지 않음: 고르는 동안은 시간이 멈춰 있어 물약이 안 써짐)
        if (Time.unscaledTime - openedAt < 0.4f) return;
        for (int i = 0; i < skins.Count && i < 3; i++)
            if (DigitDown(i + 1) && skins[i].ui.gameObject.activeSelf)
            {
                skins[i].ui.OnPointerClick(null);
                break;
            }
    }

    private static bool Same(List<AugmentSystem.Augment> a, List<AugmentSystem.Augment> b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // ───────── 한 번만: 모양 만들기 ─────────

    private void Skin()
    {
        skinned = true;
        PixelUISprites px = PixelUISprites.Instance;
        Text anyText = panel.GetComponentInChildren<Text>(true);
        font = anyText != null ? anyText.font : null;

        // 제목
        Transform titleT = panel.transform.Find("Title");
        Text title = titleT != null ? titleT.GetComponent<Text>() : null;
        if (title != null)
        {
            title.text = "증강 선택";
            if (px != null) title.color = px.titleColor;
            if (px != null && px.titleBoard != null)
            {
                RectTransform tr = title.rectTransform;
                float w = 640f, h = w * px.titleBoard.rect.height / px.titleBoard.rect.width;
                RectTransform board = Node("TitleBoard", panel.transform, new Vector2(w, h));
                board.anchorMin = board.anchorMax = tr.anchorMin;
                board.anchoredPosition = tr.anchoredPosition + new Vector2(0f, -10f);
                board.SetSiblingIndex(tr.GetSiblingIndex());
                Image img = board.gameObject.AddComponent<Image>();
                img.sprite = px.titleBoard;
                img.preserveAspect = true;
                img.raycastTarget = false;
                tr.anchoredPosition = board.anchoredPosition + new Vector2(0f, px.titlePlank * h);
                title.fontSize = 52;
            }
            JobWindowSkin.Outline(title, 4f);
        }
        Transform hintT = panel.transform.Find("Hint");
        Text hint = hintT != null ? hintT.GetComponent<Text>() : null;
        if (hint != null)
        {
            hint.text = "카드를 눌러 고르세요   ·   1  2  3 키도 돼요";
            hint.color = Dim;
            JobWindowSkin.Outline(hint, 2f);
        }

        foreach (AugmentCardUI ui in cards)
            if (ui != null) skins.Add(Build(ui, px));
    }

    private Card Build(AugmentCardUI ui, PixelUISprites px)
    {
        var c = new Card { ui = ui, rect = (RectTransform)ui.transform };
        c.frame = Field<Image>(ui, "frame");
        c.name = Field<Text>(ui, "nameText");
        c.desc = Field<Text>(ui, "descriptionText");
        c.letter = Field<Text>(ui, "iconLetter");
        Image oldIcon = Field<Image>(ui, "icon");
        Text oldRarity = Field<Text>(ui, "rarityText");
        Text oldStack = Field<Text>(ui, "stackText");
        if (oldIcon != null) oldIcon.enabled = false;
        if (oldRarity != null) oldRarity.gameObject.SetActive(false);
        if (oldStack != null) oldStack.gameObject.SetActive(false);

        // 뒤에서 빛나는 등급 색 (카드 뒤 형제로)
        RectTransform glow = Node("Glow_" + ui.name, c.rect.parent, c.rect.sizeDelta + new Vector2(80f, 80f));
        glow.anchorMin = glow.anchorMax = c.rect.anchorMin;
        glow.anchoredPosition = c.rect.anchoredPosition;
        glow.SetSiblingIndex(c.rect.GetSiblingIndex());
        c.glow = glow.gameObject.AddComponent<Image>();
        c.glow.sprite = SoftRect();
        c.glow.type = Image.Type.Sliced;
        c.glow.pixelsPerUnitMultiplier = 0.4f; // 가장자리 번짐을 넓게
        c.glow.raycastTarget = false;

        // 카드 판
        if (px != null && px.panel != null && c.frame != null)
        {
            c.frame.sprite = px.panel;
            c.frame.type = px.panelTiled ? Image.Type.Tiled : Image.Type.Sliced;
            c.frame.pixelsPerUnitMultiplier = Mathf.Max(0.01f, px.panelMultiplier) * 1.6f; // 카드가 작아서 테두리도 작게
        }
        Transform innerT = c.rect.Find("Inner");
        Image inner = innerT != null ? innerT.GetComponent<Image>() : null;
        if (inner != null) { inner.color = new Color(0f, 0f, 0f, 0f); inner.raycastTarget = false; }
        RectTransform root = innerT != null ? (RectTransform)innerT : c.rect;

        // 위쪽 그림 칸
        RectTransform pic = Top(Node("Picture", root, new Vector2(340f, 238f)), -80f);
        pic.SetSiblingIndex(0);
        c.picture = pic.gameObject.AddComponent<Image>();
        c.picture.raycastTarget = false;
        if (px != null && px.innerFrame != null)
        {
            c.picture.sprite = px.innerFrame;
            c.picture.type = Image.Type.Sliced;
            c.picture.pixelsPerUnitMultiplier = Mathf.Max(1f, px.innerFrame.border.x) / 34f;
        }
        else c.picture.color = new Color(0.12f, 0.09f, 0.07f, 1f);

        // 등급 띠
        RectTransform banner = Top(Node("Banner", root, new Vector2(168f, 40f)), -36f);
        c.banner = banner.gameObject.AddComponent<Image>();
        c.banner.raycastTarget = false;
        Outline edge = banner.gameObject.AddComponent<Outline>();
        edge.effectDistance = new Vector2(3f, -3f);
        c.bannerText = Label(banner, "", 24, Color.white);

        // 아이콘 (뒤 빛 + 룬)
        RectTransform ig = Top(Node("IconGlow", root, new Vector2(214f, 214f)), -104f);
        c.iconGlow = ig.gameObject.AddComponent<Image>();
        c.iconGlow.sprite = SoftCircle();
        c.iconGlow.raycastTarget = false;
        RectTransform ic = Top(Node("Rune", root, new Vector2(180f, 180f)), -121f);
        c.icon = ic.gameObject.AddComponent<Image>();
        c.icon.preserveAspect = true;
        c.icon.raycastTarget = false;
        if (c.letter != null)
        {
            c.letter.transform.SetParent(ic, false);
            c.letter.rectTransform.anchorMin = Vector2.zero;
            c.letter.rectTransform.anchorMax = Vector2.one;
            c.letter.rectTransform.offsetMin = c.letter.rectTransform.offsetMax = Vector2.zero;
        }

        // 이름 · 설명
        if (c.name != null)
        {
            Top(c.name.rectTransform, -322f).sizeDelta = new Vector2(380f, 56f);
            c.name.fontSize = 42;
            c.name.color = px != null ? px.titleColor : new Color(1f, 0.78f, 0.36f);
            JobWindowSkin.Outline(c.name, 3.5f);
        }
        if (c.desc != null)
        {
            Top(c.desc.rectTransform, -378f).sizeDelta = new Vector2(350f, 90f);
            c.desc.fontSize = 24;
            c.desc.color = Cream;
            c.desc.lineSpacing = 1.05f;
            JobWindowSkin.Outline(c.desc, 2f);
        }

        // 보유 칸 (◆◇◇) + 글
        c.pips = new Image[5];
        for (int i = 0; i < c.pips.Length; i++)
        {
            RectTransform p = Node("Pip" + i, root, new Vector2(16f, 16f));
            p.anchorMin = p.anchorMax = new Vector2(0.5f, 0f);
            p.localRotation = Quaternion.Euler(0f, 0f, 45f);
            c.pips[i] = p.gameObject.AddComponent<Image>();
            c.pips[i].raycastTarget = false;
            Outline o = p.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.1f, 0.06f, 0.04f);
            o.effectDistance = new Vector2(2f, -2f);
        }
        RectTransform sl = Node("StackLabel", root, new Vector2(380f, 26f));
        sl.anchorMin = sl.anchorMax = new Vector2(0.5f, 0f);
        sl.anchoredPosition = new Vector2(0f, 42f);
        c.stackLabel = Label(sl, "", 18, Dim);
        return c;
    }

    // ───────── 열릴 때마다: 내용 ─────────

    private void Fill(Card c, AugmentSystem.Augment a)
    {
        c.color = AugmentCardUI.ColorOf(a.rarity);
        if (c.frame != null) c.frame.color = Color.white; // 팀 코드가 등급 색으로 칠한 테두리를 나무색으로
        c.banner.color = new Color(c.color.r * 0.45f, c.color.g * 0.45f, c.color.b * 0.5f, 1f);
        c.banner.GetComponent<Outline>().effectColor = c.color;
        c.bannerText.text = a.rarity == AugmentSystem.Rarity.Epic ? "에픽" : a.rarity == AugmentSystem.Rarity.Rare ? "레어" : "일반";

        Sprite icon = a.icon != null ? a.icon : PixelUISprites.Rune(RuneFor(a.effect));
        c.icon.sprite = icon;
        c.icon.enabled = icon != null;
        c.icon.color = Color.white;
        if (c.letter != null) c.letter.gameObject.SetActive(icon == null);
        c.iconGlow.color = new Color(c.color.r, c.color.g, c.color.b, 0.55f);

        int have = system.GetStacks(a.id);
        bool endless = a.maxStacks >= 99;
        int count = endless ? 0 : Mathf.Min(a.maxStacks, c.pips.Length);
        const float gap = 30f;
        for (int i = 0; i < c.pips.Length; i++)
        {
            bool on = i < count;
            c.pips[i].gameObject.SetActive(on);
            if (!on) continue;
            ((RectTransform)c.pips[i].transform).anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * gap, 80f);
            c.pips[i].color = i < have ? c.color : Empty;
        }
        c.stackLabel.text = endless ? (have > 0 ? "보유 " + have + " · 계속 고를 수 있음" : "계속 고를 수 있음")
                                    : have + " / " + a.maxStacks + " 보유";
        // 글은 마름모 아래 (글 상자는 Text의 부모)
        ((RectTransform)c.stackLabel.transform.parent).anchoredPosition = new Vector2(0f, endless ? 60f : 40f);
    }

    private static string RuneFor(AugmentSystem.Effect e)
    {
        switch (e)
        {
            case AugmentSystem.Effect.SkillDamage: return "SKL";
            case AugmentSystem.Effect.SkillCooldown: return "CDR";
            case AugmentSystem.Effect.StatPoints: return "EXP";
            case AugmentSystem.Effect.Lifesteal: return "VIT";
            default: return "STR";
        }
    }

    // 마우스를 올리면 (팀 코드가 카드를 키움) 빛이 세지고 그림 칸이 금색으로
    private void Animate(Card c)
    {
        bool on = c.ui.gameObject.activeInHierarchy;
        c.glow.enabled = on;
        if (!on) return;
        float s = c.rect.localScale.x;
        float hover = Mathf.Clamp01((s - 1f) / 0.06f);
        c.glow.rectTransform.localScale = c.rect.localScale;
        c.glow.color = new Color(c.color.r, c.color.g, c.color.b, Mathf.Lerp(0.16f, 0.42f, hover));
        c.picture.color = Color.Lerp(Color.white, new Color(1f, 0.86f, 0.5f), hover);
        if (c.frame != null && c.frame.color != Color.white) c.frame.color = Color.white;
    }

    // ───────── 도우미 ─────────

    private static T Field<T>(object o, string name) where T : class => o.GetType().GetField(name, Any)?.GetValue(o) as T;

    private static RectTransform Node(string name, Transform parent, Vector2 size)
    {
        RectTransform r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size;
        return r;
    }

    private static RectTransform Top(RectTransform r, float y)
    {
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
        r.pivot = new Vector2(0.5f, 1f);
        r.anchoredPosition = new Vector2(0f, y);
        return r;
    }

    private Text Label(RectTransform parent, string value, int size, Color color)
    {
        RectTransform r = Node("Text", parent, Vector2.zero);
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        Text t = r.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = value;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        JobWindowSkin.Outline(t, 2f);
        return t;
    }

    private static bool DigitDown(int n)
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        var k = UnityEngine.InputSystem.Keyboard.current;
        if (k == null) return false;
        return n == 1 ? k.digit1Key.wasPressedThisFrame || k.numpad1Key.wasPressedThisFrame
             : n == 2 ? k.digit2Key.wasPressedThisFrame || k.numpad2Key.wasPressedThisFrame
             : k.digit3Key.wasPressedThisFrame || k.numpad3Key.wasPressedThisFrame;
#else
        return n == 1 ? Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1)
             : n == 2 ? Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2)
             : Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3);
#endif
    }

    // 가장자리가 부드럽게 사라지는 네모 (9칸) / 동그라미
    private static Sprite softRect, softCircle;

    private static Sprite SoftRect()
    {
        if (softRect != null) return softRect;
        const int n = 64, b = 28;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Max(b - x, x - (n - 1 - b))) / b;
                float dy = Mathf.Max(0f, Mathf.Max(b - y, y - (n - 1 - b))) / b;
                float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                float a = 1f - d;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        softRect = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        return softRect;
    }

    private static Sprite SoftCircle()
    {
        if (softCircle != null) return softCircle;
        const int n = 64;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                float a = Mathf.Clamp01(1f - d);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
            }
        tex.SetPixels32(px);
        tex.Apply();
        softCircle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return softCircle;
    }
}
