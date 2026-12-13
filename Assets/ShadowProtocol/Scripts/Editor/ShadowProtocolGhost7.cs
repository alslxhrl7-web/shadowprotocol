using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 주인공 교체(2026-12-03 사용자 지시): VARCO 3D "공성계: 빈 성의 무대" 플로우의 GHOST-7 잠입 로봇
    /// (Generate3D 12k 사각면·T자세·4K PBR → Rig humanoid → Animate run / crouch_forward_walk / forward_roll / jump_stab_land).
    /// 원본: ArtSource/Characters/ghost7/01_varco_source/*.fbx (VARCO에서 FBX로 내려받음, git 제외).
    /// 2026-12-03 오후: Blender 다듬기 완료본으로 교체(05_final_export: 키 1.80m, LOD0/1/2, 2K 텍스처, 클립 4개) +
    /// 등 뒤 암살용 "StandStab"(서서 찌르기, VARCO 목록에 없어 Blender에서 키프레임 제작 — 02_blender_work/anim_stand_stab).
    ///
    /// 메뉴 ShadowProtocol/Import Ghost7 (VARCO): 모델·클립을 프로젝트로 복사해 Humanoid로 설정하고 HDRP 재질(ORM → 마스크 맵)을 만든다.
    /// 로봇에 없는 동작(대기·걷기·웅크린 대기·던지기·뛰어넘기·슬라이딩)은 기존 클립을 Humanoid로 옮겨 쓴다(ShadowProtocolAnimBuilder).
    /// </summary>
    public static class ShadowProtocolGhost7
    {
        public const string SrcDir = "ArtSource/Characters/ghost7/05_final_export/";
        /// <summary>
        /// 2026-12-13 사용자 지시("바꿔 끼우고 보폭이랑 칼 겹침도 맞춰"): 하회탈·도포 GHOST-7(VARCO 컨셉 → Generate3D → Rig, Blender build_final.py).
        /// 모델·텍스처·손 칼 소품은 이 폴더에서, 동작 클립은 그대로 SrcDir(옛 리그)에서 가져와 Humanoid로 옮겨 쓴다.
        /// 옛 모델은 ArtSource/Characters/ghost7/05_final_export/ghost7_final.fbx 그대로(되돌리려면 이 값을 SrcDir로).
        /// </summary>
        public const string ModelSrcDir = "ArtSource/Characters/ghost7_hahoe/05_final_export/";
        /// <summary>
        /// 클립 아바타의 기준 자세를 모델 것으로 덮을지. 옛 모델은 클립과 같은 리그라 덮어도 같았다. 하회탈 모델은 쉼 자세가 다르므로(목 49°, 팔 17°, 발 15°)
        /// 덮으면 클립 곡선이 엉뚱한 기준으로 근육값이 된다 → 클립은 자기 파일의 뼈대를 기준으로 삼고 Humanoid가 새 모델로 옮긴다.
        /// </summary>
        public const bool MatchClipSkeleton = false;
        public const string ModelDir = "Assets/ShadowProtocol/Models/Ghost7/";
        public const string AnimDir = "Assets/ShadowProtocol/Animations/Ghost7/";
        public const string ModelPath = ModelDir + "ghost7.fbx";
        public const string MaterialPath = ModelDir + "ghost7_mat.mat";
        // 2026-12-09 후드·머리 재제작: FBX의 두 번째 재질 "ghost7_head"(후드·발라클라바·얼굴판·칼라) → 따로 굽은 텍스처(ghost7_head_*.png)
        public const string HeadMaterialPath = ModelDir + "ghost7_head_mat.mat";
        public const string HeadMaterialName = "ghost7_head";
        /// <summary>게임 키(m). VARCO 메시는 높이 약 1m로 정규화돼 있어 AttachModel이 이 키로 늘린다.</summary>
        public const float TargetHeight = 1.80f;

        /// <summary>(원본 파일, 게임 클립 이름, 반복)</summary>
        public static readonly (string src, string name, bool loop)[] Clips =
        {
            ("ghost7@Run.fbx", "Run", true),
            ("ghost7@CrouchWalk.fbx", "CrouchWalk", true),
            ("ghost7@Roll.fbx", "Roll", false),
            ("ghost7@JumpStab.fbx", "JumpStab", false),
            ("ghost7@StandStab.fbx", "StandStab", false),
            // 2026-12-03: 서 있을 때도 로봇 자기 동작으로(여성 요원 클립을 옮겨 쓰면 팔이 벌어지고, 느린 걷기 + 로봇 달리기가 섞여 다리가 꼬였다)
            ("ghost7@Walk.fbx", "Walk", true),
            ("ghost7@Idle1.fbx", "Idle", true),
            ("ghost7@Idle2.fbx", "Idle2", true),
            ("ghost7@CrouchKneelIdle.fbx", "CrouchKneelIdle", true),
            // 전투(2026-12-07, VARCO 제작 중): 원본이 05_final_export에 생기면 가져온다(없으면 건너뜀)
            ("ghost7@Attack1.fbx", "Attack1", false), ("ghost7@Attack2.fbx", "Attack2", false), ("ghost7@Attack3.fbx", "Attack3", false),
            ("ghost7@HitReact.fbx", "HitReact", false), ("ghost7@Block.fbx", "Block", true),
            // 2026-12-13: VARCO 출발·멈춤(left/right_foot_stop, 몸 이동 포함으로 뽑음). 출발은 오른발 멈춤 클립 앞부분(서 있다 걷기 시작).
            // 재생 위치는 CharacterAnimDriver가 거리 표(Ghost7LocoTables)로 맞춘다(언리얼 Distance Matching).
            ("ghost7@WalkStopL.fbx", "StopL", false), ("ghost7@WalkStopR.fbx", "StopR", false), ("ghost7@WalkStopR.fbx", "StartWalk", false),
            // 2026-12-13 사용자 지시 "뛰다 멈추는건 찾아서 집어넣고 제자리돌기 걸으면꺽기도 집어넣어": VARCO running_stop · standing_turn06 · turn12/13 · walk_left/right_90_turn.
            // 회전 클립은 몸 회전을 포즈에 굽지 않는다(lockRootRotation 꺼짐) — 회전은 CharacterAnimDriver가 클립의 회전 곡선(Ghost7LocoTables)대로 캐릭터 자체를 돌린다.
            ("ghost7@RunStopA.fbx", "RunStop", false), ("ghost7@Turn90R.fbx", "Turn90R", false),
            ("ghost7@Turn180L.fbx", "Turn180L", false), ("ghost7@Turn180R.fbx", "Turn180R", false),
            ("ghost7@WalkTurnL.fbx", "WalkTurnL", false), ("ghost7@WalkTurnR.fbx", "WalkTurnR", false),
        };

        public static string ClipPath(string name) => AnimDir + "ghost7@" + name + ".fbx";

        /// <summary>찌르기 소품(칼). StabProps가 RightHand 뼈 아래에 붙인다. 2026-12-07: 손가락 뼈로 칼을 쥐므로 주먹 쥔 손 소품은 뺐다.</summary>
        public static readonly string[] Props = { "ghost7_prop_knife" };
        public static string PropPrefabPath(string name) => ModelDir + name + ".prefab";

        /// <summary>
        /// 2026-12-04: Unity가 자식 하나뿐인 빈 루트를 없애거나 축 변환 회전(−90,0,0)을 루트에 남길 수 있어,
        /// 가져온 계층을 쓰지 않고 루트를 새로 만들어 LOD0 메시만 로컬 0/0/1로 붙인다(refine_ai_parts.md "소켓 규약").
        /// </summary>
        static void BuildProp(string name, Material mat, StringBuilder sb)
        {
            string fbx = ModelDir + name + ".fbx";
            if (AssetImporter.GetAtPath(fbx) is ModelImporter mi)
            {
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.SaveAndReimport();
            }
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var mf = src != null ? src.GetComponentsInChildren<MeshFilter>(true).OrderBy(f => f.name.Contains("LOD0") ? 0 : 1).FirstOrDefault() : null;
            if (mf == null) { sb.AppendLine("[Ghost7] 소품 메시 없음 " + fbx); return; }
            var root = new GameObject(name);
            var mesh = new GameObject(mf.name);
            mesh.transform.SetParent(root.transform, false);
            mesh.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = mesh.AddComponent<MeshRenderer>();
            // 2026-12-13: 하회탈 칼 소품은 재질 칸 2개(0 날, 1 손잡이) — 몸 아틀라스 UV가 아니라 따로 만든 금속·옻칠 재질
            if (mf.sharedMesh.subMeshCount >= 2) mr.sharedMaterials = new[] { PlainMat(ModelDir + "ghost7_knife_blade.mat", new Color(0.60f, 0.62f, 0.64f), 1f, 0.80f),
                                                                              PlainMat(ModelDir + "ghost7_knife_grip.mat", new Color(0.035f, 0.033f, 0.03f), 0f, 0.55f) };
            else mr.sharedMaterial = mat;
            PrefabUtility.SaveAsPrefabAsset(root, PropPrefabPath(name));
            Object.DestroyImmediate(root);
            sb.AppendLine($"[Ghost7] 소품 {PropPrefabPath(name)}: 메시 {mf.sharedMesh.name} 정점 {mf.sharedMesh.vertexCount}");
        }
        static Material PlainMat(string path, Color c, float metallic, float smooth)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("HDRP/Lit");
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metallic); m.SetFloat("_Smoothness", smooth);
            HDMaterial.ValidateMaterial(m); EditorUtility.SetDirty(m);
            return m;
        }
        public static bool Present => AssetImporter.GetAtPath(ModelPath) != null;

        static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

        [MenuItem("ShadowProtocol/Import Ghost7 (VARCO)")]
        public static void ImportMenu() => Debug.Log(Import());

        public static string Import()
        {
            var sb = new StringBuilder();
            EnsureFolder(ModelDir.TrimEnd('/'));
            EnsureFolder(AnimDir.TrimEnd('/'));
            if (!CopyIn(ModelSrcDir + "ghost7_final.fbx", ModelPath)) return "[Ghost7] 원본 모델 없음: " + ModelSrcDir + "ghost7_final.fbx";
            foreach (var c in Clips) CopyIn(SrcDir + c.src, ClipPath(c.name));
            foreach (var p in Props) if (!CopyIn(ModelSrcDir + p + ".fbx", ModelDir + p + ".fbx")) CopyIn(SrcDir + p + ".fbx", ModelDir + p + ".fbx");
            AssetDatabase.Refresh();

            // ---- 모델: Humanoid(아바타는 이 모델), 텍스처 꺼내기 → HDRP 재질
            var imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            ResetHuman(imp); // 원본 파일이 바뀌면(.meta에 남은 예전 뼈대 정보) 아바타가 깨진다 → 비우고 자동 매핑
            imp.animationType = ModelImporterAnimationType.Human;
            imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            imp.importAnimation = false;
            imp.isReadable = true; // 손이 몸을 파고들지 않게 몸 단면을 메시 꼭짓점에서 잰다(CharacterProceduralPose.BuildTubes)
            imp.importCameras = false; imp.importLights = false;
            imp.importBlendShapes = true; imp.importBlendShapeNormals = ModelImporterNormals.None; // 후드 흔들림 셰이프(HoodSway.cs), 1.4cm라 법선은 계산하지 않는다
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            imp.SaveAndReimport();
            // 텍스처: Blender 최종본은 FBX 밖 textures 폴더(2K). 예전 VARCO 추출본(base_color·normal·orm.png)은 지운다.
            string texDir = ModelDir + "Textures";
            EnsureFolder(texDir);
            foreach (var old in new[] { "base_color.png", "normal.png", "orm.png" }) AssetDatabase.DeleteAsset(texDir + "/" + old);
            foreach (var t in new[] { "ghost7_base_color.png", "ghost7_normal.png", "ghost7_orm.png", "ghost7_head_base_color.png", "ghost7_head_normal.png", "ghost7_head_orm.png" })
                if (!CopyIn(ModelSrcDir + "textures/" + t, texDir + "/" + t) && ModelSrcDir == SrcDir) CopyIn(SrcDir + "textures/" + t, texDir + "/" + t);
            AssetDatabase.Refresh();
            var mat = BuildMaterial(texDir, "ghost7_", MaterialPath, sb);
            // 2026-12-13: 이미 외부 재질로 연결된 칸은 FBX 하위 재질 목록에 안 나온다 → 연결 목록도 본다(하회탈 텍스처를 새로 구웠는데 머리 재질·발광 맵이 옛것으로 남았다)
            bool hasHead = AssetDatabase.LoadAllAssetRepresentationsAtPath(ModelPath).OfType<Material>().Any(m => m.name == HeadMaterialName)
                || ((ModelImporter)AssetImporter.GetAtPath(ModelPath)).GetExternalObjectMap().Keys.Any(k => k.type == typeof(Material) && k.name == HeadMaterialName);
            var headMat = hasHead && File.Exists(Path.Combine(ProjectRoot, texDir + "/ghost7_head_base_color.png")) ? BuildMaterial(texDir, "ghost7_head_", HeadMaterialPath, sb) : mat;
            imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            foreach (var m in AssetDatabase.LoadAllAssetRepresentationsAtPath(ModelPath).OfType<Material>())
                imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), m.name == HeadMaterialName ? headMat : mat);
            imp.SaveAndReimport();
            var avatar = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Avatar>().FirstOrDefault();
            sb.AppendLine($"[Ghost7] 모델 {ModelPath}: 아바타 {(avatar != null ? avatar.name + " human=" + avatar.isHuman + " valid=" + avatar.isValid : "없음")}");
            foreach (var p in Props) BuildProp(p, mat, sb);

            // ---- 클립: Humanoid, 뼈 대응·기준 자세는 모델과 같게, 수평 이동은 루트 모션(재생 때 버림) → 제자리
            imp = (ModelImporter)AssetImporter.GetAtPath(ModelPath);
            foreach (var c in Clips)
            {
                var ci = AssetImporter.GetAtPath(ClipPath(c.name)) as ModelImporter;
                if (ci == null) { sb.AppendLine("[Ghost7] 클립 없음 " + c.name); continue; }
                ResetHuman(ci);
                ci.animationType = ModelImporterAnimationType.Human;
                ci.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                ci.materialImportMode = ModelImporterMaterialImportMode.None;
                ci.importCameras = false; ci.importLights = false; ci.importBlendShapes = false;
                ci.SaveAndReimport(); // 이 파일의 뼈대(skeleton)를 새로 만든 뒤 모델 매핑을 얹는다
                ci = (ModelImporter)AssetImporter.GetAtPath(ClipPath(c.name));
                var hd = ci.humanDescription;
                hd.human = imp.humanDescription.human;
                if (MatchClipSkeleton)
                    hd.skeleton = imp.humanDescription.skeleton != null && hd.skeleton != null ? MatchSkeleton(imp.humanDescription.skeleton, hd.skeleton) ?? hd.skeleton : hd.skeleton;
                ci.humanDescription = hd;
                ci.SaveAndReimport();
                ci = (ModelImporter)AssetImporter.GetAtPath(ClipPath(c.name));
                var defs = ci.defaultClipAnimations;
                if (defs == null || defs.Length == 0) { sb.AppendLine("[Ghost7] 클립 데이터 없음 " + c.name); continue; }
                var d = defs[0];
                d.name = c.name;
                d.loopTime = c.loop;
                d.loopPose = c.loop;
                d.lockRootRotation = true;          // 회전은 포즈에(몸 방향 기준)
                d.keepOriginalOrientation = false;
                d.lockRootHeightY = true;           // 높이는 포즈에(발 기준)
                d.keepOriginalPositionY = false;
                d.heightFromFeet = true;
                d.lockRootPositionXZ = false;       // 앞으로 가는 이동은 루트 모션 → applyRootMotion 꺼서 버림(제자리)
                if (c.name == "Run")
                {
                    // 2026-12-03 사람처럼 조작 시험: "발 기준"이면 디딜 때마다 발이 바닥을 평균 11.5cm·최대 19.7cm 파고든다
                    // (VARCO 달리기의 깊은 무릎 굽힘). "원래 높이"면 디딤 −2cm, 공중 +18cm로 실제 달리기처럼 된다. 다른 클립은 발 기준이 맞다.
                    d.keepOriginalPositionY = true; d.heightFromFeet = false;
                }
                if (c.name == "StandStab")
                {
                    // 서서 찌르기: 한 걸음 들어가는 골반 이동·몸 비틂이 그대로 보여야 손이 경비에 닿는다 → 원래 위치·방향으로 포즈에 굽는다
                    d.lockRootPositionXZ = true; d.keepOriginalPositionXZ = true;
                    d.keepOriginalOrientation = true; d.keepOriginalPositionY = true; d.heightFromFeet = false;
                }
                if (TurnClip(c.name)) d.lockRootRotation = false; // 몸 회전은 루트 모션으로 빼고(applyRootMotion 꺼서 버림) 드라이버가 캐릭터를 돌린다
                var trim = Trim(c.name);
                if (trim.first >= 0) { d.firstFrame = trim.first; d.lastFrame = trim.last; }
                d.rotationOffset = RotOffset(c.name);
                ci.clipAnimations = new[] { d };
                ci.SaveAndReimport();
                var clip = AssetDatabase.LoadAllAssetsAtPath(ClipPath(c.name)).OfType<AnimationClip>().FirstOrDefault(x => !x.name.StartsWith("__preview"));
                sb.AppendLine($"[Ghost7] 클립 {c.name}: {(clip != null ? clip.length.ToString("0.00") + "s human=" + clip.humanMotion + " avgSpeed=" + clip.averageSpeed.magnitude.ToString("0.00") + "m/s" : "없음")} 구간 {d.firstFrame}~{d.lastFrame}");
            }
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>반복 구간(프레임). 원본 전체를 쓰면 출발·정지 동작이 섞인다 — Analyze로 잰 값을 여기에 둔다(-1 = 전체).</summary>
        public static (float first, float last) Trim(string name)
        {
            // 2026-12-03 측정(AnimationMode 샘플, 뼈 회전 평균 차 + 골반 높이 차가 가장 작은 쌍):
            // Run 50프레임 = 두 걸음 주기 20프레임 → 16~35(0.63s, 차 4.7°, 골반 0.57/0.58)
            // CrouchWalk 191프레임: 0~20 깊이 웅크린 출발, 40~100 숙인 잠입 걸음(골반 0.43~0.50 = 서 있을 때의 70~80%), 150~ 거의 서서 걸음
            //   → 52~93(1.37s, 차 6.3°, 골반 0.47/0.51 — Loop Pose로 이음)
            switch (name)
            {
                case "Run": return (16f, 35f);
                case "CrouchWalk": return (52f, 93f);
                // Blender 최종본은 첫 키가 2프레임(FBX 시간은 원본과 같음) → 원본처럼 0부터 잡아 ShadowProtocolAssassinTiming 프레임 번호를 그대로 쓴다
                case "JumpStab": return (0f, 152f);
                case "Roll": return (0f, 62f);
                // 막기는 누르는 동안 반복된다 → 든 자세 유지 구간만(전체를 돌리면 2초마다 팔이 내려갔다 올라왔다, 2026-12-07)
                case "Block": return (16f, 44f);
                // 출발·멈춤(2026-12-13): Ghost7LocoTables와 같은 구간이어야 한다(블렌더 측정 newclips.json, FBX 프레임 = 측정 인덱스 + 2)
                case "StopL": return (62f, 121f);
                case "StopR": return (82f, 135f);
                case "StartWalk": return (5f, 53f);
                // 2026-12-13 뛰다 멈춤·회전(같은 측정, newclips2.json): 뛰기 4.4 m/s → 섬(2.6s) 직후 · 회전 시작 직전 → 다 돈 뒤 자리 잡음
                case "RunStop": return (26f, 102f);
                case "Turn90R": return (35f, 98f);
                case "Turn180L": return (53f, 167f);
                case "Turn180R": return (59f, 172f);
                case "WalkTurnL": return (62f, 112f);
                case "WalkTurnR": return (78f, 130f);
                default: return (-1f, -1f);
            }
        }

        /// <summary>
        /// 몸 방향 보정(도). 0: "몸 방향 기준"으로 구우면 재생 때 몸이 정면(+Z)을 본다(Run 루트 이동 (−0.09, 5.87) = +Z).
        /// 주의: 편집 모드 AnimationMode 샘플은 이 설정을 반영하지 않아 Run 원본이 옆(+X)으로 달리는 것처럼 보인다 — 판정은 플레이 모드로.
        /// </summary>
        public static float RotOffset(string name) => 0f;

        /// <summary>몸 회전을 포즈에 굽지 않는 회전 클립(드라이버가 회전 곡선대로 캐릭터를 돌림)</summary>
        public static bool TurnClip(string name) => name == "Turn90R" || name == "Turn180L" || name == "Turn180R" || name == "WalkTurnL" || name == "WalkTurnR";

        static void ResetHuman(ModelImporter mi)
        {
            var hd = mi.humanDescription;
            hd.human = new HumanBone[0];
            hd.skeleton = new SkeletonBone[0];
            mi.humanDescription = hd;
            mi.autoGenerateAvatarMappingIfUnspecified = true;
        }

        static bool CopyIn(string src, string dst)
        {
            string s = Path.Combine(ProjectRoot, src), d = Path.Combine(ProjectRoot, dst);
            if (!File.Exists(s)) return false;
            if (!File.Exists(d) || File.GetLastWriteTimeUtc(d) < File.GetLastWriteTimeUtc(s)) File.Copy(s, d, true);
            return true;
        }

        /// <summary>HDRP/Lit: 기본색, 노멀, 마스크(R 금속 ← ORM.B, G AO ← ORM.R, B 1, A 매끈함 ← 1−ORM.G)</summary>
        static Material BuildMaterial(string texDir, string prefix, string matPath, StringBuilder sb)
        {
            Texture2D baseTex = null, normal = null, orm = null;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                string n = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                if (!n.StartsWith(prefix) || (prefix == "ghost7_" && n.StartsWith("ghost7_head_"))) continue;
                var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (n.Contains("hdrpmask") || n.Contains("emissive")) continue;
                if (n.Contains("base") || n.Contains("color") || n.Contains("albedo")) baseTex = t;
                else if (n.Contains("normal")) { normal = t; SetNormalMap(p); }
                else if (n.Contains("orm")) { orm = t; SetLinear(p); }
            }
            normal = normal != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GetAssetPath(normal)) : null;
            Texture2D mask = orm != null ? PackOrm(orm, texDir + "/" + prefix + "HDRPMask.png") : null;
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) { mat = new Material(Shader.Find("HDRP/Lit")); AssetDatabase.CreateAsset(mat, matPath); }
            mat.shader = Shader.Find("HDRP/Lit");
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseColorMap", baseTex);
            mat.SetTexture("_NormalMap", normal);
            mat.SetFloat("_NormalScale", 1f);
            mat.SetTexture("_MaskMap", mask);
            mat.SetFloat("_MetallicRemapMin", 0f); mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f); mat.SetFloat("_SmoothnessRemapMax", 1f);
            mat.SetFloat("_AORemapMin", 0f); mat.SetFloat("_AORemapMax", 1f);
            // 발광(2026-12-04): 텍스처에 발광 맵이 없어 바이저·팔뚝 발광 선·장비 발광 선(기본색의 청록)이 빛나지 않았다 → 청록 부분만 뽑아 발광 맵으로
            Texture2D emis = baseTex != null ? BuildEmissive(baseTex, texDir + "/" + prefix + "emissive.png") : null;
            mat.SetTexture("_EmissiveColorMap", emis);
            mat.SetColor("_EmissiveColorLDR", Color.white);
            mat.SetColor("_EmissiveColor", emis != null ? Color.white * EmissiveNits : Color.black);
            mat.SetFloat("_UseEmissiveIntensity", 0f);
            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            sb.AppendLine($"[Ghost7] 재질 {matPath}: 기본색 {(baseTex ? baseTex.name : "없음")}, 노멀 {(normal ? normal.name : "없음")}, 마스크 {(mask ? mask.name : "없음")}");
            return mat;
        }

        static void SetNormalMap(string p)
        {
            if (AssetImporter.GetAtPath(p) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; ti.SaveAndReimport(); }
        }

        static void SetLinear(string p)
        {
            if (AssetImporter.GetAtPath(p) is TextureImporter ti && ti.sRGBTexture) { ti.sRGBTexture = false; ti.SaveAndReimport(); }
        }

        public static float EmissiveNits = 6f;

        /// <summary>기본색에서 청록(발광 선·바이저)만 남긴 발광 맵. 나머지는 검정.</summary>
        static Texture2D BuildEmissive(Texture2D baseTex, string outPath)
        {
            int w = baseTex.width, h = baseTex.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(baseTex, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0); tmp.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tmp.GetPixels();
            int lit = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                // 청록: 파랑·초록이 빨강보다 뚜렷이 밝음. 경계는 부드럽게
                float k = Mathf.Clamp01((Mathf.Min(c.g, c.b) - c.r - 0.18f) / 0.15f) * Mathf.Clamp01((c.b - 0.35f) / 0.2f);
                if (k > 0f) lit++;
                px[i] = new Color(c.r * k, c.g * k, c.b * k, 1f);
            }
            tmp.SetPixels(px); tmp.Apply();
            File.WriteAllBytes(Path.Combine(ProjectRoot, outPath), tmp.EncodeToPNG());
            Object.DestroyImmediate(tmp);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(outPath) is TextureImporter ti) { ti.sRGBTexture = true; ti.maxTextureSize = 2048; ti.SaveAndReimport(); }
            Debug.Log($"[Ghost7] 발광 맵 {outPath}: 청록 텍셀 {lit}/{px.Length}");
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        static Texture2D PackOrm(Texture2D orm, string outPath)
        {
            int w = orm.width, h = orm.height;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            Graphics.Blit(orm, rt);
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tmp = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            tmp.ReadPixels(new Rect(0, 0, w, h), 0, 0); tmp.Apply();
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            var px = tmp.GetPixels();
            for (int i = 0; i < px.Length; i++) { var o = px[i]; px[i] = new Color(o.b, o.r, 1f, 1f - o.g); }
            tmp.SetPixels(px); tmp.Apply();
            File.WriteAllBytes(Path.Combine(ProjectRoot, outPath), tmp.EncodeToPNG());
            Object.DestroyImmediate(tmp);
            AssetDatabase.ImportAsset(outPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(outPath) is TextureImporter ti) { ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.maxTextureSize = 4096; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(outPath);
        }

        /// <summary>클립의 기준 자세를 모델 기준 자세로(ShadowProtocolAnimBuilder.MatchSkeleton과 같은 방식). 같으면 null.</summary>
        static SkeletonBone[] MatchSkeleton(SkeletonBone[] model, SkeletonBone[] clip)
        {
            if (model.Length == 0 || clip.Length == 0) return null;
            var byName = model.ToDictionary(s => s.name, s => s);
            string armature = model[0].name.Replace("(Clone)", "");
            var res = (SkeletonBone[])clip.Clone();
            bool changed = false;
            for (int i = 0; i < res.Length; i++)
            {
                string key = i == 0 ? armature : res[i].name;
                if (!byName.TryGetValue(key, out var src)) continue;
                if (Quaternion.Angle(res[i].rotation, src.rotation) > 0.01f || (res[i].position - src.position).sqrMagnitude > 1e-8f || res[i].scale != src.scale)
                { res[i].rotation = src.rotation; res[i].position = src.position; res[i].scale = src.scale; changed = true; }
            }
            return changed ? res : null;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            EnsureFolder(path.Substring(0, slash));
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }
    }
}
