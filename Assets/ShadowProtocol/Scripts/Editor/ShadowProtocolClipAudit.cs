using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 통과 점검(2026-12-17 사용자 "통과버그도 고쳐놔"): 플레이 시험이 도는 동안 편집기 틱마다 세 가지를 잰다. 시험이 끝나면 보고서에 붙는다.
    ///  1) 몸 · 벽: 주인공 · 서 있는 경비 몸통 캡슐(바닥 위 15cm부터)이 벽 · 상자 같은 고정 콜라이더와 겹침
    ///  2) 카메라: 3인칭 카메라 자리가 벽 속(반지름 5cm), 또는 주인공 머리 ↔ 카메라 사이에 벽
    ///  3) 칼: 꺼낸 칼날이 주인공 자기 몸(손 · 팔뚝 제외) 표면 안으로 들어감(2cm 넘게)
    /// 빼는 것: 트리거, 사람(주인공 · 경비) 콜라이더, 물리로 움직이는 물건, 넘기(파쿠르) · 암살 연출 중, 쓰러진 경비, 사진기 스크립트가 꺼진 동안(시험 사진).
    /// </summary>
    public static class ShadowProtocolClipAudit
    {
        class Spot { public int frames; public Vector3 first; public float depth; public string note; }
        static string curNote = "";
        static readonly Dictionary<string, Spot> body = new Dictionary<string, Spot>(), cam = new Dictionary<string, Spot>(), knife = new Dictionary<string, Spot>();
        static int ticks, knifeTicks, lastFrame = -1;
        static bool on;
        static readonly Collider[] buf = new Collider[32];

        public static void Start() { body.Clear(); cam.Clear(); knife.Clear(); ticks = knifeTicks = 0; bodyVerts = null; if (!on) { EditorApplication.update += Tick; on = true; } }

        public static string Flush()
        {
            if (on) { EditorApplication.update -= Tick; on = false; }
            var sb = new StringBuilder($"[통과 점검] 잰 틱 {ticks}, 칼 잰 틱 {knifeTicks}\n");
            void Part(string title, Dictionary<string, Spot> d)
            {
                int total = 0; foreach (var s in d.Values) total += s.frames;
                sb.Append($"  {title}: {total}틱{(total == 0 ? " (없음)" : "")}\n");
                var list = new List<KeyValuePair<string, Spot>>(d); list.Sort((a, b) => b.Value.frames.CompareTo(a.Value.frames));
                for (int i = 0; i < list.Count && i < 8; i++)
                    sb.Append($"    - {list[i].Key}: {list[i].Value.frames}틱, 처음 자리 ({list[i].Value.first.x:0.0}, {list[i].Value.first.y:0.0}, {list[i].Value.first.z:0.0}), 최대 {list[i].Value.depth * 100f:0.0}cm{(string.IsNullOrEmpty(list[i].Value.note) ? "" : "\n        그때: " + list[i].Value.note)}\n");
            }
            Part("몸이 벽 · 물건 안", body);
            Part("카메라가 벽 속 · 벽 뒤", cam);
            Part("칼이 자기 몸 뚫음", knife);
            return sb.ToString();
        }

        static void Add(Dictionary<string, Spot> d, string key, Vector3 p, float depth)
        {
            if (!d.TryGetValue(key, out var s)) d[key] = s = new Spot { first = p, note = curNote };
            s.frames++; if (depth > s.depth) s.depth = depth;
        }

        static bool IsCharacter(Collider c) => c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null;
        static bool Ignore(Collider c) => c == null || c.isTrigger || IsCharacter(c) || (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic);
        /// <summary>카메라가 일부러 지나가며 투명하게 하는 물건(CameraFadeable.cameraPassThrough) — 카메라 점검에서 뺀다(가리지 않음)</summary>
        static bool CamIgnore(Collider c) { if (Ignore(c)) return true; var f = c.GetComponentInParent<CameraFadeable>(); return f != null && f.cameraPassThrough; }

        static string Name(Collider c)
        {
            var t = c.transform; string n = t.name;
            if (t.parent != null) n = t.parent.name + "/" + n;
            return n;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            if (Time.frameCount == lastFrame) return; // 한 프레임씩 넘기는 시험(일시정지 + Step)에서도 프레임마다 한 번
            lastFrame = Time.frameCount;
            if (StoryDirector.IntroPlaying) return; // 시작 얼굴 비추기 연출 카메라
            var gm = GameManager.Instance;
            if (gm == null || gm.Flow != GameManager.FlowState.Playing) return;
            var pl = Object.FindAnyObjectByType<PlayerController>();
            if (pl == null) return;
            var tpc = Object.FindAnyObjectByType<ThirdPersonCamera>();
            if (tpc == null || !tpc.enabled) return; // 시험 사진 · 결말 연출 중
            ticks++;
            var pk = pl.GetComponent<ParkourController>();
            var tools = pl.GetComponent<PlayerTools>();
            bool busy = (pk != null && pk.Busy) || (tools != null && tools.InTakedown);

            // 1) 몸 · 벽
            if (!busy) Capsule("주인공", pl.transform.position, 0.3f, 1.7f);
            foreach (var g in GuardAI.All)
            {
                if (g == null || !g.isActiveAndEnabled || g.IsKnockedOut) continue;
                var ag = g.GetComponent<UnityEngine.AI.NavMeshAgent>();
                Capsule("경비 " + g.name, g.transform.position, ag != null ? ag.radius : 0.3f, ag != null ? ag.height : 1.8f);
            }

            // 2) 카메라
            var c = Camera.main;
            if (c != null)
            {
                Vector3 cp = c.transform.position;
                int n = Physics.OverlapSphereNonAlloc(cp, 0.05f, buf, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++) if (!CamIgnore(buf[i])) { Add(cam, "벽 속: " + Name(buf[i]) + ((tpc.collisionMask.value & (1 << buf[i].gameObject.layer)) == 0 ? " [카메라 충돌 마스크 밖 레이어 " + LayerMask.LayerToName(buf[i].gameObject.layer) + "]" : ""), cp, 0.05f); break; }
                Vector3 head = tpc.PivotPoint; // 카메라가 실제로 시야를 재는 피벗(들어 올림 · 천장 낮춤 반영)
                if (FirstBlock(head, cp, out RaycastHit h) && (cp - h.point).magnitude > 0.08f)
                {
                    curNote = $"주인공 {pl.transform.position:F1}, 피벗 {head:F1}, 맞은 점 {h.point:F1}, 카메라 상태 {tpc.DebugState}";
                    Add(cam, "주인공과 사이에 벽: " + Name(h.collider), cp, (cp - h.point).magnitude);
                    curNote = "";
                }
            }

            // 3) 칼 (5틱마다: 몸 메시를 굽는 일이 무겁다)
            var sp = pl.GetComponentInChildren<StabProps>();
            if (sp != null && sp.Shown && !busy && ticks % 5 == 0 && sp.KnifePose(out Vector3 tip, out _, out Vector3 grip)) KnifeCheck(pl, tip, grip);
        }

        static readonly RaycastHit[] rayBuf = new RaycastHit[16];
        static bool FirstBlock(Vector3 a, Vector3 b, out RaycastHit best)
        {
            best = default; float bd = float.MaxValue; Vector3 d = b - a; float len = d.magnitude;
            int n = Physics.RaycastNonAlloc(a, d / len, rayBuf, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!CamIgnore(rayBuf[i].collider) && rayBuf[i].distance < bd) { bd = rayBuf[i].distance; best = rayBuf[i]; }
            return bd < float.MaxValue;
        }

        static void Capsule(string who, Vector3 feet, float r, float h)
        {
            float rr = r * 0.8f;
            Vector3 a = feet + Vector3.up * (rr + 0.15f), b = feet + Vector3.up * Mathf.Max(rr + 0.16f, h - rr - 0.05f);
            int n = Physics.OverlapCapsuleNonAlloc(a, b, rr, buf, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                if (Ignore(buf[i])) continue;
                // 얼마나 깊이: 캡슐 축 가운데에서 콜라이더 표면까지 거리로 셈
                Vector3 mid = (a + b) * 0.5f;
                Vector3 cpt = buf[i].ClosestPoint(mid);
                float depth = rr - Vector3.Distance(new Vector3(cpt.x, mid.y, cpt.z), new Vector3(mid.x, mid.y, mid.z));
                if (depth < 0.03f) continue; // 3cm 아래는 스침
                Add(body, who + " ↔ " + Name(buf[i]), feet, depth);
                break;
            }
        }

        static Mesh bake; static int[] vclass; static SkinnedMeshRenderer smr; static Vector3[] bodyVerts;
        static void KnifeCheck(PlayerController pl, Vector3 tip, Vector3 grip)
        {
            var an = pl.GetComponentInChildren<Animator>();
            if (smr == null || vclass == null)
            {
                foreach (var s in pl.GetComponentsInChildren<SkinnedMeshRenderer>()) if (s.enabled && s.sharedMesh != null && s.sharedMesh.isReadable) { smr = s; break; }
                if (smr == null || an == null || !an.isHuman) return;
                var bones = smr.bones; var bw = smr.sharedMesh.boneWeights;
                int Idx(HumanBodyBones hb) { var t = an.GetBoneTransform(hb); return t == null ? -2 : System.Array.IndexOf(bones, t); }
                var skip = new HashSet<int> { Idx(HumanBodyBones.LeftHand), Idx(HumanBodyBones.RightHand), Idx(HumanBodyBones.LeftLowerArm), Idx(HumanBodyBones.RightLowerArm) };
                vclass = new int[bw.Length];
                for (int i = 0; i < bw.Length; i++) vclass[i] = skip.Contains(bw[i].boneIndex0) || (bw[i].weight1 > 0.3f && skip.Contains(bw[i].boneIndex1)) ? 1 : 0;
            }
            knifeTicks++;
            if (bake == null) bake = new Mesh();
            smr.BakeMesh(bake, true);
            var v = bake.vertices; var nrm = bake.normals;
            if (v.Length != vclass.Length) return;
            var M = smr.transform.localToWorldMatrix;
            // 칼날: 손잡이 → 끝 중 손잡이 쪽 30%는 손 안이라 빼고 나머지 8점
            float worst = 0f; Vector3 wp = tip;
            for (int k = 0; k < 8; k++)
            {
                Vector3 p = Vector3.Lerp(grip, tip, 0.3f + 0.7f * k / 7f);
                float best = 0.03f * 0.03f; int bi = -1;
                for (int i = 0; i < v.Length; i++)
                {
                    if (vclass[i] != 0) continue;
                    float d = (M.MultiplyPoint3x4(v[i]) - p).sqrMagnitude;
                    if (d < best) { best = d; bi = i; }
                }
                if (bi < 0) continue;
                Vector3 wv = M.MultiplyPoint3x4(v[bi]), wn = M.MultiplyVector(nrm[bi]).normalized;
                float depth = -Vector3.Dot(p - wv, wn);
                if (depth > worst) { worst = depth; wp = p; }
            }
            if (worst > 0.02f) { var ci = an.GetCurrentAnimatorClipInfo(0); var pcb = PlayerCombat.Instance; curNote = $"동작 {(ci.Length > 0 ? ci[0].clip.name : "-")} {an.GetCurrentAnimatorStateInfo(0).normalizedTime:0.00}, 전투 {(pcb != null && pcb.InCombat)}, 판 끝남 {GameManager.IsOver}"; }
            if (worst > 0.02f) Add(knife, "칼날 ↔ 몸", wp, worst);
        }
    }
}
