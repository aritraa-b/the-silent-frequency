using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TSF.Gameplay
{
    /// <summary>
    /// Draws thousands of grass clumps cheaply with GPU instancing. The builder bakes every clump's transform into
    /// 24 m cells; each frame only the cells near the camera are drawn (no GameObjects, no colliders, no shadows cast).
    /// </summary>
    public sealed class TSF_FoliageInstancer : MonoBehaviour
    {
        [Serializable]
        public sealed class Cell
        {
            public Vector3 center;
            public int kind;                                  // index into meshes/materials
            public List<Matrix4x4> matrices = new List<Matrix4x4>();
        }

        [SerializeField] private Mesh[] meshes = new Mesh[0];
        [SerializeField] private Material[] materials = new Material[0];
        [SerializeField] private List<Cell> cells = new List<Cell>();
        [SerializeField] private float drawDistance = 48f;

        private readonly Matrix4x4[] _batch = new Matrix4x4[1023];

        public int InstanceCount { get { int n = 0; foreach (Cell c in cells) n += c.matrices.Count; return n; } }

        public void Configure(Mesh[] kindMeshes, Material[] kindMaterials, List<Cell> bakedCells, float distance)
        {
            meshes = kindMeshes; materials = kindMaterials; cells = bakedCells; drawDistance = distance;
        }

        private void Update()
        {
            Camera cam = TSF_Weather.ActiveCamera();
            if (cam == null || meshes.Length == 0) return;
            Vector3 eye = cam.transform.position;
            float max = (drawDistance + 18f) * (drawDistance + 18f);
            foreach (Cell c in cells)
            {
                if (c.kind < 0 || c.kind >= meshes.Length || meshes[c.kind] == null || materials[c.kind] == null) continue;
                Vector3 d = c.center - eye; d.y = 0f;
                if (d.sqrMagnitude > max) continue;
                int n = c.matrices.Count;
                for (int start = 0; start < n; start += 1023)
                {
                    int count = Mathf.Min(1023, n - start);
                    c.matrices.CopyTo(start, _batch, 0, count);
                    Graphics.DrawMeshInstanced(meshes[c.kind], 0, materials[c.kind], _batch, count, null, ShadowCastingMode.Off, true);
                }
            }
        }
    }
}
