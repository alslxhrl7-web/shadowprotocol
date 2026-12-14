using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 홀·서버실 2판(2026-12-11, 사용자 "더 다듬고"). ShadowProtocolScenePolishInterior.Build가 부른다.
    /// - 서버실: 서쪽 벽 아르고스 분석 화면(인간 행동 일치율 실시간, ArgosScreen), 랙 앞면 상태 불빛(LedPanel), 랙 앞 통풍 바닥판(데칼).
    /// - 홀: 선반 통로 위 매다는 구역 표지 A/B/C(「도자기·회화」「불교 미술」「반출 대기」 — 장물 창고라는 이야기), 남·북 벽 배관, 홀 서버 랙 불빛.
    /// 이 단계의 소품은 모두 벽에 붙거나 머리 위라 경비 NavMesh와 무관하다.
    /// </summary>
    public static partial class ShadowProtocolScenePolishInterior
    {
        static Material EmUnlit(string name, Texture2D tex, Color col, float nits, bool additive)
        {
            string path = ShadowProtocolScenePolish.MatFolder + "/Int_" + name + ".mat";
            var sh = Shader.Find("HDRP/Unlit");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetFloat("_SurfaceType", additive ? 1f : 0f);
            m.SetFloat("_BlendMode", 1f);
            m.SetFloat("_EnableFogOnTransparent", 0f);
            m.SetTexture("_UnlitColorMap", tex);
            m.SetColor("_UnlitColor", Color.black); // 밝기는 발광(nits)으로만 정한다
            HDMaterial.SetUseEmissiveIntensity(m, true);
            HDMaterial.SetEmissiveColor(m, col);
            HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
            m.SetTexture("_EmissiveColorMap", tex);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>
        /// 고스트 비전(GhostVision.cs) 재질: 벽 너머에서도 보이게 깊이 검사를 끄고(Always) 가산으로 겹쳐 그리는 발광 Unlit.
        /// 1판(5~6 nits, 옅은 주황)은 색 빼기 효과와 겹쳐 거의 흰 덩어리로 보였다 → 진한 빨강 주황, 1.6~2.2 nits.
        /// 실행 중에 Resources에서 불러 쓴다(셰이더 키워드를 편집기에서 맞춰 두어야 빌드에서 그대로 나온다).
        /// </summary>
        static void BuildGhostVisionMaterials()
        {
            const string dir = "Assets/ShadowProtocol/Resources";
            foreach (var (name, col, nits) in new[] { ("SP_GhostGuard", new Color(1f, 0.16f, 0.02f), 1.6f), ("SP_GhostTarget", new Color(1f, 0.62f, 0.04f), 2.2f) })
            {
                string path = dir + "/" + name + ".mat";
                var sh = Shader.Find("HDRP/Unlit");
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
                m.shader = sh;
                m.SetFloat("_SurfaceType", 1f);
                m.SetFloat("_BlendMode", 1f);          // 가산
                m.SetFloat("_EnableFogOnTransparent", 0f);
                m.SetFloat("_DoubleSidedEnable", 1f);
                m.SetFloat("_TransparentZWrite", 0f);
                m.SetFloat("_ZTestTransparent", (float)CompareFunction.Always);
                m.SetColor("_UnlitColor", Color.black);
                HDMaterial.SetUseEmissiveIntensity(m, true);
                HDMaterial.SetEmissiveColor(m, col);
                HDMaterial.SetEmissiveIntensity(m, nits, EmissiveIntensityUnit.Nits);
                HDMaterial.ValidateMaterial(m);
                m.SetFloat("_ZTestTransparent", (float)CompareFunction.Always); // 검증이 기본값으로 되돌리지 않게 한 번 더
                EditorUtility.SetDirty(m);
            }
            AssetDatabase.SaveAssets();
        }

        static GameObject QuadAt(Transform parent, string name, Material m, Vector3 pos, Vector3 n, Vector2 size, bool ownMesh)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(parent, false);
            q.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-n));
            q.transform.localScale = new Vector3(size.x, size.y, 1f);
            if (ownMesh)
            {
                var mf = q.GetComponent<MeshFilter>();
                var mesh = Object.Instantiate(mf.sharedMesh);
                mesh.name = name;
                Keep(mesh);
                mf.sharedMesh = mesh;
            }
            var r = q.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            propCount++;
            return q;
        }

        static Bounds RendererBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>랙 앞면 양옆에 불빛 띠 2개(front = 랙 앞이 보는 방향)</summary>
        static void RackLeds(Transform g, string rackName, Vector3 front, Material led)
        {
            var rack = GameObject.Find(rackName);
            if (rack == null) { Debug.LogWarning("[ShadowProtocol] 랙 없음: " + rackName); return; }
            var b = RendererBounds(rack);
            Vector3 side = Vector3.Cross(Vector3.up, front).normalized;
            float halfW = Mathf.Abs(Vector3.Dot(b.extents, side));
            float halfD = Mathf.Abs(Vector3.Dot(b.extents, front));
            Vector3 face = b.center + front * (halfD + 0.008f);
            float h = b.size.y * 0.7f;
            foreach (float s in new[] { -0.62f, 0.62f })
            {
                var p = face + side * (halfW * s);
                p.y = b.min.y + b.size.y * 0.5f;
                var q = QuadAt(g, rackName + "_Leds", led, p, front, new Vector2(0.05f, h), false);
                q.AddComponent<LedPanel>();
            }
        }

        // ================================================================ 서버실
        static void BuildServerRoom2(Transform g)
        {
            var led = EmUnlit("RackLeds", T("rack_leds"), Color.white, 45f, true);
            for (int i = 1; i <= 4; i++) RackLeds(g, "Server_V" + i, Vector3.back, led);

            // 랙 앞 통풍 바닥판(냉기 통로)
            var vb = new Bounds();
            bool any = false;
            for (int i = 1; i <= 4; i++)
            {
                var r = GameObject.Find("Server_V" + i);
                if (r == null) continue;
                var b = RendererBounds(r);
                if (!any) { vb = b; any = true; } else vb.Encapsulate(b);
            }
            if (any)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(ShadowProtocolScenePolish.MatFolder + "/Int_VentDecal.mat");
                if (m == null) { m = new Material(Shader.Find("HDRP/Decal")); AssetDatabase.CreateAsset(m, ShadowProtocolScenePolish.MatFolder + "/Int_VentDecal.mat"); }
                m.shader = Shader.Find("HDRP/Decal");
                m.SetTexture("_BaseColorMap", T("vent_tile")); m.SetColor("_BaseColor", Color.white);
                m.SetFloat("_AffectAlbedo", 1f); m.SetFloat("_AffectNormal", 0f); m.SetFloat("_DecalBlend", 1f);
                HDMaterial.ValidateMaterial(m);
                float w = Mathf.Round(vb.size.x / 0.6f) * 0.6f, d = 1.2f;
                var go = new GameObject("VentTiles");
                go.transform.SetParent(g, false);
                go.transform.SetPositionAndRotation(new Vector3(vb.center.x, 0f, vb.min.z - d * 0.5f - 0.05f), Quaternion.Euler(90f, 0f, 0f));
                var dp = go.AddComponent<DecalProjector>();
                dp.material = m; dp.size = new Vector3(w, d, 0.24f); dp.pivot = Vector3.zero;
                dp.uvScale = new Vector2(w / 0.6f, d / 0.6f); dp.drawDistance = 40f;
            }

            BuildArgosScreen(g);
            ShadowProtocolPierProps.ApplyInterior(false); // 2026-12-14 진열장·환풍기·아르고스 화면 → Blender 모델(이미 들어간 것은 건너뜀)
        }

        static void BuildArgosScreen(Transform g)
        {
            if (!Hit(new Vector3(7.2f, 1.75f, 14.9f), Vector3.left, out var h, 4f)) return;
            var n = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
            var root = new GameObject("ArgosScreen").transform;
            root.SetParent(g, false);
            Vector3 c = h.point + n * 0.012f;
            Vector3 right = Vector3.Cross(Vector3.up, -n); // 화면을 보는 사람의 오른쪽
            const float W = 1.6f, H = 0.9f;
            Vector3 P(float px, float py, float lift) => c + n * lift + right * ((px / 1600f - 0.5f) * W) + Vector3.up * ((0.5f - py / 900f) * H);

            var frame = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(frame.GetComponent<Collider>());
            frame.name = "Bezel";
            frame.transform.SetParent(root, false);
            frame.transform.SetPositionAndRotation(c + n * 0.025f, Quaternion.LookRotation(n));
            frame.transform.localScale = new Vector3(W + 0.08f, H + 0.08f, 0.05f);
            frame.GetComponent<MeshRenderer>().sharedMaterial = Mat("DarkPlastic");
            propCount++;

            var bgM = EmUnlit("ArgosBg", T("argos_screen_bg"), Color.white, 18f, false);
            QuadAt(root, "Screen", bgM, c + n * 0.054f, n, new Vector2(W, H), false);

            var calm = EmUnlit("ArgosDigitsCalm", T("argos_digits"), new Color(0.55f, 0.85f, 1f), 70f, true);
            var alert = EmUnlit("ArgosDigitsAlert", T("argos_digits"), new Color(1f, 0.55f, 0.15f), 80f, true);
            var statusM = EmUnlit("ArgosStatus", T("argos_status"), new Color(0.85f, 0.92f, 1f), 45f, true);
            var barCalm = EmUnlit("ArgosBarCalm", Texture2D.whiteTexture, new Color(0.3f, 0.75f, 1f), 40f, false);
            var barAlert = EmUnlit("ArgosBarAlert", Texture2D.whiteTexture, new Color(1f, 0.5f, 0.12f), 45f, false);

            var scr = root.gameObject.AddComponent<ArgosScreen>();
            Vector2 dsz = new Vector2(0.12f, 0.18f);
            scr.tens = QuadAt(root, "Digit10", calm, P(700, 520, 0.06f), n, dsz, true).GetComponent<MeshFilter>();
            scr.ones = QuadAt(root, "Digit1", calm, P(815, 520, 0.06f), n, dsz, true).GetComponent<MeshFilter>();
            scr.percent = QuadAt(root, "DigitPct", calm, P(925, 530, 0.06f), n, dsz * 0.8f, true).GetComponent<MeshFilter>();
            scr.status = QuadAt(root, "Status", statusM, P(620, 790, 0.06f), n, new Vector2(0.9f, 0.09f), true).GetComponent<MeshFilter>();
            // 막대: 왼쪽 끝(74 px)이 원점인 축 → 비율만큼 x 크기
            var pivot = new GameObject("BarPivot").transform;
            pivot.SetParent(root, false);
            pivot.SetPositionAndRotation(P(74, 715, 0.058f), Quaternion.LookRotation(-n));
            var barQ = QuadAt(pivot, "Bar", barCalm, Vector3.zero, n, new Vector2(1.002f, 0.04f), false);
            barQ.transform.localPosition = new Vector3(0.501f, 0f, 0f);
            barQ.transform.localRotation = Quaternion.identity;
            scr.barPivot = pivot;
            scr.bar = barQ.GetComponent<MeshRenderer>();
            scr.tinted = new Renderer[] { scr.tens.GetComponent<Renderer>(), scr.ones.GetComponent<Renderer>(), scr.percent.GetComponent<Renderer>() };
            scr.calm = calm; scr.alert = alert; scr.barCalm = barCalm; scr.barAlert = barAlert;
            scr.Show(61);

            // 화면 빛이 벽·바닥에 조금 번지게(그림자 없음)
            var lg = new GameObject("ScreenGlow");
            lg.transform.SetParent(root, false);
            lg.transform.SetPositionAndRotation(c + n * 0.6f, Quaternion.LookRotation(n));
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.45f, 0.7f, 1f);
            l.range = 3.5f;
            l.intensity = 2f;
            l.shadows = LightShadows.None;
        }

        // ================================================================ 홀
        static void BuildHall2(Transform g)
        {
            var led = EmUnlit("RackLeds", T("rack_leds"), Color.white, 45f, true);
            RackLeds(g, "Server_H1", Vector3.left, led);
            RackLeds(g, "Server_H2", Vector3.left, led);

            // 선반 통로 위 매다는 구역 표지
            var steel = Mat("FramePaint");
            var chain = Mat("Steel");
            foreach (var (letter, pos) in new[] { ("A", new Vector3(-6.5f, 4.0f, 3.2f)), ("B", new Vector3(1.6f, 4.0f, -2.6f)), ("C", new Vector3(12.4f, 4.0f, 3.6f)) })
            {
                var sm = Tex("SignZone" + letter, "sign_zone_" + letter, 0.3f);
                // 1판은 어두운 천장 아래라 거의 안 읽혔다 → 반사 도료처럼 약하게 스스로 빛나게
                HDMaterial.SetUseEmissiveIntensity(sm, true);
                HDMaterial.SetEmissiveColor(sm, Color.white);
                HDMaterial.SetEmissiveIntensity(sm, 5f, EmissiveIntensityUnit.Nits);
                sm.SetTexture("_EmissiveColorMap", T("sign_zone_" + letter));
                HDMaterial.ValidateMaterial(sm);
                EditorUtility.SetDirty(sm);
                var root = new GameObject("ZoneSign_" + letter).transform;
                root.SetParent(g, false);
                root.position = pos;
                var fr = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(fr.GetComponent<Collider>());
                fr.name = "Frame"; fr.transform.SetParent(root, false);
                fr.transform.localScale = new Vector3(1.88f, 0.98f, 0.04f);
                fr.GetComponent<MeshRenderer>().sharedMaterial = steel;
                foreach (var n in new[] { Vector3.forward, Vector3.back })
                {
                    var q = QuadAt(root, "Face", sm, pos + n * 0.0215f, n, new Vector2(1.8f, 0.9f), false);
                    q.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
                    q.GetComponent<MeshRenderer>().receiveShadows = true;
                }
                foreach (float x in new[] { -0.75f, 0.75f })
                {
                    float top = pos.y + 0.49f, ceil = 5.98f; // 홀 천장 6 m
                    var cy = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(cy.GetComponent<Collider>());
                    cy.name = "Chain"; cy.transform.SetParent(root, false);
                    cy.transform.position = new Vector3(pos.x + x, (top + ceil) * 0.5f, pos.z);
                    cy.transform.localScale = new Vector3(0.012f, (ceil - top) * 0.5f, 0.012f);
                    cy.GetComponent<MeshRenderer>().sharedMaterial = chain;
                }
                propCount++;
            }

            // 남·북 벽 배관(노란 가스관 + 회색 배관, 2.5 m마다 받침)
            var yellow = Lit("PipeYellow", new Color(0.55f, 0.40f, 0.04f), 0.3f, 0.45f);
            var grey = Lit("PipeGrey", new Color(0.32f, 0.33f, 0.34f), 0.7f, 0.42f);
            foreach (var (probe, dir) in new[] { (new Vector3(0f, 5.3f, 8f), Vector3.forward), (new Vector3(0f, 5.3f, -8f), Vector3.back) })
            {
                if (!Hit(probe, dir, out var h, 6f)) continue;
                var n = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
                float z = h.point.z;
                // 남쪽 통로(바닥 3.2 m) 머리 위 높이
                foreach (var (r, y, off, m) in new[] { (0.07f, 5.25f, 0.16f, yellow), (0.045f, 5.52f, 0.13f, grey) })
                {
                    var cy = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(cy.GetComponent<Collider>());
                    cy.name = "Pipe"; cy.transform.SetParent(g, false);
                    cy.transform.SetPositionAndRotation(new Vector3(0f, y, z + n.z * off), Quaternion.Euler(0f, 0f, 90f));
                    cy.transform.localScale = new Vector3(r * 2f, 15.4f, r * 2f);
                    cy.GetComponent<MeshRenderer>().sharedMaterial = m;
                }
                for (float x = -15f; x <= 15.01f; x += 2.5f)
                {
                    var br = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(br.GetComponent<Collider>());
                    br.name = "PipeBracket"; br.transform.SetParent(g, false);
                    br.transform.position = new Vector3(x, 5.38f, z + n.z * 0.1f);
                    br.transform.localScale = new Vector3(0.05f, 0.42f, 0.2f);
                    br.GetComponent<MeshRenderer>().sharedMaterial = steel;
                }
                propCount++;
            }
        }
    }
}
