using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 배경 교체 — 결말 인물(2026-12-15). 결말 장면의 민간인 4명(아내 · 아들 · 변호사 · 구급대원) 모델의 가져오기 설정과 재질을 맞춘다.
    /// 모델: Assets/ShadowProtocol/Resources/Ending/People/&lt;FamilyA|FamilyB|Lawyer|Paramedic&gt;.fbx
    /// 텍스처: 같은 폴더 Textures/&lt;이름&gt;_{BaseColor,Normal,Mask}.png (Mask = HDRP 마스크: R 금속 0 · G AO · A 매끈함)
    /// 재질: 같은 폴더 Materials/&lt;이름&gt;.mat (HDRP/Lit) — FBX 안의 재질 「&lt;이름&gt;_Mat」에 연결한다.
    /// 2026-12-15 MPFB 머리: 메시 하나에 재질 칸이 더 있다 — 「&lt;이름&gt;_&lt;부위&gt;」(Skin · Hair · HairFuzz · Brow · Lash · Eye, 변호사는 Glasses).
    ///  텍스처 Textures/&lt;이름&gt;_&lt;부위&gt;_{BaseColor,Normal,Mask}.png, 재질 Materials/&lt;이름&gt;_&lt;부위&gt;.mat.
    ///  머리카락 · 보풀 · 눈썹 · 속눈썹은 알파 카드 → 알파 클리핑 + 양면. 텍스처가 없는 부위는 건너뛴다.
    /// 뼈대: Generic(Animator는 런타임에 끔) — 결말 코드(EndingCinematics.Actor)가 뼈를 이름으로 찾아 직접 돌린다.
    /// 씬은 건드리지 않는다. 불러오기는 런타임의 EndingPeople.Spawn / Template.
    /// 메뉴: ShadowProtocol/배경 교체/결말 인물
    /// </summary>
    public static class ShadowProtocolEndingPeople
    {
        public const string Dir = "Assets/ShadowProtocol/Resources/Ending/People";
        const string TexDir = Dir + "/Textures";
        const string MatDir = Dir + "/Materials";
        const string SkinProfilePath = "Packages/com.unity.render-pipelines.high-definition/Runtime/RenderPipelineResources/SkinDiffusionProfile.asset";
        static readonly string[] Names = { "FamilyA", "FamilyB", "Lawyer", "Paramedic" };
        static readonly float[] Heights = { 1.58f, 1.76f, 1.74f, 1.75f };

        /// <summary>머리 부위 재질(부위 이름, 알파 컷오프(0 = 불투명), 노멀 세기)</summary>
        static readonly (string part, float cutoff, float normal)[] HeadParts =
        {
            ("Skin", 0f, 1f), ("Hair", 0.5f, 1f), ("HairFuzz", 0.45f, 0.8f), ("Brow", 0.3f, 0f), ("Lash", 0.3f, 0f), ("Eye", 0f, 0f), ("Glasses", 0f, 0f),
        };

        // 결말 코드가 찾는 뼈(EndingCinematics.Actor: Aim · Lean · Arm · Nod, MakeActor: 정면 · 발목)
        static readonly string[] NeededBones =
        {
            "Hips", "Spine", "Neck", "Head",
            "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand",
            "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
        };

        [MenuItem("ShadowProtocol/배경 교체/결말 인물")]
        static void MenuApply() { Debug.Log("[배경 교체·결말 인물] " + Apply()); }

        /// <summary>가져오기 설정 · 재질을 맞추고 점검 결과를 글로 돌려준다(여러 번 불러도 같다)</summary>
        public static string Apply()
        {
            var log = new StringBuilder();
            if (!AssetDatabase.IsValidFolder(Dir)) return "폴더 없음: " + Dir;
            AssetDatabase.Refresh();
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
            int ok = 0;
            for (int i = 0; i < Names.Length; i++)
            {
                string name = Names[i];
                string fbx = $"{Dir}/{name}.fbx";
                if (AssetImporter.GetAtPath(fbx) as ModelImporter == null) { log.AppendLine($"  {name}: FBX 없음({fbx})"); continue; }
                // 2026-12-15: 재질 · 텍스처를 먼저 다 만든다. 텍스처 SaveAndReimport가 도중에 끼면 먼저 잡아 둔 ModelImporter의
                // 재질 연결(AddRemap)이 풀려 마지막 부위만 남았다(재질 7칸 중 1칸만 연결).
                var mat = BuildMaterial(name, log);
                var parts = new System.Collections.Generic.List<(string part, Material m)>();
                foreach (var hp in HeadParts)
                {
                    var pm = BuildPartMaterial(name, hp.part, hp.cutoff, hp.normal);
                    if (pm != null) parts.Add((hp.part, pm));
                }
                AssetDatabase.SaveAssets();
                var imp = AssetImporter.GetAtPath(fbx) as ModelImporter;
                foreach (var p in parts)
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_" + p.part), p.m);

                imp.globalScale = 1f;
                imp.useFileScale = true;
                imp.importCameras = false;
                imp.importLights = false;
                imp.importVisibility = false;
                imp.importBlendShapes = true;                        // 2026-12-15: 눈 감기 표정 모양(Blink) — 깜빡임은 EndingActorLife
                imp.importAnimation = false;
                imp.animationType = ModelImporterAnimationType.Generic; // 2026-12-15: None이면 Unity가 뼈대를 빼고 일반 메시로 가져온다(스킨 메시 없음) → Generic. Animator는 EndingPeople이 끈다
                imp.optimizeGameObjects = false;                    // 뼈 Transform이 그대로 있어야 한다
                imp.isReadable = false;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.CalculateMikk;
                imp.skinWeights = ModelImporterSkinWeights.Standard; // 정점마다 뼈 4개(모델도 4개 이하로 정리돼 있다)
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                imp.materialLocation = ModelImporterMaterialLocation.InPrefab;
                if (mat != null) imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name + "_Mat"), mat);
                imp.SaveAndReimport();

                if (Check(name, fbx, Heights[i], mat, parts.ConvertAll(x => x.m), log)) ok++;
            }
            AssetDatabase.SaveAssets();
            return $"인물 {ok}/{Names.Length}명 정상\n{log}";
        }

        static bool Check(string name, string fbx, float height, Material mat, System.Collections.Generic.List<Material> parts, StringBuilder log)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var smr = go != null ? go.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (smr == null || smr.sharedMesh == null) { log.AppendLine($"  {name}: 스킨 메시 없음"); return false; }
            var missing = new StringBuilder();
            foreach (string b in NeededBones)
            {
                bool found = false;
                foreach (var t in smr.bones) if (t != null && t.name == b) { found = true; break; }
                if (!found) missing.Append(b).Append(' ');
            }
            // 키: 메시 경계 상자의 여덟 꼭짓점을 월드로 옮겨 높이를 잰다(메시 노드가 돌아가 있어도 맞게)
            Bounds mb = smr.sharedMesh.bounds;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 8; k++)
            {
                Vector3 c = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f));
                float y = smr.transform.TransformPoint(c).y;
                lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
            }
            var used = new System.Collections.Generic.HashSet<Material>(smr.sharedMaterials);
            bool matOk = mat != null && used.Contains(mat);
            foreach (var pm in parts) if (!used.Contains(pm)) matOk = false;
            bool good = missing.Length == 0 && Mathf.Abs((hi - lo) - height) < 0.03f && Mathf.Abs(lo) < 0.02f && matOk;
            long tris = 0;
            for (int k = 0; k < smr.sharedMesh.subMeshCount; k++) tris += smr.sharedMesh.GetIndexCount(k) / 3;
            log.AppendLine($"  {name}: 뼈 {smr.bones.Length}개 · 삼각형 {tris} · 키 {hi - lo:F2} m(발 {lo:F3}) · 재질 {smr.sharedMaterials.Length}칸 {(matOk ? "연결됨" : "연결 안 됨")}"
                           + EyeInfo(smr) + (missing.Length > 0 ? " · 없는 뼈: " + missing : "") + (good ? "" : "  ← 확인 필요"));
            return good;
        }

        /// <summary>2026-12-15 눈 깜빡임 · 시선: 눈알 뼈(LeftEye · RightEye)와 눈 감기 표정 모양(Blink)이 있는지</summary>
        static string EyeInfo(SkinnedMeshRenderer smr)
        {
            int eyes = 0;
            foreach (var t in smr.bones) if (t != null && (t.name.EndsWith("LeftEye") || t.name.EndsWith("RightEye"))) eyes++;
            bool blink = smr.sharedMesh.GetBlendShapeIndex("Blink") >= 0;
            return $" · 눈알 뼈 {eyes}개 · 눈 감기 {(blink ? "있음" : "없음")}";
        }

        /// <summary>HDRP/Lit 재질. BaseColor가 없으면 null</summary>
        static Material BuildMaterial(string name, StringBuilder log)
        {
            string bc = $"{TexDir}/{name}_BaseColor.png", nm = $"{TexDir}/{name}_Normal.png", mk = $"{TexDir}/{name}_Mask.png";
            SetImporter(bc, false, true);
            SetImporter(nm, true, false);
            SetImporter(mk, false, false);
            var tb = AssetDatabase.LoadAssetAtPath<Texture2D>(bc);
            if (tb == null) { log.AppendLine($"  {name}: 바탕색 텍스처 없음({bc})"); return null; }
            var tn = AssetDatabase.LoadAssetAtPath<Texture2D>(nm);
            var tm = AssetDatabase.LoadAssetAtPath<Texture2D>(mk);
            string path = $"{MatDir}/{name}.mat";
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) { log.AppendLine("  HDRP/Lit 셰이더를 찾지 못함"); return null; }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", tb);
            m.SetTexture("_NormalMap", tn);
            m.SetFloat("_NormalScale", 0.7f); // 생성 모델의 노멀 잡티를 조금 누른다
            m.SetTexture("_MaskMap", tm);
            m.SetFloat("_Metallic", 0f);
            if (tm == null) m.SetFloat("_Smoothness", 0.3f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>머리 부위 HDRP/Lit 재질. 그 부위의 BaseColor 텍스처가 없으면 null(변호사만 안경이 있다)</summary>
        static Material BuildPartMaterial(string name, string part, float cutoff, float normalScale)
        {
            string stem = $"{TexDir}/{name}_{part}";
            string bc = stem + "_BaseColor.png", nm = stem + "_Normal.png", mk = stem + "_Mask.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(bc) == null) return null;
            SetImporter(bc, false, true, cutoff);
            SetImporter(nm, true, false);
            SetImporter(mk, false, false);
            var sh = Shader.Find("HDRP/Lit");
            if (sh == null) return null;
            string path = $"{MatDir}/{name}_{part}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(bc));
            var tn = normalScale > 0f ? AssetDatabase.LoadAssetAtPath<Texture2D>(nm) : null;
            m.SetTexture("_NormalMap", tn);
            m.SetFloat("_NormalScale", normalScale);
            m.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(mk));
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            // 2026-12-15 불쾌한 골짜기 줄이기
            //  피부: 빛이 살 속으로 스며들었다 나오는 "피하 산란"(HDRP 기본 피부 확산 프로필). 없으면 밀랍 · 플라스틱처럼 보인다.
            //  눈: 젖은 막(클리어 코트) + 높은 매끈함 → 눈동자에 맺히는 반사(캐치라이트). 반사 없는 눈이 "죽은 눈"의 큰 원인.
            if (part == "Skin")
            {
                var prof = AssetDatabase.LoadAssetAtPath<DiffusionProfileSettings>(SkinProfilePath);
                if (prof != null)
                {
                    m.SetFloat("_MaterialID", 0f); // Subsurface Scattering
                    HDMaterial.SetDiffusionProfile(m, prof);
                    m.SetFloat("_SubsurfaceMask", 1f);
                    m.SetFloat("_TransmissionEnable", 0f);
                }
                m.SetFloat("_SmoothnessRemapMax", 0.55f); // 피부 유분: 너무 번들거리지도, 분칠처럼 메마르지도 않게
            }
            else
            {
                m.SetFloat("_MaterialID", 1f); // Standard
            }
            if (part == "Eye")
            {
                m.SetFloat("_SmoothnessRemapMin", 0.88f);
                m.SetFloat("_SmoothnessRemapMax", 0.95f);
                m.SetFloat("_CoatMask", 1f);
            }
            else m.SetFloat("_CoatMask", 0f);
            bool card = cutoff > 0f;
            // 알파 카드(머리카락 · 눈썹 · 속눈썹): 불투명 + 알파 클리핑, 양면(뒷면 노멀 뒤집기)
            m.SetFloat("_SurfaceType", 0f);
            m.SetFloat("_AlphaCutoffEnable", card ? 1f : 0f);
            m.SetFloat("_AlphaCutoff", card ? cutoff : 0.5f);
            m.SetFloat("_AlphaCutoffShadow", card ? cutoff : 0.5f);
            m.SetFloat("_DoubleSidedEnable", card ? 1f : 0f);
            m.SetFloat("_DoubleSidedNormalMode", 0f); // Flip
            m.doubleSidedGI = card;
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static void SetImporter(string path, bool normal, bool srgb, float alphaCutoff = 0f)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool changed = false;
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != type) { ti.textureType = type; changed = true; }
            if (!normal && ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; changed = true; }
            if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; changed = true; }
            if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
            if (ti.alphaIsTransparency) { ti.alphaIsTransparency = false; changed = true; }
            if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; changed = true; }
            // 알파 카드: 멀리서 밉맵이 내려가도 머리카락이 얇아져 사라지지 않게 알파 덮임을 유지
            bool keep = alphaCutoff > 0f;
            if (ti.mipMapsPreserveCoverage != keep) { ti.mipMapsPreserveCoverage = keep; changed = true; }
            if (keep && Mathf.Abs(ti.alphaTestReferenceValue - alphaCutoff) > 1e-4f) { ti.alphaTestReferenceValue = alphaCutoff; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
    }
}
