using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>2026-12-16 렉·상자 다시 만들기 확인용: 장면에서 prop_shelf·prop_bins·prop_crate 메시를 쓰는 물체의 자리·회전·크기와 메시 범위를 Captures/prop_list.txt에 적는다.</summary>
    public static class ShadowProtocolPropList
    {
        [MenuItem("ShadowProtocol/Debug/Prop List")]
        public static void Run()
        {
            var sb = new StringBuilder();
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include))
            {
                var m = mf.sharedMesh; if (m == null) continue;
                if (m.name != "prop_shelf" && m.name != "prop_bins" && m.name != "prop_crate") continue;
                var t = mf.transform; var r = mf.GetComponent<MeshRenderer>();
                string path = t.name; for (var p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
                sb.AppendLine($"{m.name}\t{path}\tpos {t.position.x:0.00} {t.position.y:0.00} {t.position.z:0.00}\trot {t.eulerAngles.x:0} {t.eulerAngles.y:0} {t.eulerAngles.z:0}\tscl {t.lossyScale.x:0.00} {t.lossyScale.y:0.00} {t.lossyScale.z:0.00}\tbounds c{m.bounds.center:F3} s{m.bounds.size:F3}\tmat {(r != null && r.sharedMaterial != null ? r.sharedMaterial.name : "-")}\tsub {m.subMeshCount}\tactive {mf.gameObject.activeInHierarchy}");
            }
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "Captures", "prop_list.txt"), sb.ToString());
        }
    }
}
