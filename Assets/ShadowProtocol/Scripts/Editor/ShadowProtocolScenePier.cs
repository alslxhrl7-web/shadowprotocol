using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using SPP = ShadowProtocol.EditorTools.ShadowProtocolScenePolish;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 부두(2026-12-11): "공간이 창고 한 곳"이라는 약점을 고친다. 야드 서쪽 울타리 밖에 안벽·바다·정박한 화물선·컨테이너 크레인·야적 컨테이너를 만들고
    /// 시작·탈출 지점을 부두의 보트 자리로 옮긴다. 흐름: 부두(차가운 바다·배 불빛) → 야드 → 창고 안(따뜻한 작업등) → 탈출(붉은 경고등) → 부두.
    /// ScenePolish.Apply 가 부른다(다시 돌려도 같은 결과). 모델은 기존 VARCO 환경 모듈(바닥·가로등·컨테이너)과 도형 조립만 쓴다.
    /// </summary>
    public static partial class ShadowProtocolSceneBuilder
    {
        public const float QuayX = -60f, PierZ0 = -20.4f, PierZ1 = 20.4f, WaterY = -1.7f;
        /// <summary>서쪽 울타리 출입문(울타리 모듈 기둥 간격 2.914m 의 한 칸)</summary>
        public const float GateZ0 = -5.83f, GateZ1 = -2.91f;
        public static readonly Vector3 PierStart = new Vector3(-56.5f, 0f, -13f);
        const string PierMeshPath = SPP.MatFolder + "/PierMeshes.asset";
        const string PierTexFolder = "Assets/ShadowProtocol/Models/ContainerFinal/Textures";

        // ---------------------------------------------------------------- 진입점
        /// <summary>먼 건물 실루엣 중 바다 자리에 선 것을 치운다(BuildSkyline 이 창 면을 붙이기 전에)</summary>
        internal static void PierPrepare()
        {
            var far = GameObject.Find("FarBuildings");
            if (far == null) return;
            for (int i = far.transform.childCount - 1; i >= 0; i--)
            {
                var t = far.transform.GetChild(i);
                if (t.position.x < -48f && Mathf.Abs(t.position.z) < 30f) Object.DestroyImmediate(t.gameObject);
            }
        }

        internal static void BuildPier(Transform root)
        {
            var g = SPP.Group(root, "Pier");
            var level = GameObject.Find("Level");
            var oldCol = level != null ? level.transform.Find("Pier") : null;
            if (oldCol != null) Object.DestroyImmediate(oldCol.gameObject);
            var col = new GameObject("Pier").transform;
            if (level != null) col.SetParent(level.transform, false);

            PierCutGround();
            PierGate(g, col);
            PierFloor(g, col);
            PierWater(g);
            PierShip(g);
            HullTrims(g.Find("Ship"));
            PierCrane(g);
            PierYard(g, col);
            PierBike(g);
            PierLights(g, col);
            ShadowProtocolPierProps.Apply(false); // 2026-12-14 오토바이·사다리·철문 → Blender 모델
            PierMoveStart();
            PierNavMesh();
            Debug.Log("[ShadowProtocol] 부두: 안벽·바다·화물선·크레인·야적 컨테이너·출입문·오토바이, 시작·탈출 지점 이동, 길찾기 다시 구움");
        }

        // ---------------------------------------------------------------- 도형 도우미
        static GameObject PierBox(Transform parent, string name, Vector3 pos, Vector3 size, Material m, bool lit = false)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(b.GetComponent<Collider>());
            b.name = name;
            b.transform.SetParent(parent, false);
            b.transform.position = pos;
            b.transform.localScale = size;
            PierSetup(b, m, lit);
            return b;
        }

        /// <summary>lit = 가까이서 보는 것(그림자 받음). 아니면 먼 배경 취급(그림자 안 받고 안 드리움).</summary>
        static void PierSetup(GameObject go, Material m, bool lit)
        {
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = lit;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        /// <summary>두 점을 잇는 각재(굵기 w × h)</summary>
        static GameObject PierBeam(Transform parent, string name, Vector3 a, Vector3 b, float w, float h, Material m)
        {
            Vector3 d = b - a;
            var go = PierBox(parent, name, (a + b) * 0.5f, new Vector3(w, h, d.magnitude), m);
            go.transform.rotation = Quaternion.LookRotation(d.normalized, Mathf.Abs(d.normalized.y) > 0.98f ? Vector3.forward : Vector3.up);
            return go;
        }

        /// <summary>두 점을 잇는 둥근 봉(반지름 r)</summary>
        static GameObject PierRod(Transform parent, string name, Vector3 a, Vector3 b, float r, Material m, bool lit = false)
        {
            Vector3 d = b - a;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = (a + b) * 0.5f;
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            go.transform.localScale = new Vector3(r * 2f, d.magnitude * 0.5f, r * 2f);
            PierSetup(go, m, lit);
            return go;
        }

        static GameObject PierBall(Transform parent, string name, Vector3 pos, float size, Material m)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.DestroyImmediate(s.GetComponent<Collider>());
            s.name = name;
            s.transform.SetParent(parent, false);
            s.transform.position = pos;
            s.transform.localScale = Vector3.one * size;
            PierSetup(s, m, false);
            return s;
        }

        static void PierWall(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>().size = size;
        }

        static Light PierSpot(Transform parent, string name, Vector3 pos, Vector3 dir, float candela, float range, float angle, Color color, int shadowRes, float volumetric)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            dir.Normalize();
            go.transform.rotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.98f ? Vector3.forward : Vector3.up);
            var l = go.AddComponent<Light>();
            var hd = go.GetComponent<HDAdditionalLightData>();
            if (hd == null) { hd = go.AddComponent<HDAdditionalLightData>(); HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd); }
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.3f;
            l.enableSpotReflector = false;
            l.range = range;
            l.color = color;
            l.useColorTemperature = false;
            l.lightUnit = LightUnit.Candela;
            l.intensity = candela;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            if (shadowRes > 0)
            {
                l.shadows = LightShadows.Soft;
                hd.SetShadowResolutionOverride(true);
                hd.SetShadowResolution(shadowRes);
                hd.shadowNearPlane = 0.15f;
            }
            else l.shadows = LightShadows.None;
            hd.volumetricDimmer = volumetric;
            hd.affectsVolumetric = volumetric > 0f;
            return l;
        }

        // ---------------------------------------------------------------- 메시 자르기(합쳐 둔 바닥·울타리 조각에서 일부만 걷어 낸다)
        static Mesh PierCutMesh(Mesh src, Matrix4x4 l2w, System.Func<Vector3, bool> remove, out int removed)
        {
            removed = 0;
            var verts = src.vertices;
            var m = Object.Instantiate(src);
            m.name = src.name.Replace("(Clone)", "");
            for (int s = 0; s < src.subMeshCount; s++)
            {
                var tris = src.GetTriangles(s);
                var keep = new List<int>(tris.Length);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 c = l2w.MultiplyPoint3x4((verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f);
                    if (remove(c)) { removed++; continue; }
                    keep.Add(tris[i]); keep.Add(tris[i + 1]); keep.Add(tris[i + 2]);
                }
                m.SetTriangles(keep, s);
            }
            m.RecalculateBounds();
            return m;
        }

        static void PierKeepMesh(Mesh m)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(PierMeshPath) == null)
            {
                var holder = new Mesh { name = "PierMeshes" };
                AssetDatabase.CreateAsset(holder, PierMeshPath);
            }
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(PierMeshPath))
                if (o is Mesh old && old.name == m.name && !AssetDatabase.IsMainAsset(old) && old != m) AssetDatabase.RemoveObjectFromAsset(old);
            AssetDatabase.AddObjectToAsset(m, PierMeshPath);
        }

        static int PierCutUnder(string groupPath, System.Func<Bounds, bool> touches, System.Func<Vector3, bool> remove)
        {
            var grp = GameObject.Find(groupPath);
            if (grp == null) return 0;
            int total = 0;
            foreach (var mf in grp.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = mf.GetComponent<Renderer>();
                if (mf.sharedMesh == null || r == null || !touches(r.bounds)) continue;
                var cut = PierCutMesh(mf.sharedMesh, mf.transform.localToWorldMatrix, remove, out int n);
                if (n == 0) { Object.DestroyImmediate(cut); continue; }
                PierKeepMesh(cut);
                mf.sharedMesh = cut;
                EditorUtility.SetDirty(mf);
                total += n;
            }
            return total;
        }

        /// <summary>안벽선(x = QuayX) 서쪽의 아스팔트 타일을 걷어 낸다 → 그 자리가 바다</summary>
        static void PierCutGround()
        {
            PierCutUnder("Environment/GroundModules", b => b.min.x < QuayX - 0.1f, c => c.x < QuayX);
        }

        // ---------------------------------------------------------------- 서쪽 울타리 출입문
        static void PierGate(Transform g, Transform col)
        {
            // 울타리 한 칸을 걷어 낸다(양쪽 기둥은 남긴다)
            PierCutUnder("Environment/FenceModules", b => b.min.x < -40f && b.max.z > GateZ0 && b.min.z < GateZ1,
                c => c.x < -39.9f && c.z > GateZ0 + 0.14f && c.z < GateZ1 - 0.14f);

            // 보이지 않는 경계벽: 남쪽 조각으로 줄이고, 문 북쪽 조각을 새로 만든다
            var bw = GameObject.Find("Level/Walls/Bound_W");
            if (bw != null)
            {
                bw.transform.position = new Vector3(-40.5f, 1.5f, (-21f + GateZ0) * 0.5f);
                bw.transform.localScale = new Vector3(1f, 3f, GateZ0 + 21f);
                EditorUtility.SetDirty(bw.transform);
            }
            PierWall(col, "Bound_W_N", new Vector3(-40.5f, 1.5f, (GateZ1 + 21f) * 0.5f), new Vector3(1f, 3f, 21f - GateZ1));

            // 열어 둔 철문(봉 문짝): 경첩은 북쪽 기둥, 부두 쪽으로 100° 열림
            var steel = SPP.LitMat("PierGateSteel", new Color(0.11f, 0.12f, 0.13f), 0.8f, 0.4f);
            var gate = SPP.Group(g, "Gate");
            var leaf = new GameObject("GateLeaf").transform;
            leaf.SetParent(gate, false);
            leaf.position = new Vector3(-40.4f, 0f, GateZ1 - 0.06f);
            leaf.rotation = Quaternion.Euler(0f, 190f, 0f);
            float L = GateZ1 - GateZ0 - 0.14f;
            void Bar(string n, Vector3 lp, Vector3 sz)
            {
                var b = PierBox(leaf, n, Vector3.zero, sz, steel, true);
                b.transform.localPosition = lp;
                b.transform.localRotation = Quaternion.identity;
            }
            Bar("RailBottom", new Vector3(L * 0.5f, 0.14f, 0f), new Vector3(L, 0.05f, 0.05f));
            Bar("RailMid", new Vector3(L * 0.5f, 1.15f, 0f), new Vector3(L, 0.04f, 0.04f));
            Bar("RailTop", new Vector3(L * 0.5f, 2.16f, 0f), new Vector3(L, 0.05f, 0.05f));
            Bar("StileA", new Vector3(0f, 1.15f, 0f), new Vector3(0.06f, 2.1f, 0.06f));
            Bar("StileB", new Vector3(L, 1.15f, 0f), new Vector3(0.06f, 2.1f, 0.06f));
            for (float x = 0.16f; x < L - 0.1f; x += 0.16f) Bar("Bar", new Vector3(x, 1.15f, 0f), new Vector3(0.018f, 2.0f, 0.018f));
            // 문틀 위 가로대와 통제 표지(노란 띠)
            var warn = SPP.LitMat("PierWarnYellow", new Color(0.62f, 0.47f, 0.06f), 0.1f, 0.35f);
            PierBox(gate, "GateHeader", new Vector3(-40.4f, 2.62f, (GateZ0 + GateZ1) * 0.5f), new Vector3(0.1f, 0.1f, GateZ1 - GateZ0 + 0.2f), steel, true);
            PierBox(gate, "GateSign", new Vector3(-40.47f, 2.35f, (GateZ0 + GateZ1) * 0.5f), new Vector3(0.03f, 0.32f, 1.6f), warn, true);
            EnsureGateHeaderCollider();
        }

        /// <summary>문틀 위 가로대·표지에 충돌체를 단다(키 2.19m부터라 사람은 안 닿는다).
        /// 2026-12-14 직접 플레이: 문을 지날 때 양옆 경계벽에 막힌 카메라가 위로 들리며 충돌체 없는 표지 바로 뒤로 들어가
        /// 화면이 "관계자 외 출입금지" 판으로 가득 차고 주인공이 안 보였다 → 카메라가 가로대 아래에 머물게 한다</summary>
        public static string EnsureGateHeaderCollider()
        {
            var gate = GameObject.Find("ScenePolish/Pier/Gate");
            if (gate == null) return "문 없음";
            var t = gate.transform.Find("GateHeaderCol");
            if (t == null) { t = new GameObject("GateHeaderCol").transform; t.SetParent(gate.transform, false); }
            t.position = new Vector3(-40.42f, 2.45f, (GateZ0 + GateZ1) * 0.5f);
            t.rotation = Quaternion.identity; t.localScale = Vector3.one;
            var bc = t.GetComponent<BoxCollider>(); if (bc == null) bc = t.gameObject.AddComponent<BoxCollider>(); // 편집기의 가짜 null 때문에 ?? 를 쓰지 않는다
            bc.center = Vector3.zero; bc.size = new Vector3(0.3f, 0.52f, GateZ1 - GateZ0 + 0.2f);
            EditorUtility.SetDirty(t.gameObject);
            return $"문 가로대 충돌체 {t.position} 크기 {bc.size}";
        }

        // ---------------------------------------------------------------- 부두 바닥·안벽
        static void PierFloor(Transform g, Transform col)
        {
            var fg = SPP.Group(g, "Floor");
            var slab = LoadEnv("floor");
            var rng = new System.Random(11);
            var concrete = SPP.LitMat("PierConcrete", new Color(0.2f, 0.2f, 0.19f), 0f, 0.25f);
            if (slab != null)
            {
                for (float x = QuayX; x < -40.01f; x += 4f)
                    for (float z = -20f; z < 19.99f; z += 4f)
                    {
                        var h = SpawnProp(slab, fg, new Vector3(x + 2f, 0f, z + 2f), Quaternion.Euler(0f, rng.Next(4) * 90f, 0f), Vector3.one);
                        h.name = "PierSlab";
                        foreach (var mr in h.GetComponentsInChildren<MeshRenderer>()) { mr.shadowCastingMode = ShadowCastingMode.Off; GameObjectUtility.SetStaticEditorFlags(mr.gameObject, StaticEditorFlags.BatchingStatic); }
                    }
            }
            else PierBox(fg, "PierSlab", new Vector3((QuayX - 40f) * 0.5f, -0.1f, 0f), new Vector3(-40f - QuayX, 0.2f, 40f), concrete, true);

            // 걷는 바닥과 경계(보이지 않음): 남·북 끝, 안벽 가장자리
            PierWall(col, "PierFloorCollider", new Vector3((QuayX - 40.4f) * 0.5f, -0.5f, 0f), new Vector3(-40.4f - QuayX, 1f, 40.8f));
            PierWall(col, "Bound_Pier_S", new Vector3(-50.5f, 1.5f, -20.9f), new Vector3(21f, 3f, 1f));
            PierWall(col, "Bound_Pier_N", new Vector3(-50.5f, 1.5f, 20.9f), new Vector3(21f, 3f, 1f));
            PierWall(col, "Bound_Pier_Quay", new Vector3(QuayX - 0.3f, 1.5f, 0f), new Vector3(0.8f, 3f, 42.8f));

            // 안벽(물까지 내려가는 콘크리트 면)·갓돌·계선주·방충재
            var wall = SPP.LitMat("PierQuayWall", new Color(0.1f, 0.105f, 0.1f), 0f, 0.3f);
            var paint = SPP.LitMat("PierCopingPaint", new Color(0.5f, 0.38f, 0.06f), 0f, 0.3f);
            var iron = SPP.LitMat("PierIron", new Color(0.035f, 0.035f, 0.04f), 0.7f, 0.35f);
            var rubber = SPP.LitMat("PierRubber", new Color(0.02f, 0.02f, 0.02f), 0f, 0.2f);
            const float zc = 2f, zl = 100f;
            PierBox(fg, "QuayWall", new Vector3(QuayX - 0.35f, -1.8f, zc), new Vector3(0.7f, 3.56f, zl), wall, true);
            PierBox(fg, "QuayCoping", new Vector3(QuayX + 0.22f, 0.07f, zc), new Vector3(0.44f, 0.16f, zl), paint, true);
            for (float z = -48f; z <= 48.01f; z += 8f)
            {
                var b = SPP.Group(fg, "Bollard");
                b.position = new Vector3(QuayX + 0.95f, 0f, z);
                PierRod(b, "Base", b.position + Vector3.up * 0.0f, b.position + Vector3.up * 0.06f, 0.3f, iron, true);
                PierRod(b, "Stem", b.position + Vector3.up * 0.06f, b.position + Vector3.up * 0.5f, 0.17f, iron, true);
                PierRod(b, "Cap", b.position + Vector3.up * 0.5f, b.position + Vector3.up * 0.6f, 0.26f, paint, true);
            }
            for (float z = -44f; z <= 50f; z += 6f)
            {
                Vector3 p = new Vector3(QuayX - 0.86f, -0.75f, z);
                PierRod(fg, "Fender", p - Vector3.right * 0.14f, p + Vector3.right * 0.14f, 0.52f, rubber, true);
                PierBox(fg, "FenderChain", new Vector3(QuayX - 0.74f, -0.2f, z - 0.3f), new Vector3(0.03f, 0.6f, 0.03f), iron, true);
                PierBox(fg, "FenderChain", new Vector3(QuayX - 0.74f, -0.2f, z + 0.3f), new Vector3(0.03f, 0.6f, 0.03f), iron, true);
            }
        }

        // ---------------------------------------------------------------- 바다(HDRP 물)
        static void PierWater(Transform g)
        {
            var wg = SPP.Group(g, "Water");
            var go = new GameObject("HarborWater");
            go.transform.SetParent(wg, false);
            go.transform.position = new Vector3(-80.4f, WaterY, 2f);
            go.transform.localScale = new Vector3(40f, 1f, 200f); // x -100.4 ~ -60.4
            var w = go.AddComponent<WaterSurface>();
            w.surfaceType = WaterSurfaceType.Pool; // 항구 안쪽: 너울 없이 잔물결만(셋 중 가장 가볍다)
            w.geometryType = WaterGeometryType.Quad;
            w.timeMultiplier = 0.7f;
            w.scriptInteractions = false;
            w.cpuEvaluateRipples = false;
            w.tessellation = true;
            // 항구 안쪽의 잔잔한 물: 너울은 낮고 잔물결만
            w.repetitionSize = 120f;
            w.largeWindSpeed = 7f;
            w.largeChaos = 0.7f;
            w.largeCurrentSpeedValue = 0f;
            w.ripples = true;
            w.ripplesWindSpeed = 9f;
            w.ripplesChaos = 0.9f;
            w.startSmoothness = 0.96f;
            w.endSmoothness = 0.9f;
            // 밤 바다: 검푸르게
            w.refractionColor = new Color(0.02f, 0.09f, 0.11f);
            w.maxRefractionDistance = 0.4f;
            w.absorptionDistance = 2.2f;
            w.scatteringColor = new Color(0f, 0.05f, 0.06f);
            w.ambientScattering = 0.08f;
            w.heightScattering = 0.05f;
            w.displacementScattering = 0.05f;
            w.directLightTipScattering = 0.2f;
            w.directLightBodyScattering = 0.15f;
            w.foam = false;
            w.caustics = false;
            w.underWater = false;

            // 바닥·건너편 안벽·건너편 땅(먼 고층이 서 있는 자리)
            var dark = SPP.LitMat("PierSeabed", new Color(0.012f, 0.016f, 0.02f), 0f, 0.1f);
            var bank = SPP.LitMat("PierFarBank", new Color(0.05f, 0.052f, 0.055f), 0f, 0.25f);
            PierBox(wg, "Seabed", new Vector3(-80.4f, -9f, 2f), new Vector3(42f, 0.5f, 204f), dark);
            PierBox(wg, "FarBankWall", new Vector3(-101.2f, -0.7f, 2f), new Vector3(2f, 2.8f, 204f), bank);
            PierBox(wg, "FarBankGround", new Vector3(-142f, 0.5f, 2f), new Vector3(80f, 0.4f, 300f), bank);
            // 건너편 안벽의 보안등 줄(물에 비친다)
            var lamp = SPP.EmisMat("PierBankLamp", new Color(1f, 0.72f, 0.42f), 900f);
            var pole = SPP.LitMat("PierIron", new Color(0.035f, 0.035f, 0.04f), 0.7f, 0.35f);
            for (float z = -92f; z <= 96f; z += 11f)
            {
                PierBox(wg, "BankPole", new Vector3(-100.6f, 3.2f, z), new Vector3(0.14f, 5f, 0.14f), pole);
                PierBox(wg, "BankLamp", new Vector3(-100.3f, 5.65f, z), new Vector3(0.7f, 0.12f, 0.3f), lamp);
            }
            // 물 위에 빛길을 만드는 실제 조명 몇 개(그림자 없음). 보안등 줄 가운데 일부만.
            foreach (float z in new[] { -48f, -15f, 18f, 51f })
                PierSpot(wg, "BankGlow", new Vector3(-100f, 5.4f, z), new Vector3(1f, -0.16f, 0f), 5200f, 75f, 150f, new Color(1f, 0.7f, 0.4f), 0, 0f);
        }

        // ---------------------------------------------------------------- 정박한 화물선
        static Mesh PierWedge(string name, float x0, float x1, float z0, float z1, float y0, float y1)
        {
            // 뱃머리: 위에서 보면 삼각형(밑변 z0, 꼭짓점 z1). 면마다 꼭짓점을 따로 둬 각진 그늘이 지게 한다
            float xm = (x0 + x1) * 0.5f;
            Vector3 a0 = new Vector3(x0, y0, z0), b0 = new Vector3(x1, y0, z0), c0 = new Vector3(xm, y0, z1);
            Vector3 a1 = new Vector3(x0, y1, z0), b1 = new Vector3(x1, y1, z0), c1 = new Vector3(xm, y1, z1);
            var v = new List<Vector3>(); var t = new List<int>();
            void Quad(Vector3 p, Vector3 q, Vector3 r, Vector3 s) { int i = v.Count; v.Add(p); v.Add(q); v.Add(r); v.Add(s); t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 }); }
            void Tri(Vector3 p, Vector3 q, Vector3 r) { int i = v.Count; v.Add(p); v.Add(q); v.Add(r); t.AddRange(new[] { i, i + 1, i + 2 }); }
            Quad(b0, b1, c1, c0); // 동쪽 뱃전
            Quad(c0, c1, a1, a0); // 서쪽 뱃전
            Tri(a1, c1, b1);      // 갑판
            Tri(a0, b0, c0);      // 바닥
            var m = new Mesh { name = name };
            m.SetVertices(v);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            PierKeepMesh(m);
            return m;
        }

        static void PierMeshObject(Transform parent, string name, Mesh mesh, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>();
            PierSetup(go, m, false);
        }

        const float ShipX = -68.6f, ShipBeam = 14f, ShipZ0 = -8f, ShipZ1 = 50f, ShipBowZ = 63f, ShipDeckY = 6.5f;

        // 2026-12-13 그래픽 점검: 거주구 남쪽(선미, 야드 쪽)·서쪽 면에 창이 없어 가로등을 받으면 무늬 없는 밝은 판으로 보였다
        // (웅크려 영상 F650 부두 끝) → 두 면에도 창 줄과 층 구분선(어두운 띠)을 붙인다. 다시 불러도 같은 결과(이전 것은 지움)
        static void AddSternFaces(Transform sg, Material win, Material winOff, float az0, float ax0, float ax1)
        {
            for (int i = sg.childCount - 1; i >= 0; i--)
            {
                var c = sg.GetChild(i);
                if (c.name == "CabinWindowS" || c.name == "CabinWindowW" || c.name == "DeckLineS" || c.name == "DeckLineW") Object.DestroyImmediate(c.gameObject);
            }
            var line = SPP.LitMat("PierShipDeckLine", new Color(0.12f, 0.12f, 0.12f), 0.2f, 0.35f);
            var rnd = new System.Random(57);
            float az1 = az0 + 9f;
            for (int row = 0; row < 4; row++)
            {
                float y = ShipDeckY + 2f + row * 2.6f;
                // 켜진 창은 난수만 쓰면 시점에 따라 모두 꺼진 면이 보였다(Fable 검수) → 층마다 최소 2개는 켠다(자리 엇갈림)
                int iw = 0;
                for (float x = ax0 + 1.2f; x < ax1 - 0.6f; x += 1.75f, iw++)
                    PierBox(sg, "CabinWindowS", new Vector3(x, y, az0 - 0.03f), new Vector3(0.9f, 0.7f, 0.06f), (iw + row) % 3 == 0 || rnd.NextDouble() < 0.3 ? win : winOff);
                iw = 0;
                for (float z = az0 + 1f; z < az1 - 0.5f; z += 1.7f, iw++)
                    PierBox(sg, "CabinWindowW", new Vector3(ax0 - 0.03f, y, z), new Vector3(0.06f, 0.7f, 0.9f), (iw + row) % 3 == 1 || rnd.NextDouble() < 0.25 ? win : winOff);
                if (row < 3)
                {
                    float yl = y + 1.3f;
                    PierBox(sg, "DeckLineS", new Vector3((ax0 + ax1) * 0.5f, yl, az0 - 0.02f), new Vector3(ax1 - ax0 + 0.04f, 0.12f, 0.04f), line);
                    PierBox(sg, "DeckLineW", new Vector3(ax0 - 0.02f, yl, (az0 + az1) * 0.5f), new Vector3(0.04f, 0.12f, az1 - az0 + 0.04f), line);
                }
            }
        }

        // 2026-12-13 그래픽 점검: 선체가 무늬 없는 어두운 벽(58m)이라 부두에서 판자처럼 보였다 → 철판 이음매·용접선·녹물 자국 텍스처
        // (재질 색은 흰색으로 두고 색은 텍스처에). 상자 UV는 면마다 0~1이라 가로 8번 되풀이(긴 면 7m, 끝 면 1.8m 간격 철판)
        static void HullPlating(Material m)
        {
            const string dir = "Assets/ShadowProtocol/Textures/Pier";
            SPP.EnsureFolder(dir);
            string path = dir + "/PierHullPlating.png";
            if (!System.IO.File.Exists(path))
            {
                const int W = 512, H = 512;
                var px = new Color32[W * H];
                var rnd = new System.Random(1213);
                var baseC = new Color(0.055f, 0.075f, 0.11f);
                // 녹물 줄: 위(갑판 근처)에서 아래로 흘러내린 붉은 갈색, 아래로 갈수록 흐려짐
                var streakX = new int[7]; var streakW = new float[7]; var streakL = new float[7];
                for (int k = 0; k < 7; k++) { streakX[k] = rnd.Next(W); streakW[k] = 2f + (float)rnd.NextDouble() * 6f; streakL[k] = 0.25f + (float)rnd.NextDouble() * 0.5f; }
                var plateTone = new float[8, 3];
                for (int a = 0; a < 8; a++) for (int b = 0; b < 3; b++) plateTone[a, b] = 0.9f + (float)rnd.NextDouble() * 0.2f;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float v = (float)y / H;                           // 0 = 아래, 1 = 위
                        int pxI = x * 4 / W, pyI = Mathf.Min(2, (int)(v * 3f));
                        Color c = baseC * plateTone[pxI * 2 % 8, pyI];
                        float n = Mathf.PerlinNoise(x * 0.05f, y * 0.05f) * 0.5f + Mathf.PerlinNoise(x * 0.21f, y * 0.21f) * 0.5f;
                        c *= 0.85f + n * 0.3f;
                        // 철판 이음매(가로 2줄, 세로 4줄)와 그 옆 볼록한 용접선(살짝 밝게)
                        float dyS = Mathf.Min(Mathf.Abs(v - 1f / 3f), Mathf.Abs(v - 2f / 3f)) * H;
                        float dxS = Mathf.Abs(((x + W / 8) % (W / 4)) - W / 8f);
                        if (dyS < 1.2f || dxS < 1.0f) c *= 0.45f;
                        else if (dyS < 2.6f || dxS < 2.2f) c *= 1.25f;
                        // 녹물 줄
                        for (int k = 0; k < 7; k++)
                        {
                            float d = Mathf.Abs(x - streakX[k]) / streakW[k];
                            float top = 1f - v;                               // 위에서부터 내려온 길이
                            if (d < 1f && top < streakL[k])
                            {
                                float a = (1f - d) * (1f - top / streakL[k]) * (0.5f + 0.5f * Mathf.PerlinNoise(x * 0.3f, y * 0.02f));
                                c = Color.Lerp(c, new Color(0.16f, 0.07f, 0.035f), a * 0.7f);
                            }
                        }
                        // 아래(흘수선 쪽) 물때, 위 가장자리 갑판 끝선
                        if (v < 0.12f) c = Color.Lerp(c, new Color(0.03f, 0.04f, 0.035f), (0.12f - v) / 0.12f * 0.6f);
                        if (v > 0.985f) c *= 0.5f;
                        px[y * W + x] = (Color32)c.gamma;
                    }
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true);
                t.SetPixels32(px); t.Apply();
                System.IO.File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetTextureScale("_BaseColorMap", new Vector2(8f, 1f));
            // 선미 끝면이 바로 옆 가로등(4000nit)을 금속 반사(0.25·광택 0.45)로 받아 크림색 판처럼 빛났다 → 칠한 강판 정도로 낮춘다
            m.SetFloat("_Metallic", 0.05f);
            m.SetFloat("_Smoothness", 0.28f);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
        }

        // Fable 검수: 철판 텍스처 되풀이(8×1)는 긴 뱃전(58m)에 맞춘 값이라 선미 끝면(14m)은 철판 폭 0.44m·녹물 줄 4.6배로 눌렸고,
        // 높이 1m 뱃전·22cm 방현대에는 흘수선 물때와 이음매 3단이 통째로 눌려 들어갔다 → 끝면에는 되풀이 2×1 판을 덧대고, 좁은 띠는 무늬 없는 재질
        static void HullTrims(Transform sg)
        {
            if (sg == null) return;
            var plain = SPP.LitMat("PierHullPlain", new Color(0.05f, 0.068f, 0.1f), 0.05f, 0.28f);
            var end = SPP.LitMat("PierHullEnd", Color.white, 0.05f, 0.28f);
            var hullTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/ShadowProtocol/Textures/Pier/PierHullPlating.png");
            if (hullTex != null)
            {
                end.SetTexture("_BaseColorMap", hullTex);
                end.SetTextureScale("_BaseColorMap", new Vector2(2f, 1f));
                HDMaterial.ValidateMaterial(end);
                EditorUtility.SetDirty(end);
            }
            foreach (Transform c in sg)
                if (c.name == "BulwarkE" || c.name == "BulwarkW" || c.name == "RubbingStrake" || c.name == "RubbingStrakeLow")
                    c.GetComponent<MeshRenderer>().sharedMaterial = plain;
            for (int i = sg.childCount - 1; i >= 0; i--) if (sg.GetChild(i).name == "HullEndS") Object.DestroyImmediate(sg.GetChild(i).gameObject);
            PierBox(sg, "HullEndS", new Vector3(ShipX, 3.25f, ShipZ0 - 0.015f), new Vector3(ShipBeam, 6.5f, 0.02f), end);
        }

        // 열린 장면의 배에 위 면 장식만 다시 붙인다(편집기 명령 shipdetail)
        public static string ApplySternFaces()
        {
            var ship = GameObject.Find("ScenePolish/Pier/Ship");
            if (ship == null) return "배 없음";
            var win = SPP.EmisMat("PierShipWindow", new Color(1f, 0.8f, 0.52f), 160f);
            var winOff = SPP.LitMat("PierShipWindowOff", new Color(0.02f, 0.025f, 0.03f), 0.3f, 0.8f);
            float az0 = ShipZ0 + 1f;
            AddSternFaces(ship.transform, win, winOff, az0, ShipX - 6f, ShipX + 6f);
            HullPlating(SPP.LitMat("PierHull", new Color(0.055f, 0.075f, 0.11f), 0.25f, 0.45f));
            HullTrims(ship.transform);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(ship.scene);
            UnityEditor.SceneManagement.EditorSceneManager.SaveScene(ship.scene);
            int n = 0; foreach (Transform c in ship.transform) if (c.name.StartsWith("CabinWindow") || c.name.StartsWith("DeckLine")) n++;
            return "배 거주구 면 장식 " + n + "개, 장면 저장";
        }

        static void PierShip(Transform g)
        {
            var sg = SPP.Group(g, "Ship");
            var hull = SPP.LitMat("PierHull", new Color(0.055f, 0.075f, 0.11f), 0.25f, 0.45f);
            HullPlating(hull);
            var boot = SPP.LitMat("PierHullBoot", new Color(0.3f, 0.06f, 0.045f), 0.1f, 0.35f);
            var deck = SPP.LitMat("PierShipDeck", new Color(0.1f, 0.045f, 0.04f), 0.1f, 0.25f);
            var white = SPP.LitMat("PierShipWhite", new Color(0.42f, 0.42f, 0.4f), 0f, 0.3f);
            var funnel = SPP.LitMat("PierFunnel", new Color(0.04f, 0.04f, 0.045f), 0.2f, 0.3f);
            var band = SPP.LitMat("PierFunnelBand", new Color(0.5f, 0.09f, 0.05f), 0f, 0.3f);
            var win = SPP.EmisMat("PierShipWindow", new Color(1f, 0.8f, 0.52f), 160f);
            var winOff = SPP.LitMat("PierShipWindowOff", new Color(0.02f, 0.025f, 0.03f), 0.3f, 0.8f);
            var bridge = SPP.EmisMat("PierBridgeWindow", new Color(0.55f, 0.9f, 0.85f), 55f);
            var flood = SPP.EmisMat("PierShipFlood", new Color(0.86f, 0.93f, 1f), 6000f);
            var red = SPP.EmisMat("AviationRed", new Color(1f, 0.08f, 0.05f), 400f);
            var green = SPP.EmisMat("PierNavGreen", new Color(0.1f, 1f, 0.35f), 300f);
            var whiteLight = SPP.EmisMat("PierNavWhite", new Color(1f, 0.97f, 0.9f), 500f);
            var rope = SPP.LitMat("PierRope", new Color(0.09f, 0.08f, 0.06f), 0f, 0.15f);
            float zc = (ShipZ0 + ShipZ1) * 0.5f, zl = ShipZ1 - ShipZ0;
            float xe = ShipX + ShipBeam * 0.5f; // 안벽 쪽(동쪽) 뱃전

            // 선체: 물 아래 -2.6 ~ 갑판 6.5, 흘수선 위 붉은 띠, 뱃머리 쐐기
            PierBox(sg, "Hull", new Vector3(ShipX, 3.25f, zc), new Vector3(ShipBeam, 6.5f, zl), hull);
            PierBox(sg, "HullBoot", new Vector3(ShipX, -1.3f, zc), new Vector3(ShipBeam, 2.6f, zl), boot);
            PierMeshObject(sg, "Bow", PierWedge("PierShipBow", ShipX - ShipBeam * 0.5f, xe, ShipZ1, ShipBowZ, 0f, ShipDeckY + 1.2f), hull);
            PierMeshObject(sg, "BowBoot", PierWedge("PierShipBowBoot", ShipX - ShipBeam * 0.5f, xe, ShipZ1, ShipBowZ - 1.2f, -2.6f, 0f), boot);
            PierBox(sg, "DeckPlate", new Vector3(ShipX, ShipDeckY + 0.02f, zc), new Vector3(ShipBeam - 0.3f, 0.06f, zl - 0.3f), deck);
            PierBox(sg, "BulwarkE", new Vector3(xe - 0.06f, ShipDeckY + 0.5f, zc), new Vector3(0.12f, 1f, zl), hull);
            PierBox(sg, "BulwarkW", new Vector3(ShipX - ShipBeam * 0.5f + 0.06f, ShipDeckY + 0.5f, zc), new Vector3(0.12f, 1f, zl), hull);
            PierBox(sg, "SheerStripe", new Vector3(xe + 0.02f, ShipDeckY + 0.72f, zc), new Vector3(0.03f, 0.18f, zl), white);

            // 선미 거주구(창 불빛)·선교·굴뚝·돛대
            float az0 = ShipZ0 + 1f, az1 = ShipZ0 + 10f, ax0 = ShipX - 6f, ax1 = ShipX + 6f;
            PierBox(sg, "Accommodation", new Vector3(ShipX, ShipDeckY + 6f, (az0 + az1) * 0.5f), new Vector3(12f, 12f, az1 - az0), white);
            PierBox(sg, "BridgeDeck", new Vector3(ShipX, ShipDeckY + 13.1f, (az0 + az1) * 0.5f + 0.5f), new Vector3(15f, 2.2f, 7f), white);
            PierBox(sg, "BridgeWindowN", new Vector3(ShipX, ShipDeckY + 13.3f, (az0 + az1) * 0.5f + 4.03f), new Vector3(13.6f, 0.8f, 0.06f), bridge);
            PierBox(sg, "BridgeWindowE", new Vector3(ShipX + 7.53f, ShipDeckY + 13.3f, (az0 + az1) * 0.5f + 0.5f), new Vector3(0.06f, 0.8f, 6.2f), bridge);
            var rnd = new System.Random(23);
            for (int row = 0; row < 4; row++)
            {
                float y = ShipDeckY + 2f + row * 2.6f;
                for (float z = az0 + 1f; z < az1 - 0.5f; z += 1.7f)
                    PierBox(sg, "CabinWindowE", new Vector3(ax1 + 0.03f, y, z), new Vector3(0.06f, 0.7f, 0.9f), rnd.NextDouble() < 0.55 ? win : winOff);
                for (float x = ax0 + 1.2f; x < ax1 - 0.6f; x += 1.75f)
                    PierBox(sg, "CabinWindowN", new Vector3(x, y, az1 + 0.03f), new Vector3(0.9f, 0.7f, 0.06f), rnd.NextDouble() < 0.5 ? win : winOff);
            }
            AddSternFaces(sg, win, winOff, az0, ax0, ax1);
            PierBox(sg, "Funnel", new Vector3(ShipX, ShipDeckY + 17f, az0 + 2.4f), new Vector3(3.2f, 5.6f, 3.6f), funnel);
            PierBox(sg, "FunnelBand", new Vector3(ShipX, ShipDeckY + 18.2f, az0 + 2.4f), new Vector3(3.26f, 1.1f, 3.66f), band);
            PierBox(sg, "Mast", new Vector3(ShipX, ShipDeckY + 18f, az1 - 1.5f), new Vector3(0.3f, 7.6f, 0.3f), white);
            PierBox(sg, "MastYard", new Vector3(ShipX, ShipDeckY + 20.4f, az1 - 1.5f), new Vector3(4.4f, 0.16f, 0.16f), white);
            PierBall(sg, "MastLight", new Vector3(ShipX, ShipDeckY + 22f, az1 - 1.5f), 0.4f, whiteLight);
            PierBall(sg, "SideLightGreen", new Vector3(ShipX + 7.6f, ShipDeckY + 14.5f, az1 - 3f), 0.35f, green);
            PierBall(sg, "SideLightRed", new Vector3(ShipX - 7.6f, ShipDeckY + 14.5f, az1 - 3f), 0.35f, red);
            PierBall(sg, "SternLight", new Vector3(ShipX, ShipDeckY + 3f, ShipZ0 - 0.1f), 0.35f, whiteLight);

            // 갑판 화물: 안벽 쪽 한 줄은 실제 컨테이너(색 바꿈), 안쪽은 색 상자(밤 거리에서는 구별되지 않는다)
            var boxMats = new[]
            {
                SPP.LitMat("PierDeckBoxNavy", new Color(0.04f, 0.07f, 0.14f), 0.2f, 0.3f), SPP.LitMat("PierDeckBoxGreen", new Color(0.04f, 0.11f, 0.08f), 0.2f, 0.3f),
                SPP.LitMat("PierDeckBoxGrey", new Color(0.13f, 0.13f, 0.13f), 0.2f, 0.3f), SPP.LitMat("PierDeckBoxRust", new Color(0.2f, 0.06f, 0.035f), 0.2f, 0.3f),
            };
            int bay = 0;
            for (float z = ShipZ0 + 15.5f; z < ShipZ1 - 4f; z += 6.5f, bay++)
            {
                int hNear = 1 + rnd.Next(3), hIn = 2 + rnd.Next(3);
                for (int k = 0; k < hNear; k++)
                {
                    var c = PlaceProp(sg, "container", "DeckContainer", new Vector3(xe - 1.55f, ShipDeckY + 0.05f + k * 2.6f, z), 90f, false, null, 0f);
                    if (c != null) PierTintContainer(c, (bay + k) % 4, false);
                }
                PierBox(sg, "DeckStack", new Vector3(ShipX - 1.5f, ShipDeckY + 0.05f + hIn * 1.3f, z), new Vector3(10.6f, hIn * 2.6f, 6.06f), boxMats[(bay * 3 + 1) % 4]);
            }

            // 갑판 투광등(선교 앞면): 화물을 위에서 비춘다
            foreach (float dx in new[] { -4.5f, 4.5f })
            {
                Vector3 p = new Vector3(ShipX + dx, ShipDeckY + 12.2f, az1 + 0.2f);
                PierBox(sg, "DeckFloodHead", p, new Vector3(0.7f, 0.3f, 0.25f), flood);
                PierSpot(sg, "ShipDeckFlood", p + new Vector3(0f, -0.1f, 0.3f), new Vector3(dx * -0.02f, -0.5f, 1f), 5200f, 55f, 80f, new Color(0.86f, 0.93f, 1f), 0, 1.4f);
            }

            // 뱃전 조명: 선체 옆면과 물, 안벽 가장자리를 위에서 훑는다 + 선체 띠(방현대)
            PierBox(sg, "RubbingStrake", new Vector3(xe + 0.05f, 2.6f, zc), new Vector3(0.12f, 0.22f, zl), hull);
            PierBox(sg, "RubbingStrakeLow", new Vector3(xe + 0.05f, 0.5f, zc), new Vector3(0.12f, 0.18f, zl), hull);
            foreach (float z in new[] { 6f, 20f, 34f, 46f })
            {
                Vector3 p = new Vector3(xe + 0.55f, ShipDeckY + 1.25f, z);
                PierBox(sg, "SideLampArm", p - new Vector3(0.3f, 0f, 0f), new Vector3(0.7f, 0.06f, 0.06f), white);
                PierBox(sg, "SideLampHead", p, new Vector3(0.22f, 0.1f, 0.3f), flood);
                PierSpot(sg, "ShipSideLight", p + Vector3.down * 0.1f, new Vector3(-0.12f, -1f, 0f), 2600f, 18f, 115f, new Color(0.84f, 0.92f, 1f), 0, 0.8f);
            }

            // 계류줄(뱃전 → 계선주)·현문 사다리
            PierRod(sg, "MooringLine", new Vector3(xe, ShipDeckY - 0.3f, ShipZ0 + 1.5f), new Vector3(QuayX + 0.95f, 0.5f, -16f), 0.045f, rope);
            PierRod(sg, "MooringLine", new Vector3(xe, ShipDeckY - 0.3f, ShipZ0 + 3f), new Vector3(QuayX + 0.95f, 0.5f, 0f), 0.045f, rope);
            PierRod(sg, "MooringLine", new Vector3(xe, ShipDeckY - 0.3f, 29f), new Vector3(QuayX + 0.95f, 0.5f, 24f), 0.045f, rope);
            PierRod(sg, "MooringLine", new Vector3(xe, ShipDeckY - 0.3f, 46f), new Vector3(QuayX + 0.95f, 0.5f, 48f), 0.045f, rope);
            Vector3 g0 = new Vector3(QuayX - 0.15f, 0.25f, 3f), g1 = new Vector3(xe + 0.45f, ShipDeckY + 0.1f, 11.5f);
            PierBeam(sg, "Gangway", g0, g1, 0.8f, 0.08f, white);
            PierRod(sg, "GangwayRail", g0 + new Vector3(0.38f, 1f, 0f), g1 + new Vector3(0.38f, 1f, 0f), 0.025f, white);
            PierRod(sg, "GangwayRail", g0 + new Vector3(-0.38f, 1f, 0f), g1 + new Vector3(-0.38f, 1f, 0f), 0.025f, white);
        }

        // ---------------------------------------------------------------- 컨테이너 크레인(가까운 것 1기, 놀이 구역 북쪽 밖)
        static void PierCrane(Transform g)
        {
            var cg = SPP.Group(g, "Crane");
            var steel = SPP.LitMat("PierCrane", new Color(0.07f, 0.14f, 0.23f), 0.3f, 0.4f);
            var dark = SPP.LitMat("PierCraneDark", new Color(0.035f, 0.04f, 0.05f), 0.4f, 0.35f);
            var house = SPP.LitMat("PierCraneHouse", new Color(0.3f, 0.31f, 0.32f), 0.1f, 0.35f);
            var yellow = SPP.LitMat("PierSpreader", new Color(0.6f, 0.43f, 0.04f), 0.2f, 0.35f);
            var flood = SPP.EmisMat("PierCraneFlood", new Color(1f, 0.93f, 0.8f), 7000f);
            var cab = SPP.EmisMat("PierCraneCab", new Color(0.7f, 0.9f, 1f), 70f);
            var red = SPP.EmisMat("AviationRed", new Color(1f, 0.08f, 0.05f), 400f);
            const float xs = QuayX + 1.2f, xl = -44f, z0 = 26f, z1 = 41f, zm = 33.5f, top = 34f, mid = 13f, boomY = 36f;
            float xm = (xs + xl) * 0.5f;

            foreach (float x in new[] { xs, xl })
                foreach (float z in new[] { z0, z1 })
                {
                    PierBox(cg, "Leg", new Vector3(x, top * 0.5f + 0.5f, z), new Vector3(1.3f, top - 1f, 1.3f), steel);
                    PierBox(cg, "Bogie", new Vector3(x, 0.55f, z), new Vector3(1.7f, 1.1f, 4.2f), dark);
                }
            foreach (float x in new[] { xs, xl })
            {
                PierBox(cg, "Sill", new Vector3(x, 1.6f, zm), new Vector3(1f, 1f, z1 - z0), steel);
                PierBox(cg, "PortalZ", new Vector3(x, mid, zm), new Vector3(1f, 1.3f, z1 - z0), steel);
                PierBox(cg, "TopZ", new Vector3(x, top, zm), new Vector3(1.2f, 1.6f, z1 - z0 + 1.3f), steel);
            }
            foreach (float z in new[] { z0, z1 })
            {
                PierBox(cg, "PortalX", new Vector3(xm, mid, z), new Vector3(xl - xs, 1.3f, 1f), steel);
                PierBox(cg, "TopX", new Vector3(xm, top, z), new Vector3(xl - xs + 1.3f, 1.6f, 1.2f), steel);
                PierBeam(cg, "Brace", new Vector3(xs, 1.8f, z), new Vector3(xl, mid - 0.6f, z), 0.5f, 0.5f, steel);
                PierBeam(cg, "Brace", new Vector3(xl, 1.8f, z), new Vector3(xs, mid - 0.6f, z), 0.5f, 0.5f, steel);
                PierBeam(cg, "Brace", new Vector3(xs, mid + 0.6f, z), new Vector3(xl, top - 0.8f, z), 0.55f, 0.55f, steel);
            }
            // 붐(바다 쪽 26m, 뒤로 8m) 두 줄 + 가로 띠
            const float bx0 = -86f, bx1 = -36f;
            foreach (float z in new[] { zm - 3f, zm + 3f })
                PierBox(cg, "Boom", new Vector3((bx0 + bx1) * 0.5f, boomY, z), new Vector3(bx1 - bx0, 2.2f, 1.3f), steel);
            for (float x = bx0 + 1f; x <= bx1; x += 6f) PierBox(cg, "BoomTie", new Vector3(x, boomY + 0.9f, zm), new Vector3(0.5f, 0.5f, 6f), steel);
            // 꼭대기 삼각 틀과 당김줄
            Vector3 apex = new Vector3(xs + 3f, 51f, zm);
            foreach (float z in new[] { zm - 3f, zm + 3f })
            {
                PierBeam(cg, "AFrame", new Vector3(xs, top + 0.8f, z), apex, 0.9f, 0.9f, steel);
                PierBeam(cg, "AFrame", new Vector3(xs + 11f, top + 0.8f, z), apex, 0.7f, 0.7f, steel);
                PierBeam(cg, "Forestay", apex, new Vector3(bx0 + 1f, boomY + 1.1f, z), 0.32f, 0.32f, steel);
                PierBeam(cg, "Forestay", apex, new Vector3(bx0 + 18f, boomY + 1.1f, z), 0.28f, 0.28f, steel);
                PierBeam(cg, "Backstay", apex, new Vector3(bx1 - 0.5f, boomY + 1.1f, z), 0.32f, 0.32f, steel);
            }
            PierBox(cg, "MachineryHouse", new Vector3(xl + 1f, boomY + 3.2f, zm), new Vector3(9f, 4.2f, 7f), house);
            // 트롤리·운전실·스프레더에 매달린 컨테이너(배 위)
            float tx = ShipX + 1.5f;
            PierBox(cg, "Trolley", new Vector3(tx, boomY - 1.6f, zm), new Vector3(4f, 1.1f, 5f), dark);
            PierBox(cg, "Cab", new Vector3(tx + 3.2f, boomY - 3.3f, zm + 2.6f), new Vector3(2.2f, 2.2f, 2.2f), house);
            PierBox(cg, "CabWindow", new Vector3(tx + 3.2f, boomY - 3.5f, zm + 1.47f), new Vector3(1.9f, 1.1f, 0.06f), cab);
            const float spreadY = 24.4f;
            foreach (float dx in new[] { -1.1f, 1.1f })
                foreach (float dz in new[] { -2.7f, 2.7f })
                    PierRod(cg, "HoistCable", new Vector3(tx + dx, boomY - 2.1f, zm + dz * 0.6f), new Vector3(tx + dx, spreadY, zm + dz), 0.03f, dark);
            PierBox(cg, "Spreader", new Vector3(tx, spreadY, zm), new Vector3(2.6f, 0.4f, 6.3f), yellow);
            var hang = PlaceProp(cg, "container", "HangingContainer", new Vector3(tx, spreadY - 0.2f - 2.6f, zm), 90f, false, null, 0f);
            if (hang != null) PierTintContainer(hang, 3, false);
            // 투광등(붐 아래)과 항공 장애등
            for (float x = bx0 + 6f; x <= bx1 - 4f; x += 8f) PierBox(cg, "BoomFlood", new Vector3(x, boomY - 1.2f, zm), new Vector3(1.2f, 0.15f, 0.5f), flood);
            PierSpot(cg, "CraneFloodShip", new Vector3(tx, boomY - 1.5f, zm), new Vector3(0.05f, -1f, 0f), 42000f, 50f, 96f, new Color(1f, 0.93f, 0.8f), 0, 1.3f);
            PierSpot(cg, "CraneFloodQuay", new Vector3(xm, boomY - 1.5f, zm), new Vector3(0f, -1f, -0.3f), 36000f, 52f, 105f, new Color(1f, 0.93f, 0.8f), 0, 1.3f);
            PierBall(cg, "AviationLight", apex + Vector3.up * 0.8f, 0.9f, red);
            PierBall(cg, "AviationLight", new Vector3(bx0, boomY + 1.6f, zm), 0.8f, red);
            PierBall(cg, "AviationLight", new Vector3(bx1, boomY + 1.6f, zm), 0.8f, red);
        }

        // ---------------------------------------------------------------- 야적 컨테이너(색 변형)
        static readonly Dictionary<string, Material> pierVariantCache = new Dictionary<string, Material>();
        static readonly string[] PierVariantNames = { "navy", "green", "grey", "ochre" };

        static Color[] PierReadPixels(Texture2D t)
        {
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(t, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tmp = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, false);
            tmp.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            tmp.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tmp.GetPixels();
            Object.DestroyImmediate(tmp);
            return px;
        }

        /// <summary>컨테이너 재질(벽·지붕·틀)의 붉은 칠을 다른 색으로 바꾼 사본. 녹·때(채도 낮은 곳)는 그대로 둔다.</summary>
        static Material PierContainerVariant(Material src, int variant)
        {
            string vn = PierVariantNames[variant % PierVariantNames.Length];
            string key = src.name + "_" + vn;
            if (pierVariantCache.TryGetValue(key, out var cached) && cached != null) return cached;
            string matPath = $"{SPP.MatFolder}/{key}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, matPath); }
            else { m.CopyPropertiesFromMaterial(src); }
            var baseTex = src.HasProperty("_BaseColorMap") ? src.GetTexture("_BaseColorMap") as Texture2D : null;
            if (baseTex != null)
            {
                string texPath = $"{PierTexFolder}/{baseTex.name}_{vn}.png";
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(texPath) == null)
                {
                    var px = PierReadPixels(baseTex);
                    for (int i = 0; i < px.Length; i++)
                    {
                        Color.RGBToHSV(px[i], out float h, out float s, out float v);
                        if (s < 0.22f) continue;
                        float k = Mathf.InverseLerp(0.22f, 0.4f, s); // 칠한 면일수록 1
                        float nh = h, ns = s, nv = v;
                        switch (variant % 4)
                        {
                            case 0: nh = 0.6f; ns = s * 0.85f; nv = v * 0.72f; break;   // 남색
                            case 1: nh = 0.43f; ns = s * 0.75f; nv = v * 0.68f; break;  // 청록
                            case 2: ns = s * 0.1f; nv = v * 0.85f; break;               // 회색
                            default: nh = 0.105f; ns = s * 0.95f; nv = Mathf.Min(1f, v * 1.12f); break; // 황토
                        }
                        var c = Color.HSVToRGB(nh, ns, nv);
                        c.a = px[i].a;
                        px[i] = Color.Lerp(px[i], c, k);
                    }
                    var outTex = new Texture2D(baseTex.width, baseTex.height, TextureFormat.RGBA32, false, false);
                    outTex.SetPixels(px);
                    outTex.Apply();
                    System.IO.File.WriteAllBytes(texPath, outTex.EncodeToPNG());
                    Object.DestroyImmediate(outTex);
                    AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceSynchronousImport);
                }
                var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (nt != null) { m.SetTexture("_BaseColorMap", nt); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", nt); }
            }
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            pierVariantCache[key] = m;
            return m;
        }

        static void PierTintContainer(GameObject holder, int variant, bool castShadow)
        {
            foreach (var r in holder.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = mats[i].name;
                    if (variant >= 0 && (n == "container_mat_wall" || n == "container_mat_roof" || n == "container_mat_frame")) mats[i] = PierContainerVariant(mats[i], variant);
                }
                r.sharedMaterials = mats;
                if (!castShadow) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        static void PierYard(Transform g, Transform col)
        {
            // 충돌체가 있는 것은 Level/Pier 아래(길찾기 굽기에 들어간다)
            int idx = 0;
            GameObject C(float x, float z, float yaw, int level, int variant)
            {
                var h = PlaceProp(col, "container", "PierContainer_" + idx++, new Vector3(x, level * 2.6f, z), yaw, true, null, 0f);
                if (h != null) PierTintContainer(h, variant, true);
                return h;
            }
            // 남쪽 끝 벽(2단)
            // 서쪽 끝 한 칸은 비운다: 안벽을 따라 남쪽으로 이어지는 길(오토바이가 들어온 길)
            C(-50.8f, -18.9f, 0f, 0, -1); C(-44.7f, -18.9f, 0f, 0, 2);
            C(-50.8f, -18.9f, 1.5f, 1, 1);
            // 북쪽 끝 벽(2~3단)
            C(-56.9f, 18.9f, 0f, 0, 1); C(-50.8f, 18.9f, 0f, 0, 3); C(-44.7f, 18.9f, 0f, 0, 0);
            C(-50.8f, 18.9f, 0f, 1, -1); C(-44.7f, 18.9f, -1.5f, 1, 2); C(-50.8f, 18.9f, 0f, 2, 0);
            // 가운데 더미: 통로를 만든다
            C(-47.5f, 9f, 90f, 0, 2); C(-44.9f, 9f, 90f, 0, -1); C(-47.5f, 9f, 90f, 1, 1);
            C(-51.2f, 4.2f, 0f, 0, 3); C(-51.2f, 4.2f, 3f, 1, 0);
            C(-43.4f, -13f, 90f, 0, 1); C(-43.4f, -13f, 90f, 1, -1);
            // 소품(있는 것만)
            PlaceProp(col, "pallets", "Pier_Pallets", new Vector3(-52.6f, 0f, 11.6f), 20f, true, null, 0f);
            PlaceProp(col, "drums", "Pier_Drums", new Vector3(-58.4f, 0f, -4.6f), 0f, true, null, 0f);
            PlaceProp(col, "tarp", "Pier_Tarp", new Vector3(-45.8f, 0f, 15.6f), 0f, true, null, 0f);
            // 2026-12-14 직접 플레이: (-46.2, -16.6)이면 남쪽 벽과 가운데 더미 사이 1.7m 골목 입구를 막아 틈 0.6m — 지나갈 듯 보여 끼었다 → 남쪽 벽 앞으로
            PlaceProp(col, "pallets", "Pier_Pallets2", new Vector3(-49.4f, 0f, -17.15f), 0f, true, null, 0f);
        }

        // ---------------------------------------------------------------- 마더의 오토바이(탈출 지점)·안벽 사다리
        static void PierBike(Transform g)
        {
            var bg = SPP.Group(g, "Bike");
            var rubber = SPP.LitMat("PierRubber", new Color(0.02f, 0.02f, 0.02f), 0f, 0.2f);
            var body = SPP.LitMat("PierBikeBody", new Color(0.05f, 0.012f, 0.012f), 0.5f, 0.7f);
            var metal = SPP.LitMat("PierBikeMetal", new Color(0.16f, 0.16f, 0.17f), 0.9f, 0.6f);
            var black = SPP.LitMat("PierBikeBlack", new Color(0.02f, 0.02f, 0.022f), 0.2f, 0.4f);
            var iron = SPP.LitMat("PierIron", new Color(0.035f, 0.035f, 0.04f), 0.7f, 0.35f);
            var headGlow = SPP.EmisMat("PierBikeHead", new Color(1f, 0.92f, 0.75f), 9f);
            var tailGlow = SPP.EmisMat("PierBikeTail", new Color(1f, 0.06f, 0.04f), 14f);
            var bike = new GameObject("MotherBike").transform;
            bike.SetParent(bg, false);
            bike.position = new Vector3(PierStart.x - 1.9f, 0f, PierStart.z - 2.6f);
            bike.rotation = Quaternion.Euler(0f, 8f, -9f); // 옆 받침에 기대어 왼쪽으로 기울었다
            Vector3 W(float x, float y, float z) => bike.TransformPoint(new Vector3(x, y, z));
            GameObject B(string n, Vector3 lp, Vector3 size, Material m)
            {
                var b = PierBox(bike, n, Vector3.zero, size, m, true);
                b.transform.localPosition = lp;
                b.transform.localRotation = Quaternion.identity;
                return b;
            }
            // 바퀴(타이어·휠)
            foreach (float z in new[] { -0.72f, 0.73f })
            {
                PierRod(bike, "Tire", W(-0.065f, 0.31f, z), W(0.065f, 0.31f, z), 0.31f, rubber, true);
                PierRod(bike, "Wheel", W(-0.07f, 0.31f, z), W(0.07f, 0.31f, z), 0.19f, metal, true);
            }
            // 앞 포크·핸들·전조등
            foreach (float x in new[] { -0.1f, 0.1f }) PierRod(bike, "Fork", W(x, 0.31f, 0.73f), W(x, 1f, 0.46f), 0.025f, metal, true);
            PierRod(bike, "Handlebar", W(-0.34f, 1.03f, 0.42f), W(0.34f, 1.03f, 0.42f), 0.016f, black, true);
            foreach (float x in new[] { -0.28f, 0.28f }) PierRod(bike, "Grip", W(x, 1.03f, 0.42f), W(x + 0.09f * Mathf.Sign(x), 1.03f, 0.42f), 0.022f, rubber, true);
            PierBall(bike, "Headlight", W(0f, 0.9f, 0.6f), 0.19f, headGlow);
            B("FrontFender", new Vector3(0f, 0.66f, 0.73f), new Vector3(0.13f, 0.03f, 0.5f), body);
            // 차체: 엔진·연료통·안장·꼬리
            B("Engine", new Vector3(0f, 0.43f, 0.04f), new Vector3(0.3f, 0.36f, 0.5f), metal);
            var tank = PierBall(bike, "Tank", W(0f, 0.86f, 0.12f), 1f, body);
            tank.transform.rotation = bike.rotation;
            tank.transform.localScale = new Vector3(0.34f, 0.27f, 0.62f);
            tank.GetComponent<MeshRenderer>().receiveShadows = true;
            B("Seat", new Vector3(0f, 0.82f, -0.42f), new Vector3(0.3f, 0.09f, 0.62f), black);
            B("Tail", new Vector3(0f, 0.86f, -0.84f), new Vector3(0.2f, 0.1f, 0.3f), body);
            B("TailLight", new Vector3(0f, 0.86f, -1f), new Vector3(0.14f, 0.05f, 0.03f), tailGlow);
            B("RearFender", new Vector3(0f, 0.68f, -0.78f), new Vector3(0.14f, 0.03f, 0.46f), black);
            PierBeam(bike, "Swingarm", W(0f, 0.4f, -0.12f), W(0f, 0.31f, -0.72f), 0.16f, 0.06f, metal);
            PierBeam(bike, "Frame", W(0f, 0.95f, 0.4f), W(0f, 0.5f, 0.3f), 0.06f, 0.06f, black);
            PierRod(bike, "Exhaust", W(0.17f, 0.3f, 0.05f), W(0.2f, 0.44f, -0.9f), 0.045f, metal, true);
            PierRod(bike, "SideStand", W(-0.12f, 0.3f, -0.05f), W(-0.3f, 0.01f, -0.02f), 0.012f, metal, true);
            // 안벽 사다리(물로 내려가는 철 사다리)
            float lx = QuayX - 0.76f, lz = PierStart.z + 6f;
            foreach (float dz in new[] { -0.22f, 0.22f })
                PierBox(bg, "LadderRail", new Vector3(lx, -0.3f, lz + dz), new Vector3(0.04f, 2.9f, 0.04f), iron, true);
            for (float y = -1.5f; y < 0.05f; y += 0.3f) PierBox(bg, "LadderRung", new Vector3(lx, y, lz), new Vector3(0.03f, 0.03f, 0.44f), iron, true);
        }

        // ---------------------------------------------------------------- 부두 가로등·밝기 구역
        static void PierLights(Transform g, Transform col)
        {
            var lg = SPP.Group(g, "Lamps");
            var lampPrefab = LoadEnv("lamp");
            var iron = SPP.LitMat("PierIron", new Color(0.035f, 0.035f, 0.04f), 0.7f, 0.35f);
            var head = SPP.EmisMat("PierLampHead", new Color(1f, 0.74f, 0.45f), 4000f);
            // (자리, 팔 방향) — 모듈의 팔은 로컬 +x. 세 번째는 시작 지점 남쪽에서 북쪽을 비춘다(오토바이·출발 자리)
            foreach (var (p, yaw) in new[] { (new Vector3(-41.3f, 0f, -11.2f), 180f), (new Vector3(-41.3f, 0f, 13f), 180f), (new Vector3(-54.4f, 0f, -17.2f), -90f) })
            {
                Vector3 arm = Quaternion.Euler(0f, yaw, 0f) * Vector3.right;
                Vector3 lightPos = p + arm * 1.2f + Vector3.up * 5.5f;
                if (lampPrefab != null)
                {
                    var h = SpawnProp(lampPrefab, lg, p, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
                    h.name = "PierLamp";
                    var wb = WorldMeshBounds(h.transform);
                    lightPos.y = wb.max.y - 0.35f;
                }
                else
                {
                    PierRod(lg, "Pole", p, p + Vector3.up * 5.8f, 0.07f, iron, true);
                    PierBox(lg, "Head", p + arm * 0.6f + Vector3.up * 5.8f, new Vector3(0.5f, 0.12f, 0.5f), head, true);
                }
                PierSpot(lg, "PierLampLight", lightPos, Vector3.down, 820f, 24f, 135f, new Color(1f, 0.74f, 0.45f), 1024, 1f);
                Zone(col, "PierLamp", new Vector3(lightPos.x, 1.5f, lightPos.z), new Vector3(9f, 3f, 9f), 1f);
            }
        }

        // ---------------------------------------------------------------- 시작·탈출 지점
        static void PierMoveStart()
        {
            Vector3 s = PierStart;
            var pl = GameObject.Find("Player");
            if (pl != null) { pl.transform.position = s + Vector3.up * 0.05f; EditorUtility.SetDirty(pl.transform); }
            var cam = GameObject.Find("Main Camera");
            if (cam != null) { cam.transform.position = s + new Vector3(0f, 2.85f, -4f); EditorUtility.SetDirty(cam.transform); }
            var ex = GameObject.Find("Extraction_Point");
            if (ex != null) { ex.transform.position = s; EditorUtility.SetDirty(ex.transform); }
            var pad = GameObject.Find("Decor/StartPad");
            if (pad != null) { pad.transform.position = s + new Vector3(0f, 0.01f, 0f); EditorUtility.SetDirty(pad.transform); }
            var ui = Object.FindFirstObjectByType<GameUI>(FindObjectsInactive.Include);
            if (ui != null)
            {
                ui.extractPosition = s;
                ui.mapMin = new Vector2(QuayX - 1.5f, ui.mapMin.y);
                EditorUtility.SetDirty(ui);
            }
        }

        static void PierNavMesh()
        {
            var level = GameObject.Find("Level");
            var surface = level != null ? level.GetComponent<NavMeshSurface>() : null;
            if (surface == null) return;
            Physics.SyncTransforms();
            surface.BuildNavMesh();
            if (surface.navMeshData == null) { Debug.LogError("[ShadowProtocol] 부두: 길찾기 굽기 결과가 비었습니다."); return; }
            if (AssetDatabase.LoadAssetAtPath<NavMeshData>(NavAssetPath) != null) AssetDatabase.DeleteAsset(NavAssetPath);
            surface.navMeshData.name = "NavMesh-Level";
            AssetDatabase.CreateAsset(surface.navMeshData, NavAssetPath);
            EditorUtility.SetDirty(surface);
        }
    }
}
