using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 양손을 사람 손 모델로 바꾼다(메시 · 재질: Resources/GuardGear/SP_Hand_* · SP_HandSkin_*, 만들기: Tools/PistolGrip/human_*.py → 메뉴 Guard Pistol Assets).
    /// 손가락 뼈는 새 마디 자리로 옮긴다: 애니메이션은 손가락 회전만 써서 동작은 그대로다. 봉 쥔 손 측정(GuardGear) · 총 쥔 손(GuardPistol)보다 먼저 부른다
    /// </summary>
    public static class GuardHands
    {
        static string Short(string s) => s.Substring(s.LastIndexOf(':') + 1);

        public static SkinnedMeshRenderer Apply(GameObject root)
        {
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (s.sharedMesh == null) continue; if (s.sharedMesh.name.StartsWith("SP_Hand_")) return s;
                string n = s.sharedMesh.name; var m = Resources.Load<Mesh>("GuardGear/SP_Hand_" + n); if (m == null) continue;
                var mat = Resources.Load<Material>("GuardGear/SP_HandSkin_" + (n.EndsWith("_body") ? n.Substring(0, n.Length - 5) : n)); if (mat == null) { Debug.LogError("[ShadowProtocol] 경비 손 재질 없음: " + n); continue; }
                var old = s.sharedMesh.bindposes; var bp = m.bindposes; var bones = s.bones; s.sharedMesh = m;
                var mats = new System.Collections.Generic.List<Material>(s.sharedMaterials); while (mats.Count > m.subMeshCount - 1) mats.RemoveAt(mats.Count - 1); mats.Add(mat); s.sharedMaterials = mats.ToArray();
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null || !Short(bones[i].name).Contains("Hand") || Short(bones[i].name).EndsWith("Hand")) continue;
                    int p = System.Array.IndexOf(bones, bones[i].parent); if (p < 0 || (bp[i] == old[i] && bp[p] == old[p])) continue;
                    if (bp[i] != old[i]) bones[i].localPosition = (bp[p] * bp[i].inverse).GetColumn(3);
                }
                return s;
            }
            return null;
        }
    }
}
