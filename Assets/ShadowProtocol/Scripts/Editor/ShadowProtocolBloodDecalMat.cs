// 2026-12-28 실행판 바닥 핏자국 없음 고침(편집기 전용).
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 바닥 핏자국 데칼 재질 만들기(2026-12-28): 실행판 Player.log 「BloodDecal has a null UnityEngine.Material」 — 실행판에 HDRP/Decal을 쓰는
    /// 재질이 하나도 없어 빌드가 셰이더를 빼고, BloodFx.MakeDecalMaterial의 Shader.Find("HDRP/Decal")가 null이었다.
    /// Resources/SP_BloodDecal.mat(HDRP/Decal, BloodFx가 실행 중에 넣는 값과 같은 값 · 키워드)을 만들어 두면 Resources 재질이
    /// 셰이더와 그 키워드 변형을 빌드에 끌고 들어간다. BloodFx는 이 재질을 틀로 복제하고 값은 전처럼 모두 다시 넣는다(모습 같음).
    /// _COLORMAP 키워드는 HDRP가 색 지도가 붙었을 때만 켜므로, 4×4 흰 텍스처를 재질의 하위 에셋으로 붙인다(실행 중에는 얼룩 텍스처로 바뀜).
    /// 결과: Captures/blood_decal_mat.txt
    /// </summary>
    public static class ShadowProtocolBloodDecalMat
    {
        const string MatPath = "Assets/ShadowProtocol/Resources/SP_BloodDecal.mat";
        const string Out = "Captures/blood_decal_mat.txt";

        [MenuItem("ShadowProtocol/Make Blood Decal Material 1228")]
        public static void Run()
        {
            var log = new StringBuilder();
            log.AppendLine("[핏자국 데칼 재질] " + System.DateTime.Now.ToString("HH:mm:ss"));
            try
            {
                var sh = Shader.Find("HDRP/Decal");
                if (sh == null) { log.AppendLine("실패: HDRP/Decal 셰이더를 못 찾음"); return; }
                var m = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
                bool made = m == null;
                if (made)
                {
                    m = new Material(sh) { name = "SP_BloodDecal" };
                    AssetDatabase.CreateAsset(m, MatPath);
                }
                else if (m.shader != sh) m.shader = sh;

                Texture2D key = null;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(MatPath)) if (o is Texture2D t) { key = t; break; }
                if (key == null)
                {
                    key = new Texture2D(4, 4, TextureFormat.RGBA32, false) { name = "SP_BloodDecal_KeywordTex" };
                    var px = new Color32[16];
                    for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                    key.SetPixels32(px); key.Apply(false, false);
                    AssetDatabase.AddObjectToAsset(key, m);
                }

                // BloodFx.MakeDecalMaterial과 같은 값(색은 BloodFx.SplatColor를 그대로 읽는다)
                var fi = typeof(BloodFx).GetField("SplatColor", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Color col = fi != null ? (Color)fi.GetValue(null) : new Color(0.20f, 0.012f, 0.010f, 0.95f);
                m.SetTexture("_BaseColorMap", key);
                m.SetColor("_BaseColor", col);
                m.SetFloat("_AffectAlbedo", 1f);
                m.SetFloat("_AffectNormal", 0f);
                m.SetFloat("_AffectMetal", 0f);
                m.SetFloat("_AffectAO", 0f);
                m.SetFloat("_AffectSmoothness", 0f);
                m.SetFloat("_AffectEmission", 0f);
                m.SetFloat("_DecalBlend", 1f);
                m.enableInstancing = true;
                HDMaterial.ValidateMaterial(m);
                m.EnableKeyword("_COLORMAP");
                m.EnableKeyword("_MATERIAL_AFFECTS_ALBEDO");
                EditorUtility.SetDirty(m);
                AssetDatabase.SaveAssets();
                AssetDatabase.ImportAsset(MatPath, ImportAssetOptions.ForceUpdate);

                var r = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
                log.AppendLine((made ? "새로 만듦: " : "고침: ") + MatPath);
                if (r == null) { log.AppendLine("실패: 저장 뒤 다시 읽지 못함"); return; }
                log.AppendLine($"셰이더 {r.shader.name}, 지원 {r.shader.isSupported}, 인스턴싱 {r.enableInstancing}, 색 {r.GetColor("_BaseColor")}");
                log.AppendLine($"색 지도 {(r.GetTexture("_BaseColorMap") != null ? r.GetTexture("_BaseColorMap").name : "없음")}");
                log.AppendLine("키워드: " + string.Join(" ", r.shaderKeywords));
                log.AppendLine($"_COLORMAP {r.IsKeywordEnabled("_COLORMAP")}, _MATERIAL_AFFECTS_ALBEDO {r.IsKeywordEnabled("_MATERIAL_AFFECTS_ALBEDO")}");
                var passes = new StringBuilder();
                for (int i = 0; i < r.passCount; i++) passes.Append(r.GetPassName(i)).Append(r.GetShaderPassEnabled(r.GetPassName(i)) ? "(켜짐) " : "(꺼짐) ");
                log.AppendLine("패스: " + passes);
                log.AppendLine("끝");
            }
            catch (System.Exception e) { log.AppendLine("예외: " + e); }
            finally
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Out));
                File.WriteAllText(Out, log.ToString());
                Debug.Log(log.ToString());
            }
        }
    }
}
