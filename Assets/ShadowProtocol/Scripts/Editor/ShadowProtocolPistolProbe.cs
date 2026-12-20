using System.Linq;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 시험 「경비 권총」(2026-12-17): 경비 앞 9m(사이에 벽 없는 쪽)에 주인공을 세워 들키게 하고 12초 동안
    /// 쏜 수 · 맞힌 수 · 주인공 체력 · 겨누는 사진(Captures/pistol/)을 기록한다. 판정: 그 경비가 1발 이상 쏨, 옆 사진 화면 안에 손에 든 총, 권총집 비움. 체력 0이면 주의.
    /// </summary>
    public static class ShadowProtocolPistolProbe
    {
        static int stage; static double t0; static float g0; static readonly StringBuilder rep = new StringBuilder();
        public static string Report => rep.ToString();
        static GuardAI target; static float hp0; static int drawShot; static bool shot1, shot2, gunSeen, holsterEmpty; static string gunNote = "";
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "pistol");

        public static void Begin() { stage = 0; drawShot = 0; rep.Clear(); target = null; shot1 = shot2 = gunSeen = holsterEmpty = false; gunNote = ""; GuardPistol.Shots = 0; GuardPistol.Hits = 0; GuardCombat.BatonHits = 0; stow0 = stow1 = false; Directory.CreateDirectory(Dir); }

        static string want = "";
        static void Log(string s) { rep.AppendLine(s); Debug.Log("[PistolProbe] " + s); }

        static void Place(PlayerController pl, Vector3 p, Vector3 face)
        {
            var cc = pl.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
            pl.transform.position = p; face.y = 0f; if (face.sqrMagnitude > 0.01f) pl.transform.rotation = Quaternion.LookRotation(face);
            if (cc) cc.enabled = true;
            // 게임 카메라를 주인공 등 뒤로 바로 맞춘다: 안 하면 따라가며 벽을 지나는 1틱이 생기고, 주인공 시점 사진에 경비가 안 담겼다(검토 10차)
            var tpc = Object.FindFirstObjectByType<ThirdPersonCamera>(); if (tpc != null) tpc.SnapBehindPlayer();
        }

        /// <summary>권총집 · 뽑는 동작 사진: 권총집(왼쪽 허리) 바깥 앞 · 뒤에서. dist를 키우면 몸 전체</summary>
        static Vector3 drawDir;
        static bool stow0, stow1;
        /// <summary>봉을 허리 고리에 꽂는 순간: 오른쪽에서 몸 전체</summary>
        static void StowShot(string file) { var d0 = drawDir; int n0 = drawShot; drawShot = 0; sideSign = -1f; HolsterShot(file, 1.7f, 0.5f); sideSign = 1f; drawShot = n0; drawDir = d0; }
        static float sideSign = 1f;
        static void HolsterShot(string file, float dist, float back, float up = 0.18f)
        {
            var gg = target != null ? target.GetComponent<GuardGear>() : null; var cam = Camera.main;
            if (gg == null || gg.holster == null || cam == null) return;
            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation; var T = target.transform;
            Vector3 c = dist > 1f ? T.position + Vector3.up * 1.15f : gg.holster.transform.position;
            Vector3 p = c + (T.forward * back - T.right).normalized * dist + Vector3.up * up;
            if (dist < 1f)
            {   // 권총집 가까이: 흔들리는 팔에 안 가리는 각도를 고른다(아래팔 · 손 선과 시선의 거리가 가장 먼 곳)
                var an = target.GetComponentInChildren<Animator>(); Transform el = an.GetBoneTransform(HumanBodyBones.LeftLowerArm), hd = an.GetBoneTransform(HumanBodyBones.LeftHand); float best = -1f;
                foreach (float b in new[] { back, back * 1.7f, back * 0.5f, back * 2.6f }) foreach (float u in new[] { up, up + 0.16f, up - 0.14f })
                {
                    Vector3 q = c + (T.forward * b - T.right).normalized * dist + Vector3.up * u; float m = 9f;
                    for (int i = 0; i <= 12; i++) { Vector3 a = Vector3.LerpUnclamped(el.position, hd.position, i / 8f); float k = Mathf.Clamp01(Vector3.Dot(a - q, c - q) / (c - q).sqrMagnitude); m = Mathf.Min(m, Vector3.Distance(a, Vector3.Lerp(q, c, k))); }
                    if (m > 0.16f) m = 0.16f; if (m > best + 0.01f) { best = m; p = q; }
                }
            }
            if (dist > 1f) // 몸 전체: 왼쪽에서 앞뒤로 돌려 가며 벽 · 줄에 안 가리는 곳. 같은 동작은 같은 자리에서
            {
                if (drawShot <= 1)
                    foreach (float b in new[] { back, 0f, -0.3f, 1f, 1.8f, -0.9f })
                    {
                        drawDir = (T.forward * b - T.right * sideSign).normalized; Vector3 q = c + drawDir * dist + Vector3.up * 0.18f;
                        if (!Physics.CheckSphere(q, 0.25f, ~0, QueryTriggerInteraction.Ignore) && !Physics.SphereCast(q, 0.2f, (c - q).normalized, out _, dist - 0.8f, ~0, QueryTriggerInteraction.Ignore)) break;
                    }
                p = c + drawDir * dist + Vector3.up * 0.18f;
            }
            cam.transform.position = p; cam.transform.LookAt(c); target.GetComponent<GuardPistol>()?.LightFor(dist);
            var lg = new GameObject("PistolProbeLight"); var L = lg.AddComponent<Light>(); L.type = LightType.Point; L.range = 6f; L.intensity = dist > 1f ? 450f : 3f; L.shadows = LightShadows.None; lg.transform.position = p + Vector3.up * 0.2f;
            var off = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(x => x.enabled).ToList(); foreach (var cv in off) cv.enabled = false;
            // 코앞 사진은 어두운 배경 때문에 자동 노출이 올라가 옷이 하얗게 탄다 → 사진기처럼 노출을 낮춰 찍는다(게임 조명은 그대로)
            GameObject evGo = null;
            if (dist < 1f)
            {
                evGo = new GameObject("PistolProbeExposure"); var v = evGo.AddComponent<UnityEngine.Rendering.Volume>(); v.isGlobal = true; v.priority = 900f;
                v.profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>(); v.profile.Add<UnityEngine.Rendering.HighDefinition.ColorAdjustments>(true).postExposure.Override(file.StartsWith("aim_hand") ? -1.8f : -1.3f);
            }
            ShadowProtocolNoteShot.Grab(Path.Combine("pistol", file), 2);
            foreach (var cv in off) cv.enabled = true;
            if (evGo != null) Object.DestroyImmediate(evGo);
            Object.Destroy(lg); cam.transform.SetPositionAndRotation(p0, r0);
        }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            var gm = GameManager.Instance; if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); t0 = EditorApplication.timeSinceStartup; return true; }
            var pl = Object.FindAnyObjectByType<PlayerController>(); if (pl == null) return true;
            double t = EditorApplication.timeSinceStartup - t0;
            switch (stage)
            {
                case 0:
                    if (t < 12) return true; // 시작 설명 글이 사라진 뒤(2초에 찍었더니 글 상자가 경비 상체 · 총을 덮었다, 2026-12-18 검토)
                    GuardGear.AttachAll();
                    // Captures/pistol/want.txt에 경비 이름을 적으면 그 경비만 잰다(손 뼈대가 다른 경비를 골라 보려고)
                    want = File.Exists(Path.Combine("Captures", "pistol", "want.txt")) ? File.ReadAllText(Path.Combine("Captures", "pistol", "want.txt")).Trim() : "";
                    // 사이에 벽 없는 9m 자리를 가진 경비를 고른다
                    foreach (var g in GuardAI.All.Where(x => x != null).OrderBy(x => x.name)) // 이름순: 시험마다 같은 경비(검토 11차)
                    {
                        if (g == null || !g.isActiveAndEnabled || g.IsKnockedOut || (want != "" && g.name != want)) continue;
                        for (int a = 0; a < 8 && target == null; a++)
                        {
                            Vector3 dir = Quaternion.Euler(0f, a * 45f, 0f) * g.transform.forward;
                            Vector3 p = g.transform.position + dir * 7f;
                            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.5f, ~0)) continue;
                            if (Physics.SphereCast(g.transform.position + dir * 0.9f + Vector3.up * 1.4f, 0.55f, dir, out _, 8.5f, ~0, QueryTriggerInteraction.Ignore)) continue; // 주인공 뒤 카메라까지 1.1m 폭이 비어야 사진에 경비가 안 가린다
                            target = g;
                            g.transform.rotation = Quaternion.LookRotation(dir);
                            Place(pl, hit.position + Vector3.up * 0.05f, -dir);
                        }
                        if (target != null) break;
                    }
                    if (target == null && t < 60) return true; // 순찰이 자리로 올 때까지 기다린다
                    if (target == null) { Log("실패: 7m 빈 자리 있는 경비 없음"); return false; }
                    hp0 = PlayerCombat.Instance != null ? PlayerCombat.Instance.Health : 0f;
                    pl.UseVirtualInput = true; pl.VirtualMove = Vector2.zero;
                    Log($"경비 {target.name}({target.callSign}) 앞 7m에 섬, 체력 {hp0:0}");
                    // 바로 경보로(2026-12-18): 시야가 짧은 경비(Guard_Door 10.4m)는 9m에서 '수상함'으로 다가오다 5m 안에서 경보가 돼 근접전으로 가서 권총을 못 쟀다
                    target.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(pl.transform.position - target.transform.position, Vector3.up));
                    Time.captureDeltaTime = 1f / 60f; // 첫 프레임이 실제 시간(0.33초)으로 뛰면 뽑기가 한 번에 73%까지 가 버린다
                    target.JoinCombat(pl.transform.position);
                    HolsterShot("holster_in.png", 0.6f, -0.5f); HolsterShot("holster_in_front.png", 0.6f, 0.6f);
                    stage = 1; t0 = EditorApplication.timeSinceStartup; g0 = Time.time; return true;
                case 1:
                    // 주인공은 그 자리에 서 있는다(도망치지 않음)
                    var dp = target.GetComponent<GuardPistol>();
                    // 뽑는 동작 사진: 편집기가 느려도 자세가 건너뛰지 않게 뽑기 전 1/60초, 뽑는 동안 1/240초로 고정
                    Time.captureDeltaTime = shot1 || t > 75 ? 0f : dp != null && dp.Draw > 0f ? 1f / 240f : 1f / 60f;
                    if (!shot1 && dp != null && !stow0 && dp.Draw >= 0.31f && dp.Draw < 0.45f) { stow0 = true; StowShot("stow_0.png"); }
                    else if (!shot1 && dp != null && !stow1 && dp.Draw >= 0.50f && dp.Draw < 0.65f) { stow1 = true; StowShot("stow_1.png"); }
                    else foreach (var (n, at) in new[] { (0, 0.08f), (1, 0.17f), (2, 0.38f), (3, 0.55f), (4, 0.68f), (5, 0.86f) }) if (!shot1 && drawShot == n && dp != null && dp.Draw >= at && dp.Draw < 0.95f) { drawShot++; HolsterShot($"draw_{n}.png", 1.9f, 0.35f); break; }
                    GuardPistol aimer = null; foreach (var gp in Object.FindObjectsByType<GuardPistol>(FindObjectsSortMode.None)) if (gp.IsAiming && (gp.gameObject == target.gameObject || (want == "" && t > 6 && aimer == null))) aimer = gp; // 고른 경비 먼저, 6초 넘게 안 겨누면 다른 경비
                    if (!shot1 && aimer != null && aimer.GetComponent<GuardAI>() != null) target = aimer.GetComponent<GuardAI>(); // 첫 사진 뒤에는 고정(검토 4차: 다른 경비로 바뀌어 0발로 판정)
                    if (!shot1 && aimer != null)
                    { var ap = aimer.GetComponent<GuardPistol>(); if (ap.Draw < 0.995f) { if (t < 75) return true; } // 겨눔이 다 된 바로 뒤(첫 발 섬광 전)에 찍는다
                        Time.captureDeltaTime = 0f;
                        shot1 = true; ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_player_view.png")); }
                    if (!shot2 && shot1)
                    {
                        shot2 = true;
                        var cam = Camera.main;
                        var gp = target.GetComponent<GuardPistol>();
                        if (cam != null && gp != null)
                        {
                            Vector3 fw = Vector3.ProjectOnPlane(pl.transform.position - target.transform.position, Vector3.up).normalized;
                            Vector3 side = Vector3.Cross(Vector3.up, fw);
                            Vector3 p0 = cam.transform.position; Quaternion r0 = cam.transform.rotation;
                            Vector3 aimPt = target.transform.position + Vector3.up * 1.35f + fw * 0.45f;
                            // 양옆 · 거리 후보 중 비어 있고 총 자리가 막힘 없이 보이는 곳
                            Vector3 best = target.transform.position + side * 1.8f + fw * 1.4f + Vector3.up * 1.5f;
                            foreach (float sg in new[] { 1f, -1f }) // 경비 오른쪽(받침 팔)부터: 기준 사진과 같은 쪽
                            {
                                bool found = false;
                                foreach (float d in new[] { 1.8f, 2.4f, 1.4f })
                                    foreach (float f in new[] { 1.4f, 0.8f, 2.0f })
                                    {
                                        Vector3 c = target.transform.position + side * (sg * d) + fw * f + Vector3.up * 1.5f;
                                        if (Physics.CheckSphere(c, 0.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                                        if (Physics.Linecast(c, aimPt, out var hh, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<GuardAI>() == null) continue;
                                        var gt = gp.transform.Find("GuardGear_Pistol"); if (gt != null && Physics.Linecast(c, gt.position, out hh, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<GuardAI>() == null) continue;
                                        if (Physics.Linecast(c, aimPt + fw * 0.45f, ~0, QueryTriggerInteraction.Ignore) || Physics.SphereCast(c, 0.15f, (aimPt + fw * 0.2f - c).normalized, out hh, 1.1f, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<GuardAI>() == null) continue; // 선반 기둥이 총구를 가렸다
                                        best = c; found = true; break;
                                    }
                                if (found) break;
                            }
                            cam.transform.position = best; cam.transform.LookAt(aimPt); gp.LightFor(2f);
                            // 손에 든 총이 화면 안에 있나(렌더러 범위 가운데가 화면 안 · 앞)
                            var body = gp.transform.Find("GuardGear_Pistol");
                            var rr = body != null ? body.GetComponentInChildren<MeshRenderer>() : null;
                            if (rr != null && rr.enabled && rr.gameObject.activeInHierarchy)
                            {
                                Vector3 vp = cam.WorldToViewportPoint(rr.bounds.center);
                                gunSeen = vp.z > 0f && vp.x > 0.05f && vp.x < 0.95f && vp.y > 0.05f && vp.y < 0.95f && rr.bounds.size.magnitude > 0.08f;
                                gunNote = $"총 범위 {rr.bounds.size.x * 100f:0}×{rr.bounds.size.y * 100f:0}×{rr.bounds.size.z * 100f:0}cm, 화면 자리 ({vp.x:0.00},{vp.y:0.00}), 손에서 {Vector3.Distance(rr.bounds.center, target.GetComponentInChildren<Animator>().GetBoneTransform(HumanBodyBones.LeftHand).position) * 100f:0}cm";
                            }
                            holsterEmpty = gp.GunVisibleInHand;
                            HolsterShot("holster_out.png", 0.5f, -0.5f, 0.42f); // 빈 입구가 보이게 위에서
                            var lg = new GameObject("PistolProbeLight"); var L = lg.AddComponent<Light>(); L.type = LightType.Point; L.range = 6f; L.intensity = 700f; L.shadows = LightShadows.None;
                            lg.transform.position = cam.transform.position + Vector3.up * 0.5f;
                            var canv = new System.Collections.Generic.List<Canvas>();
                            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (cv.enabled) { cv.enabled = false; canv.Add(cv); }
                            ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_side.png"), 2);
                            // 손 확대(2026-12-18 검토 2차): 총 몸통에서 옆 0.45m, 조금 위 · 앞에서
                            if (rr != null)
                            {
                                Vector3 gc = rr.bounds.center;
                                Vector3 hcam = gc + side * (Vector3.Dot(target.transform.right, side) >= 0f ? 0.45f : -0.45f) + Vector3.up * 0.12f + fw * 0.12f;
                                cam.transform.position = hcam; cam.transform.LookAt(gc);
                                L.intensity = 7f; lg.transform.position = hcam + Vector3.up * 0.08f; // 바로 위에서 비추면 손잡이 · 손가락 아래가 까맣게 묻히고 살은 하얗게 탄다
                                ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_hand.png"), 2);
                                // 엄지는 손등 반대쪽에 있어 위 사진에 안 보인다(검토 12차): 반대쪽 · 뒤 위에서 한 장씩
                                Vector3 off = hcam - gc; Vector3 tcam = gc + off - 2f * Vector3.Dot(off, side) * side;
                                cam.transform.position = tcam; cam.transform.LookAt(gc);
                                lg.transform.position = tcam + Vector3.up * 0.08f;
                                ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_hand_thumb.png"), 2);
                                Vector3 bcam = gc - fw * 0.22f + Vector3.up * 0.28f + (tcam - gc).normalized * 0.28f;
                                cam.transform.position = bcam; cam.transform.LookAt(gc);
                                lg.transform.position = bcam + Vector3.up * 0.08f;
                                ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_hand_back.png"), 2);
                            }
                            foreach (var cv in canv) cv.enabled = true;
                            Object.Destroy(lg);
                            cam.transform.SetPositionAndRotation(p0, r0);
                            if (rr != null) Log("총 재질: " + string.Join(", ", rr.sharedMaterials.Select(x => x != null ? x.name : "없음")));
                            Log($"옆 사진: {gp.GunInfo} / {gunNote} / 꽂힌 총 숨김 {holsterEmpty} / 쥔 자세 {gp.GripName} / 검지 끝(총 로컬 cm) {(gp.TipL(0, 0.012f) * 100f).ToString("F1")} / 엄지 끝(총 로컬 cm) {(gp.TipL(4, 0.02f) * 100f).ToString("F1")} / 왼팔 편 정도 {(target.GetComponent<GuardPistol>()?.AimReach ?? 0f) * 100f:0}% / 손목 비틀림 {(target.GetComponent<GuardPistol>()?.Twist ?? 0f):0}도 / 받침 손 어긋남 {gp.SupportGap * 100f:0.0}cm / 총 든 채 봉 금지 연결 {(target.GetComponent<GuardCombat>() != null && target.GetComponent<GuardCombat>().PistolLinked)}");
                        }
                    }
                    if (Time.time - g0 < 12f && t < 150 && !GameManager.IsOver) return true; // 게임 시간으로 12초(사진 찍는 동안은 게임이 거의 안 흘러 '안 쏨'으로 잘못 판정했다)
                    float hp = PlayerCombat.Instance != null ? PlayerCombat.Instance.Health : 0f;
                    var tp = target.GetComponent<GuardPistol>();
                    int by = tp != null ? tp.ShotsBy : 0, hb = tp != null ? tp.HitsBy : 0;
                    Log($"12초 동안: 경비 {target.name} 상태 {target.State}, 이 경비가 쏜 수 {by} · 맞힌 수 {hb} (전체 {GuardPistol.Shots}/{GuardPistol.Hits}), 봉에 맞은 수 {GuardCombat.BatonHits}, 체력 {hp0:0} → {hp:0}, 판이 끝남 {GameManager.IsOver}");
                    // 판정(2026-12-18 검토 반영): 쏨 + 손에 든 총이 옆 사진 화면 안에 있음 + 권총집의 꽂힌 총이 숨겨짐
                    string why = by == 0 ? "이 경비가 한 발도 안 쏨" : !gunSeen ? "옆 사진에 손에 든 총이 안 잡힘" : !holsterEmpty ? "뽑았는데 권총집에 총이 그대로" : "";
                    Log(why != "" ? "실패: " + why : hp <= 0f ? "주의: 12초 안에 서 있기만 해도 죽음(너무 셈)" : "통과: 뽑아 겨눠 쏘고(손에 총 보임 · 권총집 비움), 서 있어도 12초는 버팀");
                    return false;
            }
            return false;
        }
    }
}
