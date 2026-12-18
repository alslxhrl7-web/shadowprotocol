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
        static int stage; static double t0; static readonly StringBuilder rep = new StringBuilder();
        public static string Report => rep.ToString();
        static GuardAI target; static float hp0; static bool shot1, shot2, gunSeen, holsterEmpty; static string gunNote = "";
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Captures", "pistol");

        public static void Begin() { stage = 0; rep.Clear(); target = null; shot1 = shot2 = gunSeen = holsterEmpty = false; gunNote = ""; GuardPistol.Shots = 0; GuardPistol.Hits = 0; Directory.CreateDirectory(Dir); }

        static void Log(string s) { rep.AppendLine(s); Debug.Log("[PistolProbe] " + s); }

        static void Place(PlayerController pl, Vector3 p, Vector3 face)
        {
            var cc = pl.GetComponent<CharacterController>(); if (cc) cc.enabled = false;
            pl.transform.position = p; face.y = 0f; if (face.sqrMagnitude > 0.01f) pl.transform.rotation = Quaternion.LookRotation(face);
            if (cc) cc.enabled = true;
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
                    // 사이에 벽 없는 9m 자리를 가진 경비를 고른다
                    foreach (var g in GuardAI.All)
                    {
                        if (g == null || !g.isActiveAndEnabled || g.IsKnockedOut) continue;
                        for (int a = 0; a < 8 && target == null; a++)
                        {
                            Vector3 dir = Quaternion.Euler(0f, a * 45f, 0f) * g.transform.forward;
                            Vector3 p = g.transform.position + dir * 9f;
                            if (!UnityEngine.AI.NavMesh.SamplePosition(p, out var hit, 0.5f, ~0)) continue;
                            if (Physics.Linecast(g.transform.position + Vector3.up * 1.5f, hit.position + Vector3.up * 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                            target = g;
                            g.transform.rotation = Quaternion.LookRotation(dir);
                            Place(pl, hit.position + Vector3.up * 0.05f, -dir);
                        }
                        if (target != null) break;
                    }
                    if (target == null) { Log("실패: 9m 빈 자리 있는 경비 없음"); return false; }
                    hp0 = PlayerCombat.Instance != null ? PlayerCombat.Instance.Health : 0f;
                    pl.UseVirtualInput = true; pl.VirtualMove = Vector2.zero;
                    Log($"경비 {target.name}({target.callSign}) 앞 9m에 섬, 체력 {hp0:0}");
                    // 바로 경보로(2026-12-18): 시야가 짧은 경비(Guard_Door 10.4m)는 9m에서 '수상함'으로 다가오다 5m 안에서 경보가 돼 근접전으로 가서 권총을 못 쟀다
                    target.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(pl.transform.position - target.transform.position, Vector3.up));
                    target.JoinCombat(pl.transform.position);
                    stage = 1; t0 = EditorApplication.timeSinceStartup; return true;
                case 1:
                    // 주인공은 그 자리에 서 있는다(도망치지 않음)
                    GuardPistol aimer = null; foreach (var gp in Object.FindObjectsByType<GuardPistol>(FindObjectsSortMode.None)) if (gp.IsAiming) { aimer = gp; break; }
                    if (aimer != null && aimer.GetComponent<GuardAI>() != null) target = aimer.GetComponent<GuardAI>();
                    if (!shot1 && aimer != null)
                    { shot1 = true; ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_player_view.png")); }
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
                            foreach (float sg in new[] { -1f, 1f })
                            {
                                bool found = false;
                                foreach (float d in new[] { 1.8f, 2.4f, 1.4f })
                                    foreach (float f in new[] { 1.4f, 0.8f, 2.0f })
                                    {
                                        Vector3 c = target.transform.position + side * (sg * d) + fw * f + Vector3.up * 1.5f;
                                        if (Physics.CheckSphere(c, 0.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                                        if (Physics.Linecast(c, aimPt, out var hh, ~0, QueryTriggerInteraction.Ignore) && hh.collider.GetComponentInParent<GuardAI>() == null) continue;
                                        best = c; found = true; break;
                                    }
                                if (found) break;
                            }
                            cam.transform.position = best; cam.transform.LookAt(aimPt);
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
                            var lg = new GameObject("PistolProbeLight"); var L = lg.AddComponent<Light>(); L.type = LightType.Point; L.range = 6f; L.intensity = 2500f; L.shadows = LightShadows.None;
                            lg.transform.position = cam.transform.position + Vector3.up * 0.5f;
                            var canv = new System.Collections.Generic.List<Canvas>();
                            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) if (cv.enabled) { cv.enabled = false; canv.Add(cv); }
                            ShadowProtocolNoteShot.Grab(Path.Combine("pistol", "aim_side.png"));
                            foreach (var cv in canv) cv.enabled = true;
                            Object.Destroy(lg);
                            cam.transform.SetPositionAndRotation(p0, r0);
                            Log($"옆 사진: {gp.GunInfo} / {gunNote} / 꽂힌 총 숨김 {holsterEmpty}");
                        }
                    }
                    if (t < 12 && !GameManager.IsOver) return true;
                    float hp = PlayerCombat.Instance != null ? PlayerCombat.Instance.Health : 0f;
                    var tp = target.GetComponent<GuardPistol>();
                    int by = tp != null ? tp.ShotsBy : 0, hb = tp != null ? tp.HitsBy : 0;
                    Log($"12초 동안: 경비 {target.name} 상태 {target.State}, 이 경비가 쏜 수 {by} · 맞힌 수 {hb} (전체 {GuardPistol.Shots}/{GuardPistol.Hits}), 체력 {hp0:0} → {hp:0}, 판이 끝남 {GameManager.IsOver}");
                    // 판정(2026-12-18 검토 반영): 쏨 + 손에 든 총이 옆 사진 화면 안에 있음 + 권총집의 꽂힌 총이 숨겨짐
                    string why = by == 0 ? "이 경비가 한 발도 안 쏨" : !gunSeen ? "옆 사진에 손에 든 총이 안 잡힘" : !holsterEmpty ? "뽑았는데 권총집에 총이 그대로" : "";
                    Log(why != "" ? "실패: " + why : hp <= 0f ? "주의: 12초 안에 서 있기만 해도 죽음(너무 셈)" : "통과: 뽑아 겨눠 쏘고(손에 총 보임 · 권총집 비움), 서 있어도 12초는 버팀");
                    return false;
            }
            return false;
        }
    }
}
