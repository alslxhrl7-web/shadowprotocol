using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering.HighDefinition;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 경비 장비(2026-12-16): ① 메뉴 "Build Guard Gear" — Models/Weapons의 FBX·텍스처 가져오기 설정, HDRP 재질, Resources/GuardGear 프리팹(축 자동 맞춤).
    /// ② 시험 "경비 장비 사진" — 경비 3명을 서 있을 때(장비 없음/있음)·걸을 때 정면·옆·뒤·손·권총집·손전등 가까이, 손전등 빛 넓은 사진,
    ///    기절 뒤 빛 꺼짐 확인, 손전등 6개 켬/끔 그리기 시간 비교. 사진은 Captures/guard_gear/.
    /// </summary>
    public static class ShadowProtocolGearShots
    {
        const string Dir = "Assets/ShadowProtocol/Models/Weapons";
        const string ResDir = "Assets/ShadowProtocol/Resources/GuardGear";
        static readonly string[] Items = { "SP_GuardBaton", "SP_GuardHolster", "SP_GuardFlashlight" };
        // Blender에서 잰 권총집 범위(앞 -Y, 위 +Z, 오른쪽 -X) — 세 FBX는 같은 설정으로 내보냈으니 축이 모두 비대칭인 권총집으로 축을 찾는다
        // 2026-12-16 2차: 권총집은 VARCO 초안을 Blender로 손질한 것(fix_holster_varco.py, holster_fix.json의 bounds)
        static readonly Vector3 HolsterMin = new Vector3(-0.07512f, -0.05963f, -0.2000f), HolsterMax = new Vector3(0.0f, 0.12088f, 0.0700f);
        public static string BuildReport = "";

        [MenuItem("ShadowProtocol/Characters/Build Guard Gear")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.Log("[ShadowProtocol] 플레이 중이라 경비 장비 만들기를 건너뜀"); return; }
            var log = new StringBuilder($"경비 장비 만들기 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            // FBX 가져오기
            foreach (var n in Items)
            {
                string p = $"{Dir}/{n}.fbx";
                if (!(AssetImporter.GetAtPath(p) is ModelImporter mi)) { log.AppendLine("FBX 없음 " + p); continue; }
                bool ch = false;
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; ch = true; }
                if (mi.importAnimation) { mi.importAnimation = false; ch = true; }
                if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; ch = true; }
                if (!mi.isReadable) { mi.isReadable = true; ch = true; }
                if (mi.importCameras || mi.importLights) { mi.importCameras = false; mi.importLights = false; ch = true; }
                if (ch) mi.SaveAndReimport();
            }
            // 텍스처
            Tex("SP_GuardGear_base_color", false, true); Tex("SP_GuardGear_orm", false, false); Tex("SP_GuardGear_emissive", false, true);
            var tN = Tex("SP_GuardGear_normal", true, false); var tM = Tex("SP_GuardGear_HDRPMask", false, false);
            // 재질
            string mp = $"{Dir}/SP_GuardGear.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            var sh = Shader.Find("HDRP/Lit");
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, mp); }
            m.shader = sh;
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BaseColorMap", Tex("SP_GuardGear_base_color", false, true));
            m.SetTexture("_NormalMap", tN); m.SetFloat("_NormalScale", 1f);
            m.SetTexture("_MaskMap", tM);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetTexture("_EmissiveColorMap", Tex("SP_GuardGear_emissive", false, true));
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, Color.white);
            HDMaterial.SetEmissiveIntensity(m, 900f, EmissiveIntensityUnit.Nits);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            // 축 찾기(권총집)
            // 권총집 전용 재질(VARCO 텍스처 1024)
            string hp = $"{Dir}/SP_GuardHolster.mat";
            var hm = AssetDatabase.LoadAssetAtPath<Material>(hp);
            if (hm == null) { hm = new Material(sh); AssetDatabase.CreateAsset(hm, hp); }
            hm.shader = sh;
            hm.SetColor("_BaseColor", Color.white);
            hm.SetTexture("_BaseColorMap", Tex("SP_GuardHolster_base_color", false, true));
            hm.SetTexture("_NormalMap", Tex("SP_GuardHolster_normal", true, false)); hm.SetFloat("_NormalScale", 1f);
            hm.SetTexture("_MaskMap", Tex("SP_GuardHolster_HDRPMask", false, false));
            Tex("SP_GuardHolster_orm", false, false);
            hm.SetFloat("_MetallicRemapMin", 0f); hm.SetFloat("_MetallicRemapMax", 1f);
            hm.SetFloat("_SmoothnessRemapMin", 0f); hm.SetFloat("_SmoothnessRemapMax", 1f);
            hm.SetFloat("_AORemapMin", 0f); hm.SetFloat("_AORemapMax", 1f);
            hm.enableInstancing = true;
            HDMaterial.ValidateMaterial(hm);
            EditorUtility.SetDirty(hm);
            Quaternion fix = SolveAxis($"{Dir}/SP_GuardHolster.fbx", log);
            // 프리팹
            if (!AssetDatabase.IsValidFolder("Assets/ShadowProtocol/Resources/GuardGear")) AssetDatabase.CreateFolder("Assets/ShadowProtocol/Resources", "GuardGear");
            foreach (var n in Items)
            {
                if (n == "SP_GuardHolster") continue; // 권총집 프리팹은 2026-12-19부터 메뉴 Guard Pistol Assets가 만든다(옛 FBX는 위 축 맞춤에만 쓴다)
                var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Dir}/{n}.fbx");
                if (model == null) continue;
                var root = new GameObject(n);
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
                inst.transform.SetParent(root.transform, false);
                inst.transform.localPosition = fix * model.transform.localPosition;
                inst.transform.localRotation = fix * model.transform.localRotation;
                inst.transform.localScale = model.transform.localScale;
                // 2026-12-29 손전등은 전용 재질(렌즈 밖 검정 · 밉맵 없음)이 있으면 그것을 쓴다: 공용 질감의 발광이 밉에서 가슴으로 번져 점이 됐다
                var use = n == "SP_GuardHolster" ? hm : m;
                if (n == "SP_GuardFlashlight") use = AssetDatabase.LoadAssetAtPath<Material>($"{Dir}/SP_GuardGear_Flashlight.mat") ?? use;
                foreach (var r in inst.GetComponentsInChildren<MeshRenderer>(true)) r.sharedMaterial = use;
                var b = Bounds(root);
                log.AppendLine($"{n}: 크기 {b.size.x:0.000}×{b.size.y:0.000}×{b.size.z:0.000}m 가운데 {b.center.x:0.000},{b.center.y:0.000},{b.center.z:0.000}");
                PrefabUtility.SaveAsPrefabAsset(root, $"{ResDir}/{n}.prefab");
                Object.DestroyImmediate(root);
            }
            AssetDatabase.SaveAssets();
            BuildReport = log.ToString();
            Directory.CreateDirectory("Captures/guard_gear");
            File.WriteAllText("Captures/guard_gear/build.txt", BuildReport);
            Debug.Log("[ShadowProtocol] " + BuildReport);
        }

        static Texture2D Tex(string name, bool normal, bool srgb)
        {
            string p = $"{Dir}/{name}.png";
            if (AssetImporter.GetAtPath(p) is TextureImporter ti)
            {
                bool ch = false;
                var want = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.textureType != want) { ti.textureType = want; ch = true; }
                if (ti.sRGBTexture != srgb) { ti.sRGBTexture = srgb; ch = true; }
                if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; ch = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; ch = true; }
                if (ch) ti.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
        }

        static Quaternion SolveAxis(string path, StringBuilder log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var pts = new List<Vector3>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var M = mf.transform.localToWorldMatrix; // 에셋 루트는 부모가 없으니 = 루트 기준(루트 자체 회전 포함)
                foreach (var v in mf.sharedMesh.vertices) pts.Add(M.MultiplyPoint3x4(v));
            }
            // 원하는 Unity 틀: Blender (x, y, z) → (-x, z, -y)
            Vector3 wMin = new Vector3(-HolsterMax.x, HolsterMin.z, -HolsterMax.y), wMax = new Vector3(-HolsterMin.x, HolsterMax.z, -HolsterMin.y);
            Quaternion best = Quaternion.identity; float bestE = float.MaxValue;
            var seen = new List<Quaternion>();
            for (int a = 0; a < 4; a++) for (int b = 0; b < 4; b++) for (int c = 0; c < 4; c++)
                    {
                        var q = Quaternion.Euler(a * 90f, b * 90f, c * 90f);
                        bool dup = false; foreach (var s in seen) if (Quaternion.Angle(s, q) < 1f) { dup = true; break; }
                        if (dup) continue; seen.Add(q);
                        Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
                        foreach (var p in pts) { var r = q * p; mn = Vector3.Min(mn, r); mx = Vector3.Max(mx, r); }
                        float e = (mn - wMin).magnitude + (mx - wMax).magnitude;
                        if (e < bestE) { bestE = e; best = q; }
                    }
            log.AppendLine($"축 맞춤: 회전 {best.eulerAngles} (후보 {seen.Count}개), 범위 오차 {bestE * 1000f:0.0}mm, 정점 {pts.Count}");
            return best;
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<MeshFilter>();
            bool any = false; var b = new Bounds();
            foreach (var mf in rs)
            {
                if (mf.sharedMesh == null) continue;
                var M = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) { var p = M.MultiplyPoint3x4(v); if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
            }
            return b;
        }

        // ======================= 사진 시험 =======================
        public static string Report = "";
        static string dir;
        static int frame, phase, gi, wait, walkShots;
        static readonly List<GuardAI> picks = new List<GuardAI>();
        static Camera cam; static RenderTexture rt;
        static PlayerController player;
        static NavMeshAgent agent;

        public static void Begin()
        {
            Report = ""; frame = 0; phase = 0; gi = 0; wait = 0; walkShots = 0; picks.Clear();
            dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "guard_gear");
            Directory.CreateDirectory(dir);
            foreach (var f in Directory.GetFiles(dir, "g*.jpg")) File.Delete(f); // 모음 사진(sheet·baton_clip_sheet)은 남긴다
        }

        static GuardGear Gear(GuardAI g) => g != null ? g.GetComponent<GuardGear>() : null;

        static void SetGear(GuardAI g, bool on)
        {
            var gg = Gear(g); if (gg == null) return;
            foreach (var o in new[] { gg.baton, gg.holster, gg.flashlight }) if (o != null) o.SetActive(on);
        }

        public static bool Step()
        {
            if (!Application.isPlaying) return true;
            if (!EditorApplication.isPaused) EditorApplication.isPaused = true;
            EditorApplication.Step(); frame++;
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.Flow != GameManager.FlowState.Playing) { gm.StartMission(); return true; }
            if (player == null) player = Object.FindAnyObjectByType<PlayerController>();
            if (player != null) { player.UseVirtualInput = true; player.VirtualMoveIsWorld = true; player.VirtualMove = Vector2.zero; }
            if (frame < 30) return true;

            if (phase == 0)
            {
                GuardGear.AttachAll();
                var named = new[] { "Guard_Yard", "Guard_West", "Guard_Center", "Guard_Vault", "Guard_Door", "Guard_Office" };
                // 감독관 한 명 + 일반 경비 두 명(켜져 있는 경비 중)
                GuardAI sup = null; var normal = new List<GuardAI>();
                foreach (var n in named)
                    foreach (var g in GuardAI.All)
                    {
                        if (g == null || g.name != n || !g.isActiveAndEnabled || g.IsKnockedOut) continue;
                        var gg = Gear(g);
                        Report += $"{g.name}: {(gg != null ? gg.Info : "장비 컴포넌트 없음")} 봉 {(gg != null && gg.baton != null ? "있음" : "없음")} 빛 {(gg != null && gg.beam != null ? "있음" : "없음")}\n";
                        if (gg != null && gg.Info.Contains("감독관") && sup == null) sup = g; else normal.Add(g);
                    }
                foreach (var g in GuardAI.All) if (g != null && g.name == "Guard_West") { brightPos = g.transform.position; brightRot = g.transform.rotation; hasBright = true; }
                clipLog = new StringBuilder("guard,frame,speed,handBehind,margin_cm,cand_margins_cm\n");
                foreach (var g in normal) if (picks.Count < 2) picks.Add(g);
                if (sup != null) picks.Add(sup); else if (normal.Count > 2) picks.Add(normal[2]);
                if (picks.Count == 0) { Report += "찍을 경비 없음\n"; return false; }
                var go = new GameObject("GearShotCam"); cam = go.AddComponent<Camera>(); cam.nearClipPlane = 0.03f;
                rt = new RenderTexture(1000, 1000, 24, RenderTextureFormat.ARGB32); cam.targetTexture = rt;
                phase = 1; wait = 0; return true;
            }
            if (phase == 1) // 경비 하나: 세워 두기
            {
                var g = picks[gi];
                agent = g.GetComponent<NavMeshAgent>();
                g.enabled = false;
                if (agent != null && agent.isOnNavMesh) { agent.ResetPath(); agent.velocity = Vector3.zero; }
                // 주인공은 멀리(경비가 보고 달려오지 않게)
                if (player != null) { var cc = player.GetComponent<CharacterController>(); if (cc) cc.enabled = false; player.transform.position = g.transform.position + new Vector3(30f, 0f, 30f); if (cc) cc.enabled = true; }
                phase = 2; wait = 0; return true;
            }
            if (phase == 2)
            {
                if (++wait < 45) return true; // 대기 동작으로 돌아오게
                SetGear(picks[gi], false);
                phase = 3; wait = 0; return true;
            }
            if (phase == 3)
            {
                var g = picks[gi]; string tag = $"g{gi + 1}_{g.name}";
                if (++wait < 2) return true;
                ShootGuard(g, tag + "_stand_before", false);
                SetGear(g, true);
                phase = 4; wait = 0; return true;
            }
            if (phase == 4)
            {
                var g = picks[gi]; string tag = $"g{gi + 1}_{g.name}";
                if (++wait < 3) return true;
                ShootGuard(g, tag + "_stand", true);
                var all = Object.FindObjectsByType<GuardGear>(FindObjectsSortMode.None);
                var mine = Gear(g);
                if (mine != null && mine.beam != null)
                {
                    var b = mine.beam; var bt = b.transform;
                    bool hitOk = Physics.Raycast(bt.position, bt.forward, out var bh, 30f, ~0, QueryTriggerInteraction.Ignore);
                    Report += $"{g.name} 빛: 켜짐 {b.enabled}/{b.isActiveAndEnabled} {b.intensity:0}{b.lightUnit} 범위 {b.range} 각 {b.spotAngle} 아래로 {Vector3.Angle(bt.forward, Flat(bt.forward)):0}° 높이 {bt.position.y - g.transform.position.y:0.00}m 닿는 곳 {(hitOk ? bh.distance.ToString("0.0") + "m " + bh.collider.name : "없음")}\n";
                }
                float on = ShootBeam(g, tag + "_stand_beam_on");
                foreach (var gg in all) if (gg.beam != null) gg.beam.enabled = false;
                float off = ShootBeam(g, tag + "_stand_beam_off");
                foreach (var gg in all) if (gg.beam != null) { gg.beam.enabled = true; gg.beam.intensity *= 20f; }
                float x20 = ShootBeam(g, tag + "_stand_beam_x20");
                foreach (var gg in all) if (gg.beam != null) gg.beam.intensity /= 20f;
                Report += $"{g.name} 앞 바닥 밝기(0~255): 켬 {on:0.0} / 끔 {off:0.0} / 20배 {x20:0.0}\n";
                // 걷기는 밝은 창고 통로(Guard_West 처음 자리)에서: 봉-다리 간격을 사진으로도 보이게
                if (hasBright)
                    foreach (var o in GuardAI.All)
                        if (o != null && o != g && !o.IsKnockedOut && Vector3.Distance(o.transform.position, brightPos) < 3f)
                        {
                            var oa = o.GetComponent<NavMeshAgent>();
                            if (oa != null && oa.isOnNavMesh && NavMesh.SamplePosition(brightPos - (brightRot * Vector3.forward) * 5f, out var oh, 3f, NavMesh.AllAreas)) oa.Warp(oh.position);
                        }
                if (hasBright && agent != null) { agent.Warp(brightPos); g.transform.rotation = brightRot; }
                ClipBegin(g);
                // 걷게: 앞 8m(내비 위)로
                Vector3 to = g.transform.position + g.transform.forward * 8f;
                if (NavMesh.SamplePosition(to, out var hit, 4f, NavMesh.AllAreas) && agent != null && agent.isOnNavMesh) { agent.isStopped = false; agent.speed = 1.4f; agent.SetDestination(hit.position); }
                else if (agent != null && agent.isOnNavMesh) { Vector3 back = g.transform.position - g.transform.forward * 6f; if (NavMesh.SamplePosition(back, out hit, 4f, NavMesh.AllAreas)) { agent.isStopped = false; agent.speed = 1.4f; agent.SetDestination(hit.position); } }
                phase = 5; wait = 0; walkShots = 0; return true;
            }
            if (phase == 5) // 걷는 중
            {
                var g = picks[gi]; string tag = $"g{gi + 1}_{g.name}";
                wait++;
                float v = agent != null ? agent.velocity.magnitude : 0f;
                if (v > 0.8f && wait > 20) ClipStep(g, v, tag);
                if (v > 0.8f && wait > 20 && wait % 12 == 0 && walkShots < 2) { ShootGuard(g, tag + $"_walk{walkShots + 1}", true, true); walkShots++; }
                if ((walkShots >= 2 && clipFrames >= 120) || wait > 420 || (wait > 60 && v < 0.05f && clipFrames > 0))
                {
                    ClipEnd(g);
                    if (walkShots == 0) Report += $"{g.name}: 걷기 사진 없음(속도 {v:0.00})\n";
                    if (agent != null && agent.isOnNavMesh) agent.ResetPath();
                    g.enabled = true;
                    gi++;
                    phase = gi < picks.Count ? 1 : 6; wait = 0;
                }
                return true;
            }
            if (phase == 6) // 성능 비교: 손전등 빛 모두 켬/끔
            {
                var main = Camera.main;
                if (main != null && picks.Count > 0)
                {
                    var g = picks[0];
                    Vector3 f = Flat(g.transform.forward);
                    Vector3 from = g.transform.position - f * 4f + Vector3.up * 2.2f;
                    var beams = new List<Light>();
                    foreach (var gg in Object.FindObjectsByType<GuardGear>(FindObjectsSortMode.None)) if (gg.beam != null && gg.beam.enabled) beams.Add(gg.beam);
                    double on = TimeRender(main, from, g.transform.position + f * 3f, 15);
                    foreach (var b in beams) b.enabled = false;
                    double off = TimeRender(main, from, g.transform.position + f * 3f, 15);
                    foreach (var b in beams) b.enabled = true;
                    Report += $"그리기 시간(편집기, 1회 평균): 손전등 {beams.Count}개 켬 {on:0.00}ms / 끔 {off:0.00}ms\n";
                }
                phase = 7; wait = 0; return true;
            }
            if (phase == 7) // 기절 → 빛 꺼짐
            {
                var g = picks[picks.Count - 1];
                var g0 = picks[0];
                if (wait == 0) { g.KnockOut(); if (g0 != g) g0.KnockOut(); }
                if (++wait < 220) return true;
                var gg = Gear(g);
                bool lightOff = gg != null && gg.beam != null && !gg.beam.enabled;
                Report += $"기절 뒤 손전등({g.name}): {(lightOff ? "꺼짐" : "켜져 있음(문제)")}\n";
                ShootGuard(g, $"g{picks.Count}_{g.name}_knockedout", false);
                foreach (var kg in new[] { g0, g })
                {
                    if (kg == g0 && g0 == g) continue;
                    DropCheck(kg, kg == g ? $"g{picks.Count}_{kg.name}" : $"g1_{kg.name}");
                }
                if (cam != null) Object.DestroyImmediate(cam.gameObject);
                if (rt != null) Object.DestroyImmediate(rt);
                ClipSummary();
                Report += $"사진 {Directory.GetFiles(dir, "*.jpg").Length}장: {dir}\n";
                File.WriteAllText(Path.Combine(dir, "report.txt"), Report);
                return false;
            }
            return false;
        }

        // ======================= 봉-다리 간격(2026-12-16 3차) =======================
        // 걷는 동안 매 프레임 몸 스킨 메시를 구워, 다리 뼈(양쪽 허벅지·종아리)가 주로 움직이는 정점과 봉 선분 사이 최소 거리 − 봉 반지름(여유)을 잰다.
        // 여유 < 0 = 겹침(다리 표면이 봉 안). 같은 프레임에 후보(앞 각·바깥 비율)의 봉 방향으로도 재서 겹침 0인 값을 고른다.
        static Vector3 brightPos; static Quaternion brightRot; static bool hasBright;
        static StringBuilder clipLog;
        static SkinnedMeshRenderer clipSmr; static Mesh clipBaked; static int[] legVerts; static int clipFrames, clipOver, clipShots;
        static float clipMin, prevBehind = 1e9f, prevPrevBehind = 1e9f;
        const float BatonR = 0.0155f;
        static readonly float[] CandAngle = { 50f, 40f };
        static readonly float[] CandOut = { 0.1f, 0.2f, 0.35f, 0.5f };
        static readonly float[] CandSlide = { 0f, 0.02f, 0.035f, 0.05f };
        static int NC => CandAngle.Length * CandOut.Length * CandSlide.Length;
        static int clipT0, clipT1, clipT2; // 겹친 곳: 버트 쪽(0~0.25) / 가운데 / 끝 쪽(0.6~1)
        static readonly Dictionary<string, float[]> candMin = new Dictionary<string, float[]>();
        static readonly Dictionary<string, int[]> candOver = new Dictionary<string, int[]>();

        static void ClipBegin(GuardAI g)
        {
            clipFrames = 0; clipOver = 0; clipShots = 0; clipMin = 1e9f; prevBehind = prevPrevBehind = 1e9f;
            clipSmr = null; legVerts = null;
            foreach (var r in g.GetComponentsInChildren<SkinnedMeshRenderer>())
                if (r.sharedMesh != null && (clipSmr == null || r.bones.Length > clipSmr.bones.Length)) clipSmr = r;
            var an = g.GetComponentInChildren<Animator>();
            if (clipSmr == null || an == null || !an.isHuman) return;
            var legs = new HashSet<Transform> { an.GetBoneTransform(HumanBodyBones.LeftUpperLeg), an.GetBoneTransform(HumanBodyBones.LeftLowerLeg), an.GetBoneTransform(HumanBodyBones.RightUpperLeg), an.GetBoneTransform(HumanBodyBones.RightLowerLeg) };
            var bones = clipSmr.bones; var idx = new HashSet<int>();
            for (int i = 0; i < bones.Length; i++) if (legs.Contains(bones[i])) idx.Add(i);
            var bw = clipSmr.sharedMesh.boneWeights; var list = new List<int>();
            for (int i = 0; i < bw.Length; i++) if (idx.Contains(bw[i].boneIndex0) && bw[i].weight0 >= 0.5f) list.Add(i);
            legVerts = list.ToArray();
            if (clipBaked == null) clipBaked = new Mesh();
            clipT0 = clipT1 = clipT2 = 0;
            if (!candMin.ContainsKey(g.name)) { candMin[g.name] = new float[NC]; candOver[g.name] = new int[NC]; }
            for (int k = 0; k < candMin[g.name].Length; k++) { candMin[g.name][k] = 1e9f; candOver[g.name][k] = 0; }
            Report += $"{g.name} 다리 정점 {legVerts.Length}개(몸 정점 {bw.Length}) — 걷기 자리 {(hasBright ? "창고 통로" : "제자리")}\n";
        }

        static float SegDist(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a; float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
            return (a + ab * t - p).magnitude;
        }

        static float lastT;
        static float MinMargin(Vector3[] w, Vector3 a, Vector3 b)
        {
            float m = 1e9f; Vector3 ab = b - a; float L2 = Mathf.Max(ab.sqrMagnitude, 1e-9f);
            foreach (int i in legVerts)
            {
                float t = Mathf.Clamp01(Vector3.Dot(w[i] - a, ab) / L2);
                float d = (a + ab * t - w[i]).magnitude;
                if (d < m) { m = d; lastT = t; }
            }
            return m - BatonR;
        }

        static void ClipStep(GuardAI g, float v, string tag)
        {
            var gg = Gear(g);
            if (gg == null || gg.baton == null || legVerts == null || legVerts.Length == 0 || gg.Hand == null || gg.LowerArm == null) return;
            // 1차: BakeMesh(useScale: true) + 배율 1 행렬 → 렌더러 배율 100인 경비는 정점이 0.01 크기로 발밑 한 점에 모여 여유가 60cm로 잘못 나왔다
            clipSmr.BakeMesh(clipBaked, false);
            var lv = clipBaked.vertices;
            // 2차: localToWorld(배율 100 포함)를 곱했더니 100배. 배율 없이 구운 정점은 이미 미터 크기 → 위치·회전만
            var M = Matrix4x4.TRS(clipSmr.transform.position, clipSmr.transform.rotation, Vector3.one);
            var w = new Vector3[lv.Length];
            foreach (int i in legVerts) w[i] = M.MultiplyPoint3x4(lv[i]);
            var bt = gg.baton.transform;
            Vector3 c = bt.position, butt = bt.TransformPoint(0f, 0f, 0.09f), tip = bt.TransformPoint(0f, 0f, -0.51f);
            float m = MinMargin(w, butt, tip);
            if (clipFrames == 0)
            {
                Vector3 cen = Vector3.zero; foreach (int i in legVerts) cen += w[i]; cen /= legVerts.Length;
                var an0 = g.GetComponentInChildren<Animator>();
                Vector3 rl = an0.GetBoneTransform(HumanBodyBones.RightUpperLeg).position, hp0 = an0.GetBoneTransform(HumanBodyBones.Hips).position;
                Report += $"  확인: 다리 정점 중심-골반 {(cen - hp0).magnitude * 100f:0}cm, 봉 가운데-오른 허벅지 뼈 {(c - rl).magnitude * 100f:0}cm, smr 배율 {clipSmr.transform.lossyScale.x:0.000} 회전 {clipSmr.transform.rotation.eulerAngles}, 굽은 정점 범위 {clipBaked.bounds.size}\n";
            }
            float tAt = lastT;
            clipFrames++; if (m < 0f) { clipOver++; if (tAt < 0.25f) clipT0++; else if (tAt < 0.6f) clipT1++; else clipT2++; } if (m < clipMin) clipMin = m;
            // 후보
            Vector3 f = (gg.Hand.position - gg.LowerArm.position).normalized;
            float len = (tip - c).magnitude, back = (butt - c).magnitude;
            var cm = candMin[g.name]; var co = candOver[g.name]; var sb = new StringBuilder();
            // 손이 쥔 자리(밀기 전 손잡이 가운데) = 지금 봉 원점 − 지금 밀기만큼
            Vector3 tipDir = (tip - butt).normalized;
            Vector3 grip = c - tipDir * GuardGear.BatonSlide;
            for (int ai = 0; ai < CandAngle.Length; ai++)
                for (int oi = 0; oi < CandOut.Length; oi++)
                    for (int si = 0; si < CandSlide.Length; si++)
                    {
                        Vector3 d = GuardGear.BatonWant(f, g.transform.forward, g.transform.right, CandAngle[ai], CandOut[oi]);
                        Vector3 o = grip + d * CandSlide[si];
                        float mm = MinMargin(w, o - d * back, o + d * len);
                        int k = (ai * CandOut.Length + oi) * CandSlide.Length + si;
                        if (mm < cm[k]) cm[k] = mm;
                        if (mm < 0f) co[k]++;
                        if (k > 0) sb.Append(';');
                        sb.Append((mm * 100f).ToString("0.0"));
                    }
            // 손이 가장 뒤로 간 순간(앞 방향 성분이 극소)에 밝은 곳 옆·뒤 사진
            var an = g.GetComponentInChildren<Animator>();
            var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            Vector3 fw = Flat(g.transform.forward), r = Vector3.Cross(Vector3.up, fw);
            float behind = Vector3.Dot(gg.Hand.position - hips.position, fw);
            clipLog.AppendLine($"{g.name},{clipFrames},{v:0.00},{behind:0.000},{m * 100f:0.00},{sb}");
            if (prevBehind < prevPrevBehind && prevBehind <= behind && clipShots < 3)
            {
                Vector3 hp = hips.position - Vector3.up * 0.35f;
                Shoot(OpenSpot(hp, (r * 1.9f + fw * 0.2f).normalized, 1.9f, 0.2f), hp, 42f, tag + $"_clip{clipShots + 1}_side.jpg");
                Shoot(hp - fw * 1.9f + r * 0.6f + Vector3.up * 0.3f, hp, 42f, tag + $"_clip{clipShots + 1}_back.jpg");
                Shoot(hp + r * 0.9f - fw * 0.5f + Vector3.up * 0.05f, hp + fw * 0.15f, 45f, tag + $"_clip{clipShots + 1}_close.jpg");
                clipShots++;
            }
            prevPrevBehind = prevBehind; prevBehind = behind;
        }

        static void ClipEnd(GuardAI g)
        {
            if (legVerts == null) { Report += $"{g.name} 봉-다리: 측정 못 함\n"; return; }
            Report += $"{g.name} 봉-다리(지금 값 앞 {GuardGear.BatonForwardAngle}° 바깥 {GuardGear.BatonOutward} 밀기 {GuardGear.BatonSlide}m): 걷기 {clipFrames}프레임, 겹침 {clipOver}프레임(버트 쪽 {clipT0}·가운데 {clipT1}·끝 쪽 {clipT2}), 최소 여유 {clipMin * 100f:0.0}cm{(clipMin < 0 ? $"(최대 깊이 {-clipMin * 100f:0.0}cm)" : "")}, 사진 {clipShots}순간\n";
        }

        static void ClipSummary()
        {
            if (clipLog != null) File.WriteAllText(Path.Combine(dir, "baton_clip.csv"), clipLog.ToString());
            if (candMin.Count == 0) return;
            var sb = new StringBuilder("후보(앞 각°/바깥/밀기m) → 경비별 최소 여유cm·겹침 프레임:\n");
            string best = null; float bestCost = 1e9f;
            for (int ai = 0; ai < CandAngle.Length; ai++)
                for (int oi = 0; oi < CandOut.Length; oi++)
                for (int si = 0; si < CandSlide.Length; si++)
                {
                    int k = (ai * CandOut.Length + oi) * CandSlide.Length + si; int over = 0; float mn = 1e9f;
                    sb.Append($"  {CandAngle[ai]}/{CandOut[oi]}/{CandSlide[si]}:");
                    foreach (var kv in candMin) { sb.Append($" {kv.Key} {kv.Value[k] * 100f:0.0}cm·{candOver[kv.Key][k]}"); over += candOver[kv.Key][k]; mn = Mathf.Min(mn, kv.Value[k]); }
                    sb.Append('\n');
                    float cost = Mathf.Abs(CandAngle[ai] - GuardGear.BatonForwardAngle) / 10f + Mathf.Abs(CandOut[oi] - GuardGear.BatonOutward) / 0.15f + CandSlide[si] / 0.02f;
                    if (over == 0 && mn > 0.005f && cost < bestCost) { bestCost = cost; best = $"{CandAngle[ai]}/{CandOut[oi]}/{CandSlide[si]}"; }
                }
            Report += sb + $"겹침 0·여유 0.5cm 넘는 가장 가까운 후보(앞°/바깥/밀기): {best ?? "없음"}\n";
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-6f ? Vector3.forward : v.normalized; }

        // 쓰러진 경비: 봉이 손을 떠나 바닥에 누웠는지 수치 + 앞·옆 사진(2026-12-16 추가)
        static void DropCheck(GuardAI g, string tag)
        {
            var gg = Gear(g);
            var an = g.GetComponentInChildren<Animator>();
            var rh = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.RightHand) : null;
            var hips = an != null && an.isHuman ? an.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (gg == null || gg.baton == null) { Report += $"쓰러짐 봉({g.name}): 봉 없음\n"; return; }
            var bt = gg.baton.transform;
            Vector3 mid = bt.TransformPoint(0f, 0f, -0.21f);
            Vector3 tipW = bt.TransformPoint(0f, 0f, -0.51f), buttW = bt.TransformPoint(0f, 0f, 0.09f);
            float gy = g.transform.position.y;
            if (Physics.Raycast(mid + Vector3.up * 0.5f, Vector3.down, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore)) gy = hit.point.y;
            float tilt = Vector3.Angle(tipW - buttW, Vector3.ProjectOnPlane(tipW - buttW, Vector3.up));
            bool inHand = rh != null && bt.IsChildOf(rh);
            Report += $"쓰러짐 봉({g.name}): 손에서 떨어짐 {(gg.BatonDropped && !inHand ? "예" : "아니오(문제)")}, 봉 가운데 바닥 위 {(mid.y - gy) * 100f:0.0}cm, 기울기 {tilt:0}°, 손-봉 가운데 {(rh != null ? (rh.position - mid).magnitude * 100f : -1f):0}cm, 손 높이 {(rh != null ? (rh.position.y - gy) * 100f : -1f):0}cm, {gg.SettleInfo}\n";
            Vector3 c = hips != null ? (hips.position + mid) * 0.5f : mid;
            c.y = gy + 0.2f;
            Vector3 f = Flat(g.transform.forward), r = Vector3.Cross(Vector3.up, f);
            Shoot(OpenSpot(c, f, 2.2f, 0.9f), c, 45f, tag + "_down_front.jpg");
            Shoot(OpenSpot(c, r, 2.2f, 1.1f), c, 45f, tag + "_down_side.jpg");
            Shoot(mid + r * 0.6f + f * 0.4f + Vector3.up * 0.5f, mid, 40f, tag + "_down_baton.jpg");
        }
        static void ShootGuard(GuardAI g, string tag, bool closeUps, bool walking = false)
        {
            var an = g.GetComponentInChildren<Animator>();
            Vector3 f = Flat(g.transform.forward), r = Vector3.Cross(Vector3.up, f), p = g.transform.position;
            float hgt = 1.0f;
            Vector3 chest = p + Vector3.up * hgt;
            Shoot(chest + f * 2.4f + r * 0.4f + Vector3.up * 0.25f, chest, 40f, tag + "_front.jpg");
            if (walking || !closeUps) { if (closeUps) Shoot(chest + r * 2.3f + f * 0.3f, chest, 40f, tag + "_side.jpg"); }
            else
            {
                Shoot(chest + r * 2.3f + f * 0.3f, chest, 40f, tag + "_side.jpg");
                Shoot(chest - f * 2.4f + r * 0.5f + Vector3.up * 0.25f, chest, 40f, tag + "_back.jpg");
            }
            if (!closeUps || an == null || !an.isHuman) return;
            var rh = an.GetBoneTransform(HumanBodyBones.RightHand);
            var hips = an.GetBoneTransform(HumanBodyBones.Hips);
            var ch = an.GetBoneTransform(HumanBodyBones.UpperChest) ?? an.GetBoneTransform(HumanBodyBones.Chest);
            if (rh != null)
            {
                Shoot(rh.position + r * 0.55f + f * 0.25f + Vector3.up * 0.12f, rh.position, 36f, tag + "_handR_out.jpg");
                if (!walking) Shoot(rh.position + f * 0.6f + r * 0.15f, rh.position, 36f, tag + "_handR_front.jpg");
            }
            if (hips != null && walking)
            {
                Vector3 hp = hips.position + r * 0.25f - Vector3.up * 0.12f;
                Shoot(hp + r * 0.9f + Vector3.up * 0.1f, hp, 42f, tag + "_holster_side.jpg");
                Shoot(hp + f * 0.9f + r * 0.4f, hp, 42f, tag + "_holster_front.jpg");
            }
            if (hips != null && !walking)
            {
                Vector3 hp = hips.position + r * 0.25f - Vector3.up * 0.08f;
                Shoot(hp + r * 0.65f + f * 0.2f + Vector3.up * 0.1f, hp, 38f, tag + "_holster_side.jpg");
                Shoot(hp + f * 0.7f + r * 0.35f, hp, 38f, tag + "_holster_front.jpg");
                Shoot(hp - f * 0.7f + r * 0.35f, hp, 38f, tag + "_holster_back.jpg");
            }
            if (ch != null && !walking)
            {
                Vector3 cp = ch.position - r * 0.1f;
                Shoot(cp + f * 0.7f - r * 0.2f + Vector3.up * 0.05f, cp, 36f, tag + "_flashlight.jpg");
            }
        }

        static float ShootBeam(GuardAI g, string tag)
        {
            Vector3 f = Flat(g.transform.forward), r = Vector3.Cross(Vector3.up, f), p = g.transform.position;
            Shoot(Clear(p + f * 3.0f, p - f * 3.2f + r * 1.2f + Vector3.up * 2.3f), p + f * 3.0f, 55f, tag + "_behind.jpg");
            Shoot(Clear(p + f * 1.5f + Vector3.up * 1.2f, p + f * 4.2f - r * 0.6f + Vector3.up * 1.5f), p + Vector3.up * 1.1f, 55f, tag + "_facing.jpg");
            // 경비 앞 1.5~5m 바닥을 내려다본 사진의 평균 밝기
            return Shoot(p + f * 3.2f + r * 0.3f + Vector3.up * 3.2f, p + f * 3.3f, 50f, tag + "_floor.jpg");
        }

        /// <summary>사진기 자리가 벽·선반 안이면 목표 쪽으로 당긴다(1차: 옆 빛 사진이 선반 속에서 찍힘)</summary>
        static Vector3 Clear(Vector3 at, Vector3 from)
        {
            Vector3 d = from - at;
            if (Physics.Raycast(at, d.normalized, out var hit, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
                return at + d.normalized * Mathf.Max(0.5f, hit.distance - 0.3f);
            return from;
        }

        /// <summary>목표 c에서 dir 쪽 dist·높이 h 자리. 벽에 막히면 같은 높이에서 방향을 45°씩 돌려 트인 곳을, 없으면 가장 멀리 트인 곳을 고른다(1차: 쓰러짐 옆 사진이 벽만 찍힘)</summary>
        static Vector3 OpenSpot(Vector3 c, Vector3 dir, float dist, float h)
        {
            Vector3 best = c + Vector3.up * h; float bestD = -1f;
            foreach (float a in new[] { 0f, 180f, 45f, -45f, 135f, -135f, 90f, -90f })
            {
                Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * dir, to = c + d * dist + Vector3.up * h, v = to - c;
                if (!Physics.Raycast(c, v.normalized, out var hit, v.magnitude + 0.3f, ~0, QueryTriggerInteraction.Ignore)) return to;
                if (hit.distance > bestD) { bestD = hit.distance; best = c + v.normalized * Mathf.Max(0.6f, hit.distance - 0.3f); }
            }
            return best;
        }

        static float Shoot(Vector3 from, Vector3 at, float fov, string name)
        {
            cam.transform.position = from; cam.transform.rotation = Quaternion.LookRotation(at - from); cam.fieldOfView = fov;
            for (int k = 0; k < 3; k++) cam.Render(); // 시간 누적 효과(TAA 등)가 자리 잡게
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = prev;
            var px = tex.GetPixels32(); double sum = 0; foreach (var c in px) sum += 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;
            File.WriteAllBytes(Path.Combine(dir, name), tex.EncodeToJPG(90)); Object.DestroyImmediate(tex);
            return (float)(sum / px.Length);
        }

        static double TimeRender(Camera main, Vector3 from, Vector3 at, int n)
        {
            var t = main.transform; Vector3 p0 = t.position; Quaternion r0 = t.rotation; var tt = main.targetTexture;
            var tmp = new RenderTexture(1280, 720, 24); main.targetTexture = tmp;
            t.position = from; t.rotation = Quaternion.LookRotation(at - from);
            main.Render(); main.Render();
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++) main.Render();
            GL.Flush();
            double ms = sw.Elapsed.TotalMilliseconds / n;
            main.targetTexture = tt; t.position = p0; t.rotation = r0; Object.DestroyImmediate(tmp);
            return ms;
        }
    }
}
