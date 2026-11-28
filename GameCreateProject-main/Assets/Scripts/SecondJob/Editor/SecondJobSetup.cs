#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// 메뉴: Tools > Game UI > Setup Archer Skills (Dash + 2nd Job)
// 기존 충전 대쉬를 유지하고 2차 전직과 Z/X/C/회피 사격을 연결합니다.
public static class SecondJobSetup
{
    [MenuItem("Tools/Game UI/Setup Archer Skills (Dash + 2nd Job)")]
    public static void Setup()
    {
        if (EditorApplication.isPlaying)
        {
            SetupNotice.Show("Game UI", "플레이 모드를 끈 상태에서 실행해주세요.");
            return;
        }

        PlayerHealth player = Object.FindAnyObjectByType<PlayerHealth>(FindObjectsInactive.Include);
        if (player == null)
        {
            SetupNotice.Show("Game UI", "씬에서 Player(PlayerHealth)를 찾지 못했습니다.");
            return;
        }
        GameObject go = player.gameObject;
        if (go.GetComponent<PlayerMovement>() == null || go.GetComponentInChildren<PlayerDash>(true) != null)
        {
            SetupNotice.Show("2차 궁수 설정", "PlayerMovement가 필요합니다. 기존 PlayerDash가 붙어 있다면 해당 컴포넌트만 제거한 뒤 다시 실행해주세요. Shift는 PlayerMovement만 담당합니다.");
            return;
        }

        // 1차 궁수 Z = 관통 화살. 씬에서 빠져 있으면(팀장님 Ver 0.9 씬) 다시 붙이고 예전 값으로 맞춥니다.
        PiercingProjectileSkill piercing = go.GetComponentInChildren<PiercingProjectileSkill>(true);
        if (piercing == null) piercing = RestorePiercing(go);
        Sprite arrow = null;
        Object enemyContainer = null;
        if (piercing != null)
        {
            SerializedObject p = new SerializedObject(piercing);
            Component prefab = p.FindProperty("projectilePrefab")?.objectReferenceValue as Component;
            SpriteRenderer sr = prefab != null ? prefab.GetComponentInChildren<SpriteRenderer>(true) : null;
            arrow = sr != null ? sr.sprite : null;
            enemyContainer = p.FindProperty("enemyContainer")?.objectReferenceValue;
        }
        // 이미 붙어 있는 2차 스킬의 화살 그림·적 목록이 있으면 그걸 우선 (팀장님 씬 설정 유지)
        ArcherVolleySkill oldVolley = go.GetComponent<ArcherVolleySkill>();
        if (oldVolley != null)
        {
            SerializedObject v = new SerializedObject(oldVolley);
            if (v.FindProperty("arrowSprite").objectReferenceValue is Sprite vs) arrow = vs;
            if (v.FindProperty("enemyContainer").objectReferenceValue != null) enemyContainer = v.FindProperty("enemyContainer").objectReferenceValue;
        }

        EvasiveShotSkill evasion = Ensure<EvasiveShotSkill>(go);
        SerializedObject evasionObject = new SerializedObject(evasion);
        if (evasionObject.FindProperty("arrowSprite").objectReferenceValue == null)
            evasionObject.FindProperty("arrowSprite").objectReferenceValue = arrow;
        if (evasionObject.FindProperty("enemyContainer").objectReferenceValue == null)
            evasionObject.FindProperty("enemyContainer").objectReferenceValue = enemyContainer;
        evasionObject.ApplyModifiedProperties();
        Configure(Ensure<ArcherVolleySkill>(go), KeyCode.Z, 6f, arrow, enemyContainer);
        Configure(Ensure<ArrowRainSkill>(go), KeyCode.X, 8f, arrow, enemyContainer);
        Configure(Ensure<CrystalArrowSkill>(go), KeyCode.C, 20f, arrow, enemyContainer);

        // 2차 전직 목록 연결
        SecondJobSystem system = Ensure<SecondJobSystem>(go);
        SerializedObject so = new SerializedObject(system);
        so.FindProperty("requiredLevel").intValue = 30;
        so.FindProperty("requiredFirstJob").intValue = (int)PlayerJob.Archer;
        SerializedProperty disable = so.FindProperty("disableOnAdvance");
        disable.arraySize = piercing != null ? 1 : 0;
        if (piercing != null)
            disable.GetArrayElementAtIndex(0).objectReferenceValue = piercing;

        SerializedProperty jobs = so.FindProperty("jobs");
        if (jobs.arraySize == 0)
            jobs.arraySize = 1;
        SerializedProperty first = jobs.GetArrayElementAtIndex(0);
        first.FindPropertyRelative("displayName").stringValue = "2차 궁수";
        first.FindPropertyRelative("description").stringValue = "부채꼴 연사 · 화살비\n가시 덩굴 화살 · 회피 사격";
        SerializedProperty enable = first.FindPropertyRelative("enableSkills");
        MonoBehaviour[] skills =
        {
            go.GetComponent<ArcherVolleySkill>(), go.GetComponent<ArrowRainSkill>(), go.GetComponent<CrystalArrowSkill>(), evasion
        };
        enable.arraySize = skills.Length;
        for (int i = 0; i < skills.Length; i++)
            enable.GetArrayElementAtIndex(i).objectReferenceValue = skills[i];
        so.ApplyModifiedProperties();
        foreach (MonoBehaviour skill in skills)
        {
            Undo.RecordObject(skill, "2차 스킬 전직 전 비활성화");
            skill.enabled = false;
            EditorUtility.SetDirty(skill);
        }
        // 기존 HUD는 같은 키의 활성 스킬로 자동 전환합니다. Shift 충전 어댑터는 유지합니다.
        Ensure<StackDashUIAdapter>(go);

        EditorSceneManager.MarkSceneDirty(go.scene);
        EditorSceneManager.SaveScene(go.scene); // 바로 저장 (저장 안 하고 다른 씬을 열면 사라지므로)
        Selection.activeGameObject = go;
        Debug.Log("[SecondJobSetup] 30레벨 2차 궁수와 Z/X/C/회피 사격을 연결하고 씬을 저장했습니다. 기존 충전 대쉬는 유지됩니다."
            + (arrow == null ? " (화살 이미지를 못 찾아 임시 화살 모양 사용)" : ""), go);
        SetupNotice.Show("Game UI", "2차 전직을 설정하고 씬을 저장했어요.\n(2차: 궁수 1차 전직 후 Lv30)");
    }

