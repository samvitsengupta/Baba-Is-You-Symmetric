// GridRenderer.cs
// Optional visual helper that draws a simple grid in the Scene view using Gizmos.
//
// This is purely for debugging / spatial clarity.
// It does NOT affect gameplay state.
//
// You can delete/disable this without breaking the solver.

using UnityEngine;

namespace BabaRGS.UnityView.Rendering
{
    public sealed class GridRenderer : MonoBehaviour
    {
        [Header("Grid size")]
        [SerializeField] private int width = 8;
        [SerializeField] private int height = 6;

        [Header("Cell size in world units")]
        [SerializeField] private float cellSize = 1f;

        [Header("Grid origin in world space (cell 0,0 corner)")]
        [SerializeField] private Vector3 origin = Vector3.zero;

        [Header("Draw")]
        [SerializeField] private bool drawInGame = true;

        private void OnDrawGizmos()
        {
            if (!drawInGame && Application.isPlaying) return;

            // Draw cell outlines.
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var center = origin + new Vector3((x + 0.5f) * cellSize, (y + 0.5f) * cellSize, 0f);
                    Gizmos.DrawWireCube(center, new Vector3(cellSize, cellSize, 0f));
                }
            }
        }

        // Utility used by other scripts: convert grid cell to world position (center of cell).
        public Vector3 CellToWorldCenter(int x, int y)
        {
            return origin + new Vector3((x + 0.5f) * cellSize, (y + 0.5f) * cellSize, 0f);
        }

        public float CellSize => cellSize;
        public Vector3 Origin => origin;

        // Keep these in sync with your level loader settings (or set them from a bootstrapper later).
        public int Width { get => width; set => width = value; }
        public int Height { get => height; set => height = value; }
    }
}
