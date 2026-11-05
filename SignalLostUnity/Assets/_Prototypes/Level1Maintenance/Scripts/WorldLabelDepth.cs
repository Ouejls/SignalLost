using UnityEngine;

namespace SignalLost.Prototypes.Level1Maintenance
{
    [ExecuteAlways, RequireComponent(typeof(TextMesh))]
    public sealed class WorldLabelDepth : MonoBehaviour
    {
        [SerializeField] private Material depthMaterial;
        private MaterialPropertyBlock block;
        public void Configure(Material value) { depthMaterial = value; Apply(); }
        private void OnEnable() { Font.textureRebuilt += FontChanged; Apply(); }
        private void OnDisable() { Font.textureRebuilt -= FontChanged; }
        private void FontChanged(Font font) { if (GetComponent<TextMesh>().font == font) Apply(); }
        private void Apply()
        {
            var text = GetComponent<TextMesh>();
            var renderer = GetComponent<MeshRenderer>();
            if (depthMaterial == null || text == null || text.font == null || renderer == null) return;
            block ??= new MaterialPropertyBlock();
            if (renderer.sharedMaterial != depthMaterial) renderer.sharedMaterial = depthMaterial;
            renderer.GetPropertyBlock(block);
            block.SetTexture("_MainTex", text.font.material.mainTexture);
            renderer.SetPropertyBlock(block);
        }
    }
}
