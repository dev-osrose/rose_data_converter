using System;
using System.Collections.Generic;
using Revise.HIM;

namespace rose_data.Walls
{
    /// <summary>
    /// A map block's terrain too steep to climb: the 250 cm quads of its
    /// heightmap whose slope stops a character walking up it in the client.
    /// CMAP::GetNormal takes a quad's slope from its south-west corner to its
    /// east and north neighbors; CObjCHAR_Collision::ApplySliding stops a
    /// step with any uphill share where that slope is 0.3 pi (54 degrees) or
    /// more, and lets it go downhill or on an object above the terrain (see
    /// <see cref="Floors.OnObject"/>), so a quad with any such floor is left
    /// out.
    ///
    /// Kept as Base64 of three bytes per quad: its index (16-bit little-endian,
    /// row * 64 + column, rows from the block's south edge, columns from its
    /// west edge) and its way up (256ths of a turn counterclockwise from east).
    /// </summary>
    public static class SteepGround
    {
        private const int Quads = 64;
        private const float Quad = 250f;
        private static readonly float Limit = MathF.Tan(0.3f * MathF.PI);

        /// <summary>
        /// Block (X, Y)'s steep quads, packed, and how many; null for none.
        /// </summary>
        public static (string, int)? Pack(int blockX, int blockY, HeightmapFile h, Floors floors)
        {
            if (h.Width <= Quads || h.Height <= Quads) return null;
            var x0 = blockX * Ground.Block;
            var y0 = (64 - blockY) * Ground.Block;
            var bytes = new List<byte>();
            for (var row = 0; row < Quads; row++)
            for (var column = 0; column < Quads; column++)
            {
                // The file's rows run from the north edge.
                var corner = h[Quads - row, column];
                var east = (h[Quads - row, column + 1] - corner) / Quad;
                var north = (h[Quads - row - 1, column] - corner) / Quad;
                if (MathF.Sqrt(east * east + north * north) < Limit) continue;
                if (Covered(x0 + column * Quad, y0 + row * Quad, floors)) continue;
                var turn = MathF.Atan2(north, east) / (2 * MathF.PI);
                var up = (byte)((int)MathF.Round(turn * 256) & 0xff);
                var index = row * Quads + column;
                bytes.Add((byte)index);
                bytes.Add((byte)(index >> 8));
                bytes.Add(up);
            }
            if (bytes.Count == 0) return null;
            return (Convert.ToBase64String(bytes.ToArray()), bytes.Count / 3);
        }

        // Whether a floor cell whose middle is in the quad is an object's top.
        private static bool Covered(float x, float y, Floors floors)
        {
            for (var cx = MathF.Floor(x / Floors.Cell); (cx + 0.5f) * Floors.Cell < x + Quad; cx++)
            for (var cy = MathF.Floor(y / Floors.Cell); (cy + 0.5f) * Floors.Cell < y + Quad; cy++)
            {
                var px = (cx + 0.5f) * Floors.Cell;
                var py = (cy + 0.5f) * Floors.Cell;
                if (px >= x && py >= y && floors.OnObject(px, py)) return true;
            }
            return false;
        }
    }
}
