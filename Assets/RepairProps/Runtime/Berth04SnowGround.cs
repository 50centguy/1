using UnityEngine;

namespace BorderRepair.RepairProps
{
    // What the street's snow lies on, listed when the playable district is built: every ground surface the Surface shader
    // snows (pavements and steps, road and quay, the packed-snow relief) at street level, as its mesh and where it stands.
    // At run time the district is static-batched and these meshes can no longer be read back through their renderers, so
    // Berth04Snow rasterises them from here into the map the snow layer stands on. The relief is snow already: the layer
    // takes its shape (standing on the ground under it as deep as it is thick) and its mesh is put away.
    public sealed class Berth04SnowGround : MonoBehaviour
    {
        public Mesh[] meshes;
        public Matrix4x4[] toWorld;
        /// <summary>The Surface kind of each (1 pavement and steps, 2 road and quay, 4 packed-snow relief).</summary>
        public int[] kinds;
        /// <summary>World x/z the surfaces cover.</summary>
        public Rect area;
        /// <summary>The snow layer's material (Surface, _SNOW_LAYER on): the pavement's snow, the three kinds' cover and ground.</summary>
        public Material layer;
        /// <summary>Kept clear of the layer (manholes, drains and their meltwater, a door mat): centre x, z, half x, half z;
        /// half x negative for an ellipse.</summary>
        public Vector4[] bare;
        /// <summary>The packed-snow relief: drawn by the layer at run time (its thickness), so put away then.</summary>
        public Renderer[] replaced;
    }
}
