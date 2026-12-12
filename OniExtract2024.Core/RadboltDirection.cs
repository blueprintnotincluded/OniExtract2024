using System;

namespace OniExtract2024
{
    /// <summary>
    /// The direction a radbolt output port points in, as one of the game's EightDirection
    /// names: Up, UpLeft, Left, DownLeft, Down, DownRight, Right, UpRight.
    /// </summary>
    public static class RadboltDirection
    {
        /// <summary>
        /// The direction of a building that passes radbolts straight through (the Radbolt Joint
        /// Plate), from its input cell to its output cell: +x right, +y up. Such a building's
        /// own direction is set when it is placed, from its rotation, so its prefab holds a
        /// value that is not the unrotated one. Null when both ports share a cell.
        /// </summary>
        public static string Through(int inputX, int inputY, int outputX, int outputY)
        {
            int dx = Math.Sign(outputX - inputX);
            int dy = Math.Sign(outputY - inputY);
            if (dx == 0 && dy == 0) return null;
            string vertical = dy > 0 ? "Up" : dy < 0 ? "Down" : "";
            string horizontal = dx > 0 ? "Right" : dx < 0 ? "Left" : "";
            return vertical + horizontal;
        }
    }
}
