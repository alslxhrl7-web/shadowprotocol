using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 피 튀김(19세 청소년이용불가 수준, STORY.md 「등급 기준」).
    /// - 2026-12-21 「피가 빨간 구슬 같다」: 방울이 지름 2~9cm 공 메시라 가까운 화면에서 구슬로 보였다 →
    ///   방울은 속도 방향으로 길게 늘인 가는 조각(너비 0.6~1.4cm, 길이 10~30cm)으로 그리고, 한 번에 터뜨리지 않고 0.3초 남짓 맥박처럼 이어 뿜는다(Spurt).
    /// - 암살·제압(칼) 순간 Spray: 상처에서 가는 물줄기(이어 뿜는 조각 약 60개) + 짧은 피 안개(미세 입자 25~35개),
    ///   조각이 떨어지는 바닥에 큰 자국 1개와 작은 자국 2~3개.
    /// - 전투 타격 Hit: 맞은 자리에서 짧은 물줄기(조각 10개 안팎) + 안개, 60% 확률로 작은 바닥 자국 1개.
    /// - 옷 얼룩 Stain: 상처 자리 몸 겉(옷 · 장갑)에 번지는 얼룩(데칼, 그 뼈를 따라간다. 최대 10개).
    /// - 바닥 자국: HDRP DecalProjector(검붉은 얼룩, 0.2~0.6m, 회전 무작위). 최대 24개를 돌려 쓰며 가장 오래된 것부터 덮어쓴다.
    ///   90초 뒤 20초에 걸쳐 옅어져 사라진다. 얼룩 텍스처(4가지 모양 2×2 묶음)와 데칼 재질은 코드에서 만든다.
    /// - 입자는 방울 110 + 안개 90 = 200개 상한. 매 프레임 할당 없음(레이캐스트·대기열·데칼 모두 미리 만든 배열).
    /// - 피 웅덩이 Pool: 쓰러진 경비 몸 아래 바닥에 3.5초에 걸쳐 번진다(최대 16개, 옅어지지 않음). GuardStatusIndicator가 부른다.
    ///   데칼이 아니라 바닥에서 1cm 띄운 얇은 불투명 메시(가장자리가 울퉁불퉁하고 몇 군데 흘러 나간 판, 그림자 안 드리움)다.
    ///   색은 검붉고(가장자리는 더 어둡다) 젖은 윤기가 난다 — 색 · 매끄러움 텍스처를 코드로 만든다(PoolTextures). 스스로 내는 빛은 거의 없다.
    ///   (2026-12-15: 데칼 웅덩이는 로그상 성공인데도 사진에 전혀 안 보였다 — 메시는 조명만 있으면 반드시 그려진다).
    ///   만들 때 "[BloodFx] 웅덩이 성공/실패 ..." 한 줄, 그 뒤 0.5초·2초·4초에 실제 지름·위치·카메라에 그려지는지를 한 줄씩 남긴다.
    /// - 바닥 자국·웅덩이는 BloodFx 뿌리(움직이지 않음) 아래에 둔다. 분사 방향을 잡느라 움직이는 것은 자식 BloodEmitter뿐이다
    ///   (2026-12-14: 예전에는 뿌리를 움직여, 다음 분사 때 이미 깔린 자국·웅덩이가 함께 딸려 가 바닥에서 벗어났다).
    /// 설정 「피 표현」(GameSettings.Blood)을 끄면 새로 나오지 않고, 이미 있는 바닥 자국·웅덩이도 숨긴다.
    /// 방울 재질은 Resources/SP_BloodDrop(HDRP/Lit, 씬 빌더가 만든다).
    /// </summary>
    public class BloodFx : MonoBehaviour
    {
        static BloodFx inst;
        static Texture2D splatTex;

        ParticleSystem drops, mist, blobs;
        // ---- 2026-12-22 평가 3차 「가늘고 검은 직선 몇 개로 보여 먼지나 머리카락 같다」 ----
        // 방울 재질(Resources/SP_BloodDrop, 바탕색 0.36)은 어두운 창고에서 검게 읽혔다 → 복제해 바탕색을 밝은 붉은색으로(조명에 곱해지는 색이라 빛나 보이지는 않는다),
        // 완전한 그늘에서 새까맣게만 보이지 않을 만큼만 아주 약한 붉은빛을 준다. 모양은 짧고 굵은 줄기(drops) + 크기가 제각각인 둥근 방울(blobs) + 잔 방울(mist).
        static readonly Color DropColor = new Color(0.50f, 0.014f, 0.012f, 1f); // 4차 사진: 0.66은 밝은 등 아래에서 분홍빛으로 떴다
        const float DropGlow = 0.012f;
        Material dropMat;
        // 실제 시간으로 날리기(등 뒤 암살: 정지 · 느린 화면 동안에도 피가 보이게). realUntil(실제 시각)까지 조각과 이어 뿜기 시계가 실제 시간으로 간다
        float clock, realUntil; bool realOn;

        /// <summary>지금부터 realSeconds초(실제 시간) 동안 피 조각이 실제 시간으로 난다(정지 · 느린 화면 속에서도 보이게). 「피 표현」이 꺼져 있으면 아무것도 안 한다</summary>
        public static void RealTime(float realSeconds)
        {
            var b = Get();
            if (b == null || realSeconds <= 0f) return;
            b.realUntil = Mathf.Max(b.realUntil, Time.unscaledTime + realSeconds);
            b.SetRealTime(true);
        }

        void SetRealTime(bool on)
        {
            realOn = on;
            foreach (var ps in new[] { drops, blobs, mist })
                if (ps != null) { var m = ps.main; m.useUnscaledTime = on; }
        }
        Transform emitter; // 분사 위치·방향을 잡을 때 움직이는 것은 이것뿐(뿌리는 원점에 고정 — 데칼이 딸려 가지 않게)

        // ---- 색(sRGB 값. 조명에 곱해지는 바탕색이라 어두운 창고에서는 화면에 훨씬 어둡게 나온다) ----
        // 예전 값 (0.2, 0.01, 0.008) · (0.16, 0.006, 0.005)는 선형으로 0.03 · 0.02라 창고 조명에서 검정 얼룩 · 그림자로만 보였다.
        static readonly Color SplatColor = new Color(0.20f, 0.012f, 0.010f, 0.95f); // 바닥 자국(조금 마른 피). 2026-12-28 A묶음 9번 (179_1 「웅덩이가 무광 새빨강」): 0.40 → 0.20
        // 웅덩이(2026-12-15 두 번째 손질): (0.45, 0.012, 0.012) 한 색 + 발광 0.05는 밝고 고른 빨강이라 빨간 비닐처럼 보였다.
        // 가운데는 검붉게, 가장자리는 더 어둡게(얇게 말라 가는 테두리) 텍스처로 칠하고, 윤기는 매끄러움 지도(가운데 0.95 안팎)로 낸다.
        static readonly Color PoolColor = new Color(0.15f, 0.010f, 0.011f, 1f); // 2026-12-26 Fable 7차 8번 「피 웅덩이 더 어둡게 · 덜 선명하게」(21): 0.27 → 0.15     // 웅덩이 가운데(고인 피, 검붉은색)
        static readonly Color PoolEdgeColor = new Color(0.06f, 0.004f, 0.005f, 1f); // 7차 8번: 0.10 → 0.06 // 웅덩이 가장자리(얇고 어두운 테두리)
        const float PoolGlow = 0.008f;      // 웅덩이가 스스로 내는 붉은빛(SPRender 발광 단위, 0 = 끔). 거의 끈 값 — 완전한 그늘에서 새까만 구멍으로만 보이지 않을 만큼
        const float PoolLift = 0.01f;       // 웅덩이 메시를 바닥에서 띄우는 높이(m). 바닥 면과 겹쳐 깜박이지 않게
        const float PoolStartRatio = 0.35f; // 처음 크기 = 목표 지름 × 이 값(칼 죽음이면 약 0.3~0.45m에서 시작해 번진다)
        const float PoolFollowDist = 0.3f;  // 만든 뒤 0.5초 안에 몸이 이만큼(m) 더 미끄러졌으면 웅덩이를 몸 아래로 한 번 옮긴다
        static readonly float[] PoolLogAt = { 0.5f, 2f, 4f }; // 진단 로그를 남기는 때(만든 뒤 초)
        const float DecalUp = 0.10f, DecalDown = 0.30f; // 투사 범위: 바닥 위 10cm(누운 몸에 덜 묻게) ~ 바닥 아래 30cm(충돌체와 바닥 모양이 어긋나도 닿게)
        ParticleSystem.EmitParams ep;

        // ---- 바닥 자국 ----
        const int MaxDecals = 24;
        const float DecalHold = 90f, DecalFade = 20f;
        readonly DecalProjector[] decals = new DecalProjector[MaxDecals];
        readonly float[] decalBorn = new float[MaxDecals];
        readonly float[] decalOpacity = new float[MaxDecals];
        readonly float[] decalApplied = new float[MaxDecals];
        readonly float[] decalSize = new float[MaxDecals];
        const float DecalStartRatio = 0.3f, DecalGrow = 1.4f; // 2026-12-25 2차: 바닥 자국이 처음 30% 크기에서 1.4초에 걸쳐 번진다
        public static int FloorStains, ClothStains; // 시험 기록용
        int nextDecal;
        Material decalMat;
        bool decalsShown = true;

        // ---- 쓰러진 몸 아래 피 웅덩이(2026-12-14 사용자 지시: Zz 대신 피) ----
        // 옅어지지 않고 남는다(쓰러진 자리 표시). 0에서 시작해 PoolGrowTime 동안 목표 지름까지 번진다.
        const int MaxPools = 16;
        const float PoolGrowTime = 3.5f;
        readonly MeshRenderer[] pools = new MeshRenderer[MaxPools];
        readonly float[] poolBorn = new float[MaxPools];
        readonly float[] poolSize = new float[MaxPools];      // 다 번졌을 때 지름(m)
        readonly float[] poolGrow = new float[MaxPools];      // 번지는 시간(초). 다 번지면 0
        readonly int[] poolLog = new int[MaxPools];           // 지금까지 남긴 진단 로그 수(PoolLogAt 번호)
        readonly Transform[] poolFollow = new Transform[MaxPools]; // 웅덩이 주인의 골반(만든 뒤 몸이 더 움직였는지 본다)
        readonly Vector3[] poolFollowAt = new Vector3[MaxPools];   // 만들 때의 골반 위치
        int nextPool;
        Material poolMat;
        static Mesh poolMesh;
        static Texture2D poolColorTex, poolMaskTex;

        // ---- 이어 뿜기(2026-12-21): 한 번에 터뜨리지 않고 짧은 시간 동안 같은 방향으로 조각을 이어 내보내 물줄기로 보이게 ----
        struct SpurtJob { public Vector3 pos, dir; public Transform follow; public Vector3 local; public float start, end, next, speedMin, speedMax, spread, sizeMin, sizeMax; public int per; }
        readonly SpurtJob[] spurts = new SpurtJob[8];
        int spurtCount;
        const float SpurtStep = 0.02f; // 조각을 내보내는 간격(초, 게임 시간)

        // ---- 옷 얼룩(2026-12-21) ----
        const int MaxStains = 10;
        const float StainGrow = 1.6f; // 번지는 시간(초)
        readonly DecalProjector[] stains = new DecalProjector[MaxStains];
        readonly float[] stainBorn = new float[MaxStains], stainSize = new float[MaxStains];
        int nextStain;
        Material stainMat;
        static readonly Color StainColor = new Color(0.46f, 0.016f, 0.014f, 0.97f); // 옷에 밴 피(어두운 장갑 위에서도 붉게 읽히게 바닥 자국보다 조금 밝다)

        struct Pending { public float at; public Vector3 pos, normal; public float size; }
        readonly Pending[] pending = new Pending[12];
        int pendingCount;
        readonly RaycastHit[] hits = new RaycastHit[16];

        /// <summary>암살·제압(칼) 순간의 큰 피 튀김. pos = 칼끝, dir = 튀는 방향(위쪽 성분 포함).</summary>
        public static void Spray(Vector3 pos, Vector3 dir)
        {
            var b = Get();
            if (b != null) b.EmitKill(pos, dir);
        }

        /// <summary>옷 얼룩: bone(가슴 · 머리 뼈 등)을 따라가는 얼룩을 pos(상처, 월드)에 into(칼이 들어간 방향) 쪽으로 비춘다. size = 다 번졌을 때 지름(m).</summary>
        public static void Stain(Transform bone, Vector3 pos, Vector3 into, float size)
        {
            var b = Get();
            if (b != null && bone != null) { b.PlaceStain(bone, pos, into, size); ClothStains++; }
        }

        /// <summary>전투 타격(막기 실패) 때 맞은 쪽의 작은 피 튀김. pos = 맞은 자리, dir = 튀는 방향(때린 쪽 반대 + 위).</summary>
        public static void Hit(Vector3 pos, Vector3 dir)
        {
            var b = Get();
            if (b != null) b.EmitHit(pos, dir);
        }

        /// <summary>쓰러진 몸 아래 번지는 피 웅덩이. pos = 몸 위치(여기서 아래로 바닥을 찾는다), size = 다 번졌을 때 지름(m).
        /// growTime 동안 size × PoolStartRatio에서 size까지 커지고, 옅어지지 않는다. 「피 표현」이 꺼져 있으면 만들지 않는다. 바닥을 찾았으면 true.
        /// body(골반 뼈)를 넘기면 만든 뒤 0.5초에 몸이 더 미끄러졌는지 보고, 그랬으면 웅덩이를 한 번 따라 옮긴다(끌려가는 몸은 따라가지 않는다).</summary>
        public static bool Pool(Vector3 pos, float size, float growTime = PoolGrowTime, Transform body = null)
        {
            var b = Get();
            if (b == null)
            {
                Debug.Log(!GameSettings.Blood
                    ? $"[BloodFx] 웅덩이 안 만듦: 설정 「피 표현」이 꺼져 있음. 요청 위치 {pos:F2}, 지름 {size:0.00}m"
                    : $"[BloodFx] 웅덩이 실패: Resources/SP_BloodDrop 재질을 못 읽음. 요청 위치 {pos:F2}, 지름 {size:0.00}m");
                return false;
            }
            return b.PlacePool(pos, size, growTime, body);
        }

        // 2026-12-30 첫 타격 멈춤: 처음 붙이는 옷 얼룩에서 재질 만들기(HDMaterial.ValidateMaterial)가 한 번 140ms쯤 걸렸다(편집기 실측).
        // 주인공이 있는 장면이 열리면 미리 만들어 둔다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void HookPrewarm()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= PrewarmOnLoad;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += PrewarmOnLoad;
            Prewarm();
        }
        static void PrewarmOnLoad(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) { Prewarm(); }
        static void Prewarm()
        {
            if (Object.FindObjectOfType<PlayerCombat>() == null) return;
            var b = Get();
            if (b != null) b.StainMat();
        }

        /// <summary>2027-01-01: 지금까지 생긴 핏자국(바닥 · 웅덩이 · 옷)과 날던 방울을 모두 지운다(조작 연습이 끝날 때)</summary>
        public static void ClearMarks()
        {
            if (inst == null) return;
            var b = inst;
            for (int i = 0; i < MaxDecals; i++) if (b.decals[i] != null) { Destroy(b.decals[i].gameObject); b.decals[i] = null; }
            for (int i = 0; i < MaxPools; i++) if (b.pools[i] != null) { Destroy(b.pools[i].gameObject); b.pools[i] = null; b.poolFollow[i] = null; b.poolGrow[i] = 0f; }
            for (int i = 0; i < MaxStains; i++)
            {
                if (b.stains[i] != null) { Destroy(b.stains[i].gameObject); b.stains[i] = null; }
                if (b.stainMeshes[i] != null) { Destroy(b.stainMeshes[i].gameObject); b.stainMeshes[i] = null; }
            }
            b.pendingCount = 0; b.spurtCount = 0; b.burstLeft = 0;
            foreach (var ps in b.GetComponentsInChildren<ParticleSystem>(true)) ps.Clear(true);
            ClearCoat();
        }

        static BloodFx Get()
        {
            if (!GameSettings.Blood) return null;
            if (inst == null)
            {
                var mat = Resources.Load<Material>("SP_BloodDrop");
                if (mat == null) return null;
                inst = new GameObject("BloodFx").AddComponent<BloodFx>();
                inst.Build(mat);
            }
            return inst;
        }

        // ---------------------------------------------------------------- 만들기

        void Build(Material mat)
        {
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh sphere = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);

            // 분사기(자식): Aim이 이것만 움직인다. 뿌리는 원점 · 회전 없음으로 두어 데칼(뿌리의 자식)이 제자리에 남는다.
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var emitGo = new GameObject("BloodEmitter");
            emitGo.transform.SetParent(transform, false);
            emitter = emitGo.transform;

            // 물줄기 조각: 속도 방향으로 길게 늘인 가는 조각(공 메시가 아니다). 중력으로 휘어 떨어지며 가늘어진다
            dropMat = new Material(mat) { name = "SP_BloodDropBright (runtime)" };
            SPRender.SetColor(dropMat, DropColor);
            if (dropMat.HasProperty("_Smoothness")) dropMat.SetFloat("_Smoothness", 0.85f);
            if (DropGlow > 0f) SPRender.SetEmission(dropMat, new Color(DropGlow, DropGlow * 0.03f, DropGlow * 0.03f, 1f));
            HDMaterial.ValidateMaterial(dropMat);
            mat = dropMat; // 아래 조각 · 방울 · 안개가 모두 이 재질을 쓴다(웅덩이는 색 지도를 따로 쓴다)
            drops = MakeSystem(emitGo, mat, sphere, 200, new Vector2(0.35f, 0.7f), new Vector2(2.2f, 4.8f), new Vector2(0.006f, 0.014f), 1.3f, 12f);
            var dr = emitGo.GetComponent<ParticleSystemRenderer>();
            // 2026-12-22 3차 과제: 늘인 빌보드(Stretch)는 네모 판이라 굵게 하면 분홍 판 조각으로 보였다 → 공 메시를 날아가는 방향으로 길게 늘인 덩이(끝이 둥글다)로 바꾼다.
            // 크기는 조각마다 RunSpurts가 정한다(굵기 × 굵기 × 길이), 방향은 속도를 따라간다(떨어지며 휜다)
            dr.renderMode = ParticleSystemRenderMode.Mesh;
            dr.mesh = sphere;
            dr.alignment = ParticleSystemRenderSpace.Velocity;
            var dmain = drops.main; dmain.startSize3D = true;
            // 안개: 아주 작은 입자가 넓게 퍼지고 공기 저항으로 금방 멈춰 사라진다(지름 3~7mm — 가까운 화면에서도 구슬로 안 보이게)
            var mistGo = new GameObject("BloodMist");
            mistGo.transform.SetParent(emitter, false);
            mist = MakeSystem(mistGo, mat, sphere, 90, new Vector2(0.2f, 0.45f), new Vector2(0.4f, 1.6f), new Vector2(0.004f, 0.011f), 0.15f, 60f);
            // 둥근 방울: 크기가 제각각(이어 뿜기 RunSpurts가 줄기와 섞어 내보낸다). 중력으로 포물선을 그리며 떨어진다
            var blobGo = new GameObject("BloodBlobs");
            blobGo.transform.SetParent(emitter, false);
            blobs = MakeSystem(blobGo, mat, sphere, 140, new Vector2(0.45f, 0.85f), new Vector2(1.5f, 3.5f), new Vector2(0.008f, 0.03f), 1.4f, 14f);
            var bsol = blobs.sizeOverLifetime;
            bsol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 0.9f), new Keyframe(1f, 0.35f))); // 끝까지 방울로 남는다
            var lv = mist.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = new ParticleSystem.MinMaxCurve(100f); // 속도 제한은 쓰지 않고 공기 저항만
            lv.drag = new ParticleSystem.MinMaxCurve(4f);
            lv.multiplyDragByParticleSize = false;
            lv.multiplyDragByParticleVelocity = false;

            decalMat = MakeDecalMaterial();
            Debug.Log($"[BloodFx] 바닥 자국 재질: {DecalMatFrom}" + (decalMat != null ? $", 셰이더 {decalMat.shader.name}, 지원 {decalMat.shader.isSupported}, 색 지도 키워드 {(decalMat.IsKeywordEnabled("_COLORMAP") ? "켜짐" : "꺼짐")}" : ""));
            if (decalMat != null) { stainMat = new Material(decalMat) { name = "SP_BloodStain (runtime)" }; stainMat.SetColor("_BaseColor", StainColor); }

            // 웅덩이: 방울 재질(HDRP/Lit 불투명)을 복제한다. 모양은 메시(PoolMesh)가, 색 · 윤기 무늬는 코드로 만든 텍스처 두 장이 만든다.
            // 불투명이라 투명 정렬 · 데칼 버퍼와 상관없이 그려지고, 바닥 표시 데칼이 웅덩이 위에 덧칠되지 않게 데칼 받기를 끈다.
            // 색 지도: 가운데 검붉음 → 가장자리 더 어두움 + 번진 얼룩. 마스크 지도(알파 = 매끄러움): 가운데 젖은 윤기 0.9 이상, 테두리는 조금 덜.
            poolMat = new Material(mat) { name = "SP_BloodPool (runtime)" };
            SPRender.SetColor(poolMat, Color.white); // 색은 색 지도가 정한다(바탕색은 곱해지기만 한다)
            PoolTextures();
            if (poolMat.HasProperty("_BaseColorMap")) poolMat.SetTexture("_BaseColorMap", poolColorTex);
            if (poolMat.HasProperty("_MainTex")) poolMat.SetTexture("_MainTex", poolColorTex);
            if (poolMat.HasProperty("_MaskMap"))
            {
                poolMat.SetTexture("_MaskMap", poolMaskTex);
                if (poolMat.HasProperty("_SmoothnessRemapMin")) poolMat.SetFloat("_SmoothnessRemapMin", 0f);
                if (poolMat.HasProperty("_SmoothnessRemapMax")) poolMat.SetFloat("_SmoothnessRemapMax", 1f);
            }
            if (poolMat.HasProperty("_Smoothness")) poolMat.SetFloat("_Smoothness", 0.93f); // 마스크 지도를 못 쓰는 셰이더일 때의 값
            if (poolMat.HasProperty("_Metallic")) poolMat.SetFloat("_Metallic", 0f);
            if (PoolGlow > 0f) SPRender.SetEmission(poolMat, new Color(PoolGlow, PoolGlow * 0.02f, PoolGlow * 0.02f, 1f));
            if (poolMat.HasProperty("_SupportDecals")) poolMat.SetFloat("_SupportDecals", 0f);
            if (poolMat.HasProperty("_DoubleSidedEnable")) poolMat.SetFloat("_DoubleSidedEnable", 1f); // 어느 쪽에서 봐도 그려지게
            HDMaterial.ValidateMaterial(poolMat); // 복제한 재질의 키워드 · 패스 · 면 방향 설정을 다시 맞춘다
        }

        static ParticleSystem MakeSystem(GameObject go, Material mat, Mesh mesh, int max, Vector2 life, Vector2 speed, Vector2 size, float gravity, float coneAngle)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.gravityModifier = gravity;
            main.maxParticles = max;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = coneAngle;
            sh.radius = 0.02f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = mesh;
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return ps;
        }

        /// <summary>HDRP/Decal 재질(씬의 기존 데칼 재질과 같은 키워드: _COLORMAP + 알베도만). 셰이더를 못 찾으면 씬 데칼 재질을 복제한다.
        /// 2026-12-28 실행판 바닥 핏자국 없음(Player.log 「BloodDecal has a null UnityEngine.Material」): 실행판에는 HDRP/Decal을 쓰는 재질이
        /// 하나도 없어 빌드가 셰이더를 빼서 Shader.Find가 null이었다 → Resources/SP_BloodDecal.mat(같은 셰이더 · 같은 키워드, 편집기 메뉴
        /// 「ShadowProtocol/Make Blood Decal Material 1228」로 만듦)을 틀로 먼저 쓴다. 값은 아래에서 전처럼 모두 다시 넣으므로 모습은 같다.</summary>
        static string DecalMatFrom = "아직 안 만듦";
        static Material MakeDecalMaterial()
        {
            Material m = null;
            var tpl = Resources.Load<Material>("SP_BloodDecal");
            if (tpl != null && tpl.shader != null && tpl.shader.isSupported) { m = new Material(tpl); DecalMatFrom = "틀 Resources/SP_BloodDecal"; }
            if (m == null)
            {
                var sh = Shader.Find("HDRP/Decal");
                if (sh != null) { m = new Material(sh); DecalMatFrom = "Shader.Find(HDRP/Decal)"; }
            }
            if (m == null)
            {
                foreach (var dp in FindObjectsByType<DecalProjector>(FindObjectsSortMode.None))
                    if (dp.material != null) { m = new Material(dp.material); DecalMatFrom = "씬 데칼 재질 복제"; break; }
            }
            if (m == null) { DecalMatFrom = "없음(틀 · 셰이더 · 씬 데칼 모두 못 찾음)"; return null; }
            m.name = "SP_BloodDecal (runtime)";
            m.SetTexture("_BaseColorMap", SplatTexture());
            m.SetColor("_BaseColor", SplatColor);
            m.SetFloat("_AffectAlbedo", 1f);
            m.SetFloat("_AffectNormal", 0f);
            m.SetFloat("_AffectMetal", 0f);
            m.SetFloat("_AffectAO", 0f);
            m.SetFloat("_AffectSmoothness", 0f);
            m.SetFloat("_AffectEmission", 0f);
            m.SetFloat("_DecalBlend", 1f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m); // 키워드·패스 정리(런타임 API)
            m.EnableKeyword("_COLORMAP");
            m.EnableKeyword("_MATERIAL_AFFECTS_ALBEDO");
            return m;
        }

        /// <summary>얼룩 텍스처 256×256: 128칸 4개에 서로 다른 얼룩(울퉁불퉁한 큰 덩어리 + 주변 작은 방울). RGB 흰색, 알파 = 모양.</summary>
        static Texture2D SplatTexture()
        {
            if (splatTex != null) return splatTex;
            const int N = 256, C = 128;
            var px = new Color32[N * N];
            var rnd = new System.Random(7);
            float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var sat = new Vector3[12];
            for (int cell = 0; cell < 4; cell++)
            {
                int ox = (cell & 1) * C, oy = (cell >> 1) * C;
                float R = Rf(0.26f, 0.32f) * C;
                float p1 = Rf(0f, 6.28f), p2 = Rf(0f, 6.28f), p3 = Rf(0f, 6.28f);
                int ns = rnd.Next(6, 12);
                for (int s = 0; s < ns; s++)
                {
                    float ang = Rf(0f, 6.28f), dist = Rf(0.33f, 0.44f) * C, rs = Rf(0.012f, 0.04f) * C;
                    sat[s] = new Vector3(C * 0.5f + Mathf.Cos(ang) * dist, C * 0.5f + Mathf.Sin(ang) * dist, rs);
                }
                for (int y = 2; y < C - 2; y++)
                    for (int x = 2; x < C - 2; x++)
                    {
                        float dx = x - C * 0.5f, dy = y - C * 0.5f;
                        float th = Mathf.Atan2(dy, dx);
                        float rr = R * (1f + 0.18f * Mathf.Sin(3f * th + p1) + 0.1f * Mathf.Sin(7f * th + p2) + 0.06f * Mathf.Sin(13f * th + p3));
                        float d = Mathf.Sqrt(dx * dx + dy * dy) / rr;
                        float a = 1f - Mathf.SmoothStep(0.82f, 1f, d);
                        float shade = Mathf.Lerp(0.75f, 1f, Mathf.Clamp01(d)); // 가운데가 조금 더 진하다(고인 쪽)
                        for (int s = 0; s < ns; s++)
                        {
                            float sx = x - sat[s].x, sy = y - sat[s].y;
                            float ds = Mathf.Sqrt(sx * sx + sy * sy) / sat[s].z;
                            a = Mathf.Max(a, 1f - Mathf.SmoothStep(0.7f, 1f, ds));
                        }
                        if (a <= 0f) continue;
                        byte g = (byte)(255f * shade);
                        px[(oy + y) * N + ox + x] = new Color32(g, g, g, (byte)(255f * Mathf.Clamp01(a)));
                    }
            }
            splatTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "SP_BloodSplat (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            splatTex.SetPixels32(px);
            splatTex.Apply(false, true);
            return splatTex;
        }

        /// <summary>반복되는 값 잡음(0~1). 격자 칸 사이를 부드럽게 잇는다. period 칸마다 되풀이된다(각도 방향 이음매 없이 쓰려고).</summary>
        static float ValueNoise(float x, float y, int seed, int period = 256)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            float H(int ix, int iy)
            {
                ix = ((ix % period) + period) % period; iy = ((iy % period) + period) % period;
                unchecked
                {
                    uint h = (uint)(ix * 374761393 + iy * 668265263 + seed * 1274126177);
                    h = (h ^ (h >> 13)) * 1274126177u;
                    return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
                }
            }
            return Mathf.Lerp(Mathf.Lerp(H(xi, yi), H(xi + 1, yi), fx), Mathf.Lerp(H(xi, yi + 1), H(xi + 1, yi + 1), fx), fy);
        }

        /// <summary>웅덩이 텍스처 두 장(256×256, 코드로 만든다). 메시 UV는 가운데 (0.5, 0.5), 가장자리가 반지름 0.5인 원 —
        /// 메시 가장자리가 울퉁불퉁해도 텍스처의 테두리 띠가 그 선을 그대로 따라간다.
        /// 색 지도(sRGB): 가운데 PoolColor → 가장자리 PoolEdgeColor, 그 위에 번진 얼룩(조금 더 진한 곳 · 덜 진한 곳)과 엉긴 덩이 몇 개.
        /// 마스크 지도(선형, HDRP 순서 R 금속 0 · G 가림 1 · B 0 · A 매끄러움): 가운데 0.93~0.97(젖은 윤기), 테두리 0.78 안팎(말라 가는 얇은 막), 결을 따라 조금씩 다르다.</summary>
        static void PoolTextures()
        {
            if (poolColorTex != null && poolMaskTex != null) return;
            const int N = 256;
            var col = new Color32[N * N];
            var msk = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N - 0.5f, v = (y + 0.5f) / N - 0.5f;
                    float d = Mathf.Sqrt(u * u + v * v) * 2f; // 0 = 가운데, 1 = 가장자리
                    float big = ValueNoise(x / 42f, y / 42f, 3);                  // 큰 얼룩
                    float mid = ValueNoise(x / 15f, y / 15f, 11);                 // 번진 무늬
                    float fine = ValueNoise(x / 5f, y / 5f, 23);                  // 잔결
                    float n = big * 0.55f + mid * 0.3f + fine * 0.15f;
                    // 테두리 띠: 가장자리 쪽 20% 남짓에서 어두워진다. 띠 안쪽 경계는 잡음으로 들쭉날쭉(번져 나간 자국)
                    float rim = Mathf.SmoothStep(0.70f, 0.98f, d + (n - 0.5f) * 0.22f);
                    // 엉긴 덩이: 큰 얼룩이 짙은 곳은 더 검게
                    float clot = Mathf.SmoothStep(0.62f, 0.80f, big) * 0.45f;
                    float shade = Mathf.Lerp(0.82f, 1.12f, mid) * (1f - clot);
                    Color c = Color.Lerp(PoolColor * shade, PoolEdgeColor, rim);
                    col[y * N + x] = new Color32((byte)(255f * Mathf.Clamp01(c.r)), (byte)(255f * Mathf.Clamp01(c.g)), (byte)(255f * Mathf.Clamp01(c.b)), 255);
                    float smooth = Mathf.Lerp(0.82f, 0.66f, rim) - clot * 0.12f + (fine - 0.5f) * 0.035f; // 7차 8번 「덜 선명하게」: 가운데 윤기 0.955 → 0.82(쨍한 반사 줄임)
                    msk[y * N + x] = new Color32(0, 255, 0, (byte)(255f * Mathf.Clamp01(smooth)));
                }
            poolColorTex = new Texture2D(N, N, TextureFormat.RGBA32, true, false) { name = "SP_BloodPoolColor (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            poolColorTex.SetPixels32(col);
            poolColorTex.Apply(true, true);
            poolMaskTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true) { name = "SP_BloodPoolMask (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            poolMaskTex.SetPixels32(msk);
            poolMaskTex.Apply(true, true);
        }

        /// <summary>웅덩이 메시: 지름 약 1(평균 반지름 0.5)의 납작한 판. XZ 평면, 위(+Y)를 본다. 크기는 transform 배율로 정한다(localScale.x = 지름 m).
        /// 가장자리(2026-12-15 두 번째 손질): 완만한 굴곡에 잔물결과 「흘러 나간 혀」 4개를 더해 원판으로 보이지 않게 했다.
        /// 고리 5겹(가운데 · 0.55 · 0.85 · 0.96 · 1.0): 바깥 두 고리의 법선을 바깥으로 눕혀(20° · 55°) 액체가 볼록하게 맺힌 테두리처럼 빛을 받는다.
        /// UV는 가운데에서 가장자리까지의 비율로 편 원(PoolTextures 참고).</summary>
        static Mesh PoolMesh()
        {
            if (poolMesh != null) return poolMesh;
            const int N = 120;
            float[] ring = { 0.55f, 0.85f, 0.96f, 1f };
            float[] tilt = { 0f, 0f, 20f, 55f };
            int R = ring.Length;
            var rnd = new System.Random(19);
            float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float p1 = Rf(0f, 6.28f), p2 = Rf(0f, 6.28f), p3 = Rf(0f, 6.28f), p4 = Rf(0f, 6.28f), p5 = Rf(0f, 6.28f);
            // 흘러 나간 혀: (각도, 길이, 너비)
            var tongue = new Vector3[4];
            for (int i = 0; i < tongue.Length; i++) tongue[i] = new Vector3(i * 1.57f + Rf(-0.5f, 0.5f), Rf(0.10f, 0.26f), Rf(0.10f, 0.22f));
            var v = new Vector3[1 + N * R];
            var nrm = new Vector3[v.Length];
            var uv = new Vector2[v.Length];
            var tri = new int[N * 3 + N * (R - 1) * 6];
            v[0] = Vector3.zero; nrm[0] = Vector3.up; uv[0] = new Vector2(0.5f, 0.5f);
            for (int k = 0; k < N; k++)
            {
                float th = k * (Mathf.PI * 2f / N);
                float r = 1f + 0.10f * Mathf.Sin(2f * th + p1) + 0.07f * Mathf.Sin(5f * th + p2) + 0.035f * Mathf.Sin(11f * th + p3)
                             + 0.02f * Mathf.Sin(19f * th + p4) + 0.012f * Mathf.Sin(31f * th + p5);
                foreach (var tg in tongue)
                {
                    float da = Mathf.DeltaAngle(th * Mathf.Rad2Deg, tg.x * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                    r += tg.y * Mathf.Exp(-(da * da) / (2f * tg.z * tg.z));
                }
                r *= 0.5f;
                float cx = Mathf.Cos(th), cz = Mathf.Sin(th);
                for (int j = 0; j < R; j++)
                {
                    int id = 1 + k * R + j;
                    v[id] = new Vector3(cx * r * ring[j], 0f, cz * r * ring[j]);
                    float tl = tilt[j] * Mathf.Deg2Rad;
                    nrm[id] = new Vector3(cx * Mathf.Sin(tl), Mathf.Cos(tl), cz * Mathf.Sin(tl));
                    uv[id] = new Vector2(0.5f + 0.5f * ring[j] * cx, 0.5f + 0.5f * ring[j] * cz);
                }
            }
            int ti = 0;
            for (int k = 0; k < N; k++)
            {
                int a = 1 + k * R, b = 1 + ((k + 1) % N) * R;
                tri[ti++] = 0; tri[ti++] = b; tri[ti++] = a; // 위에서 볼 때 시계 방향 = 윗면이 앞면
                for (int j = 0; j < R - 1; j++)
                {
                    tri[ti++] = a + j; tri[ti++] = b + j; tri[ti++] = b + j + 1;
                    tri[ti++] = a + j; tri[ti++] = b + j + 1; tri[ti++] = a + j + 1;
                }
            }
            poolMesh = new Mesh { name = "SP_BloodPool (runtime)" };
            poolMesh.vertices = v;
            poolMesh.normals = nrm;
            poolMesh.uv = uv;
            poolMesh.triangles = tri;
            poolMesh.RecalculateTangents();
            poolMesh.RecalculateBounds();
            return poolMesh;
        }

        // ---------------------------------------------------------------- 내보내기

        void Aim(Vector3 pos, Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            emitter.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
        }

        // 2026-12-22: 0.032 · 3(초속 3m면 12cm 넘는 가는 직선)은 머리카락처럼 보였다 → 짧고 굵게(굵기 1.6배, 길이 = 너비 × 2 + 속도 × 0.016 — 초속 3m · 굵기 2cm면 약 9cm)
        // 4차 사진: 굵기 1.6배는 네모난 붉은 판으로 보였다(늘인 조각은 네모 판이다) → 굵기 0.6배의 가는 짧은 줄기로 줄이고 둥근 방울이 주가 되게
        const float StreakPerSpeed = 0.016f, StreakLength = 2f, StreakWidth = 0.7f; // 줄기 길이 = 굵기 × StreakLength + 속도 × StreakPerSpeed(굵기 8mm · 초속 3m면 약 6cm)

        /// <summary>seconds 동안 pos에서 dir 쪽으로 조각을 이어 뿜는다(SpurtStep마다 per개). 압력이 빠지듯 뒤로 갈수록 느려진다.</summary>
        void Spurt(Vector3 pos, Vector3 dir, float seconds, int per, float speedMin, float speedMax, float spreadDeg, float sizeMin, float sizeMax)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            var j = new SpurtJob { pos = pos, dir = dir.normalized, start = clock, end = clock + seconds, next = clock, per = per,
                                   speedMin = speedMin, speedMax = speedMax, spread = Mathf.Tan(spreadDeg * Mathf.Deg2Rad), sizeMin = sizeMin, sizeMax = sizeMax };
            if (spurtCount < spurts.Length) spurts[spurtCount++] = j;
            else spurts[0] = j; // 꽉 차면 가장 먼저 것 자리를 쓴다
        }

        void RunSpurts(float now)
        {
            for (int k = spurtCount - 1; k >= 0; k--)
            {
                ref SpurtJob j = ref spurts[k];
                int guard = 0;
                while (j.next <= now && j.next <= j.end && guard++ < 6)
                {
                    float life01 = Mathf.Clamp01((j.next - j.start) / Mathf.Max(0.01f, j.end - j.start));
                    // 맥박: 처음 세게, 가운데 한 번 더, 끝으로 갈수록 약하게
                    float pressure = Mathf.Lerp(1f, 0.45f, life01) * (0.82f + 0.18f * Mathf.Cos(life01 * Mathf.PI * 4f));
                    for (int i = 0; i < j.per; i++)
                    {
                        Vector3 d = (j.dir + Random.insideUnitSphere * j.spread).normalized;
                        ep.position = j.pos + Random.insideUnitSphere * 0.012f;
                        ep.velocity = d * (Random.Range(j.speedMin, j.speedMax) * pressure);
                        float sw = Random.Range(j.sizeMin, j.sizeMax) * StreakWidth;
                        ep.startSize3D = new Vector3(sw, sw, sw * StreakLength + ep.velocity.magnitude * StreakPerSpeed);
                        ep.startLifetime = Random.Range(0.4f, 0.75f);
                        ep.applyShapeToPosition = false;
                        // 조각 수는 예전 그대로: 그 가운데 60%를 줄기 대신 둥근 방울로 내보낸다. 작은 것이 많고 큰 것은 드물게(줄기 굵기의 0.6~2배, 최대 2.6cm), 줄기보다 조금 느리고 넓게 흩어진다
                        if (blobs == null || Random.value >= 0.6f) drops.Emit(ep, 1);
                        else
                        {
                            float r = Random.value;
                            Vector3 bd = (j.dir + Random.insideUnitSphere * (j.spread * 1.6f + 0.08f)).normalized;
                            ep.position = j.pos + Random.insideUnitSphere * 0.015f;
                            ep.velocity = bd * (Random.Range(j.speedMin, j.speedMax) * pressure * Random.Range(0.55f, 0.9f));
                            ep.startSize = Mathf.Min(0.026f, j.sizeMax * Mathf.Lerp(0.6f, 2.0f, r * r * r));
                            ep.startLifetime = Random.Range(0.45f, 0.85f);
                            blobs.Emit(ep, 1);
                        }
                    }
                    j.next += SpurtStep;
                }
                if (j.next > j.end) spurts[k] = spurts[--spurtCount];
            }
        }

        void EmitKill(Vector3 pos, Vector3 dir)
        {
            Aim(pos, dir);
            // 가는 물줄기 두 가닥: 굵은 가닥(좁게, 빠르게) + 흩어지는 가는 가닥
            Spurt(pos, dir, 0.32f, 3, 2.4f, 4.2f, 6f, 0.011f, 0.018f); // 2026-12-21 5차: 조각 2 → 3개, 굵기 8~14 → 11~18mm(어두운 배경에서 줄기가 약했다)
            Spurt(pos, dir + Vector3.up * 0.15f, 0.2f, 1, 1.6f, 3.2f, 16f, 0.005f, 0.009f);
            mist.Emit(Random.Range(25, 36));

            // 바닥 자국: 칼끝 아래 큰 자국 + 튀는 방향으로 작은 자국들(방울이 떨어지는 시간만큼 늦게)
            Vector3 flat = new Vector3(dir.x, 0f, dir.z);
            flat = flat.sqrMagnitude > 0.0001f ? flat.normalized : emitter.forward;
            QueueDecal(pos + Jitter(0.12f), Random.Range(0.45f, 0.6f), 0.25f);
            int small = Random.Range(2, 4);
            for (int i = 0; i < small; i++)
                QueueDecal(pos + flat * Random.Range(0.25f, 0.75f) + Jitter(0.25f), Random.Range(0.2f, 0.35f), Random.Range(0.35f, 0.6f));
        }

        void EmitHit(Vector3 pos, Vector3 dir)
        {
            Aim(pos, dir);
            // 2026-12-25 Fable 2차 10번 「납작한 붉은 조각 대신 바닥에 번지는 얼룩과 옷에 스미는 무늬」: 조각 줄기는 짧고 가늘게(2 → 1가닥, 길이 0.08 → 0.05초),
            // 대신 잔 방울(안개)을 조금 늘리고, 바닥 자국은 매번(예전 60%) 두 개가 번진다. 옷 얼룩은 부른 쪽(PlayerCombat.DealHit · BloodFx.Stain)이 키운다
            // 2026-12-26 Fable 7차 1번 「보통 베기는 맞은 표시가 거의 안 보임」: 줄기 0.05 → 0.09초 · 방울 굵기 조금 키움, 잔 방울 12~18 → 20~28
            Spurt(pos, dir, 0.09f, 1, 1.6f, 3.2f, 16f, 0.006f, 0.011f);
            mist.Emit(Random.Range(20, 28));
            {
                Vector3 flat = new Vector3(dir.x, 0f, dir.z);
                flat = flat.sqrMagnitude > 0.0001f ? flat.normalized : emitter.forward;
                // 2026-12-25 Fable 3차 7번 「다각형 크기 · 개수 줄이기」: 바닥 자국 0.28~0.4 + 0.15~0.24m → 0.16~0.24 + 0.08~0.14m
                QueueDecal(pos + flat * Random.Range(0.2f, 0.5f) + Jitter(0.15f), Random.Range(0.16f, 0.24f), 0.35f);
                QueueDecal(pos + flat * Random.Range(0.6f, 1.0f) + Jitter(0.2f), Random.Range(0.08f, 0.14f), 0.55f);
            }
        }

        static Vector3 Jitter(float r)
        {
            Vector2 c = Random.insideUnitCircle * r;
            return new Vector3(c.x, 0f, c.y);
        }

        // ---------------------------------------------------------------- 바닥 자국

        /// <summary>from 아래 바닥(인물 충돌체 제외, 위를 향한 면)을 지금 찾아 두고 delay 뒤에 자국을 붙인다.</summary>
        void QueueDecal(Vector3 from, float size, float delay)
        {
            if (decalMat == null || pendingCount >= pending.Length) return;
            int best = FindFloor(from + Vector3.up * 0.4f, 3.5f);
            if (best < 0) return;
            pending[pendingCount++] = new Pending { at = clock + delay, pos = hits[best].point, normal = hits[best].normal, size = size };
        }

        /// <summary>start에서 아래로 쏴서 가장 가까운 바닥(위를 향한 면, 경비·주인공·움직이는 강체 충돌체 제외)의 hits 번호. 없으면 -1.</summary>
        int FindFloor(Vector3 start, float dist)
        {
            int n = Physics.RaycastNonAlloc(start, Vector3.down, hits, dist, ~0, QueryTriggerInteraction.Ignore);
            int best = -1;
            float bestD = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                var c = h.collider;
                if (c == null || h.normal.y < 0.55f || h.distance >= bestD) continue;
                if (c is CharacterController) continue;
                if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) continue;
                if (c.GetComponentInParent<GuardAI>() != null || c.GetComponentInParent<PlayerController>() != null) continue;
                best = i; bestD = h.distance;
            }
            return best;
        }

        /// <summary>데칼 투사 상자를 바닥에 맞춘다: 바닥 위 DecalUp ~ 아래 DecalDown(상자 가운데가 프로젝터 위치), 아래를 보고 무작위로 돌린다.</summary>
        static void SetOnFloor(Transform t, Vector3 floor, Vector3 normal)
        {
            t.SetPositionAndRotation(floor + normal * ((DecalUp - DecalDown) * 0.5f),
                Quaternion.FromToRotation(Vector3.forward, -normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
        }

        /// <summary>옷 얼룩: 상처 바깥 8cm에서 몸 안쪽으로 22cm 깊이만 비춘다(뒤쪽 벽 · 바닥에 묻지 않게). bone의 자식이라 쓰러지는 몸을 따라간다.</summary>
        void PlaceStain(Transform bone, Vector3 pos, Vector3 into, float size)
        {
            if (into.sqrMagnitude < 0.001f) into = bone.forward;
            into.Normalize();
            // 2026-12-22: 투사 얼룩은 경비 옷에서 사진 · 게임 화면에 보이지 않았다 → 몸 겉면을 따라 붙는 메시 얼룩을 먼저 만든다. 겉면을 못 찾을 때만 예전 투사 얼룩
            if (PlaceStainMesh(bone, pos, into, size)) return;
            if (stainMat == null) return;
            int i = nextStain;
            nextStain = (nextStain + 1) % MaxStains;
            var dp = stains[i];
            if (dp == null)
            {
                var go = new GameObject("BloodStain");
                dp = go.AddComponent<DecalProjector>();
                dp.material = stainMat;
                dp.drawDistance = 40f;
                dp.fadeScale = 0.9f;
                dp.uvScale = new Vector2(0.5f, 0.5f);
                stains[i] = dp;
            }
            const float depth = 0.22f, outside = 0.08f;
            dp.transform.SetParent(null, false);
            dp.transform.localScale = Vector3.one;
            dp.transform.SetPositionAndRotation(pos - into * outside, Quaternion.LookRotation(into) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)));
            dp.transform.SetParent(bone, true);
            dp.pivot = new Vector3(0f, 0f, depth * 0.5f); // 상자가 프로젝터 자리에서 앞으로만 뻗는다
            float start = size * 0.45f;
            dp.size = new Vector3(start, start, depth);
            int v = Random.Range(0, 4);
            dp.uvBias = new Vector2((v & 1) * 0.5f, (v >> 1) * 0.5f);
            dp.fadeFactor = 1f;
            stainBorn[i] = Time.time; stainSize[i] = size;
            dp.enabled = decalsShown;
            if (!dp.gameObject.activeSelf) dp.gameObject.SetActive(true);
        }

        // ---------------------------------------------------------------- 옷 얼룩(메시, 2026-12-22)
        // 상처 자리에서 칼이 들어간 방향으로 몸의 그 순간 겉면(스킨 메시를 한 번 구워서)을 찾아, 그 겉면을 따라 휘는 작은 얼룩 판(가장자리가 울퉁불퉁하고 아래로 흘러내린 모양)을 만든다.
        // 불투명 재질이라 투명 정렬 · 데칼 설정과 상관없이 그려진다(웅덩이와 같은 방식). bone의 자식이라 쓰러지는 몸을 따라간다. 처음 55% 크기에서 StainGrow초에 걸쳐 번진다.
        const int StainRings = 5, StainSegs = 20;
        const float StainLift = 0.004f; // 겉면에서 띄우는 높이(m)
        static readonly Color StainMeshColor = new Color(0.20f, 0.011f, 0.010f, 1f); // 4차 사진: 0.50 · 윤기 0.78은 분홍빛 판으로 떴다. 2026-12-28 A묶음 9번: 0.33 → 0.20
        readonly MeshRenderer[] stainMeshes = new MeshRenderer[MaxStains];
        readonly float[] stainMeshBorn = new float[MaxStains];
        int nextStainMesh;
        Material stainMeshMat;
        Mesh bakeTmp;
        readonly System.Collections.Generic.List<Vector3> bakeVerts = new System.Collections.Generic.List<Vector3>();
        readonly System.Collections.Generic.List<int> bakeTris = new System.Collections.Generic.List<int>();
        readonly System.Collections.Generic.List<Vector3> nearTris = new System.Collections.Generic.List<Vector3>(); // 세 점씩(월드)

        // 2026-12-30 칠 때 화면 0.33~0.46초 멈춤: RayNear가 근처 삼각형 2만~11만 개를 광선 101개마다 모두 훑어 한 번에 190~450ms 걸렸다(편집기 실측).
        // 삼각형을 얼룩 방향(into)에 수직인 판 위 칸에 나눠 담고, 광선은 지나는 칸의 삼각형만 본다. 결과는 같다(실측 100/100 같음, 2.4ms)
        Vector3 gridU, gridV; float gridMinU, gridMinV, gridCell; int gridW, gridH; bool gridOn;
        int[] gridStart = new int[0], gridItems = new int[0], gridFill = new int[0], triStamp = new int[0], triRect = new int[0]; int stampNow;
        Vector3[] triArr = new Vector3[0]; // nearTris를 배열로(훑기 빠르게)

        /// <summary>칸 나누기(나눠 하기): 한 프레임 예산(StainBudgetMs)을 넘으면 다음 프레임으로 넘긴다</summary>
        System.Collections.IEnumerator BuildGridSteps(Vector3 into)
        {
            gridOn = false;
            int nv = nearTris.Count, nt = nv / 3;
            if (triArr.Length < nv) triArr = new Vector3[Mathf.NextPowerOfTwo(nv)];
            nearTris.CopyTo(triArr);
            if (nt < 64) yield break; // 적으면 전부 훑는 편이 빠르다
            gridU = Vector3.Cross(into, Vector3.up); if (gridU.sqrMagnitude < 1e-4f) gridU = Vector3.Cross(into, Vector3.right); gridU.Normalize();
            gridV = Vector3.Cross(into, gridU).normalized;
            float ux = gridU.x, uy = gridU.y, uz = gridU.z, vx = gridV.x, vy = gridV.y, vz = gridV.z;
            float minU = float.MaxValue, minV = float.MaxValue, maxU = float.MinValue, maxV = float.MinValue;
            for (int i = 0; i < nv; i++) { Vector3 q = triArr[i]; float u = q.x * ux + q.y * uy + q.z * uz, v = q.x * vx + q.y * vy + q.z * vz; if (u < minU) minU = u; if (u > maxU) maxU = u; if (v < minV) minV = v; if (v > maxV) maxV = v; }
            gridCell = Mathf.Max(0.015f, Mathf.Max(maxU - minU, maxV - minV) / 48f);
            gridMinU = minU; gridMinV = minV;
            gridW = Mathf.Clamp(Mathf.FloorToInt((maxU - minU) / gridCell) + 1, 1, 256); gridH = Mathf.Clamp(Mathf.FloorToInt((maxV - minV) / gridCell) + 1, 1, 256);
            int cells = gridW * gridH;
            if (gridStart.Length < cells + 1) gridStart = new int[cells + 1]; else System.Array.Clear(gridStart, 0, cells + 1);
            if (gridFill.Length < cells) gridFill = new int[cells]; else System.Array.Clear(gridFill, 0, cells);
            if (triStamp.Length < nt) triStamp = new int[Mathf.NextPowerOfTwo(nt)]; else System.Array.Clear(triStamp, 0, nt);
            if (triRect.Length < nt * 4) triRect = new int[Mathf.NextPowerOfTwo(nt * 4)];
            stampNow = 0;
            // 첫 훑기: 삼각형마다 덮는 칸 사각형을 적고 칸마다 개수를 센다
            for (int t = 0; t < nt; t++)
            {
                Vector3 a = triArr[t * 3], b = triArr[t * 3 + 1], c = triArr[t * 3 + 2];
                float ua = a.x * ux + a.y * uy + a.z * uz, ub = b.x * ux + b.y * uy + b.z * uz, uc = c.x * ux + c.y * uy + c.z * uz;
                float va = a.x * vx + a.y * vy + a.z * vz, vb = b.x * vx + b.y * vy + b.z * vz, vc = c.x * vx + c.y * vy + c.z * vz;
                int x0 = CellX(Mathf.Min(ua, Mathf.Min(ub, uc))), x1 = CellX(Mathf.Max(ua, Mathf.Max(ub, uc))), y0 = CellY(Mathf.Min(va, Mathf.Min(vb, vc))), y1 = CellY(Mathf.Max(va, Mathf.Max(vb, vc)));
                int r = t * 4; triRect[r] = x0; triRect[r + 1] = x1; triRect[r + 2] = y0; triRect[r + 3] = y1;
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) gridStart[y * gridW + x]++;
                if ((t & 2047) == 2047 && OverBudget()) { Slice("칸1"); yield return null; stainSw.Restart(); }
            }
            int sum = 0; for (int ci = 0; ci < cells; ci++) { int k = gridStart[ci]; gridStart[ci] = sum; sum += k; } gridStart[cells] = sum;
            if (gridItems.Length < sum) gridItems = new int[Mathf.NextPowerOfTwo(sum)];
            // 둘째 훑기: 적어 둔 사각형대로 담는다
            for (int t = 0; t < nt; t++)
            {
                int r = t * 4, x0 = triRect[r], x1 = triRect[r + 1], y0 = triRect[r + 2], y1 = triRect[r + 3];
                for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) { int ci = y * gridW + x; gridItems[gridStart[ci] + gridFill[ci]++] = t; }
                if ((t & 4095) == 4095 && OverBudget()) { Slice("칸2"); yield return null; stainSw.Restart(); }
            }
            gridOn = true;
        }
        int CellX(float u) { return Mathf.Clamp(Mathf.FloorToInt((u - gridMinU) / gridCell), 0, gridW - 1); }
        int CellY(float v) { return Mathf.Clamp(Mathf.FloorToInt((v - gridMinV) / gridCell), 0, gridH - 1); }

        /// <summary>삼각형 하나와 선의 교차(Möller–Trumbore). 맞으면 best · p · n을 바꾼다</summary>
        bool RayTri(int i, Vector3 o, Vector3 d, ref float best, ref Vector3 p, ref Vector3 n)
        {
            Vector3 a = triArr[i], e1 = triArr[i + 1] - a, e2 = triArr[i + 2] - a;
            Vector3 h = Vector3.Cross(d, e2);
            float det = Vector3.Dot(e1, h);
            if (det > -1e-9f && det < 1e-9f) return false;
            float inv = 1f / det;
            Vector3 s = o - a;
            float u = Vector3.Dot(s, h) * inv;
            if (u < 0f || u > 1f) return false;
            Vector3 q = Vector3.Cross(s, e1);
            float v = Vector3.Dot(d, q) * inv;
            if (v < 0f || u + v > 1f) return false;
            float t = Vector3.Dot(e2, q) * inv;
            if (t <= 1e-4f || t >= best) return false;
            best = t; p = o + d * t;
            n = Vector3.Cross(e1, e2).normalized; if (Vector3.Dot(n, d) > 0f) n = -n;
            return true;
        }

        /// <summary>선(o → d, 길이 maxT)이 nearTris와 만나는 가장 가까운 점. 없으면 false. n = 그 면의 법선(선을 마주 보는 쪽)</summary>
        bool RayNear(Vector3 o, Vector3 d, float maxT, out Vector3 p, out Vector3 n)
        {
            float best = maxT; p = Vector3.zero; n = -d; bool hit = false;
            if (!gridOn)
            {
                for (int i = 0; i + 2 < nearTris.Count; i += 3) hit |= RayTri(i, o, d, ref best, ref p, ref n);
                return hit;
            }
            // 선분(o → o + d·maxT)이 판 위에서 덮는 칸 사각형만 본다. 같은 삼각형은 한 번만
            Vector3 e = o + d * maxT;
            float u0 = Vector3.Dot(o, gridU), u1 = Vector3.Dot(e, gridU), v0 = Vector3.Dot(o, gridV), v1 = Vector3.Dot(e, gridV);
            int x0 = CellX(Mathf.Min(u0, u1)), x1 = CellX(Mathf.Max(u0, u1)), y0 = CellY(Mathf.Min(v0, v1)), y1 = CellY(Mathf.Max(v0, v1)); // 만나는 점은 삼각형 칸 사각형과 선분 칸 사각형에 함께 든다
            if (++stampNow == int.MaxValue) { System.Array.Clear(triStamp, 0, triStamp.Length); stampNow = 1; }
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                int ci = y * gridW + x;
                for (int k = gridStart[ci]; k < gridStart[ci + 1]; k++)
                {
                    int t = gridItems[k];
                    if (triStamp[t] == stampNow) continue;
                    triStamp[t] = stampNow;
                    hit |= RayTri(t * 3, o, d, ref best, ref p, ref n);
                }
            }
            return hit;
        }

        // 2026-12-30 감독 「14~22ms도 60fps 한 프레임(16.7ms)을 넘는다 → 다음 몇 프레임에 나눠」: 얼룩은 줄을 세워 한 프레임에 StainBudgetMs까지만 계산한다.
        // 계산은 뼈에 붙은 좌표(뼈 자리 · 방향, 배율 없음)로 해서 몇 프레임 사이 자세가 바뀌어도 얼룩이 뼈에 맞게 붙는다. 얼룩은 1~4프레임 늦게 보인다
        const float StainBudgetMs = 4f; // 2026-12-30 8차 기록: 3ms · 첫 조각을 맞은 프레임에서 바로 해 한 프레임 24.8ms, 얼룩 하나 9~20프레임 → 다음 프레임부터 · 삼각형 2048개마다 끊기 · 4ms
        struct StainReq { public Transform bone; public Vector3 posF, intoF, upF; public float size; public int seed; }
        readonly System.Collections.Generic.Queue<StainReq> stainQueue = new System.Collections.Generic.Queue<StainReq>();
        bool stainRunning;
        readonly System.Diagnostics.Stopwatch stainSw = new System.Diagnostics.Stopwatch();
        bool OverBudget() { return stainSw.Elapsed.TotalMilliseconds > StainBudgetMs; }
        /// <summary>시험용: 얼룩 계산이 한 프레임에 쓴 가장 긴 시간(ms) · 얼룩 하나에 걸린 프레임 수</summary>
        public static float StainWorstSliceMs, StainLastFrames;

        void OnDisable() { stainQueue.Clear(); stainRunning = false; }

        bool PlaceStainMesh(Transform bone, Vector3 pos, Vector3 into, float size)
        {
            var root = bone.GetComponentInParent<Animator>();
            if (root == null || dropMat == null || size < 0.02f || !isActiveAndEnabled) return false;
            Quaternion inv = Quaternion.Inverse(bone.rotation);
            stainQueue.Enqueue(new StainReq { bone = bone, posF = inv * (pos - bone.position), intoF = inv * into, upF = inv * Vector3.up, size = size, seed = Random.Range(0, 1000) });
            if (!stainRunning) { stainRunning = true; StartCoroutine(StainRunner()); }
            return true;
        }

        System.Collections.IEnumerator StainRunner()
        {
            while (stainQueue.Count > 0)
            {
                var r = stainQueue.Dequeue();
                if (r.bone == null) continue;
                int f0 = Time.frameCount;
                yield return StainJob(r);
                StainLastFrames = Time.frameCount - f0 + 1;
            }
            stainRunning = false;
        }

        public static string StainWorstWhere = "";
        public static float StainBakeWorstMs;
        void Slice(string where) { float ms = (float)stainSw.Elapsed.TotalMilliseconds; if (ms > StainWorstSliceMs) { StainWorstSliceMs = ms; StainWorstWhere = where; } }

        System.Collections.IEnumerator StainJob(StainReq req)
        {
            yield return null; // 맞은 프레임(피 · 소리 · 불꽃이 몰린 프레임)에서는 하지 않는다
            stainSw.Restart();
            Transform bone = req.bone;
            var root = bone.GetComponentInParent<Animator>();
            if (root == null) yield break;
            float size = req.size;
            float reach = size * 0.5f + 0.2f;
            nearTris.Clear(); gridOn = false; int triCount = 0;
            if (bakeTmp == null) bakeTmp = new Mesh { name = "BloodStainBake (runtime)" };
            var smrs = root.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (int si = 0; si < smrs.Length; si++)
            {
                var smr = smrs[si];
                if (bone == null) yield break;
                if (smr == null || !smr.enabled || smr.sharedMesh == null) continue;
                Vector3 posW = bone.position + bone.rotation * req.posF;
                if ((smr.bounds.ClosestPoint(posW) - posW).sqrMagnitude > reach * reach) continue;
                if (OverBudget()) { Slice("굽기전"); yield return null; stainSw.Restart(); if (bone == null || smr == null) yield break; posW = bone.position + bone.rotation * req.posF; }
                stainSw.Restart(); smr.BakeMesh(bakeTmp, true);
                float bakeMs = (float)stainSw.Elapsed.TotalMilliseconds; if (bakeMs > StainBakeWorstMs) StainBakeWorstMs = bakeMs;
                bakeTmp.GetVertices(bakeVerts);
                if (bakeVerts.Count == 0) continue;
                // 메시 → 뼈 좌표(배율 없음)
                Matrix4x4 m = Matrix4x4.TRS(bone.position, bone.rotation, Vector3.one).inverse * smr.transform.localToWorldMatrix;
                Vector3 lp = smr.transform.InverseTransformPoint(posW);
                float lr = reach / Mathf.Max(1e-4f, Mathf.Min(smr.transform.lossyScale.x, Mathf.Min(smr.transform.lossyScale.y, smr.transform.lossyScale.z)));
                float lr2 = lr * lr;
                for (int sub = 0; sub < bakeTmp.subMeshCount; sub++)
                {
                    if (bakeTmp.GetTopology(sub) != MeshTopology.Triangles) continue;
                    bakeTmp.GetTriangles(bakeTris, sub);
                    for (int i = 0; i + 2 < bakeTris.Count; i += 3)
                    {
                        if (++triCount >= 2048) { triCount = 0; if (OverBudget()) { Slice("모으기"); yield return null; stainSw.Restart(); } } // 먼 것까지 삼각형 2048개마다(굽힌 메시 · 목록은 이 일만 쓴다)
                        Vector3 a = bakeVerts[bakeTris[i]];
                        if ((a - lp).sqrMagnitude > lr2) continue;
                        nearTris.Add(m.MultiplyPoint3x4(a)); nearTris.Add(m.MultiplyPoint3x4(bakeVerts[bakeTris[i + 1]])); nearTris.Add(m.MultiplyPoint3x4(bakeVerts[bakeTris[i + 2]]));
                    }
                }
                if (OverBudget()) { Slice("메시하나"); yield return null; stainSw.Restart(); }
            }
            Vector3 pos = req.posF, into = req.intoF, upF = req.upF; // 여기부터는 모두 뼈 좌표
            yield return BuildGridSteps(into);
            stainSw.Restart(); // 안쪽 코루틴이 끝나면 다음 프레임에 이어지므로 여기서 다시 잰다(5판: 프레임 사이가 한 조각 57ms로 잡히던 것)
            // 겉면을 못 읽으면(읽기 꺼진 메시 등) 상처 자리에 칼 방향을 마주 보는 평평한 얼룩으로 붙인다
            Vector3 P = pos, N = -into;
            bool surf = nearTris.Count >= 9 && RayNear(pos - into * 0.4f, into, 0.9f, out P, out N);
            if (!surf) { nearTris.Clear(); gridOn = false; P = pos; N = -into; }

            // 얼룩 판: 가운데 + 고리 StainRings개 × StainSegs. 가장자리 반지름은 각도마다 다르고, 아래쪽으로 길게 흘러내린다
            Vector3 U = Vector3.Cross(N, upF); if (U.sqrMagnitude < 1e-4f) U = Vector3.Cross(N, Vector3.forward); U.Normalize();
            Vector3 V = Vector3.Cross(N, U); // 겉면 위에서 아래쪽(중력) 방향
            if (Vector3.Dot(V, upF) > 0f) V = -V;
            int seed = req.seed;
            int vc = 1 + StainRings * StainSegs;
            var verts = new Vector3[vc]; var norms = new Vector3[vc]; var uvs = new Vector2[vc];
            verts[0] = P + N * StainLift; norms[0] = N; uvs[0] = new Vector2(0.5f, 0.5f); // 뼈 좌표로 모은 뒤 끝에 바꾼다
            for (int s = 0; s < StainSegs; s++)
            {
                float th = s * Mathf.PI * 2f / StainSegs;
                Vector3 dir = U * Mathf.Cos(th) + V * Mathf.Sin(th);
                float down = Mathf.Max(0f, Vector3.Dot(dir, V));
                float edge = size * 0.5f * (0.62f + 0.38f * ValueNoise(s * 0.9f, seed * 0.37f, seed, StainSegs)) * (1f + 0.9f * down * down * down * (0.5f + ValueNoise(s * 2.3f, 7.1f, seed + 5, StainSegs)));
                Vector3 prev = P + N * StainLift, prevN = N;
                for (int r = 1; r <= StainRings; r++)
                {
                    Vector3 q = P + dir * (edge * r / StainRings);
                    Vector3 hp, hn;
                    if (!surf) { prev = q + N * StainLift; prevN = N; }
                    else if (RayNear(q + N * 0.12f, -N, 0.3f, out hp, out hn) && Vector3.Dot(hn, N) > 0.2f) { prev = hp + hn * StainLift; prevN = hn; }
                    int vi = 1 + (r - 1) * StainSegs + s;
                    verts[vi] = prev;
                    norms[vi] = prevN;
                    uvs[vi] = new Vector2(0.5f + 0.5f * Mathf.Cos(th) * r / StainRings, 0.5f + 0.5f * Mathf.Sin(th) * r / StainRings);
                }
                if (OverBudget()) { Slice("고리"); yield return null; stainSw.Restart(); }
            }
            Slice("고리끝"); yield return null; stainSw.Restart(); // 판 만들기 · 붙이기는 다음 프레임에 따로
            var tri = new int[StainSegs * 3 + (StainRings - 1) * StainSegs * 6];
            int ti = 0;
            for (int s = 0; s < StainSegs; s++)
            {
                int s1 = (s + 1) % StainSegs;
                tri[ti++] = 0; tri[ti++] = 1 + s; tri[ti++] = 1 + s1;
                for (int r = 1; r < StainRings; r++)
                {
                    int a = 1 + (r - 1) * StainSegs + s, b = 1 + (r - 1) * StainSegs + s1, c = 1 + r * StainSegs + s, d = 1 + r * StainSegs + s1;
                    tri[ti++] = a; tri[ti++] = c; tri[ti++] = b;
                    tri[ti++] = b; tri[ti++] = c; tri[ti++] = d;
                }
            }
            if (bone == null) yield break;
            // 뼈 좌표(배율 없음) → 지금 뼈의 로컬(배율 포함). 예전과 같은 붙이는 방식
            Vector3 lP = bone.InverseTransformPoint(bone.position + bone.rotation * verts[0]);
            for (int i = 0; i < vc; i++)
            {
                Vector3 w = bone.position + bone.rotation * verts[i];
                verts[i] = bone.InverseTransformPoint(w) - lP;
                norms[i] = bone.InverseTransformDirection(bone.rotation * norms[i]);
            }
            verts[0] = Vector3.zero;
            StainMat();
            int k = nextStainMesh; nextStainMesh = (nextStainMesh + 1) % MaxStains;
            var mr = stainMeshes[k];
            if (mr == null)
            {
                var go = new GameObject("BloodStainMesh");
                go.AddComponent<MeshFilter>().sharedMesh = new Mesh { name = "BloodStainMesh (runtime)" };
                mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = stainMeshMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                stainMeshes[k] = mr;
            }
            var mesh = mr.GetComponent<MeshFilter>().sharedMesh;
            mesh.Clear();
            mesh.vertices = verts; mesh.normals = norms; mesh.uv = uvs; mesh.triangles = tri;
            mesh.RecalculateBounds();
            mr.transform.SetParent(bone, false);
            mr.transform.localPosition = lP; mr.transform.localRotation = Quaternion.identity; mr.transform.localScale = Vector3.one * 0.55f;
            stainMeshBorn[k] = Time.time;
            mr.enabled = decalsShown;
            if (!mr.gameObject.activeSelf) mr.gameObject.SetActive(true);
            Slice("붙이기");
        }

        Material StainMat()
        {
            if (stainMeshMat != null) return stainMeshMat;
            stainMeshMat = new Material(dropMat) { name = "SP_BloodStainMesh (runtime)" };
            SPRender.SetColor(stainMeshMat, StainMeshColor);
            if (stainMeshMat.HasProperty("_Smoothness")) stainMeshMat.SetFloat("_Smoothness", 0.55f); // 젖은 윤기(약하게)
            if (stainMeshMat.HasProperty("_SupportDecals")) stainMeshMat.SetFloat("_SupportDecals", 0f);
            if (stainMeshMat.HasProperty("_DoubleSidedEnable")) stainMeshMat.SetFloat("_DoubleSidedEnable", 1f); // 감는 방향과 상관없이 그려지게
            HDMaterial.ValidateMaterial(stainMeshMat);
            return stainMeshMat;
        }

        // ---------------------------------------------------------------- 등 뒤 암살: 실제 시간으로 이어 뿜기(2026-12-22, PlayerTools의 코루틴에서 옮김)
        int burstLeft, burstDone; float burstNext, burstGap, burstMark, burstMarkSmall; Vector3 burstAt, burstDir;

        /// <summary>등 뒤 암살의 찌르는 순간: realSeconds초(실제 시간) 동안 피가 실제 시간으로 날고, 처음에 spurts번(gap초 간격, 실제 시간) 작게 이어 뿜는다.
        /// 두 번째 뿜을 때 바닥에 작은 핏자국 두 개(상처 아래 지름 floorMark, 튄 쪽 floorMarkSmall — 0이면 없음). 「피 표현」이 꺼져 있으면 아무것도 안 한다</summary>
        public static void BackStab(Vector3 at, Vector3 dir, float realSeconds, int spurts, float gap, float floorMark, float floorMarkSmall)
        {
            var b = Get();
            if (b == null || dir.sqrMagnitude < 1e-6f) return;
            RealTime(Mathf.Max(0.1f, realSeconds));
            b.burstAt = at; b.burstBegan = Time.unscaledTime; b.burstDir = dir; b.burstLeft = Mathf.Clamp(spurts, 0, 10); b.burstDone = 0;
            b.burstGap = Mathf.Max(0.01f, gap); b.burstNext = Time.unscaledTime; b.burstMark = floorMark; b.burstMarkSmall = floorMarkSmall;
            b.RunBurst();
        }

        void RunBurst()
        {
            int guard = 0;
            while (burstLeft > 0 && Time.unscaledTime >= burstNext && guard++ < 3)
            {
                Vector3 side = Vector3.Cross(Vector3.up, burstDir); side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.right;
                // 한 방향으로 좁게 모아 줄기로 읽히게(양옆으로 나누면 절반은 두 몸 뒤에 가린다)
                EmitHit(burstAt, burstDir + side * Random.Range(-0.07f, 0.07f) + Vector3.up * Random.Range(-0.06f, 0.08f));
                if (burstDone == 1)
                {
                    // 바닥 핏자국: 상처 아래와 튄 쪽에 작게 고인다(몸 아래 큰 웅덩이는 GuardStatusIndicator가 쓰러진 뒤에 만든다)
                    Vector3 flat = new Vector3(burstDir.x, 0f, burstDir.z); flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : side;
                    if (burstMark > 0.01f) PlacePool(burstAt + flat * 0.12f, burstMark, 1.2f, null);
                    if (burstMarkSmall > 0.01f) PlacePool(burstAt + flat * 0.55f + side * 0.12f, burstMarkSmall, 0.8f, null);
                }
                burstDone++; burstLeft--; burstNext += burstGap;
            }
        }

        // ---------------------------------------------------------------- 주인공 몸에 닿은 방울 지우기(2026-12-22 5차)
        // 실행 163934 사진: 등 뒤 암살에서 되튄 붉은 방울이 주인공 도포 앞에 흩어져 공중에 뜬 것처럼 보였다(입자는 몸과 부딪히지 않는다).
        // → 지정한 실제 시간 동안 주인공 몸 둘레(발밑 기준: 옆으로 radius, 앞으로 radius × 1.2, 키 1.9m)에 들어온 방울은 바로 없앤다(옷에 스며든 것처럼)
        Transform avoidRoot; Vector3 avoidFwd; float avoidRadius, avoidUntil;
        /// <summary>AvoidBody로 지운 방울 수(시험 기록용, 누적)</summary>
        public static int AvoidKilled;
        ParticleSystem.Particle[] avoidBuf;

        /// <summary>realSeconds초(실제 시간) 동안 body(주인공 뿌리) 몸 둘레에 들어온 피 방울을 지운다. 몸 앞쪽 경계는 지금 body가 보는 방향 기준</summary>
        public static void AvoidBody(Transform body, float radius, float realSeconds)
        {
            var b = Get();
            if (b == null || body == null || radius <= 0.01f) return;
            b.avoidRoot = body; b.avoidRadius = radius; b.avoidUntil = Time.unscaledTime + Mathf.Max(0.1f, realSeconds);
            Vector3 f = body.forward; f.y = 0f; b.avoidFwd = f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
        }

        // 시험 기록용(2026-12-22 8차): 살아 있는 피 방울과 인물 몸(뼈 마디를 둥근 막대로 본 것: 몸통 0.15m · 머리 0.12 · 다리(도포 자락 포함) 0.14 · 팔 0.06 · 손 0.05) 사이 가장 짧은 거리(m). 방울이 없으면 무한대
        static readonly (HumanBodyBones a, HumanBodyBones b, float r)[] BodySegs =
        {
            (HumanBodyBones.Hips, HumanBodyBones.Spine, 0.15f), (HumanBodyBones.Spine, HumanBodyBones.Chest, 0.15f), (HumanBodyBones.Chest, HumanBodyBones.Neck, 0.15f), (HumanBodyBones.Neck, HumanBodyBones.Head, 0.08f),
            (HumanBodyBones.Head, HumanBodyBones.Head, 0.12f),
            (HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, 0.06f), (HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, 0.05f), (HumanBodyBones.LeftHand, HumanBodyBones.LeftHand, 0.05f),
            (HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, 0.06f), (HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, 0.05f), (HumanBodyBones.RightHand, HumanBodyBones.RightHand, 0.05f),
            (HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, 0.14f), (HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, 0.12f),
            (HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, 0.14f), (HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, 0.12f),
        };
        /// <summary>시험 기록용(10차): 마지막 MinGapToBody에서 가장 가까웠던 뼈 마디 번호와 방울 자리</summary>
        public static int MinGapSeg = -1; public static Vector3 MinGapDrop;
        public static string SegName(int i) => i >= 0 && i < BodySegs.Length ? $"{BodySegs[i].a}~{BodySegs[i].b}" : "-";
        float burstBegan = -99f;
        /// <summary>시험 기록용(10차): 방금(실제 0.5초 안) 시작한 등 뒤 암살 피의 시작 자리 · 방향</summary>
        public static bool BurstStart(out Vector3 at, out Vector3 dir)
        {
            at = inst != null ? inst.burstAt : Vector3.zero; dir = inst != null ? inst.burstDir : Vector3.zero;
            return inst != null && inst.burstDone > 0 && Time.unscaledTime - inst.burstBegan < 0.5f;
        }
        public static float MinGapToBody(Animator body)
        {
            MinGapSeg = -1;
            if (inst == null || body == null || !body.isHuman) return float.PositiveInfinity;
            var segA = new Vector3[BodySegs.Length]; var segB = new Vector3[BodySegs.Length]; var ok = new bool[BodySegs.Length];
            for (int i = 0; i < BodySegs.Length; i++)
            {
                Transform ta = body.GetBoneTransform(BodySegs[i].a), tb = body.GetBoneTransform(BodySegs[i].b);
                if (ta == null) continue; if (tb == null) tb = ta;
                segA[i] = ta.position; segB[i] = tb.position; ok[i] = true;
            }
            float best = float.PositiveInfinity;
            foreach (var ps in new[] { inst.drops, inst.blobs, inst.mist })
            {
                if (ps == null || ps.particleCount == 0) continue;
                if (inst.avoidBuf == null || inst.avoidBuf.Length < ps.main.maxParticles) inst.avoidBuf = new ParticleSystem.Particle[Mathf.Max(256, ps.main.maxParticles)];
                int n = ps.GetParticles(inst.avoidBuf);
                for (int k = 0; k < n; k++)
                {
                    if (inst.avoidBuf[k].remainingLifetime <= 0f) continue;
                    Vector3 p = inst.avoidBuf[k].position;
                    for (int i = 0; i < BodySegs.Length; i++)
                    {
                        if (!ok[i]) continue;
                        Vector3 ab = segB[i] - segA[i]; float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - segA[i], ab) / ab.sqrMagnitude) : 0f;
                        float d = (p - (segA[i] + ab * t)).magnitude - BodySegs[i].r;
                        if (d < best) { best = d; MinGapSeg = i; MinGapDrop = p; }
                    }
                }
            }
            return best;
        }

        void KillInBody(ParticleSystem ps)
        {
            if (ps == null || ps.particleCount == 0) return;
            if (avoidBuf == null || avoidBuf.Length < ps.main.maxParticles) avoidBuf = new ParticleSystem.Particle[Mathf.Max(256, ps.main.maxParticles)];
            int n = ps.GetParticles(avoidBuf);
            Vector3 o = avoidRoot.position, r = Vector3.Cross(Vector3.up, avoidFwd);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = avoidBuf[i].position - o;
                if (d.y < -0.05f || d.y > 1.9f) continue;
                float fw = Vector3.Dot(d, avoidFwd), lat = Vector3.Dot(d, r);
                // 6차: 앞 경계 0.6배(0.18m)는 도포 자락이 앞으로 퍼진 허리 아래를 못 덮었다 → 1.2배(0.36m). 피가 나오는 자리(경비 옆구리, 발밑에서 앞 0.6m 안팎)는 이 밖이다
                if (Mathf.Abs(lat) < avoidRadius && fw < avoidRadius * 1.2f && fw > -avoidRadius * 0.8f) { avoidBuf[i].remainingLifetime = 0f; any = true; AvoidKilled++; }
            }
            if (any) ps.SetParticles(avoidBuf, n);
        }

        // ---------------------------------------------------------------- 칼날에 묻은 피(2026-12-22)
        Transform coat;

        /// <summary>칼날에 피를 묻힌다: blade(칼 소품)의 자식으로, 칼끝 tip에서 손잡이 쪽으로 length만큼 날을 감싸는 얇은 피막. ClearCoat로 지운다(칼을 집어넣을 때)</summary>
        public static void Coat(Transform knifeRoot, Vector3 tip, Vector3 dir, float length)
        {
            var b = Get();
            if (b == null || knifeRoot == null || b.dropMat == null || dir.sqrMagnitude < 1e-6f || length < 0.01f) return;
            dir.Normalize();
            // 칼 메시: 칼끝을 품은 가장 작은 메시
            MeshRenderer knife = null; float bestVol = float.MaxValue;
            foreach (var r in knifeRoot.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (b.coat != null && r.transform == b.coat) continue;
                var bb = r.bounds; bb.Expand(0.03f);
                if (!bb.Contains(tip)) continue;
                float vol = bb.size.x * bb.size.y * bb.size.z;
                if (vol < bestVol) { bestVol = vol; knife = r; }
            }
            if (knife == null) return;
            // 날의 얇은 쪽: 메시 축 셋 가운데 날 방향과 가장 나란한 것을 빼고, 남은 둘 중 크기가 작은 축
            Vector3 thin = Vector3.Cross(dir, Vector3.up); float width = 0.022f;
            var mf = knife.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null)
            {
                Transform kt = knife.transform;
                Vector3 e = Vector3.Scale(mf.sharedMesh.bounds.size, kt.lossyScale);
                Vector3[] ax = { kt.right, kt.up, kt.forward }; float[] ex = { Mathf.Abs(e.x), Mathf.Abs(e.y), Mathf.Abs(e.z) };
                int along = 0;
                for (int i = 1; i < 3; i++) if (Mathf.Abs(Vector3.Dot(ax[i], dir)) > Mathf.Abs(Vector3.Dot(ax[along], dir))) along = i;
                int a1 = (along + 1) % 3, a2 = (along + 2) % 3;
                int th = ex[a1] <= ex[a2] ? a1 : a2, wd = th == a1 ? a2 : a1;
                thin = ax[th]; width = Mathf.Clamp(ex[wd] * 0.7f, 0.012f, 0.03f);
            }
            thin = Vector3.ProjectOnPlane(thin, dir);
            if (thin.sqrMagnitude < 1e-6f) thin = Vector3.Cross(dir, Vector3.right);
            if (b.coat == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "BloodCoat";
                var col = go.GetComponent<Collider>(); if (col != null) Destroy(col);
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = b.StainMat();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                b.coat = go.transform;
            }
            // 날을 감싸는 납작한 피막: 길이 length, 너비는 날보다 좁게, 두께 7mm(날 면 위로 살짝 도드라진다)
            b.coat.SetParent(null, false);
            b.coat.SetPositionAndRotation(tip - dir * (length * 0.5f), Quaternion.LookRotation(dir, thin.normalized));
            b.coat.localScale = new Vector3(width, 0.007f, length);
            b.coat.SetParent(knife.transform, true);
            b.coat.gameObject.SetActive(true);
        }

        public static void ClearCoat()
        {
            if (inst != null && inst.coat != null) inst.coat.gameObject.SetActive(false);
        }

        bool PlacePool(Vector3 from, float size, float growTime, Transform body)
        {
            if (poolMat == null)
            {
                Debug.Log($"[BloodFx] 웅덩이 실패: 웅덩이 재질 없음. 요청 위치 {from:F2}, 지름 {size:0.00}m");
                return false;
            }
            // 몸은 바닥에서 0.1~0.3m 위: 조금 위에서 쏴서 몸이 바닥 아래로 살짝 파묻혀도 찾게 한다
            int best = FindFloor(from + Vector3.up * 0.5f, 2.5f);
            if (best < 0)
            {
                Debug.Log($"[BloodFx] 웅덩이 실패: 바닥을 못 찾음(몸 {from:F2}에서 0.5m 위 → 아래 2.5m, 위를 향한 면 없음)");
                return false;
            }
            Vector3 pos = hits[best].point, normal = hits[best].normal;
            Collider floorCol = hits[best].collider;

            int i = nextPool;
            nextPool = (nextPool + 1) % MaxPools; // 꽉 차면 가장 오래된 웅덩이부터 덮어쓴다
            var mr = pools[i];
            if (mr == null)
            {
                var go = new GameObject("BloodPool");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = PoolMesh();
                mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = poolMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // 그림자는 드리우지 않는다(받기만 한다)
                pools[i] = mr;
            }
            Transform t = mr.transform;
            t.SetPositionAndRotation(pos + normal * PoolLift,
                Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            float start = size * PoolStartRatio;
            t.localScale = new Vector3(start, 1f, start);
            poolBorn[i] = Time.time;
            poolSize[i] = size;
            poolGrow[i] = Mathf.Max(0.05f, growTime);
            poolLog[i] = 0;
            poolFollow[i] = body;
            poolFollowAt[i] = body != null ? body.position : from;
            mr.enabled = decalsShown;
            if (!mr.gameObject.activeSelf) mr.gameObject.SetActive(true);

            Debug.Log($"[BloodFx] 웅덩이 성공 #{i}: 바닥 {pos:F2}(몸 {from:F2}), 목표 지름 {size:0.00}m(처음 {start:0.00}m), {poolGrow[i]:0.0}초에 걸쳐 번짐, " +
                      $"바닥 충돌체 \"{floorCol.name}\"(레이어 {LayerMask.LayerToName(floorCol.gameObject.layer)}), 법선 {normal:F2}, " +
                      $"바닥 메시(재질 셰이더 {poolMat.shader.name}), 렌더러 {(mr.enabled && mr.gameObject.activeInHierarchy ? "켜짐" : "꺼짐")}, " +
                      PoolMatDiag(mr));
            return true;
        }

        /// <summary>2026-12-28 A묶음 9번: 웅덩이가 어둡게 칠해졌는지(색 지도가 실제로 붙었는지) 확정하는 진단</summary>
        static string PoolMatDiag(MeshRenderer mr)
        {
            var m = mr != null ? mr.sharedMaterial : null;
            if (m == null) return "렌더러 재질 없음";
            string tex = m.HasProperty("_BaseColorMap") ? (m.GetTexture("_BaseColorMap") != null ? m.GetTexture("_BaseColorMap").name : "없음") : "속성 없음";
            string col = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").ToString("F3") : "속성 없음";
            string emi = m.HasProperty("_EmissiveColor") ? m.GetColor("_EmissiveColor").ToString("F3") : "속성 없음";
            return $"렌더러 재질 \"{m.name}\", 색 지도 {tex}, 바탕색 {col}, 발광 {emi}, 색 지도 키워드 {(m.IsKeywordEnabled("_BASECOLORMAP") || m.IsKeywordEnabled("_COLORMAP") ? "켜짐" : "꺼짐")}";
        }

        /// <summary>진단 로그(만든 뒤 0.5초 · 2초 · 4초): 실제 지름, 위치, 카메라에 그려지는지, 만든 뒤 몸이 움직인 거리.
        /// 첫 번째(0.5초) 때 몸이 PoolFollowDist보다 더 미끄러져 있으면 웅덩이를 몸 아래로 한 번 옮긴다.</summary>
        void LogPool(int i)
        {
            var mr = pools[i];
            Transform t = mr.transform;
            int step = poolLog[i]++;
            string moved = "";
            Transform f = poolFollow[i];
            if (f != null)
            {
                Vector3 d = f.position - poolFollowAt[i];
                d.y = 0f;
                var g = f.GetComponentInParent<GuardAI>();
                bool dragged = g != null && g.BeingDragged;
                moved = $", 만든 뒤 몸이 움직인 거리 {d.magnitude:0.00}m" + (dragged ? "(끌려가는 중)" : "");
                if (step == 0 && !dragged && d.magnitude > PoolFollowDist)
                {
                    int best = FindFloor(t.position + d + Vector3.up * 0.6f, 2.5f);
                    if (best >= 0)
                    {
                        t.position = hits[best].point + hits[best].normal * PoolLift;
                        poolFollowAt[i] = f.position;
                        moved += " → 웅덩이를 몸 아래로 옮김";
                    }
                    else moved += " → 옮길 자리의 바닥을 못 찾아 그대로 둠";
                }
            }
            var cam = Camera.main;
            string camInfo = cam == null ? "주 카메라 없음" : $"카메라 거리 {Vector3.Distance(cam.transform.position, t.position):0.0}m";
            Debug.Log($"[BloodFx] 웅덩이 #{i} {PoolLogAt[step]:0.0}초: 지금 지름 {t.localScale.x:0.00}m(목표 {poolSize[i]:0.00}m), 위치 {t.position:F2}, " +
                      $"렌더러 {(mr.enabled ? "켜짐" : "꺼짐(피 표현 설정)")}, 카메라에 그려짐 {(mr.isVisible ? "예" : "아니오(화면 밖이거나 가려 내짐)")}, {camInfo}{moved}");
        }

        void Place(in Pending p)
        {
            int i = nextDecal;
            nextDecal = (nextDecal + 1) % MaxDecals; // 꽉 차면 가장 오래된 것부터 덮어쓴다
            var dp = decals[i];
            if (dp == null)
            {
                var go = new GameObject("BloodDecal");
                go.transform.SetParent(transform, false);
                dp = go.AddComponent<DecalProjector>();
                dp.material = decalMat;
                dp.pivot = Vector3.zero;
                dp.drawDistance = 40f;
                dp.fadeScale = 0.9f;
                dp.uvScale = new Vector2(0.5f, 0.5f);
                decals[i] = dp;
            }
            SetOnFloor(dp.transform, p.pos, p.normal); FloorStains++;
            dp.size = new Vector3(p.size * DecalStartRatio, p.size * DecalStartRatio, DecalUp + DecalDown); // 2026-12-25 Fable 2차 10번 「바닥에 번지는 얼룩」: 작게 시작해 DecalGrow초에 번진다
            decalSize[i] = p.size;
            int v = Random.Range(0, 4);
            dp.uvBias = new Vector2((v & 1) * 0.5f, (v >> 1) * 0.5f);
            decalOpacity[i] = Random.Range(0.85f, 1f);
            decalApplied[i] = decalOpacity[i];
            dp.fadeFactor = decalOpacity[i];
            decalBorn[i] = Time.time;
            dp.enabled = decalsShown;
            if (!dp.gameObject.activeSelf) dp.gameObject.SetActive(true);
        }

        void Update()
        {
            float now = Time.time;
            bool show = GameSettings.Blood;
            if (!show) { pendingCount = 0; spurtCount = 0; }
            // 이어 뿜기 · 바닥 자국 시계: 평소엔 게임 시간, RealTime()으로 건 동안은 실제 시간(정지 화면 0.03배 속에서도 줄기가 이어진다)
            bool rt = Time.unscaledTime < realUntil;
            if (rt != realOn) SetRealTime(rt);
            clock += rt ? Mathf.Max(Time.deltaTime, Mathf.Min(Time.unscaledDeltaTime, 0.05f)) : Time.deltaTime;
            if (!show) burstLeft = 0;
            RunBurst();
            RunSpurts(clock);
            if (avoidRoot != null && Time.unscaledTime < avoidUntil) { KillInBody(drops); KillInBody(blobs); KillInBody(mist); }
            for (int k = pendingCount - 1; k >= 0; k--)
            {
                if (clock < pending[k].at) continue;
                Place(pending[k]);
                pending[k] = pending[--pendingCount];
            }

            bool toggle = show != decalsShown;
            decalsShown = show;
            for (int i = 0; i < MaxDecals; i++)
            {
                var dp = decals[i];
                if (dp == null || !dp.gameObject.activeSelf) continue;
                if (toggle) dp.enabled = show;
                float age = now - decalBorn[i];
                if (age < DecalGrow + 0.05f) { float g = Mathf.Clamp01(age / DecalGrow); float s = decalSize[i] * Mathf.Lerp(DecalStartRatio, 1f, 1f - (1f - g) * (1f - g)); dp.size = new Vector3(s, s, dp.size.z); }
                if (age < DecalHold) continue;
                float k = 1f - (age - DecalHold) / DecalFade;
                if (k <= 0f) { dp.gameObject.SetActive(false); continue; }
                float f = decalOpacity[i] * k;
                if (Mathf.Abs(f - decalApplied[i]) > 0.01f) { dp.fadeFactor = f; decalApplied[i] = f; }
            }

            // 옷 얼룩: 처음 45% 크기에서 StainGrow초에 걸쳐 번진다(옅어지지 않는다). 뼈가 사라졌으면(씬 다시 불러옴) 건너뛴다
            for (int i = 0; i < MaxStains; i++)
            {
                var dp = stains[i];
                if (dp == null || !dp.gameObject.activeSelf) continue;
                if (toggle) dp.enabled = show;
                float t = (now - stainBorn[i]) / StainGrow;
                if (t > 1.05f) continue;
                float s = stainSize[i] * Mathf.Lerp(0.45f, 1f, 1f - (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t)));
                dp.size = new Vector3(s, s, dp.size.z);
            }

            // 옷 얼룩(메시): 처음 55% 크기에서 StainGrow초에 걸쳐 번진다
            for (int i = 0; i < MaxStains; i++)
            {
                var sm = stainMeshes[i];
                if (sm == null || !sm.gameObject.activeSelf) continue;
                if (toggle) sm.enabled = show;
                float t = (now - stainMeshBorn[i]) / StainGrow;
                if (t > 1.05f) continue;
                sm.transform.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, 1f - (1f - Mathf.Clamp01(t)) * (1f - Mathf.Clamp01(t)));
            }
            if (coat != null && toggle && !show) coat.gameObject.SetActive(false);

            // 웅덩이: 옅어지지 않는다. 번지는 동안만 크기를 바꾼다(처음 빨리, 끝에 느리게).
            for (int i = 0; i < MaxPools; i++)
            {
                var mr = pools[i];
                if (mr == null || !mr.gameObject.activeSelf) continue;
                if (toggle) mr.enabled = show;
                if (poolGrow[i] > 0f)
                {
                    float t = Mathf.Clamp01((now - poolBorn[i]) / poolGrow[i]);
                    float e = 1f - (1f - t) * (1f - t); // ease-out
                    float s = poolSize[i] * Mathf.Lerp(PoolStartRatio, 1f, e);
                    mr.transform.localScale = new Vector3(s, 1f, s);
                    if (t >= 1f) poolGrow[i] = 0f; // 다 번졌다
                }
                if (poolLog[i] < PoolLogAt.Length && now - poolBorn[i] >= PoolLogAt[poolLog[i]]) LogPool(i);
            }
        }
    }
}
