using UnityEngine;

// 화면 흔들림. 쓰는 법: ScreenShake.Add(세기(칸), 시간(초));
//   설정 창의 "화면 흔들림"을 끄면 아무것도 안 합니다. 팀 CameraFollow는 고치지 않아요:
//   카메라가 플레이어를 따라간 "뒤에" 살짝 밀었다가, 다음 프레임에 팀 코드가 다시 제자리로 돌려놓는 방식.
[DefaultExecutionOrder(32000)]
public class ScreenShake : MonoBehaviour
{
    private static ScreenShake instance;
    private float strength, duration, remaining;
    private Vector3 applied, lastSet;
    private Transform lastCam;

    public static void Add(float strength, float seconds)
    {
        if (!GameOptions.ScreenShake || strength <= 0f || seconds <= 0f) return;
        if (instance == null) instance = new GameObject("ScreenShake").AddComponent<ScreenShake>();
        // 더 센 흔들림이 진행 중이면 그대로 둠
        if (instance.remaining > 0f && instance.strength * (instance.remaining / instance.duration) > strength) return;
        instance.strength = strength;
        instance.duration = instance.remaining = seconds;
    }

    private void LateUpdate()
    {
        Camera cam = GameCamera.Get();
        if (cam == null) return;
        Transform t = cam.transform;
        // 아무도 카메라를 다시 놓지 않았으면(따라가는 코드가 없는 씬) 지난번에 민 만큼 되돌림
        if (t == lastCam && applied != Vector3.zero && t.position == lastSet) t.position -= applied;
        applied = Vector3.zero;
        lastCam = t;
        if (remaining <= 0f) return;
        if (Time.timeScale <= 0f) return; // 일시정지 중에는 멈춤
        remaining -= Time.deltaTime;
        if (remaining <= 0f || !GameOptions.ScreenShake) { remaining = 0f; return; }
        Vector2 o = Random.insideUnitCircle * strength * (remaining / duration);
        applied = new Vector3(o.x, o.y, 0f);
        t.position += applied;
        lastSet = t.position;
    }
}
