using System.Collections.Generic;
using UnityEngine;

// 1차 궁수 스킬 표시. SecondJobSystem이 "1차 궁수일 때만 켜고, 2차가 되면 끔".
public interface IFirstJobSkill { }

// 1차 궁수 스킬(X 부채꼴 연사, C 단검 투척)을 플레이어에 붙여 줍니다. 이미 있으면 그대로 둠.
public static class FirstJobSkills
{
    public static void Ensure(GameObject player)
    {
        if (player == null) return;
        ArcherSkillBase like = player.GetComponentInChildren<ArcherVolleySkill>(true);
        if (like == null) like = player.GetComponentInChildren<ArcherSkillBase>(true);
        GameObject host = like != null ? like.gameObject : player;

        if (player.GetComponentInChildren<FirstFanShotSkill>(true) == null)
        {
            FirstFanShotSkill fan = host.AddComponent<FirstFanShotSkill>();
            fan.Setup(KeyCode.X, 6f, like, like != null ? like.SkillIcon : null); // 부채꼴 연사 아이콘을 같이 씀
            fan.enabled = false;
        }
        if (player.GetComponentInChildren<BoomerangDaggerSkill>(true) == null)
        {
            BoomerangDaggerSkill dagger = host.AddComponent<BoomerangDaggerSkill>();
            dagger.Setup(KeyCode.C, 7f, like); // 단검 아이콘은 아직 없음
            dagger.enabled = false;
        }
    }

    // 원래 목록(관통 화살 등) + 1차 스킬 전부
    public static MonoBehaviour[] Merge(GameObject player, MonoBehaviour[] current)
    {
        var list = new List<MonoBehaviour>();
        if (current != null)
            foreach (MonoBehaviour m in current)
                if (m != null && !list.Contains(m)) list.Add(m);
        if (player != null)
            foreach (MonoBehaviour m in player.GetComponentsInChildren<MonoBehaviour>(true))
                if (m is IFirstJobSkill && !list.Contains(m)) list.Add(m);
        return list.ToArray();
    }
}
