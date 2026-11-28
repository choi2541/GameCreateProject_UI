using UnityEngine;
using UnityEngine.UI;

// 설정 창에 추가하는 항목 (실행할 때 기존 설정 창의 버튼·글자 모양을 복사해서 만듦 → UI를 새로 빌드할 필요 없음)
//   글자는 한국어로 바꾸고, 위쪽 빈 공간 없이 줄을 다시 놓습니다.
//   화면 모드 : 창 / 테두리 없는 창 / 전체 화면     창 크기 : 1280×720 / 1600×900 / 1920×1080 (창 모드에서만)
//   경험치바 위치 : 아래 / 위     화면 흔들림 : 켬 / 끔
//   캐릭터 창 (Tab) : 누르는 동안 / 눌러서 여닫기     키 설정 : 키 바꾸기 창 (대쉬, 스킬 1~3, 캐릭터 창)
[DisallowMultipleComponent]
public class SettingsExtras : MonoBehaviour
{
    private RectTransform window;     // 원래 설정 창
    private GameObject keyWindow;     // 키 설정 창
    private Text tabModeText, modeText, sizeText, expText, shakeText;
    private Button sizeButton;
    private GameOptions.DisplayMode shownMode;
    private int shownWidth, shownHeight;

    // 줄 놓는 자리 (창 맨 위에서부터의 거리, 1920x1080 기준)
    private const float WindowHeight = 950f;
    private const float FirstVolumeY = 170f, VolumeStep = 100f, SliderBelow = 46f;
    private const float FirstRowY = 480f, RowStep = 62f, KeysButtonY = 800f;
    private static readonly string[] VolumeNames = { "MASTER VOLUME", "MUSIC (BGM)", "EFFECTS (SFX)" };
    private static readonly string[] VolumeKorean = { "전체 음량", "배경음", "효과음" };
    private Text noteText;
    private readonly Text[] keyTexts = new Text[KeyBindings.All.Length];
    private int waitingIndex = -1;
    private static KeyCode[] keyboardKeys;
    private static int captureEndFrame = -1;

    // 키를 기다리는 중 (이 프레임에 막 끝난 경우 포함) → GameHUD가 ESC/Tab을 무시하도록
    public static bool IsCapturing => anyWaiting || Time.frameCount == captureEndFrame;
    private static bool anyWaiting;

    // SettingsUI가 실행될 때 한 번 호출. window = 설정 창(볼륨 슬라이더들의 부모)
    public static void Attach(RectTransform settingsWindow)
    {
        if (settingsWindow == null || settingsWindow.parent == null) return;
        GameObject panel = settingsWindow.parent.gameObject;
        if (panel.GetComponent<SettingsExtras>() != null) return;
        panel.AddComponent<SettingsExtras>().Build(settingsWindow);
    }

