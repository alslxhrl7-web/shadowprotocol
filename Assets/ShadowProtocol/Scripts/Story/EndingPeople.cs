using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 결말 장면의 민간인 인물 4명(아내 · 아들 · 변호사 · 구급대원)을 Resources에서 불러온다.
    /// 모델: Resources/Ending/People/&lt;FamilyA|FamilyB|Lawyer|Paramedic&gt;.fbx (만든 곳: ArtSource/ending_people_20261215).
    ///  - 키가 모델에 들어 있다(아내 1.58 · 아들 1.76 · 변호사 1.74 · 구급대원 1.75 m). 발바닥 y = 0, 정면 +z.
    ///  - 뼈 53개. 이름은 결말 코드(EndingCinematics.Actor)가 찾는 이름 그대로다:
    ///    Root/Hips/Spine/Spine1/Spine2/Neck/Head, Left·Right + Shoulder/Arm/ForeArm/Hand, UpLeg/Leg/Foot/ToeBase,
    ///    손가락은 Left·RightHand + Thumb/Index/Middle/Ring/Pinky + 1~3.
    ///  - 기본 자세는 A자세(팔을 40도 내림, 손가락 살짝 굽힘). Animator는 없다(뼈를 코드로 직접 돌린다).
    ///  - 가져오기 설정과 재질은 편집기 메뉴 「ShadowProtocol/배경 교체/결말 인물」이 맞춘다.
    /// </summary>
    public static class EndingPeople
    {
        public const string ResourceDir = "Ending/People/";
        public const string FamilyA = "FamilyA", FamilyB = "FamilyB", Lawyer = "Lawyer", Paramedic = "Paramedic";
        static readonly string[] Roles = { FamilyA, FamilyB, Lawyer, Paramedic };

        static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();

        /// <summary>EndingCinematics의 역할 번호(0 아내 · 1 아들 · 2 변호사 · 3 구급대원) → 모델 이름. 범위 밖이면 null</summary>
        public static string RoleName(int role) { return role >= 0 && role < Roles.Length ? Roles[role] : null; }

        static string Normalize(string role)
        {
            if (string.IsNullOrEmpty(role)) return null;
            foreach (var r in Roles) if (string.Equals(r, role, StringComparison.OrdinalIgnoreCase)) return r;
            if (string.Equals(role, "Medic", StringComparison.OrdinalIgnoreCase)) return Paramedic;
            return null;
        }

        /// <summary>
        /// 인물 하나를 parent 아래에 세운다(자리 0 · 회전 0 · 크기 1 — 발바닥이 parent 높이, 앞이 parent의 +z).
        /// role: "FamilyA" · "FamilyB" · "Lawyer" · "Paramedic"("Medic"도 받는다). 모델이 없으면 null.
        /// </summary>
        public static GameObject Spawn(string role, Transform parent)
        {
            string n = Normalize(role);
            if (n == null) return null;
            var prefab = Resources.Load<GameObject>(ResourceDir + n);
            if (prefab == null) return null;
            var go = UnityEngine.Object.Instantiate(prefab, parent, false);
            go.name = n;
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            foreach (var an in go.GetComponentsInChildren<Animator>(true)) an.enabled = false; // 뼈를 직접 돌리므로 끈다
            foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                s.updateWhenOffscreen = true; // 자세가 바뀌어도 화면 밖 판정이 틀리지 않게
                s.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            return go;
        }

        /// <summary>불러온 인물의 스킨 메시(없으면 null)</summary>
        public static SkinnedMeshRenderer Skin(GameObject person)
        {
            return person != null ? person.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
        }

        /// <summary>
        /// 뼈대와 메시를 빌려 쓸 「본」(꺼진 채로 숨겨 둔 인물 하나, 역할마다 한 번만 만든다)의 스킨 메시. 모델이 없으면 null.
        /// EndingCinematics.MakeActor가 경비 모델(FindHuman) 대신 이것을 src로 쓰면 나머지 코드는 그대로 돈다.
        /// 씬이 바뀌어 본이 사라지면 다음에 부를 때 다시 만든다.
        /// </summary>
        public static SkinnedMeshRenderer Template(string role)
        {
            string n = Normalize(role);
            if (n == null) return null;
            GameObject go;
            if (!templates.TryGetValue(n, out go) || go == null)
            {
                go = Spawn(n, null);
                if (go == null) return null;
                go.name = "EndingPersonTemplate_" + n;
                go.hideFlags = HideFlags.HideInHierarchy | HideFlags.DontSave;
                go.SetActive(false);
                templates[n] = go;
            }
            var s = Skin(go);
            return s != null && s.sharedMesh != null && s.bones != null && s.bones.Length >= 15 ? s : null;
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var r = Find(t.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }

        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };

        /// <summary>
        /// 한 손의 손가락을 손바닥 쪽으로 만다(지금 자세에서 더 굽힌다 — 자세를 다시 잡은 뒤마다 한 번 부른다).
        /// degrees: 마디마다 굽히는 각(들것 손잡이를 쥐는 손 약 60, 편한 손 0~15). thumb: 엄지에 곱하는 비율.
        /// 뼈의 축에 기대지 않고 손 모양(손목 → 검지 · 새끼 뿌리)에서 손바닥 방향을 구해 돌린다. root = 인물의 뿌리(뼈가 그 아래 있으면 된다).
        /// </summary>
        public static void CurlFingers(Transform root, bool left, float degrees, float thumb = 0.4f)
        {
            if (root == null) return;
            string side = left ? "Left" : "Right";
            Transform hand = Find(root, side + "Hand"), index = Find(root, side + "HandIndex1"), pinky = Find(root, side + "HandPinky1");
            if (hand == null || index == null || pinky == null) return;
            Vector3 palm = Vector3.Cross(index.position - hand.position, pinky.position - hand.position);
            if (palm.sqrMagnitude < 1e-12f) return;
            palm = palm.normalized * (left ? 1f : -1f); // 손바닥에서 나가는 방향
            foreach (string f in Fingers)
            {
                Vector3 n = palm;
                Transform prev = hand;
                for (int i = 1; i <= 3; i++)
                {
                    Transform b = Find(hand, side + "Hand" + f + i);
                    if (b == null) break;
                    Transform next = i < 3 ? Find(b, side + "Hand" + f + (i + 1)) : null;
                    Vector3 d = next != null ? next.position - b.position : b.position - prev.position;
                    prev = b;
                    if (d.sqrMagnitude < 1e-12f) continue;
                    Vector3 axis = Vector3.Cross(d.normalized, n);
                    if (axis.sqrMagnitude < 1e-10f) continue;
                    float k = degrees * (f == "Thumb" ? thumb : 1f) * (i == 1 ? 0.85f : 1f);
                    Quaternion q = Quaternion.AngleAxis(k, axis.normalized);
                    b.rotation = q * b.rotation;
                    n = q * n;
                }
            }
        }
    }
}
