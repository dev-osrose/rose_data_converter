using System;
using System.Collections.Generic;
using Revise.HIM;

namespace rose_data.Walls
{
    /// <summary>
    /// A zone's terrain height, from its map blocks' heightmaps (.HIM): 65 x
    /// 65 heights 250 cm apart per 16000 cm block, row 0 at the block's north
    /// edge. World x = block X * 16000 + column * 250; world y = (65 - block
    /// Y) * 16000 - row * 250.
    /// </summary>
    public sealed class Ground
    {
        public const float Block = 16000f;
        private const float Grid = 250f;
        private readonly Dictionary<(int, int), HeightmapFile> blocks = new Dictionary<(int, int), HeightmapFile>();

        public void Add(int blockX, int blockY, HeightmapFile heights)
        {
            blocks[(blockX, blockY)] = heights;
        }

        /// <summary>The heightmaps by map block (X, Y as in the file names).</summary>
        public IReadOnlyDictionary<(int, int), HeightmapFile> Blocks => blocks;

        /// <summary>
        /// The terrain height at (x, y), between the four heights around it;
        /// null off the zone's heightmaps.
        /// </summary>
        public float? At(float x, float y)
        {
            var bx = (int)MathF.Floor(x / Block);
            var by = 64 - (int)MathF.Floor(y / Block);
            if (!blocks.TryGetValue((bx, by), out var h)) return null;
            var fx = (x - bx * Block) / Grid;
            var fy = ((65 - by) * Block - y) / Grid;
            var last = Math.Min(h.Width, h.Height) - 2;
            var i = Math.Clamp((int)fx, 0, last);
            var j = Math.Clamp((int)fy, 0, last);
            var tx = Math.Clamp(fx - i, 0f, 1f);
            var ty = Math.Clamp(fy - j, 0f, 1f);
            return h[j, i] * (1 - tx) * (1 - ty) + h[j, i + 1] * tx * (1 - ty) +
                   h[j + 1, i] * (1 - tx) * ty + h[j + 1, i + 1] * tx * ty;
        }
    }
}
