using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 2026-12-27 10차 「경비 추격(울타리 문)」: 들킨 뒤 MaxPursuers명(2026-12-28부터 3명)까지만 쫓아오고 나머지는 자기 자리를 지킨다.
    /// 놓치면(LoseSightSeconds초) 마지막으로 본 자리까지만 와서 살피고, 지금 숨은 자리로 곧장 오지 않는다. 못 찾으면 순찰로 돌아간다(GuardAI 수색 → 순찰).
    /// 첫째 밤 야드 울타리 문에서 경비 길(NavMesh)이 끊겨 있으면 문 너머로 길을 잇는다(GateLinkCheck, 결과는 로그에 남김).
    /// </summary>
    public static class GuardPursuit
    {
        /// <summary>한 번에 쫓는 경비 수 상한(먼저 본 경비 포함)</summary>
        public const int MaxPursuers = 3; // 2026-12-28 Fable 10차: 2 → 3. 무전(GuardAI.ShareAlert)뿐 아니라 전투 합류(GuardCombat.JoinNearby)도 이 상한을 지킨다
        /// <summary>이 시간 넘게 못 보면 마지막 본 자리에서 수색으로</summary>
        public const float LoseSightSeconds = 3.5f;
        /// <summary>수색 시작 자리가 주인공 지금 자리에서 이 거리 안이고 마지막 본 자리에서 멀면 쓰지 않는다(숨은 자리로 곧장 오지 않게)</summary>
        public const float HideSpotAvoid = 3.5f, NearLastKnown = 3f;
        /// <summary>자기 자리를 지키는 경비가 경보 쪽으로 내딛는 거리(m)</summary>
        public const float HoldStep = 1.5f;

        /// <summary>시험 기록용: 마지막 무전에서 쫓으러 간 수 · 자리를 지킨 수</summary>
        public static int LastFollowers, LastHolders;

        /// <summary>무전을 들은 경비를 쫓는 쪽 · 지키는 쪽으로 나눈다(이미 경보인 경비 수를 빼고 가까운 순서로)</summary>
        public static void Split(GuardAI from, List<GuardAI> heard, List<GuardAI> follow, List<GuardAI> hold)
        {
            follow.Clear(); hold.Clear();
            int alerted = 0;
            foreach (var g in GuardAI.All) if (g != null && !g.IsKnockedOut && g.State == GuardState.Alert) alerted++;
            int slots = Mathf.Max(0, MaxPursuers - alerted);
            Vector3 c = from != null ? from.transform.position : Vector3.zero;
            heard.Sort((a, b) => (a.transform.position - c).sqrMagnitude.CompareTo((b.transform.position - c).sqrMagnitude));
            foreach (var g in heard)
            {
                if (g == null) continue;
                if (follow.Count < slots) follow.Add(g); else hold.Add(g);
            }
            LastFollowers = follow.Count; LastHolders = hold.Count;
        }

        /// <summary>수색 시작 자리 거르기: 주인공이 지금 숨은 자리 곁이고 마지막으로 본 자리와 멀면 버린다</summary>
        public static Vector3? FilterSearchPoint(Vector3? point, Vector3 lastKnown, PlayerController player)
        {
            if (!point.HasValue || player == null) return point;
            Vector3 p = point.Value, me = player.transform.position;
            p.y = me.y;
            Vector3 lk = lastKnown; lk.y = me.y;
            if (Vector3.Distance(p, me) < HideSpotAvoid && Vector3.Distance(p, lk) > NearLastKnown) return null;
            return point;
        }

        /// <summary>자기 자리를 지키는 경비가 설 자리: 지금 자리에서 경보 쪽으로 HoldStep m(길 위)</summary>
        public static Vector3 HoldPoint(Vector3 self, Vector3 alertAt)
        {
            Vector3 d = alertAt - self; d.y = 0f;
            Vector3 want = d.sqrMagnitude > 0.01f ? self + d.normalized * Mathf.Min(HoldStep, d.magnitude) : self;
            return NavMesh.SamplePosition(want, out NavMeshHit hit, 1f, NavMesh.AllAreas) ? hit.position : self;
        }

        // ---------------- 울타리 문 길 ----------------

        static GameObject gateCheck;

        /// <summary>밤 배치 뒤 부른다(2026-12-28부터 모든 밤): 길 막기(carve)가 적용된 다음 문 양쪽 길이 이어졌는지 재고, 끊겼으면 잇는다</summary>
        public static void EnsureGateLink()
        {
            if (gateCheck != null) Object.Destroy(gateCheck);
            gateCheck = new GameObject("GuardPursuit_GateLink");
            gateCheck.AddComponent<GateLinkCheck>();
        }

        // 야드 출입문(NightLayout.GateLeafSolid 설명): 문 통로 z -5.83 ~ -3.08, 울타리 줄 x 약 -40.4. 서쪽이 부두(밖), 동쪽이 야드(안)
        public static readonly Vector3 GateOutside = new Vector3(-43.2f, 0f, -4.45f), GateInside = new Vector3(-37.6f, 0f, -4.45f);
        public const float GateLinkWidth = 2.0f;
        /// <summary>시험 기록용: 마지막 검사 결과(「이어짐」 · 「끊김 → 이음」 · 「끊김, 잇기 실패」 · 「문 자리 길 없음」)</summary>
        public static string GateStatus = "";

        public static float PathLength(NavMeshPath path)
        {
            float len = 0f;
            var cs = path.corners;
            for (int i = 1; i < cs.Length; i++) len += Vector3.Distance(cs[i - 1], cs[i]);
            return len;
        }
    }

    /// <summary>울타리 문 양쪽 길 검사 · 잇기(물체가 사라지면 이은 길도 지운다)</summary>
    public class GateLinkCheck : MonoBehaviour
    {
        NavMeshLinkInstance link;
        bool linked;

        System.Collections.IEnumerator Start()
        {
            yield return new WaitForSeconds(1.5f); // 길 막기(carve)는 다음 갱신에 적용된다
            int agentType = 0;
            foreach (var g in GuardAI.All)
            {
                var ag = g != null ? g.GetComponent<NavMeshAgent>() : null;
                if (ag != null) { agentType = ag.agentTypeID; break; }
            }
            var filter = new NavMeshQueryFilter { agentTypeID = agentType, areaMask = NavMesh.AllAreas };
            if (!NavMesh.SamplePosition(GuardPursuit.GateOutside, out NavMeshHit a, 1.5f, filter) ||
                !NavMesh.SamplePosition(GuardPursuit.GateInside, out NavMeshHit b, 1.5f, filter))
            {
                GuardPursuit.GateStatus = "문 자리 길 없음";
                Debug.Log("[ShadowProtocol] 울타리 문 길 검사: 문 양쪽 1.5m 안에 경비 길이 없음 — 잇지 않음");
                yield break;
            }
            var path = new NavMeshPath();
            bool ok = NavMesh.CalculatePath(a.position, b.position, filter, path) && path.status == NavMeshPathStatus.PathComplete;
            float straight = Vector3.Distance(a.position, b.position);
            float len = ok ? GuardPursuit.PathLength(path) : -1f;
            var firstStatus = path.status;
            if (ok && len <= straight * 2.5f)
            {
                GuardPursuit.GateStatus = "이어짐";
                Debug.Log($"[ShadowProtocol] 울타리 문 길 검사: 이어짐(길이 {len:0.0}m, 곧은 거리 {straight:0.0}m, 꺾임 {path.corners.Length})");
                yield break;
            }
            var data = new NavMeshLinkData
            {
                startPosition = a.position, endPosition = b.position, width = GuardPursuit.GateLinkWidth,
                bidirectional = true, area = 0, agentTypeID = agentType, costModifier = -1f,
            };
            link = NavMesh.AddLink(data);
            linked = true;
            bool after = NavMesh.CalculatePath(a.position, b.position, filter, path) && path.status == NavMeshPathStatus.PathComplete;
            GuardPursuit.GateStatus = after ? "끊김 → 이음" : "끊김, 잇기 실패";
            Debug.Log($"[ShadowProtocol] 울타리 문 길 검사: {(ok ? $"돌아가는 길만 있음({len:0.0}m)" : $"끊김({firstStatus})")} → 문 너머로 길 이음(폭 {GuardPursuit.GateLinkWidth}m), 다시 잼: {(after ? "이어짐" : "여전히 끊김")}");
        }

        void OnDestroy()
        {
            if (linked) NavMesh.RemoveLink(link);
            linked = false;
        }
    }
}
