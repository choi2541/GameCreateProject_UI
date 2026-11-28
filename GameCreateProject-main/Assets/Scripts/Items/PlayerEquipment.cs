using System;
using System.Collections.Generic;
using UnityEngine;

// 장비 (방어구 4부위 + 무기 1칸). Player에 자동으로 붙음.
//   - 같은 부위(무기는 같은 종류)·같은 등급이 3개 모이면 자동으로 한 단계 위 1개로 합성
//     에픽·레전드 방어구는 세트가 무작위로 붙음 (에픽: 사냥꾼·수확·철벽 / 레전드: 피의 서약·질풍·수호)
//   - 얻으면 자동 장착 (가장 높은 등급). 가방에서 눌러 다른 걸로 바꿔 입을 수 있음
//   - 방어력 = 입은 방어구의 합 (부위당 최대 25 → 전부 레전드면 100). 무기 = 공격 속도
[DisallowMultipleComponent]
public class PlayerEquipment : MonoBehaviour
{
    public static PlayerEquipment Instance { get; private set; }

    [Tooltip("등급별 방어력 (일반, 레어, 에픽, 레전드)")]
    [SerializeField] private int[] defenseByGrade = { 4, 9, 16, 25 };
    [Tooltip("같은 부위·같은 등급이 이만큼 모이면 한 단계 위로 합성")]
    [SerializeField, Min(2)] private int mergeCount = 3;
    [Tooltip("무기가 내 3차 직업과 맞을 때 기본 공격 피해 +% / 공통 무기 +%")]
    [SerializeField, Min(0f)] private float matchDamagePercent = 10f, commonDamagePercent = 5f;

    private readonly Dictionary<ItemKey, int> owned = new Dictionary<ItemKey, int>();
    private readonly ItemKey?[] chosenArmor = new ItemKey?[ItemInfo.SlotCount];
    private ItemKey? chosenWeapon;

    public event Action Changed;
    public event Action<string, Color> Announced; // 화면 알림 (글, 색)

    public int MergeCount => mergeCount;

    public static PlayerEquipment Ensure()
    {
        if (Instance != null) return Instance;
        PlayerHealth player = GameSession.Instance != null ? GameSession.Instance.Player : null;
        if (player == null) player = FindAnyObjectByType<PlayerHealth>();
        if (player == null) return null;
        PlayerEquipment found = player.GetComponent<PlayerEquipment>();
        if (found == null) found = player.gameObject.AddComponent<PlayerEquipment>();
        if (player.GetComponent<ArmorDrops>() == null) player.gameObject.AddComponent<ArmorDrops>();
        if (player.GetComponent<GearEffects>() == null) player.gameObject.AddComponent<GearEffects>();
        return found;
    }

    private void Awake() { Instance = this; }

    private void Start()
    {
        PlayerProgression p = PlayerProgression.Instance;
        if (p != null) p.JobChanged += OnJobChanged;
        Apply();
    }

    private void OnDestroy()
    {
        PlayerProgression p = PlayerProgression.Instance;
        if (p != null) p.JobChanged -= OnJobChanged;
        if (Instance == this) Instance = null;
    }

    private void OnJobChanged(PlayerJob job) => Apply(); // 직업이 바뀌면 쓸 수 있는 무기가 바뀜

    // ───────── 조회 ─────────

    public int Count(ItemKey key) => owned.TryGetValue(key, out int n) ? n : 0;

    public static PlayerJob Job => PlayerProgression.Instance != null ? PlayerProgression.Instance.CurrentJob : PlayerJob.None;

    // 지금 내 3차 직업과 맞는 무기 종류 (없으면 null)
    public static WeaponType? MatchingWeapon
    {
        get
        {
            JobTierSystem tier = JobTierSystem.Instance;
            if (Job == PlayerJob.Archer && tier != null && tier.Tier >= 3)
                return tier.Branch == ArcherBranch.Shadow ? WeaponType.ShadowBow : WeaponType.StormBow;
            KnightJobSystem k = KnightJobSystem.Instance; // 기사 3차: 마검사 = 정령검, 버서커 = 피의 대검
            if (Job != PlayerJob.Archer && k != null && k.Tier >= 3)
                return k.Branch == KnightBranch.Spellblade ? WeaponType.SpiritSword : WeaponType.BloodSword;
            return null;
        }
    }

