using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 홀 캣워크 경사로 다듬기(2026-12-11 플레이 점검: Ramp_W·Ramp_E가 무늬 없는 회색 상자 그대로라 눈에 띔).
    /// - 경사로 상자 자체에 미끄럼 방지 철판 재질(Tools/gen_ramp_texture.py, 약 0.6 m 한 칸 반복)을 입힌다(충돌·NavMesh는 그대로).
    /// - 양옆에 노란 안전 도장 테두리(옆판), 윗면에 0.45 m 간격 미끄럼 방지 턱(높이 1.2 cm). 둘 다 콜라이더 없음.
    /// ScenePolish 묶음 안에 덧붙인다(다시 실행하면 지워지고 새로 생김). 경사로 재질 교체는 씬에 남고 다시 해도 같다.
    /// </summary>
    public static class ShadowProtocolScenePolishRamps
    {
        const string TexDir = "Assets/ShadowProtocol/Textures/Interior/";
        const float TileM = 0.6f;

        public static void Build(Transform root)
        {
            var plate = ShadowProtocolScenePolish.LitMat("Ramp_Plate", Color.white, 0.75f, 0.42f);
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "ramp_plate.png");
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(TexDir + "ramp_plate_n.png");
            if (col == null) { Debug.LogWarning("[ShadowProtocol] 경사로 텍스처 없음 — Tools/gen_ramp_texture.py 를 먼저 실행"); return; }
            plate.SetTexture("_BaseColorMap", col);
            if (nrm != null) { plate.SetTexture("_NormalMap", nrm); plate.SetFloat("_NormalScale", 0.8f); }
            HDMaterial.ValidateMaterial(plate);
            var paint = ShadowProtocolScenePolish.LitMat("Ramp_SafetyPaint", new Color(0.62f, 0.45f, 0.05f), 0.2f, 0.38f);
            var cleat = ShadowProtocolScenePolish.LitMat("Ramp_Cleat", new Color(0.16f, 0.165f, 0.17f), 0.85f, 0.35f);

            var group = new GameObject("Ramps").transform;
            group.SetParent(root, false);
            int n = 0;
            foreach (string name in new[] { "Ramp_W", "Ramp_E" })
            {
                var ramp = GameObject.Find(name);
                if (ramp == null) { Debug.LogWarning("[ShadowProtocol] 경사로 없음: " + name); continue; }
                var t = ramp.transform;
                Vector3 size = t.lossyScale; // Box(): 단위 큐브를 (폭, 두께, 길이)로 늘린 것
                var mr = ramp.GetComponent<MeshRenderer>();
                if (mr == null) continue;

                // 큐브 윗면 UV는 0..1 한 장 → 재질 하나를 두 경사로가 같이 쓰도록 반복 수는 Renderer 쪽(MaterialPropertyBlock은 저장 안 됨)이
                // 아니라 경사로별 재질로 둔다. 두 경사로 크기가 같아 사실상 같은 값.
                var m = ShadowProtocolScenePolish.LitMat("Ramp_Plate_" + name, Color.white, 0.75f, 0.42f);
                m.CopyPropertiesFromMaterial(plate);
                m.SetTextureScale("_BaseColorMap", new Vector2(size.x / TileM, size.z / TileM));
                HDMaterial.ValidateMaterial(m);
                EditorUtility.SetDirty(m);
                mr.sharedMaterial = m;

                // 옆판(노란 안전 도장): 경사로 양 끝 가장자리를 따라, 윗면보다 6 cm 솟게
                foreach (float s in new[] { -1f, 1f })
                {
                    Vector3 p = t.position + t.right * s * (size.x * 0.5f + 0.04f) + t.up * 0.03f;
                    var b = ShadowProtocolScenePolish.Block(group, name + "_Stringer", p, Vector3.one, paint);
                    b.transform.rotation = t.rotation;
                    b.transform.localScale = new Vector3(0.08f, size.y + 0.06f, size.z);
                    Shadows(b);
                }
                // 미끄럼 방지 턱
                for (float z = -size.z * 0.5f + 0.3f; z < size.z * 0.5f - 0.2f; z += 0.45f)
                {
                    Vector3 p = t.position + t.up * (size.y * 0.5f + 0.006f) + t.forward * z;
                    var b = ShadowProtocolScenePolish.Block(group, name + "_Cleat", p, Vector3.one, cleat);
                    b.transform.rotation = t.rotation;
                    b.transform.localScale = new Vector3(size.x - 0.12f, 0.012f, 0.035f);
                    Shadows(b);
                }
                n++;
            }
            Debug.Log($"[ShadowProtocol] 경사로 다듬기: {n}개(미끄럼 방지 철판·안전 도장 옆판·턱)");
        }

        // Block()은 먼 배경용이라 그림자를 끈다 — 가까이서 보는 경사로 부품은 켠다
        static void Shadows(GameObject go)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
        }
    }
}