    private void Build(RectTransform settingsWindow)
    {
        window = settingsWindow;
        Text labelTemplate = Find<Text>(window, "FullscreenLabel");
        Button buttonTemplate = Find<Button>(window, "BackButton");
        if (labelTemplate == null || buttonTemplate == null)
        {
            Debug.LogWarning("[SettingsExtras] 설정 창 모양을 찾지 못해 Tab/키 설정 항목을 추가하지 못했습니다.", this);
            return;
        }

        // 키 설정 창 = 원래 창을 복사해서 제목/BACK만 남김 (항목 추가 전에 복사)
        RectTransform keys = Instantiate(window, window.parent);
        keys.name = "KeyBindWindow";
        foreach (Transform child in keys)
        {
            if (child.name == "Title" || child.name == "BackButton") continue;
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        keyWindow = keys.gameObject;

        // 창 높이를 줄 수에 맞춤 (제목은 위, 뒤로 버튼은 아래에 붙어 있어서 같이 이동) → 위쪽 빈 공간 없음
        window.sizeDelta = new Vector2(window.sizeDelta.x, WindowHeight);
        keys.sizeDelta = window.sizeDelta;
        float top = WindowHeight * 0.5f; // 창 가운데 기준 좌표로 바꿀 때 씀

        // ── 원래 있던 것: 한국어로 바꾸고 자리 옮김 ──
        SetText(Find<Text>(window, "Title"), "설정");
        SetText(buttonTemplate.GetComponentInChildren<Text>(true), "뒤로");
        for (int i = 0; i < VolumeNames.Length; i++)
        {
            float vy = top - (FirstVolumeY + VolumeStep * i);
            Text label = Find<Text>(window, VolumeNames[i] + " Label");
            SetText(label, VolumeKorean[i]);
            MoveY(label, vy);
            MoveY(Find<Text>(window, VolumeNames[i] + " Value"), vy);
            MoveY(Find<Slider>(window, VolumeNames[i] + " Slider"), vy - SliderBelow);
        }
        // 전체 화면 체크 칸 → "화면 모드" 버튼으로 바꿈 (체크 칸은 숨김)
        Toggle oldToggle = Find<Toggle>(window, "FullscreenToggle");
        if (oldToggle != null) oldToggle.gameObject.SetActive(false);
        labelTemplate.gameObject.SetActive(false); // 복사용으로만 씀

        // ── 버튼 줄들 ──
        int row = 0;
        modeText = Row(labelTemplate, buttonTemplate, "화면 모드", top, row++, out Button mode);
        mode.onClick.AddListener(() => { GameOptions.NextMode(); RefreshTexts(); });
        sizeText = Row(labelTemplate, buttonTemplate, "창 크기", top, row++, out sizeButton);
        sizeButton.onClick.AddListener(() => { GameOptions.NextWindowSize(); RefreshTexts(); });
        expText = Row(labelTemplate, buttonTemplate, "경험치바 위치", top, row++, out Button exp);
        exp.onClick.AddListener(() => { GameOptions.ExpBarTop = !GameOptions.ExpBarTop; RefreshTexts(); });
        shakeText = Row(labelTemplate, buttonTemplate, "화면 흔들림", top, row++, out Button shake);
        shake.onClick.AddListener(() =>
        {
            GameOptions.ScreenShake = !GameOptions.ScreenShake;
            if (GameOptions.ScreenShake) ScreenShake.Add(0.15f, 0.25f); // 켜면 바로 한 번 보여 줌
            RefreshTexts();
        });
        tabModeText = Row(labelTemplate, buttonTemplate, "캐릭터 창 (Tab)", top, row++, out Button tabMode);
        tabMode.onClick.AddListener(() => { KeyBindings.TabToggle = !KeyBindings.TabToggle; RefreshTexts(); });

        Button openKeys = MakeButton(buttonTemplate, window, "키 설정", new Vector2(0f, top - KeysButtonY), new Vector2(360f, 60f));
        openKeys.onClick.AddListener(() => ShowKeys(true));

        // ── 키 설정 창 ──
        Text title = Find<Text>(keys, "Title");
        if (title != null) title.text = "키 설정";
        Button keysBack = Find<Button>(keys, "BackButton");
        if (keysBack != null)
        {
            keysBack.onClick.RemoveAllListeners();
            keysBack.onClick.AddListener(() => ShowKeys(false));
            SetText(keysBack.GetComponentInChildren<Text>(true), "뒤로");
        }

        float y = top - 190f;
        for (int i = 0; i < KeyBindings.All.Length; i++)
        {
            int index = i;
            GameAction action = KeyBindings.All[i];
            MakeLabel(labelTemplate, keys, ActionName(action), new Vector2(-120f, y), new Vector2(360f, 40f));
            Button b = MakeButton(buttonTemplate, keys, "", new Vector2(170f, y), new Vector2(220f, 52f));
            keyTexts[i] = b.GetComponentInChildren<Text>(true);
            b.onClick.AddListener(() => { waitingIndex = index; RefreshTexts(); });
            y -= 70f;
        }

        Button reset = MakeButton(buttonTemplate, keys, "기본 키로", new Vector2(0f, y - 20f), new Vector2(260f, 52f));
        reset.onClick.AddListener(() => { waitingIndex = -1; KeyBindings.ResetAll(); RefreshTexts(); });

        noteText = MakeLabel(labelTemplate, keys, "", new Vector2(0f, y - 100f), new Vector2(580f, 90f));
        noteText.alignment = TextAnchor.MiddleCenter;
        noteText.fontSize = Mathf.Max(16, labelTemplate.fontSize - 6);

        keyWindow.SetActive(false);
        RefreshTexts();
    }

    private void OnDisable()
    {
        // 설정 창을 닫으면 다음에 열 때 원래 창부터
        waitingIndex = -1;
        anyWaiting = false;
        if (keyWindow != null && keyWindow.activeSelf) ShowKeys(false);
    }

    private void ShowKeys(bool show)
    {
        waitingIndex = -1;
        if (keyWindow != null) keyWindow.SetActive(show);
        if (window != null) window.gameObject.SetActive(!show);
        RefreshTexts();
    }

    private void Update()
    {
        // F11 등으로 화면이 바뀌면 버튼 글자도 맞춤
        if (modeText != null && (shownMode != GameOptions.Mode || shownWidth != Screen.width || shownHeight != Screen.height))
            RefreshTexts();
        if (waitingIndex < 0) return;
#if ENABLE_LEGACY_INPUT_MANAGER || !ENABLE_INPUT_SYSTEM
        if (keyboardKeys == null) keyboardKeys = BuildKeyList();
        foreach (KeyCode k in keyboardKeys)
        {
            if (!Input.GetKeyDown(k)) continue;
            if (k != KeyCode.Escape && !KeyBindings.IsAllowed(k)) { noteText.text = "이 키는 이동/시스템 조작에 사용됩니다. 다른 키를 누르세요."; return; }
            if (k != KeyCode.Escape) KeyBindings.Set(KeyBindings.All[waitingIndex], k);
            waitingIndex = -1;
            captureEndFrame = Time.frameCount;
            RefreshTexts();
            return;
        }
#endif
    }

    private void RefreshTexts()
    {
        anyWaiting = waitingIndex >= 0;
        if (tabModeText != null)
            tabModeText.text = KeyBindings.TabToggle ? "눌러서 여닫기" : "누르는 동안";
        shownMode = GameOptions.Mode; shownWidth = Screen.width; shownHeight = Screen.height;
        if (modeText != null) modeText.text = GameOptions.ModeText(shownMode);
        if (sizeText != null) sizeText.text = GameOptions.WindowSizeText();
        if (sizeButton != null) sizeButton.interactable = shownMode == GameOptions.DisplayMode.Windowed; // 창 모드에서만
        if (expText != null) expText.text = GameOptions.ExpBarTop ? "위" : "아래";
        if (shakeText != null) shakeText.text = GameOptions.ScreenShake ? "켬" : "끔";
        for (int i = 0; i < keyTexts.Length; i++)
        {
            if (keyTexts[i] == null) continue;
            keyTexts[i].text = i == waitingIndex ? "..." : KeyBindings.Pretty(KeyBindings.Get(KeyBindings.All[i]));
        }
        if (noteText != null)
        {
            noteText.text = waitingIndex >= 0
                ? "바꿀 키를 누르세요  (ESC = 취소)"
                : "이동키·ESC·R·F11·Enter는 변경할 수 없습니다.\n4차 스킬은 Ctrl + 스킬 2 / 스킬 3  ·  같은 키를 고르면 서로 바뀝니다";
        }
    }

    // 키보드 키만 (마우스·조이스틱 제외)
    private static KeyCode[] BuildKeyList()
    {
        var list = new System.Collections.Generic.List<KeyCode>();
        foreach (KeyCode k in System.Enum.GetValues(typeof(KeyCode)))
        {
            if (k == KeyCode.None) continue;
            if (k >= KeyCode.Mouse0) continue; // Mouse0 이후는 마우스/조이스틱
            if (!list.Contains(k)) list.Add(k);
        }
        return list.ToArray();
    }

    private static string ActionName(GameAction action)
    {
        switch (action)
        {
            case GameAction.Dash: return "대쉬";
            case GameAction.Skill1: return "스킬 1";
            case GameAction.Skill2: return "스킬 2";
            case GameAction.Skill3: return "스킬 3";
            case GameAction.Potion: return "물약";
            default: return "캐릭터 창";
        }
    }

    // ───────── 만들기 도우미 (기존 모양 복사) ─────────
    // 한 줄 = 왼쪽 이름 + 오른쪽 버튼. 돌려주는 값 = 버튼 글자
    private Text Row(Text labelTemplate, Button buttonTemplate, string label, float top, int index, out Button button)
    {
        float y = top - (FirstRowY + RowStep * index);
        MakeLabel(labelTemplate, window, label, new Vector2(-80f, y), new Vector2(400f, 40f));
        button = MakeButton(buttonTemplate, window, "", new Vector2(170f, y), new Vector2(220f, 52f));
        Text t = button.GetComponentInChildren<Text>(true);
        if (t != null)
        {
            // 긴 글자("테두리 없는 창")도 버튼 안에 들어가게
            t.resizeTextMaxSize = Mathf.Min(t.fontSize, 26);
            t.resizeTextMinSize = 14;
            t.resizeTextForBestFit = true;
        }
        return t;
    }

    private static void SetText(Text t, string text) { if (t != null) t.text = text; }

    private static void MoveY(Component c, float y)
    {
        if (c == null) return;
        RectTransform r = (RectTransform)c.transform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = new Vector2(r.anchoredPosition.x, y);
    }

    private static T Find<T>(Transform root, string name) where T : Component
    {
        Transform t = root.Find(name);
        return t != null ? t.GetComponent<T>() : null;
    }

    private static Text MakeLabel(Text template, Transform parent, string text, Vector2 pos, Vector2 size)
    {
        Text t = Instantiate(template, parent);
        t.name = "Label_" + text;
        t.text = text;
        t.gameObject.SetActive(true);
        Place((RectTransform)t.transform, pos, size);
        return t;
    }

    private static Button MakeButton(Button template, Transform parent, string text, Vector2 pos, Vector2 size)
    {
        Button b = Instantiate(template, parent);
        b.name = "Button_" + (string.IsNullOrEmpty(text) ? "Key" : text);
        b.onClick.RemoveAllListeners();
        b.gameObject.SetActive(true);
        Text label = b.GetComponentInChildren<Text>(true);
        if (label != null) label.text = text;
        Place((RectTransform)b.transform, pos, size);
        return b;
    }

    private static void Place(RectTransform r, Vector2 pos, Vector2 size)
    {
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = pos;
        r.sizeDelta = size;
    }
}
