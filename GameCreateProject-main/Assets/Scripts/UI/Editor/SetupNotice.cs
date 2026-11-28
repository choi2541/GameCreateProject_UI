#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

// 설정 메뉴들의 안내 창. "합본 설정 한 번에"가 여러 설정을 이어서 돌릴 때는 창을 띄우지 않고 기록만 남깁니다.
public static class SetupNotice
{
    public static bool Quiet;
    public static readonly System.Collections.Generic.List<string> Log = new System.Collections.Generic.List<string>();

    public static void Show(string title, string message)
    {
        if (Quiet) { Log.Add(message.Replace("\n", " ")); Debug.Log($"[{title}] {message.Replace("\n", " ")}"); return; }
        EditorUtility.DisplayDialog(title, message, "확인");
    }
}
#endif
