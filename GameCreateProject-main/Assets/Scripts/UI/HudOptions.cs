using UnityEngine;

// 설정의 "경험치바 위치"를 HUD에 적용 (아래 = 씬에 놓인 그대로 / 위 = 화면 맨 위).
// 게임 UI 캔버스(GameHUD)에 자동으로 붙습니다. 팀장님 씬 배치는 건드리지 않고, 실행 중에만 자리를 옮겨요.
[DisallowMultipleComponent]
public class HudOptions : MonoBehaviour
{
    private RectTransform expBar;
    private Vector2 baseMin, baseMax, basePivot, basePos;
    private bool baseIsTop;

    public static void Ensure(GameObject canvas)
    {
        if (canvas != null && canvas.GetComponent<HudOptions>() == null) canvas.AddComponent<HudOptions>();
    }

    private void Awake()
    {
        foreach (RectTransform r in GetComponentsInChildren<RectTransform>(true))
            if (r.name == "ExpBar" && r.parent != null && r.parent.name == "HUD") { expBar = r; break; }
        if (expBar == null) return;
        baseMin = expBar.anchorMin; baseMax = expBar.anchorMax; basePivot = expBar.pivot; basePos = expBar.anchoredPosition;
        baseIsTop = baseMin.y > 0.5f;
    }

    private void OnEnable() { GameOptions.Changed += Apply; Apply(); }
    private void OnDisable() { GameOptions.Changed -= Apply; }

    private void Apply()
    {
        if (expBar == null) return;
        bool top = GameOptions.ExpBarTop;
        if (top == baseIsTop)
        {
            expBar.anchorMin = baseMin; expBar.anchorMax = baseMax; expBar.pivot = basePivot; expBar.anchoredPosition = basePos;
            return;
        }
        // 반대쪽 끝으로: 좌우 폭은 그대로, 가장자리와의 간격도 그대로
        float y = top ? 1f : 0f;
        expBar.anchorMin = new Vector2(baseMin.x, y);
        expBar.anchorMax = new Vector2(baseMax.x, y);
        expBar.pivot = new Vector2(basePivot.x, y);
        expBar.anchoredPosition = new Vector2(basePos.x, -basePos.y);
    }
}
