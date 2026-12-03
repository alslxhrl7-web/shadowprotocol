using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>
    /// 암살 순간의 작은 피 튀김(15세이용가 수준, STORY.md 「등급 기준」):
    /// 검붉은 방울 12~16개(지름 2~4.5cm)가 칼끝에서 짧게 튀고 중력으로 떨어지며 0.6초 안에 작아져 사라진다.
    /// 바닥 자국·화면 묻음·고임은 없다. 설정 「피 표현」(GameSettings.Blood)을 끄면 아무것도 나오지 않는다.
    /// 재질은 Resources/SP_BloodDrop(HDRP/Lit, 씬 빌더가 만든다).
    /// </summary>
    public class BloodFx : MonoBehaviour
    {
        static BloodFx inst;
        ParticleSystem ps;

        public static void Spray(Vector3 pos, Vector3 dir)
        {
            if (!GameSettings.Blood) return;
            if (inst == null)
            {
                var mat = Resources.Load<Material>("SP_BloodDrop");
                if (mat == null) return;
                inst = new GameObject("BloodFx").AddComponent<BloodFx>();
                inst.Build(mat);
            }
            inst.Emit(pos, dir);
        }

        void Build(Material mat)
        {
            ps = gameObject.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
            main.gravityModifier = 1.4f;
            main.maxParticles = 64;
            var em = ps.emission; em.enabled = false;
            var sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Cone;
            sh.angle = 28f;
            sh.radius = 0.02f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            var r = GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            r.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void Emit(Vector3 pos, Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.001f) dir = Vector3.up;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir.normalized));
            ps.Emit(Random.Range(12, 17));
        }
    }
}
