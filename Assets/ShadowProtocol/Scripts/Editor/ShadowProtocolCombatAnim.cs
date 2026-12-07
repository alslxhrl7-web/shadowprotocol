using UnityEditor.Animations;
using UnityEngine;
using ClipFn = System.Func<string, string, UnityEngine.AnimationClip>;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 전투 애니메이터 상태·파라미터(2026-12-07). ShadowProtocolAnimBuilder가 컨트롤러를 만들 때 부른다.
    /// 새 클립이 오면 이름만 맞추면 된다: 플레이어 ghost7@Attack1/2/3·HitReact·Block(Ghost7 클립 목록에 이미 있음),
    /// 경비 Final/&lt;모델&gt;@Attack·HitReact(빌더 CombatDefs). 없으면 대체 클립: 공격 StandStab, 회피 Roll, 경비 공격 Talk, 경비 피격 HitFall 앞부분.
    /// 공격 재생 배율은 AttackSpeed 파라미터로 실행 중에 넣는다(PlayerCombat: comboImpactFrame/30 / comboHitTime, 타별).
    /// 경비 공격 배율은 guardImpactFrame/30 / guardWindup(주먹이 닿는 순간 = 피해 시각).
    /// 수치(돌아가는 시각·대체 배율)는 CombatSettings.
    /// </summary>
    public static class ShadowProtocolCombatAnim
    {
        const string P = ShadowProtocolAnimBuilder.Player;
        const AnimatorControllerParameterType Trigger = AnimatorControllerParameterType.Trigger;

        public static void AddPlayer(AnimatorController ctrl, AnimatorState loco, ClipFn clip)
        {
            var s = CombatSettings.Current;
            ctrl.AddParameter("Attack", Trigger);
            ctrl.AddParameter("AttackIndex", AnimatorControllerParameterType.Int);
            ctrl.AddParameter(new AnimatorControllerParameter { name = "AttackSpeed", type = AnimatorControllerParameterType.Float, defaultFloat = 1f });
            ctrl.AddParameter("Dodge", Trigger);
            ctrl.AddParameter("Block", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;

            var stab = clip(P, "StandStab");
            for (int i = 0; i < 3; i++)
            {
                var c = clip(P, "Attack" + (i + 1));
                var st = Add(sm, loco, "Attack" + (i + 1), c ?? stab, 1f, c != null ? s.comboExit : s.fallbackAttackExit, "Attack", i, s.comboBlend);
                if (st != null) { st.speedParameterActive = true; st.speedParameter = "AttackSpeed"; }
            }
            // 회피: 구르기 클립 85%가 dodgeDuration에 끝나게
            var roll = clip(P, "Roll");
            if (roll != null) Add(sm, loco, "Dodge", roll, roll.length * 0.85f / Mathf.Max(0.1f, s.dodgeDuration), 0.85f, "Dodge");
            var hit = clip(P, "HitReact");
            if (hit != null) { ctrl.AddParameter("Hit", Trigger); Add(sm, loco, "HitReact", hit, 1f, s.clipExit, "Hit", self: true); }
        }

        /// <summary>상체 레이어 막기(클립이 있을 때만. CharacterAnimDriver는 Block 상태가 있을 때만 레이어를 올린다)</summary>
        public static void AddPlayerBlock(AnimatorStateMachine upper, AnimatorState empty, AnimationClip block)
        {
            if (block == null) return;
            var st = upper.AddState("Block");
            st.motion = block;
            var on = upper.AddAnyStateTransition(st);
            on.AddCondition(AnimatorConditionMode.If, 0f, "Block");
            on.hasExitTime = false; on.duration = 0.08f; on.canTransitionToSelf = false;
            var off = st.AddTransition(empty);
            off.AddCondition(AnimatorConditionMode.IfNot, 0f, "Block");
            off.hasExitTime = false; off.duration = 0.12f;
        }

        public static void AddGuard(AnimatorController ctrl, AnimatorState loco, string who, ClipFn clip)
        {
            var s = CombatSettings.Current;
            ctrl.AddParameter("GuardAttack", Trigger);
            ctrl.AddParameter("GuardHit", Trigger);
            var sm = ctrl.layers[0].stateMachine;
            var atk = clip(who, "Attack");
            float atkSpeed = atk != null ? s.guardImpactFrame / 30f / Mathf.Max(0.05f, s.guardWindup) : s.guardFallbackAttackSpeed;
            Add(sm, loco, "Attack", atk ?? clip(who, "Talk"), atkSpeed, atk != null ? s.clipExit : s.guardFallbackAttackExit, "GuardAttack", -1, s.guardAttackBlend);
            var hr = clip(who, "HitReact");
            Add(sm, loco, "HitReact", hr ?? clip(who, "HitFall"), 1f, hr != null ? s.clipExit : s.guardFallbackHitExit, "GuardHit", self: true);
        }

        /// <summary>어느 상태에서든 trigger(+ AttackIndex == index)로 들어가 exit(정규화)에 이동 동작으로 돌아오는 상태.
        /// blend = 들어가는 섞기(초). self = 같은 상태 중에 다시 들어갈 수 있음(피격: 트리거가 남아 끝난 뒤 한 번 더 재생되지 않게)</summary>
        static AnimatorState Add(AnimatorStateMachine sm, AnimatorState back, string name, Motion m, float speed, float exit, string trigger, int index = -1, float blend = 0.06f, bool self = false)
        {
            if (m == null) return null;
            var st = sm.AddState(name);
            st.motion = m;
            st.speed = speed;
            var t = sm.AddAnyStateTransition(st);
            t.AddCondition(AnimatorConditionMode.If, 0f, trigger);
            if (index >= 0) t.AddCondition(AnimatorConditionMode.Equals, index, "AttackIndex");
            t.hasExitTime = false; t.duration = blend; t.canTransitionToSelf = self;
            var o = st.AddTransition(back);
            o.hasExitTime = true; o.exitTime = exit; o.duration = 0.15f;
            return st;
        }
    }
}
