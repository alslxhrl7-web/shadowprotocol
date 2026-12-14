using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol
{
    /// <summary>
    /// 피 튀김(19세 청소년이용불가 수준, STORY.md 「등급 기준」).
    /// - 암살·제압(칼) 순간 Spray: 칼끝에서 검붉은 방울 분사(34~45개) + 굵은 방울 5~7개 + 짧은 피 안개(미세 입자 55~69개),
    ///   방울이 떨어지는 바닥에 큰 자국 1개와 작은 자국 2~3개.
    /// - 전투 타격 Hit: 맞은 쪽 가슴 높이에서 작은 분사(8~11개) + 안개 + 가끔 굵은 방울, 60% 확률로 작은 바닥 자국 1개.
    /// - 바닥 자국: HDRP DecalProjector(검붉은 얼룩, 0.2~0.6m, 회전 무작위). 최대 24개를 돌려 쓰며 가장 오래된 것부터 덮어쓴다.
    ///   90초 뒤 20초에 걸쳐 옅어져 사라진다. 얼룩 텍스처(4가지 모양 2×2 묶음)와 데칼 재질은 코드에서 만든다.
    /// - 입자는 방울 110 + 안개 90 = 200개 상한. 매 프레임 할당 없음(레이캐스트·대기열·데칼 모두 미리 만든 배열).
    /// - 피 웅덩이 Pool: 쓰러진 경비 골반 아래 바닥에 3.5초에 걸쳐 번진다(최대 16개, 옅어지지 않음). GuardStatusIndicator가 부른다.
    ///   만들 때마다 Editor.log에 "[BloodFx] 웅덩이 ..." 한 줄(성공: 위치·지름·바닥 충돌체, 실패: 이유)을 남긴다.
    /// - 바닥 자국·웅덩이 데칼은 BloodFx 뿌리(움직이지 않음) 아래에 둔다. 분사 방향을 잡느라 움직이는 것은 자식 BloodEmitter뿐이다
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
        static readonly Color PoolColor = new Color(0.50f, 0.012f, 0.012f, 0.97f);  // 웅덩이(고인 피, 짙은 붉은색)
        const float PoolGloss = 0.82f;      // 웅덩이 표면 매끈함(0 = 바닥 그대로). 천장 조명이 비쳐 액체로 읽힌다
        const float PoolTexFill = 0.8f;     // 웅덩이 텍스처에서 덩어리가 차지하는 지름 비율(PoolTexture의 R = 0.4 × 2)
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
        const float PoolStart = 0.06f; // 처음 크기(m). 너무 작으면 첫 몇 프레임이 안 보인다
        readonly DecalProjector[] pools = new DecalProjector[MaxPools];
        readonly float[] poolBorn = new float[MaxPools];
        readonly float[] poolSize = new float[MaxPools];
        readonly float[] poolGrow = new float[MaxPools];
        int nextPool;
        Material poolMat;
        static Texture2D poolTex;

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

        /// <summary>전투 타격(막기 실패) 때 맞은 쪽의 작은 피 튀김. pos = 맞은 자리, dir = 튀는 방향(때린 쪽 반대 + 위).</summary>
        public static void Hit(Vector3 pos, Vector3 dir)
        {
            var b = Get();
            if (b != null) b.EmitHit(pos, dir);
        }

        /// <summary>쓰러진 몸 아래 번지는 피 웅덩이. pos = 골반 위치(여기서 아래로 바닥을 찾는다), size = 다 번졌을 때 지름(m).
        /// growTime 동안 0에서 size까지 커지고, 옅어지지 않는다. 「피 표현」이 꺼져 있으면 만들지 않는다. 바닥을 찾았으면 true.</summary>
        public static bool Pool(Vector3 pos, float size, float growTime = PoolGrowTime)
        {
            var b = Get();
            if (b == null)
            {
                Debug.Log(!GameSettings.Blood
                    ? $"[BloodFx] 웅덩이 안 만듦: 설정 「피 표현」이 꺼져 있음. 요청 위치 {pos:F2}, 지름 {size:0.00}m"
                    : $"[BloodFx] 웅덩이 실패: Resources/SP_BloodDrop 재질을 못 읽음. 요청 위치 {pos:F2}, 지름 {size:0.00}m");
                return false;
            }
            return b.PlacePool(pos, size, growTime);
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

            // 방울: 중력으로 떨어지며 작아진다
            drops = MakeSystem(emitGo, mat, sphere, 110, new Vector2(0.45f, 0.9f), new Vector2(1.2f, 3.6f), new Vector2(0.02f, 0.05f), 1.3f, 32f);
            // 안개: 아주 작은 입자가 넓게 퍼지고 공기 저항으로 금방 멈춰 사라진다
            var mistGo = new GameObject("BloodMist");
            mistGo.transform.SetParent(emitter, false);
            mist = MakeSystem(mistGo, mat, sphere, 90, new Vector2(0.25f, 0.55f), new Vector2(0.4f, 1.6f), new Vector2(0.006f, 0.014f), 0.15f, 70f);
            var lv = mist.limitVelocityOverLifetime;
            lv.enabled = true;
            lv.limit = new ParticleSystem.MinMaxCurve(100f); // 속도 제한은 쓰지 않고 공기 저항만
            lv.drag = new ParticleSystem.MinMaxCurve(4f);
            lv.multiplyDragByParticleSize = false;
            lv.multiplyDragByParticleVelocity = false;

            decalMat = MakeDecalMaterial();
            if (decalMat != null)
            {
                // 웅덩이: 같은 데칼 재질에 튄 방울 없는 매끈한 덩어리 텍스처, 조금 더 진하게(고인 피)
                poolMat = new Material(decalMat) { name = "SP_BloodPool (runtime)" };
                poolMat.SetTexture("_BaseColorMap", PoolTexture());
                poolMat.SetColor("_BaseColor", PoolColor);
                if (PoolGloss > 0f)
                {
                    // 매끈함만 덮어쓴다(마스크 맵 없음 → _Smoothness 값 그대로, 섞는 양은 바탕색 알파 = 웅덩이 모양 안쪽만)
                    poolMat.SetFloat("_AffectSmoothness", 1f);
                    poolMat.SetFloat("_Smoothness", PoolGloss);
                    poolMat.SetFloat("_MaskBlendSrc", 0f);
                }
                HDMaterial.ValidateMaterial(poolMat); // 복제한 재질의 키워드 · 패스 · 색 쓰기 마스크를 다시 맞춘다
            }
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

        /// <summary>웅덩이 텍스처 128×128: 튄 방울 없이 가장자리가 완만하게 울퉁불퉁한 덩어리 하나. 가운데가 더 진하다.</summary>
        static Texture2D PoolTexture()
        {
            if (poolTex != null) return poolTex;
            const int N = 128;
            var px = new Color32[N * N];
            var rnd = new System.Random(19);
            float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            float R = 0.4f * N;
            float p1 = Rf(0f, 6.28f), p2 = Rf(0f, 6.28f), p3 = Rf(0f, 6.28f);
            for (int y = 1; y < N - 1; y++)
                for (int x = 1; x < N - 1; x++)
                {
                    float dx = x - N * 0.5f, dy = y - N * 0.5f;
                    float th = Mathf.Atan2(dy, dx);
                    float rr = R * (1f + 0.1f * Mathf.Sin(2f * th + p1) + 0.07f * Mathf.Sin(5f * th + p2) + 0.03f * Mathf.Sin(11f * th + p3));
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / rr;
                    float a = 1f - Mathf.SmoothStep(0.9f, 1f, d);
                    if (a <= 0f) continue;
                    byte g = (byte)(255f * Mathf.Lerp(0.7f, 1f, Mathf.Clamp01(d)));
                    px[y * N + x] = new Color32(g, g, g, (byte)(255f * a));
                }
            poolTex = new Texture2D(N, N, TextureFormat.RGBA32, false) { name = "SP_BloodPool (runtime)", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            poolTex.SetPixels32(px);
            poolTex.Apply(false, true);
            return poolTex;
        }

        // ---------------------------------------------------------------- 내보내기

        void Aim(Vector3 pos, Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            emitter.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
        }

        void ThickDrop(Vector3 pos, Vector3 dir, float sizeMin, float sizeMax)
        {
            ep.position = pos;
            ep.velocity = dir.normalized * Random.Range(1.4f, 3f) + Random.insideUnitSphere * 0.8f;
            ep.startSize = Random.Range(sizeMin, sizeMax);
            ep.startLifetime = Random.Range(0.7f, 1.0f);
            ep.applyShapeToPosition = false;
            drops.Emit(ep, 1);
        }

        void EmitKill(Vector3 pos, Vector3 dir)
        {
            Aim(pos, dir);
            drops.Emit(Random.Range(34, 46));
            int thick = Random.Range(5, 8);
            for (int i = 0; i < thick; i++) ThickDrop(pos, dir, 0.06f, 0.09f);
            mist.Emit(Random.Range(55, 70));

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
            drops.Emit(Random.Range(8, 12));
            if (Random.value < 0.5f) ThickDrop(pos, dir, 0.045f, 0.065f);
            mist.Emit(Random.Range(14, 21));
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

        bool PlacePool(Vector3 from, float size, float growTime)
        {
            if (poolMat == null)
            {
                Debug.Log($"[BloodFx] 웅덩이 실패: 데칼 재질 없음(HDRP/Decal 셰이더를 못 찾음). 요청 위치 {from:F2}, 지름 {size:0.00}m");
                return false;
            }
            // 골반은 바닥에서 0.1~0.3m 위: 조금 위에서 쏴서 골반이 바닥 아래로 살짝 파묻혀도 찾게 한다
            int best = FindFloor(from + Vector3.up * 0.5f, 2.5f);
            if (best < 0)
            {
                Debug.Log($"[BloodFx] 웅덩이 실패: 바닥을 못 찾음(골반 {from:F2}에서 0.5m 위 → 아래 2.5m, 위를 향한 면 없음)");
                return false;
            }
            Vector3 pos = hits[best].point, normal = hits[best].normal;
            Collider floorCol = hits[best].collider;

            int i = nextPool;
            nextPool = (nextPool + 1) % MaxPools; // 꽉 차면 가장 오래된 웅덩이부터 덮어쓴다
            var dp = pools[i];
            if (dp == null)
            {
                var go = new GameObject("BloodPool");
                go.transform.SetParent(transform, false);
                dp = go.AddComponent<DecalProjector>();
                dp.material = poolMat;
                dp.pivot = Vector3.zero;
                dp.drawDistance = 60f;
                dp.fadeScale = 0.9f;
                pools[i] = dp;
            }
            SetOnFloor(dp.transform, pos, normal);
            dp.size = new Vector3(PoolStart, PoolStart, DecalUp + DecalDown);
            dp.fadeFactor = 1f;
            poolBorn[i] = Time.time;
            poolSize[i] = size / PoolTexFill; // size = 보이는 덩어리 지름 → 투사 상자는 텍스처 여백만큼 크게
            poolGrow[i] = Mathf.Max(0.05f, growTime);
            dp.enabled = decalsShown;
            if (!dp.gameObject.activeSelf) dp.gameObject.SetActive(true);

            bool pass = poolMat.GetShaderPassEnabled("DBufferProjector");
            var hd = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as HDRenderPipelineAsset;
            string hdrp = hd == null ? "HDRP 에셋 없음" : "HDRP 데칼 지원 " + (hd.currentPlatformRenderPipelineSettings.supportDecals ? "켜짐" : "꺼짐");
            Debug.Log($"[BloodFx] 웅덩이 성공 #{i}: 바닥 {pos:F2}(골반 {from:F2}), 지름 {size:0.00}m, {poolGrow[i]:0.0}초에 걸쳐 번짐, " +
                      $"바닥 충돌체 \"{floorCol.name}\"(레이어 {LayerMask.LayerToName(floorCol.gameObject.layer)}), 법선 {normal:F2}, " +
                      $"재질 셰이더 {poolMat.shader.name}, 데칼 패스 {(pass ? "켜짐" : "꺼짐")}, {hdrp}, 프로젝터 {(dp.isActiveAndEnabled ? "켜짐" : "꺼짐")}");
            return true;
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
            if (!show) pendingCount = 0;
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

            // 웅덩이: 옅어지지 않는다. 번지는 동안만 크기를 바꾼다(처음 빨리, 끝에 느리게).
            for (int i = 0; i < MaxPools; i++)
            {
                var dp = pools[i];
                if (dp == null || !dp.gameObject.activeSelf) continue;
                if (toggle) dp.enabled = show;
                if (poolGrow[i] <= 0f) continue; // 다 번졌다
                float t = Mathf.Clamp01((now - poolBorn[i]) / poolGrow[i]);
                float e = 1f - (1f - t) * (1f - t); // ease-out
                float s = Mathf.Max(PoolStart, poolSize[i] * e);
                dp.size = new Vector3(s, s, DecalUp + DecalDown);
                if (t >= 1f) poolGrow[i] = 0f;
            }
        }
    }
}
