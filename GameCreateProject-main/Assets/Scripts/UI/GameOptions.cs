using System;
using UnityEngine;

// 설정 창에서 고르는 게임 옵션 (이 컴퓨터에 저장됨)
//   경험치바 위치 (아래 / 위), 화면 흔들림 (켬 / 끔), 화면 모드 (창 / 테두리 없는 창 / 전체 화면), 창 크기
public static class GameOptions
{
    public enum DisplayMode { Windowed, Borderless, Fullscreen }

    private const string ExpTopKey = "Opt_ExpBarTop", ShakeKey = "Opt_ScreenShake", ModeKey = "Opt_DisplayMode", SizeKey = "Opt_WindowSize";

    public static readonly Vector2Int[] WindowSizes =
    {
        new Vector2Int(1280, 720), new Vector2Int(1600, 900), new Vector2Int(1920, 1080),
    };

    // 옵션이 바뀌면 알림 (경험치바 자리 옮기기 등)
    public static event Action Changed;

    public static bool ExpBarTop
    {
        get => PlayerPrefs.GetInt(ExpTopKey, 0) == 1; // 기본 = 아래 (팀장님 배치)
        set { PlayerPrefs.SetInt(ExpTopKey, value ? 1 : 0); Changed?.Invoke(); }
    }

    public static bool ScreenShake
    {
        get => PlayerPrefs.GetInt(ShakeKey, 1) == 1;
        set { PlayerPrefs.SetInt(ShakeKey, value ? 1 : 0); Changed?.Invoke(); }
    }

    // 지금 화면 모드. 실행 파일에서는 실제 화면 상태를 읽음 (F11로 바꿔도 맞게 나옴). 에디터에서는 고른 값만 기억.
    public static DisplayMode Mode
    {
        get
        {
            if (Application.isEditor) return (DisplayMode)Mathf.Clamp(PlayerPrefs.GetInt(ModeKey, 1), 0, 2);
            switch (Screen.fullScreenMode)
            {
                case FullScreenMode.Windowed: return DisplayMode.Windowed;
                case FullScreenMode.ExclusiveFullScreen: return DisplayMode.Fullscreen;
                default: return DisplayMode.Borderless;
            }
        }
    }

    public static int WindowSizeIndex => Mathf.Clamp(PlayerPrefs.GetInt(SizeKey, 0), 0, WindowSizes.Length - 1);

    // 모니터보다 작은 크기만 고를 수 있음 (1280×720은 항상 가능)
    public static bool SizeAllowed(int index)
    {
        if (index <= 0) return true;
        Vector2Int s = WindowSizes[index];
        return s.x < Display.main.systemWidth && s.y < Display.main.systemHeight;
    }

    public static void SetMode(DisplayMode mode)
    {
        PlayerPrefs.SetInt(ModeKey, (int)mode);
        Apply(mode);
        Changed?.Invoke();
    }

    public static void NextMode() => SetMode((DisplayMode)(((int)Mode + 1) % 3));

    // 다음 창 크기로 (창 모드일 때만 실제로 바뀜)
    public static void NextWindowSize()
    {
        int index = WindowSizeIndex;
        for (int i = 0; i < WindowSizes.Length; i++)
        {
            index = (index + 1) % WindowSizes.Length;
            if (SizeAllowed(index)) break;
        }
        PlayerPrefs.SetInt(SizeKey, index);
        if (Mode == DisplayMode.Windowed) Apply(DisplayMode.Windowed);
        Changed?.Invoke();
    }

    private static void Apply(DisplayMode mode)
    {
        if (Application.isEditor) return; // 에디터 게임 화면은 못 바꿈 (빌드한 실행 파일에서만)
        int w = Display.main.systemWidth, h = Display.main.systemHeight;
        if (mode == DisplayMode.Windowed)
        {
            int index = WindowSizeIndex;
            if (!SizeAllowed(index)) index = 0;
            Vector2Int s = WindowSizes[index];
            // 작은 모니터에서도 창 테두리와 작업 표시줄 자리를 남김
            Screen.SetResolution(Mathf.Min(s.x, Mathf.Max(320, w - 100)), Mathf.Min(s.y, Mathf.Max(180, h - 100)), FullScreenMode.Windowed);
        }
        else
            Screen.SetResolution(w, h, mode == DisplayMode.Fullscreen ? FullScreenMode.ExclusiveFullScreen : FullScreenMode.FullScreenWindow);
    }

    public static string ModeText(DisplayMode mode) =>
        mode == DisplayMode.Windowed ? "창" : mode == DisplayMode.Borderless ? "테두리 없는 창" : "전체 화면";

    public static string WindowSizeText()
    {
        if (!Application.isEditor && Mode == DisplayMode.Windowed) return $"{Screen.width} × {Screen.height}";
        Vector2Int s = WindowSizes[SizeAllowed(WindowSizeIndex) ? WindowSizeIndex : 0];
        return $"{s.x} × {s.y}";
    }
}