    // 관통 화살(1차 Z)을 Player에 다시 붙임: 연결은 궁수 기본 공격(AutoProjectileAttack)에서 가져오고, 숫자는 예전 씬 값
    private const string PiercingPrefabGuid = "1c6ce91d606990c40a5cdb23bb239342"; // Perfeb/MovingBullet.prefab
    private const string BowSoundGuid = "0bb18ccd0ed5f0f459150f0690654387";       // Audio/활 공격음.wav
    private static PiercingProjectileSkill RestorePiercing(GameObject go)
    {
        AutoProjectileAttack auto = go.GetComponentInChildren<AutoProjectileAttack>(true);
        if (auto == null) return null;
        PiercingProjectileSkill piercing = Undo.AddComponent<PiercingProjectileSkill>(auto.gameObject);
        SerializedObject from = new SerializedObject(auto), to = new SerializedObject(piercing);
        to.FindProperty("enemyContainer").objectReferenceValue = from.FindProperty("enemyContainer").objectReferenceValue;
        to.FindProperty("gameCamera").objectReferenceValue = from.FindProperty("gameCamera").objectReferenceValue;
        to.FindProperty("obstacleLayers").intValue = from.FindProperty("obstacleLayers").intValue;
        Object prefab = AssetDatabase.LoadAssetAtPath<MovingProjectile>(AssetDatabase.GUIDToAssetPath(PiercingPrefabGuid));
        to.FindProperty("projectilePrefab").objectReferenceValue = prefab != null ? prefab : from.FindProperty("projectilePrefab").objectReferenceValue;
        to.FindProperty("cooldown").floatValue = 5f;
        to.FindProperty("attackRange").floatValue = 8f;
        to.FindProperty("damage").intValue = 10;
        to.FindProperty("projectileSpeed").floatValue = 12f;
        to.FindProperty("projectileRadius").floatValue = 0.06f;
        to.FindProperty("skillKey").intValue = (int)KeyCode.Z;
        to.FindProperty("showCooldown").boolValue = false;
        AudioClip sound = AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(BowSoundGuid));
        if (sound != null)
        {
            to.FindProperty("shotSound").objectReferenceValue = sound;
            to.FindProperty("shotVolume").floatValue = 0.05f;
        }
        to.ApplyModifiedProperties();
        piercing.enabled = false; // 1차 궁수가 되면 SecondJobSystem이 켬
        Debug.Log("[SecondJobSetup] 1차 궁수 Z(관통 화살)를 다시 붙였어요.", piercing);
        return piercing;
    }

    private static T Ensure<T>(GameObject go) where T : Component
    {
        T existing = go.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(go);
    }

    private static void Configure(ArcherSkillBase skill, KeyCode key, float cooldown, Sprite arrow, Object enemyContainer)
    {
        SerializedObject so = new SerializedObject(skill);
        so.FindProperty("key").intValue = (int)key;
        so.FindProperty("cooldown").floatValue = cooldown;
        if (arrow != null && so.FindProperty("arrowSprite").objectReferenceValue == null)
            so.FindProperty("arrowSprite").objectReferenceValue = arrow;
        if (enemyContainer != null && so.FindProperty("enemyContainer").objectReferenceValue == null)
            so.FindProperty("enemyContainer").objectReferenceValue = enemyContainer;
        so.ApplyModifiedProperties();
    }
}
#endif
