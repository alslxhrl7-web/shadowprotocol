using System.Collections.Generic;
using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 손이 허벅지·골반(도포 자락 포함)을 파고들지 않게(2026-12-16, 사용자 "주인공 판정이 거의가 아니라 완전 깨끗하다가 나와야지").
    /// 사람처럼 조작 19단계에 남은 "손이 몸 파고듦" 18~24프레임(최악 3cm)은 손등이 같은 쪽 허벅지 면(LeftUpLeg·RightUpLeg)·골반 면(Hips)에 들어간 것이었다.
    /// 1차(허벅지 둘레 최대 반지름 원통)는 도포 자락이 넓은 쪽 반지름으로 다른 쪽까지 부풀려, 닿지 않은 손도 밀어 팔 벌어짐이 1→109프레임으로 늘었다.
    /// 2차: 시험(ShadowProtocolHumanProbe.HandPenetration)과 같은 방식 — 실제 면과 그 면의 법선으로 깊이를 잰다.
    ///  시작 때 한 번: 세 꼭짓점이 모두 같은 뼈(왼·오른 허벅지, 골반)에 주로 실린 삼각형을 그 뼈 공간 좌표로 기억하고 3cm 격자에 넣는다.
    ///                손 꼭짓점(손 뼈 가중치 0.9 넘음 — 시험과 같은 기준)은 손 뼈 공간 좌표로 기억한다.
    ///  매 프레임(마무리 맨 끝): 손 점을 각 뼈 공간으로 옮겨 가장 가까운 면을 찾고, 면 안쪽 깊이 + handClearMargin만큼 위팔을 어깨 기준으로 돌려 면 법선 쪽으로 민다.
    ///  닿지 않은 프레임은 아무것도 바꾸지 않는다(깊이가 0에서 연속으로 커지므로 튀지 않음).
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
        // 3차(2026-12-16): 몸 면을 시험(HandPenetration, BakeMesh)과 같은 실제 스키닝 위치로 본다.
        // 2차는 한 뼈에 주로 실린 삼각형만 뼈와 함께 굳은 것으로 봐서, 골반·허벅지 사이처럼 가중치가 나뉜 면을 놓쳤다
        // (시험 1.0~1.7cm인 프레임에 보정이 본 깊이 0 — F188·F237·F435).
        SkinnedMeshRenderer hcSmr;
        Transform[] hcBones; Matrix4x4[] hcBind; Matrix4x4[] hcSkin;
        int[] hcVStart, hcVBone; float[] hcVW; Vector3[] hcVBind; // 몸 꼭짓점(팔·손 아닌 하체 쪽)마다 모든 영향 뼈·가중치(무거운 순)·바인드 좌표
        int hcLimitSeen = -1;
        int[] hcTri;                                     // 몸 삼각형(세 꼭짓점 모두 몸) — hcV 번호
        int[] hcUsedBones;
        Vector3[] hcV; bool[] hcVDone;
        Vector3[][] hcHand; // [0] 왼손, [1] 오른손: 손 뼈 공간 좌표
        bool hcReady, hcTried;
        public float LastHandClearPush { get; private set; }
        // 이번 프레임 손 근처 삼각형 격자(월드)
        readonly Dictionary<long, List<int>> hcGrid = new Dictionary<long, List<int>>();
        readonly Stack<List<int>> hcPool = new Stack<List<int>>();
        int hcCandN;
        readonly bool[] lateralBlocked = new bool[2];
        readonly System.Text.StringBuilder[] hcIter = { new System.Text.StringBuilder(), new System.Text.StringBuilder() };

        static long HcKey(int x, int y, int z) => ((long)(x + 4096) << 26) | ((long)(y + 4096) << 13) | (long)(z + 4096);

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
            // 화질 "Ultra"는 꼭짓점당 뼈 개수 제한이 없어(QualitySettings.skinWeights 255) 시험의 BakeMesh가 4개 넘는 가중치까지 쓴다 → 모든 가중치를 읽는다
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
                for (int j = 0; j < bpv[i]; j++) { var bw1 = allW[wStart[i] + j]; vb.Add(bw1.boneIndex); vw.Add(bw1.weight); }
            }
            var tl = new List<int>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = map[tris[t]], b2 = map[tris[t + 1]], c = map[tris[t + 2]];
                if (a >= 0 && b2 >= 0 && c >= 0) { tl.Add(a); tl.Add(b2); tl.Add(c); }
            }
            if (tl.Count == 0) return;
            hcSmr = smr; hcBones = bones; hcBind = bp; hcSkin = new Matrix4x4[bones.Length];
            vs.Add(vb.Count); hcVStart = vs.ToArray();
            hcVBone = vb.ToArray(); hcVW = vw.ToArray(); hcVBind = vp.ToArray(); hcTri = tl.ToArray();
            hcV = new Vector3[hcVBind.Length]; hcVDone = new bool[hcVBind.Length];
            var used = new HashSet<int>(); foreach (int b in hcVBone) if (b >= 0 && b < bones.Length) used.Add(b);
            hcUsedBones = new List<int>(used).ToArray();

            hcHand = new Vector3[2][];
            Transform[] hands = { lh, rh };
            for (int k = 0; k < 2; k++)
            {
                int hi = System.Array.IndexOf(bones, hands[k]); if (hi < 0) return;
                var list = new List<Vector3>();
                for (int i = 0; i < v.Length; i++) if (bw[i].boneIndex0 == hi && bw[i].weight0 > 0.9f) list.Add(bp[hi].MultiplyPoint3x4(v[i]));
                if (list.Count == 0) return;
                hcHand[k] = list.ToArray();
            }
            hcReady = true;
        }

        Vector3 HcSkinV(int i)
        {
            if (hcVDone[i]) return hcV[i];
            // 화질 설정의 꼭짓점당 뼈 개수만큼(무거운 순) 쓰고 합이 1이 되게 — 렌더러·BakeMesh와 같은 모양
            Vector3 p = hcVBind[i], r = Vector3.zero; int o = hcVStart[i], n = Mathf.Min(hcVStart[i + 1] - o, hcLimitSeen);
            float sum = 0f;
            for (int j = 0; j < n; j++) sum += hcVW[o + j];
            if (sum <= 1e-6f) sum = 1f;
            for (int j = 0; j < n; j++) { float w = hcVW[o + j] / sum; if (w <= 0f) continue; r += hcSkin[hcVBone[o + j]].MultiplyPoint3x4(p) * w; }
            hcVDone[i] = true; hcV[i] = r; return r;
        }

        /// <summary>이번 자세에서 두 손 근처(손 뼈 18cm 안)의 몸 삼각형을 실제 스키닝 위치로 구해 3cm 격자(무게중심)에 넣는다</summary>
        void PrepareHandClearBody()
        {
            foreach (var l in hcGrid.Values) { l.Clear(); hcPool.Push(l); }
            hcGrid.Clear(); hcCandN = 0;
            hcLimitSeen = 255; // 시험(BakeMesh)과 맞추기: 화질 제한과 상관없이 모든 가중치 — F264 북쪽 달리기에서 4개 제한 값으로는 시험이 본 면을 못 찾음
            foreach (int b in hcUsedBones) hcSkin[b] = hcBones[b] != null ? hcBones[b].localToWorldMatrix * hcBind[b] : Matrix4x4.identity;
            System.Array.Clear(hcVDone, 0, hcVDone.Length);
            Vector3 la = lHand.position, ra = rHand.position;
            const float R2 = 0.18f * 0.18f;
            for (int t = 0; t < hcTri.Length; t += 3)
            {
                // 첫 꼭짓점으로 거르기(삼각형은 몇 cm라 18cm면 넉넉)
                Vector3 a = HcSkinV(hcTri[t]);
                if ((a - la).sqrMagnitude > R2 && (a - ra).sqrMagnitude > R2) continue;
                Vector3 c = (a + HcSkinV(hcTri[t + 1]) + HcSkinV(hcTri[t + 2])) / 3f;
                long k = HcKey(Mathf.FloorToInt(c.x / HcCell), Mathf.FloorToInt(c.y / HcCell), Mathf.FloorToInt(c.z / HcCell));
                if (!hcGrid.TryGetValue(k, out var l)) { l = hcPool.Count > 0 ? hcPool.Pop() : new List<int>(); hcGrid[k] = l; }
                l.Add(t); hcCandN++;
            }
        }

        static Vector3 HcClosest(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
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

        /// <summary>손 점 중 몸 면(+여유) 안으로 가장 깊이 들어간 깊이(m)와 밀 방향(그 면 법선, 월드). PrepareHandClearBody 뒤에 부른다</summary>
        float HandBodyPen(Transform hand, Vector3[] pts, out Vector3 pushDir)
        {
            pushDir = Vector3.zero; float worst = 0f;
            if (hcCandN == 0) return 0f;
            Matrix4x4 h2w = hand.localToWorldMatrix;
            for (int i = 0; i < pts.Length; i++)
            {
                Vector3 p = h2w.MultiplyPoint3x4(pts[i]);
                int cx = Mathf.FloorToInt(p.x / HcCell), cy = Mathf.FloorToInt(p.y / HcCell), cz = Mathf.FloorToInt(p.z / HcCell);
                // 가장 가까운 점이 모서리·꼭짓점이면 그 점을 나누는 면들이 거리가 같고, 어느 면 법선을 쓰느냐로 안팎이 갈린다
                // (시험은 먼저 찾은 면을 쓴다 — F337·F675: 면에서 1.8~2.5cm 떨어진 손 점을 1.0~2.3cm 안으로 봄, 보정은 다른 면을 골라 0).
                // → 거리가 0.5mm 안으로 같은 면들 중 가장 깊게 보는 면을 따른다(어느 면을 골라도 깨끗하게)
                const float tie = 0.0005f;
                float bestD = float.MaxValue, bestDepth = float.MinValue; Vector3 bestN = Vector3.zero;
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    if (hcGrid.TryGetValue(HcKey(cx + dx, cy + dy, cz + dz), out var l))
                        foreach (int t in l)
                        {
                            Vector3 a = hcV[hcTri[t]], b = hcV[hcTri[t + 1]], c = hcV[hcTri[t + 2]];
                            Vector3 cp = HcClosest(p, a, b, c);
                            float d = (p - cp).magnitude;
                            if (d > bestD + tie) continue;
                            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                            float depth = handClearMargin - Vector3.Dot(p - cp, n); // +: 면(+여유) 안쪽
                            if (d < bestD - tie) { bestD = d; bestDepth = depth; bestN = n; }
                            else { if (d < bestD) bestD = d; if (depth > bestDepth) { bestDepth = depth; bestN = n; } }
                        }
                if (bestD > HcCell) continue; // 면 3cm 안만(시험과 같음)
                if (bestDepth > worst) { worst = bestDepth; pushDir = bestN; }
            }
            return worst;
        }

        /// <summary>시험용: 지금 자세에서 이 보정이 보는 손 깊이(여유 0, m)와 준비 여부</summary>
        public string DebugHandClear()
        {
            if (!hcReady) return hcTried ? "손보정 준비 실패" : "손보정 아직";
            PrepareHandClearBody();
            float m0 = handClearMargin; handClearMargin = 0f;
            float a = HandBodyPen(lHand, hcHand[0], out _), b = HandBodyPen(rHand, hcHand[1], out _);
            handClearMargin = m0;
            return $"손보정 본 깊이 왼 {a * 100f:0.0} 오른 {b * 100f:0.0}cm 민 양 {LastHandClearPush * 100f:0.0}cm 막힘 {(lateralBlocked[0] ? 1 : 0)}{(lateralBlocked[1] ? 1 : 0)} 반복 왼[{hcIter[0]}] 오른[{hcIter[1]}] 면 {hcTri.Length / 3}개 근처 {hcCandN}개 메시 {hcSmr.name}({hcSmr.sharedMesh.vertexCount})";
        }

        /// <summary>마무리 맨 끝(주먹 쥐기 뒤)과 해부학 지킴이 뒤(AfterAnatomy): 허벅지·골반에 들어간 손을 면 밖에 둔다.
        /// 2차 보정: 먼저 팔꿈치 굽힘·폄(경첩 방향, 위팔 벌림 각은 그대로)으로 빼고, 경첩으로 안 되는 방향만 위팔을 돌린다
        /// (위팔부터 돌리면 뒤로 흔든 팔이 옆으로 벌어져 시험 "팔 벌어짐"이 1→4프레임, 최악 35.5°).</summary>
        void ClearHandsFromThighs()
        {
            LastHandClearPush = 0f;
            if (!handClear || HandClearOff || player == null) return;
            if (!hcReady) { if (hcTried) return; hcTried = true; BuildHandClear(); if (!hcReady) return; }
            PrepareHandClearBody();
            Transform[] ups = { lUpperArm, rUpperArm }, lows = { lLowerArm, rLowerArm }, hands = { lHand, rHand };
            lateralBlocked[0] = lateralBlocked[1] = false; hcIter[0].Clear(); hcIter[1].Clear();
            for (int k = 0; k < 2; k++)
            {
                if (ups[k] == null || lows[k] == null || hands[k] == null || hcHand[k] == null) continue;
                bool elbowFailed = false;
                for (int it = 0; it < 12; it++)
                {
                    float pen = HandBodyPen(hands[k], hcHand[k], out Vector3 dir);
                    hcIter[k].Append($"{pen * 100f:0.0}({dir.x:0.0},{dir.y:0.0},{dir.z:0.0})");
                    if (pen <= 0.0005f) break;
                    LastHandClearPush = Mathf.Max(LastHandClearPush, pen);
                    float step = Mathf.Min(pen + 0.001f, handClearMaxStep);
                    Vector3 sh = ups[k].position, el = lows[k].position, hp = hands[k].position;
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
                                Quaternion keep = lows[k].rotation;
                                lows[k].rotation = Quaternion.AngleAxis(ang, hinge) * keep;
                                // 굽혀도 손이 허벅지 면을 따라 미끄러질 뿐 깊이가 줄지 않으면(F340·F739: 민 양 1.9cm인데 남은 깊이 1.6cm) 되돌리고 위팔로
                                float after = HandBodyPen(hands[k], hcHand[k], out _);
                                if (after < pen - step * 0.3f) { hcIter[k].Append("E "); continue; }
                                hcIter[k].Append("e");
                                lows[k].rotation = keep; elbowFailed = true;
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
                    ups[k].rotation = Quaternion.FromToRotation(v, v2) * ups[k].rotation; hcIter[k].Append("U ");
                    if (!lateralBlocked[k] && armClampNow > 0f && hips != null && chest != null && mover != null)
                    {
                        Vector3 down = (hips.position - chest.position).normalized;
                        Vector3 full = lows[k].position - ups[k].position, fr = Vector3.ProjectOnPlane(full, mover.forward);
                        // 숨은 자세의 팔 붙이기(hiddenArmSpread 9~12°)가 아니라 일반 상한(서서 26°·웅크려 34°, +3°)까지는 옆으로 빼도 된다 — 손이 허벅지에 박히는 것보다 낫다
                        float cap = Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch) + 3f;
                        if (fr.sqrMagnitude >= full.sqrMagnitude * 0.10f && Vector3.Angle(fr, down) > cap)
                        {
                            ClampArmExact(ups[k], lows[k], mover.forward.normalized, down, cap, 1f, 0.10f, 0.25f);
                            lateralBlocked[k] = true;
                        }
                    }
                }
                if (HandBodyPen(hands[k], hcHand[k], out _) > 0.0005f) ArmSearch(ups[k], lows[k], hands[k], hcHand[k], k);
            }
        }

        /// <summary>
        /// 한 법선으로 밀어도 안 빠질 때(손이 허벅지와 도포 자락처럼 마주 보는 두 면 사이에 끼어 미는 방향이 반복마다 뒤집힘 — 걷다 웅크림 F189·F190,
        /// 달리다 급정지 F460): 위팔 앞뒤 흔들기·옆 벌리기(일반 상한 안)·팔꿈치 굽힘을 몇 가지 각으로 해 보고 가장 덜 들어가는 자세를 고른다(최대 3번).
        /// </summary>
        void ArmSearch(Transform up, Transform low, Transform hand, Vector3[] pts, int k)
        {
            if (mover == null || hips == null || chest == null) return;
            float cur = HandBodyPen(hand, pts, out _);
            float cap = Mathf.Lerp(armSpreadMax, crouchArmSpreadMax, crouch) + 3f;
            float[] angs = { 4f, 8f, 14f, 22f, 30f };
            for (int round = 0; round < 3 && cur > 0.0005f; round++)
            {
                Quaternion u0 = up.rotation, l0 = low.rotation;
                Vector3 sh = up.position, el = low.position;
                Vector3 hinge = Vector3.Cross(el - sh, hand.position - el);
                if (hinge.sqrMagnitude < 1e-8f) hinge = Vector3.Cross(el - sh, mover.forward);
                hinge.Normalize();
                Vector3 side = (k == 0 ? -1f : 1f) * mover.right; // 바깥쪽
                float best = cur; int bestOpt = -1; float bestAng = 0f;
                for (int opt = 0; opt < 4; opt++)
                    foreach (float a0 in angs)
                        for (int sg = -1; sg <= 1; sg += 2)
                        {
                            if (opt == 2 && sg < 0) continue; // 옆으로는 바깥쪽만
                            float a = a0 * sg;
                            up.rotation = u0; low.rotation = l0;
                            if (opt == 0) up.rotation = Quaternion.AngleAxis(a, mover.right) * u0;          // 앞뒤 흔들기
                            else if (opt == 1) low.rotation = Quaternion.AngleAxis(a, hinge) * l0;          // 팔꿈치 굽힘·폄
                            else if (opt == 2) up.rotation = Quaternion.AngleAxis(a, Vector3.Cross(side, el - sh).normalized) * u0; // 옆 벌리기
                            else { up.rotation = Quaternion.AngleAxis(a, mover.right) * u0; low.rotation = Quaternion.AngleAxis(Mathf.Abs(a), hinge) * l0; } // 흔들며 굽힘
                            if (opt == 1)
                            {
                                float bend = Vector3.Angle(low.position - up.position, hand.position - low.position);
                                if (bend < 2f || bend > 150f) continue;
                            }
                            Vector3 down = (hips.position - chest.position).normalized;
                            Vector3 full = low.position - up.position, fr = Vector3.ProjectOnPlane(full, mover.forward);
                            if (fr.sqrMagnitude >= full.sqrMagnitude * 0.10f && Vector3.Angle(fr, down) > cap && Vector3.Angle(fr, down) > DbgAbdOne(u0, l0, up, low, down) + 0.01f) continue; // 상한을 새로 넘기지 않음
                            float pen = HandBodyPen(hand, pts, out _);
                            if (pen < best - 0.0005f || (pen < 0.0005f && best >= 0.0005f)) { best = pen; bestOpt = opt; bestAng = a; }
                        }
                up.rotation = u0; low.rotation = l0;
                if (bestOpt < 0) break;
                if (bestOpt == 0) up.rotation = Quaternion.AngleAxis(bestAng, mover.right) * u0;
                else if (bestOpt == 1) low.rotation = Quaternion.AngleAxis(bestAng, hinge) * l0;
                else if (bestOpt == 2) up.rotation = Quaternion.AngleAxis(bestAng, Vector3.Cross(side, el - sh).normalized) * u0;
                else { up.rotation = Quaternion.AngleAxis(bestAng, mover.right) * u0; low.rotation = Quaternion.AngleAxis(Mathf.Abs(bestAng), hinge) * l0; }
                hcIter[k].Append($"S{bestOpt}:{bestAng:0} {best * 100f:0.0} ");
                cur = best;
            }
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
        public void AfterAnatomy() { if (player == null) { GuardFeetAfterAnatomy(); return; } { RepinAfterAnatomy(); dbgArmAnat = DbgAbd(); if (rLock != null && rLock.toe != null) dbgRToeAnat = rLock.toe.position; ClearHandsFromThighs(); dbgArmEnd = DbgAbd(); } }

        // 2026-12-16 디딘 발끝 다시 붙잡기: 해부학 지킴이가 다 펴진 디딘 다리(원 그리며 걷기, 골반 0.96m)를 고치며 붙잡아 둔 발끝을 1.1cm 옮겼다
        // (진단: 마무리 뒤 고정점 그대로 → 지킴이 뒤 (−0.003, +0.011)m, 시험 "디딘 발 미끄러짐" 0.61). 지킴이 뒤에 발끝만 다시 고정점으로.
        void RepinAfterAnatomy()
        {
            if (lLock == null || rLock == null || mover == null) return;
            foreach (var f in new[] { lLock, rLock })
                if (f.pinW > 0.001f && f.toe != null) PinToe(f); // 떼는 중(고정 풀림, 붙잡기 가중치 남음)도: F562 발을 떼는 첫 프레임에 마무리 단계 밀림 0.8cm가 남았다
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
}
