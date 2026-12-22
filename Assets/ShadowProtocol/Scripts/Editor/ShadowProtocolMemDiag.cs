using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;

namespace ShadowProtocol.EditorTools
{
    /// <summary>편집기 메모리가 새는 곳 찾기(2026-12-22): 지금 살아 있는 물체를 종류 · 이름별 개수와 크기로 적는다. 통로 명령 objs 이름 → Captures/cmd/objs_이름.txt</summary>
    public static class ShadowProtocolMemDiag
    {
        public static string Dump(string tag)
        {
            var n = new Dictionary<string, int>(); var mb = new Dictionary<string, long>(); int all = 0;
            foreach (var o in Resources.FindObjectsOfTypeAll<Object>())
            {
                if (o == null) continue;
                string k = o.GetType().Name + "|" + o.name + "|" + (EditorUtility.IsPersistent(o) ? "파일" : "메모리") + "|" + o.hideFlags;
                n.TryGetValue(k, out int c); n[k] = c + 1; mb.TryGetValue(k, out long s); mb[k] = s + Profiler.GetRuntimeMemorySizeLong(o); all++;
            }
            File.WriteAllLines($"Captures/cmd/objs_{tag}.txt", n.Keys.OrderByDescending(k => mb[k]).Select(k => $"{n[k]}\t{mb[k]}\t{k}"));
            return $"물체 {all}개, 잡힌 메모리 {Profiler.GetTotalAllocatedMemoryLong() / 1048576}MB, 예약 {Profiler.GetTotalReservedMemoryLong() / 1048576}MB, 그래픽 {Profiler.GetAllocatedMemoryForGraphicsDriver() / 1048576}MB, 스크립트 {Profiler.GetMonoUsedSizeLong() / 1048576}MB";
        }
    }
}
