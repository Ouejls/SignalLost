using System.Collections.Generic;
using SignalLost.Prototypes.Level1Maintenance;
using UnityEngine;

namespace SignalLost.Prototypes.Level6ArkBurn
{
    /// <summary>L1 grip treatment: original finish + additive emission, per material slot.</summary>
    public sealed class ArkBurnControlHighlight : MonoBehaviour
    {
        private readonly Dictionary<Renderer,Color[]> emissions=new();
        private readonly List<Material> clones=new();
        private MaterialPropertyBlock block;

        public void Present(Renderer[] renderers,bool active,bool hover,bool held)
        {
            block ??=new MaterialPropertyBlock();
            var wave=.5f+.5f*Mathf.Sin(Time.unscaledTime*6.5f);
            var flash=.08f+.92f*wave*wave;
            var glow=held?MaintenanceHud.Grip*.95f:hover?MaintenanceHud.Hover*.85f:
                active?MaintenanceHud.Cyan*(.85f*flash):Color.black;
            foreach(var renderer in renderers)
            {
                if(renderer==null)continue;
                if(!emissions.TryGetValue(renderer,out var original))
                {
                    var materials=renderer.sharedMaterials;original=new Color[materials.Length];
                    for(var slot=0;slot<materials.Length;slot++)
                    {
                        var material=materials[slot];
                        if(Application.isPlaying&&!material.IsKeywordEnabled("_EMISSION"))
                        {
                            material=new Material(material){name=material.name+" (L4 L1Highlight)"};
                            material.EnableKeyword("_EMISSION");material.SetColor("_EmissionColor",Color.black);
                            clones.Add(material);materials[slot]=material;
                        }
                        original[slot]=material.HasProperty("_EmissionColor")?material.GetColor("_EmissionColor"):Color.black;
                    }
                    if(Application.isPlaying)renderer.sharedMaterials=materials;
                    emissions.Add(renderer,original);
                }
                for(var slot=0;slot<original.Length;slot++)
                {
                    renderer.GetPropertyBlock(block,slot);
                    // L1 never replaces the base finish on an emissive grip.
                    var material=renderer.sharedMaterials[slot];
                    if(material.HasProperty("_BaseColor"))block.SetColor("_BaseColor",material.GetColor("_BaseColor"));
                    block.SetColor("_EmissionColor",original[slot]+glow);
                    renderer.SetPropertyBlock(block,slot);
                }
            }
        }
        private void OnDestroy(){foreach(var material in clones)if(material!=null)Destroy(material);}
    }
}
