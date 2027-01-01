using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>파쿠르 동작 종류(2026-12-28)</summary>
    public enum ParkourMove { None, Vault, VaultDrop, StepUp, Mantle, Hang, DropDown }

    /// <summary>앞쪽 턱(또는 발밑 낭떠러지)을 잰 결과. 태그 · 표시 없이 레이 · 구 · 캡슐 검사로만 잰다</summary>
    public struct ParkourLedge
    {
        public ParkourMove move;
        /// <summary>앞면 위 모서리(주인공 가운데 줄과 만나는 곳, y = 윗면). 내려가기면 발밑 가장자리(y = 지금 바닥)</summary>
        public Vector3 edge;
        /// <summary>주인공 → 물체 쪽 수평 방향(앞면 법선 반대). 내려가기면 떨어지는 쪽</summary>
        public Vector3 inward;
        /// <summary>윗면 − 발밑 바닥(m). 내려가기면 떨어지는 높이(양수)</summary>
        public float height;
        /// <summary>윗면 깊이(앞면에서 안쪽으로, m, 2m에서 멈춤)</summary>
        public float depth;
        /// <summary>발밑 가운데 → 앞면 수평 거리(m)</summary>
        public float faceDist;
        /// <summary>끝났을 때 발 자리</summary>
        public Vector3 stand;
        /// <summary>위 공간이 웅크린 키만큼만 비어 있어 웅크린 채 끝낸다</summary>
        public bool crouchEnd;
        public Collider col;
        /// <summary>못 하는 까닭(안내 문구). null이면 조용히(낮은 턱 · 계단 등)</summary>
        public string fail;
    }

    /// <summary>
    /// 2026-12-28 사용자 지시 "파쿠르도 아무대나 할수있게 해놓고 … 지금 너무 그냥 니멋대로 대충만들었으니까":
    /// 정해진 물체가 아니라 높이 · 윗면 · 위 공간 · 착지 공간이 맞는 모든 물체에서 올라서기 · 짚고 오르기 · 매달려 오르기 · 내려가기.
    /// 몸 치수는 키 1.75m 남성(Winter 2009 체절 비율)을 기준으로 하고, 손이 닿는 높이는 실제 캐릭터 뼈 길이로 다시 맞춘다.
    /// 동작 시간은 높이에서 계산한다(뛰어오르기 = 탄도 √(2h/g), 팔로 밀어 올리기 1.2 m/s, 매달려 당기기 1.0 m/s, 착지 무릎 굽힘 = 충돌 속도 · 감속 거리).
    /// 손 · 발 · 골반은 ParkourBodyIK(실행 순서 880)가 실제 모서리 · 벽 · 윗면에 맞춘다.
    /// </summary>
    public partial class ParkourController
    {
        // ---------------------------------------------------------------- 몸 치수(키 1.75m, Winter 2009 체절 비율 × 키)
        public const float BodyHeight = 1.75f;
        /// <summary>대전자(골반) 높이 0.530H</summary>
        public const float NominalHip = 0.530f * BodyHeight;
        /// <summary>어깨(견봉) 높이 0.818H</summary>
        public const float NominalShoulder = 0.818f * BodyHeight;
        /// <summary>위팔 0.186H + 아래팔 0.146H</summary>
        public const float NominalArm = (0.186f + 0.146f) * BodyHeight;
        /// <summary>팔을 머리 위로 뻗을 때 어깨뼈가 올라가는 높이</summary>
        public const float ShoulderElevation = 0.04f;
        /// <summary>손목 마디 → 손가락 뿌리 주름(모서리가 걸리는 자리)</summary>
        public const float WristToGrip = 0.075f;
        /// <summary>제자리 수직 뛰기 높이(훈련된 성인 0.45~0.55m)</summary>
        public const float JumpRise = 0.55f;
        /// <summary>발끝으로 차오를 때 골반이 더 올라가는 높이</summary>
        public const float ToeRise = 0.08f;
        public const float G = 9.81f;
        /// <summary>팔로 밀어 올리는 속도(m/s) · 매달려 당기는 속도(m/s)</summary>
        public const float PressSpeed = 1.2f, PullSpeed = 1.0f;
        /// <summary>오르는 동안 골반이 앞면에서 떨어져 있는 거리(m): 가슴 앞 두께 약 0.12m + 옷 · 여유</summary>
        public const float ClimbStandoff = 0.32f;

        /// <summary>서서 팔을 뻗은 손가락 뿌리 높이(키 1.75m: 1.43 + 0.04 + 0.58 + 0.075 = 2.13m)</summary>
        public static float NominalGripReach => NominalShoulder + ShoulderElevation + NominalArm + WristToGrip;

        [Header("오르기 · 매달리기 · 내려가기(2026-12-28)")]
        [Tooltip("이보다 낮으면 한 발 올라서기(손 없이), 높으면 손 짚고 오르기")]
        public float stepUpMax = 0.75f;
        [Tooltip("손이 그냥 닿는 높이(손가락 뿌리 2.13m − 0.03). 넘으면 뛰어 매달린다")]
        public float mantleMax = 2.10f;
        [Tooltip("뛰어서 손이 닿는 높이(손가락 뿌리 2.13 + 뛰기 0.55 − 0.03 = 2.65). 실제 뼈로 잰 값이 더 작으면 그 값. 컨테이너 1단(2.591m)까지 약 6cm 여유")]
        public float hangMax = 2.65f;
        [Tooltip("2026-12-28: 오를 윗면이 바닥(아래 넓은 판, FloorBelow)보다 이 높이(m)를 넘으면 오르지 않는다 — 컨테이너 2단 윗면 5.19m 차단, 1단 2.59 · 선반 2.2 · 서버 랙 2.0은 그대로")]
        public float maxTopAboveFloor = 3.2f;
        [Tooltip("올라설 윗면 최소 깊이(m): 캡슐 지름 0.7m 중 발 디딤 0.6m")]
        public float minStandDepth = 0.6f;
        [Tooltip("올라설 윗면 최대 경사(°)")]
        public float maxTopSlope = 20f;
        [Tooltip("앞면을 찾는 거리(m)")]
        public float faceReach = 1.1f;
        [Tooltip("턱에서 손 짚고 내려가기 최대 높이(m): 3.5m 넘으면 발목 · 무릎 부상 위험(착지 속도 8.3 m/s)")]
        public float maxDropDown = 3.5f;
        [Tooltip("보이지 않는 충돌체(경계벽 Bound_* 등)는 오르지 않는다")]
        public bool climbInvisible = false;

        /// <summary>마지막으로 끝낸 동작 기록(시험용): 종류 · 높이 · 걸린 시간 · 몸 뚫음 최대 cm · 손 어긋남 최대 cm</summary>
        public string LastClimbStats { get; private set; } = "";
        public ParkourMove LastMove { get; private set; }
        public int ClimbCount { get; private set; }
        string lastFail;
        /// <summary>마지막으로 못 한 까닭(시험용)</summary>
        public string LastFail => lastFail;

        ParkourBodyIK ik;

        static readonly RaycastHit[] hitBuf = new RaycastHit[32];
        static readonly Collider[] colBuf = new Collider[32];
        static readonly float[] FaceY = { 0.40f, 0.80f, 1.20f };
        static readonly Dictionary<Collider, bool> visibleCache = new Dictionary<Collider, bool>();

        // ---------------------------------------------------------------- 몸 치수(실제 캐릭터)

        float HipH => ik != null && ik.Measured ? ik.hipH : NominalHip;
        float AnkleH => ik != null && ik.Measured ? ik.ankleH : 0.07f;
        float LegLen => ik != null && ik.Measured ? ik.legLen : 0.86f;
        float GripReach => ik != null && ik.Measured ? ik.gripReach : NominalGripReach;
        /// <summary>실제로 쓰는 매달리기 최대 높이: 뼈로 잰 손 닿는 높이 + 뛰기 − 0.03과 설정값 중 작은 것</summary>
        public float HangMaxEff => Mathf.Min(hangMax, GripReach + JumpRise - 0.03f);
        public float MantleMaxEff => Mathf.Min(mantleMax, GripReach - 0.03f);

        // ---------------------------------------------------------------- 물리 검사 도우미(자기 몸 제외)

        bool IsSelf(Collider c) => c.transform == transform || c.transform.IsChildOf(transform);

        bool RayNear(Vector3 o, Vector3 d, float len, out RaycastHit best)
        {
            int n = Physics.RaycastNonAlloc(o, d, hitBuf, len, ~0, QueryTriggerInteraction.Ignore);
            best = default; float bd = float.MaxValue; bool ok = false;
            for (int i = 0; i < n; i++)
            {
                var h = hitBuf[i];
                if (h.collider == null || IsSelf(h.collider)) continue;
                if (h.distance < bd) { bd = h.distance; best = h; ok = true; }
            }
            return ok;
        }

        bool SphereNear(Vector3 o, float r, Vector3 d, float len, out RaycastHit best)
        {
            int n = Physics.SphereCastNonAlloc(o, r, d, hitBuf, len, ~0, QueryTriggerInteraction.Ignore);
            best = default; float bd = float.MaxValue; bool ok = false;
            for (int i = 0; i < n; i++)
            {
                var h = hitBuf[i];
                if (h.collider == null || IsSelf(h.collider) || h.distance <= 0f) continue; // 시작부터 겹친 것은 뺀다(자리 정보가 없다)
                if (h.distance < bd) { bd = h.distance; best = h; ok = true; }
            }
            return ok;
        }

        /// <summary>캡슐 자리에 자기 몸 아닌 충돌체가 있으면 그것(없으면 null)</summary>
        Collider Blocked(Vector3 a, Vector3 b, float r)
        {
            int n = Physics.OverlapCapsuleNonAlloc(a, b, r, colBuf, ~0, QueryTriggerInteraction.Ignore);
            Collider any = null;
            for (int i = 0; i < n; i++)
            {
                var c = colBuf[i];
                if (c == null || IsSelf(c)) continue;
                if (IsCharacter(c)) return c;
                any = c;
            }
            return any;
        }

        float GroundY(Vector3 pos) => RayNear(pos + Vector3.up * 0.3f, Vector3.down, 0.7f, out var g) ? g.point.y : pos.y;

        /// <summary>
        /// 움직이는 물체인가. 2026-12-29 B1: kinematic 몸체를 MovePosition으로 옮기면(시험 코스 12번 상자) 속도 값을 믿을 수 없어,
        /// Rigidbody가 붙어 있으면 모두 움직이는 물체로 본다(씬 · 프리팹에 직렬화된 Rigidbody는 0개 — 실행 중 붙는 것은 던진 병 · 캔, 시험 상자뿐)
        /// </summary>
        static bool IsMovingCollider(Collider c)
        {
            if (c.attachedRigidbody != null) return true;
            return c.GetComponentInParent<SecurityDoor>() != null; // 미닫이 보안문
        }

        /// <summary>
        /// 눈에 보이는 단단한 물체인가: 경계벽(Bound_*)처럼 보이지 않는 막이는 오르지 않는다(보이는 것만 손으로 짚을 수 있다).
        /// 창고 상자 · 선반 · 벽은 충돌 상자 자체의 렌더러가 꺼져 있고 보이는 모델이 다른 곳에 따로 있다(씬 조사 2026-12-28) →
        /// 충돌체 윗면 띠(윗면 −0.15 ~ +0.03m)와 겹치는 켜진 렌더러가 씬 어디든 있으면 보이는 것으로 친다(인물 · 30m 넘는 배경 · 입자 · 선은 뺀다).
        /// </summary>
        static bool IsVisibleSolid(Collider c)
        {
            if (visibleCache.TryGetValue(c, out bool v)) return v;
            string n = c.name;
            v = false;
            if (!(n.StartsWith("Bound_") || n.StartsWith("QuayBound") || n.Contains("Funnel") || n.Contains("RailCollider")))
            {
                Bounds cb = c.bounds;
                Bounds slab = new Bounds(new Vector3(cb.center.x, cb.max.y - 0.06f, cb.center.z), new Vector3(cb.size.x + 0.04f, 0.18f, cb.size.z + 0.04f));
                foreach (var r in c.GetComponentsInChildren<Renderer>())
                    if (r.enabled && !(r is ParticleSystemRenderer) && r.bounds.Intersects(slab)) { v = true; break; }
                if (!v)
                {
                    if (sceneRenderers == null) BuildRendererList();
                    for (int i = 0; i < sceneRenderers.Count && !v; i++)
                    {
                        var r = sceneRenderers[i];
                        if (r != null && r.enabled && r.gameObject.activeInHierarchy && r.bounds.Intersects(slab)) v = true;
                    }
                }
            }
            visibleCache[c] = v;
            return v;
        }

        /// <summary>2026-12-28 「경비가 쏘게」 묶음: 지게차(Forklift_*)는 오르지 않는다(운전석 지붕 위 1.97m — 기계 위는 밟고 서는 자리가 아니다)</summary>
        static bool NoClimb(Collider c)
        {
            for (Transform t = c.transform; t != null; t = t.parent)
                if (t.name.Contains("Forklift")) return true;
            return false;
        }

        /// <summary>
        /// 2026-12-28 「바닥 기준」: p 바로 아래로 쏴 맞은 넓은 판(가로 · 세로 8m 이상, 두께 2m 이하 = Floor · Floor_Yard · PierFloorCollider, 씬 값 모두 윗면 y 0.000) 가운데 가장 높은 윗면 y.
        /// 컨테이너(6.06 × 2.44) · 선반(1 × 8) · 상자 · 캣워크 바닥판(25 × 1.42)은 판으로 치지 않으므로, 1단 컨테이너 위에 서 있어도 그 아래 실제 바닥까지 잰다. 못 찾으면 fallback
        /// </summary>
        float FloorBelow(Vector3 p, float fallback)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.05f, Vector3.down, floorBuf, 30f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                var c = floorBuf[i].collider;
                if (c == null || IsSelf(c) || !IsFloorSlab(c)) continue;
                float y = floorBuf[i].point.y;
                if (y < p.y - 0.05f && y > best) best = y;
            }
            return float.IsNegativeInfinity(best) ? fallback : best;
        }
        static readonly RaycastHit[] floorBuf = new RaycastHit[32];
        static bool IsFloorSlab(Collider c) { var s = c.bounds.size; return s.x >= 8f && s.z >= 8f && s.y <= 2f; }

        Collider raisedCol; bool raisedVal; int raisedFrame = -1; bool raised;
        /// <summary>
        /// 2026-12-28 「경비가 쏘게」: 주인공이 바닥보다 1m 넘게 높은 물체 윗면(컨테이너 · 선반 · 랙 · 상자 위)에 서 있는가. GuardAI가 올려다보기 제한을 이때만 푼다.
        /// 넓은 판 · 캣워크 · 경사로 · 계단은 빼서 12-12 「캣워크 바로 아래 경비가 머리 위를 봄」을 막는다. 발밑이 비면(뛰는 중 · 오르는 중) 앞 값을 둔다
        /// </summary>
        public bool StandingOnRaisedTop
        {
            get
            {
                if (raisedFrame == Time.frameCount) return raised;
                raisedFrame = Time.frameCount;
                if (!RayNear(transform.position + Vector3.up * 0.3f, Vector3.down, 0.6f, out var g)) return raised;
                if (g.collider != raisedCol)
                {
                    raisedCol = g.collider;
                    raisedVal = !IsFloorSlab(raisedCol) && !InCatwalk(raisedCol.transform) && g.point.y - FloorBelow(g.point, g.point.y) >= 1.0f;
                }
                raised = raisedVal;
                return raised;
            }
        }
        static bool InCatwalk(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.Contains("Catwalk") || t.name.Contains("Stair") || t.name.Contains("Ramp")) return true;
            return false;
        }

        static List<Renderer> sceneRenderers;

        static void BuildRendererList()
        {
            sceneRenderers = new List<Renderer>();
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || r is SkinnedMeshRenderer) continue;
                var sz = r.bounds.size;
                if (sz.x > 30f || sz.z > 30f || sz.y > 30f) continue;
                if (r.GetComponentInParent<PlayerController>() != null || r.GetComponentInParent<GuardAI>() != null) continue;
                sceneRenderers.Add(r);
            }
        }

        /// <summary>씬이 바뀌면(다시 하기 · 밤 바꾸기) 보임 판정을 새로 한다. 밤 배치(NightLayout)가 물체를 옮긴 뒤 첫 판정 때 목록을 만든다</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HookSceneReset()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= ResetVisible;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += ResetVisible;
        }
        static void ResetVisible(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { visibleCache.Clear(); sceneRenderers = null; }

        Vector3 FacingDir()
        {
            Vector3 fwd = player.PlanarVelocity.sqrMagnitude > 0.25f ? player.PlanarVelocity.normalized : transform.forward;
            fwd.y = 0f;
            return fwd.sqrMagnitude > 1e-4f ? fwd.normalized : Vector3.forward;
        }

        public static string MoveName(ParkourMove m)
        {
            switch (m)
            {
                case ParkourMove.Vault: return "뛰어넘기";
                case ParkourMove.VaultDrop: return "넘어 내려가기";
                case ParkourMove.StepUp: return "올라서기";
                case ParkourMove.Mantle: return "짚고 오르기";
                case ParkourMove.Hang: return "뛰어 매달려 오르기";
                case ParkourMove.DropDown: return "내려가기";
            }
            return "없음";
        }

        static string LedgePrompt(ParkourMove m) => "[Space] " + MoveName(m);

        /// <summary>못 하는 곳 안내: 까닭을 먼저, 아래에 규칙</summary>
        public static string FailPrompt(string reason) =>
            $"<color=#C8D2DA>{(string.IsNullOrEmpty(reason) ? "넘거나 오를 수 없다" : reason)} — 돌아가기</color>  <size=20><color=#8FA0AA>([Space] 표시가 뜨는 곳만 넘고 오른다)</color></size>";

        // ---------------------------------------------------------------- 판정

        /// <summary>
        /// 앞쪽 턱을 잰다. 앞면(구 3개, 0.4 · 0.8 · 1.2m) → 모서리 높이(수평 레이 0.1m 간격, 0.02m로 다듬기) → 윗면(아래로 쏴 높이 · 경사)
        /// → 깊이(0.1m 간격) → 올라설 자리(발 디딤 3곳 · 선 키/웅크린 키 캡슐) → 오르는 길(벽 앞 기둥 · 모서리 위 통과)을 차례로 본다.
        /// 앞면이 없으면 발밑 낭떠러지(내려가기)를 본다.
        /// </summary>
        public bool ProbeLedge(Vector3 pos, Vector3 fwd, out ParkourLedge L)
        {
            L = default; L.move = ParkourMove.None;
            Vector3 up = Vector3.up;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) return false;
            fwd.Normalize();
            float groundY = GroundY(pos);

            // 1) 앞면
            RaycastHit face = default; bool got = false; float bd = float.MaxValue;
            for (int i = 0; i < FaceY.Length; i++)
                if (SphereNear(pos + up * FaceY[i] - fwd * 0.1f, 0.18f, fwd, faceReach + 0.1f, out var h) && Mathf.Abs(h.normal.y) < 0.5f && h.distance < bd)
                { bd = h.distance; face = h; got = true; }
            if (!got) return ProbeDrop(pos, fwd, groundY, out L);
            if (IsCharacter(face.collider)) return false;
            Vector3 inward = -face.normal; inward.y = 0f;
            if (inward.sqrMagnitude < 1e-4f) return false;
            inward.Normalize();
            if (Vector3.Angle(fwd, inward) > 50f) return false; // 비스듬히 스치는 벽은 오르지 않는다
            L.inward = inward;
            float faceDist = Vector3.Dot(face.point - pos, inward);

            // 2) 모서리 높이: 아래에서 위로 수평 레이, 처음 빈 높이 바로 아래가 모서리
            float len = faceDist + 0.35f, yHit = -1f, yMiss = -1f, hitDist = faceDist;
            float scanTop = HangMaxEff - (pos.y - groundY) + 0.3f;
            for (float y = 0.3f; y <= scanTop; y += 0.1f)
            {
                bool hit = RayNear(pos + up * y, inward, len, out var hh) && Mathf.Abs(hh.normal.y) < 0.7f;
                if (hit) { yHit = y; hitDist = hh.distance; }
                else if (yHit >= 0f) { yMiss = y; break; }
            }
            if (yHit < 0f) return false;
            if (yMiss < 0f) { L.fail = "너무 높다"; L.height = scanTop; return false; }
            for (float y = yHit + 0.02f; y < yMiss - 0.001f; y += 0.02f)
            {
                if (RayNear(pos + up * y, inward, len, out var hh) && Mathf.Abs(hh.normal.y) < 0.7f) { yHit = y; hitDist = hh.distance; }
                else break;
            }
            Vector3 edgeXZ = pos + inward * hitDist;

            // 3) 윗면: 모서리 바로 안쪽을 위에서 아래로
            float startY = pos.y + yHit + 0.4f;
            Vector3 p0 = edgeXZ + inward * 0.06f; p0.y = startY;
            if (!RayNear(p0, Vector3.down, 0.55f, out var top0) || top0.point.y < pos.y + yHit - 0.1f || top0.point.y > pos.y + yHit + 0.12f)
            { L.fail = (pos.y + yHit - groundY) > maxVaultHeight ? "짚을 윗면이 없다" : null; return false; }
            float topY = top0.point.y;
            L.height = topY - groundY;
            L.col = top0.collider;
            L.edge = new Vector3(edgeXZ.x, topY, edgeXZ.z);
            L.faceDist = hitDist;
            if (L.height < minVaultHeight) return false; // 계단 · 낮은 턱은 걸어서
            if (IsCharacter(top0.collider)) { L.fail = "위에 사람이 있다"; return false; }
            if (IsMovingCollider(top0.collider) || IsMovingCollider(face.collider)) { L.fail = "움직이는 물체"; return false; }
            if (NoClimb(top0.collider) || NoClimb(face.collider)) { L.fail = "오를 수 없는 곳"; return false; }
            bool flat = Vector3.Angle(top0.normal, up) <= maxTopSlope;
            Vector3 p1 = edgeXZ + inward * 0.22f; p1.y = startY;
            if (flat && RayNear(p1, Vector3.down, 0.7f, out var top1) && Mathf.Abs(top1.point.y - topY) < 0.3f && Vector3.Angle(top1.normal, up) > maxTopSlope) flat = false;
            if (!flat) { L.fail = "윗면이 기울었다"; return false; }
            if (L.height > HangMaxEff) { L.fail = "너무 높다"; return false; }
            Vector3 topIn = edgeXZ + inward * 0.15f; topIn.y = topY;
            if (topY - FloorBelow(topIn, groundY) > maxTopAboveFloor) { L.fail = "너무 높다"; return false; } // 쌓인 컨테이너 위(1단 위에서 2단으로)

            // 4) 깊이
            float depth = 2.0f;
            for (float d = 0.1f; d <= 2.0f; d += 0.1f)
            {
                Vector3 q = edgeXZ + inward * d; q.y = topY + 0.3f;
                if (!RayNear(q, Vector3.down, 0.5f, out var g) || Mathf.Abs(g.point.y - topY) > 0.15f) { depth = d - 0.05f; break; }
            }
            L.depth = depth;
            bool high = L.height > maxVaultHeight;
            if (depth < minStandDepth) { L.fail = high ? "올라설 자리가 없다" : null; return false; } // 얇은 난간 · 담: 낮으면 뛰어넘기에 맡긴다
            if (!climbInvisible && !IsVisibleSolid(top0.collider)) { L.fail = high ? "오를 수 없는 곳" : null; return false; }

            // 5) 올라설 자리: 발 디딤 3곳 + 캡슐(선 키, 안 되면 웅크린 키)
            float standIn = Mathf.Clamp(depth - 0.3f, 0.3f, 0.5f);
            Vector3 stand = L.edge + inward * standIn;
            Vector3 right = Vector3.Cross(up, inward);
            for (int i = 0; i < 3; i++)
            {
                Vector3 s = stand + (i == 0 ? right * 0.2f : i == 1 ? -right * 0.2f : inward * 0.15f);
                if (!RayNear(s + up * 0.3f, Vector3.down, 0.5f, out var sg) || Mathf.Abs(sg.point.y - topY) > 0.1f || Vector3.Angle(sg.normal, up) > maxTopSlope + 10f)
                { L.fail = "올라설 자리가 좁다"; return false; }
            }
            const float r = 0.3f;
            float standH = player != null ? player.standHeight : 1.8f, crouchH = player != null ? player.crouchHeight : 1.1f;
            var bl = Blocked(stand + up * (r + 0.05f), stand + up * (standH - r), r);
            if (bl != null)
            {
                if (IsCharacter(bl)) { L.fail = "위에 사람이 있다"; return false; }
                bl = Blocked(stand + up * (r + 0.05f), stand + up * (crouchH - r), r);
                if (bl != null) { L.fail = IsCharacter(bl) ? "위에 사람이 있다" : "위가 낮다"; return false; }
                L.crouchEnd = true;
            }

            // 6) 오르는 길: 벽 앞 몸 기둥(지금 바닥 0.5m ~ 윗면 + 1.05m) · 모서리 위를 지나는 몸통
            Vector3 climbRoot = L.edge - inward * ClimbStandoff; climbRoot.y = groundY;
            const float cr = 0.22f;
            var colb = Blocked(climbRoot + up * 0.5f, climbRoot + up * (L.height + 1.05f - cr), cr);
            if (colb != null) { L.fail = IsCharacter(colb) ? null : "위가 막혔다"; return false; }
            if (SphereNear(climbRoot + up * (L.height + 0.75f), cr, inward, ClimbStandoff + standIn, out _)) { L.fail = "위가 막혔다"; return false; }

            L.stand = stand;
            L.move = L.height < stepUpMax ? ParkourMove.StepUp : L.height <= MantleMaxEff ? ParkourMove.Mantle : ParkourMove.Hang;
            return true;
        }

        /// <summary>앞면이 없을 때: 발 앞 0.9m 안 가장자리 너머가 dropMinHeight ~ maxDropDown 낮고, 착지 자리 · 떨어지는 길이 비었으면 내려가기</summary>
        bool ProbeDrop(Vector3 pos, Vector3 fwd, float groundY, out ParkourLedge L)
        {
            L = default; L.move = ParkourMove.None;
            Vector3 up = Vector3.up, down = Vector3.down;
            float edgeD = -1f;
            for (float d = 0.1f; d <= 0.9f; d += 0.05f)
            {
                Vector3 q = pos + fwd * d; q.y = groundY + 0.25f;
                if (!RayNear(q, down, 0.45f, out var g) || g.point.y < groundY - 0.15f) { edgeD = d; break; }
            }
            if (edgeD < 0f) return false;
            Vector3 edge = pos + fwd * (edgeD - 0.025f); edge.y = groundY;
            Vector3 land = edge + fwd * 0.6f;
            if (!RayNear(new Vector3(land.x, groundY + 0.25f, land.z), down, maxDropDown + 0.75f, out var lg)) return false; // 바닥이 안 보이면(바다 · 허공) 조용히
            float hd = groundY - lg.point.y;
            L.inward = fwd; L.edge = edge; L.height = hd; L.faceDist = edgeD; L.col = lg.collider;
            if (hd < dropMinHeight) return false; // 걸어 내려간다
            if (hd > maxDropDown) { L.fail = "너무 높다"; return false; }
            if (lg.point.y < PlayerController.FallKillY + 1.5f) return false;
            if (IsCharacter(lg.collider)) { L.fail = "아래에 사람이 있다"; return false; }
            if (IsMovingCollider(lg.collider)) { L.fail = "움직이는 물체"; return false; }
            if (Vector3.Angle(lg.normal, up) > 30f) { L.fail = "착지할 자리가 기울었다"; return false; }
            string ln = lg.collider.name;
            if (ln.Contains("Water") || ln.Contains("Sea")) return false;
            // 보이지 않는 막이 위에는 내려서지 않는다(2026-12-28 씬 조사: 부두 2단 컨테이너 윗면 5.19m 끝에서 Bound_Pier_N까지 0.28m —
            // 내려가기로 경계벽 윗면 3.0m에 서고 그 너머로 맵 밖에 나갈 수 있었다)
            if (!climbInvisible && !IsVisibleSolid(lg.collider)) { L.fail = "내려설 수 없는 곳"; return false; }
            Vector3 lp = new Vector3(land.x, lg.point.y, land.z);
            const float r = 0.3f;
            float standH = player != null ? player.standHeight : 1.8f;
            var bl = Blocked(lp + up * (r + 0.05f), lp + up * (standH - r), r);
            if (bl != null) { L.fail = IsCharacter(bl) ? "아래에 사람이 있다" : "착지할 자리가 없다"; return false; }
            if (Blocked(lp + up * 0.6f, new Vector3(lp.x, groundY + 1.5f, lp.z), 0.28f) != null) { L.fail = "내려가는 길이 막혔다"; return false; }
            L.stand = lp;
            L.move = ParkourMove.DropDown;
            return true;
        }

        // ---------------------------------------------------------------- 동작 시간(높이에서 계산)

        /// <summary>짚고 오르기 올라가는 구간: 골반이 (골반 − 0.08) → 윗면 + 0.02. 다리로 뛰는 몫(최대 0.6m, 탄도)과 팔로 미는 나머지(1.2 m/s)</summary>
        public static float MantleRiseTime(float h, float hip)
        {
            float rise = Mathf.Max(0.05f, h + 0.02f - (hip - 0.08f));
            float jump = Mathf.Min(rise, 0.6f);
            return Mathf.Sqrt(2f * jump / G) + (rise - jump) / PressSpeed;
        }

        /// <summary>시간 표(초): 동작 · 높이별 구간 시간. 보고 · 시험 기록용</summary>
        public static string TimingTable()
        {
            var sb = new System.Text.StringBuilder();
            float hip = NominalHip, gr = NominalGripReach;
            sb.AppendLine("동작 | 높이 m | 구간(초) | 합계 초");
            foreach (float h in new[] { 0.6f, 0.7f })
            {
                float a = 0.12f, b = 0.10f, c = h / 1.6f, d = 0.16f, e = 0.12f;
                sb.AppendLine($"올라서기 | {h:0.00} | 발 들기 {a:0.00} + 발 얹기 {b:0.00} + 딛고 서기 {c:0.00} + 마무리 {d:0.00} + 풀기 {e:0.00} | {a + b + c + d + e:0.00}");
            }
            foreach (float h in new[] { 1.0f, 1.25f, 1.5f, 2.0f, 2.1f })
            {
                float p = 0.15f + 0.05f * Mathf.Clamp(h - 1.25f, 0f, 1f), r = MantleRiseTime(h, hip);
                float t = p + r + 0.15f + 0.20f + 0.20f + 0.25f + 0.15f;
                sb.AppendLine($"짚고 오르기 | {h:0.00} | 손 짚기 {p:0.00} + 뛰어 밀기 {r:0.00} + 발 올리기 0.35 + 일어서기 0.45 + 풀기 0.15 | {t:0.00}");
            }
            foreach (float h in new[] { 2.2f, 2.4f, 2.6f })
            {
                float j = Mathf.Clamp(h - gr + 0.03f, 0.05f, JumpRise + 0.05f), up = Mathf.Sqrt(2f * j / G) + 0.10f;
                float hang = h - (gr - hip) - 0.02f, pull = Mathf.Max(0.1f, h - 0.45f - hang) / PullSpeed, press = 0.47f / PressSpeed;
                float t = 0.25f + up + 0.20f + pull + press + 0.35f + 0.45f + 0.15f;
                sb.AppendLine($"매달려 오르기 | {h:0.00} | 웅크림 0.25 + 뛰기 {up:0.00}(뛰는 높이 {j:0.00}) + 받기 0.20 + 당기기 {pull:0.00} + 밀기 {press:0.00} + 발 올리기 0.35 + 일어서기 0.45 + 풀기 0.15 | {t:0.00}");
            }
            foreach (float h in new[] { 1.0f, 2.0f, 3.0f, 3.5f })
            {
                float v = Mathf.Sqrt(2f * G * h), dd = Mathf.Clamp(0.1f + 0.1f * h, 0.15f, 0.45f), fall = Mathf.Sqrt(2f * h / G), ab = 2f * dd / v, rec = 0.25f + 0.06f * h;
                float t = 0.32f + 0.12f + fall + ab + rec + 0.12f;
                sb.AppendLine($"내려가기 | {h:0.00} | 웅크려 짚기 0.32 + 밀기 0.12 + 낙하 {fall:0.00} + 무릎 받기 {ab:0.00}(착지 {v:0.0} m/s, 무릎 {dd:0.00}m, 감속 {v * v / (2f * dd) / G:0.0}g) + 일어서기 {rec:0.00} + 풀기 0.12 | {t:0.00}");
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 동작 열쇠(골반 · 손 · 발 자리)

        /// <summary>
        /// 동작 한 토막. 좌표는 턱 기준: z = 앞면에서 안쪽(+)으로, y = 처음 발밑 바닥에서 위로(m).
        /// 손: 앞면 · 윗면에 붙는 자리(실제 손 자리에서 다시 맞춘다). 발: 벽에 닿으면 실제 벽면에서 발목 0.13m 앞으로.
        /// </summary>
        struct Key
        {
            public float dur; public int ease; // ease: 0 부드럽게, 1 탄도 오름(점점 느려짐), 2 탄도 낙하(점점 빨라짐), 3 일정
            public float pz, py, pitch, bend;
            public float hz, hy, hW, grip;
            public float lz, ly, lW, rz, ry, rW;
        }

        static float Ease(int e, float u)
        {
            switch (e)
            {
                case 1: return 1f - (1f - u) * (1f - u);
                case 2: return u * u;
                case 3: return u;
            }
            return u * u * (3f - 2f * u);
        }

        static Key Mix(Key a, Key b, float u, int ease)
        {
            float uy = Ease(ease, u), uz = ease == 1 || ease == 2 || ease == 3 ? u : Ease(0, u), us = Ease(0, u);
            // 손이 모서리를 넘어 윗면으로 갈 때는 높이가 먼저 올라가게(손목이 모서리 귀퉁이를 뚫지 않게)
            float uhy = b.hy > a.hy + 0.02f ? 1f - (1f - us) * (1f - us) : us;
            return new Key
            {
                pz = Mathf.Lerp(a.pz, b.pz, uz), py = Mathf.Lerp(a.py, b.py, uy),
                pitch = Mathf.Lerp(a.pitch, b.pitch, us), bend = Mathf.Lerp(a.bend, b.bend, us),
                hz = Mathf.Lerp(a.hz, b.hz, us), hy = Mathf.Lerp(a.hy, b.hy, uhy), hW = Mathf.Lerp(a.hW, b.hW, us), grip = Mathf.Lerp(a.grip, b.grip, us),
                lz = Mathf.Lerp(a.lz, b.lz, uz), ly = Mathf.Lerp(a.ly, b.ly, ease == 2 ? uy : us), lW = Mathf.Lerp(a.lW, b.lW, us),
                rz = Mathf.Lerp(a.rz, b.rz, uz), ry = Mathf.Lerp(a.ry, b.ry, ease == 2 ? uy : us), rW = Mathf.Lerp(a.rW, b.rW, us),
            };
        }

        /// <summary>마지막 열쇠를 이어 받아 고친 새 열쇠</summary>
        static Key Next(List<Key> ks, float dur, int ease = 0) { var k = ks[ks.Count - 1]; k.dur = dur; k.ease = ease; return k; }

        /// <summary>올라선 뒤(발 올리기 → 일어서기 → 풀기). 짚고 오르기 · 매달려 오르기가 같이 쓴다</summary>
        void AddTopOut(List<Key> ks, float h, float sIn, bool crouch, float hip, float ank)
        {
            // 오른발을 모서리 위로 들어(벽 앞에서 윗면 + 0.12m) 귀퉁이를 뚫지 않게
            var k = Next(ks, 0.15f); k.pz = -0.12f; k.py = h + 0.24f; k.pitch = 28f; k.bend = 30f; k.rz = -0.12f; k.ry = h + 0.14f; k.rW = 1f; ks.Add(k);
            k = Next(ks, 0.20f); k.pz = 0.04f; k.py = h + 0.46f; k.pitch = 32f; k.bend = 24f; k.hz = 0.05f; k.rz = 0.16f; k.ry = h + ank; k.lz = -0.25f; k.ly = Mathf.Max(ank, h - 0.5f); ks.Add(k);
            // 왼발도 모서리 위로 들어 올린 뒤 일어선다
            k = Next(ks, 0.20f); k.pz = Mathf.Min(sIn, 0.22f); k.py = h + hip * 0.75f; k.pitch = 22f; k.bend = 14f; k.hW = 0.5f; k.lz = -0.08f; k.ly = h + 0.15f; ks.Add(k);
            k = Next(ks, 0.25f); k.pz = sIn; k.py = h + (crouch ? hip * 0.70f : hip); k.pitch = crouch ? 14f : 0f; k.bend = crouch ? 18f : 0f;
            k.hW = 0f; k.grip = 0f; k.lz = sIn - 0.02f; k.ly = h + ank; k.rz = sIn + 0.03f; k.ry = h + ank; ks.Add(k);
            k = Next(ks, 0.15f); k.lW = 0f; k.rW = 0f; ks.Add(k);
        }

        List<Key> BuildKeys(ParkourMove m, float h, float zs, float sIn, bool crouch, float speed)
        {
            float hip = HipH, ank = AnkleH, leg = LegLen, gr = GripReach;
            var ks = new List<Key>();
            ks.Add(new Key { pz = zs, py = hip, lz = zs, ly = ank, rz = zs, ry = ank });
            Key k;
            float stand0 = m == ParkourMove.DropDown ? -0.32f : m == ParkourMove.StepUp ? -0.36f : -0.42f;
            if (zs < stand0 - 0.05f)
            {
                // 다가가기(걷던 · 달리던 속도로, 최소 1.4 m/s)
                k = Next(ks, (stand0 - zs) / Mathf.Max(1.4f, speed), 3); k.pz = stand0; k.lz = stand0; k.rz = stand0; ks.Add(k);
            }
            switch (m)
            {
                case ParkourMove.StepUp:
                {
                    // 앞발을 벽 앞에서 윗면 위 0.12m까지 들고 → 윗면에 얹고 → 딛고 일어선다(손 없음, 무릎 · 엉덩이 힘 1.6 m/s)
                    k = Next(ks, 0.12f); k.pz = -0.34f; k.py = hip - 0.03f; k.pitch = 8f; k.bend = 6f; k.rz = -0.14f; k.ry = h + 0.12f; k.rW = 1f; k.lz = -0.36f; k.lW = 1f; ks.Add(k);
                    k = Next(ks, 0.10f); k.rz = 0.14f; k.ry = h + ank; ks.Add(k);
                    k = Next(ks, h / 1.6f); k.pz = 0.12f; k.py = h + hip - 0.06f; k.pitch = 10f; k.lz = -0.06f; k.ly = h + 0.15f; ks.Add(k);
                    k = Next(ks, 0.16f); k.pz = sIn; k.py = h + (crouch ? hip * 0.7f : hip); k.pitch = crouch ? 14f : 0f; k.bend = crouch ? 18f : 0f;
                    k.lz = sIn - 0.02f; k.ly = h + ank; k.rz = sIn + 0.03f; ks.Add(k);
                    k = Next(ks, 0.12f); k.lW = 0f; k.rW = 0f; ks.Add(k);
                    break;
                }
                case ParkourMove.Mantle:
                {
                    // 손 짚기(높을수록 팔을 더 올려 0.15~0.19초) → 뛰어 밀기(탄도 + 1.2 m/s) → 발 올리기 → 일어서기
                    float plant = 0.15f + 0.05f * Mathf.Clamp(h - 1.25f, 0f, 1f);
                    k = Next(ks, plant); k.pz = -0.38f; k.py = hip - 0.08f; k.pitch = 8f; k.bend = 14f; k.hz = 0.03f; k.hy = h + 0.03f; k.hW = 1f; k.grip = 0f;
                    k.lz = -0.40f; k.ly = ank; k.lW = 1f; k.rz = -0.36f; k.ry = ank; k.rW = 1f; ks.Add(k);
                    float py = h + 0.02f;
                    k = Next(ks, MantleRiseTime(h, hip), 1); k.pz = -0.24f; k.py = py; k.pitch = 20f; k.bend = 32f;
                    k.lz = -0.20f; k.ly = Mathf.Max(ank, py - 0.95f); k.rz = -0.20f; k.ry = Mathf.Max(ank, py - 0.72f); ks.Add(k);
                    AddTopOut(ks, h, sIn, crouch, hip, ank);
                    break;
                }
                case ParkourMove.Hang:
                {
                    // 웅크림(반동) → 뛰기(√(2j/g) + 발끝 0.1초) → 받기(팔꿈치로 0.2초) → 당기기(1.0 m/s) → 밀기(1.2 m/s) → 발 올리기 → 일어서기
                    float j = Mathf.Clamp(h - gr + 0.03f, 0.05f, JumpRise + 0.05f);
                    float apex = hip + ToeRise + j, hang = h - (gr - hip) - 0.02f;
                    k = Next(ks, 0.25f); k.pz = -0.40f; k.py = hip - 0.14f; k.pitch = 16f; k.bend = 12f; k.lz = -0.42f; k.ly = ank; k.lW = 1f; k.rz = -0.38f; k.ry = ank; k.rW = 1f; ks.Add(k);
                    k = Next(ks, Mathf.Sqrt(2f * j / G) + 0.10f, 1); k.pz = -0.30f; k.py = apex; k.pitch = -4f; k.bend = -6f;
                    k.hz = -0.035f; k.hy = h - 0.06f; k.hW = 1f; k.grip = 1f; k.lz = -0.32f; k.ly = apex - leg * 0.97f; k.rz = -0.28f; k.ry = apex - leg * 0.92f; ks.Add(k);
                    k = Next(ks, 0.20f); k.py = hang; k.pitch = -2f; k.bend = 0f; k.lz = -0.20f; k.ly = hang - 0.72f; k.rz = -0.20f; k.ry = hang - 0.60f; ks.Add(k);
                    hangKeyIndex = ks.Count - 1;
                    float pullTo = h - 0.45f;
                    k = Next(ks, Mathf.Max(0.1f, pullTo - hang) / PullSpeed); k.pz = -0.27f; k.py = pullTo; k.pitch = 6f; k.bend = 10f; k.grip = 0.7f;
                    k.ly = pullTo - 0.62f; k.ry = pullTo - 0.42f; ks.Add(k);
                    k = Next(ks, 0.47f / PressSpeed); k.pz = -0.24f; k.py = h + 0.02f; k.pitch = 20f; k.bend = 32f; k.grip = 0f; k.hz = 0.03f; k.hy = h + 0.03f;
                    k.ly = Mathf.Max(ank, h - 0.93f); k.ry = Mathf.Max(ank, h - 0.70f); ks.Add(k);
                    AddTopOut(ks, h, sIn, crouch, hip, ank);
                    break;
                }
                case ParkourMove.DropDown:
                {
                    // 가장자리에 웅크려 손 짚기 → 밀기 → 낙하(√(2h/g)) → 무릎 받기(2d/v) → 일어서기. h = 떨어지는 높이(양수)
                    float hd = h, v = Mathf.Sqrt(2f * G * hd), dd = Mathf.Clamp(0.1f + 0.1f * hd, 0.15f, 0.45f);
                    k = Next(ks, 0.32f); k.pz = -0.24f; k.py = 0.58f; k.pitch = 26f; k.bend = 22f; k.hz = -0.10f; k.hy = 0.03f; k.hW = 1f; k.grip = 0f;
                    k.lz = -0.30f; k.ly = ank; k.lW = 1f; k.rz = -0.26f; k.ry = ank; k.rW = 1f; ks.Add(k);
                    k = Next(ks, 0.12f); k.pz = -0.05f; k.py = 0.62f; k.pitch = 16f; k.bend = 14f; k.hW = 0.4f; k.lz = -0.08f; k.rz = -0.06f; ks.Add(k);
                    k = Next(ks, Mathf.Sqrt(2f * hd / G), 2); k.pz = 0.52f; k.py = -hd + hip - 0.02f; k.pitch = 6f; k.bend = 6f; k.hW = 0f;
                    k.lz = 0.52f; k.ly = -hd + ank + 0.02f; k.rz = 0.58f; k.ry = -hd + ank + 0.02f; ks.Add(k);
                    k = Next(ks, 2f * dd / v, 1); k.pz = 0.58f; k.py = -hd + hip - dd; k.pitch = 18f; k.bend = 22f; k.lz = 0.55f; k.ly = -hd + ank; k.rz = 0.62f; k.ry = -hd + ank; ks.Add(k);
                    k = Next(ks, 0.25f + 0.06f * hd); k.pz = 0.60f; k.py = -hd + hip; k.pitch = 0f; k.bend = 0f; ks.Add(k);
                    k = Next(ks, 0.12f); k.lW = 0f; k.rW = 0f; ks.Add(k);
                    landImpact = v;
                    break;
                }
            }
            // 손이 처음 닿기 전 열쇠들은 그 첫 짚는 자리를 그대로 가리킨다(무게만 0 → 1): 바닥에서 출발한 목표를 따라 팔이 아래로 휘지 않게
            int firstHand = ks.FindIndex(x => x.hW > 0.01f);
            for (int i = 0; i < firstHand; i++) { var x = ks[i]; x.hz = ks[firstHand].hz; x.hy = ks[firstHand].hy; x.grip = ks[firstHand].grip; ks[i] = x; }
            return ks;
        }

        int hangKeyIndex = -1;
        float landImpact;

        // ---------------------------------------------------------------- 발 목표를 다리 길이 안에(2026-12-29 B3)

        /// <summary>닿지 않는 목표로 보는 거리 = 다리 길이 × 이 값(TwoBone 한계와 같음). 똑바로 선 다리(0.907 / 0.908m)는 건드리지 않는다.
        /// 벽 디딤도 이 거리에서 시작해 이어지게 한다(더 굽힌 자리로 잡으면 판정이 걸리는 순간 발이 한 프레임에 2~3cm 튄다)</summary>
        const float FootReachMaxK = 0.999f;
        const float FootSwitchTime = 0.1f;
        float footPullMax;
        readonly int[] footModePrev = { -1, -1 };
        readonly float[] footSwitchT = { 1f, 1f };
        readonly Vector3[] footPrev = new Vector3[2];

        /// <summary>
        /// 2026-12-29 B3 「오를 때마다 발 어긋남 25~30cm」: 열쇠의 발 자리가 다리 길이 밖이었다(진짜 어긋남 — keysim.py로 열쇠를 그대로 풀면
        /// 짚고 오르기 1.0m 「오른발 들기 · 얹기」 동안 왼발 +24~25cm(골반 윗면 +0.24m인데 왼발은 바닥), 2.0m 「뛰어 밀기」 +30cm, 매달리기 「뛰기」 +9~15cm로 로그 24.6~29.7cm와 맞음).
        /// 다리가 닿지 않는 목표에서 IK는 다리를 끝까지 뻗고 발이 허공에 뜬다. 닿는 자리로 옮긴다:
        /// - 앞면 앞(벽 쪽) 발이면 같은 수평 자리에서 닿는 높이까지 벽을 따라 올려, 그 높이의 실제 벽면에서 발목 0.13m 앞을 딛는다(벽 차고 오르기)
        /// - 벽 디딤이 안 되면(윗면 위 · 내려가기 · 벽이 없는 높이) 엉덩관절 → 목표 방향으로 닿는 끝까지(발이 늘어진다, 공중)
        /// </summary>
        Vector3 ReachFoot(Vector3 fp, ref int mode, Vector3 hj, Vector3 O, Vector3 inward, float h, bool drop, ref float pulled)
        {
            float reachMax = LegLen * FootReachMaxK, reach = reachMax - 0.003f; // 벽 디딤은 3mm 안쪽
            Vector3 dv = fp - hj; float dist = dv.magnitude;
            // 8mm 안쪽 차이는 그대로(똑바로 선 다리가 0.4mm 넘는 정도로 바닥 → 공중이 되어 발 방향이 뒤집히지 않게)
            if (dist <= reachMax + 0.008f || dist < 1e-4f) return fp;
            pulled = Mathf.Max(pulled, dist - reachMax);
            if (!drop && Vector3.Dot(fp - O, inward) < 0.02f)
            {
                Vector3 cand = fp;
                for (int it = 0; it < 2; it++)
                {
                    Vector3 hz = cand - hj; hz.y = 0f;
                    float hd = hz.magnitude;
                    if (hd >= reach * 0.98f) break;
                    float fy = hj.y - Mathf.Sqrt(reach * reach - hd * hd) + 0.005f - O.y; // 닿는 가장 낮은 높이(5mm 안쪽)
                    if (fy <= 0.15f || fy >= h - 0.03f) break;
                    Vector3 o = new Vector3(cand.x, O.y + fy, cand.z) - inward * 0.5f;
                    if (!RayNear(o, inward, 0.9f, out var wh)) break;
                    cand = wh.point - inward * 0.13f; cand.y = O.y + fy;
                    if ((cand - hj).magnitude <= reach * 1.002f) { mode = ParkourBodyIK.FootWall; return cand; }
                }
            }
            mode = ParkourBodyIK.FootAir;
            return hj + dv * (reachMax / dist);
        }

        /// <summary>매달린 채 [S]나 웅크리기를 누르고 있으면 손을 놓는다(뒤로 떨어져 착지)</summary>
        bool HangLetGo() => !player.UseVirtualInput && (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.C));

        // ---------------------------------------------------------------- 동작 실행

        IEnumerator Climb(ParkourLedge L)
        {
            Busy = true;
            player.MotionLocked = true;
            if (pose != null) pose.overlaySuppressed = true;
            bool ccWas = cc.enabled;
            cc.enabled = false;
            Vector3 up = Vector3.up, start = transform.position;
            Vector3 inward = L.inward, right = Vector3.Cross(up, inward);
            bool drop = L.move == ParkourMove.DropDown;
            float y0 = GroundY(start);
            Vector3 O = new Vector3(L.edge.x, y0, L.edge.z);
            float h = drop ? L.height : L.edge.y - y0;
            float zs = Vector3.Dot(start - O, inward);
            float sIn = drop ? 0.62f : Vector3.Dot(L.stand - O, inward);
            hangKeyIndex = -1;
            var keys = BuildKeys(L.move, h, zs, sIn, L.crouchEnd, player.PlanarVelocity.magnitude);
            Vector3 colPos0 = L.col != null ? L.col.transform.position : Vector3.zero;
            Quaternion rot0 = transform.rotation, rotT = Quaternion.LookRotation(inward, up);

            // 손마다 실제 앞면 · 윗면(가운데 줄에서 옆으로 0.22m): 짚는 자리를 그 물체 표면에 맞춘다
            float[] handFace = new float[2], handTop = new float[2];
            for (int s = 0; s < 2; s++)
            {
                float side = s == 0 ? -1f : 1f;
                Vector3 lat = right * (side * ParkourBodyIK.HandHalfWidth);
                handFace[s] = 0f; handTop[s] = drop ? y0 : L.edge.y;
                Vector3 o = O + lat - inward * 0.6f; o.y = drop ? y0 - 0.05f : L.edge.y - 0.05f;
                if (!drop && RayNear(o, inward, 1.2f, out var fh)) handFace[s] = Mathf.Clamp(Vector3.Dot(fh.point - O, inward), -0.2f, 0.2f);
                Vector3 tp = O + lat + inward * (drop ? -0.10f : handFace[s] + 0.06f); tp.y = (drop ? y0 : L.edge.y) + 0.3f;
                if (RayNear(tp, Vector3.down, 0.5f, out var th)) handTop[s] = th.point.y;
            }

            if (ik != null) ik.Begin(inward, L.col);
            footPullMax = 0f;
            footModePrev[0] = footModePrev[1] = -1; footSwitchT[0] = footSwitchT[1] = FootSwitchTime;
            float tTotal = 0f; foreach (var kk in keys) tTotal += kk.dur;
            float t = 0f, elapsed = 0f;
            int ki = 1;
            bool aborted = false, letGo = false;
            Vector3 lastRoot = start;
            while (ki < keys.Count)
            {
                float dt = Time.deltaTime;
                elapsed += dt;
                t += dt;
                while (ki < keys.Count && t >= keys[ki].dur)
                {
                    t -= keys[ki].dur; ki++;
                    // 매달린 자리(받기 끝)에서 손 놓기
                    if (L.move == ParkourMove.Hang && ki - 1 == hangKeyIndex && HangLetGo())
                    {
                        letGo = true;
                        var hk = keys[hangKeyIndex];
                        float rootH = Mathf.Max(0.05f, hk.py - HipH);
                        keys.RemoveRange(hangKeyIndex + 1, keys.Count - hangKeyIndex - 1);
                        var k = Next(keys, Mathf.Sqrt(2f * rootH / G), 2); k.pz = -0.42f; k.py = HipH - 0.05f; k.hW = 0f; k.lz = -0.44f; k.ly = AnkleH; k.rz = -0.40f; k.ry = AnkleH; keys.Add(k);
                        float v = Mathf.Sqrt(2f * G * rootH), dd = Mathf.Clamp(0.1f + 0.1f * rootH, 0.15f, 0.45f);
                        k = Next(keys, 2f * dd / v, 1); k.py = HipH - dd; k.pitch = 18f; k.bend = 20f; keys.Add(k);
                        k = Next(keys, 0.25f + 0.06f * rootH); k.py = HipH; k.pitch = 0f; k.bend = 0f; keys.Add(k);
                        k = Next(keys, 0.12f); k.lW = 0f; k.rW = 0f; keys.Add(k);
                        landImpact = v;
                    }
                }
                Key cur = ki < keys.Count ? Mix(keys[ki - 1], keys[ki], Mathf.Clamp01(t / Mathf.Max(1e-4f, keys[ki].dur)), keys[ki].ease) : keys[keys.Count - 1];

                // 골반 → 발 자리(카메라 · 경비 시야가 따라간다). 발밑보다 낮게는 두지 않는다
                Vector3 pelvis = O + inward * cur.pz + up * cur.py;
                // 발 자리 = 골반 − 골반 높이(바닥 아래로 잠깐 내려가도 그대로 둔다: 막으면 모서리를 넘는 순간 카메라가 0.3~0.5m 튄다. 충돌체는 꺼져 있다)
                Vector3 root = pelvis - up * HipH;
                transform.position = root;
                transform.rotation = Quaternion.Slerp(rot0, rotT, Mathf.Clamp01(elapsed / 0.15f));
                lastRoot = root;

                if (ik != null)
                {
                    float w = Mathf.Clamp01(elapsed / 0.12f);
                    if (ki >= keys.Count - 1) w *= 1f - Mathf.Clamp01(t / Mathf.Max(1e-4f, keys[keys.Count - 1].dur));
                    ik.weight = w;
                    ik.pelvis = pelvis; ik.pitch = cur.pitch; ik.bend = cur.bend;
                    for (int s = 0; s < 2; s++)
                    {
                        float side = s == 0 ? -1f : 1f;
                        Vector3 hp = O + right * (side * ParkourBodyIK.HandHalfWidth) + inward * (cur.hz + handFace[s]) + up * (cur.hy + (handTop[s] - (drop ? y0 : L.edge.y)));
                        if (s == 0) ik.handL = hp; else ik.handR = hp;
                        float fz = s == 0 ? cur.lz : cur.rz, fy = s == 0 ? cur.ly : cur.ry;
                        Vector3 fp = O + right * (side * ParkourBodyIK.FootHalfWidth) + inward * fz + up * fy;
                        int mode = ParkourBodyIK.FootAir;
                        if (!drop && fz < 0.02f && fy > 0.15f && fy < h - 0.03f)
                        {
                            // 벽 디딤: 그 높이 실제 벽면에서 발목 0.13m 앞
                            Vector3 o = fp - inward * 0.5f;
                            if (RayNear(o, inward, 0.9f, out var wh)) { fp = wh.point - inward * 0.13f; fp.y = O.y + fy; mode = ParkourBodyIK.FootWall; }
                        }
                        else if (RayNear(fp + up * 0.25f, Vector3.down, 0.4f, out var gh) && fp.y - gh.point.y < 0.12f) { fp.y = gh.point.y + AnkleH; mode = ParkourBodyIK.FootFlat; }
                        // 2026-12-29 B3: 다리 길이 밖 목표(발 어긋남 25~30cm)를 닿는 자리로
                        Vector3 hj = pelvis + right * (side * ik.thighHalf) - up * ik.thighDrop;
                        fp = ReachFoot(fp, ref mode, hj, O, inward, h, drop, ref footPullMax);
                        // 모드가 바뀌면(바닥 ↔ 벽 ↔ 공중) 목표를 0.1초에 걸쳐 옮긴다(한 프레임에 7cm 넘게 튀지 않게)
                        if (footModePrev[s] >= 0 && mode != footModePrev[s]) footSwitchT[s] = 0f;
                        footModePrev[s] = mode;
                        if (footSwitchT[s] < FootSwitchTime) { footSwitchT[s] += dt; fp = Vector3.Lerp(footPrev[s], fp, Mathf.Clamp01(footSwitchT[s] / FootSwitchTime)); }
                        footPrev[s] = fp;
                        if (s == 0) { ik.footL = fp; ik.footLW = cur.lW; ik.footLMode = mode; } else { ik.footR = fp; ik.footRW = cur.rW; ik.footRMode = mode; }
                    }
                    ik.handW = cur.hW; ik.grip = cur.grip;
                }

                // 못 하게 된 경우: 물체가 움직였다(3cm 넘게) · 게임이 멈췄다(잡힘 · 결과 화면)
                if (L.col != null && (L.col.transform.position - colPos0).sqrMagnitude > 0.0009f) { aborted = true; break; }
                if (!GameManager.GameplayActive || !player.InputEnabled) { aborted = true; break; }
                yield return null;
            }

            // 마무리: 끝 자리에 정확히 세우고 충돌체를 켠다
            Vector3 fin;
            if (aborted) fin = Vector3.Dot(lastRoot - O, inward) > 0.05f && !drop ? L.stand : new Vector3(start.x, y0, start.z);
            else if (letGo) fin = new Vector3(lastRoot.x, y0, lastRoot.z);
            else fin = L.stand;
            transform.position = fin;
            transform.rotation = rotT;
            if (ik != null) { ik.weight = 0f; ik.End(); }
            if (L.crouchEnd && !aborted && !letGo)
            {
                player.ForceCrouch = true; // 한 프레임 동안 PlayerController가 웅크린 키로 줄인다(위가 낮아 그대로 웅크린 채 남는다)
                yield return null;
                player.ForceCrouch = false;
            }
            Physics.SyncTransforms();
            cc.enabled = ccWas;
            if ((drop || letGo) && !aborted)
            {
                // 착지 소리(경비가 듣는 소음, 소리 파일은 넣지 않음): 착지 속도 4.4 m/s(1m)를 기준 1배로
                NoiseSystem.Emit(transform.position, vaultNoise * Mathf.Clamp(landImpact / 4.4f, 0.6f, 1.8f), gameObject);
                if (ActionDirector.Instance != null) ActionDirector.Instance.Impact(Mathf.Clamp(landImpact / 14f, 0.15f, 0.55f));
            }
            if (pose != null) pose.overlaySuppressed = false;
            player.MotionLocked = false;
            LastMove = L.move; ClimbCount++;
            LastClimbStats = $"{MoveName(L.move)}{(letGo ? "(손 놓음)" : "")}{(aborted ? "(중단)" : "")} 높이 {h:0.00}m 계획 {tTotal:0.00}s 실제 {elapsed:0.00}s"
                             + (ik != null ? $" 몸 뚫음 최대 {ik.maxPenCm:0.0}cm(보정 뒤 {ik.maxResidualCm:0.0}cm) 손 어긋남 최대 {ik.maxHandErrCm:0.0}cm 발 어긋남 최대 {ik.maxFootErrCm:0.0}cm 발 목표 당김 최대 {footPullMax * 100f:0.0}cm" : "")
                             + $" 끝 자리 ({fin.x:0.00},{fin.y:0.00},{fin.z:0.00}){(L.crouchEnd ? " 웅크림" : "")}";
            Debug.Log("[Parkour] " + LastClimbStats);
            cooldown = 0.25f;
            Busy = false;
        }
    }
}
