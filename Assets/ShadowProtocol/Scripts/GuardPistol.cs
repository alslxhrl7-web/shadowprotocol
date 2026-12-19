using UnityEngine;
using UnityEngine.AI;

namespace ShadowProtocol
{
    /// <summary>
    /// 경비 권총(2026-12-17 점검 「권총을 찼는데 왜 안 쏘나」): 경보 단계에서 주인공이 보이고 근접전 거리 밖(5~16m)이면
    /// 왼손으로 권총을 뽑아 겨눴다가(0.8초) 쏜다. 한 발 12, 다음 발까지 2.2초. 맞을 확률은 거리 · 앉기 · 달리기로 줄어든다.
    /// - 총소리는 소음(반경 25m)이라 다른 경비가 몰려온다. 총소리 자료가 없어 짧은 총성을 코드로 합성한다.
    /// - 권총 모양: 손에 든 총과 권총집에 꽂힌 총이 같은 모델(GuardGear/SP_GuardPistol). 뽑으면 꽂힌 총을 숨긴다.
    /// - 왼팔은 LateUpdate에서 허리로 내려가 총을 잡고 어깨 높이로 올려 겨눈다(절차 자세 · 장비 손 쥐기 뒤, 실행 순서 970).
    /// GuardGear가 붙을 때 함께 붙는다.
    /// </summary>
    [DefaultExecutionOrder(970)]
    public class GuardPistol : MonoBehaviour
    {
        public static float MinRange = 5f, MaxRange = 16f, AimTime = 0.8f, Cooldown = 2.2f, Damage = 12f;

