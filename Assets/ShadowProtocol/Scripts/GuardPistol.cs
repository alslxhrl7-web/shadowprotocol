using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 권총(2026-12-17 점검 「권총을 찼는데 왜 안 쏘나」): 경보 단계에서 주인공이 보이고 근접전 거리 밖(5~16m)이면
    /// 왼손으로 권총을 뽑아 겨눴다가(0.8초) 쏜다. 한 발 12, 다음 발까지 2.2초. 맞을 확률은 거리 · 앉기 · 달리기로 줄어든다.
    /// - 총소리는 소음(반경 25m)이라 다른 경비가 몰려온다. 총소리 자료가 없어 짧은 총성을 코드로 합성한다.
    /// - 권총 모양: 손에 드는 총은 실제 치수 상자 부품 9개(BuildGun). 권총집 모델은 높이로 잘라 빈 권총집 + 꽂힌 총(뽑으면 숨김)으로 나눈다.
    /// - 왼팔은 LateUpdate에서 어깨 → 주인공 방향으로 편다(절차 자세 · 장비 손 쥐기 뒤, 실행 순서 970).
    /// GuardGear가 붙을 때 함께 붙는다.
    /// </summary>
    [DefaultExecutionOrder(970)]
    public class GuardPistol : MonoBehaviour
    {
        public static float MinRange = 5f, MaxRange = 16f, AimTime = 0.8f, Cooldown = 2.2f, Damage = 12f;

        GuardAI guard; GuardCombat combat; NavMeshAgent agent; Animator anim;
        Transform upperArm, lowerArm, hand, idxK, litK, midTip;
        /// <summary>주먹 가운데: 관절줄에서 손바닥 쪽 깊이 · 관절줄에서 손목 쪽으로 뺄 거리(m)</summary>
        public static float FistDepth = 0.028f, FistBack = 0.012f;
        /// <summary>손가락 뼈 중심선이 손잡이 축에서 떨어질 거리(m): 손잡이 반 두께 + 장갑 낀 손가락 반 두께</summary>
        public static float WrapRadius = 0.036f;
        Transform[,] fingers; Vector3 gripTopL, gripDirL;
        /// <summary>시험용: 손가락 끝 마디가 손잡이 축에서 떨어진 평균 거리(m)</summary>
        public float WrapDist { get; private set; }
        /// <summary>시험용: 쥐는 점과 손목 뼈 사이 거리</summary>
        public float FistGap { get; private set; }
        /// <summary>시험용: 손 관절줄이 아래 방향에서 기운 각도(도)</summary>
        public float HandTilt { get; private set; }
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
        /// <summary>총이 손에 보이는가(뽑는 중 · 넣는 중 포함). 이 동안 봉으로 치지 않는다(사용자 지시 2026-12-18 "권총은 휘두르지 말고")</summary>
        public bool IsDrawn => gun != null && gun.activeSelf;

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
                idxK = anim.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
                litK = anim.GetBoneTransform(HumanBodyBones.LeftLittleProximal);
                midTip = anim.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
                HumanBodyBones[,] fb = {
                    { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
                    { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
                    { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
                    { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal } };
                fingers = new Transform[4, 3];
                bool all = true;
                for (int f = 0; f < 4 && all; f++) for (int k = 0; k < 3 && all; k++) { fingers[f, k] = anim.GetBoneTransform(fb[f, k]); if (fingers[f, k] == null) all = false; }
                if (!all) fingers = null; // 손가락 뼈가 빠진 체형: 감지 않는다(검토 5차: 예전 코드는 null 뒤에도 배열에 접근)
            }
        }

        // ---------------- 총 만들기 ----------------
        // 2026-12-18 검토(Fable 5.2 「겨눌 때 손에 총이 안 보이고 권총집엔 총이 그대로」):
        // 권총집 모델(SP_GuardHolster)은 총 손잡이가 꽂힌 채 한 메시다. 처음 뽑을 때 메시를 높이로 잘라
        //  - 빈 권총집(원래 자리) + 꽂힌 총(자식 HolsterGun, 뽑으면 숨김)으로 나누고
        //  - 손에 드는 총은 이 메시를 쓰지 않고 상자 부품으로 짠다(2026-12-18 검토 3차, 아래 Box)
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

            // 손에 드는 총(2026-12-18 검토 3차 「손잡이가 권총집 조각이라 버클처럼 보이고 손목 쪽으로 누움 · 슬라이드와 손잡이 색이 따로 놂」):
            // 권총집 조각을 쓰지 않고 실제 권총 치수 부품으로 짠다. 총 로컬 = +Z 총구, +Y 위. 한 재질(어두운 무광 금속)로 색을 맞춘다.
            gun = new GameObject("GuardGear_Pistol");
            gun.transform.SetParent(transform, false);
            gun.layer = mf.gameObject.layer;
            meshScale = 1f;
            var body = new GameObject("Body"); body.transform.SetParent(gun.transform, false); body.layer = gun.layer;
            // 총이 밝은 회색 판으로 보이던 원인(2026-12-18 검토 8 · 9차): 재질이 아니라 가슴(Spine2) 손전등. 팔을 뻗으면 총이 빛줄기 약 50cm 앞에 들어가
            // 검은 면도 스치는 반사로 회색이 됐다(검정 · 반사 0 재질로도 회색). → 총 부품만 조명 레이어 2(총 전용)에 두고,
            // 총 양옆 위의 전용 조명 둘(GunKey, 총과 함께 켜지고 꺼짐)과 총구 섬광, 환경광만 받게 해 어두운 금속의 면 구분을 살린다(검토 10차 「음영 없는 검은 판」).
            if (darkMat == null) darkMat = Resources.Load<Material>("GuardGear/GuardPistol_Dark");
            var partMat = darkMat != null ? darkMat : mr.sharedMaterial;
            void Box(string n, Vector3 c, Vector3 size, float tiltX = 0f)
            {
                var o = GameObject.CreatePrimitive(PrimitiveType.Cube); o.name = n; Destroy(o.GetComponent<Collider>());
                o.transform.SetParent(body.transform, false); o.layer = gun.layer;
                o.transform.localPosition = c; o.transform.localRotation = Quaternion.Euler(tiltX, 0f, 0f); o.transform.localScale = size;
                var r = o.GetComponent<Renderer>(); r.sharedMaterial = partMat; r.renderingLayerMask = GunLightLayer; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }
            // 손잡이: 총구와 108도(아래로 갈수록 뒤로 18도), 윗면이 슬라이드 밑(y -0.018) 뒤쪽
            const float GripTilt = 18f, GripLen = 0.115f;
            Vector3 gTop = new Vector3(0f, -0.018f, -0.012f);
            Vector3 gDir = new Vector3(0f, -Mathf.Cos(GripTilt * Mathf.Deg2Rad), -Mathf.Sin(GripTilt * Mathf.Deg2Rad));
            Box("Slide", new Vector3(0f, 0.012f, 0.045f), new Vector3(0.026f, 0.030f, 0.185f));
            Box("Frame", new Vector3(0f, -0.010f, 0.078f), new Vector3(0.022f, 0.016f, 0.105f));
            Box("Grip", gTop + gDir * (GripLen * 0.5f), new Vector3(0.028f, GripLen, 0.048f), -GripTilt);
            Box("MagBase", gTop + gDir * (GripLen + 0.004f), new Vector3(0.031f, 0.008f, 0.052f), -GripTilt);
            Box("GuardFront", new Vector3(0f, -0.036f, 0.046f), new Vector3(0.009f, 0.030f, 0.007f));
            Box("GuardLow", new Vector3(0f, -0.050f, 0.026f), new Vector3(0.009f, 0.006f, 0.046f));
            Box("Trigger", new Vector3(0f, -0.032f, 0.020f), new Vector3(0.005f, 0.020f, 0.006f), 12f);
            Box("SightRear", new Vector3(0f, 0.029f, -0.040f), new Vector3(0.020f, 0.005f, 0.006f));
            Box("SightFront", new Vector3(0f, 0.029f, 0.130f), new Vector3(0.005f, 0.005f, 0.005f));
            mMuzzle = Vector3.forward; mGripDown = Vector3.down;
            gripTopL = gTop; gripDirL = gDir;
            mGrip = gTop + gDir * 0.040f; // 손잡이 위쪽 가운데(주먹 가운데가 올 곳, 검지가 슬라이드 밑에 닿게)
            body.transform.localScale = Vector3.one / Mathf.Max(0.0001f, transform.lossyScale.x);
            Vector3 cutC = new Vector3(0f, 0.012f, 0.1375f);
            float len = 0f, ms = 1f;
            muzzle = new GameObject("Muzzle").transform; muzzle.SetParent(body.transform, false); muzzle.localPosition = cutC + mMuzzle * (len + 0.005f / ms);
            flash = muzzle.gameObject.AddComponent<Light>();
            flash.type = LightType.Point; flash.color = new Color(1f, 0.78f, 0.45f); flash.range = 6f; flash.intensity = 0f; flash.shadows = LightShadows.None;
            // 총 부품은 조명 레이어 2(총 전용)에만 있으므로 섬광은 기본(0) + 2 레이어를 비춰 발사 순간 총도 번쩍이게(검토 9 · 11차)
            flash.renderingLayerMask = 1 | GunLightLayerInt;
            var fhd = flash.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            if (fhd == null) fhd = flash.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            // 총 전용 보조광 둘: 총 양옆 위에서 비춰 옆면 · 윗면이 읽히게(위 하나만 두니 보는 쪽 옆면이 빛과 나란해 검게 남음). 레이어 2만 → 경비 몸 · 주변은 안 비춤
            foreach (float sx in new[] { -1f, 1f })
            {
                var kg = new GameObject("GunKey"); kg.transform.SetParent(body.transform, false); kg.transform.localPosition = new Vector3(0.25f * sx, 0.16f, 0.08f);
                var key = kg.AddComponent<Light>(); key.type = LightType.Point; key.range = 1.0f; key.shadows = LightShadows.None; key.color = new Color(1f, 0.97f, 0.92f);
                key.lightUnit = UnityEngine.Rendering.LightUnit.Candela; key.intensity = GunKeyCandela; key.renderingLayerMask = GunLightLayerInt;
                var khd = kg.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                khd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)GunLightLayerInt; khd.affectsVolumetric = false;
            }
            fhd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)(1 | GunLightLayerInt);
            tracer = muzzle.gameObject.AddComponent<LineRenderer>();
            tracer.positionCount = 2; tracer.startWidth = 0.012f; tracer.endWidth = 0.004f; tracer.enabled = false;
            if (tracerMat == null) tracerMat = new Material(Shader.Find("Sprites/Default"));
            tracer.sharedMaterial = tracerMat; tracer.startColor = new Color(1f, 0.85f, 0.5f, 0.9f); tracer.endColor = new Color(1f, 0.85f, 0.5f, 0f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gun.SetActive(false);
            GunInfo = $"권총집 나눔: 높이축 {ax} 총쪽 {(topHi ? "+" : "-")} 손잡이축 {ax2}{(side[ax2] > 0 ? "+" : "-")} / 손에 든 총: 부품 9개(슬라이드 18.5cm, 손잡이 108도)";
        }
        static Material tracerMat, darkMat;
        const float GunKeyCandela = 2.5f; // 자동 노출이라 밝은 곳에선 거의 검게(밝은 배경에 실루엣), 어두운 곳에선 짙은 회색 면이 드러남(사진으로 1.2 · 4 · 30 · 350cd 비교)
        const uint GunLightLayer = 1u << 2; const int GunLightLayerInt = 1 << 2; // 조명 레이어 2: 총 전용(다른 곳에서 안 씀)
        Mesh ownedGun, ownedEmpty;
        void OnDestroy() { if (ownedGun != null) Destroy(ownedGun); if (ownedEmpty != null) Destroy(ownedEmpty); } // 경비마다 만든 메시를 지운다(재질은 에셋을 같이 씀)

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
            // 손목 · 손잡이(검토 4차 「손이 반쯤 편 갈퀴 모양이고 손잡이가 손바닥을 뚫음 · 손은 63도 기울었는데 총만 40도 돎」):
            //  - 총은 똑바로(아래 방향에서 손 쪽으로 최대 15도만 기울임), 손목을 총에 맞춰 돌린다(관절줄 → 손잡이 방향)
            //  - 쥐는 점 = 관절줄 가운데에서 손바닥 쪽 FistDepth, 손가락 네 개는 손잡이 둘레로 감는다(WrapFingers)
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, dir).normalized;
            Vector3 fist = hand.position + dir * 0.08f;
            if (idxK != null && litK != null)
            {
                Vector3 line = Vector3.ProjectOnPlane(litK.position - idxK.position, dir);
                if (line.sqrMagnitude > 1e-4f)
                {
                    Vector3 ln = line.normalized;
                    HandTilt = Vector3.Angle(down, ln);
                    down = Vector3.RotateTowards(down, ln, Mathf.Min(HandTilt, 15f) * Mathf.Deg2Rad, 0f).normalized;
                    hand.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(ln, down), blend) * hand.rotation;
                }
                Vector3 mid = (idxK.position + litK.position) * 0.5f;
                Vector3 palm = midTip != null ? Vector3.ProjectOnPlane(Vector3.ProjectOnPlane(midTip.position - mid, down), dir) : Vector3.zero;
                fist = mid + (palm.sqrMagnitude > 1e-6f ? palm.normalized * FistDepth : Vector3.zero) - dir * FistBack;
            }
            Quaternion R = Quaternion.LookRotation(dir, -down) * Quaternion.Inverse(Quaternion.LookRotation(mMuzzle, -mGripDown));
            gun.transform.rotation = R;
            gun.transform.position = fist - R * (mGrip * meshScale);
            WrapFingers(gun.transform.position + R * gripTopL, R * gripDirL);
            FistGap = Vector3.Distance(fist, hand.position);
        }

        /// <summary>
        /// 손가락 네 개를 손잡이 둘레로 감는다: 마디마다(첫 · 둘째 · 끝) 손잡이 축 쪽으로 굽히는 각도를 -20~110도에서 찾아,
        /// 다음 마디(끝 마디는 손가락 끝 어림)가 손잡이 축에서 WrapRadius에 오게 한다. 손잡이 속으로 들어가면 벌점.
        /// </summary>
        void WrapFingers(Vector3 axisPt, Vector3 axisDir)
        {
            if (fingers == null) return;
            float Dist(Vector3 p) => Vector3.ProjectOnPlane(p - axisPt, axisDir).magnitude;
            float sum = 0f;
            for (int f = 0; f < 4; f++)
            {
                for (int k = 0; k < 3; k++)
                {
                    Transform b = fingers[f, k];
                    Vector3 child = k < 2 ? fingers[f, k + 1].position : b.position + (b.position - fingers[f, 1].position) * 0.75f;
                    Vector3 seg = child - b.position; if (seg.sqrMagnitude < 1e-8f) continue;
                    Vector3 toAxis = -Vector3.ProjectOnPlane(b.position - axisPt, axisDir);
                    Vector3 axis = Vector3.Cross(seg, toAxis); if (axis.sqrMagnitude < 1e-10f) continue;
                    axis.Normalize();
                    float best = 0f, bestCost = 1e9f;
                    for (float a = -20f; a <= 110f; a += 5f)
                    {
                        Vector3 c = b.position + Quaternion.AngleAxis(a, axis) * seg;
                        float dd = Dist(c), cost = Mathf.Abs(dd - WrapRadius) + (dd < WrapRadius - 0.006f ? (WrapRadius - dd) * 4f : 0f) + Mathf.Abs(a) * 0.00002f;
                        if (cost < bestCost) { bestCost = cost; best = a; }
                    }
                    b.rotation = Quaternion.AngleAxis(best * blend, axis) * b.rotation;
                }
                Transform d3 = fingers[f, 2];
                sum += Dist(d3.position + (d3.position - fingers[f, 1].position) * 0.75f);
            }
            WrapDist = sum / 4f;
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
