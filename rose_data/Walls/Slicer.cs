using System.Numerics;

namespace rose_data.Walls
{
    /// <summary>
    /// Cuts blocking triangles at the height the client checks a walking
    /// character's body: CObjCHAR_Collision::GetCollisionStateAvatar shoots
    /// its body ray 1.5 * 75 cm above the feet, along the move. What a steep
    /// triangle (see <see cref="Floors.Steep"/>) leaves at that height above
    /// the floor under it is a wall line on the map; one wholly below or
    /// above it is not walked against there, and a flatter one is stood on.
    /// </summary>
    public static class Slicer
    {
        public const float BodyHeight = 1.5f * 75f;

        /// <summary>
        /// The line where triangle (a, b, c) crosses the body height above
        /// <paramref name="floors"/>, or null. Where there is no floor,
        /// <paramref name="fallback"/> (the placed object's own height) is.
        /// </summary>
        public static (Vector2, Vector2)? Cut(Vector3 a, Vector3 b, Vector3 c, Floors floors, float fallback)
        {
            if (!Floors.Steep(a, b, c)) return null;
            float Over(Vector3 p) => p.Z - ((floors.At(p.X, p.Y) ?? fallback) + BodyHeight);
            var da = Over(a);
            var db = Over(b);
            var dc = Over(c);
            Vector2? first = null, second = null;
            void Edge(Vector3 p, float dp, Vector3 q, float dq)
            {
                if (dp >= 0 == dq >= 0) return;
                var t = dp / (dp - dq);
                var hit = new Vector2(p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t);
                if (first == null) first = hit;
                else second = hit;
            }
            Edge(a, da, b, db);
            Edge(b, db, c, dc);
            Edge(c, dc, a, da);
            if (first is Vector2 f && second is Vector2 s) return (f, s);
            return null;
        }
    }
}
