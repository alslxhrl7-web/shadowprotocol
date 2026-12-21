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

        ParticleSystem drops, mist;
        Transform emitter; // 분사 위치·방향을 잡을 때 움직이는 것은 이것뿐(뿌리는 원점에 고정 — 데칼이 딸려 가지 않게)

        // ---- 색(sRGB 값. 조명에 곱해지는 바탕색이라 어두운 창고에서는 화면에 훨씬 어둡게 나온다) ----
        // 예전 값 (0.2, 0.01, 0.008) · (0.16, 0.006, 0.005)는 선형으로 0.03 · 0.02라 창고 조명에서 검정 얼룩 · 그림자로만 보였다.
        static readonly Color SplatColor = new Color(0.40f, 0.014f, 0.012f, 0.95f); // 바닥 자국(조금 마른 피)
        // 웅덩이(2026-12-15 두 번째 손질): (0.45, 0.012, 0.012) 한 색 + 발광 0.05는 밝고 고른 빨강이라 빨간 비닐처럼 보였다.
        // 가운데는 검붉게, 가장자리는 더 어둡게(얇게 말라 가는 테두리) 텍스처로 칠하고, 윤기는 매끄러움 지도(가운데 0.95 안팎)로 낸다.
        static readonly Color PoolColor = new Color(0.27f, 0.008f, 0.010f, 1f);     // 웅덩이 가운데(고인 피, 검붉은색)
        static readonly Color PoolEdgeColor = new Color(0.10f, 0.004f, 0.005f, 1f); // 웅덩이 가장자리(얇고 어두운 테두리)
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
            if (b != null && bone != null) b.PlaceStain(bone, pos, into, size);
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
            drops = MakeSystem(emitGo, mat, sphere, 160, new Vector2(0.35f, 0.7f), new Vector2(2.2f, 4.8f), new Vector2(0.006f, 0.014f), 1.3f, 12f);
            var dr = emitGo.GetComponent<ParticleSystemRenderer>();
            dr.renderMode = ParticleSystemRenderMode.Stretch;
            dr.velocityScale = StreakPerSpeed; // 길이 = 너비 × lengthScale + 속도 × velocityScale
            dr.lengthScale = StreakLength;
            dr.cameraVelocityScale = 0f;
            dr.mesh = null;
            // 안개: 아주 작은 입자가 넓게 퍼지고 공기 저항으로 금방 멈춰 사라진다(지름 3~7mm — 가까운 화면에서도 구슬로 안 보이게)
            var mistGo = new GameObject("BloodMist");
            mistGo.transform.SetParent(emitter, false);
            mist = MakeSystem(mistGo, mat, sphere, 90, new Vector2(0.2f, 0.45f), new Vector2(0.4f, 1.6f), new Vector2(0.003f, 0.007f), 0.15f, 60f);
            var lv = mist.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = new ParticleSystem.MinMaxCurve(100f); // 속도 제한은 쓰지 않고 공기 저항만
            lv.drag = new ParticleSystem.MinMaxCurve(4f);
            lv.multiplyDragByParticleSize = false;
            lv.multiplyDragByParticleVelocity = false;

            decalMat = MakeDecalMaterial();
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

        /// <summary>HDRP/Decal 재질(씬의 기존 데칼 재질과 같은 키워드: _COLORMAP + 알베도만). 셰이더를 못 찾으면 씬 데칼 재질을 복제한다.</summary>
        static Material MakeDecalMaterial()
        {
            Material m = null;
            var sh = Shader.Find("HDRP/Decal");
            if (sh != null) m = new Material(sh);
            else
            {
                foreach (var dp in FindObjectsByType<DecalProjector>(FindObjectsSortMode.None))
                    if (dp.material != null) { m = new Material(dp.material); break; }
            }
            if (m == null) return null;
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
                    float smooth = Mathf.Lerp(0.955f, 0.78f, rim) - clot * 0.12f + (fine - 0.5f) * 0.035f;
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

        const float StreakPerSpeed = 0.032f, StreakLength = 3f; // 조각 길이 = 너비 × StreakLength + 속도 × StreakPerSpeed(초속 3m면 약 12cm)

        /// <summary>seconds 동안 pos에서 dir 쪽으로 조각을 이어 뿜는다(SpurtStep마다 per개). 압력이 빠지듯 뒤로 갈수록 느려진다.</summary>
        void Spurt(Vector3 pos, Vector3 dir, float seconds, int per, float speedMin, float speedMax, float spreadDeg, float sizeMin, float sizeMax)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            var j = new SpurtJob { pos = pos, dir = dir.normalized, start = Time.time, end = Time.time + seconds, next = Time.time, per = per,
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
                        ep.startSize = Random.Range(j.sizeMin, j.sizeMax);
                        ep.startLifetime = Random.Range(0.4f, 0.75f);
                        ep.applyShapeToPosition = false;
                        drops.Emit(ep, 1);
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
            Spurt(pos, dir, 0.08f, 2, 1.8f, 3.4f, 14f, 0.007f, 0.012f); // 짧은 물줄기(조각 10개 안팎)
            mist.Emit(Random.Range(8, 13));
            if (Random.value < 0.6f)
            {
                Vector3 flat = new Vector3(dir.x, 0f, dir.z);
                flat = flat.sqrMagnitude > 0.0001f ? flat.normalized : emitter.forward;
                QueueDecal(pos + flat * Random.Range(0.3f, 0.8f) + Jitter(0.2f), Random.Range(0.2f, 0.3f), 0.45f);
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
            pending[pendingCount++] = new Pending { at = Time.time + delay, pos = hits[best].point, normal = hits[best].normal, size = size };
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
            if (stainMat == null) return;
            if (into.sqrMagnitude < 0.001f) into = bone.forward;
            into.Normalize();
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
                      $"바닥 메시(재질 셰이더 {poolMat.shader.name}), 렌더러 {(mr.enabled && mr.gameObject.activeInHierarchy ? "켜짐" : "꺼짐")}");
            return true;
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
            SetOnFloor(dp.transform, p.pos, p.normal);
            dp.size = new Vector3(p.size, p.size, DecalUp + DecalDown);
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
            RunSpurts(now);
            for (int k = pendingCount - 1; k >= 0; k--)
            {
                if (now < pending[k].at) continue;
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
