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
        static readonly System.Collections.Generic.List<GuardPistol> All = new System.Collections.Generic.List<GuardPistol>();
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        GuardAI guard; GuardCombat combat; NavMeshAgent agent; Animator anim;
        GuardGear gear; Transform upperArm, lowerArm, hand, chest, head; Quaternion chestSet, chestBase; readonly System.Collections.Generic.List<Light> keys = new System.Collections.Generic.List<Light>();
        /// <summary>손가락 뼈 15개(검지 · 중지 · 약지 · 새끼 · 엄지 순)와 이 손 뼈대에 맞춘 쥔 자세</summary>
        Transform[] fingers; Grip grip; Vector3[] fingerHome;
        /// <summary>손 표면을 촘촘하게 다듬은 몸 메시(GuardGear/SP_Hand_메시이름)와 쥔 모양 보정(블렌드셰이프 0)</summary>
        SkinnedMeshRenderer skin; float gripShape;
        /// <summary>시험용: 쓰는 쥔 자세 이름</summary>
        public string GripName => grip != null ? grip.name : "없음";
        /// <summary>시험용: 검지(0) · 엄지(4) 같은 손가락 끝의 총 로컬 좌표(m)</summary>
        public Vector3 TipL(int finger, float len)
        {
            if (gun == null || fingers == null || fingers[finger * 3 + 2] == null || fingers[finger * 3 + 1] == null) return Vector3.zero;
            Vector3 b = fingers[finger * 3 + 2].position, d = (b - fingers[finger * 3 + 1].position).normalized;
            return Quaternion.Inverse(gun.transform.rotation) * (b + d * len - gun.transform.position);
        }
        /// <summary>받침 손(오른손): 두 손 겨눔. 손가락 순서는 왼손과 같다</summary>
        Transform upperArm2, lowerArm2, hand2; Transform[] fingers2; Vector3[] fingerHome2; float supShape;
        // 2026-12-29 7차(Fable 검사 6번 「권총 손목 새끼 쪽 51~59도」, after3 shots_log: 받침 오른손 젖힘 35~44 · 새끼 쪽 51~59도, 사람 한계 35도):
        //  받침 손은 총에 붙인 회전 그대로인데 팔꿈치 방향이 「아래 + 오른쪽 0.15」로 고정이라 아래팔이 손과 어긋났다 →
        //  손 자리 · 회전은 그대로 두고, 팔꿈치 원 위(±SupportElbowRange도)에서 손목 세 축이 한계를 가장 덜 넘는 방향을 고른다
        public static bool SupportElbowFit = true; public static float SupportElbowRange = 75f, SupportDrop = 0.015f, SupportRoll = 12f; float supRoll;
        ArmJoints supArm; float supPoleAng; public string SupportWrist { get; private set; } = "";
        /// <summary>시험용: 받침 손이 총을 감싼 정도</summary>
        public float Support { get; private set; }
        GameObject gun; Transform muzzle;
        Light flash; LineRenderer tracer;
        float aim, nextShot, flashT, blend, kick, closeInUntil, closeInStart;
        /// <summary>2026-12-28: 겨누기를 그만두고 다가올 때, 남은 길이 이 거리(m) 넘으면 CloseInMax초까지 계속 걷는다</summary>
        const float CloseInLeft = 4f, CloseInMax = 8f;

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
                head = anim.GetBoneTransform(HumanBodyBones.Head);
                chest = anim.GetBoneTransform(HumanBodyBones.Chest); if (chest == null) chest = anim.GetBoneTransform(HumanBodyBones.Spine);
                HumanBodyBones[] fb = {
                    HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal,
                    HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal,
                    HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal,
                    HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal,
                    HumanBodyBones.LeftThumbProximal, HumanBodyBones.LeftThumbIntermediate, HumanBodyBones.LeftThumbDistal };
                fingers = new Transform[fb.Length];
                skin = GuardHands.Apply(gameObject); bool all = true;
                for (int i = 0; i < fb.Length; i++) { fingers[i] = anim.GetBoneTransform(fb[i]); if (fingers[i] == null) all = false; }
                var fb2 = System.Array.ConvertAll(fb, b => (HumanBodyBones)System.Enum.Parse(typeof(HumanBodyBones), b.ToString().Replace("Left", "Right")));
                upperArm2 = anim.GetBoneTransform(HumanBodyBones.RightUpperArm); lowerArm2 = anim.GetBoneTransform(HumanBodyBones.RightLowerArm); hand2 = anim.GetBoneTransform(HumanBodyBones.RightHand);
                fingers2 = System.Array.ConvertAll(fb2, b => anim.GetBoneTransform(b)); fingerHome2 = System.Array.ConvertAll(fingers2, f => f != null ? f.localPosition : Vector3.zero);
                if (System.Array.IndexOf(fingers2, null) >= 0 || hand2 == null || lowerArm2 == null || upperArm2 == null) fingers2 = null;
                grip = all ? FindGrip(hand, fingers[0]) : null;
                if (grip != null)
                {
                    fingerHome = System.Array.ConvertAll(fingers, x => x.localPosition);
                }
            }
        }

        // ---------------- 총 만들기 ----------------
        // 총 로컬 = +Z 총구, +Y 위. 크기는 콤팩트 9mm 실물 치수 × 1.18(경비 손이 사람보다 커서, Tools/PistolGrip/pistol_build.py의 SC)
        static readonly Vector3 HolsterGunPos = new Vector3(-0.041f, 0.001f, 0.027f);   // 권총집 로컬: 총구 아래 · 슬라이드 앞(Tools/PistolGrip/holster.py의 GUNPOS)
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
            flash.type = LightType.Point; flash.color = new Color(1f, 0.78f, 0.45f); flash.range = 2.5f; flash.intensity = 0f; flash.shadows = LightShadows.None; // 2026-12-28 A묶음 9번 (337_1): 범위 3.5 → 2.5
            // 섬광은 기본(0) + 2 레이어를 비춰 발사 순간 총도 번쩍이게(검토 9 · 11차)
            flash.renderingLayerMask = 1 | GunLightLayerInt;
            var fhd = flash.GetComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            if (fhd == null) fhd = flash.gameObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
            fhd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)(1 | GunLightLayerInt);
            // 2026-12-28 A묶음 9번 (337_1 「총구 빛이 안개에 번져 화면 절반을 하얗게 덮음」): 섬광이 체적 안개를 비추지 않게. 단위는 예전 그대로 두고(바꾸면 밝기가 수십 배 달라질 수 있음) 기록만 남긴다
            fhd.affectsVolumetric = false;
            if (!flashUnitLogged) { flashUnitLogged = true; Debug.Log($"[ShadowProtocol] 권총 총구 섬광: 단위 {flash.lightUnit}, 세기 {MuzzleFlashIntensity}, 범위 {flash.range} m, 체적 안개 비춤 끔"); }
            // 총 전용 보조광 둘: 총 양옆 위에서 비춰 옆면 · 윗면이 읽히게. 레이어 2만 → 경비 몸 · 주변은 안 비춤
            foreach (float sx in new[] { -1f, 1f, 0f }) // 0 = 윗면
            {
                var kg = new GameObject("GunKey"); kg.transform.SetParent(body.transform, false); kg.transform.localPosition = sx == 0f ? new Vector3(0f, 0.5f, 0.02f) : new Vector3(0.36f * sx, 0.03f, 0.06f);
                var key = kg.AddComponent<Light>(); key.type = LightType.Point; key.range = 1.4f; key.shadows = LightShadows.None; key.color = new Color(1f, 0.97f, 0.92f);
                key.lightUnit = UnityEngine.Rendering.LightUnit.Candela; key.intensity = GunKeyCandela; keys.Add(key); key.renderingLayerMask = GunLightLayerInt;
                var khd = kg.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>();
                khd.lightlayersMask = (UnityEngine.Rendering.HighDefinition.RenderingLayerMask)GunLightLayerInt; khd.affectsVolumetric = false; key.shapeRadius = 0.15f; // 점 조명이면 방아쇠울 안쪽 · 윗모서리에 흰 띠가 뜬다. 반사를 끄면(affectSpecular) 총이 통째로 새까매진다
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
        const float MuzzleFlashIntensity = 1500f; // 2026-12-28 A묶음 9번: 5000 → 1500
        static bool flashUnitLogged;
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
            // 2026-12-25 Fable 평가 「경보 100%인데 4m 앞 경비가 20초 안 다가옴」: 겨누는 중 유지 거리 3.5m 때문에 4m 앞에서 서서 겨누기만 했다
            // → 유지는 4.5m까지, 그리고 6초 넘게 겨눴는데 8m 안이면 총을 넣고 3초 동안 다가온다(근접전으로)
            // 2026-12-28 Fable 10차 335_1: 다가오는 3초가 끝나도 남은 길이 CloseInLeft m 넘게 남았으면 CloseInMax초까지 계속 걷는다(돌아오는 길 중간에 다시 서서 겨누지 않게)
            if (Time.time < closeInUntil) return false;
            if (closeInStart > 0f && Time.time < closeInStart + CloseInMax && agent != null && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance > CloseInLeft) return false;
            closeInStart = 0f;
            // 2026-12-28 Fable 10차 335_1 「8m 옆 출입문을 두고 울타리 너머에서 쳐다보며 총만 쏨」: 사이가 막혔어도 걸어서 돌아오는 길이 있으면(GuardAI.DetourWalk) 겨누지 않고 그 길로 온다
            if (guard.DetourWalk) return false;
            // 2026-12-26 Fable 4차 9번 「경보 100%인데 10m 경비가 10초 넘게 안 다가옴」: 8m 밖이면 4초만 겨누고 다가온다(8m 안은 예전대로 6초)
            if (aim > (d < 8f ? 6f : 4f)) { closeInUntil = Time.time + 3f; closeInStart = Time.time; return false; }
            // 2026-12-27 Fable 9차 2번 「경비 2명이 문틀에 겹쳐 들어오지 않고 멀리서 총만 쏨」(본판/밤1/48): 1.5m 안에 먼저 겨눈 동료가 있으면 나는 총을 넣고 다가온다(한 무리에 총은 하나)
            if (aim <= 0f)
                foreach (var o in All)
                {
                    if (o == this || o == null || o.aim <= 0f || o.guard == null || o.guard.IsKnockedOut) continue;
                    Vector3 od = o.transform.position - transform.position; od.y = 0f;
                    if (od.sqrMagnitude < 1.5f * 1.5f) return false;
                }
            // 2026-12-27 1차 실행판 확인 1/39_3 · 1/42_4: 철망 너머로 보이는데 걸어서 닿지 못하면(GuardAI.AcrossBarrier) 가까워도 쏜다
            if (guard.AcrossBarrier) return d <= MaxRange;
            return d >= (aim > 0f ? MinRange - 0.5f : MinRange) && d <= MaxRange; // 겨누는 중이면 조금 가까워져도 유지
        }

        void Update()
        {
            if (gun == null) { if (Time.frameCount % 15 == 0) BuildGun(); if (gun == null) return; } // 장비(권총집)가 붙은 뒤에 만든다
            if (flashT > 0f) { flashT -= Time.deltaTime; if (flashT <= 0f) { flash.intensity = 0f; tracer.enabled = false; } }
            bool want = WantsAim(out Vector3 target);
            blend = Mathf.MoveTowards(blend, want ? 1f : 0f, Time.deltaTime * 2.2f); // 뽑아 겨누기까지 0.45초
            kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 6f);
            bool drawn = blend > ReachEnd && !guard.IsKnockedOut;
            if (gun.activeSelf != drawn) { if (drawn) VarcoSound.PlayAt("pistol_draw", gun.transform.position, 0.6f, 1f, 14f); gun.SetActive(drawn); if (holsterGun != null) holsterGun.SetActive(!drawn); }
            if (!want) { if (aim > 0f && agent != null && agent.isOnNavMesh) agent.isStopped = false; aim = 0f; return; } // 겨누기를 그만두면 다시 쫓는다
            // 겨누는 동안 선다 · 몸을 돌린다
            Vector3 f = target - transform.position; f.y = 0f;
            if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(f), 360f * Time.deltaTime);
            if (agent != null && agent.isOnNavMesh) agent.isStopped = true;
            aim += Time.deltaTime;
            // 2026-12-28 「경비가 쏘게」: 총구 → 가슴 사이가 벽 · 바닥판 · 상자 모서리에 가리면 쏘지 않고 겨눈 채 기다린다(예전엔 쏘고 빗나감). 철망 경계(Bound_)는 지나간다
            if (aim >= AimTime && Time.time >= nextShot && GuardCombat.TurnFree && muzzle != null && PlayerCombat.Instance != null && ShotClear(muzzle.position, target, PlayerCombat.Instance, transform)) Fire(target); // 2026-12-26 Fable 4차 1번: 봉 경비와 차례를 나눈다
        }

        void Fire(Vector3 target)
        {
            nextShot = Time.time + Cooldown;
            GuardCombat.TookTurn();
            Shots++;
            var pc = PlayerCombat.Instance;
            Vector3 from = muzzle.position;
            float d = Vector3.Distance(from, target);
            float chance = Mathf.Lerp(0.6f, 0.25f, Mathf.InverseLerp(MinRange, MaxRange, d));
            var pl = pc.GetComponent<PlayerController>();
            if (pl != null && pl.IsCrouching) chance *= 0.6f;
            if (pl != null && pl.IsRunning) chance *= 0.7f;
            // 사이에 벽이 있으면 맞지 않는다
            bool clear = ShotClear(from, target, pc, transform);
            bool hit = clear && Random.value < chance;
            Vector3 end = hit ? target : target + Random.insideUnitSphere * 0.9f + (target - from).normalized * 3f;
            tracer.SetPosition(0, from); tracer.SetPosition(1, end); tracer.enabled = true;
            flash.intensity = MuzzleFlashIntensity; flashT = 0.06f; kick = 1f; // 2026-12-27 1차 실행판 확인 3/24_2 「총구 섬광이 화면 가운데를 크게 하얗게 덮음」: 60000 · 6m → 5000 · 3.5m(방 하나를 하얗게 날리지 않고 총 둘레만 번쩍)
            PlayShot(from);
            NoiseSystem.Emit(transform.position, 25f, gameObject);
            if (hit && pc.TakeShot(combat, Damage, transform.position)) { Hits++; HitsBy++; } // 무적 · 연출 중이라 무시된 탄은 세지 않는다(2026-12-18 검토)
            ShotsBy++;
        }

        static float lastShotSound = -9f;
        /// <summary>반자동 권총 한 발씩: 직전과 다른 녹음, 여러 경비가 겹쳐 쏴도 0.28초보다 붙어 나지 않게(기관총처럼 들리지 않게, 2026-12-19 사용자)</summary>
        static void PlayShot(Vector3 from)
        {
            if (lastShotSound > Time.time) lastShotSound = -9f; // 장면을 다시 불러온 뒤
            float wait = Mathf.Max(0f, lastShotSound + 0.28f - Time.time);
            lastShotSound = Time.time + wait;
            if (wait > 0f) VarcoSound.PlayAtDelayed("pistol_shot", from, wait, 1f, 4f, 60f);
            else VarcoSound.PlayAt("pistol_shot", from, 1f, 4f, 60f, 0.03f);
            VarcoSound.PlayAtDelayed("shell_drop", from + Vector3.down * 1.2f, wait + Random.Range(0.45f, 0.6f), 0.35f, 1f, 9f);
        }

        /// <summary>쏜 탄이 주인공까지 가는가: 벽에 막히면 안 맞는다. 철망 자리의 보이지 않는 경계벽(이름 Bound_)은 탄이 지나간다(2026-12-27 1차 실행판 확인 1/39_3)</summary>
        static bool ShotClear(Vector3 a, Vector3 b, PlayerCombat pc, Transform shooter)
        {
            Vector3 d = b - a; float len = d.magnitude;
            if (len < 0.01f) return true;
            var hs = Physics.RaycastAll(a, d / len, len, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hs, (x, y) => x.distance.CompareTo(y.distance));
            foreach (var h in hs)
            {
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(pc.transform.root)) return true; // 먼저 주인공에 닿음
                if (h.collider.name.StartsWith("Bound_") || h.collider.transform.IsChildOf(shooter)) continue; // 철망 경계 · 쏜 경비 자신
                return false;
            }
            return true;
        }

        static bool LineHitsPlayer(Vector3 a, Vector3 b, PlayerCombat pc)
        {
            return Physics.Linecast(a, b, out RaycastHit h, ~0, QueryTriggerInteraction.Ignore) && h.collider != null && h.collider.transform.IsChildOf(pc.transform.root);
        }

        /// <summary>뽑는 동작에서 빈손이 허리로 가는 구간의 끝(이때 총이 권총집에서 손으로 옮겨 온다)</summary>
        const float ReachEnd = 0.4f;

        const float ArmReach = 0.95f;
        /// <summary>시험용: 겨눌 때 왼팔을 편 정도(1 = 완전히 폄)</summary>
        public float AimReach { get; private set; }
        /// <summary>어깨 기준 o에서 dir로 얼마나 가면 어깨와의 거리가 R이 되나(안 닿으면 -1)</summary>
        static float Along(Vector3 o, Vector3 dir, float R) { float b = Vector3.Dot(o, dir), d = b * b - o.sqrMagnitude + R * R; return d > 0f ? Mathf.Sqrt(d) - b : -1f; }

        void LateUpdate()
        {
            if (blend <= 0.01f || upperArm == null || lowerArm == null || hand == null || gun == null || guard.IsKnockedOut) { LookUpUnarmed(); OpenHand(); return; }
            var pc = PlayerCombat.Instance;
            if (pc == null) return;
            aimUp = Mathf.MoveTowards(aimUp, UpAngle(pc), AimUpRate * Time.deltaTime); // 2026-12-28 파쿠르 「경비가 쏘게」: 위 주인공을 올려다보며 겨눈다
            float w = Mathf.SmoothStep(0f, 1f, blend / ReachEnd), e = Mathf.SmoothStep(0f, 1f, (blend - ReachEnd) / (1f - ReachEnd));
            Stance(e); TurnBody(w, e); if (gear == null) gear = GetComponent<GuardGear>(); if (gear != null) gear.HoldLow(w);
            Vector3 target = pc.transform.position + Vector3.up * 1.2f, sh = upperArm.position;
            float arm = Vector3.Distance(sh, lowerArm.position) + Vector3.Distance(lowerArm.position, hand.position);
            // 겨눈 손목 자리: 가늠자가 눈 → 목표 선 위에 오게 하고, 그 선을 따라 두 팔을 거의 다 뻗는다
            Vector3 eye = (head != null ? head.position : sh + transform.right * 0.2f + Vector3.up * 0.15f) + Vector3.up * (grip != null && grip.name.StartsWith("감독관") ? 0.145f : 0.06f) + transform.forward * 0.08f - transform.right * 0.02f;
            Vector3 dir = (target - eye).normalized;
            Quaternion aim0 = Quaternion.LookRotation(dir, Vector3.up);
            Vector3 at0 = eye - Vector3.up * 0.032f - (grip != null ? aim0 * Quaternion.Inverse(grip.gunRot) * grip.gunPos : Vector3.zero), os = at0 - sh;
            // 두 팔을 거의 편다(팔길이의 95% = 팔꿈치 약 145도). 받침 팔도 닿아야 하니 두 팔 가운데 먼저 다 펴지는 쪽에서 멈춘다
            float ext = Along(os, dir, arm * ArmReach);
            if (grip != null && grip.sup != null && upperArm2 != null && hand2 != null)
            {
                Vector3 s2 = upperArm2.position, sup0 = at0 + aim0 * (Quaternion.Inverse(grip.gunRot) * grip.gunPos - Quaternion.Inverse(grip.supRot) * grip.supPos); // 총이 at0에 있을 때 받침 손목
                float arm2 = Vector3.Distance(s2, lowerArm2.position) + Vector3.Distance(lowerArm2.position, hand2.position), e2 = Along(sup0 - s2, dir, arm2 * 0.93f);
                if (e2 > 0f) ext = Mathf.Min(ext, e2);
            }
            Vector3 at = ext > 0f ? at0 + dir * ext : sh + (target - sh).normalized * (arm * ArmReach);
            AimReach = Vector3.Distance(at, sh) / arm;
            float cam = Camera.main != null ? Vector3.Distance(Camera.main.transform.position, gun.transform.position) : 3f;
            LightFor(cam);
            // 총을 잡는 자리: 꽂힌 총을 쥔 손목. 뽑을 때는 위로 빼낸 다음 앞으로 뻗는다(휘어진 길)
            Quaternion waistR = holsterGun.transform.rotation;
            Vector3 waist = holsterGun.transform.position;
            if (grip != null) waist -= waistR * Quaternion.Inverse(grip.gunRot) * grip.gunPos;
            Vector3 up = waist + transform.forward * 0.27f + transform.right * 0.02f; up.y = Mathf.Max(waist.y + 0.12f, sh.y - 0.20f); // 가슴 앞: 어깨에서 26cm 아래(더 높으면 팔이 다 접힌다)
            Quaternion aimR = Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(-7f * kick, 0f, 0f);
            Vector3 path = Vector3.Lerp(Vector3.Lerp(waist, up, e), Vector3.Lerp(up, at - dir * (0.02f * kick), e), e);
            float bulge = Mathf.Sin(Mathf.PI * Mathf.Clamp01(e / 0.7f)); path += -transform.right * (0.065f * bulge); // 허리에서 바깥으로 돌아 나온다(앞에 찬 무전기를 총이 뚫지 않게)
            Vector3 wrist = Vector3.Lerp(hand.position, path, w);
            Quaternion handR = hand.rotation, gunR = Quaternion.Slerp(waistR, aimR, Mathf.SmoothStep(0f, 1f, (e - 0.10f) / 0.32f)); // 권총집에서 곧게 빼자마자 총구를 앞으로 눕힌다(가슴 앞에서 이미 앞을 본다)
            // 팔꿈치: 허리에서는 뒤 · 바깥, 겨눌 때는 아래 · 바깥
            BendArm(wrist, Vector3.Lerp(-transform.forward * 0.8f + Vector3.down * 1.1f, Vector3.down - transform.right * 0.40f, Mathf.SmoothStep(0f, 1f, (e - 0.08f) / 0.34f))); // 뽑아 올리는 동안 팔꿈치는 뒤에 남는다
            if (grip == null)
            {   // 쥔 자세가 없는 손 뼈대: 총만 손 앞에 똑바로 붙인다
                gun.transform.SetPositionAndRotation(hand.position + gunR * new Vector3(0f, 0.05f, 0.1f), gunR);
                return;
            }
            // 손목을 돌려 총이 목표를 똑바로 겨누게 하고, 총은 손에 붙어 따라간다. 손가락은 맞춰 둔 자세로
            Quaternion hr = hand.rotation = Quaternion.Slerp(handR, gunR * Quaternion.Inverse(grip.gunRot), w);
            ShareTwist(upperArm, lowerArm, hand, w); hr = hand.rotation;
            gun.transform.SetPositionAndRotation(hand.position + hr * grip.gunPos, hr * grip.gunRot);
            // 손가락 뼈 자리도 옮긴다: 중무장은 중지 뼈가 손바닥 쪽으로 14mm 치우쳐 있어 제자리에서 굽히면 마디가 튀어나온다
            for (int i = 0; i < fingers.Length; i++)
            {
                Vector3 home = fingers[i].parent.TransformPoint(fingerHome[i]);
                fingers[i].SetPositionAndRotation(Vector3.Lerp(home, hand.position + hr * grip.fingerPos[i], w), Quaternion.Slerp(fingers[i].rotation, hr * grip.fingers[i], w));
            }
            Shape(w);
            SupportHand(Mathf.SmoothStep(0f, 1f, (blend - 0.48f) / 0.34f));
            if (gear != null)
            {   // 오른손이 봉을 쥔 채 허리 고리로 가져가 꽂고, 놓은 다음 총으로 온다(봉만 옮기면 사라진 것처럼 보였다)
                float s = Mathf.SmoothStep(0f, 1f, (blend - 0.06f) / 0.28f), hold = s * (1f - Mathf.SmoothStep(0f, 1f, (blend - 0.38f) / 0.14f));
                if (hold > 0f && upperArm2 != null) { Quaternion q = hand2.rotation; if (blend < 0.37f) gear.Stow(0.0001f); BendArm(upperArm2, lowerArm2, hand2, hand2.position + Vector3.ClampMagnitude(gear.StowDelta, 0.5f) * hold, -transform.forward + transform.right * 0.6f); hand2.rotation = q; }
                gear.Stow(s); // 봉은 오른손의 자식이라 손을 다 옮긴 뒤에 고리 자리로
            }
        }

        Transform hips; Transform[] legs; Quaternion[] legBase; Vector3 hipsSet, hipsBase; Quaternion hipsRot; float stance; const float HipLean = 8f; // 골반부터 앞으로 숙인다(등만 굽히면 얼굴이 총에 붙는다)
        /// <summary>사격 자세: 허리를 5cm 낮추고 왼발은 뒤, 오른발은 앞으로 벌려 무릎을 굽힌다(꼿꼿이 서서 쏘는 모습 방지). 걷는 중에는 풀린다</summary>
        void Stance(float e)
        {
            if (hips == null)
            {
                hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                legs = new[] { anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg), anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg), anim.GetBoneTransform(HumanBodyBones.LeftFoot), anim.GetBoneTransform(HumanBodyBones.RightUpperLeg), anim.GetBoneTransform(HumanBodyBones.RightLowerLeg), anim.GetBoneTransform(HumanBodyBones.RightFoot) };
                legBase = new Quaternion[6];
            }
            if (hips == null || System.Array.IndexOf(legs, null) >= 0) return;
            bool moving = agent != null && agent.enabled && agent.velocity.sqrMagnitude > 0.04f;
            stance = Mathf.MoveTowards(stance, moving ? 0f : e, Time.deltaTime * 4f);
            if (hips.localPosition == hipsSet) { hips.localPosition = hipsBase; hips.localRotation = hipsRot; for (int i = 0; i < 6; i++) legs[i].localRotation = legBase[i]; } // 애니메이션이 안 돈 프레임에 겹쳐 내려가지 않게
            hipsBase = hips.localPosition; hipsRot = hips.localRotation; for (int i = 0; i < 6; i++) legBase[i] = legs[i].localRotation;
            if (stance > 0f)
            {
                Vector3 fl = legs[2].position, fr = legs[5].position, f = transform.forward, r = transform.right; Quaternion ql = legs[2].rotation, qr = legs[5].rotation;
                float l0 = Vector3.Dot(fl - transform.position, f), r0 = Vector3.Dot(fr - transform.position, f); // 발 앞뒤 자리를 고정값으로: 왼발 -14cm, 오른발 +16cm
                fl += f * ((-0.14f - l0) * stance); fr += f * ((0.16f - r0) * stance);
                hips.position += (Vector3.down * (grip != null && grip.name.StartsWith("감독관") ? 0.05f : 0.015f) + f * 0.02f) * stance; hips.rotation = Quaternion.AngleAxis(HipLean * stance, transform.right) * hips.rotation;
                BendArm(legs[0], legs[1], legs[2], fl, f - r * 0.25f); BendArm(legs[3], legs[4], legs[5], fr, f + r * 0.25f);
                legs[2].rotation = ql; legs[5].rotation = qr;
            }
            hipsSet = hips.localPosition;
        }

        /// <summary>상체: 잡을 때 왼쪽 어깨를 뒤로, 겨눌 때 왼쪽 어깨를 앞으로 틀고 살짝 숙인다. 머리는 앞을 보며 총 쪽으로 기운다</summary>
        Transform[] clav; Quaternion[] clavSet, clavBase; const float ClavForward = 27f, ClavUp = 7f, ClavBack = 16f, ClavDown = 9f;
        /// <summary>2026-12-28 올려다보며 겨누기: 각 상한(°) · 따라가는 빠르기(°/초) · 가슴이 맡는 몫(최대 ChestUpMax°, 척추 펴기 한계 약 30°) · 머리가 맡는 몫(나머지는 눈)</summary>
        public const float AimUpMax = 70f, AimUpRate = 120f, ChestUpShare = 0.4f, ChestUpMax = 28f, HeadUpShare = 0.75f;
        float aimUp;
        /// <summary>시험용: 지금 올려다보는 각(°)</summary>
        public float AimUp => aimUp;

        /// <summary>눈 → 목표(주인공 발 + 1.2m)를 올려다보는 각(0 ~ AimUpMax°)</summary>
        float UpAngle(PlayerCombat pc)
        {
            Vector3 tg = pc.transform.position + Vector3.up * 1.2f, ey = head != null ? head.position : transform.position + Vector3.up * 1.62f;
            float hz = new Vector2(tg.x - ey.x, tg.z - ey.z).magnitude;
            return Mathf.Clamp(Mathf.Atan2(tg.y - ey.y, Mathf.Max(hz, 0.3f)) * Mathf.Rad2Deg, 0f, AimUpMax);
        }

        /// <summary>2026-12-28: 총을 뽑기 전 — 주인공이 보이는 동안(의심이 오르는 중 · 경보 직후) 고개를 든다(머리 HeadUpShare · θ, 초당 AimUpRate°). 이 스크립트(970)가 경비 머리를 마지막에 돌린다</summary>
        void LookUpUnarmed()
        {
            var pc = PlayerCombat.Instance;
            bool look = pc != null && guard != null && !guard.IsKnockedOut && guard.CanSeePlayer && (guard.Suspicion > 0f || guard.State == GuardState.Alert);
            aimUp = Mathf.MoveTowards(aimUp, look ? UpAngle(pc) : 0f, AimUpRate * Time.deltaTime);
            if (aimUp > 0.01f && head != null && !guard.IsKnockedOut) head.rotation = Quaternion.AngleAxis(-aimUp * HeadUpShare, transform.right) * head.rotation;
        }

        void TurnBody(float w, float e)
        {
            if (chest == null) return;
            if (chest.localRotation == chestSet) chest.localRotation = chestBase; // 애니메이션이 이번 프레임에 안 돌았으면 겹쳐 틀지 않는다
            chestBase = chest.localRotation;
            Quaternion hr = head != null ? head.rotation : Quaternion.identity;
            chest.rotation = Quaternion.AngleAxis(Mathf.Lerp(-26f * w, -4f, e), Vector3.up) * Quaternion.AngleAxis(Mathf.Lerp(22f * w, grip != null && grip.name.StartsWith("감독관") ? 20f : 19f, e) - Mathf.Min(aimUp * ChestUpShare, ChestUpMax) * e, transform.right) * Quaternion.AngleAxis(13f * w * (1f - e), transform.forward) * chest.rotation; // 잡을 때 권총집 쪽으로 기운다
            chestSet = chest.localRotation;
            // 겨눌 때 두 어깨를 앞 · 위로 내민다(실제 사격 자세 기준 사진): 받침 팔꿈치를 굽혀 내려도 총이 몸 쪽으로 물러나지 않는다. 총을 잡고 봉을 꽂는 동안은 뒤 · 아래로 돌려 위팔만 꺾이지 않게(소매 부풂 방지)
            if (clav == null) { clav = new[] { anim.GetBoneTransform(HumanBodyBones.LeftShoulder), anim.GetBoneTransform(HumanBodyBones.RightShoulder) }; clavSet = new Quaternion[2]; clavBase = new Quaternion[2]; }
            for (int i = 0; i < 2; i++)
            {
                if (clav[i] == null) continue; if (clav[i].localRotation == clavSet[i]) clav[i].localRotation = clavBase[i];
                clavBase[i] = clav[i].localRotation; float sd = i == 0 ? 1f : -1f;
                clav[i].rotation = Quaternion.AngleAxis((ClavForward * e - ClavBack * w * (1f - e)) * sd, Vector3.up) * Quaternion.AngleAxis((ClavDown * w * (1f - e) - ClavUp * e) * sd, transform.forward) * clav[i].rotation; clavSet[i] = clav[i].localRotation;
            }
            if (head != null) head.rotation = Quaternion.AngleAxis(-16f * w * (1f - e), Vector3.up) * Quaternion.AngleAxis(15f * w * (1f - e) - aimUp * HeadUpShare, transform.right) * Quaternion.AngleAxis(6f * e, transform.forward) * Quaternion.AngleAxis(-HipLean * stance, transform.right) * hr; // 잡는 동안 시선이 잠깐 권총집 쪽으로 내려간다
        }

        /// <summary>총 조명을 보는 거리에 맞춘다: 가까이는 1배, 멀리서는 총 윤곽이 어둠에 묻히지 않게 5배. 시험 사진은 사진 카메라 거리로 다시 부른다</summary>
        public void LightFor(float camDist) { foreach (var k in keys) if (k != null) k.intensity = GunKeyCandela * Mathf.Lerp(1f, 8f, Mathf.InverseLerp(3f, 9f, camDist)); }

        void Shape(float w) { if (skin == null || Mathf.Approximately(w, gripShape)) return; gripShape = w; skin.SetBlendShapeWeight(0, w * 100f); }

        void ShapeSupport(float w) { if (skin == null || skin.sharedMesh.blendShapeCount < 2 || Mathf.Approximately(w, supShape)) return; supShape = w; skin.SetBlendShapeWeight(1, w * 100f); }
        /// <summary>시험용: 받침 손목이 맞춘 자리에서 벗어난 거리(m)</summary>
        public float SupportGap { get; private set; }

        /// <summary>오른손으로 총 쥔 왼손을 감싼다(r = 0 팔 내림, 1 감쌈). 봉은 그 전에 허리 고리에 꽂혀 있다</summary>
        void SupportHand(float r)
        {
            Support = r; if (r <= 0f || fingers2 == null || grip == null || grip.sup == null) { ShapeSupport(0f); return; }
            Quaternion hq = gun.transform.rotation * Quaternion.Inverse(grip.supRot), from = hand2.rotation; Vector3 wr = gun.transform.position - hq * grip.supPos;
            // 허리에서 총까지 몸 앞으로 살짝 휘어 올라온다
            Vector3 p0 = hand2.position, c = Vector3.Lerp(p0, wr, 0.5f) + transform.forward * 0.06f - Vector3.up * 0.05f;
            Vector3 tgt = Vector3.Lerp(Vector3.Lerp(p0, c, r), Vector3.Lerp(c, wr, r), r), pole = Vector3.down + transform.right * 0.15f;
            Quaternion hrot = Quaternion.Slerp(from, hq, Mathf.SmoothStep(0f, 1f, r * 1.4f));
            if (SupportElbowFit && r > 0.05f)
            {
                if (supArm == null) supArm = ArmJoints.Build(anim, true);
                if (supArm != null)
                {
                    Vector3 dd = (tgt - upperArm2.position).normalized, b0 = Vector3.ProjectOnPlane(pole, dd).normalized;
                    if (gear != null && gear.SupportHanded)
                    {   // 8차 3번: 조끼만 새 찾기
                        Quaternion u0 = upperArm2.rotation, l0 = lowerArm2.rotation; float best = 0f, bestRoll = 0f, bc = float.MaxValue;
                        // 8차 3번(Fable 7차: 받침 손목 새끼 쪽 41 · 뒤침 84 · 젖힘 50 → 30 · 70 · 40 이하): 손을 1.5cm 내리고, 팔꿈치 돌림과 총열 축 손 굴림(±12도)을 함께 찾는다
                        bool v8 = gear != null && gear.SupportHanded; float rollR = v8 ? SupportRoll : 0f; // 17:07 after5: 중무장에도 쓰니 받침손이 총 아래로 비틀림(팔꿈치 −75 · 굴림 −12 둘 다 끝) → 조끼만
                        Vector3 bar = muzzle != null ? muzzle.parent.forward : gun.transform.forward; Vector3 tgtD = tgt - Vector3.up * ((v8 ? SupportDrop : 0f) * r);
                        for (float roll = -rollR; roll <= rollR + 0.01f; roll += Mathf.Max(0.5f, rollR * 0.5f))
                        {
                            Quaternion hqR = Quaternion.AngleAxis(roll, bar) * hq; Quaternion hrR = Quaternion.Slerp(from, hqR, Mathf.SmoothStep(0f, 1f, r * 1.4f)); Vector3 tR = tgtD + (gun.transform.position - hqR * grip.supPos - wr) * r;
                            Vector3 ddR = (tR - upperArm2.position).normalized, bR = Vector3.ProjectOnPlane(pole, ddR).normalized;
                            for (float ang = -SupportElbowRange; ang <= SupportElbowRange + 0.01f; ang += 7.5f)
                            {
                                BendArm(upperArm2, lowerArm2, hand2, tR, Quaternion.AngleAxis(ang, ddR) * bR);
                                if (supArm.Measure(hrR, out ArmJoints.Angles A)) { float ex = Mathf.Max(0f, A.flex - 40f) + Mathf.Max(0f, -A.flex - 40f) + Mathf.Max(0f, A.dev - 30f) + Mathf.Max(0f, -A.dev - 20f) + Mathf.Max(0f, Mathf.Abs(A.pron) - 70f); float cf = A.flex / 40f, cd = A.dev / (A.dev >= 0f ? 30f : 20f), cp = A.pron / 70f; float cst = v8 ? A.Excess * 10f + ex * 5f + (cf * cf + cd * cd + cp * cp) * 10f + Mathf.Abs(ang) * 0.01f + Mathf.Abs(roll) * 0.05f : A.Excess * 5f + (Mathf.Pow(A.flex / (A.flex >= 0f ? ArmJoints.FlexMax : ArmJoints.ExtMax), 2f) + Mathf.Pow(A.dev / (A.dev >= 0f ? ArmJoints.UlnarMax : ArmJoints.RadialMax), 2f) + Mathf.Pow(A.pron / ArmJoints.TwistMax, 2f)) * 10f + Mathf.Abs(ang) * 0.01f; /* 중무장: 7차 2판 비용과 같은 식 */ if (cst < bc) { bc = cst; best = ang; bestRoll = roll; } }
                                upperArm2.rotation = u0; lowerArm2.rotation = l0;
                            }
                        }
                        supPoleAng = Mathf.MoveTowardsAngle(supPoleAng, best * r, 360f * Time.deltaTime); // 한 프레임에 튀지 않게
                        supRoll = Mathf.MoveTowards(supRoll, bestRoll * r, 120f * Time.deltaTime);
                        hq = Quaternion.AngleAxis(supRoll, bar) * hq; Vector3 wr2 = gun.transform.position - hq * grip.supPos; tgt = tgtD + (wr2 - wr) * r; wr = wr2;
                        hrot = Quaternion.Slerp(from, hq, Mathf.SmoothStep(0f, 1f, r * 1.4f));
                        dd = (tgt - upperArm2.position).normalized; b0 = Vector3.ProjectOnPlane(pole, dd).normalized;
                        pole = Quaternion.AngleAxis(supPoleAng, dd) * b0;
                    }
                    else
                    {   // 9차: 중무장은 7차판(16:04:45) 줄 그대로 — 8차가 중무장 받침손을 총 아래로 비틀었다(after5/중무장_권총조준)
                        Quaternion u0 = upperArm2.rotation, l0 = lowerArm2.rotation; float best = 0f, bc = float.MaxValue;
                        for (float ang = -SupportElbowRange; ang <= SupportElbowRange + 0.01f; ang += 7.5f)
                        {
                            BendArm(upperArm2, lowerArm2, hand2, tgt, Quaternion.AngleAxis(ang, dd) * b0);
                            if (supArm.Measure(hrot, out ArmJoints.Angles A)) { float cf = A.flex / (A.flex >= 0f ? ArmJoints.FlexMax : ArmJoints.ExtMax), cd = A.dev / (A.dev >= 0f ? ArmJoints.UlnarMax : ArmJoints.RadialMax), cp = A.pron / ArmJoints.TwistMax; float cst = A.Excess * 5f + (cf * cf + cd * cd + cp * cp) * 10f + Mathf.Abs(ang) * 0.01f; /* 2판: 초과만 줄이면 뒤침 83도로 몰렸다(after4/시험/조끼_권총조준) */ if (cst < bc) { bc = cst; best = ang; } }
                            upperArm2.rotation = u0; lowerArm2.rotation = l0;
                        }
                        supPoleAng = Mathf.MoveTowardsAngle(supPoleAng, best * r, 360f * Time.deltaTime); // 한 프레임에 튀지 않게
                        pole = Quaternion.AngleAxis(supPoleAng, dd) * b0;
                    }
                }
            }
            BendArm(upperArm2, lowerArm2, hand2, tgt, pole);
            hand2.rotation = hrot; ShareTwist(upperArm2, lowerArm2, hand2, r);
            if (supArm != null && supArm.Measure(out ArmJoints.Angles Aw)) SupportWrist = $"받침 손목 {Aw} 팔꿈치 돌림 {supPoleAng:0}도 손 굴림 {supRoll:0}도 내림 {(gear != null && gear.SupportHanded ? SupportDrop * 100f : 0f):0.0}cm";
            for (int i = 0; i < fingers2.Length; i++)
            {
                Vector3 home = fingers2[i].parent.TransformPoint(fingerHome2[i]);
                fingers2[i].SetPositionAndRotation(Vector3.Lerp(home, hand2.position + hand2.rotation * grip.supP[i], r), Quaternion.Slerp(fingers2[i].rotation, hand2.rotation * grip.sup[i], r));
            }
            ShapeSupport(r); SupportGap = Vector3.Distance(hand2.position, wr);
        }

        /// <summary>총을 안 들면 손가락 뼈 자리 · 손 모양을 되돌린다(애니메이션은 뼈 회전만 쓴다)</summary>
        void OpenHand()
        {
            if (gear != null) gear.Stow(0f);
            if (Support > 0f || supShape > 0f) { Support = 0f; ShapeSupport(0f); if (fingers2 != null) for (int i = 0; i < fingers2.Length; i++) fingers2[i].localPosition = fingerHome2[i]; }
            if (grip == null || gripShape <= 0f) return;
            for (int i = 0; i < fingers.Length; i++) fingers[i].localPosition = fingerHome[i];
            Shape(0f);
        }

        /// <summary>손목을 돌린 각이 팔꿈치 한곳에 몰리면 살이 사탕 껍질처럼 졸아든다 → 뼈대 원래 자세를 기준으로 위팔 · 팔꿈치 · 손목에 나눈다. 손 자리 · 회전은 그대로</summary>
        void ShareTwist(Transform up, Transform low, Transform hd, float k)
        {
            if (skin == null || k <= 0f) return; var b = skin.bones; int u = System.Array.IndexOf(b, up), l = System.Array.IndexOf(b, low), h = System.Array.IndexOf(b, hd); if (u < 0 || l < 0 || h < 0) return;
            if (binds == null) binds = skin.sharedMesh.bindposes;
            Quaternion lr = (binds[u] * binds[l].inverse).rotation, hl = (binds[l] * binds[h].inverse).rotation, hand0 = hd.rotation, u0 = up.rotation, l0 = low.rotation; Vector3 a = (low.position - up.position).normalized, f = (hd.position - low.position).normalized, hp = hd.position;
            Vector3 axis = low.InverseTransformPoint(hp).normalized;
            Quaternion q = u0 * lr; q = Quaternion.FromToRotation(q * axis, f) * q;                                  // 비틀림 없는 아래팔
            Quaternion d = hand0 * Quaternion.Inverse(q * hl); float t = 2f * Mathf.Rad2Deg * Mathf.Atan2(Vector3.Dot(new Vector3(d.x, d.y, d.z), f), d.w); t = Mathf.DeltaAngle(0f, t); // 손이 아래팔 축으로 돈 각
            Twist = t;
            up.rotation = Quaternion.AngleAxis(t * 0.25f * k, a) * u0;
            low.rotation = Quaternion.Slerp(l0, Quaternion.AngleAxis(t * 0.55f, f) * q, k); hd.rotation = hand0;
        }
        Matrix4x4[] binds;
        /// <summary>시험용: 손이 아래팔 축으로 돈 각</summary>
        public float Twist { get; private set; }

        /// <summary>왼손목이 wrist에 오도록 위팔 · 아래팔을 굽힌다. 팔꿈치는 pole 쪽</summary>
        void BendArm(Vector3 wrist, Vector3 pole) => BendArm(upperArm, lowerArm, hand, wrist, pole);
        static void BendArm(Transform upperArm, Transform lowerArm, Transform hand, Vector3 wrist, Vector3 pole)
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
        /// 손 표면 · 살 눌림은 SP_Hand_* 메시의 블렌드셰이프(final.py → 메뉴 Guard Pistol Assets).
        /// 매 프레임 어림으로 감던 방식은 엄지가 슬라이드에 걸리고 손가락이 손잡이를 뚫었다. 총 모델을 바꾸면 다시 맞춰야 한다(Tools/PistolGrip).
        /// 자리(m) · 회전은 모두 왼손 뼈 기준
        /// </summary>
        class Grip { public string name; public Vector3 indexL, gunPos; public Quaternion gunRot; public Quaternion[] fingers; public Vector3[] fingerPos; /* 받침 손: 오른손 뼈 기준 총 자리 · 회전, 손가락 */ public Vector3 supPos; public Quaternion supRot; public Quaternion[] sup; public Vector3[] supP; }
        static readonly Grip[] Grips =
        {
            new Grip { name = "중무장 경비", indexL = new Vector3(-0.0453f, 0.0922f, -0.0127f),
                gunPos = new Vector3(-0.0850f, 0.1063f, -0.0539f), gunRot = new Quaternion(-0.5316f, 0.6550f, 0.4470f, 0.2975f),
                fingers = new[] { // 검지 · 중지 · 약지 · 새끼 · 엄지, 첫 · 둘째 · 끝 마디
                    new Quaternion(-0.3506f, -0.0136f, 0.0588f, 0.9346f), new Quaternion(-0.4588f, -0.0178f, 0.0638f, 0.8861f), new Quaternion(-0.6966f, -0.0271f, 0.0722f, 0.7133f),
                    new Quaternion(-0.4596f, -0.0026f, 0.0309f, 0.8876f), new Quaternion(0.7938f, 0.0044f, -0.0484f, -0.6062f), new Quaternion(0.9821f, 0.0053f, -0.0569f, -0.1794f),
                    new Quaternion(-0.5336f, -0.0164f, 0.0626f, 0.8433f), new Quaternion(0.8027f, 0.0272f, -0.0694f, -0.5916f), new Quaternion(0.9811f, 0.0351f, -0.0650f, -0.1789f),
                    new Quaternion(-0.5107f, 0.0009f, 0.0322f, 0.8591f), new Quaternion(0.7426f, 0.0016f, -0.0430f, -0.6684f), new Quaternion(0.9254f, 0.0042f, -0.0506f, -0.3756f),
                    new Quaternion(-0.3660f, -0.4771f, 0.2647f, 0.7539f), new Quaternion(-0.3424f, -0.4567f, 0.3022f, 0.7635f), new Quaternion(-0.5112f, -0.5902f, -0.0327f, 0.6239f) },
                fingerPos = new[] {
                    new Vector3(-0.0453f, 0.0922f, -0.0127f), new Vector3(-0.0505f, 0.1300f, -0.0414f), new Vector3(-0.0529f, 0.1441f, -0.0674f),
                    new Vector3(-0.0155f, 0.0946f, -0.0091f), new Vector3(-0.0192f, 0.1300f, -0.0506f), new Vector3(-0.0200f, 0.1155f, -0.0847f),
                    new Vector3(0.0116f, 0.0931f, -0.0130f), new Vector3(0.0078f, 0.1151f, -0.0523f), new Vector3(0.0063f, 0.1009f, -0.0867f),
                    new Vector3(0.0326f, 0.0792f, -0.0156f), new Vector3(0.0328f, 0.0997f, -0.0500f), new Vector3(0.0290f, 0.0953f, -0.0759f),
                    new Vector3(-0.0426f, 0.0031f, -0.0148f), new Vector3(-0.0504f, 0.0295f, -0.0552f), new Vector3(-0.0513f, 0.0565f, -0.0877f) },
                // 받침 손(오른손 뼈 기준, support.py)
                supPos = new Vector3(0.0845f, 0.0301f, -0.0524f), supRot = new Quaternion(0.5834f, 0.3879f, 0.6131f, -0.3652f),
                sup = new[] {
                    new Quaternion(-0.5901f, -0.0249f, 0.0092f, 0.8069f), new Quaternion(-0.6992f, -0.0262f, 0.0053f, 0.7144f), new Quaternion(0.9041f, 0.0268f, 0.0046f, -0.4264f),
                    new Quaternion(-0.6386f, -0.0090f, -0.0057f, 0.7695f), new Quaternion(0.7723f, 0.0099f, 0.0098f, -0.6351f), new Quaternion(0.7952f, 0.0100f, 0.0106f, -0.6062f),
                    new Quaternion(-0.6696f, 0.0124f, -0.0224f, 0.7423f), new Quaternion(0.7484f, -0.0129f, 0.0230f, -0.6627f), new Quaternion(0.8344f, -0.0134f, 0.0232f, -0.5505f),
                    new Quaternion(-0.6287f, 0.0792f, -0.0750f, 0.7700f), new Quaternion(-0.6963f, 0.0834f, -0.0703f, 0.7094f), new Quaternion(0.7989f, -0.0890f, 0.0609f, -0.5917f),
                    new Quaternion(0.0736f, -0.0477f, -0.3595f, 0.9290f), new Quaternion(-0.1617f, 0.0286f, -0.1978f, 0.9664f), new Quaternion(-0.1710f, 0.0317f, -0.1908f, 0.9661f) },
                supP = new[] {
                    new Vector3(0.0445f, 0.0913f, 0.0158f), new Vector3(0.0455f, 0.1090f, -0.0285f), new Vector3(0.0461f, 0.1062f, -0.0580f),
                    new Vector3(0.0149f, 0.0929f, 0.0209f), new Vector3(0.0170f, 0.1079f, -0.0316f), new Vector3(0.0169f, 0.0959f, -0.0667f),
                    new Vector3(-0.0123f, 0.0929f, 0.0177f), new Vector3(-0.0118f, 0.1007f, -0.0269f), new Vector3(-0.0112f, 0.0930f, -0.0632f),
                    new Vector3(-0.0338f, 0.0807f, 0.0119f), new Vector3(-0.0352f, 0.0906f, -0.0269f), new Vector3(-0.0336f, 0.0891f, -0.0533f),
                    new Vector3(0.0398f, 0.0064f, -0.0114f), new Vector3(0.0732f, 0.0361f, -0.0008f), new Vector3(0.0829f, 0.0710f, -0.0159f) } },
            new Grip { name = "감독관형 경비", indexL = new Vector3(-0.0290f, 0.0156f, 0.0975f),
                gunPos = new Vector3(-0.0747f, 0.0509f, 0.1170f), gunRot = new Quaternion(-0.1290f, 0.1866f, 0.8096f, 0.5414f),
                fingers = new[] { // 검지 · 중지 · 약지 · 새끼 · 엄지, 첫 · 둘째 · 끝 마디
                    new Quaternion(0.3889f, 0.2712f, 0.1816f, 0.8615f), new Quaternion(0.1919f, 0.2741f, 0.1331f, 0.9329f), new Quaternion(-0.0584f, 0.2606f, 0.0660f, 0.9614f),
                    new Quaternion(0.2788f, 0.2887f, 0.1659f, 0.9008f), new Quaternion(-0.1591f, 0.2647f, 0.0340f, 0.9505f), new Quaternion(-0.6069f, 0.1714f, -0.1214f, 0.7665f),
                    new Quaternion(0.2358f, 0.0962f, 0.1247f, 0.9590f), new Quaternion(-0.1678f, 0.0628f, 0.0567f, 0.9822f), new Quaternion(-0.6055f, 0.0098f, -0.0356f, 0.7950f),
                    new Quaternion(0.2740f, -0.1305f, 0.0213f, 0.9526f), new Quaternion(-0.0188f, -0.1587f, 0.0816f, 0.9838f), new Quaternion(-0.3984f, -0.1735f, 0.1490f, 0.8882f),
                    new Quaternion(0.3466f, 0.0272f, 0.0880f, 0.9335f), new Quaternion(0.3541f, 0.0586f, 0.0053f, 0.9333f), new Quaternion(0.3438f, 0.2200f, -0.4424f, 0.7985f) },
                fingerPos = new[] {
                    new Vector3(-0.0290f, 0.0156f, 0.0975f), new Vector3(-0.0338f, 0.0427f, 0.1358f), new Vector3(-0.0378f, 0.0700f, 0.1452f),
                    new Vector3(0.0005f, 0.0139f, 0.0941f), new Vector3(-0.0075f, 0.0532f, 0.1301f), new Vector3(-0.0116f, 0.0862f, 0.1151f),
                    new Vector3(0.0261f, 0.0193f, 0.0875f), new Vector3(0.0178f, 0.0560f, 0.1115f), new Vector3(0.0131f, 0.0891f, 0.0967f),
                    new Vector3(0.0436f, 0.0232f, 0.0702f), new Vector3(0.0417f, 0.0562f, 0.0918f), new Vector3(0.0353f, 0.0813f, 0.0886f),
                    new Vector3(-0.0436f, 0.0184f, 0.0109f), new Vector3(-0.0558f, 0.0551f, 0.0395f), new Vector3(-0.0492f, 0.0842f, 0.0687f) },
                // 받침 손(오른손 뼈 기준, support.py)
                supPos = new Vector3(0.0807f, 0.0678f, 0.0305f), supRot = new Quaternion(-0.1200f, 0.1638f, -0.6905f, 0.6942f),
                sup = new[] {
                    new Quaternion(-0.0326f, -0.2127f, -0.0730f, 0.9738f), new Quaternion(-0.1378f, -0.2029f, -0.0580f, 0.9677f), new Quaternion(-0.3665f, -0.1728f, -0.0220f, 0.9140f),
                    new Quaternion(-0.0089f, -0.1464f, -0.0915f, 0.9849f), new Quaternion(-0.1693f, -0.1298f, -0.0492f, 0.9757f), new Quaternion(-0.3083f, -0.1119f, -0.0104f, 0.9446f),
                    new Quaternion(0.0720f, 0.1046f, -0.1114f, 0.9856f), new Quaternion(-0.1693f, 0.1280f, -0.0752f, 0.9743f), new Quaternion(-0.3034f, 0.1380f, -0.0523f, 0.9414f),
                    new Quaternion(0.2540f, 0.3202f, -0.0795f, 0.9092f), new Quaternion(-0.1431f, 0.3653f, -0.1116f, 0.9130f), new Quaternion(-0.2024f, 0.3670f, -0.1150f, 0.9006f),
                    new Quaternion(-0.3979f, 0.2480f, 0.6579f, -0.5894f), new Quaternion(0.3317f, -0.3802f, -0.4461f, 0.7392f), new Quaternion(0.3135f, -0.4044f, -0.3949f, 0.7630f) },
                supP = new[] {
                    new Vector3(0.0280f, 0.0168f, 0.0973f), new Vector3(0.0354f, 0.0632f, 0.0992f), new Vector3(0.0400f, 0.0901f, 0.0889f),
                    new Vector3(-0.0015f, 0.0152f, 0.0939f), new Vector3(0.0098f, 0.0676f, 0.0992f), new Vector3(0.0131f, 0.1002f, 0.0831f),
                    new Vector3(-0.0271f, 0.0207f, 0.0871f), new Vector3(-0.0162f, 0.0631f, 0.0956f), new Vector3(-0.0131f, 0.0961f, 0.0799f),
                    new Vector3(-0.0445f, 0.0246f, 0.0697f), new Vector3(-0.0344f, 0.0581f, 0.0880f), new Vector3(-0.0301f, 0.0814f, 0.0770f),
                    new Vector3(0.0427f, 0.0187f, 0.0107f), new Vector3(0.0711f, 0.0063f, 0.0436f), new Vector3(0.0827f, 0.0248f, 0.0755f) } }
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
    }
}
