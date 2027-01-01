using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 손이 허벅지·골반(도포 자락 포함)을 파고들지 않게(2026-12-16, 사용자 "주인공 판정이 거의가 아니라 완전 깨끗하다가 나와야지").
    /// 사람처럼 조작 19단계에 남은 "손이 몸 파고듦" 18~24프레임(최악 3cm)은 손등이 같은 쪽 허벅지 면(LeftUpLeg·RightUpLeg)·골반 면(Hips)에 들어간 것이었다.
    /// 1차(허벅지 둘레 최대 반지름 원통)는 도포 자락이 넓은 쪽 반지름으로 다른 쪽까지 부풀려, 닿지 않은 손도 밀어 팔 벌어짐이 1→109프레임으로 늘었다.
    /// 2차: 시험(ShadowProtocolHumanProbe.HandPenetration)과 같은 방식 — 실제 면과 그 면의 법선으로 깊이를 잰다.
    ///  시작 때 한 번: 몸 꼭짓점의 모든 영향 뼈·가중치를 기억하고, 손 꼭짓점(손 뼈 가중치 0.9 넘음 — 시험과 같은 기준)은 손 뼈 공간 좌표로 기억한다.
    ///  매 프레임(마무리 맨 끝): 손 근처 몸 면을 실제 스키닝 위치로 구해 3cm 격자에 넣고, 손 점마다 가장 가까운 면을 찾아
    ///  면 안쪽 깊이 + handClearMargin만큼 팔꿈치·위팔을 돌려 면 법선 쪽으로 민다.
    ///  닿지 않은 프레임은 아무것도 바꾸지 않는다(깊이가 0에서 연속으로 커지므로 튀지 않음).
    /// 2026-12-27 가볍게(앉은 채 초당 1.6장 → 감독 측정): 계산 방식은 그대로, 세 가지만 바꿨다.
    ///  ① 몸 준비·깊이 재기를 Burst 작업으로(편집기 Mono에서 손 점 하나에 2.5µs). ② 손에서 먼 면 덩어리는 경계구로 통째로 건너뛰고,
    ///  깊이 재기는 거리 하한으로 칸·면을 건너뛴다(결과는 전과 같음). ③ 되풀이 중에는 손 점 전체 대신 대표 점 + 지금 깊은 점만 쓰고,
    ///  처음·끝 확인은 손 점 전체로. 진전 없는 되풀이는 일찍 멈추고, 여러 자세 찾기(ArmSearch)는 실제로 1mm 넘게 들어갔을 때만 한 번에 묶어 잰다.
    /// </summary>
    public partial class CharacterProceduralPose
    {
        [Header("손-허벅지 겹침 방지(2026-12-16)")]
        public bool handClear = true;
        [Tooltip("면 밖으로 띄워 둘 여유(m). 시험 기준은 1cm 넘게 들어가면 걸림 — 스킨 변형(뼈 하나로 본 근사) 오차를 덮는 만큼만")]
        public float handClearMargin = 0.004f;
        [Tooltip("한 번에 미는 최대 거리(m)")]
        public float handClearMaxStep = 0.05f;
        /// <summary>시험용: 끄고 비교</summary>
        public static bool HandClearOff;

        const float HcCell = 0.03f;
        const float HcClusterCell = 0.03f;
        const int HcHandSample = 64, HcActiveDeep = 48, HcMaxMats = 40;
        // 3차(2026-12-16): 몸 면을 시험(HandPenetration, BakeMesh)과 같은 실제 스키닝 위치로 본다(모든 가중치 — 화질 "Ultra"는 꼭짓점당 뼈 제한 없음).
        // 2차는 한 뼈에 주로 실린 삼각형만 뼈와 함께 굳은 것으로 봐서, 골반·허벅지 사이처럼 가중치가 나뉜 면을 놓쳤다
        // (시험 1.0~1.7cm인 프레임에 보정이 본 깊이 0 — F188·F237·F435).
        SkinnedMeshRenderer hcSmr;
        Transform[] hcBones; Matrix4x4[] hcBind;
        int[] hcUsedBones; int hcTriCount;
        Vector3[][] hcHand;  // [0] 왼손, [1] 오른손: 손 뼈 공간 좌표(손 뼈 0.9 넘는 꼭짓점 전부)
        readonly Vector3[] hcHandC = new Vector3[2]; readonly float[] hcHandR = new float[2];
        bool hcReady, hcTried;
        public float LastHandClearPush { get; private set; }
        int hcCandN, hcStamp, hcPrepFrame = -1; Matrix4x4[] hcPrevSkin; readonly Vector3[] hcPrevQC = new Vector3[2];
        int hcGX0, hcGY0, hcGZ0, hcGNX, hcGNY, hcGNZ;
        // Burst 작업용(영구, OnDestroy에서 해제)
        NativeArray<Vector3> hnVBind, hnV, hnClC, hnCA, hnCB, hnCC, hnCN, hnCCen, hnHandAll0, hnHandAll1, hnAct0, hnAct1;
        NativeArray<float> hnClBoneW; NativeArray<int> hnClDom, hnCT;
        NativeArray<int> hnVStart, hnVBone, hnTri, hnClBoneStart, hnClBone, hnClTriStart, hnClTri, hnVStamp, hnMeta, hnGStart, hnGFill, hnGTri, hnNb;
        NativeArray<float> hnVW, hnClR, hnBoneScale, hnCRad, hnGRad, hnOut, hnPer;
        NativeArray<Matrix4x4> hnSkin, hnMats;
        Vector3[][] hcHandS, hcHandF = new Vector3[2][]; // 대표 점 / 손 점 전체(가장 먼 점 뽑기 순서) — 손 메시 꼭짓점 그대로
        // 「전체 확인」(처음 · 끝 판정)에 쓰는 점 수: 손 점 전체를 가장 먼 점 뽑기 순서로 늘어놓은 앞 256개(점 사이 약 1cm).
        // 775개 다 쓰면 한 번에 0.45ms(편집기) — 256개면 0.15ms. 시험(HandPenetration)은 따로 손 점 전체로 잰다
        const int HcFullCheck = 256;
        readonly int[] hcPerN = new int[2];
        readonly int[] hcActN = new int[2];
        readonly bool[] lateralBlocked = new bool[2];
        readonly System.Text.StringBuilder[] hcIter = { new System.Text.StringBuilder(), new System.Text.StringBuilder() };
        int hcIterFrame = -1;
        bool hcTrace; // 진단 글(hcIter)은 DebugHandClear를 한 번이라도 부른 뒤에만 만든다(매 프레임 글자 만들기 없음)
        Transform[] hcUps, hcLows, hcHands;
        static readonly float[] HcSearchAngs = { 4f, 8f, 14f, 22f, 30f };
        // ArmSearch 한 판의 후보 자세(묶어 재기)
        readonly int[] hcSrOpt = new int[HcMaxMats]; readonly float[] hcSrAng = new float[HcMaxMats];

        void BuildHandClear()
        {
            if (animator == null || !animator.isHuman) return;
            Transform lh = animator.GetBoneTransform(HumanBodyBones.LeftHand), rh = animator.GetBoneTransform(HumanBodyBones.RightHand);
            SkinnedMeshRenderer smr = null;
            foreach (var s in animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (s.sharedMesh == null || !s.sharedMesh.isReadable) continue;
                if (System.Array.IndexOf(s.bones, lh) < 0) continue;
                if (smr == null || s.sharedMesh.vertexCount > smr.sharedMesh.vertexCount) smr = s;
            }
            if (smr == null || lh == null || rh == null) return;
            var mesh = smr.sharedMesh; var bones = smr.bones; var bp = mesh.bindposes; var bw = mesh.boneWeights; var v = mesh.vertices; var tris = mesh.triangles;
            if (bw.Length != v.Length || bp.Length != bones.Length) return;
            int Idx(HumanBodyBones h) { var t = animator.GetBoneTransform(h); return t == null ? -2 : System.Array.IndexOf(bones, t); }
            // 시험과 같은 분류: 손(손 뼈 0.9 넘음) / 팔·손 / 몸
            var hand = new HashSet<int> { Idx(HumanBodyBones.LeftHand), Idx(HumanBodyBones.RightHand) };
            var arm = new HashSet<int> { Idx(HumanBodyBones.LeftUpperArm), Idx(HumanBodyBones.RightUpperArm), Idx(HumanBodyBones.LeftLowerArm), Idx(HumanBodyBones.RightLowerArm),
                                         Idx(HumanBodyBones.LeftShoulder), Idx(HumanBodyBones.RightShoulder) };
            // 손이 닿을 수 있는 아래쪽 몸(골반·허리·허벅지·정강이)에 가중치가 조금이라도 있는 몸 꼭짓점만
            var low = new HashSet<int> { Idx(HumanBodyBones.Hips), Idx(HumanBodyBones.Spine), Idx(HumanBodyBones.LeftUpperLeg), Idx(HumanBodyBones.RightUpperLeg),
                                         Idx(HumanBodyBones.LeftLowerLeg), Idx(HumanBodyBones.RightLowerLeg) };
            // 바인드 자세 골반 높이 + 키의 20% 아래(메시 좌표)
            float minY = float.MaxValue, maxY = float.MinValue; foreach (var p0 in v) { if (p0.y < minY) minY = p0.y; if (p0.y > maxY) maxY = p0.y; }
            int hipI = Idx(HumanBodyBones.Hips);
            float hipY = hipI >= 0 ? bp[hipI].inverse.GetColumn(3).y : (minY + maxY) * 0.5f;
            float lowTopY = hipY + 0.2f * (maxY - minY);
            // 손 뼈 아래(손가락) 뼈 표시
            var fingerBone = new bool[bones.Length];
            {
                var lhT = animator.GetBoneTransform(HumanBodyBones.LeftHand); var rhT = animator.GetBoneTransform(HumanBodyBones.RightHand);
                for (int k = 0; k < bones.Length; k++)
                    if (bones[k] != null && ((lhT != null && bones[k] != lhT && bones[k].IsChildOf(lhT)) || (rhT != null && bones[k] != rhT && bones[k].IsChildOf(rhT)))) fingerBone[k] = true;
            }
            int[] map = new int[v.Length];
            var vb = new List<int>(); var vw = new List<float>(); var vp = new List<Vector3>(); var vs = new List<int>();
            var bpv = mesh.GetBonesPerVertex(); var allW = mesh.GetAllBoneWeights();
            var wStart = new int[v.Length]; { int acc = 0; for (int i = 0; i < v.Length; i++) { wStart[i] = acc; acc += bpv[i]; } }
            for (int i = 0; i < v.Length; i++)
            {
                map[i] = -1;
                var w = bw[i]; int b = w.boneIndex0;
                bool anyArm = arm.Contains(b) || hand.Contains(b) || (w.weight1 > 0.2f && (arm.Contains(w.boneIndex1) || hand.Contains(w.boneIndex1)));
                if (anyArm || hand.Contains(b)) continue;
                if (fingerBone[b] || (w.weight1 > 0.2f && fingerBone[w.boneIndex1])) continue; // 손가락(바인드 자세에서 허벅지 높이라 아래 조건에 걸렸다 → 제 손가락 면을 몸으로 봄)
                bool lowW = (low.Contains(w.boneIndex0) && w.weight0 > 0f) || (low.Contains(w.boneIndex1) && w.weight1 > 0f) || (low.Contains(w.boneIndex2) && w.weight2 > 0f) || (low.Contains(w.boneIndex3) && w.weight3 > 0f);
                // 도포 자락처럼 하체 뼈가 아닌 뼈에 실린 몸 꼭짓점도 허벅지 높이면 넣는다(F343: 시험이 고른 허벅지 면의 다른 꼭짓점이 자락 뼈라 빠져 깊이 0으로 봄)
                if (!lowW && v[i].y > lowTopY) continue;
                map[i] = vp.Count; vp.Add(v[i]); vs.Add(vb.Count);
                // 모든 가중치를 합 1로 맞춰 둔다(시험 BakeMesh와 같은 모양)
                float sum = 0f; for (int j = 0; j < bpv[i]; j++) sum += allW[wStart[i] + j].weight;
                if (sum <= 1e-6f) sum = 1f;
                for (int j = 0; j < bpv[i]; j++) { var bw1 = allW[wStart[i] + j]; if (bw1.weight <= 0f) continue; vb.Add(bw1.boneIndex); vw.Add(bw1.weight / sum); }
            }
            var tl = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = map[tris[t]], b2 = map[tris[t + 1]], c = map[tris[t + 2]];
                if (a >= 0 && b2 >= 0 && c >= 0) { tl.Add(a); tl.Add(b2); tl.Add(c); }
            }
            if (tl.Count == 0) return;
            vs.Add(vb.Count);
            int[] vStart = vs.ToArray(), vBone = vb.ToArray(), tri = tl.ToArray(); Vector3[] vBind = vp.ToArray();
            var used = new HashSet<int>(); foreach (int b in vBone) if (b >= 0 && b < bones.Length) used.Add(b);

            // 면 덩어리: 바인드 자세 무게중심 3cm 칸마다. 스키닝(가중치 합 1, 뼈마다 강체+크기)은 꼭짓점을 뼈별 위치의 볼록 결합으로 옮기므로
            // 덩어리 안 모든 점은 「중심을 뼈마다 옮긴 점들」의 경계구 + 바인드 반지름×뼈 크기 안에 있다 → 이 구가 손에서 멀면 그 덩어리 면은 볼 필요 없음
            var cl = new Dictionary<long, List<int>>();
            for (int t = 0; t < tri.Length; t += 3)
            {
                Vector3 c0 = (vBind[tri[t]] + vBind[tri[t + 1]] + vBind[tri[t + 2]]) / 3f;
                long key = ((long)(Mathf.FloorToInt(c0.x / HcClusterCell) + 4096) << 26) | ((long)(Mathf.FloorToInt(c0.y / HcClusterCell) + 4096) << 13) | (long)(Mathf.FloorToInt(c0.z / HcClusterCell) + 4096);
                if (!cl.TryGetValue(key, out var lst)) cl[key] = lst = new List<int>();
                lst.Add(t);
            }
            // 덩어리 경계: 주로 실린 뼈 d로 옮긴 중심에서, 스키닝 점 = M_d·v + Σ_{j≠d} w_j(M_j·v − M_d·v)이므로
            // |점 − M_d·c0| ≤ s·r + min(Σ_{j≠d} wmax_j·X_j, max X_j), X_j = |M_j·c0 − M_d·c0| + 2·s·r (s 뼈 크기 최대, r 바인드 반지름, wmax_j 덩어리 안 그 뼈 최대 가중치)
            var ts = new List<int>(); var tst = new List<int>(); var bs = new List<int>(); var bst = new List<int>(); var bw2 = new List<float>(); var cc = new List<Vector3>(); var cr = new List<float>(); var cd = new List<int>();
            var bmax = new Dictionary<int, float>(); var bsum = new Dictionary<int, float>();
            foreach (var lst in cl.Values)
            {
                tst.Add(ts.Count); bst.Add(bs.Count);
                Vector3 c0 = Vector3.zero; int nv = 0;
                foreach (int t in lst) for (int q = 0; q < 3; q++) { c0 += vBind[tri[t + q]]; nv++; }
                c0 /= nv; float r0 = 0f; bmax.Clear(); bsum.Clear();
                foreach (int t in lst)
                {
                    ts.Add(t);
                    for (int q = 0; q < 3; q++)
                    {
                        int vi = tri[t + q]; r0 = Mathf.Max(r0, (vBind[vi] - c0).magnitude);
                        for (int j = vStart[vi]; j < vStart[vi + 1]; j++)
                        {
                            int bj = vBone[j]; float wj = vw[j];
                            bmax[bj] = bmax.TryGetValue(bj, out var m0) ? Mathf.Max(m0, wj) : wj;
                            bsum[bj] = (bsum.TryGetValue(bj, out var s0) ? s0 : 0f) + wj;
                        }
                    }
                }
                int dom = -1; float dw = -1f; foreach (var kv in bsum) if (kv.Value > dw) { dw = kv.Value; dom = kv.Key; }
                foreach (var kv in bmax) { bs.Add(kv.Key); bw2.Add(kv.Value); }
                cc.Add(c0); cr.Add(r0); cd.Add(dom);
            }
            tst.Add(ts.Count); bst.Add(bs.Count);

            hcHand = new Vector3[2][]; hcHandS = new Vector3[2][];
            Transform[] hands = { lh, rh };
            for (int k = 0; k < 2; k++)
            {
                int hi = System.Array.IndexOf(bones, hands[k]); if (hi < 0) return;
                var list = new List<Vector3>();
                for (int i = 0; i < v.Length; i++) if (bw[i].boneIndex0 == hi && bw[i].weight0 > 0.9f) list.Add(bp[hi].MultiplyPoint3x4(v[i]));
                if (list.Count == 0) return;
                var all = list.ToArray(); hcHand[k] = all;
                Vector3 c0 = Vector3.zero; foreach (var q in all) c0 += q; c0 /= all.Length;
                float r0 = 0f; foreach (var q in all) r0 = Mathf.Max(r0, (q - c0).magnitude);
                hcHandC[k] = c0; hcHandR[k] = r0;
                // 손 점 전체를 가장 먼 점 뽑기 순서로 늘어놓는다(앞 N개가 언제나 손 둘레 끝 · 손등 · 손바닥에 고르게 퍼진 점). 앞 64개 = 대표 점
                int n = all.Length;
                var dmin = new float[all.Length]; var pick = new Vector3[n];
                int cur = 0; float far = -1f; for (int i = 0; i < all.Length; i++) { float d = (all[i] - c0).sqrMagnitude; if (d > far) { far = d; cur = i; } }
                for (int i = 0; i < all.Length; i++) dmin[i] = float.MaxValue;
                for (int m = 0; m < n; m++)
                {
                    pick[m] = all[cur]; int nx = 0; float best = -1f;
                    for (int i = 0; i < all.Length; i++)
                    {
                        float d = (all[i] - all[cur]).sqrMagnitude; if (d < dmin[i]) dmin[i] = d;
                        if (dmin[i] > best) { best = dmin[i]; nx = i; }
                    }
                    cur = nx;
                }
                hcHandF[k] = pick;
                hcHandS[k] = new Vector3[Mathf.Min(HcHandSample, n)]; System.Array.Copy(pick, hcHandS[k], hcHandS[k].Length);
            }

            hcSmr = smr; hcBones = bones; hcBind = bp; hcTriCount = tri.Length / 3; hcPrevSkin = new Matrix4x4[bones.Length]; hcEndSkin = new Matrix4x4[bones.Length];
            hcUsedBones = new List<int>(used).ToArray();
            DisposeHandClear();
            var P = Allocator.Persistent;
            hnVBind = new NativeArray<Vector3>(vBind, P); hnVStart = new NativeArray<int>(vStart, P); hnVBone = new NativeArray<int>(vBone, P); hnVW = new NativeArray<float>(vw.ToArray(), P);
            hnTri = new NativeArray<int>(tri, P);
            hnV = new NativeArray<Vector3>(vBind.Length, P); hnVStamp = new NativeArray<int>(vBind.Length, P); hcStamp = 0;
            hnClC = new NativeArray<Vector3>(cc.ToArray(), P); hnClR = new NativeArray<float>(cr.ToArray(), P);
            hnClBoneStart = new NativeArray<int>(bst.ToArray(), P); hnClBone = new NativeArray<int>(bs.ToArray(), P);
            hnClBoneW = new NativeArray<float>(bw2.ToArray(), P); hnClDom = new NativeArray<int>(cd.ToArray(), P);
            hnClTriStart = new NativeArray<int>(tst.ToArray(), P); hnClTri = new NativeArray<int>(ts.ToArray(), P);
            hnSkin = new NativeArray<Matrix4x4>(bones.Length, P); hnBoneScale = new NativeArray<float>(bones.Length, P);
            int nt = hcTriCount;
            hnCA = new NativeArray<Vector3>(nt, P); hnCB = new NativeArray<Vector3>(nt, P); hnCC = new NativeArray<Vector3>(nt, P);
            hnCN = new NativeArray<Vector3>(nt, P); hnCCen = new NativeArray<Vector3>(nt, P); hnCRad = new NativeArray<float>(nt, P);
            hnMeta = new NativeArray<int>(8, P); hnGTri = new NativeArray<int>(nt, P); hnCT = new NativeArray<int>(nt, P);
            HcGridAlloc(16384);
            var nb = new List<int>();
            for (int r = 0; r <= 3; r++) for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                if (dx * dx + dy * dy + dz * dz == r) { nb.Add(dx); nb.Add(dy); nb.Add(dz); }  // 가까운 칸부터(자기 칸 → 면 → 모서리 → 꼭짓점)
            hnNb = new NativeArray<int>(nb.ToArray(), P);
            hnHandAll0 = new NativeArray<Vector3>(hcHandF[0], P); hnHandAll1 = new NativeArray<Vector3>(hcHandF[1], P);
            hnAct0 = new NativeArray<Vector3>(HcHandSample + HcActiveDeep, P); hnAct1 = new NativeArray<Vector3>(HcHandSample + HcActiveDeep, P);
            hnMats = new NativeArray<Matrix4x4>(HcMaxMats, P); hnOut = new NativeArray<float>(HcMaxMats * 4, P);
            hnPer = new NativeArray<float>(Mathf.Max(hcHand[0].Length, hcHand[1].Length), P);
            hcReady = true;
        }

        void HcGridAlloc(int cells)
        {
            if (hnGStart.IsCreated) hnGStart.Dispose(); if (hnGFill.IsCreated) hnGFill.Dispose(); if (hnGRad.IsCreated) hnGRad.Dispose();
            hnGStart = new NativeArray<int>(cells + 1, Allocator.Persistent); hnGFill = new NativeArray<int>(cells + 1, Allocator.Persistent); hnGRad = new NativeArray<float>(cells + 1, Allocator.Persistent);
        }

        void DisposeHandClear()
        {
            void D<T>(ref NativeArray<T> a) where T : struct { if (a.IsCreated) a.Dispose(); a = default; }
            D(ref hnVBind); D(ref hnV); D(ref hnClC); D(ref hnCA); D(ref hnCB); D(ref hnCC); D(ref hnCN); D(ref hnCCen); D(ref hnHandAll0); D(ref hnHandAll1); D(ref hnAct0); D(ref hnAct1);
            D(ref hnVStart); D(ref hnVBone); D(ref hnTri); D(ref hnClBoneStart); D(ref hnClBone); D(ref hnClTriStart); D(ref hnClTri); D(ref hnVStamp); D(ref hnMeta); D(ref hnGStart); D(ref hnGFill); D(ref hnGTri); D(ref hnNb);
            D(ref hnVW); D(ref hnClR); D(ref hnBoneScale); D(ref hnCRad); D(ref hnGRad); D(ref hnOut); D(ref hnPer);
            D(ref hnSkin); D(ref hnMats); D(ref hnClBoneW); D(ref hnClDom); D(ref hnCT);
            hcCandN = 0; hcGNX = hcGNY = hcGNZ = 0;
        }

        /// <summary>이번 자세에서 두 손 근처 몸 삼각형을 실제 스키닝 위치로 구해 3cm 격자(무게중심)에 넣는다.
        /// 넣는 범위: 손 점(전체)의 경계구 + 3cm(깊이를 재는 거리) + 여유(되풀이 동안 손이 움직이는 만큼, 진단 5cm · 매 프레임 8cm).
        /// reuse(매 프레임): 같은 프레임 두 번째(AfterAnatomy)에 두 손이 첫 준비 때보다 4cm 안으로만 움직였으면 그때 고른 면을 그대로 쓰고
        /// (남은 여유 4cm 이상 — 전에는 매번 5cm), 몸 뼈가 움직였으면 그 면들만 다시 스키닝한다</summary>
        void PrepareHandClearBody(bool reuse = false)
        {
            bool again = reuse && hcPrepFrame == Time.frameCount;
            if (again) for (int k = 0; k < 2 && again; k++) { Transform h = k == 0 ? lHand : rHand; if ((h.TransformPoint(hcHandC[k]) - hcPrevQC[k]).sqrMagnitude > 0.04f * 0.04f) again = false; }
            bool bonesSame = again;
            foreach (int b in hcUsedBones)
            {
                var m = hcBones[b] != null ? hcBones[b].localToWorldMatrix * hcBind[b] : Matrix4x4.identity;
                if (bonesSame) { var o = hcPrevSkin[b]; for (int e = 0; e < 16 && bonesSame; e++) if (Mathf.Abs(m[e] - o[e]) > 1e-6f) bonesSame = false; }
                hcPrevSkin[b] = m;
            }
            if (bonesSame) return;
            if (++hcStamp == int.MaxValue) { hcStamp = 1; for (int i = 0; i < hnVStamp.Length; i++) hnVStamp[i] = 0; }
            foreach (int b in hcUsedBones)
            {
                var m = hcPrevSkin[b];
                hnSkin[b] = m;
                float sx = m.m00 * m.m00 + m.m10 * m.m10 + m.m20 * m.m20, sy = m.m01 * m.m01 + m.m11 * m.m11 + m.m21 * m.m21, sz = m.m02 * m.m02 + m.m12 * m.m12 + m.m22 * m.m22;
                hnBoneScale[b] = Mathf.Sqrt(Mathf.Max(sx, Mathf.Max(sy, sz)));
            }
            if (again)
            {
                if (hcCandN == 0) return;
                new HcReskinJob { n = hcCandN, cT = hnCT, tri = hnTri, vBind = hnVBind, vStart = hnVStart, vBone = hnVBone, vW = hnVW, skin = hnSkin, v = hnV, vStamp = hnVStamp, stamp = hcStamp,
                                  cA = hnCA, cB = hnCB, cC = hnCC, cN = hnCN, cCen = hnCCen, cRad = hnCRad, meta = hnMeta, cell = HcCell }.Run();
                HcBuildGrid();
                return;
            }
            hcPrepFrame = Time.frameCount;
            hcCandN = 0; hcGNX = hcGNY = hcGNZ = 0;
            var job = new HcPrepJob
            {
                vBind = hnVBind, vStart = hnVStart, vBone = hnVBone, vW = hnVW, tri = hnTri,
                clC = hnClC, clR = hnClR, clBoneStart = hnClBoneStart, clBone = hnClBone, clBoneW = hnClBoneW, clDom = hnClDom, clTriStart = hnClTriStart, clTri = hnClTri,
                skin = hnSkin, boneScale = hnBoneScale, v = hnV, vStamp = hnVStamp, stamp = hcStamp,
                cA = hnCA, cB = hnCB, cC = hnCC, cN = hnCN, cCen = hnCCen, cRad = hnCRad, cT = hnCT, meta = hnMeta, cell = HcCell,
            };
            for (int k = 0; k < 2; k++)
            {
                Transform h = k == 0 ? lHand : rHand; var ls = h.lossyScale;
                Vector3 qc = h.TransformPoint(hcHandC[k]);
                float qr = hcHandR[k] * Mathf.Max(Mathf.Abs(ls.x), Mathf.Max(Mathf.Abs(ls.y), Mathf.Abs(ls.z))) + HcCell + 0.0005f + (reuse ? 0.08f : 0.05f);
                hcPrevQC[k] = qc;
                if (k == 0) { job.q0 = qc; job.r0 = qr; } else { job.q1 = qc; job.r1 = qr; }
            }
            job.Run();
            hcCandN = hnMeta[0];
            HcBuildGrid();
        }

        void HcBuildGrid()
        {
            hcGNX = hcGNY = hcGNZ = 0;
            if (hcCandN == 0) return;
            hcGX0 = hnMeta[1]; hcGY0 = hnMeta[2]; hcGZ0 = hnMeta[3];
            hcGNX = hnMeta[4] - hcGX0 + 1; hcGNY = hnMeta[5] - hcGY0 + 1; hcGNZ = hnMeta[6] - hcGZ0 + 1;
            int nc = hcGNX * hcGNY * hcGNZ;
            if (nc + 1 > hnGStart.Length) HcGridAlloc(Mathf.Max(nc + 1, hnGStart.Length * 2)); // 드물게(두 손이 멀리 떨어질 때)만 늘림
            new HcGridJob { n = hcCandN, cCen = hnCCen, cRad = hnCRad, gStart = hnGStart, gFill = hnGFill, gRad = hnGRad, gTri = hnGTri, cell = HcCell, x0 = hcGX0, y0 = hcGY0, z0 = hcGZ0, nx = hcGNX, ny = hcGNY, nz = hcGNZ }.Run();
        }

        static Vector3 HcClosest(Vector3 p, Vector3 a, Vector3 b, Vector3 c) => HcMath.Closest(p, a, b, c);

        /// <summary>손 점 중 몸 면(+여유) 안으로 가장 깊이 들어간 깊이(m)와 밀 방향(그 면 법선, 월드). PrepareHandClearBody 뒤에 부른다.
        /// set: 0 = 전체 확인(256점), 1 = 되풀이용 점(깊은 점 + 대표 점), 2 = 손 점 전부(진단). mats 개수만큼 손 자세를 한 번에 잰다(결과 hnOut[4i..4i+3])</summary>
        void HcPenBatch(int k, int set, int nMats, bool perPoint, float searchBest = -1f)
        {
            var pts = set != 1 ? (k == 0 ? hnHandAll0 : hnHandAll1) : (k == 0 ? hnAct0 : hnAct1);
            int np = set == 2 ? pts.Length : set == 0 ? Mathf.Min(HcFullCheck, pts.Length) : hcActN[k];
            if (perPoint) hcPerN[k] = np;
            new HcPenJob
            {
                mats = hnMats, nMats = nMats, pts = pts, nPts = np, margin = handClearMargin, cell = HcCell,
                x0 = hcGX0, y0 = hcGY0, z0 = hcGZ0, nx = hcGNX, ny = hcGNY, nz = hcGNZ,
                gStart = hnGStart, gTri = hnGTri, gRad = hnGRad, cA = hnCA, cB = hnCB, cC = hnCC, cN = hnCN, cCen = hnCCen, cRad = hnCRad, nb = hnNb,
                outv = hnOut, per = hnPer, wantPer = perPoint ? 1 : 0, search = searchBest >= 0f ? 1 : 0, bestIn = searchBest,
            }.Run();
        }

        float HandBodyPen(int k, int set, Transform hand, out Vector3 pushDir, bool perPoint = false)
        {
            pushDir = Vector3.zero;
            if (hcCandN == 0 || hcGNX == 0) return 0f;
            hnMats[0] = hand.localToWorldMatrix;
            HcPenBatch(k, set, 1, perPoint);
            pushDir = new Vector3(hnOut[1], hnOut[2], hnOut[3]);
            return hnOut[0];
        }

        /// <summary>되풀이용 점 = 대표 점 + 방금 손 점 전체로 잰 값(hnPer)에서 면(+여유)에 8mm 안으로 다가온 점(최대 48개, 깊은 것부터 대략)</summary>
        void HcBuildActive(int k, float worstAll)
        {
            var act = k == 0 ? hnAct0 : hnAct1; var s = hcHandS[k]; var all = hcHandF[k]; int na = hcPerN[k];
            int n = 0, cap = HcActiveDeep; // 깊은 점을 앞에(묶어 잴 때 일찍 그만두기 쉽게), 대표 점은 뒤에
            float th = Mathf.Max(-0.004f, worstAll - 0.006f);
            for (int pass = 0; pass < 2 && n < cap; pass++, th -= 0.004f)
                for (int i = 0; i < na && n < cap; i++)
                {
                    float d = hnPer[i];
                    if (pass == 0 ? d > th : (d > th && d <= th + 0.004f)) act[n++] = all[i];
                }
            for (int i = 0; i < s.Length; i++) act[n++] = s[i];
            hcActN[k] = n;
        }

        /// <summary>시험용: 지금 자세에서 이 보정이 보는 손 깊이(여유 0, m)와 준비 여부</summary>
        public string DebugHandClear()
        {
            if (!hcReady) return hcTried ? "손보정 준비 실패" : "손보정 아직";
            hcTrace = true;
            PrepareHandClearBody();
            float m0 = handClearMargin; handClearMargin = 0f;
            float a = HandBodyPen(0, 2, lHand, out _), b = HandBodyPen(1, 2, rHand, out _); // 진단은 손 점 전체로
            handClearMargin = m0;
            return $"손보정 본 깊이 왼 {a * 100f:0.0} 오른 {b * 100f:0.0}cm 민 양 {LastHandClearPush * 100f:0.0}cm 막힘 {(lateralBlocked[0] ? 1 : 0)}{(lateralBlocked[1] ? 1 : 0)} 반복 왼[{hcIter[0]}] 오른[{hcIter[1]}] 면 {hcTriCount}개 근처 {hcCandN}개 메시 {hcSmr.name}({hcSmr.sharedMesh.vertexCount})";
        }

        /// <summary>진단 기록용(ArmJitterProbe, 2026-12-28): 지금 자세의 두 손 깊이(여유 0, m, 손 점 전체). 준비 전이면 −1</summary>
        public void DebugHandPenNow(out float left, out float right)
        {
            left = right = -1f;
            if (!hcReady || lHand == null || rHand == null) return;
            PrepareHandClearBody(true);
            float m0 = handClearMargin; handClearMargin = 0f;
            left = HandBodyPen(0, 2, lHand, out _); right = HandBodyPen(1, 2, rHand, out _);
            handClearMargin = m0;
        }

        /// <summary>시험용(2026-12-28): 지킴이 뒤 두 번째 호출을 끄고 비교(꼭 필요한지 기록으로 보려고)</summary>
        public static bool HandClearSecondOff;

        /// <summary>마무리 맨 끝(주먹 쥐기 뒤)과 해부학 지킴이 뒤(AfterAnatomy): 허벅지·골반에 들어간 손을 면 밖에 둔다.
        /// 2차 보정: 먼저 팔꿈치 굽힘·폄(경첩 방향, 위팔 벌림 각은 그대로)으로 빼고, 경첩으로 안 되는 방향만 위팔을 돌린다
        /// (위팔부터 돌리면 뒤로 흔든 팔이 옆으로 벌어져 시험 "팔 벌어짐"이 1→4프레임, 최악 35.5°).</summary>
        void ClearHandsFromThighs()
        {
            LastHandClearPush = 0f;
            if (!handClear || HandClearOff || player == null) return;
            if (!hcReady) { if (hcTried) return; hcTried = true; BuildHandClear(); if (!hcReady) return; }
            // 이 프레임 몇 번째 호출인가(0 = 마무리 끝, 1 = 지킴이 뒤) — 호출마다 앞 프레임 보정을 따로 이어 받는다
            int slot = hcSlotFrame == Time.frameCount ? 1 : 0; hcSlotFrame = Time.frameCount;
            // 같은 프레임 두 번째(AfterAnatomy): 첫 호출이 두 손을 다 뺀 채 끝났고 그 뒤 몸 뼈·손이 그대로면 결과도 같다 → 건너뜀
            if (hcEndFrame == Time.frameCount && hcEndClear && HcSameSinceEnd())
            {
                hcEndFrame = -1;
                for (int k = 0; k < 2; k++) { hcKeepU[slot, k] = hcKeepL[slot, k] = Quaternion.identity; hcKeepFrame[slot, k] = Time.frameCount; } // 이 호출의 보정은 없음(0)
                return;
            }
            hcEndFrame = -1;
            PrepareHandClearBody(true);
            if (hcUps == null) { hcUps = new Transform[2]; hcLows = new Transform[2]; hcHands = new Transform[2]; }
            hcUps[0] = lUpperArm; hcUps[1] = rUpperArm; hcLows[0] = lLowerArm; hcLows[1] = rLowerArm; hcHands[0] = lHand; hcHands[1] = rHand;
            Transform[] ups = hcUps, lows = hcLows, hands = hcHands;
            lateralBlocked[0] = lateralBlocked[1] = false; hcEndClear = true;
            // 진단 글: 한 프레임의 두 호출(마무리 끝 ‖ 지킴이 뒤)을 함께 남긴다
            if (hcIterFrame != Time.frameCount) { hcIter[0].Clear(); hcIter[1].Clear(); hcIterFrame = Time.frameCount; }
            else if (hcTrace) { hcIter[0].Append("‖ "); hcIter[1].Append("‖ "); }
            if (hcCandN == 0) // 두 손 근처에 몸 면이 없음(이번 답 = 보정 없음, 앞 프레임 보정에서 부드럽게 빠진다)
            {
                for (int k = 0; k < 2; k++) if (ups[k] != null && lows[k] != null && hands[k] != null && hcHand[k] != null) HcKeepFromLastFrame(slot, k, ups[k], lows[k], hands[k], ups[k].localRotation, lows[k].localRotation);
                HcRecordEnd(); return;
            }
            for (int k = 0; k < 2; k++)
            {
                if (ups[k] == null || lows[k] == null || hands[k] == null || hcHand[k] == null) continue;
                hcEndClearK = true;
                Quaternion bu = ups[k].localRotation, bl = lows[k].localRotation;
                HcHandLoop(k, ups, lows, hands);
                HcKeepFromLastFrame(slot, k, ups[k], lows[k], hands[k], bu, bl);
                if (!hcEndClearK) hcEndClear = false;
            }
            HcRecordEnd();
        }

        // 2026-12-28 팔 떨림(사용자 "팔이 자꾸 덜덜 떨리는 현상 지우고"): 실행판 단계별 뼈 기록(ArmJitterProbe)에서 서 있는 주인공 오른팔이
        // 애니메이터 직후 0.01°/프레임인데 이 보정 뒤 20°로 뛰었다 — 같은 프레임 보정량이 9.6°와 17.8° 사이를 프레임마다 건너뜀(첫째 밤 서기 f54~f61).
        // 이 보정은 매 프레임 처음부터 다시 풀고(박혔을 때만 켜짐 · 「세 번 밀어도 안 줄면 멈춤」 · ArmSearch의 정해진 각 후보 고르기) 입력이 조금만 바뀌어도 다른 답으로 건너뛴다.
        // → 앞 프레임에 실제로 쓴 보정(위팔 · 아래팔, 부모 기준)에서 이번 답 쪽으로 HcKeepTime초 시간 상수로 옮긴 자세를 먼저 대 보고,
        //   손 점 전체로 잰 깊이가 이번 답보다 0.5mm 넘게 깊지 않으면 그것을 쓴다. 더 깊으면 이번 답을 그대로 쓴다(박힘 방지는 전과 같음).
        const float HcKeepTime = 0.12f;
        readonly Quaternion[,] hcKeepU = { { Quaternion.identity, Quaternion.identity }, { Quaternion.identity, Quaternion.identity } };
        readonly Quaternion[,] hcKeepL = { { Quaternion.identity, Quaternion.identity }, { Quaternion.identity, Quaternion.identity } };
        readonly int[,] hcKeepFrame = { { -9, -9 }, { -9, -9 } };
        int hcSlotFrame = -1;
        /// <summary>시험용: 이어 받기를 끄고 비교</summary>
        public static bool HandClearKeepOff;
        /// <summary>시험 기록용: 이어 받은 자세를 쓴 횟수 / 깊어서 이번 답을 쓴 횟수</summary>
        public static long HcKeepUsed, HcKeepSnap;

        // 2026-12-29 전투 팔 떨림(1차 판 공격 13→25° · 구르기 21→30° · 막고치기 42→54°): 위 규칙은 이어 받은 자세가 0.5mm만 더 깊어도 이번 답으로
        // 건너뛰어, 빠른 전투 동작에서는 보정이 들어갈 때 · 빠질 때 한 프레임에 한꺼번에 바뀌었다(combat_1 손 겹침 걸린 프레임 보정분 떨림이 안 걸린 프레임의 5~13배).
        // → ① 깊어도 바로 건너뛰지 않고 앞 프레임 보정에서 이번 답 쪽으로 HcStepRate°/초(60fps 5°/프레임)까지만 옮긴 자세를 대 본다.
        //      그 자세 깊이가 이번 답 + HcStepPenTol(8mm) 안이면 그것을 쓴다(짧은 얕은 뚫음을 받아들이고 나눠 넣음). 아니면 남은 몫의 절반을 한 번 더, 그래도 깊으면 이번 답.
        //    ② 클립 위팔이 빠르게 돌 때(450→900°/초, 공격 · 구르기 · 막기의 p90 400~1000°/초. 걷기 p99 400~600, 서기 p99 7)는 이어 받는 시간 상수를
        //      0.12 → 0.05초로 줄여 빠른 동작에서 보정이 덜 늦게 따라오게 한다(서기 · 걷기는 거의 그대로).
        //  계산상(final1228/logs/combat_1, 손 겹침 걸린 프레임과 그 뒤 6프레임 보정분 변화를 300°/초로 제한, 손 깊이 되먹임은 빼고 계산):
        //    공격 오른 위팔 p95 25.9 → 약 10 · 구르기 왼 위팔 44.5 → 약 25 · 막고치기 왼 위팔 50.0 → 약 18(fix1229/sim/ratesim.py).
        const float HcStepRate = 300f, HcStepPenTol = 0.008f;
        const float HcKeepTimeFast = 0.05f, HcFastArmLo = 450f, HcFastArmHi = 900f;
        /// <summary>시험용: ①② 나눠 넣기를 끄고 12-28 규칙(깊으면 바로 이번 답)으로 비교</summary>
        public static bool HandClearStepOff;
        /// <summary>시험 기록용: 나눠 넣은 자세를 쓴 횟수</summary>
        public static long HcKeepStep;
        readonly Quaternion[,] hcPrevBu = { { Quaternion.identity, Quaternion.identity }, { Quaternion.identity, Quaternion.identity } };

        void HcKeepFromLastFrame(int slot, int k, Transform up, Transform low, Transform hand, Quaternion bu, Quaternion bl)
        {
            Quaternion su = up.localRotation, sl = low.localRotation;
            Quaternion dU = su * Quaternion.Inverse(bu), dL = sl * Quaternion.Inverse(bl);
            bool had = hcKeepFrame[slot, k] == Time.frameCount - 1;
            hcKeepFrame[slot, k] = Time.frameCount;
            Quaternion pU = hcKeepU[slot, k], pL = hcKeepL[slot, k];
            hcKeepU[slot, k] = dU; hcKeepL[slot, k] = dL;
            Quaternion prevBu = hcPrevBu[slot, k]; hcPrevBu[slot, k] = bu;
            if (!had || HandClearKeepOff || Time.deltaTime <= 0f) return;
            // 앞 프레임과 이번 답이 거의 같으면(0.05° 안) 할 일 없음
            if (Quaternion.Angle(pU, dU) < 0.05f && Quaternion.Angle(pL, dL) < 0.05f) return;
            float keepT = HcKeepTime;
            if (!HandClearStepOff) keepT = Mathf.Lerp(HcKeepTime, HcKeepTimeFast, Mathf.InverseLerp(HcFastArmLo, HcFastArmHi, Quaternion.Angle(prevBu, bu) / Time.deltaTime));
            float a = 1f - Mathf.Exp(-Time.deltaTime / keepT);
            Quaternion cU = Quaternion.Slerp(pU, dU, a), cL = Quaternion.Slerp(pL, dL, a);
            float solPen = HandBodyPen(k, 0, hand, out _, true);
            up.localRotation = cU * bu; low.localRotation = cL * bl;
            float pen = HandBodyPen(k, 0, hand, out _, true);
            if (pen <= Mathf.Max(solPen, 0.0005f) + 0.0005f)
            {
                hcKeepU[slot, k] = cU; hcKeepL[slot, k] = cL; HcKeepUsed++;
                hcEndClearK = pen <= 0.0005f;
                return;
            }
            // ① 이어 받은 자세가 더 깊음 → 한 프레임 최대 각까지만 이번 답 쪽으로
            float gap = Mathf.Max(Quaternion.Angle(pU, dU), Quaternion.Angle(pL, dL));
            float maxStep = HcStepRate * Time.deltaTime;
            if (!HandClearStepOff && gap > maxStep)
            {
                float t = Mathf.Max(a, maxStep / gap);
                for (int tr = 0; tr < 2 && t < 0.999f; tr++, t = (t + 1f) * 0.5f)
                {
                    Quaternion sU = Quaternion.Slerp(pU, dU, t), sL2 = Quaternion.Slerp(pL, dL, t);
                    up.localRotation = sU * bu; low.localRotation = sL2 * bl;
                    float p2 = HandBodyPen(k, 0, hand, out _, true);
                    if (p2 <= Mathf.Max(solPen, 0.0005f) + HcStepPenTol)
                    {
                        hcKeepU[slot, k] = sU; hcKeepL[slot, k] = sL2; HcKeepStep++;
                        hcEndClearK = p2 <= 0.0005f;
                        return;
                    }
                }
            }
            up.localRotation = su; low.localRotation = sl; HcKeepSnap++; // 이어 받은 자세가 더 깊음 → 이번 답
        }

        bool hcEndClearK, hcEndClear; int hcEndFrame = -1; readonly Matrix4x4[] hcEndHand = new Matrix4x4[2];
        void HcRecordEnd()
        {
            hcEndFrame = Time.frameCount; hcEndHand[0] = lHand.localToWorldMatrix; hcEndHand[1] = rHand.localToWorldMatrix;
            foreach (int b in hcUsedBones) hcEndSkin[b] = hcBones[b] != null ? hcBones[b].localToWorldMatrix : Matrix4x4.identity;
        }
        Matrix4x4[] hcEndSkin;
        bool HcSameSinceEnd()
        {
            if (!HcEq(lHand.localToWorldMatrix, hcEndHand[0]) || !HcEq(rHand.localToWorldMatrix, hcEndHand[1])) return false;
            foreach (int b in hcUsedBones) if (!HcEq(hcBones[b] != null ? hcBones[b].localToWorldMatrix : Matrix4x4.identity, hcEndSkin[b])) return false;
            return true;
        }
        static bool HcEq(Matrix4x4 a, Matrix4x4 b)
        {
            for (int e = 0; e < 16; e++) if (Mathf.Abs(a[e] - b[e]) > 1e-6f) return false;
            return true;
        }

        void HcHandLoop(int k, Transform[] ups, Transform[] lows, Transform[] hands)
        {
            {
                // 처음 확인은 손 점 전체로(닿지 않았으면 아무것도 안 바꿈 — 전과 같음)
                float all0 = HandBodyPen(k, 0, hands[k], out _, true);
                if (hcTrace) hcIter[k].Append("전체 ").Append(all0 * 100f).Append(' ');
                if (all0 <= 0.0005f) return;
                hcEndClearK = false;
                HcBuildActive(k, all0);
                for (int pass = 0; pass < 2; pass++)
                {
                    float lastAct = PushHandOut(k, ups[k], lows[k], hands[k]);
                    // 끝 확인도 손 점 전체로. 되풀이용 점으로는 다 빠졌는데 전체로는 남았으면(못 본 점) 그 점을 넣어 되풀이 밀기를 한 번 더
                    float rest = HandBodyPen(k, 0, hands[k], out _, true);
                    if (hcTrace) hcIter[k].Append("| 전체 ").Append(rest * 100f).Append(' ');
                    if (rest <= 0.0005f) { hcEndClearK = true; break; }
                    HcBuildActive(k, rest);
                    if (pass == 0 && lastAct <= 0.0005f) continue;
                    // 2026-12-27: 여러 자세 찾기는 실제로 면 안에 1mm 넘게 들어갔을 때만(여유 4mm 안쪽에 닿은 정도는 되풀이 밀기로 충분 — 시험 기준 1cm)
                    if (rest > handClearMargin + 0.001f)
                    {
                        ArmSearch(ups[k], lows[k], hands[k], k);
                        // 다 빠졌는지 손 점 전체로 확인(다 빠졌으면 같은 프레임 두 번째 호출을 건너뛸 수 있다)
                        float after = HandBodyPen(k, 0, hands[k], out _);
                        if (hcTrace) hcIter[k].Append("| 전체 ").Append(after * 100f).Append(' ');
                        if (after <= 0.0005f) hcEndClearK = true;
                    }
                    break;
                }
            }
        }

        /// <summary>되풀이 밀기(최대 12번): 팔꿈치 경첩 → 위팔 돌림. 되풀이용 점으로 잰다</summary>
        float PushHandOut(int k, Transform up, Transform low, Transform hand)
        {
            bool elbowFailed = false; float lastPen = 0f;
            float pen1 = float.MaxValue, pen2 = float.MaxValue, pen3 = float.MaxValue; // 앞 세 번의 깊이
            for (int it = 0; it < 12; it++)
            {
                float pen = HandBodyPen(k, 1, hand, out Vector3 dir); lastPen = pen;
                if (hcTrace) hcIter[k].Append(pen * 100f).Append('(').Append(dir.x).Append(',').Append(dir.y).Append(',').Append(dir.z).Append(')');
                if (pen <= 0.0005f) break;
                // 2026-12-27: 세 번 밀어도 0.5mm도 안 줄면 그만(앉은 채 여유 4mm 언저리에 붙은 손이 12번 + ArmSearch를 매 프레임 헛돌았다)
                if (pen > pen3 - 0.0005f) { if (hcTrace) hcIter[k].Append("멈춤 "); break; }
                pen3 = pen2; pen2 = pen1; pen1 = pen;
                LastHandClearPush = Mathf.Max(LastHandClearPush, pen);
                float step = Mathf.Min(pen + 0.001f, handClearMaxStep);
                Vector3 sh = up.position, el = low.position, hp = hand.position;
                Vector3 ua = el - sh, fa = hp - el;
                // ① 팔꿈치 경첩: 위팔·아래팔이 이루는 면의 법선이 경첩 축. 거의 곧으면(4° 안) 굽히는 쪽만(몸 앞쪽으로)
                Vector3 hinge = Vector3.Cross(ua, fa);
                float bend = Vector3.Angle(ua, fa);
                if (hinge.sqrMagnitude < 1e-8f || bend < 4f) hinge = Vector3.Cross(ua, mover.forward);
                if (hinge.sqrMagnitude > 1e-8f && fa.sqrMagnitude > 1e-4f)
                {
                    hinge.Normalize();
                    Vector3 t = Vector3.Cross(hinge, fa).normalized;   // +각: 더 굽힘 쪽으로 손이 움직이는 방향
                    float c = Vector3.Dot(dir, t);
                    if (Mathf.Abs(c) > 0.35f)
                    {
                        float ang = Mathf.Min(step / Mathf.Abs(c) / fa.magnitude * Mathf.Rad2Deg, 25f) * Mathf.Sign(c);
                        if (bend + ang < 2f) ang = 2f - bend;        // 반대로 꺾이게(과신전) 펴지 않음
                        if (bend + ang > 150f) ang = 150f - bend;
                        if (Mathf.Abs(ang) > 0.05f && !elbowFailed)
                        {
                            Quaternion keep = low.rotation;
                            low.rotation = Quaternion.AngleAxis(ang, hinge) * keep;
                            // 굽혀도 손이 허벅지 면을 따라 미끄러질 뿐 깊이가 줄지 않으면(F340·F739: 민 양 1.9cm인데 남은 깊이 1.6cm) 되돌리고 위팔로
                            float after = HandBodyPen(k, 1, hand, out _);
                            if (after < pen - step * 0.3f) { if (hcTrace) hcIter[k].Append("E "); continue; }
                            if (hcTrace) hcIter[k].Append("e");
                            low.rotation = keep; elbowFailed = true;
                        }
                    }
                }
                // ② 위팔 돌림(경첩으로 못 빼는 방향)
                Vector3 v = hp - sh;
                if (v.sqrMagnitude < 1e-4f) break;
                Vector3 side = Vector3.ProjectOnPlane(dir, v.normalized);
                // 옆으로 벌리는 쪽이 팔 상한에 막혔으면 앞뒤로만(팔 벌어짐 F950: 이 밀기가 상한 29°로 맞춘 팔을 38.9°로 벌렸다)
                if (lateralBlocked[k] && mover != null) side = Vector3.ProjectOnPlane(side, mover.right);
                if (side.sqrMagnitude < 0.04f) break;
                side.Normalize();
                float push = step / Mathf.Max(0.2f, Vector3.Dot(side, dir));
                Vector3 v2 = v + side * Mathf.Min(push, handClearMaxStep);
                up.rotation = Quaternion.FromToRotation(v, v2) * up.rotation; if (hcTrace) hcIter[k].Append("U ");
                if (!lateralBlocked[k] && armClampNow > 0f && hips != null && chest != null && mover != null)
                {
                    Vector3 down = (hips.position - chest.position).normalized;
                    Vector3 full = low.position - up.position, fr = Vector3.ProjectOnPlane(full, mover.forward);
                    // 숨은 자세의 팔 붙이기(hiddenArmSpread 9~12°)가 아니라 일반 상한(서서 26°·웅크려 34°, +3°)까지는 옆으로 빼도 된다 — 손이 허벅지에 박히는 것보다 낫다
                    float cap = Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch) + 3f;
                    if (fr.sqrMagnitude >= full.sqrMagnitude * 0.10f && Vector3.Angle(fr, down) > cap)
                    {
                        ClampArmExact(up, low, mover.forward.normalized, down, cap, 1f, 0.10f, 0.25f);
                        lateralBlocked[k] = true;
                    }
                }
            }
            return lastPen;
        }

        /// <summary>
        /// 한 법선으로 밀어도 안 빠질 때(손이 허벅지와 도포 자락처럼 마주 보는 두 면 사이에 끼어 미는 방향이 반복마다 뒤집힘 — 걷다 웅크림 F189·F190,
        /// 달리다 급정지 F460): 위팔 앞뒤 흔들기·옆 벌리기(일반 상한 안)·팔꿈치 굽힘을 몇 가지 각으로 해 보고 가장 덜 들어가는 자세를 고른다(최대 3번).
        /// 2026-12-27: 한 판의 후보 자세(최대 35개)를 손 행렬로 모아 한 번에 잰다(고르는 순서·기준은 전과 같음).
        /// </summary>
        void ArmSearch(Transform up, Transform low, Transform hand, int k)
        {
            if (mover == null || hips == null || chest == null) return;
            float cur = HandBodyPen(k, 1, hand, out _);
            float cap = Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch) + 3f;
            float[] angs = HcSearchAngs;
            for (int round = 0; round < 3 && cur > 0.0005f; round++)
            {
                Quaternion u0 = up.rotation, l0 = low.rotation;
                Vector3 sh = up.position, el = low.position;
                Vector3 hinge = Vector3.Cross(el - sh, hand.position - el);
                if (hinge.sqrMagnitude < 1e-8f) hinge = Vector3.Cross(el - sh, mover.forward);
                hinge.Normalize();
                Vector3 side = (k == 0 ? -1f : 1f) * mover.right; // 바깥쪽
                Vector3 sideAxis = Vector3.Cross(side, el - sh).normalized;
                int nm = 0;
                for (int opt = 0; opt < 4; opt++)
                    foreach (float a0 in angs)
                        for (int sg = -1; sg <= 1; sg += 2)
                        {
                            if (opt == 2 && sg < 0) continue; // 옆으로는 바깥쪽만
                            float a = a0 * sg;
                            HcApplyOpt(up, low, u0, l0, opt, a, hinge, sideAxis);
                            if (opt == 1)
                            {
                                float bend = Vector3.Angle(low.position - up.position, hand.position - low.position);
                                if (bend < 2f || bend > 150f) continue;
                            }
                            Vector3 down = (hips.position - chest.position).normalized;
                            Vector3 full = low.position - up.position, fr = Vector3.ProjectOnPlane(full, mover.forward);
                            if (fr.sqrMagnitude >= full.sqrMagnitude * 0.10f && Vector3.Angle(fr, down) > cap && Vector3.Angle(fr, down) > DbgAbdOne(u0, l0, up, low, down) + 0.01f) continue; // 상한을 새로 넘기지 않음
                            if (nm < HcMaxMats) { hnMats[nm] = hand.localToWorldMatrix; hcSrOpt[nm] = opt; hcSrAng[nm] = a; nm++; }
                        }
                up.rotation = u0; low.rotation = l0;
                if (nm == 0) break;
                HcPenBatch(k, 1, nm, false, cur);
                float best = cur; int bestOpt = -1; float bestAng = 0f;
                for (int i = 0; i < nm; i++)
                {
                    float pen = hnOut[i * 4];
                    if (pen < best - 0.0005f || (pen < 0.0005f && best >= 0.0005f)) { best = pen; bestOpt = hcSrOpt[i]; bestAng = hcSrAng[i]; }
                }
                if (bestOpt < 0) break;
                HcApplyOpt(up, low, u0, l0, bestOpt, bestAng, hinge, sideAxis);
                if (hcTrace) hcIter[k].Append('S').Append(bestOpt).Append(':').Append(bestAng).Append(' ').Append(best * 100f).Append(' ');
                cur = best;
            }
        }

        void HcApplyOpt(Transform up, Transform low, Quaternion u0, Quaternion l0, int opt, float a, Vector3 hinge, Vector3 sideAxis)
        {
            up.rotation = u0; low.rotation = l0;
            if (opt == 0) up.rotation = Quaternion.AngleAxis(a, mover.right) * u0;          // 앞뒤 흔들기
            else if (opt == 1) low.rotation = Quaternion.AngleAxis(a, hinge) * l0;          // 팔꿈치 굽힘·폄
            else if (opt == 2) up.rotation = Quaternion.AngleAxis(a, sideAxis) * u0;        // 옆 벌리기
            else { up.rotation = Quaternion.AngleAxis(a, mover.right) * u0; low.rotation = Quaternion.AngleAxis(Mathf.Abs(a), hinge) * l0; } // 흔들며 굽힘
        }

        // 지금 자세(u0·l0)의 정면 벌림 각 — 원래 넘어 있던 상한은 더 넘기지만 않게
        float DbgAbdOne(Quaternion u0, Quaternion l0, Transform up, Transform low, Vector3 down)
        {
            Quaternion u1 = up.rotation, l1 = low.rotation;
            up.rotation = u0; low.rotation = l0;
            Vector3 full = low.position - up.position, fr = Vector3.ProjectOnPlane(full, mover.forward);
            float a = Vector3.Angle(fr, down);
            up.rotation = u1; low.rotation = l1;
            return a;
        }

        /// <summary>해부학 지킴이(AnatomyLimiter, 실행 순서 900)가 고친 뒤 한 번 더(지킴이가 다리·허리를 바로 세우며 손이 다시 들어갔다)</summary>
        public void AfterAnatomy() { if (player == null) { GuardFeetAfterAnatomy(); return; } { RepinAfterAnatomy(); dbgArmAnat = DbgAbd(); if (rLock != null && rLock.toe != null) dbgRToeAnat = rLock.toe.position; if (!HandClearSecondOff) ClearHandsFromThighs(); dbgArmEnd = DbgAbd(); } }

        // 2026-12-16 디딘 발끝 다시 붙잡기: 해부학 지킴이가 다 펴진 디딘 다리(원 그리며 걷기, 골반 0.96m)를 고치며 붙잡아 둔 발끝을 1.1cm 옮겼다
        // (진단: 마무리 뒤 고정점 그대로 → 지킴이 뒤 (−0.003, +0.011)m, 시험 "디딘 발 미끄러짐" 0.61). 지킴이 뒤에 발끝만 다시 고정점으로.
        void RepinAfterAnatomy()
        {
            if (lLock == null || rLock == null || mover == null) return;
            if (lLock.pinW > 0.001f && lLock.toe != null) PinToe(lLock);
            if (rLock.pinW > 0.001f && rLock.toe != null) PinToe(rLock); // 떼는 중(고정 풀림, 붙잡기 가중치 남음)도: F562 발을 떼는 첫 프레임에 마무리 단계 밀림 0.8cm가 남았다
        }

        // 시험용 진단(팔 벌어짐이 어디서 커지나): 시험과 같은 식(정면 평면에 투영한 위팔과 골반→가슴 아래 방향의 각, 정면 비율 0.25 미만은 0)
        string dbgArmFinish = "", dbgArmAnat = "", dbgArmEnd = "", dbgArmPre = "", dbgArmExact = "";
        string DbgAbd()
        {
            if (hips == null || chest == null || mover == null) return "";
            Vector3 down = (hips.position - chest.position).normalized, fwd = mover.forward;
            float A(Transform u, Transform l)
            {
                if (u == null || l == null) return 0f;
                Vector3 full = l.position - u.position, fr = Vector3.ProjectOnPlane(full, fwd);
                return fr.sqrMagnitude < full.sqrMagnitude * 0.25f ? 0f : Vector3.Angle(fr, down);
            }
            return $"{A(lUpperArm, lLowerArm):0.0}/{A(rUpperArm, rLowerArm):0.0}(기울 {Vector3.Angle(Vector3.ProjectOnPlane(down, fwd), down):0})";
        }
        void DbgArmAfterFinish() { dbgArmFinish = DbgAbd(); if (rLock != null && rLock.toe != null) dbgRToeFinish = rLock.toe.position; }
        public string DebugFootR()
        {
            string P(Vector3 v) => $"({v.x:0.000},{v.z:0.000},{v.y:0.000})";
            return $"[R 고정 {P(dbgRLockToe)} 붙잡은뒤 {P(dbgRToePin)} 짧음 {dbgRShort * 1000f:0.0}mm 마무리뒤 {P(dbgRToeFinish)} 지킴이뒤 {P(dbgRToeAnat)}]";
        }
        public string DebugArm => $"상한 {armClampNow + 3f:0.0} 정확전 {dbgArmPre} 정확뒤 {dbgArmExact} 크라우치 {crouch:0.00} 마무리뒤 {dbgArmFinish} 지킴이뒤 {dbgArmAnat} 손보정뒤 {dbgArmEnd} 손민양 {LastHandClearPush * 100f:0.0}cm";
    }

    static class HcMath
    {
        public static Vector3 Closest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 ab = b - a, ac = c - a, ap = p - a;
            float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
            if (d1 <= 0f && d2 <= 0f) return a;
            Vector3 bp = p - b; float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
            if (d3 >= 0f && d4 <= d3) return b;
            float vc = d1 * d4 - d3 * d2;
            if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
            Vector3 cp = p - c; float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
            if (d6 >= 0f && d5 <= d6) return c;
            float vb = d5 * d2 - d1 * d6;
            if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
            float va = d3 * d6 - d5 * d4;
            if (va <= 0f && (d4 - d3) >= 0f && (d5 - d6) >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
            float den = 1f / (va + vb + vc);
            return a + ab * (vb * den) + ac * (vc * den);
        }
        public static int Floor(float x) => (int)System.Math.Floor(x);
        /// <summary>꼭짓점 하나 실제 스키닝(모든 가중치, 합 1). 이번 준비에서 이미 구했으면(도장 번호) 그 값</summary>
        public static Vector3 Skin(int i, NativeArray<Vector3> vBind, NativeArray<int> vStart, NativeArray<int> vBone, NativeArray<float> vW, NativeArray<Matrix4x4> skin, NativeArray<Vector3> v, NativeArray<int> vStamp, int stamp)
        {
            if (vStamp[i] == stamp) return v[i];
            Vector3 p = vBind[i]; float rx = 0f, ry = 0f, rz = 0f; int e = vStart[i + 1];
            for (int j = vStart[i]; j < e; j++)
            {
                float w = vW[j]; Matrix4x4 m = skin[vBone[j]];
                rx += (m.m00 * p.x + m.m01 * p.y + m.m02 * p.z + m.m03) * w;
                ry += (m.m10 * p.x + m.m11 * p.y + m.m12 * p.z + m.m13) * w;
                rz += (m.m20 * p.x + m.m21 * p.y + m.m22 * p.z + m.m23) * w;
            }
            var r = new Vector3(rx, ry, rz); vStamp[i] = stamp; v[i] = r; return r;
        }
    }

    /// <summary>같은 프레임 두 번째 호출: 첫 호출에서 고른 손 근처 면만 다시 스키닝(해부학 지킴이가 다리·허리를 고친 뒤)</summary>
    [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
    struct HcReskinJob : IJob
    {
        public int n, stamp; public float cell;
        [ReadOnly] public NativeArray<int> cT, tri, vStart, vBone; [ReadOnly] public NativeArray<Vector3> vBind; [ReadOnly] public NativeArray<float> vW; [ReadOnly] public NativeArray<Matrix4x4> skin;
        public NativeArray<Vector3> v, cA, cB, cC, cN, cCen; public NativeArray<int> vStamp, meta; public NativeArray<float> cRad;
        public void Execute()
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            for (int i = 0; i < n; i++)
            {
                int t = cT[i];
                Vector3 a = HcMath.Skin(tri[t], vBind, vStart, vBone, vW, skin, v, vStamp, stamp), b = HcMath.Skin(tri[t + 1], vBind, vStart, vBone, vW, skin, v, vStamp, stamp), c = HcMath.Skin(tri[t + 2], vBind, vStart, vBone, vW, skin, v, vStamp, stamp);
                Vector3 cen = new Vector3((a.x + b.x + c.x) / 3f, (a.y + b.y + c.y) / 3f, (a.z + b.z + c.z) / 3f);
                float ra = (a - cen).sqrMagnitude, rb = (b - cen).sqrMagnitude, rc = (c - cen).sqrMagnitude;
                Vector3 nrm = Vector3.Cross(b - a, c - a); float nl = nrm.magnitude; nrm = nl > 1e-12f ? nrm / nl : Vector3.zero;
                cA[i] = a; cB[i] = b; cC[i] = c; cN[i] = nrm; cCen[i] = cen; cRad[i] = (float)System.Math.Sqrt(ra > rb ? (ra > rc ? ra : rc) : (rb > rc ? rb : rc));
                int gx = HcMath.Floor(cen.x / cell), gy = HcMath.Floor(cen.y / cell), gz = HcMath.Floor(cen.z / cell);
                if (gx < x0) x0 = gx; if (gx > x1) x1 = gx; if (gy < y0) y0 = gy; if (gy > y1) y1 = gy; if (gz < z0) z0 = gz; if (gz > z1) z1 = gz;
            }
            meta[0] = n; meta[1] = x0; meta[2] = y0; meta[3] = z0; meta[4] = x1; meta[5] = y1; meta[6] = z1;
        }
    }

    /// <summary>손 근처 몸 면 고르기 + 실제 스키닝(모든 가중치). 손에서 먼 면 덩어리는 경계구로 건너뛴다. meta: [0]=면 수, [1..3]=격자 최소 칸, [4..6]=최대 칸</summary>
    [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
    struct HcPrepJob : IJob
    {
        [ReadOnly] public NativeArray<Vector3> vBind; [ReadOnly] public NativeArray<int> vStart, vBone; [ReadOnly] public NativeArray<float> vW; [ReadOnly] public NativeArray<int> tri;
        [ReadOnly] public NativeArray<Vector3> clC; [ReadOnly] public NativeArray<float> clR; [ReadOnly] public NativeArray<int> clBoneStart, clBone, clTriStart, clTri, clDom; [ReadOnly] public NativeArray<float> clBoneW;
        [ReadOnly] public NativeArray<Matrix4x4> skin; [ReadOnly] public NativeArray<float> boneScale;
        public NativeArray<Vector3> v; public NativeArray<int> vStamp; public int stamp;
        public Vector3 q0, q1; public float r0, r1, cell;
        public NativeArray<Vector3> cA, cB, cC, cN, cCen; public NativeArray<float> cRad; public NativeArray<int> meta, cT;

        Vector3 Skin(int i) => HcMath.Skin(i, vBind, vStart, vBone, vW, skin, v, vStamp, stamp);
        public void Execute()
        {
            int n = 0;
            int x0 = int.MaxValue, y0 = int.MaxValue, z0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue, z1 = int.MinValue;
            int nCl = clC.Length;
            for (int ci = 0; ci < nCl; ci++)
            {
                Vector3 c0 = clC[ci]; int b0 = clBoneStart[ci], b1 = clBoneStart[ci + 1];
                if (b1 <= b0 || clDom[ci] < 0) continue;
                float smax = 0f;
                for (int j = b0; j < b1; j++) { float s = boneScale[clBone[j]]; if (s > smax) smax = s; }
                Matrix4x4 md = skin[clDom[ci]];
                float mx = md.m00 * c0.x + md.m01 * c0.y + md.m02 * c0.z + md.m03, my = md.m10 * c0.x + md.m11 * c0.y + md.m12 * c0.z + md.m13, mz = md.m20 * c0.x + md.m21 * c0.y + md.m22 * c0.z + md.m23;
                float sr = smax * clR[ci], sumX = 0f, maxX = 0f;
                for (int j = b0; j < b1; j++)
                {
                    int bi = clBone[j]; if (bi == clDom[ci]) continue;
                    Matrix4x4 m = skin[bi];
                    float dx = m.m00 * c0.x + m.m01 * c0.y + m.m02 * c0.z + m.m03 - mx, dy = m.m10 * c0.x + m.m11 * c0.y + m.m12 * c0.z + m.m13 - my, dz = m.m20 * c0.x + m.m21 * c0.y + m.m22 * c0.z + m.m23 - mz;
                    float X = (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz) + 2f * sr;
                    sumX += clBoneW[j] * X; if (X > maxX) maxX = X;
                }
                float R = sr + (sumX < maxX ? sumX : maxX);
                float ax = mx - q0.x, ay = my - q0.y, az = mz - q0.z, l0 = R + r0;
                float bx = mx - q1.x, by = my - q1.y, bz = mz - q1.z, l1 = R + r1;
                if (ax * ax + ay * ay + az * az > l0 * l0 && bx * bx + by * by + bz * bz > l1 * l1) continue;
                for (int q = clTriStart[ci], qe = clTriStart[ci + 1]; q < qe; q++)
                {
                    int t = clTri[q];
                    Vector3 a = Skin(tri[t]), b = Skin(tri[t + 1]), c = Skin(tri[t + 2]);
                    Vector3 cen = new Vector3((a.x + b.x + c.x) / 3f, (a.y + b.y + c.y) / 3f, (a.z + b.z + c.z) / 3f);
                    float ra = (a - cen).sqrMagnitude, rb = (b - cen).sqrMagnitude, rc = (c - cen).sqrMagnitude;
                    float rad = (float)System.Math.Sqrt(ra > rb ? (ra > rc ? ra : rc) : (rb > rc ? rb : rc));
                    float k0 = r0 + rad, k1 = r1 + rad;
                    if ((cen - q0).sqrMagnitude > k0 * k0 && (cen - q1).sqrMagnitude > k1 * k1) continue;
                    Vector3 nrm = Vector3.Cross(b - a, c - a); float nl = nrm.magnitude; nrm = nl > 1e-12f ? nrm / nl : Vector3.zero;
                    cA[n] = a; cB[n] = b; cC[n] = c; cN[n] = nrm; cCen[n] = cen; cRad[n] = rad; cT[n] = t; n++;
                    int gx = HcMath.Floor(cen.x / cell), gy = HcMath.Floor(cen.y / cell), gz = HcMath.Floor(cen.z / cell);
                    if (gx < x0) x0 = gx; if (gx > x1) x1 = gx; if (gy < y0) y0 = gy; if (gy > y1) y1 = gy; if (gz < z0) z0 = gz; if (gz > z1) z1 = gz;
                }
            }
            meta[0] = n; meta[1] = x0; meta[2] = y0; meta[3] = z0; meta[4] = x1; meta[5] = y1; meta[6] = z1;
        }
    }

    /// <summary>3cm 격자(무게중심 칸): 칸마다 면 수 → 시작 번호 → 채우기, 칸 안 면 반지름 최댓값</summary>
    [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
    struct HcGridJob : IJob
    {
        public int n, x0, y0, z0, nx, ny, nz; public float cell;
        [ReadOnly] public NativeArray<Vector3> cCen; [ReadOnly] public NativeArray<float> cRad;
        public NativeArray<int> gStart, gFill, gTri; public NativeArray<float> gRad;
        int CellOf(Vector3 c) => (HcMath.Floor(c.x / cell) - x0) + nx * ((HcMath.Floor(c.y / cell) - y0) + ny * (HcMath.Floor(c.z / cell) - z0));
        public void Execute()
        {
            int nc = nx * ny * nz;
            for (int i = 0; i <= nc; i++) { gStart[i] = 0; gRad[i] = 0f; }
            for (int i = 0; i < n; i++) { int ci = CellOf(cCen[i]); gStart[ci + 1]++; if (cRad[i] > gRad[ci]) gRad[ci] = cRad[i]; }
            for (int i = 0; i < nc; i++) { gStart[i + 1] += gStart[i]; gFill[i] = gStart[i]; }
            for (int i = 0; i < n; i++) { int ci = CellOf(cCen[i]); gTri[gFill[ci]] = i; gFill[ci]++; }
        }
    }

    /// <summary>손 자세(mats)마다 손 점 중 몸 면(+여유) 안으로 가장 깊이 들어간 깊이와 그 면 법선. 결과 outv[4i]=깊이, [4i+1..3]=법선.
    /// 손 점마다 가장 가까운 면(3cm 안, 이웃 3×3×3 칸)을 찾는 것은 전과 같고, 거리 하한(칸 상자·면 경계구)으로 볼 필요 없는 칸·면만 건너뛴다.
    /// wantPer면 첫 자세의 점마다 깊이를 per에 남긴다(면이 3cm 안에 없으면 -1)</summary>
    [BurstCompile(CompileSynchronously = true, DisableSafetyChecks = true)]
    struct HcPenJob : IJob
    {
        [ReadOnly] public NativeArray<Matrix4x4> mats; public int nMats;
        [ReadOnly] public NativeArray<Vector3> pts; public int nPts;
        public float margin, cell, bestIn; public int x0, y0, z0, nx, ny, nz, wantPer, search;
        [ReadOnly] public NativeArray<int> gStart, gTri, nb; [ReadOnly] public NativeArray<float> gRad, cRad;
        [ReadOnly] public NativeArray<Vector3> cA, cB, cC, cN, cCen;
        public NativeArray<float> outv, per;
        public void Execute()
        {
            // 가장 가까운 점이 모서리·꼭짓점이면 그 점을 나누는 면들이 거리가 같고, 어느 면 법선을 쓰느냐로 안팎이 갈린다
            // (시험은 먼저 찾은 면을 쓴다 — F337·F675: 면에서 1.8~2.5cm 떨어진 손 점을 1.0~2.3cm 안으로 봄, 보정은 다른 면을 골라 0).
            // → 거리가 0.5mm 안으로 같은 면들 중 가장 깊게 보는 면을 따른다(어느 면을 골라도 깨끗하게)
            const float tie = 0.0005f;
            int nnb = nb.Length;
            // search: ArmSearch 후보 자세들 — 고르는 쪽(ArmSearch)과 같은 순서·기준으로 「지금 최선보다 나아질 수 없음」이 정해지면 그 자세는 그만 잰다
            // (받아들이는 조건: 깊이 < max(최선 − 0.5mm, 0.5mm), 최선이 0.5mm 미만이면 받지 않음). 고르는 결과는 끝까지 잰 것과 같다
            float best = bestIn;
            for (int mi = 0; mi < nMats; mi++)
            {
                Matrix4x4 h2w = mats[mi]; float worst = 0f; Vector3 wDir = Vector3.zero;
                float T = float.MaxValue;
                if (search != 0)
                {
                    T = best >= 0.0005f ? (best - 0.0005f > 0.0005f ? best - 0.0005f : 0.0005f) : -1f;
                    if (T < 0f) { outv[mi * 4] = 1f; outv[mi * 4 + 1] = outv[mi * 4 + 2] = outv[mi * 4 + 3] = 0f; continue; }
                }
                for (int i = 0; i < nPts && worst < T; i++)
                {
                    Vector3 p = h2w.MultiplyPoint3x4(pts[i]);
                    int cx = HcMath.Floor(p.x / cell) - x0, cy = HcMath.Floor(p.y / cell) - y0, cz = HcMath.Floor(p.z / cell) - z0;
                    if (wantPer != 0 && mi == 0) per[i] = -1f;
                    if (cx < -1 || cy < -1 || cz < -1 || cx > nx || cy > ny || cz > nz) continue; // 이웃 칸까지 격자 밖: 면 없음
                    float bestD = float.MaxValue, bestDepth = float.MinValue; Vector3 bestN = Vector3.zero;
                    // 먼저 가까운 칸(자기 칸부터) 하나에서 무게중심이 가장 가까운 면으로 최단 거리를 잡아 둔다 → 나머지 면 대부분을 거리 하한으로 건너뜀
                    for (int q = 0; q < nnb; q += 3)
                    {
                        int gx = cx + nb[q], gy = cy + nb[q + 1], gz = cz + nb[q + 2];
                        if (gx < 0 || gy < 0 || gz < 0 || gx >= nx || gy >= ny || gz >= nz) continue;
                        int ci = gx + nx * (gy + ny * gz);
                        int s0 = gStart[ci], s1 = gStart[ci + 1]; if (s0 == s1) continue;
                        int seed = -1; float sd = float.MaxValue;
                        for (int s = s0; s < s1; s++) { Vector3 cc = cCen[gTri[s]]; float qx = p.x - cc.x, qy = p.y - cc.y, qz = p.z - cc.z, d2 = qx * qx + qy * qy + qz * qz; if (d2 < sd) { sd = d2; seed = gTri[s]; } }
                        Vector3 cp0 = HcMath.Closest(p, cA[seed], cB[seed], cC[seed]);
                        float dx0 = p.x - cp0.x, dy0 = p.y - cp0.y, dz0 = p.z - cp0.z;
                        bestD = (float)System.Math.Sqrt(dx0 * dx0 + dy0 * dy0 + dz0 * dz0); Vector3 n0 = cN[seed];
                        bestDepth = margin - (dx0 * n0.x + dy0 * n0.y + dz0 * n0.z); bestN = n0;
                        break;
                    }
                    if (bestD > 2f * cell) { bestD = float.MaxValue; bestDepth = float.MinValue; bestN = Vector3.zero; } // 너무 먼 씨앗은 버림(3cm 판정은 아래에서)
                    for (int q = 0; q < nnb; q += 3)
                    {
                        int gx = cx + nb[q], gy = cy + nb[q + 1], gz = cz + nb[q + 2];
                        if (gx < 0 || gy < 0 || gz < 0 || gx >= nx || gy >= ny || gz >= nz) continue;
                        int ci = gx + nx * (gy + ny * gz);
                        int s0 = gStart[ci], s1 = gStart[ci + 1]; if (s0 == s1) continue;
                        // 쓸모 있는 면은 거리 ≤ min(지금까지 최단, 3cm) + 0.5mm 뿐(3cm 넘으면 이 점은 안 셈) → 칸 상자까지 거리 − 칸 안 면 반지름이 그보다 크면 건너뜀
                        float lim = (bestD < cell ? bestD : cell) + tie;
                        float bx0 = (gx + x0) * cell, by0 = (gy + y0) * cell, bz0 = (gz + z0) * cell;
                        float ex = p.x < bx0 ? bx0 - p.x : p.x > bx0 + cell ? p.x - bx0 - cell : 0f;
                        float ey = p.y < by0 ? by0 - p.y : p.y > by0 + cell ? p.y - by0 - cell : 0f;
                        float ez = p.z < bz0 ? bz0 - p.z : p.z > bz0 + cell ? p.z - bz0 - cell : 0f;
                        float rl = lim + gRad[ci];
                        if (ex * ex + ey * ey + ez * ez > rl * rl) continue;
                        for (int s = s0; s < s1; s++)
                        {
                            int ti = gTri[s];
                            lim = (bestD < cell ? bestD : cell) + tie;
                            Vector3 cc = cCen[ti]; float rr = cRad[ti] + lim;
                            float qx = p.x - cc.x, qy = p.y - cc.y, qz = p.z - cc.z;
                            if (qx * qx + qy * qy + qz * qz > rr * rr) continue; // 면 전체가 lim보다 멀다
                            Vector3 cp = HcMath.Closest(p, cA[ti], cB[ti], cC[ti]);
                            float dx = p.x - cp.x, dy = p.y - cp.y, dz = p.z - cp.z;
                            float d = (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
                            if (d > bestD + tie) continue;
                            Vector3 n = cN[ti];
                            float depth = margin - (dx * n.x + dy * n.y + dz * n.z); // +: 면(+여유) 안쪽
                            if (d < bestD - tie) { bestD = d; bestDepth = depth; bestN = n; }
                            else { if (d < bestD) bestD = d; if (depth > bestDepth) { bestDepth = depth; bestN = n; } }
                        }
                    }
                    if (bestD > cell) continue; // 면 3cm 안만(시험과 같음)
                    if (wantPer != 0 && mi == 0) per[i] = bestDepth;
                    if (bestDepth > worst) { worst = bestDepth; wDir = bestN; }
                }
                outv[mi * 4] = worst; outv[mi * 4 + 1] = wDir.x; outv[mi * 4 + 2] = wDir.y; outv[mi * 4 + 3] = wDir.z;
                if (search != 0 && worst < T) best = worst;
            }
        }
    }
}
