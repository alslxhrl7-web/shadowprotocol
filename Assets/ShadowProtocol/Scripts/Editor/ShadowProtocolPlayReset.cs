using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;

namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 플레이할 때 스크립트를 다시 불러오지 않게 하면서 정적 값은 처음 상태로 돌린다(2026-12-22).
    /// 원인: 다시 불러올 때마다 편집기 메모리가 새고(플레이 한 번에 9~18MB) 233번 뒤에는 한 번 불러오는 데 66초가 걸렸다.
    /// 다시 불러오기가 하던 일(정적 변수 · 정적 이벤트 초기화)을 플레이 시작 직전, 씬이 깨어나기 전에 대신 한다.
    /// 다시 불러오기를 켜 두면(통로 명령 playreload 1) 아무것도 하지 않는다.
    /// </summary>
    public static class ShadowProtocolPlayReset
    {
        const BindingFlags Own = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        /// <summary>[InitializeOnLoad] 형식은 생성자를 다시 부르면 편집기 이벤트가 겹치므로, 불러온 직후의 단순 값만 적어 두었다가 되돌린다</summary>
        static readonly Dictionary<FieldInfo, object> loaded = new Dictionary<FieldInfo, object>();

        static bool Ours(Assembly a) { string n; try { n = a.GetName().Name; } catch { return false; } return n == "Assembly-CSharp" || n == "Assembly-CSharp-Editor"; } // 2026-12-29: 경로에 한글이 든 임시 어셈블리에서 GetName이 예외를 던져 초기화가 통째로 멈췄다(3회) → 그런 어셈블리는 건너뜀
        static IEnumerable<Type> Types() => AppDomain.CurrentDomain.GetAssemblies().Where(Ours).SelectMany(a => a.GetTypes())
            .Where(t => t != typeof(ShadowProtocolPlayReset) && !t.IsEnum && !t.IsInterface && !t.ContainsGenericParameters && !t.IsDefined(typeof(CompilerGeneratedAttribute), false) && t.DeclaringType != typeof(ShadowProtocolPlayReset));
        static Type Root(Type t) { while (t.DeclaringType != null) t = t.DeclaringType; return t; }
        static bool Simple(Type t) => t.IsPrimitive || t.IsEnum || t == typeof(string);

        [InitializeOnLoadMethod]
        static void Remember()
        {
            loaded.Clear();
            foreach (var t in Types())
                if (t.IsDefined(typeof(InitializeOnLoadAttribute), false))
                    foreach (var f in t.GetFields(Own)) if (!f.IsLiteral && !f.IsInitOnly && Simple(f.FieldType)) loaded[f] = f.GetValue(null);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            if (!EditorSettings.enterPlayModeOptionsEnabled || (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableDomainReload) == 0) return;
            var sw = System.Diagnostics.Stopwatch.StartNew(); int types = 0, fields = 0, fail = 0;
            int ev = Unhook(typeof(UnityEngine.SceneManagement.SceneManager)) + Unhook(typeof(Application)) + Unhook(typeof(UnityEngine.Rendering.RenderPipelineManager)) + Unhook(typeof(Camera));
            foreach (var kv in loaded) { kv.Key.SetValue(null, kv.Value); fields++; }
            foreach (var t in Types())
            {
                if (t.IsDefined(typeof(InitializeOnLoadAttribute), false)) continue;
                var fs = t.GetFields(Own).Where(f => !f.IsLiteral && !f.IsInitOnly && !f.IsDefined(typeof(ThreadStaticAttribute), false)).ToArray();
                if (fs.Length == 0 && t.TypeInitializer == null) continue;
                try
                {
                    RuntimeHelpers.RunClassConstructor(t.TypeHandle);
                    foreach (var f in fs)
                    {
                        // 코드로 만든 임시 물체는 지우고 비운다(CombatSettings가 플레이마다 하나씩 남던 것)
                        if (f.GetValue(null) is ScriptableObject so && so != null && !EditorUtility.IsPersistent(so) && !(so is EditorWindow)) UnityEngine.Object.DestroyImmediate(so);
                        f.SetValue(null, f.FieldType.IsValueType ? Activator.CreateInstance(f.FieldType) : null); fields++;
                    }
                    // static readonly 참조는 컴파일된 코드에 주소가 박혀 있다. 새 물체로 바뀌면 옛 물체가 지워진 뒤 쓰레기 값을 읽어 무한 반복에 빠졌다(2026-12-22)
                    // → 원래 물체를 도로 넣고 내용만 새것으로 채운다
                    var fixedRefs = t.GetFields(Own).Where(f => f.IsInitOnly && !f.FieldType.IsValueType).Select(f => (f, old: f.GetValue(null))).ToArray();
                    if (t.TypeInitializer != null)
                    {
                        t.TypeInitializer.Invoke(null, null);
                        foreach (var (f, old) in fixedRefs)
                        {
                            object fresh = f.GetValue(null); if (ReferenceEquals(fresh, old) || old == null) continue;
                            f.SetValue(null, old);
                            if (!ReferenceEquals(f.GetValue(null), old)) { pinned.Add(old); fail++; Debug.LogWarning($"[플레이 초기화] {t.FullName}.{f.Name} 고정 값을 되돌리지 못함"); }
                            else if (!Refill(old, fresh) && !(old is string) && !(old is Delegate)) left.Add(f.FieldType.Name);
                        }
                    }
                    types++;
                }
                catch (Exception e) { fail++; Debug.LogWarning($"[플레이 초기화] {t.FullName} 실패: {(e.InnerException ?? e).Message}"); }
            }
            Debug.Log($"[플레이 초기화] 형식 {types}개, 값 {fields}개, 이벤트 {ev}개 되돌림, 실패 {fail}, 그대로 둔 고정 값 [{string.Join(",", left)}], {sw.ElapsedMilliseconds}ms");
        }

        static readonly List<object> pinned = new List<object>();
        static readonly HashSet<string> left = new HashSet<string>();

        /// <summary>고정 목록 · 표의 내용을 처음 만든 것과 같게 한다. 다루지 못하는 종류면 false</summary>
        static bool Refill(object old, object fresh)
        {
            if (old is Array oa && fresh is Array fa) { if (oa.Rank != 1 || oa.Length != fa.Length) return false; Array.Copy(fa, oa, oa.Length); return true; }
            if (old is IDictionary od && fresh is IDictionary fd) { od.Clear(); foreach (DictionaryEntry e in fd) od.Add(e.Key, e.Value); return true; }
            if (old is IList ol && fresh is IList fl) { ol.Clear(); foreach (var x in fl) ol.Add(x); return true; }
            var t = old.GetType();
            if (!t.IsGenericType) return false;
            var g = t.GetGenericTypeDefinition(); string add = g == typeof(HashSet<>) ? "Add" : g == typeof(Queue<>) ? "Enqueue" : g == typeof(Stack<>) ? "Push" : null;
            if (add == null) return false;
            var items = ((IEnumerable)fresh).Cast<object>().ToList(); if (add == "Push") items.Reverse();
            t.GetMethod("Clear").Invoke(old, null); var m = t.GetMethod(add, new[] { t.GetGenericArguments()[0] });
            foreach (var x in items) m.Invoke(old, new[] { x });
            return true;
        }

        /// <summary>Unity 정적 이벤트에 걸린 우리 함수만 뗀다</summary>
        static int Unhook(Type t)
        {
            int n = 0;
            foreach (var f in t.GetFields(Own))
            {
                if (f.IsInitOnly || !typeof(Delegate).IsAssignableFrom(f.FieldType) || !(f.GetValue(null) is Delegate d)) continue;
                Delegate keep = d;
                foreach (var one in d.GetInvocationList()) if (Ours(one.Method.Module.Assembly) && !Root(one.Method.DeclaringType).IsDefined(typeof(InitializeOnLoadAttribute), false)) { keep = Delegate.Remove(keep, one); n++; }
                if (!ReferenceEquals(keep, d)) f.SetValue(null, keep);
            }
            return n;
        }
    }
}