    public ItemKey? EquippedArmor(ArmorSlot slot)
    {
        int s = (int)slot;
        if (chosenArmor[s].HasValue && Count(chosenArmor[s].Value) > 0) return chosenArmor[s];
        ItemKey? best = null;
        int bestScore = int.MinValue;
        foreach (var pair in owned)
        {
            ItemKey k = pair.Key;
            if (pair.Value <= 0 || !k.IsArmor || k.slot != s) continue;
            // 높은 등급 우선, 같은 등급이면 다른 부위와 세트가 맞는 쪽
            int score = (int)k.grade * 100 + (k.set != GearSet.None ? SetCountExcept(k.set, slot) * 10 : 0) - (int)k.set;
            if (score > bestScore) { bestScore = score; best = k; }
        }
        return best;
    }

    public ItemKey? EquippedWeapon
    {
        get
        {
            PlayerJob job = Job;
            if (chosenWeapon.HasValue && Count(chosenWeapon.Value) > 0 && ItemInfo.CanUse(chosenWeapon.Value.WeaponType, job))
                return chosenWeapon;
            WeaponType? match = MatchingWeapon;
            ItemKey? best = null;
            int bestScore = int.MinValue;
            foreach (var pair in owned)
            {
                ItemKey k = pair.Key;
                if (pair.Value <= 0 || k.IsArmor || !ItemInfo.CanUse(k.WeaponType, job)) continue;
                int score = (int)k.grade * 100 + (match.HasValue && k.WeaponType == match.Value ? 20 : 0)
                    + (k.WeaponType == WeaponType.Common ? 10 : 0) - k.slot;
                if (score > bestScore) { bestScore = score; best = k; }
            }
            return best;
        }
    }

    public bool IsEquipped(ItemKey key)
    {
        if (key.IsArmor) { ItemKey? e = EquippedArmor(key.ArmorSlot); return e.HasValue && e.Value.Equals(key); }
        ItemKey? w = EquippedWeapon;
        return w.HasValue && w.Value.Equals(key);
    }

    // 가방에 남아 있는 개수 (입고 있는 1개는 뺌)
    public int InBag(ItemKey key) => Count(key) - (IsEquipped(key) ? 1 : 0);

    // 가방 목록: 높은 등급 먼저, 방어구 → 무기
    public List<(ItemKey key, int count)> BagItems()
    {
        var list = new List<(ItemKey, int)>();
        foreach (var pair in owned)
        {
            int n = InBag(pair.Key);
            if (n > 0) list.Add((pair.Key, n));
        }
        list.Sort((a, b) =>
        {
            int c = b.Item1.grade.CompareTo(a.Item1.grade);
            if (c != 0) return c;
            c = a.Item1.kind.CompareTo(b.Item1.kind);
            if (c != 0) return c;
            c = a.Item1.slot.CompareTo(b.Item1.slot);
            return c != 0 ? c : a.Item1.set.CompareTo(b.Item1.set);
        });
        return list;
    }

    public int DefenseOf(ItemGrade grade)
    {
        int g = (int)grade;
        return defenseByGrade != null && g < defenseByGrade.Length ? Mathf.Max(0, defenseByGrade[g]) : 0;
    }

    public int ArmorDefense
    {
        get
        {
            int total = 0;
            for (int s = 0; s < ItemInfo.SlotCount; s++)
            {
                ItemKey? k = EquippedArmor((ArmorSlot)s);
                if (k.HasValue) total += DefenseOf(k.Value.grade);
            }
            return total;
        }
    }

    // 입고 있는 같은 세트 개수
    public int SetCount(GearSet set) => SetCountExcept(set, null);

    private int SetCountExcept(GearSet set, ArmorSlot? except)
    {
        if (set == GearSet.None) return 0;
        int n = 0;
        for (int s = 0; s < ItemInfo.SlotCount; s++)
        {
            if (except.HasValue && (int)except.Value == s) continue;
            int slot = s;
            ItemKey? k = chosenArmor[slot].HasValue && Count(chosenArmor[slot].Value) > 0 ? chosenArmor[slot] : null;
            if (!k.HasValue && except.HasValue) k = BestArmorNoSet((ArmorSlot)s);
            else if (!k.HasValue) k = EquippedArmor((ArmorSlot)s);
            if (k.HasValue && k.Value.set == set) n++;
        }
        return n;
    }

    private ItemKey? BestArmorNoSet(ArmorSlot slot)
    {
        ItemKey? best = null;
        foreach (var pair in owned)
            if (pair.Value > 0 && pair.Key.IsArmor && pair.Key.slot == (int)slot && (!best.HasValue || pair.Key.grade > best.Value.grade))
                best = pair.Key;
        return best;
    }

    // 이 부위에 이 세트를 입고 있는지 (세트 효과 계산용)
    public bool Wears(GearSet set, ArmorSlot slot)
    {
        ItemKey? k = EquippedArmor(slot);
        return k.HasValue && k.Value.set == set;
    }