        GuardAI guard; GuardCombat combat; NavMeshAgent agent; Animator anim;
        Transform upperArm, lowerArm, hand;
        /// <summary>손가락 뼈 15개(검지 · 중지 · 약지 · 새끼 · 엄지 순)와 이 손 뼈대에 맞춘 쥔 자세</summary>
        Transform[] fingers; Grip grip;
        /// <summary>시험용: 쓰는 쥔 자세 이름</summary>
        public string GripName => grip != null ? grip.name : "없음";
        /// <summary>시험용: 검지(0) · 엄지(4) 같은 손가락 끝의 총 로컬 좌표(m)</summary>
        public Vector3 TipL(int finger, float len)
        {
            if (gun == null || fingers == null || fingers[finger * 3 + 2] == null || fingers[finger * 3 + 1] == null) return Vector3.zero;
            Vector3 b = fingers[finger * 3 + 2].position, d = (b - fingers[finger * 3 + 1].position).normalized;
            return Quaternion.Inverse(gun.transform.rotation) * (b + d * len - gun.transform.position);
        }
        GameObject gun; Transform muzzle;
        Light flash; LineRenderer tracer;
        float aim, nextShot, flashT, blend, kick;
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
        /// <summary>시험용: 뽑는 동작 진행(0 = 권총집, 1 = 겨눔)</summary>
        public float Draw => blend;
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
                HumanBodyBones[] fb = {
                    HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
                    HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
                    HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
                    HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
                    HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal };
                fingers = new Transform[fb.Length];
                bool all = true;
                for (int i = 0; i < fb.Length; i++) { fingers[i] = anim.GetBoneTransform(fb[i]); if (fingers[i] == null) all = false; }
                grip = all ? FindGrip(hand, fingers[0]) : null;
            }
        }

        // ---------------- 총 만들기 ----------------
        // 총 로컬 = +Z 총구, +Y 위. 크기는 콤팩트 9mm 실물 치수 × 1.18(경비 손이 사람보다 커서, Tools/PistolGrip/pistol_build.py의 SC)
        static readonly Vector3 HolsterGunPos = new Vector3(0.041f, 0.001f, 0.027f);   // 권총집 로컬: 총구 아래 · 슬라이드 앞(Tools/PistolGrip/holster.py의 GUNPOS)
        static readonly Vector3 MuzzlePos = new Vector3(0f, 0.0139f, 0.1537f);          // 총열 끝에서 5mm 앞
        GameObject holsterGun;

        void BuildGun()
        {
            var gear = GetComponent<GuardGear>();
            if (gear == null || gear.holster == null) { GunInfo = "권총집 없음"; return; }
            if (pistolPrefab == null) pistolPrefab = Resources.Load<GameObject>("GuardGear/SP_GuardPistol");
            if (pistolPrefab == null) { Debug.LogError("[ShadowProtocol] GuardGear/SP_GuardPistol 프리팹 없음(메뉴 ShadowProtocol/Guard Pistol Assets)"); enabled = false; return; }
            // 권총집에 꽂힌 총: 권총집과 같은 레이어 · 조명
            var hold = gear.holster.GetComponentInChildren<Renderer>();
            holsterGun = Instantiate(pistolPrefab, gear.holster.transform, false); holsterGun.name = "HolsterGun";
            holsterGun.transform.localPosition = HolsterGunPos;
            holsterGun.transform.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            foreach (var r in holsterGun.GetComponentsInChildren<Renderer>()) { r.gameObject.layer = gear.holster.layer; if (hold != null) r.renderingLayerMask = hold.renderingLayerMask; }

            // 손에 든 총
            gun = new GameObject("GuardGear_Pistol");
            gun.transform.SetParent(transform, false);
            gun.layer = gear.holster.layer;
            var body = Instantiate(pistolPrefab, gun.transform, false); body.name = "Body";
            body.transform.localScale = Vector3.one / Mathf.Max(0.0001f, transform.lossyScale.x);
            // 조명(2026-12-18 검토 8 · 9차): 팔을 뻗으면 총이 가슴 손전등 빛줄기 약 50cm 앞에 들어가 검은 면도 회색 판으로 보인다.
            // → 손에 든 총만 조명 레이어 2(총 전용)에 두고 총 양옆 위의 전용 조명 둘(GunKey)과 총구 섬광, 환경광만 받게 한다
            foreach (var r in body.GetComponentsInChildren<Renderer>()) { r.gameObject.layer = gun.layer; r.renderingLayerMask = GunLightLayer; }
            muzzle = new GameObject("Muzzle").transform; muzzle.SetParent(body.transform, false); muzzle.localPosition = MuzzlePos;
            flash = muzzle.gameObject.AddComponent<Light>();
            flash.type = LightType.Point; flash.color = new Color(1f, 0.78f, 0.45f); flash.range = 6f; flash.intensity = 0f; flash.shadows = LightShadows.None;
            // 섬광은 기본(0) + 2 레이어를 비춰 발사 순간 총도 번쩍이게(검토 9 · 11차)
            flash.renderingLayerMask = 1 | GunLightLayerInt;
            var fhd = flash.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            if (fhd == null) fhd = flash.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            fhd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)(1 | GunLightLayerInt);
            // 총 전용 보조광 둘: 총 양옆 위에서 비춰 옆면 · 윗면이 읽히게. 레이어 2만 → 경비 몸 · 주변은 안 비춤
            foreach (float sx in new[] { -1f, 1f })
            {
                var kg = new GameObject("GunKey"); kg.transform.SetParent(body.transform, false); kg.transform.localPosition = new Vector3(0.25f * sx, 0.16f, 0.08f);
                var key = kg.AddComponent<Light>(); key.type = LightType.Point; key.range = 1.0f; key.shadows = LightShadows.None; key.color = new Color(1f, 0.97f, 0.92f);
                key.lightUnit = UnityEngine.Rendering.LightUnit.Candela; key.intensity = GunKeyCandela; key.renderingLayerMask = GunLightLayerInt;
                var khd = kg.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                khd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)GunLightLayerInt; khd.affectsVolumetric = false;
            }
            tracer = muzzle.gameObject.AddComponent<LineRenderer>();
            tracer.positionCount = 2; tracer.startWidth = 0.012f; tracer.endWidth = 0.004f; tracer.enabled = false;
            if (tracerMat == null) tracerMat = new Material(Shader.Find("Sprites/Default"));
            tracer.sharedMaterial = tracerMat; tracer.startColor = new Color(1f, 0.85f, 0.5f, 0.9f); tracer.endColor = new Color(1f, 0.85f, 0.5f, 0f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gun.SetActive(false);
            GunInfo = "콤팩트 9mm 모델(손 · 권총집 같은 모델)";
        }
        static Material tracerMat; static GameObject pistolPrefab;
        const float GunKeyCandela = 2.5f; // 자동 노출이라 밝은 곳에선 거의 검게(밝은 배경에 실루엣), 어두운 곳에선 짙은 회색 면이 드러남(사진으로 1.2 · 4 · 30 · 350cd 비교)
        const uint GunLightLayer = 1u << 2; const int GunLightLayerInt = 1 << 2; // 조명 레이어 2: 총 전용(다른 곳에서 안 씀)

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
            blend = Mathf.MoveTowards(blend, want ? 1f : 0f, Time.deltaTime * 2.2f); // 뽑아 겨누기까지 0.45초
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 6f);
            bool drawn = blend > ReachEnd && !guard.IsKnockedOut;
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
            flash.intensity = 60000f; flashT = 0.06f; kick = 1f;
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

        /// <summary>뽑는 동작에서 빈손이 허리로 가는 구간의 끝(이때 총이 권총집에서 손으로 옮겨 온다)</summary>
        const float ReachEnd = 0.4f;

        void LateUpdate()
        {
            if (blend <= 0.01f || upperArm == null || lowerArm == null || hand == null || gun == null || guard.IsKnockedOut) return;
            var pc = PlayerCombat.Instance;
            if (pc == null) return;
            float w = Mathf.SmoothStep(0f, 1f, blend / ReachEnd), e = Mathf.SmoothStep(0f, 1f, (blend - ReachEnd) / (1f - ReachEnd));
            Vector3 target = pc.transform.position + Vector3.up * 1.2f, sh = upperArm.position;
            float arm = Vector3.Distance(sh, lowerArm.position) + Vector3.Distance(lowerArm.position, hand.position);
            // 겨눈 손목 자리: 어깨 → 목표 방향, 어깨보다 조금 위(가늠자를 보는 높이). 팔꿈치는 살짝 굽힌다
            Vector3 at = sh + ((target - sh).normalized * arm + Vector3.up * 0.06f).normalized * (arm * 0.98f);
            Vector3 dir = (target - at).normalized;
            // 허리 자리: 권총집(오른쪽 허리) 앞으로 가로질러 간다. 총은 앞 아래를 보고 나온다
            Vector3 waist = holsterGun.transform.position + transform.forward * 0.24f - transform.right * 0.10f + Vector3.up * 0.06f;
            Quaternion aimR = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(-7f * kick, 0f, 0f);
            Quaternion waistR = Quaternion.LookRotation(Vector3.down + transform.forward * 0.6f, transform.forward);
            Vector3 wrist = Vector3.Lerp(hand.position, Vector3.Lerp(waist, at - dir * (0.02f * kick), e), w);
            Quaternion handR = hand.rotation, gunR = Quaternion.Slerp(waistR, aimR, e);
            BendArm(wrist, Vector3.down * 0.8f - transform.right * 0.6f);
            if (grip == null)
            {   // 쥔 자세가 없는 손 뼈대: 총만 손 앞에 똑바로 붙인다
                gun.transform.SetPositionAndRotation(hand.position + gunR * new Vector3(0f, 0.05f, 0.1f), gunR);
                return;
            }
            // 손목을 돌려 총이 목표를 똑바로 겨누게 하고, 총은 손에 붙어 따라간다. 손가락은 맞춰 둔 자세로
            Quaternion hr = hand.rotation = Quaternion.Slerp(handR, gunR * Quaternion.Inverse(grip.gunRot), w);
            gun.transform.SetPositionAndRotation(hand.position + hr * grip.gunPos, hr * grip.gunRot);
            for (int i = 0; i < fingers.Length; i++) fingers[i].rotation = Quaternion.Slerp(fingers[i].rotation, hr * grip.fingers[i], w);
        }

        /// <summary>왼손목이 wrist에 오도록 위팔 · 아래팔을 굽힌다. 팔꿈치는 pole 쪽</summary>
        void BendArm(Vector3 wrist, Vector3 pole)
        {
            Vector3 s = upperArm.position; float a = Vector3.Distance(s, lowerArm.position), b = Vector3.Distance(lowerArm.position, hand.position);
            Vector3 d = wrist - s; float l = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + 0.01f, (a + b) * 0.995f); d.Normalize();
            float x = (a * a - b * b + l * l) / (2f * l), y = Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            Vector3 elbow = s + d * x + Vector3.ProjectOnPlane(pole, d).normalized * y;
            upperArm.rotation = Quaternion.FromToRotation(lowerArm.position - s, elbow - s) * upperArm.rotation;
            lowerArm.rotation = Quaternion.FromToRotation(hand.position - lowerArm.position, s + d * l - lowerArm.position) * lowerArm.rotation;
        }

        /// <summary>
        /// 권총 쥔 자세(2026-12-19): 손 뼈대마다 실제 손 메시와 총 모델로 편집기 밖에서 맞춘 값(파고듦 최대 0.9mm, 검지는 방아쇠 앞, 엄지는 손잡이 뒤를 넘어 반대쪽 옆면, 나머지 셋은 손잡이를 감쌈).
        /// 매 프레임 어림으로 감던 방식은 엄지가 슬라이드에 걸리고 손가락이 손잡이를 뚫었다. 총 모델을 바꾸면 다시 맞춰야 한다(Tools/PistolGrip).
        /// 자리(m) · 회전은 모두 왼손 뼈 기준
        /// </summary>
        class Grip { public string name; public Vector3 indexL, gunPos; public Quaternion gunRot; public Quaternion[] fingers; }
        static readonly Grip[] Grips =
        {
            new Grip { name = "중무장 경비", indexL = new Vector3(-0.0601f, 0.1271f, -0.0056f),
                gunPos = new Vector3(-0.0853f, 0.1259f, -0.0302f), gunRot = new Quaternion(-0.4886f, 0.5301f, 0.5682f, 0.3968f),
                fingers = new[] { // 검지 · 중지 · 약지 · 새끼 · 엄지, 첫 · 둘째 · 끝 마디
                    new Quaternion(-0.1213f, -0.0052f, -0.0352f, 0.9920f), new Quaternion(-0.4171f, 0.0083f, -0.0141f, 0.9087f), new Quaternion(-0.5408f, 0.0143f, -0.0039f, 0.8410f),
                    new Quaternion(-0.5742f, 0.0074f, 0.0194f, 0.8184f), new Quaternion(0.9378f, -0.0154f, -0.0492f, -0.3434f), new Quaternion(0.9926f, -0.0179f, -0.0603f, 0.1040f),
                    new Quaternion(-0.6107f, 0.0268f, -0.0097f, 0.7913f), new Quaternion(-0.6549f, 0.0295f, -0.0054f, 0.7551f), new Quaternion(0.8249f, -0.0399f, -0.0138f, -0.5637f),
                    new Quaternion(-0.5247f, -0.0226f, 0.0892f, 0.8463f), new Quaternion(-0.6279f, -0.0304f, 0.0908f, 0.7724f), new Quaternion(0.8217f, 0.0463f, -0.0891f, -0.5610f),
                    new Quaternion(-0.0234f, 0.6388f, -0.5088f, -0.5766f), new Quaternion(0.0293f, 0.7305f, -0.2714f, -0.6260f), new Quaternion(0.0677f, 0.7659f, -0.0796f, -0.6344f) } },
            new Grip { name = "감독관형 경비", indexL = new Vector3(-0.0334f, 0.0112f, 0.1249f),
                gunPos = new Vector3(-0.0703f, 0.0404f, 0.1370f), gunRot = new Quaternion(-0.0035f, -0.0224f, 0.7461f, 0.6654f),
                fingers = new[] { // 검지 · 중지 · 약지 · 새끼 · 엄지, 첫 · 둘째 · 끝 마디
                    new Quaternion(0.5236f, 0.2433f, 0.2311f, 0.7831f), new Quaternion(0.4954f, 0.2461f, 0.2235f, 0.8026f), new Quaternion(0.3674f, 0.2545f, 0.1879f, 0.8746f),
                    new Quaternion(0.2487f, 0.2860f, 0.1562f, 0.9121f), new Quaternion(-0.1567f, 0.2652f, 0.0228f, 0.9511f), new Quaternion(-0.5213f, 0.1987f, -0.1102f, 0.8226f),
                    new Quaternion(0.0602f, 0.0853f, 0.0876f, 0.9907f), new Quaternion(-0.0142f, 0.0798f, 0.0736f, 0.9940f), new Quaternion(-0.2103f, 0.0632f, 0.0346f, 0.9750f),
                    new Quaternion(0.0245f, -0.2316f, 0.0738f, 0.9697f), new Quaternion(-0.0129f, -0.2343f, 0.0777f, 0.9690f), new Quaternion(-0.1502f, -0.2416f, 0.0908f, 0.9544f),
                    new Quaternion(0.3193f, 0.0795f, 0.1944f, 0.9241f), new Quaternion(0.3626f, 0.1351f, 0.0589f, 0.9202f), new Quaternion(0.3493f, 0.1172f, 0.1035f, 0.9239f) } }
        };

        /// <summary>손 뼈대에 맞는 자세: 손목 → 검지 첫 관절 자리로 가린다(2cm 안). 없으면 null(손가락은 그대로 두고 총만 손에 붙임)</summary>
        static Grip FindGrip(Transform hand, Transform index)
        {
            if (hand == null || index == null) return null;
            Vector3 l = Quaternion.Inverse(hand.rotation) * (index.position - hand.position);
            foreach (var g in Grips) if (Vector3.Distance(l, g.indexL) < 0.02f) return g;
            Debug.LogWarning($"[ShadowProtocol] 권총 쥔 자세가 없는 손 뼈대: {hand.root.name}, 검지 자리 {l}");
            return null;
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
