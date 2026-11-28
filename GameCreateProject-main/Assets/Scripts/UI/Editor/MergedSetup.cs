#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메뉴: Tools > Game UI > ★ 합본 설정 한 번에 (15분 모드)
// 팀장님 Ver 0.9 씬(1차 궁수만 켜진 상태)에 UI팀 기능을 다시 켭니다. 여러 번 눌러도 같은 결과예요.
//   1) 1차 궁수 Z(관통 화살) 복구 + 2차 전직(Lv30, Z·X·C·회피 사격)
//   2) 3차·4차 전직 스킬
//   3) 보스(5·10·15분) + 몹 체력바 + 마지막 보스 처치 시 클리어 화면
//   4) 증강 선택 창 (보스 처치 보상)
//   5) 화살 크기 설정, 미전직 검 이펙트
//   6) 전직 창 테두리·클리어 화면 그림 (HUD 배치는 그대로)
// 스탯 창 · 방어력 · DEV 치트 창은 게임을 실행하면 자동으로 켜집니다.
public static class MergedSetup
{
    [MenuItem("Tools/Game UI/★ 합본 설정 한 번에 (15분 모드)")]
    public static void Run()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("합본 설정", "플레이를 끄고 눌러 주세요.", "확인");
            return;
        }
        PlayerHealth player = Object.FindAnyObjectByType<PlayerHealth>(FindObjectsInactive.Include);
        if (player == null || player.GetComponent<PlayerProgression>() == null)
        {
            EditorUtility.DisplayDialog("합본 설정", "게임 씬(GameCreateProject)을 연 다음 다시 눌러 주세요.\n(씬에서 Player를 못 찾았어요)", "확인");
            return;
        }

        var done = new List<string>();
        var failed = new List<string>();
        SetupNotice.Quiet = true;
        SetupNotice.Log.Clear();
        try
        {
            Step("1차 관통 화살 + 2차 전직", SecondJobSetup.Setup, done, failed);
            Step("3차·4차 전직", JobTierSetup.Setup, done, failed);
            Step("보스 + 몹 체력바 + 클리어 화면", BossSetup.Setup, done, failed);
            Step("증강 선택 창", () => { if (!GameUIBuilder.EnsureAugmentPanel()) Debug.Log("[합본 설정] 증강 창은 이미 있어요."); }, done, failed);
            Step("화살 크기 설정 · 검 이펙트", () =>
            {
                GameObject go = player.gameObject;
                if (go.GetComponent<SkillSettings>() == null) Undo.AddComponent<SkillSettings>(go);
                if (go.GetComponent<NoviceSwordFx>() == null) Undo.AddComponent<NoviceSwordFx>(go);
            }, done, failed);
            Step("전직 창 · 클리어 화면 그림", () =>
            {
                if (PixelUIApply.ApplyExtrasToOpenScene() == 0) throw new System.Exception("HUD를 못 찾았어요");
            }, done, failed);

            // 2차 스킬이 붙어 있는지 마지막 확인
            if (player.GetComponent<SecondJobSystem>() == null) failed.Add("2차 전직(SecondJobSystem)이 안 붙었어요");
            if (player.GetComponentInChildren<PiercingProjectileSkill>(true) == null) failed.Add("1차 Z(관통 화살)를 못 붙였어요");

            EditorSceneManager.MarkSceneDirty(player.gameObject.scene);
            EditorSceneManager.SaveOpenScenes();
        }
        finally { SetupNotice.Quiet = false; }

        string msg = "켠 것:\n  · " + string.Join("\n  · ", done)
                   + (failed.Count > 0 ? "\n\n안 된 것 (Console 창 확인):\n  · " + string.Join("\n  · ", failed) : "")
                   + "\n\n씬을 저장했어요. 이제 플레이를 눌러 확인해 주세요.\n(전직: 1차 Lv2 → 2차 Lv30 → 3차 Lv70 → 4차 Lv120 / 보스: 5·10·15분, 마지막 보스를 잡으면 클리어)";
        Debug.Log("[합본 설정] " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("합본 설정", msg, "확인");
        Selection.activeGameObject = player.gameObject;
    }

    private static void Step(string name, System.Action action, List<string> done, List<string> failed)
    {
        try { action(); done.Add(name); }
        catch (System.Exception e)
        {
            failed.Add(name + ": " + e.Message);
            Debug.LogException(e);
        }
    }
}
#endif
