using System;
using System.Collections.Generic;
using System.Numerics;

namespace rose_data.Walls
{
    /// <summary>
    /// The height a walking character stands at, per 100 cm cell of a zone:
    /// the terrain, or the top of an object it has climbed onto. The client
    /// (CObjCHAR_Collision::UpdateFootHeight_Avatar) puts the feet on the
    /// highest surface of any colliding object found by a ray from 135 cm
    /// above them, and stops only at surfaces steeper than 0.3 pi
    /// (ApplySliding) or ones its body checks hit. So a flat-enough surface
    /// (a plaza, a stair step, a rock's top, a bridge) is a floor where it
    /// can be reached from a neighboring cell's floor in a rise below the
    /// body height; a roof behind a wall is not.
    /// </summary>
    public sealed class Floors
    {
        public const float Cell = 100f;
        private const float FootRadius = 15f; // CObjCHAR_Collision AVATAR_FOOT_RADIUS
        private const float Steepest = 0.5878f; // cos(0.3 pi): the normal's z share on the steepest floor
        private readonly Ground ground;
        private readonly Dictionary<(int, int), List<float>> surfaces = new Dictionary<(int, int), List<float>>();
        private readonly Dictionary<(int, int), float> raised = new Dictionary<(int, int), float>();

        public Floors(Ground ground)
        {
            this.ground = ground;
        }

        /// <summary>Whether a triangle is too steep to stand on: a wall.</summary>
        public static bool Steep(Vector3 a, Vector3 b, Vector3 c)
        {
            var n = Vector3.Cross(b - a, c - a);
            var length = n.Length();
            return length > 0 && MathF.Abs(n.Z) / length < Steepest;
        }

        /// <summary>
        /// Notes a colliding triangle as a possible floor (if it is not
        /// steep) at the cells whose middles it covers.
        /// </summary>
        public void Add(Vector3 a, Vector3 b, Vector3 c)
        {
            if (Steep(a, b, c)) return;
            var d = (b.X - a.X) * (c.Y - a.Y) - (c.X - a.X) * (b.Y - a.Y);
            if (MathF.Abs(d) < 1e-3f) return;
            var x0 = (int)MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X)) / Cell);
            var x1 = (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) / Cell);
            var y0 = (int)MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) / Cell);
            var y1 = (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) / Cell);
            for (var x = x0; x <= x1; x++)
            for (var y = y0; y <= y1; y++)
            {
                var px = (x + 0.5f) * Cell;
                var py = (y + 0.5f) * Cell;
                var u = ((b.X - px) * (c.Y - py) - (c.X - px) * (b.Y - py)) / d;
                var v = ((c.X - px) * (a.Y - py) - (a.X - px) * (c.Y - py)) / d;
                var w = 1 - u - v;
                if (u < 0 || v < 0 || w < 0) continue;
                if (!surfaces.TryGetValue((x, y), out var list)) surfaces[(x, y)] = list = new List<float>();
                list.Add(u * a.Z + v * b.Z + w * c.Z);
            }
        }

        /// <summary>
        /// Raises each cell to the highest surface in it that can be stepped
        /// onto from its own floor or a neighbor's, until nothing changes.
        /// </summary>
        public void Settle()
        {
            var queue = new Queue<(int, int)>(surfaces.Keys);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                var (x, y) = cell;
                var reach = At(cell);
                foreach (var n in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    reach = MathF.Max(reach, At(n));
                reach += Slicer.BodyHeight;
                var best = At(cell);
                foreach (var z in surfaces[cell])
                    if (z > best && z < reach) best = z;
                if (best <= At(cell)) continue;
                raised[cell] = best;
                foreach (var n in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    if (surfaces.ContainsKey(n)) queue.Enqueue(n);
            }
        }

        /// <summary>The floor at (x, y); null where there is no terrain or object top.</summary>
        public float? At(float x, float y)
        {
            var cell = ((int)MathF.Floor(x / Cell), (int)MathF.Floor(y / Cell));
            if (raised.TryGetValue(cell, out var z)) return z;
            return ground.At(x, y);
        }

        /// <summary>
        /// Whether the floor at (x, y) is an object's top, more than the feet's
        /// radius above the terrain: the client checks no slope there
        /// (CObjCHAR_Collision::ApplySliding).
        /// </summary>
        public bool OnObject(float x, float y)
        {
            var cell = ((int)MathF.Floor(x / Cell), (int)MathF.Floor(y / Cell));
            return raised.TryGetValue(cell, out var z) && ground.At(x, y) is float terrain && z > terrain + FootRadius;
        }

        private float At((int, int) cell)
        {
            if (raised.TryGetValue(cell, out var z)) return z;
            return ground.At((cell.Item1 + 0.5f) * Cell, (cell.Item2 + 0.5f) * Cell) ?? float.MinValue / 2;
        }
    }
}
