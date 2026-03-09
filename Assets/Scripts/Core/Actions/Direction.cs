// Direction.cs
// The 4 primitive movement directions.
// Kept separate from CellCoord so Core/State doesn't depend on Core/Actions.

namespace BabaRGS.Core.Actions
{
    public enum Direction
    {
        Up,
        Down,
        Left,
        Right
    }
}
