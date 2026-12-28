using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 전투 애니메이터 파라미터(ShadowProtocolAnimBuilder가 만든다). 컨트롤러에 있는 파라미터를 처음 한 번만 확인해 두고,
    /// 없는 파라미터는 조용히 건너뛴다.
    /// </summary>
    public sealed class CombatAnim
    {
        public static readonly int Attack = Animator.StringToHash("Attack");
        public static readonly int AttackIndex = Animator.StringToHash("AttackIndex");
        public static readonly int AttackSpeed = Animator.StringToHash("AttackSpeed");
        public static readonly int Hit = Animator.StringToHash("Hit");
        public static readonly int Block = Animator.StringToHash("Block");
        public static readonly int Dodge = Animator.StringToHash("Dodge");
        public static readonly int GuardAttack = Animator.StringToHash("GuardAttack");
        public static readonly int GuardHit = Animator.StringToHash("GuardHit");

        readonly Animator a;
        readonly HashSet<int> has = new HashSet<int>();

        public CombatAnim(Animator animator)
        {
            a = animator;
            if (a != null && a.runtimeAnimatorController != null)
                foreach (var p in a.parameters) has.Add(p.nameHash);
        }

        static readonly int[] Triggers = { Attack, Hit, Dodge, GuardAttack, GuardHit };

        /// <summary>다른 동작 트리거는 지우고 쏜다: 남은 트리거가 지금 동작이 끝난 뒤 한 번 더 재생되지 않게</summary>
        public void Fire(int h)
        {
            if (!has.Contains(h)) return;
            foreach (var t in Triggers) if (t != h && has.Contains(t)) a.ResetTrigger(t);
            a.SetTrigger(h);
        }
        public void SetInt(int h, int v) { if (has.Contains(h)) a.SetInteger(h, v); }
        public void SetFloat(int h, float v) { if (has.Contains(h)) a.SetFloat(h, v); }
        public void SetBool(int h, bool v) { if (has.Contains(h)) a.SetBool(h, v); }

        /// <summary>두 캐릭터 사이(가슴 높이)가 벽에 가리지 않았는가. 두 캐릭터 자신의 충돌체는 무시.</summary>
        public static bool Clear(Transform from, Transform to)
        {
            Vector3 p = from.position + Vector3.up * 1.2f, q = to.position + Vector3.up * 1.2f;
            foreach (var h in Physics.RaycastAll(p, q - p, Vector3.Distance(p, q), ~0, QueryTriggerInteraction.Ignore))
                if (!h.collider.transform.IsChildOf(from) && !h.collider.transform.IsChildOf(to) && h.collider.GetComponentInParent<GuardAI>() == null) return false; // 2026-12-26 Fable 6차 3번: 사이에 낀 다른 경비 몸은 벽이 아니다(여럿이 겹친 곳에서 무너진 경비에게 E가 안 먹었다)
            return true;
        }
    }
}
