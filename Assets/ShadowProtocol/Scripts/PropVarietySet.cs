using UnityEngine;

namespace ShadowProtocol
{
    /// <summary>상자 더미 세 가지와 그 재질(편집기 메뉴 ShadowProtocol/Prop Variety가 만든다, 2026-12-21)</summary>
    public class PropVarietySet : ScriptableObject
    {
        public Mesh[] meshes;
        public Material[] materials;
    }
}
