using UnityEngine;
using UnityEngine.SceneManagement;

// 장신구 "신전의 부적" — 보스를 잡을 때만 떨어짐
//   1차 보스(오크 족장) → 에픽   : 내 직업 신전이 나올 확률 50%
//   2차 보스(뿌리 포식자) → 레전드 : 내 직업 신전이 나올 확률 90%
//   장신구가 없으면 25%. 더 좋은 걸 주우면 자동으로 바꿔 낌.
// 신전은 정해진 시간(3차 5분 / 4차 10분)부터 1분마다 하나씩 나타나고,
// 내 직업 신전이 아니면 40초 뒤 사라짐 → 1분 뒤 다시 뽑음 (ShrineSystem)
public static class Accessory
{
    public const int None = -1;
    public static int Grade { get; private set; } = None; // ItemGrade 값 (2 = 에픽, 3 = 레전드)

    public static float ShrineChance => Grade >= (int)ItemGrade.Legend ? 0.9f : Grade >= (int)ItemGrade.Epic ? 0.5f : 0.25f;
    public static string Name(int grade) => (grade >= 0 && grade < ItemInfo.GradeNames.Length ? ItemInfo.GradeNames[grade] + " " : "") + "신전의 부적";
    public static string Summary => Grade == None
        ? "장신구 없음 · 내 직업 신전 확률 25%"
        : Name(Grade) + " · 내 직업 신전 확률 " + Mathf.RoundToInt(ShrineChance * 100f) + "%";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        BossController.AnyDied -= OnBossDied;
        BossController.AnyDied += OnBossDied;
        SceneManager.sceneLoaded -= OnScene;
        SceneManager.sceneLoaded += OnScene;
    }

    private static void OnScene(Scene s, LoadSceneMode m) { Grade = None; } // 새 판 (이어하기는 저장에서 다시 넣음)

    public static void Restore(int grade) { Grade = Mathf.Clamp(grade, None, (int)ItemGrade.Legend); }

    private static void OnBossDied(BossController boss)
    {
        if (boss == null) return;
        int grade = boss.TierIndex == 0 ? (int)ItemGrade.Epic : boss.TierIndex == 1 ? (int)ItemGrade.Legend : None;
        if (grade == None) return; // 마지막 보스는 클리어
        AccessoryPickup.Drop(boss.transform.position, grade);
    }

    public static void Give(int grade)
    {
        if (grade <= Grade)
        {
            InventoryUI.ShowToast(Name(grade) + " — 이미 더 좋은 장신구를 끼고 있어요", ItemInfo.GradeColor((ItemGrade)Mathf.Max(0, grade)));
            return;
        }
        Grade = grade;
        InventoryUI.ShowToast(Name(grade) + " 장착!  내 직업 신전 확률 " + Mathf.RoundToInt(ShrineChance * 100f) + "%", ItemInfo.GradeColor((ItemGrade)grade));
        SaveSystem.SaveNow();
    }

    // 부적 그림 (둥근 메달 + 가운데 보석, 등급 색)
    public static Sprite Icon(int grade)
    {
        // 그림이 있으면 사용: Resources/Items/accessory_{epic|legend}.png
        if (grade >= 0 && grade < ItemInfo.GradeKeys.Length)
        {
            Sprite art = Resources.Load<Sprite>("Items/accessory_" + ItemInfo.GradeKeys[grade]);
            if (art != null) return art;
        }
        const int n = 32;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        Color gem = ItemInfo.GradeColor((ItemGrade)Mathf.Clamp(grade, 0, 3));
        Color gold = new Color(0.95f, 0.78f, 0.3f), dark = new Color(0.15f, 0.1f, 0.08f);
        var px = new Color[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x - 15.5f, dy = y - 13.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                Color c = Color.clear;
                if (r <= 11f) c = dark;
                if (r <= 10f) c = gold;
                if (r <= 6.5f) c = dark;
                if (r <= 5.5f) c = Color.Lerp(gem, Color.white, Mathf.Clamp01((5.5f - r) / 8f + (dy > 0 ? 0.15f : 0f)));
                if (x >= 14 && x <= 17 && y >= 24 && y <= 30) c = (x == 14 || x == 17 || y == 30) ? dark : gold; // 고리
                px[y * n + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 32f);
    }
}

// 보스 자리에 떨어진 부적: 1.2초 뒤 플레이어에게 날아옴 (놓치지 않게)
public class AccessoryPickup : MonoBehaviour
{
    private int grade;
    private float age;
    private SpriteRenderer glow;

    public static void Drop(Vector2 pos, int grade)
    {
        var go = new GameObject("AccessoryPickup");
        go.transform.position = pos;
        go.transform.localScale = Vector3.one * 0.9f;
        AccessoryPickup p = go.AddComponent<AccessoryPickup>();
        p.grade = grade;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Accessory.Icon(grade);
        sr.sortingOrder = 70;
        var g = new GameObject("Glow");
        g.transform.SetParent(go.transform, false);
        g.transform.localScale = Vector3.one * 2.2f;
        p.glow = g.AddComponent<SpriteRenderer>();
        p.glow.sprite = SkillUtil.RingSprite();
        Color c = ItemInfo.GradeColor((ItemGrade)grade); c.a = 0.6f;
        p.glow.color = c;
        p.glow.sortingOrder = 69;
        InventoryUI.ShowToast("보스가 " + Accessory.Name(grade) + "을(를) 떨어뜨렸어요!", ItemInfo.GradeColor((ItemGrade)grade));
    }

    private void Update()
    {
        age += Time.deltaTime;
        PlayerHealth player = BossUtil.Player();
        if (glow != null) glow.transform.localScale = Vector3.one * (2.2f + 0.3f * Mathf.Sin(age * 5f));
        if (player == null) return;
        Vector2 to = player.transform.position - transform.position;
        if (age > 1.2f) transform.position += (Vector3)(to.normalized * Mathf.Min(to.magnitude, (6f + age * 4f) * deltaTimeFix));
        if (to.magnitude <= 0.9f)
        {
            Accessory.Give(grade);
            Destroy(gameObject);
        }
    }

    private static float deltaTimeFix => Time.deltaTime;
}
