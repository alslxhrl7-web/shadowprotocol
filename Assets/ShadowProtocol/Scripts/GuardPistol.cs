using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 권총(2026-12-17 점검 「권총을 찼는데 왜 안 쏘나」): 경보 단계에서 주인공이 보이고 근접전 거리 밖(5~16m)이면
    /// 왼손으로 권총을 뽑아 겨눴다가(0.8초) 쏜다. 한 발 12, 다음 발까지 2.2초. 맞을 확률은 거리 · 앉기 · 달리기로 줄어든다.
    /// - 총소리는 소음(반경 25m)이라 다른 경비가 몰려온다. 총소리 자료가 없어 짧은 총성을 코드로 합성한다.
    /// - 권총 모양: 권총집 모델에 꽂힌 총(손잡이 · 슬라이드 뒤)을 잘라 손에 들고, 권총집 속이라 없는 앞 슬라이드만 상자로 잇는다(BuildGun).
    /// - 왼팔은 LateUpdate에서 어깨 → 주인공 방향으로 편다(절차 자세 · 장비 손 쥐기 뒤, 실행 순서 970).
    /// GuardGear가 붙을 때 함께 붙는다.
    /// </summary>
    [DefaultExecutionOrder(970)]
    public class GuardPistol : MonoBehaviour
    {
        public static float MinRange = 5f, MaxRange = 16f, AimTime = 0.8f, Cooldown = 2.2f, Damage = 12f;

        GuardAI guard; GuardCombat combat; NavMeshAgent agent; Animator anim;
        Transform upperArm, lowerArm, hand;
        GameObject gun; Transform muzzle;
        Light flash; LineRenderer tracer;
        float aim, nextShot, flashT, blend;
        static AudioClip shotClip;

        /// <summary>시험용: 지금까지 쏜 수 · 맞힌 수</summary>
        public static int Shots, Hits;
        /// <summary>시험용: 이 경비가 쏜 수 · 맞힌 수</summary>
        public int ShotsBy, HitsBy;
        /// <summary>시험용: 손에 든 총이 보이는 상태인가(켜짐 · 렌더러 켜짐 · 꽂힌 총 숨김)</summary>
        public bool GunVisibleInHand => gun != null && gun.activeInHierarchy && holsterGun != null && !holsterGun.activeSelf;
        public string GunInfo { get; private set; } = "-";
        /// <summary>팔을 다 펴고 겨누는 중</summary>
        public bool IsAiming => blend > 0.95f;

        void Start()
        {
            guard = GetComponent<GuardAI>();
            combat = GetComponent<GuardCombat>();
            agent = GetComponent<NavMeshAgent>();
            anim = GetComponentInChildren<Animator>();
            if (anim != null && anim.isHuman)
            {
                upperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                lowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
                hand = anim.GetBoneTransform(HumanBodyBones.LeftHand);
            }
        }

        // ---------------- 총 만들기 ----------------
        // 2026-12-18 검토(Fable 5.2 「겨눌 때 손에 총이 안 보이고 권총집엔 총이 그대로」):
        // 권총집 모델(SP_GuardHolster)은 총 손잡이가 꽂힌 채 한 메시다. 처음 뽑을 때 메시를 높이로 잘라
        //  - 빈 권총집(원래 자리) + 꽂힌 총(자식 HolsterGun, 뽑으면 숨김)으로 나누고
        //  - 손에 드는 총 = 같은 꽂힌 총 메시(세밀한 손잡이 · 슬라이드 뒤) + 권총집 속이라 모델이 없는 앞 슬라이드(상자)
        // 높이 축 = 가장 긴 축, 총 쪽 끝 = 옆으로 더 넓은 끝(손잡이가 뒤로 튀어나옴), 자르는 높이 = 아래에서 74%(블렌더 렌더로 확인).
        GameObject holsterGun;
        Vector3 mMuzzle, mGripDown, mGrip; // 꽂힌 총 메시 로컬: 총구 방향 · 손잡이 아래 방향 · 손이 쥐는 점
        float meshScale = 1f;
        const float Cut = 0.74f;

        void BuildGun()
        {
            var gear = GetComponent<GuardGear>();
            MeshFilter mf = gear != null && gear.holster != null ? gear.holster.GetComponentInChildren<MeshFilter>() : null;
            var mr = mf != null ? mf.GetComponent<MeshRenderer>() : null;
            if (mf == null || mr == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) { GunInfo = "권총집 메시 없음"; return; }
            var src = mf.sharedMesh;
            var v = src.vertices; var b = src.bounds;
            int ax = 0; for (int k = 1; k < 3; k++) if (b.size[k] > b.size[ax]) ax = k;
            int ax2 = -1; for (int k = 0; k < 3; k++) if (k != ax && (ax2 < 0 || b.size[k] > b.size[ax2])) ax2 = k;
            float lo = b.min[ax], H = b.size[ax];
            // 어느 끝이 총인가: 끝 20%에서 ax2 폭이 넓은 쪽
            float aMin = 1e9f, aMax = -1e9f, cMin = 1e9f, cMax = -1e9f;
            foreach (var p in v) { float t = (p[ax] - lo) / H; if (t > 0.8f) { aMin = Mathf.Min(aMin, p[ax2]); aMax = Mathf.Max(aMax, p[ax2]); } if (t < 0.2f) { cMin = Mathf.Min(cMin, p[ax2]); cMax = Mathf.Max(cMax, p[ax2]); } }
            bool topHi = (aMax - aMin) >= (cMax - cMin);
            float T(Vector3 p) => topHi ? (p[ax] - lo) / H : 1f - (p[ax] - lo) / H;
            Vector3 up = Vector3.zero; up[ax] = topHi ? 1f : -1f;
            // 권총집 기둥 가운데(ax2) = 아래 절반 정점 평균, 손잡이 방향 = 총 쪽 정점이 기둥에서 벗어난 쪽
            float colSum = 0f; int colN = 0; float gunSum = 0f; int gunN = 0;
            foreach (var p in v) { float t = T(p); if (t < 0.5f) { colSum += p[ax2]; colN++; } else if (t > Cut) { gunSum += p[ax2]; gunN++; } }
            float col = colN > 0 ? colSum / colN : 0f, gunC = gunN > 0 ? gunSum / gunN : 0f;
            Vector3 side = Vector3.zero; side[ax2] = gunC >= col ? 1f : -1f;
            mMuzzle = -up;            // 꽂힐 때 총구는 아래(권총집 속)
            mGripDown = side;         // 손잡이는 뒤로 튀어나와 있다 → 쥐면 손잡이 아래 방향
            // 손이 쥐는 점: 총 쪽 정점 중 기둥에서 가장 먼 40%의 평균
            float far = 0f; foreach (var p in v) if (T(p) > Cut) far = Mathf.Max(far, Vector3.Dot(p, side) - col * 1f);
            Vector3 gs = Vector3.zero; int gn = 0;
            foreach (var p in v) if (T(p) > Cut && Vector3.Dot(p, side) - col > far * 0.45f) { gs += p; gn++; }
            mGrip = gn > 0 ? gs / gn : b.center;

            Mesh Part(bool gunPart)
            {
                var m = new Mesh { name = src.name + (gunPart ? "_Gun" : "_Empty"), indexFormat = src.indexFormat };
                m.vertices = v; m.normals = src.normals; m.tangents = src.tangents; m.uv = src.uv;
                m.subMeshCount = src.subMeshCount;
                for (int sm = 0; sm < src.subMeshCount; sm++)
                {
                    var tri = src.GetTriangles(sm); var keep = new System.Collections.Generic.List<int>(tri.Length);
                    for (int k = 0; k < tri.Length; k += 3)
                    {
                        float t = (T(v[tri[k]]) + T(v[tri[k + 1]]) + T(v[tri[k + 2]])) / 3f;
                        if ((t > Cut) == gunPart) { keep.Add(tri[k]); keep.Add(tri[k + 1]); keep.Add(tri[k + 2]); }
                    }
                    m.SetTriangles(keep, sm);
                }
                m.RecalculateBounds();
                return m;
            }
            var gunMesh = Part(true); ownedGun = gunMesh;
            mf.sharedMesh = ownedEmpty = Part(false);
            holsterGun = new GameObject("HolsterGun");
            holsterGun.transform.SetParent(mf.transform, false);
            holsterGun.layer = mf.gameObject.layer;
            holsterGun.AddComponent<MeshFilter>().sharedMesh = gunMesh;
            var hr = holsterGun.AddComponent<MeshRenderer>(); hr.sharedMaterials = mr.sharedMaterials; hr.renderingLayerMask = mr.renderingLayerMask; hr.shadowCastingMode = mr.shadowCastingMode;

            // 손에 드는 총
            gun = new GameObject("GuardGear_Pistol");
            gun.transform.SetParent(transform, false);
            gun.layer = mf.gameObject.layer;
            meshScale = mf.transform.lossyScale.x;
            var body = new GameObject("Body"); body.transform.SetParent(gun.transform, false); body.layer = gun.layer;
            body.AddComponent<MeshFilter>().sharedMesh = gunMesh;
            var br = body.AddComponent<MeshRenderer>(); br.sharedMaterials = mr.sharedMaterials; br.renderingLayerMask = mr.renderingLayerMask; br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            // 앞부분(권총집 속이라 모델에 없음): 슬라이드 · 아래 몸체 · 방아쇠울. 실제 권총 치수(m)로 고정.
            // 꽂힌 총의 슬라이드 뒤는 손잡이 반대쪽 끝(손잡이 축 최솟값 쪽)에 있다(2026-12-18 정점 단면으로 확인)
            int ax3 = 3 - ax - ax2;
            float gMin = 1e9f, gMax = -1e9f, wMin = 1e9f, wMax = -1e9f;
            foreach (var p in v) if (T(p) > Cut) { float q = Vector3.Dot(p, side); gMin = Mathf.Min(gMin, q); gMax = Mathf.Max(gMax, q); wMin = Mathf.Min(wMin, p[ax3]); wMax = Mathf.Max(wMax, p[ax3]); }
            float cutH = topHi ? lo + H * Cut : lo + H * (1f - Cut);
            float ms = Mathf.Max(0.001f, meshScale);
            Vector3 MeshPt(float along /*손잡이 축, 슬라이드 끝에서*/, float down /*자른 면에서 총구 쪽*/)
            {
                Vector3 r = Vector3.zero; r[ax3] = (wMin + wMax) * 0.5f; r[ax] = cutH; return r + side * (gMin + along / ms) + mMuzzle * (down / ms);
            }
            var partMat = new Material(mr.sharedMaterial);
            foreach (var t in new[] { "_BaseColorMap", "_NormalMap", "_MaskMap" }) if (partMat.HasProperty(t)) partMat.SetTexture(t, null);
            partMat.DisableKeyword("_NORMALMAP"); partMat.DisableKeyword("_MASKMAP");
            if (partMat.HasProperty("_BaseColor")) partMat.SetColor("_BaseColor", new Color(0.075f, 0.075f, 0.08f));
            if (partMat.HasProperty("_Metallic")) partMat.SetFloat("_Metallic", 0.45f);
            if (partMat.HasProperty("_Smoothness")) partMat.SetFloat("_Smoothness", 0.4f);
            ownedMat = partMat;
            void Box(string n, float along, float down, float sAlong, float sDown, float sWidth)
            {
                var c = GameObject.CreatePrimitive(PrimitiveType.Cube); c.name = n; Destroy(c.GetComponent<Collider>());
                c.transform.SetParent(body.transform, false); c.layer = gun.layer;
                c.transform.localPosition = MeshPt(along, down);
                Vector3 sc = Vector3.one; sc[ax2] = sAlong / ms; sc[ax] = sDown / ms; sc[ax3] = sWidth / ms;
                c.transform.localScale = sc;
                var r = c.GetComponent<Renderer>(); r.sharedMaterial = partMat; r.renderingLayerMask = mr.renderingLayerMask;
            }
            const float SlideLen = 0.125f;
            Box("Slide", 0.016f, SlideLen * 0.5f - 0.012f, 0.031f, SlideLen + 0.024f, 0.027f);   // 슬라이드 앞 12.5cm(자른 면 위로 1.2cm 겹침)
            Box("Frame", 0.040f, 0.045f, 0.017f, 0.075f, 0.024f);                               // 슬라이드 아래 몸체(레일)
            Box("GuardFront", 0.058f, 0.006f, 0.024f, 0.005f, 0.010f);                          // 방아쇠울 앞 · 아래
            Box("GuardLow", 0.068f, -0.012f, 0.005f, 0.038f, 0.010f);
            Box("Trigger", 0.052f, -0.012f, 0.012f, 0.004f, 0.006f);
            mGrip = MeshPt(0.075f, -0.032f); // 손잡이 윗부분 가운데(주먹이 감쌀 곳)
            float slideLen = SlideLen;
            Vector3 cutC = MeshPt(0.016f, 0f);
            float len = slideLen / ms;
            float sMin = 0f, sMax = 0.031f / ms, tMin = 0f, tMax = 0.027f / ms;
            body.transform.localScale = Vector3.one * (meshScale / Mathf.Max(0.0001f, transform.lossyScale.x));

            muzzle = new GameObject("Muzzle").transform; muzzle.SetParent(body.transform, false); muzzle.localPosition = cutC + mMuzzle * (len + 0.005f / ms);
            flash = muzzle.gameObject.AddComponent<Light>();
            flash.type = LightType.Point; flash.color = new Color(1f, 0.78f, 0.45f); flash.range = 6f; flash.intensity = 0f; flash.shadows = LightShadows.None;
            tracer = muzzle.gameObject.AddComponent<LineRenderer>();
            tracer.positionCount = 2; tracer.startWidth = 0.012f; tracer.endWidth = 0.004f; tracer.enabled = false;
            if (tracerMat == null) tracerMat = new Material(Shader.Find("Sprites/Default"));
            tracer.sharedMaterial = tracerMat; tracer.startColor = new Color(1f, 0.85f, 0.5f, 0.9f); tracer.endColor = new Color(1f, 0.85f, 0.5f, 0f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gun.SetActive(false);
            GunInfo = $"권총집 나눔: 높이축 {ax} 총쪽 {(topHi ? "+" : "-")} 손잡이축 {ax2}{(side[ax2] > 0 ? "+" : "-")} 슬라이드 {(sMax - sMin) * meshScale * 100f:0.0}×{(tMax - tMin) * meshScale * 100f:0.0}cm 배율 {meshScale:0.000}";
        }
        Material ownedMat; static Material tracerMat;
        Mesh ownedGun, ownedEmpty;
        void OnDestroy() { if (ownedMat != null) Destroy(ownedMat); if (ownedGun != null) Destroy(ownedGun); if (ownedEmpty != null) Destroy(ownedEmpty); } // 경비마다 만든 재질 · 메시를 지운다(2026-12-18 검토 「재질 누수」)

        bool WantsAim(out Vector3 target)
        {
            target = Vector3.zero;
            var gm = GameManager.Instance;
            var pc = PlayerCombat.Instance;
            if (guard == null || guard.IsKnockedOut || gm == null || GameManager.IsOver || pc == null || pc.Health <= 0f) return false;
            if (guard.State != GuardState.Alert || !guard.CanSeePlayer || (combat != null && combat.Engaged)) return false;
            if (guard.AlertTime < 0.15f) return false; // 경보 직후 바로 서서 뽑는다(기다리면 뛰어와 근접전이 된다)
            target = pc.transform.position + Vector3.up * 1.2f;
            float d = Vector3.Distance(transform.position, pc.transform.position);
            return d >= (aim > 0f ? MinRange - 1.5f : MinRange) && d <= MaxRange; // 겨누는 중이면 조금 가까워져도 유지
        }

        void Update()
        {
            if (gun == null) { if (Time.frameCount % 15 == 0) BuildGun(); if (gun == null) return; } // 장비(권총집)가 붙은 뒤에 만든다
            if (flashT > 0f) { flashT -= Time.deltaTime; if (flashT <= 0f) { flash.intensity = 0f; tracer.enabled = false; } }
            bool want = WantsAim(out Vector3 target);
            blend = Mathf.MoveTowards(blend, want ? 1f : 0f, Time.deltaTime * 4f);
            bool drawn = blend > 0.05f && !guard.IsKnockedOut;
            if (gun.activeSelf != drawn) { gun.SetActive(drawn); if (holsterGun != null) holsterGun.SetActive(!drawn); }
            if (!want) { if (aim > 0f && agent != null && agent.isOnNavMesh) agent.isStopped = false; aim = 0f; return; } // 겨누기를 그만두면 다시 쫓는다
            // 겨누는 동안 선다 · 몸을 돌린다
            Vector3 f = target - transform.position; f.y = 0f;
            if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(f), 360f * Time.deltaTime);
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            aim += Time.deltaTime;
            if (aim >= AimTime && Time.time >= nextShot) Fire(target);
        }

        void Fire(Vector3 target)
        {
            nextShot = Time.time + Cooldown;
            Shots++;
            var pc = PlayerCombat.Instance;
            Vector3 from = muzzle.position;
            float d = Vector3.Distance(from, target);
            float chance = Mathf.Lerp(0.6f, 0.25f, Mathf.InverseLerp(MinRange, MaxRange, d));
            var pl = pc.GetComponent<PlayerController>();
            if (pl != null && pl.IsCrouching) chance *= 0.6f;
            if (pl != null && pl.IsRunning) chance *= 0.7f;
            // 사이에 벽이 있으면 맞지 않는다
            bool clear = !Physics.Linecast(from, target, ~0, QueryTriggerInteraction.Ignore) || LineHitsPlayer(from, target, pc);
            bool hit = clear && Random.value < chance;
            Vector3 end = hit ? target : target + Random.insideUnitSphere * 0.9f + (target - from).normalized * 3f;
            tracer.SetPosition(0, from); tracer.SetPosition(1, end); tracer.enabled = true;
            flash.intensity = 60000f; flashT = 0.06f;
            if (shotClip == null) shotClip = MakeShot();
            AudioSource.PlayClipAtPoint(shotClip, from, 1f);
            NoiseSystem.Emit(transform.position, 25f, gameObject);
            if (hit && pc.TakeShot(combat, Damage, transform.position)) { Hits++; HitsBy++; } // 무적 · 연출 중이라 무시된 탄은 세지 않는다(2026-12-18 검토)
            ShotsBy++;
        }

        static bool LineHitsPlayer(Vector3 a, Vector3 b, PlayerCombat pc)
        {
            return Physics.Linecast(a, b, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) && h.collider != null && h.collider.transform.IsChildOf(pc.transform.root);
        }

        void LateUpdate()
        {
            if (blend <= 0.01f || upperArm == null || lowerArm == null || hand == null || gun == null || !gun.activeSelf) return;
            var pc = PlayerCombat.Instance;
            if (pc == null) return;
            Vector3 target = pc.transform.position + Vector3.up * 1.2f;
            // 왼팔을 어깨 → 목표로 곧게 편다(위팔 · 아래팔 순서로 뼈 방향을 돌림)
            Vector3 dir = (target - upperArm.position).normalized;
            Quaternion q1 = Quaternion.FromToRotation(lowerArm.position - upperArm.position, dir);
            upperArm.rotation = Quaternion.Slerp(Quaternion.identity, q1, blend) * upperArm.rotation;
            Quaternion q2 = Quaternion.FromToRotation(hand.position - lowerArm.position, dir);
            lowerArm.rotation = Quaternion.Slerp(Quaternion.identity, q2, blend) * lowerArm.rotation;
            // 총구 → 목표, 손잡이 아래 → 아래(약간 앞으로 기운 손목). 손잡이 쥐는 점을 손바닥(손목 뼈에서 8cm)에
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, dir).normalized;
            Quaternion R = Quaternion.LookRotation(dir, -down) * Quaternion.Inverse(Quaternion.LookRotation(mMuzzle, -mGripDown));
            gun.transform.rotation = R;
            gun.transform.position = hand.position + dir * 0.08f - R * (mGrip * meshScale);
        }

        /// <summary>짧은 총성: 처음 3ms 날카로운 잡음 + 120Hz 쿵 + 짧은 꼬리(0.35초)</summary>
        static AudioClip MakeShot()
        {
            const int rate = 44100; int n = (int)(rate * 0.35f);
            var data = new float[n]; var rng = new System.Random(7); float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * (t < 0.004f ? 0.9f : 0.18f);
                float crack = noise * Mathf.Exp(-t * 900f);
                float body = lp * Mathf.Exp(-t * 18f);
                float thump = Mathf.Sin(2f * Mathf.PI * 120f * t) * Mathf.Exp(-t * 30f);
                data[i] = Mathf.Clamp(crack * 0.9f + body * 0.8f + thump * 0.6f, -1f, 1f);
            }
            var c = AudioClip.Create("guard_pistol_shot", n, 1, rate, false);
            c.SetData(data, 0);
            return c;
        }
    }
}