    public float WeaponAttackSpeed
    {
        get
        {
            ItemKey? w = EquippedWeapon;
            return w.HasValue ? ItemInfo.WeaponSpeedByGrade[(int)w.Value.grade] : 0f;
        }
    }

    public float WeaponDamagePercent
    {
        get
        {
            ItemKey? w = EquippedWeapon;
            if (!w.HasValue) return 0f;
            if (w.Value.WeaponType == WeaponType.Common) return commonDamagePercent;
            WeaponType? match = MatchingWeapon;
            return match.HasValue && match.Value == w.Value.WeaponType ? matchDamagePercent : 0f;
        }
    }

    public float MatchDamagePercent => matchDamagePercent;
    public float CommonDamagePercent => commonDamagePercent;

    // ───────── 얻기 · 합성 · 장착 ─────────

    public void Add(ItemKey key, bool announce = true, bool popFx = true)
    {
        if (key.IsArmor && key.grade >= ItemGrade.Epic && key.set == GearSet.None) key.set = ItemInfo.RandomSet(key.grade);
        if (!key.IsArmor || key.grade < ItemGrade.Epic) key.set = GearSet.None;

        int before = WearingGrade(key);
        owned[key] = Count(key) + 1;
        if (announce) Announced?.Invoke(ItemInfo.Name(key) + " 획득", ItemInfo.GradeColor(key.grade));
        if (announce && popFx) ItemGetFx.Show(key); // 얻은 장비 그림이 튀어나와 캐릭터에게 날아옴

        MergeAll(key.kind, key.slot);

        // 더 좋은 게 생기면 다시 자동(가장 높은 등급)으로
        if (key.IsArmor)
        {
            ItemKey? c = chosenArmor[key.slot];
            if (c.HasValue && (Count(c.Value) <= 0 || HighestGrade(key.kind, key.slot) > before)) chosenArmor[key.slot] = null;
        }
        else if (chosenWeapon.HasValue && (Count(chosenWeapon.Value) <= 0 || HighestGrade(key.kind, key.slot) > before))
            chosenWeapon = null;
        Apply();
    }

    private int WearingGrade(ItemKey key)
    {
        ItemKey? e = key.IsArmor ? EquippedArmor(key.ArmorSlot) : EquippedWeapon;
        return e.HasValue ? (int)e.Value.grade : -1;
    }

    private int HighestGrade(ItemKind kind, int slot)
    {
        int best = -1;
        foreach (var pair in owned)
            if (pair.Value > 0 && pair.Key.kind == kind && pair.Key.slot == slot) best = Mathf.Max(best, (int)pair.Key.grade);
        return best;
    }

    // 같은 부위(무기는 같은 종류)·같은 등급이 mergeCount개 모이면 위 등급 1개로 (세트는 상관없음)
    private void MergeAll(ItemKind kind, int slot)
    {
        for (int g = 0; g < ItemInfo.GradeCount - 1; g++)
        {
            var grade = (ItemGrade)g;
            while (Total(kind, slot, grade) >= mergeCount)
            {
                Consume(kind, slot, grade, mergeCount);
                ItemGrade up = grade + 1;
                ItemKey made = kind == ItemKind.Armor
                    ? ItemKey.Armor((ArmorSlot)slot, up, ItemInfo.RandomSet(up))
                    : ItemKey.Weapon((WeaponType)slot, up);
                owned[made] = Count(made) + 1;
                Announced?.Invoke("합성!  " + ItemInfo.Name(made), ItemInfo.GradeColor(up));
            }
        }
    }

    public int Total(ItemKind kind, int slot, ItemGrade grade)
    {
        int n = 0;
        foreach (var pair in owned)
            if (pair.Key.kind == kind && pair.Key.slot == slot && pair.Key.grade == grade) n += pair.Value;
        return n;
    }

    // 입고 있지 않은 것부터, 많이 가진 것부터 씀
    private void Consume(ItemKind kind, int slot, ItemGrade grade, int amount)
    {
        var keys = new List<ItemKey>();
        foreach (var pair in owned)
            if (pair.Value > 0 && pair.Key.kind == kind && pair.Key.slot == slot && pair.Key.grade == grade) keys.Add(pair.Key);
        keys.Sort((a, b) =>
        {
            int ea = IsEquipped(a) ? 1 : 0, eb = IsEquipped(b) ? 1 : 0;
            return ea != eb ? ea.CompareTo(eb) : Count(b).CompareTo(Count(a));
        });
        foreach (ItemKey k in keys)
        {
            while (amount > 0 && Count(k) > 0)
            {
                owned[k] = Count(k) - 1;
                amount--;
            }
            if (Count(k) <= 0) owned.Remove(k);
            if (amount <= 0) break;
        }
    }

