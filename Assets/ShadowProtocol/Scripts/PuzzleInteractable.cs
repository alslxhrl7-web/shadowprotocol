using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>E로 상호작용하는 퍼즐 장치(키패드·쪽지·배전반)의 공통 부모.</summary>
    public abstract class PuzzleInteractable : MonoBehaviour
    {
        public static readonly List<PuzzleInteractable> All = new List<PuzzleInteractable>();

        public float radius = 1.5f;
        [Tooltip("적응형 지휘에 기록되는 퍼즐 ID")]
        public string puzzleId = "Puzzle";
        public string puzzleLabel = "퍼즐";

        protected virtual void OnEnable() { All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        public virtual bool Available => true;
        public abstract string PromptText { get; }
        public abstract void Interact(PlayerTools tools);

        public bool InRange(Vector3 p)
        {
            Vector3 d = transform.position - p;
            if (Mathf.Abs(d.y - 1f) > 1.6f) return false;
            d.y = 0f;
            return d.magnitude <= radius;
        }

        /// <summary>2026-12-26 Fable 7차 10번 「복도에서 벽 뒤 사무실 화이트보드를 읽을 수 있음」(92→93): 주인공 가슴에서 장치까지 벽 · 문에 막히면 안내도 E도 안 된다.
        /// 장치 자신(자식 포함) · 사람 몸 · 장치 바로 앞 SightSlack m 안에서 닿은 것(장치를 붙인 벽 · 책상)은 막힘으로 보지 않는다</summary>
        const float SightSlack = 0.35f;
        /// <summary>읽어서 알아내는 장치(쪽지 · 메모 · 화이트보드)만 벽 막힘을 본다(키패드 · 배전반은 예전 그대로)</summary>
        public virtual bool NeedsSight => false;
        static readonly RaycastHit[] sightHits = new RaycastHit[16];
        public bool Reachable(Vector3 p)
        {
            Vector3 from = p + Vector3.up * 1.3f, to = transform.position, d = to - from;
            float len = d.magnitude;
            if (len < 0.05f) return true;
            int n = Physics.RaycastNonAlloc(from, d / len, sightHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++)
            {
                var h = sightHits[k];
                if (h.distance > len - SightSlack) continue;
                Transform t = h.collider.transform;
                if (t.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerController>() != null || h.collider.GetComponentInParent<GuardAI>() != null) continue;
                return false;
            }
            return true;
        }

        /// <summary>근처 경비에게 들리는 소리(오답·힌트)</summary>
        protected void MakeNoise(float r)
        {
            NoiseSystem.Emit(transform.position, r, gameObject);
        }

        public static PuzzleInteractable Nearest(Vector3 p)
        {
            PuzzleInteractable best = null;
            float bd = float.MaxValue;
            foreach (var i in All)
            {
                if (i == null || !i.Available || !i.InRange(p) || (i.NeedsSight && !i.Reachable(p))) continue;
                float d = (i.transform.position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }
    }
}
