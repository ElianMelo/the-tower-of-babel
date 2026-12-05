using UnityEngine;

namespace TowerOfBabel.Buildings
{
    /// <summary>
    /// A second mesh the far tower draws on top of a piece's stage mesh, with its own material, from a build step on.
    /// The aquaria use it for their see-through water: the far stage mesh holds the opaque frame and sand, and this
    /// layer is the glass-and-water shell drawn with a transparent stand-in shader. Up close the prefab's own
    /// children (glass, water, kelp, fish) draw instead, so this component renders nothing by itself.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class FarRenderLayer : MonoBehaviour
    {
        [SerializeField] private Mesh mesh;
        [SerializeField] private Material material;
        [Tooltip("First build step the far tower draws this layer at.")]
        [SerializeField] private byte firstStage;

        public Mesh Mesh => mesh;
        public Material Material => material;
        public byte FirstStage => firstStage;

        public void Configure(Mesh layerMesh, Material layerMaterial, byte fromStage)
        {
            mesh = layerMesh; material = layerMaterial; firstStage = fromStage;
        }
    }
}