    // 가방에서 골라 입기 (입고 있던 건 가방으로)
    public void Equip(ItemKey key)
    {
        if (Count(key) <= 0) return;
        if (key.IsArmor) chosenArmor[key.slot] = key;
        else
        {
            if (!ItemInfo.CanUse(key.WeaponType, Job))
            {
                Announced?.Invoke("지금 직업은 " + ItemInfo.WeaponName(key.slot) + "을(를) 못 써요", new Color(1f, 0.5f, 0.45f));
                return;
            }
            chosenWeapon = key;
        }
        Announced?.Invoke(ItemInfo.Name(key) + " 장착", ItemInfo.GradeColor(key.grade));
        Apply();
    }

    public void AddRandomArmor(ItemGrade grade) => Add(RollArmor(grade));

    // 무작위 장비 하나 정하기만 (바닥에 떨어뜨릴 때)
    public static ItemKey RollArmor(ItemGrade grade) =>
        ItemKey.Armor((ArmorSlot)UnityEngine.Random.Range(0, ItemInfo.SlotCount), grade, ItemInfo.RandomSet(grade));

    public static ItemKey RollWeapon(ItemGrade grade)
    {
        var usable = new List<WeaponType>();
        for (int i = 0; i < ItemInfo.WeaponCount; i++)
            if (ItemInfo.CanUse((WeaponType)i, Job)) usable.Add((WeaponType)i);
        if (usable.Count == 0) usable.Add(WeaponType.Common);
        return ItemKey.Weapon(usable[UnityEngine.Random.Range(0, usable.Count)], grade);
    }

    // 지금 직업이 쓸 수 있는 무기 중 무작위
    public void AddRandomWeapon(ItemGrade grade)
    {
        var usable = new List<WeaponType>();
        for (int i = 0; i < ItemInfo.WeaponCount; i++)
            if (ItemInfo.CanUse((WeaponType)i, Job)) usable.Add((WeaponType)i);
        Add(ItemKey.Weapon(usable[UnityEngine.Random.Range(0, usable.Count)], grade));
    }

    public void AddRandom() => AddRandomArmor(ArmorDrops.RollGrade(75f, 20f, 4.5f, 0.5f));

    public void Clear()
    {
        owned.Clear();
        for (int i = 0; i < chosenArmor.Length; i++) chosenArmor[i] = null;
        chosenWeapon = null;
        Apply();
    }

    private void Apply()
    {
        PlayerDefense defense = PlayerDefense.Ensure();
        if (defense != null) defense.SetBonus("armor", ArmorDefense);
        Changed?.Invoke();
    }

    // ───────── 저장 / 불러오기 ─────────

    [Serializable]
    public class SavedItem { public int kind, slot, grade, set, count; }

    [Serializable]
    public class SavedEquipment
    {
        public List<SavedItem> items = new List<SavedItem>();
        public List<SavedItem> chosen = new List<SavedItem>(); // count 칸 = 몇 번째 칸 (방어구 0~3, 무기 4)
    }

    public SavedEquipment Save()
    {
        var data = new SavedEquipment();
        foreach (var pair in owned)
            if (pair.Value > 0) data.items.Add(ToSaved(pair.Key, pair.Value));
        for (int s = 0; s < chosenArmor.Length; s++)
            if (chosenArmor[s].HasValue) data.chosen.Add(ToSaved(chosenArmor[s].Value, s));
        if (chosenWeapon.HasValue) data.chosen.Add(ToSaved(chosenWeapon.Value, 4));
        return data;
    }

    public void Load(SavedEquipment data)
    {
        owned.Clear();
        for (int i = 0; i < chosenArmor.Length; i++) chosenArmor[i] = null;
        chosenWeapon = null;
        if (data != null)
        {
            foreach (SavedItem s in data.items)
                if (s != null && s.count > 0) owned[FromSaved(s)] = s.count;
            foreach (SavedItem s in data.chosen)
            {
                if (s == null) continue;
                if (s.count >= 0 && s.count < chosenArmor.Length) chosenArmor[s.count] = FromSaved(s);
                else if (s.count == 4) chosenWeapon = FromSaved(s);
            }
        }
        Apply();
    }

    private static SavedItem ToSaved(ItemKey k, int count) =>
        new SavedItem { kind = (int)k.kind, slot = k.slot, grade = (int)k.grade, set = (int)k.set, count = count };

    private static ItemKey FromSaved(SavedItem s) =>
        new ItemKey { kind = (ItemKind)s.kind, slot = s.slot, grade = (ItemGrade)s.grade, set = (GearSet)s.set };
}
