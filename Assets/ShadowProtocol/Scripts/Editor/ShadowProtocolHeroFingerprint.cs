using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 주인공 손 메시 지문 검사(2026-12-27, 「고친 모델이 게임에 안 나오는」 문제 막기).
    /// 원인: HeroHands.cs는 게임 시작 때 ghost7_body를 미리 구운 Resources/HeroHands/SP_Hand_ghost7_body.asset으로 바꿔 끼우는데,
    /// 검사가 조각 수 · 셰이프 키 수 · 뼈 수 · 정점 수 크기만 봐서 ghost7.fbx를 고쳐도(12-27 20:41, 정점 35762 → 35755) 오류 없이 옛 몸이 쓰였다.
    /// 방법: 굽기(Hero Hand Dump · Hero Hand Build) 때 원본 몸 메시의 지문(정점 위치 · 본 웨이트 · UV · 셰이프 키 · 바인드 포즈 · 삼각형 · 개수의 MD5)을
    /// Tools/HeroHands/source_fingerprint.json에 남기고, 실행판을 만들기 전에 지금 ghost7.fbx의 몸 메시와 비교한다. 다르면 실행판 만들기를 멈춘다.
    /// 게임 실행 중에는 아무 계산도 하지 않는다(편집기 전용).
    /// 건너뛰기: 환경 변수 GHOST7_SKIP_HAND_CHECK=이유(편집기를 켤 때 정해짐) 또는 Tools/HeroHands/skip_hand_check.txt(안에 이유, 한 번 쓰면 지워짐).
    /// 건너뛴 기록은 Tools/HeroHands/hand_check_skips.log에 남는다.
    /// 되돌리기: 이 파일을 지우고 ShadowProtocolBuild.cs · ShadowProtocolHeroHands.cs를 백업(Downloads/사람손_3D작업/지문검사_고치기전_2026-12-27)으로.
    /// </summary>
    public static class ShadowProtocolHeroFingerprint
    {
        public const string Fbx = "Assets/ShadowProtocol/Models/Ghost7/ghost7.fbx";
        public const string Baked = "Assets/ShadowProtocol/Resources/HeroHands/SP_Hand_ghost7_body.asset";
        public const string BakeFile = "Tools/HeroHands/source_fingerprint.json";      // Hero Hand Build 때(게임에 들어가는 자료의 원본)
        public const string DumpFile = "Tools/HeroHands/source_fingerprint_dump.json"; // Hero Hand Dump 때(hero_fit.py 입력의 원본)
        public const string SkipFile = "Tools/HeroHands/skip_hand_check.txt";
        public const string SkipLog = "Tools/HeroHands/hand_check_skips.log";
        public const string SkipEnv = "GHOST7_SKIP_HAND_CHECK";
        public const string Redo = "메뉴 ShadowProtocol/Hero Hand Dump → Tools/HeroHands/hero_fit.py → 메뉴 ShadowProtocol/Hero Hand Build 순서로 다시 굽기";
        const string BodyName = "ghost7_body";

        /// <summary>ShadowProtocolBuild가 이미 검사했으면 켠다(IPreprocessBuildWithReport에서 두 번 검사 · 건너뛰기 파일 두 번 쓰기 방지)</summary>
        internal static bool CheckedThisBuild;

        [System.Serializable]
        public class Print
        {
            public string mesh; public int verts, subMeshes, blendShapes, bones, tris;
            public string positions, weights, uvs, blendShapeData, bindposes, triangles, all;
            // 굽기 기록(비교에는 bakedAll만 쓴다)
            public string kind, savedAt, fbxModified, fbxMd5, bakedAll, bakedSaved;
        }

        static string Md5(byte[] b) { using (var h = MD5.Create()) { var sb = new StringBuilder(); foreach (var x in h.ComputeHash(b)) sb.Append(x.ToString("x2")); return sb.ToString(); } }
        static string Md5File(string p) => File.Exists(p) ? Md5(File.ReadAllBytes(p)) : "";
        static void W(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }

        /// <summary>메시 지문: 항목별 MD5 + 전체 MD5(편집기 전용, ghost7_body 35k 정점에 수십 ms)</summary>
        public static Print Compute(Mesh m)
        {
            var p = new Print { mesh = m.name, verts = m.vertexCount, subMeshes = m.subMeshCount, blendShapes = m.blendShapeCount, bones = m.bindposes.Length };
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { foreach (var v in m.vertices) W(w, v); w.Flush(); p.positions = Md5(ms.ToArray()); }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
            {
                var per = m.GetBonesPerVertex(); var all = m.GetAllBoneWeights();
                foreach (var c in per) w.Write(c);
                foreach (var b in all) { w.Write(b.boneIndex); w.Write(b.weight); }
                w.Flush(); p.weights = Md5(ms.ToArray());
            }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { foreach (var u in m.uv) { w.Write(u.x); w.Write(u.y); } w.Flush(); p.uvs = Md5(ms.ToArray()); }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
            {
                int n = m.vertexCount; var dv = new Vector3[n]; var dn = new Vector3[n]; var dt = new Vector3[n];
                for (int s = 0; s < m.blendShapeCount; s++)
                {
                    w.Write(m.GetBlendShapeName(s)); int fc = m.GetBlendShapeFrameCount(s); w.Write(fc);
                    for (int f = 0; f < fc; f++) { w.Write(m.GetBlendShapeFrameWeight(s, f)); m.GetBlendShapeFrameVertices(s, f, dv, dn, dt); foreach (var v in dv) W(w, v); foreach (var v in dn) W(w, v); }
                }
                w.Flush(); p.blendShapeData = Md5(ms.ToArray());
            }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms)) { foreach (var b in m.bindposes) for (int i = 0; i < 16; i++) w.Write(b[i]); w.Flush(); p.bindposes = Md5(ms.ToArray()); }
            using (var ms = new MemoryStream()) using (var w = new BinaryWriter(ms))
            {
                for (int s = 0; s < m.subMeshCount; s++) { var t = m.GetTriangles(s); w.Write(t.Length); foreach (int i in t) w.Write(i); p.tris += t.Length / 3; }
                w.Flush(); p.triangles = Md5(ms.ToArray());
            }
            p.all = Md5(Encoding.UTF8.GetBytes($"{p.verts}|{p.subMeshes}|{p.blendShapes}|{p.bones}|{p.tris}|{p.positions}|{p.weights}|{p.uvs}|{p.blendShapeData}|{p.bindposes}|{p.triangles}"));
            return p;
        }

        /// <summary>ghost7.fbx의 주인공 몸 메시(이름 ghost7_body 먼저, 없으면 손가락 뼈를 쓰는 첫 메시)</summary>
        public static Mesh SourceBody()
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(Fbx); if (fbx == null) return null;
            SkinnedMeshRenderer pick = null;
            foreach (var smr in fbx.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr.sharedMesh == null) continue;
                if (smr.sharedMesh.name == BodyName) return smr.sharedMesh;
                if (pick == null && System.Array.Exists(smr.bones, b => b != null && b.name.EndsWith("LeftHandIndex1"))) pick = smr;
            }
            return pick != null ? pick.sharedMesh : null;
        }

        static void Save(string path, Print p, string kind)
        {
            p.kind = kind; p.savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            p.fbxModified = File.Exists(Fbx) ? File.GetLastWriteTime(Fbx).ToString("yyyy-MM-dd HH:mm:ss") : ""; p.fbxMd5 = Md5File(Fbx);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(p, true));
            Debug.Log($"[주인공 손 지문] {kind} 지문 저장 {path}: {p.mesh} 정점 {p.verts} 셰이프 키 {p.blendShapes} 뼈 {p.bones} 전체 {p.all}");
        }

        /// <summary>Hero Hand Dump가 부른다: hero_fit.py 입력(body_ghost7.json)을 만든 몸의 지문</summary>
        public static void SaveDump(Mesh src) => Save(DumpFile, Compute(src), "Dump");

        /// <summary>Hero Hand Build가 부른다: 구운 손 메시의 원본 몸 지문 + 구운 메시 자체의 지문</summary>
        public static void SaveBake(Mesh src, Mesh baked)
        {
            var p = Compute(src); p.bakedAll = baked != null ? Compute(baked).all : ""; p.bakedSaved = File.Exists(Baked) ? File.GetLastWriteTime(Baked).ToString("yyyy-MM-dd HH:mm:ss") : "";
            Save(BakeFile, p, "Build");
        }

        /// <summary>Hero Hand Build 앞: hero_fit.py 입력이 지금 몸에서 나왔는지. 다르면 이유, 같거나 Dump 지문이 아직 없으면 null(없을 때는 경고만)</summary>
        public static string CheckDump(Mesh src)
        {
            if (!File.Exists(DumpFile)) { Debug.LogWarning($"[주인공 손 지문] Dump 지문이 없음({DumpFile}) — 이번 굽기는 정점 수만 맞춰 본다. 다음부터는 Hero Hand Dump가 지문을 남긴다"); return null; }
            var saved = JsonUtility.FromJson<Print>(File.ReadAllText(DumpFile)); var diff = Diff(saved, Compute(src));
            return diff == null ? null : $"hero_fit.py 입력(Dump {saved.savedAt})을 만든 몸과 지금 ghost7.fbx 몸이 다름({diff}) — Hero Hand Dump부터 다시";
        }

        static string Diff(Print a, Print b)
        {
            var d = new List<string>();
            void N(string k, int x, int y) { if (x != y) d.Add($"{k} {x} → 지금 {y}"); }
            void H(string k, string x, string y) { if (x != y) d.Add(k); }
            N("정점 수", a.verts, b.verts); N("재질 칸 수", a.subMeshes, b.subMeshes); N("셰이프 키 수", a.blendShapes, b.blendShapes); N("뼈 수", a.bones, b.bones); N("삼각형 수", a.tris, b.tris);
            H("정점 위치", a.positions, b.positions); H("본 웨이트", a.weights, b.weights); H("UV", a.uvs, b.uvs); H("셰이프 키 내용", a.blendShapeData, b.blendShapeData); H("바인드 포즈", a.bindposes, b.bindposes); H("삼각형 연결", a.triangles, b.triangles);
            if (d.Count == 0 && a.all != b.all) d.Add("전체 지문");
            return d.Count == 0 ? null : string.Join(", ", d);
        }

        /// <summary>실행판 전 검사(건너뛰기 없이, 주인공만): 통과면 null, 아니면 멈출 이유</summary>
        public static string Check(string fingerprintPath = BakeFile) => CheckOne("주인공", fingerprintPath, Fbx, SourceBody(), Baked, Redo);

        /// <summary>한 사람 몫 검사: 저장된 지문 vs 지금 fbx 몸 메시, 그리고 구운 메시가 지문 뒤에 바뀌지 않았는지</summary>
        static string CheckOne(string who, string fingerprintPath, string fbx, Mesh src, string bakedPath, string redo)
        {
            if (!File.Exists(fingerprintPath)) return $"{who} 손 지문 파일이 없음({fingerprintPath}). 지금 구운 손 메시가 어느 몸에서 나왔는지 알 수 없음 — 먼저 {redo}";
            Print saved; try { saved = JsonUtility.FromJson<Print>(File.ReadAllText(fingerprintPath)); } catch (System.Exception e) { return $"{who} 지문 파일을 읽지 못함({fingerprintPath}: {e.Message}) — {redo}"; }
            if (src == null) return $"{fbx}에서 {who} 몸 메시를 못 찾음";
            var diff = Diff(saved, Compute(src));
            if (diff != null) return $"{who}: {Path.GetFileName(fbx)} 몸 메시가 손을 구운 뒤 바뀜(구움 {saved.savedAt}, 그때 fbx 수정 {saved.fbxModified}, 지금 fbx 수정 {File.GetLastWriteTime(fbx):yyyy-MM-dd HH:mm:ss}) — 다른 것: {diff}. 이대로면 게임에는 옛 몸이 나옴 — {redo}";
            var baked = AssetDatabase.LoadAssetAtPath<Mesh>(bakedPath); if (baked == null) return $"{who} 구운 손 메시가 없음({bakedPath}) — 게임에 옛 손이 나옴 — {redo}";
            if (!string.IsNullOrEmpty(saved.bakedAll) && Compute(baked).all != saved.bakedAll) return $"{who} 구운 손 메시({bakedPath})가 지문을 남긴 뒤 다른 것으로 바뀜(되돌리기 · 복사 등) — {redo}";
            return null;
        }

        // ── 경비 손(GuardHands.cs가 바꿔 끼우는 Resources/GuardGear/SP_Hand_*_body.asset, 2026-12-27) ──
        public static readonly string[] Guards = { "heavyguard_v2", "supervisor_v2" };
        public const string GuardRedo = "메뉴 ShadowProtocol/Guard Hand Dump → Tools/PistolGrip 손 맞추기(hand_*.json 다시 만들기) → 메뉴 ShadowProtocol/Guard Pistol Assets(끝에서 ShadowProtocolGuardHands.Build) 순서로 다시 굽기";
        public static string GuardFbx(string n) => $"Assets/ShadowProtocol/Models/CharactersFinal/{n}_final.fbx";
        public static string GuardFile(string n) => $"Tools/PistolGrip/source_fingerprint_{n}.json";
        public static string GuardBaked(Mesh src) => src == null ? "" : "Assets/ShadowProtocol/Resources/GuardGear/SP_Hand_" + src.name + ".asset";
        /// <summary>경비 fbx의 몸 메시(ShadowProtocolGuardHands.Mesh와 같은 고르기: 뼈 LeftHand를 쓰는 첫 메시)</summary>
        public static Mesh GuardSource(string n)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(GuardFbx(n)); if (go == null) return null;
            foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s.sharedMesh != null && System.Array.Exists(s.bones, b => b != null && b.name.Substring(b.name.LastIndexOf(':') + 1) == "LeftHand")) return s.sharedMesh;
            return null;
        }
        /// <summary>경비 굽기(ShadowProtocolGuardHands.Mesh) 끝에서 부른다</summary>
        public static void SaveGuard(string n, Mesh src, Mesh baked)
        {
            var p = Compute(src); p.bakedAll = baked != null ? Compute(baked).all : ""; var bp = GuardBaked(src);
            p.bakedSaved = File.Exists(bp) ? File.GetLastWriteTime(bp).ToString("yyyy-MM-dd HH:mm:ss") : "";
            p.kind = "GuardBuild " + n; p.savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); string f = GuardFbx(n);
            p.fbxModified = File.Exists(f) ? File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm:ss") : ""; p.fbxMd5 = Md5File(f);
            File.WriteAllText(GuardFile(n), JsonUtility.ToJson(p, true));
            Debug.Log($"[경비 손 지문] {n} 지문 저장 {GuardFile(n)}: {p.mesh} 정점 {p.verts} 전체 {p.all}");
        }
        public static string CheckGuard(string n) { var s = GuardSource(n); return CheckOne("경비 " + n, GuardFile(n), GuardFbx(n), s, GuardBaked(s), GuardRedo); }

        /// <summary>주인공 + 경비 전부. 통과면 null</summary>
        public static string CheckAll()
        {
            var why = new List<string>(); var h = Check(); if (h != null) why.Add(h);
            foreach (var n in Guards) { var g = CheckGuard(n); if (g != null) why.Add(g); }
            return why.Count == 0 ? null : string.Join(" / ", why);
        }

        /// <summary>
        /// 경비 지문 처음 남기기(2026-12-27): 굽기를 다시 하지 않고, 지금 경비 fbx와 구운 자료가 맞을 때만 지금 상태로 지문을 저장한다.
        /// 맞는지 보는 법: 구운 메시 앞 n0(= 원본 정점 수) 정점의 UV가 원본과 똑같고, 원본 재질 칸 삼각형 가운데 원본 정점만 쓰는 것은 모두 원본에 있던 삼각형이며,
        /// 손가락 아닌 뼈의 바인드 포즈가 같고, 위치가 다른 정점은 옷 옮기기 표(heavy_move.txt) 몫 안이고, fbx가 구운 자료보다 먼저 수정됐을 것.
        /// </summary>
        [MenuItem("ShadowProtocol/Guard Hand Fingerprint Seed")]
        public static void SeedGuards()
        {
            var sb = new StringBuilder($"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss} 경비 지문 처음 남기기\n");
            foreach (var n in Guards)
            {
                var src = GuardSource(n); var bp = GuardBaked(src); var baked = AssetDatabase.LoadAssetAtPath<Mesh>(bp);
                if (src == null || baked == null) { sb.AppendLine($"{n}: 원본 {(src != null)} 구운 것 {(baked != null)} — 저장 안 함"); continue; }
                int n0 = src.vertexCount; var bad = new List<string>();
                if (baked.vertexCount <= n0) bad.Add($"구운 정점 {baked.vertexCount} ≤ 원본 {n0}");
                if (baked.subMeshCount != src.subMeshCount + 1) bad.Add($"재질 칸 {baked.subMeshCount} ≠ {src.subMeshCount}+1");
                if (baked.bindposes.Length != src.bindposes.Length) bad.Add($"뼈 {baked.bindposes.Length} ≠ {src.bindposes.Length}");
                int uvDiff = 0, posDiff = 0, wDiff = 0, moved = 0, triForeign = 0, triOrig = 0, bpDiff = 0; float posMax = 0f;
                if (bad.Count == 0)
                {
                    var su = src.uv; var bu = baked.uv; for (int i = 0; i < n0; i++) if (su[i].x != bu[i].x || su[i].y != bu[i].y) uvDiff++;
                    // 굽기의 옷 다듬기(MoveWear · TuckPouches · SmoothSleeve)를 원본 사본에 저장 없이 다시 돌려, 구운 메시 앞 n0 정점과 똑같은지 본다
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(GuardFbx(n)); SkinnedMeshRenderer smr = null;
                    foreach (var s in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.sharedMesh == src) smr = s;
                    var bn0 = System.Array.ConvertAll(smr.bones, x => x.name.Substring(x.name.LastIndexOf(':') + 1)); int hips = System.Array.IndexOf(bn0, "Hips");
                    var P = new List<Vector3>(src.vertices); var N = new List<Vector3>(src.normals); var U = new List<Vector2>(src.uv); var W = new List<BoneWeight>(src.boneWeights);
                    var gh = typeof(ShadowProtocolGuardHands); const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
                    if (n.StartsWith("heavy")) { gh.GetMethod("MoveWear", bf).Invoke(null, new object[] { "Tools/PistolGrip/heavy_move.txt", P, N, W, hips, smr.bones, go.transform, smr.transform }); gh.GetMethod("TuckPouches", bf).Invoke(null, new object[] { P, W, hips, go.transform, smr.transform }); }
                    else { gh.GetMethod("MoveWear", bf).Invoke(null, new object[] { "Tools/PistolGrip/wear_move.txt", P, N, W, hips, smr.bones, go.transform, smr.transform }); gh.GetMethod("SmoothSleeve", bf).Invoke(null, new object[] { P, U, W, bn0, go.transform, smr.transform }); }
                    var sv = src.vertices; var bv = baked.vertices; var bw = baked.boneWeights;
                    for (int i = 0; i < n0; i++)
                    {
                        if ((sv[i] - P[i]).sqrMagnitude > 1e-12f) moved++;
                        float d = (P[i] - bv[i]).magnitude; posMax = Mathf.Max(posMax, d); if (d > 1e-6f) posDiff++;
                        var a = W[i]; var b = bw[i];
                        if (a.boneIndex0 != b.boneIndex0 || a.boneIndex1 != b.boneIndex1 || a.boneIndex2 != b.boneIndex2 || a.boneIndex3 != b.boneIndex3 || Mathf.Abs(a.weight0 - b.weight0) > 1e-5f || Mathf.Abs(a.weight1 - b.weight1) > 1e-5f || Mathf.Abs(a.weight2 - b.weight2) > 1e-5f || Mathf.Abs(a.weight3 - b.weight3) > 1e-5f) wDiff++;
                    }
                    for (int s = 0; s < src.subMeshCount; s++)
                    {
                        var set = new HashSet<(int, int, int)>(); var t = src.GetTriangles(s); for (int i = 0; i < t.Length; i += 3) set.Add((t[i], t[i + 1], t[i + 2]));
                        var b = baked.GetTriangles(s); for (int i = 0; i < b.Length; i += 3) { if (b[i] >= n0 || b[i + 1] >= n0 || b[i + 2] >= n0) continue; triOrig++; if (!set.Contains((b[i], b[i + 1], b[i + 2]))) triForeign++; }
                    }
                    var fb = AssetDatabase.LoadAssetAtPath<GameObject>(GuardFbx(n)); string[] names = null;
                    foreach (var s in fb.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s.sharedMesh == src) names = System.Array.ConvertAll(s.bones, x => x.name.Substring(x.name.LastIndexOf(':') + 1));
                    for (int i = 0; i < src.bindposes.Length; i++) { bool finger = names != null && names[i].Contains("Hand") && !names[i].EndsWith("Hand"); if (!finger && src.bindposes[i] != baked.bindposes[i]) bpDiff++; }
                    if (uvDiff > 0) bad.Add($"UV 다른 정점 {uvDiff}");
                    if (triForeign > 0) bad.Add($"원본에 없던 삼각형 {triForeign}/{triOrig}");
                    if (bpDiff > 0) bad.Add($"손가락 아닌 뼈 바인드 포즈 다름 {bpDiff}");
                    if (posDiff > 0) bad.Add($"재현한 위치와 다른 정점 {posDiff}(최대 {posMax:0.000000} m)");
                    if (wDiff > 0) bad.Add($"재현한 웨이트와 다른 정점 {wDiff}");
                    if (File.GetLastWriteTime(GuardFbx(n)) > File.GetLastWriteTime(bp)) bad.Add("fbx가 구운 자료보다 나중에 수정됨");
                    sb.AppendLine($"{n}: 원본 정점 {n0}, 구운 정점 {baked.vertexCount}, UV 다른 정점 {uvDiff}, 옷 다듬기로 옮겨진 정점 {moved}, 재현 위치 차 정점 {posDiff}(최대 {posMax:0.000000} m), 재현 웨이트 차 정점 {wDiff}, 원본 정점만 쓰는 삼각형 {triOrig}개 중 원본에 없던 것 {triForeign}, 손가락 아닌 뼈 바인드 포즈 다름 {bpDiff}, fbx 수정 {File.GetLastWriteTime(GuardFbx(n)):MM-dd HH:mm} / 구움 {File.GetLastWriteTime(bp):MM-dd HH:mm}");
                }
                if (bad.Count > 0) { sb.AppendLine($"{n}: 안 맞음 — {string.Join(", ", bad)} — 지문 저장 안 함"); continue; }
                SaveGuard(n, src, baked); sb.AppendLine($"{n}: 맞음 → 지문 저장 {GuardFile(n)}");
            }
            sb.AppendLine("CheckGuard 결과: " + string.Join(" | ", System.Array.ConvertAll(Guards, g => g + "=" + (CheckGuard(g) ?? "통과"))));
            File.WriteAllText("Tools/PistolGrip/fingerprint_seed_last.txt", sb.ToString()); Debug.Log("[경비 손 지문] " + sb);
        }

        /// <summary>실행판 전 문(주인공 + 경비): 통과(또는 건너뜀)면 true. 건너뛰기는 환경 변수나 건너뛰기 파일(한 번 쓰면 지움)로, 기록을 남긴다</summary>
        public static bool Gate(out string why)
        {
            why = CheckAll(); if (why == null) { Debug.Log("[손 지문] 실행판 전 검사 통과: 구운 주인공 · 경비 손 메시가 지금 fbx 몸에서 나옴"); WriteBuildResult("통과"); return true; }
            string reason = System.Environment.GetEnvironmentVariable(SkipEnv), how = "환경 변수 " + SkipEnv;
            if (string.IsNullOrEmpty(reason) && File.Exists(SkipFile)) { reason = File.ReadAllText(SkipFile).Trim(); if (reason.Length == 0) reason = "(이유 없음)"; how = "건너뛰기 파일 " + SkipFile; try { File.Delete(SkipFile); } catch { } }
            if (string.IsNullOrEmpty(reason)) return false;
            string line = $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\t건너뜀({how})\t이유: {reason}\t검사 결과: {why}";
            try { File.AppendAllText(SkipLog, line + "\n"); } catch { }
            Debug.LogWarning("[주인공 손 지문] 실행판 전 검사를 건너뜀 — " + line);
            WriteBuildResult($"건너뜀({how}, 이유: {reason})");
            why = null; return true;
        }

        /// <summary>2026-12-28 A묶음 12번: 실행판 Player.log에 지문 검사 결과가 남지 않았다 → 결과를 Resources 글로 써 두고, 실행판의 HeroHands.Apply가 손 메시 적용 줄에 함께 적는다</summary>
        public const string BuildResultAsset = "Assets/ShadowProtocol/Resources/HeroHands/fingerprint_build.txt";
        static void WriteBuildResult(string result)
        {
            try
            {
                File.WriteAllText(BuildResultAsset, $"{result} · 검사 {System.DateTime.Now:yyyy-MM-dd HH:mm:ss} · 대상 주인공+경비 손 메시\n");
                AssetDatabase.ImportAsset(BuildResultAsset, ImportAssetOptions.ForceSynchronousImport);
            }
            catch (System.Exception e) { Debug.LogWarning("[손 지문] 결과 글 쓰기 실패: " + e.Message); }
        }

        [MenuItem("ShadowProtocol/Hero Hand Fingerprint Check")]
        public static void CheckMenu()
        {
            string why = CheckAll(); string line = why == null ? "[손 지문] 검사 통과(주인공 · 경비)" : "[손 지문] 검사 멈춤: " + why;
            if (why == null) Debug.Log(line); else Debug.LogError(line);
            File.WriteAllText("Tools/HeroHands/fingerprint_check_last.txt", $"{System.DateTime.Now:yyyy-MM-dd HH:mm:ss}\n{line}\n");
        }
    }

    /// <summary>메뉴 Build Windows 말고 다른 길(File/Build Settings 등)로 실행판을 만들 때도 같은 검사</summary>
    class HeroHandBuildGate : IPreprocessBuildWithReport
    {
        public int callbackOrder => -100;
        public void OnPreprocessBuild(BuildReport report)
        {
            if (ShadowProtocolHeroFingerprint.CheckedThisBuild) return;
            if (!ShadowProtocolHeroFingerprint.Gate(out string why)) throw new BuildFailedException("[ShadowProtocol] Windows 빌드 멈춤: " + why);
        }
    }
}
