// GridConfig.cs
// Defines the size of the grid. Kept tiny on purpose.
namespace BabaRGS.Core.State
{
    public readonly struct GridConfig
    {
        public readonly int Width;
        public readonly int Height;

        public GridConfig(int width, int height)
        {
            Width = width;
            Height = height;
        }

        // Bounds check used by movement + level loading.
        public bool InBounds(CellCoord c)
        {
            return c.X >= 0 && c.X < Width && c.Y >= 0 && c.Y < Height;
        }
    }
}
