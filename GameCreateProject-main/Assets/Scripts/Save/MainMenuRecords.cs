using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

// 메인 메뉴: "이어하기" 버튼을 켜고, 그 옆에 "기록" 칸을 붙임. (팀 MainMenuUI는 고치지 않음)
//   [ 이어하기 ][ 기록 ]  ← 한 줄
//   기록 창: 지금까지 판 중 상위 10개 (클리어 먼저, 오래 버틴 순)
[DisallowMultipleComponent]
public class MainMenuRecords : MonoBehaviour
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Color TextColor = new Color(1f, 0.96f, 0.88f);
    private static readonly Color DimColor = new Color(0.72f, 0.68f, 0.62f);
    private static readonly Color Gold = new Color(1f, 0.78f, 0.36f);

    private MainMenuUI menu;
    private Button continueButton;
    private GameObject window;
    private Text bestText, emptyText;
    private static readonly float[] ColumnX = { -440f, -365f, -255f, -145f, -45f, 55f, 320f };
    private static readonly string[] Headers = { "순위", "결과", "시간", "레벨", "처치", "직업", "날짜" };
    private readonly Text[,] cells = new Text[10, 7];
    private Font font;

    private void Start()
    {
        menu = FindAnyObjectByType<MainMenuUI>();
        continueButton = menu != null ? menu.GetType().GetField("continueButton", Any)?.GetValue(menu) as Button : null;
        if (continueButton == null) return;

        // 저장 파일과 표시를 맞춤
        PlayerPrefs.SetInt(MainMenuUI.SaveFlagKey, SaveSystem.HasRun ? 1 : 0);
        continueButton.gameObject.SetActive(true);
        continueButton.interactable = SaveSystem.HasRun;

        Text label = continueButton.GetComponentInChildren<Text>(true);
        font = label != null ? label.font : null;
        BuildRow();
        BuildWindow();
    }

    private void Update()
    {
        if (continueButton != null && continueButton.interactable != SaveSystem.HasRun)
            continueButton.interactable = SaveSystem.HasRun; // MainMenuUI가 나중에 바꿔도 다시 맞춤
        if (window != null && window.activeSelf && UIKeyInput.EscapeDown) window.SetActive(false);
    }

    // 이어하기 버튼 자리를 [이어하기][기록] 한 줄로
    private void BuildRow()
    {
        RectTransform cont = (RectTransform)continueButton.transform;
        Transform parent = cont.parent;
        int index = cont.GetSiblingIndex();
        Vector2 size = cont.sizeDelta;

        var rowGo = new GameObject("ContinueRow", typeof(RectTransform));
        RectTransform row = (RectTransform)rowGo.transform;
        row.SetParent(parent, false);
        row.SetSiblingIndex(index);
        row.anchorMin = cont.anchorMin; row.anchorMax = cont.anchorMax; row.pivot = cont.pivot;
        row.sizeDelta = size;

        float gap = 14f, half = (size.x - gap) * 0.5f;
        cont.SetParent(row, false);
        Place(cont, -(half + gap) * 0.5f, half, size.y);

        Button records = Instantiate(continueButton, row);
        records.name = "RecordsButton";
        records.onClick.RemoveAllListeners();
        records.interactable = true;
        records.gameObject.SetActive(true);
        foreach (Text t in records.GetComponentsInChildren<Text>(true)) t.text = "기록";
        records.onClick.AddListener(Open);
        Place((RectTransform)records.transform, (half + gap) * 0.5f, half, size.y);

        // 버튼 묶음 높이 다시 맞춤 (보이는 버튼 수 기준)
        VerticalLayoutGroup layout = parent.GetComponent<VerticalLayoutGroup>();
        if (layout != null)
        {
            int count = 0;
            foreach (Transform c in parent) if (c.gameObject.activeSelf) count++;
            RectTransform box = (RectTransform)parent;
            box.sizeDelta = new Vector2(box.sizeDelta.x, Mathf.Max(box.sizeDelta.y, count * size.y + (count - 1) * layout.spacing));
        }
    }

    private static void Place(RectTransform r, float x, float width, float height)
    {
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(width, height);
        r.anchoredPosition = new Vector2(x, 0f);
    }

    private void BuildWindow()
    {
        Canvas canvas = continueButton.GetComponentInParent<Canvas>();
        Transform root = canvas != null ? canvas.rootCanvas.transform : continueButton.transform.root;

        RectTransform win = Node("RecordsWindow", root, Vector2.zero);
        win.anchorMin = Vector2.zero; win.anchorMax = Vector2.one;
        win.offsetMin = win.offsetMax = Vector2.zero;
        window = win.gameObject;
        Image dim = win.gameObject.AddComponent<Image>();
        dim.color = new Color(0f, 0f, 0f, 0.6f);
        Button dimButton = win.gameObject.AddComponent<Button>();
        dimButton.transition = Selectable.Transition.None;
        dimButton.onClick.AddListener(() => window.SetActive(false));

        RectTransform panel = Node("Panel", win, new Vector2(1000f, 700f));
        Image panelImage = panel.gameObject.AddComponent<Image>();
        PixelUISprites px = PixelUISprites.Instance;
        if (px != null && px.panel != null)
        {
            panelImage.sprite = px.panel;
            panelImage.type = px.panelTiled ? Image.Type.Tiled : Image.Type.Sliced;
            panelImage.pixelsPerUnitMultiplier = px.panelMultiplier;
            panelImage.color = Color.white;
        }
        else
        {
            panelImage.color = new Color(0.13f, 0.1f, 0.08f, 0.98f);
            Outline o = panel.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0.55f, 0.4f, 0.24f);
            o.effectDistance = new Vector2(4f, -4f);
        }

        Text title = Label(panel, "기록", 48, Gold, new Vector2(0f, 280f), new Vector2(600f, 64f), TextAnchor.MiddleCenter);
        bestText = Label(panel, "", 24, TextColor, new Vector2(0f, 220f), new Vector2(900f, 34f), TextAnchor.MiddleCenter);
        bestText.supportRichText = true;
        // 표: 칸마다 글을 따로 둬서 줄이 맞게
        for (int c = 0; c < Headers.Length; c++)
            Label(panel, Headers[c], 20, DimColor, new Vector2(ColumnX[c] + 60f, 170f), new Vector2(120f, 30f), TextAnchor.MiddleLeft);
        for (int r = 0; r < cells.GetLength(0); r++)
            for (int c = 0; c < Headers.Length; c++)
                cells[r, c] = Label(panel, "", 22, TextColor, new Vector2(ColumnX[c] + (c == 5 ? 120f : 60f), 130f - r * 38f),
                    new Vector2(c == 5 ? 240f : 120f, 34f), TextAnchor.MiddleLeft);
        emptyText = Label(panel, "아직 기록이 없어요. 한 판을 끝내면 여기에 남아요.", 24, DimColor, new Vector2(0f, 40f), new Vector2(900f, 40f), TextAnchor.MiddleCenter);

        RectTransform close = Node("Close", panel, new Vector2(200f, 64f));
        close.anchoredPosition = new Vector2(0f, -285f);
        Image closeImage = close.gameObject.AddComponent<Image>();
        closeImage.color = new Color(0.32f, 0.24f, 0.17f, 0.95f);
        Button closeButton = close.gameObject.AddComponent<Button>();
        closeButton.targetGraphic = closeImage;
        closeButton.onClick.AddListener(() => window.SetActive(false));
        Label(close, "닫기", 28, TextColor, Vector2.zero, new Vector2(200f, 64f), TextAnchor.MiddleCenter);
        JobWindowSkin.SkinButton(closeButton, JobWindowSkin.ButtonNormal);

        window.SetActive(false);
    }

    private void Open()
    {
        List<SaveSystem.Record> list = SaveSystem.LoadRecords();
        for (int r = 0; r < cells.GetLength(0); r++)
        {
            bool has = r < list.Count;
            SaveSystem.Record rec = has ? list[r] : null;
            string[] values = has
                ? new[] { (r + 1).ToString(), rec.cleared ? "클리어" : "사망", GameSession.FormatTime(rec.time), "Lv." + rec.level,
                          rec.kills.ToString(), rec.job ?? "-", rec.date ?? "" }
                : new[] { "", "", "", "", "", "", "" };
            for (int c = 0; c < values.Length; c++)
            {
                cells[r, c].text = values[c];
                cells[r, c].color = has && c == 1 ? (rec.cleared ? Gold : DimColor) : (r == 0 && has ? Gold : TextColor);
            }
        }
        emptyText.gameObject.SetActive(list.Count == 0);

        float best = PlayerPrefs.GetFloat("BestSurvivalTime", 0f);
        int clears = list.FindAll(r => r.cleared).Count;
        bestText.text = "최고 생존 <color=#FFC75C>" + GameSession.FormatTime(best) + "</color>"
            + "     클리어 <color=#FFC75C>" + clears + "</color>번"
            + (SaveSystem.HasRun ? "     <color=#9FE08A>이어할 판 있음</color>" : "");
        window.transform.SetAsLastSibling();
        window.SetActive(true);
    }

    private Text Label(RectTransform parent, string value, int size, Color color, Vector2 pos, Vector2 box, TextAnchor anchor)
    {
        RectTransform r = Node("Text", parent, box);
        r.anchoredPosition = pos;
        Text t = r.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = value;
        t.fontSize = size;
        t.fontStyle = FontStyle.Bold;
        t.color = color;
        t.alignment = anchor;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        JobWindowSkin.Outline(t, 2f);
        return t;
    }

    private static RectTransform Node(string name, Transform parent, Vector2 size)
    {
        RectTransform r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.sizeDelta = size;
        return r;
    }
}
