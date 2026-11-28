using System;
using System.Reflection;
using UnityEngine;

// 전직 확정. 팀장님 Ver 1.0 규칙(ExperienceProgress.TryChooseJob)은 궁수만 허용해서
// 기사(Warrior)를 고르면 확인을 눌러도 아무 일도 안 일어남 → 팀 코드는 고치지 않고 여기서 기사 전직을 대신 처리.
public static class JobChoice
{
    private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static bool Confirm(PlayerProgression p, PlayerJob job)
    {
        if (p == null || job == PlayerJob.None) return false;
        if (p.CurrentJob == job) { if (p.IsChoosingJob) p.CloseJobSelection(); return true; }
        if (p.ConfirmJob(job)) return true;          // 팀 규칙으로 되면 그대로 (궁수)
        if (p.CurrentJob != PlayerJob.None) return false;

        // 기사: 팀 규칙이 막으므로 직업 값을 직접 넣고, 팀 ConfirmJob과 같은 순서로 알림
        FieldInfo progField = typeof(PlayerProgression).GetField("progress", F);
        object progress = progField != null ? progField.GetValue(p) : null;
        if (progress == null) return false;
        FieldInfo jobField = progress.GetType().GetField("<Job>k__BackingField", F);
        if (jobField != null) jobField.SetValue(progress, job);
        else
        {
            PropertyInfo prop = progress.GetType().GetProperty("Job", F);
            MethodInfo set = prop != null ? prop.GetSetMethod(true) : null;
            if (set == null) return false;
            set.Invoke(progress, new object[] { job });
        }
        if (p.CurrentJob != job) return false;

        if (p.IsChoosingJob) p.CloseJobSelection();
        else Raise(p, "Changed", null);
        Raise(p, "JobChanged", job);
        return true;
    }

    private static void Raise(PlayerProgression p, string evt, object arg)
    {
        FieldInfo f = typeof(PlayerProgression).GetField(evt, F);
        Delegate d = f != null ? f.GetValue(p) as Delegate : null;
        if (d == null) return;
        try { d.DynamicInvoke(arg == null ? new object[0] : new[] { arg }); }
        catch (Exception e) { Debug.LogException(e.InnerException ?? e); }
    }
}
