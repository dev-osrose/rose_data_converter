using System;
using System.Collections.Generic;
using System.Numerics;
using Revise.ZMS;
using Revise.ZSC;

namespace rose_data.Walls
{
    /// <summary>
    /// The triangles, in world centimeters, that a character collides with
    /// on one model placed on the map: the parts of a model list (ZSC) object
    /// with a collision level that is not None. "Height only" parts are only
    /// climbed onto, never stopped at.
    ///
    /// The parts are placed the way the client places them (CObjFIXED,
    /// CFixedPART::LoadVisible): the root part takes the map block's rotation
    /// and scale instead of its own and sits at the block's position plus its
    /// own; a part with a parent is placed relative to it; a part with
    /// neither sits at the block's position plus its own, unrotated by it.
    /// Meshes are in meters, positions in centimeters.
    /// </summary>
    public sealed class PlacedModels
    {
        private readonly ModelListFile list = new ModelListFile();
        private readonly Dictionary<int, ModelFile> meshes = new Dictionary<int, ModelFile>();

        public PlacedModels(string zscPath)
        {
            list.Load(GamePath.Resolve(zscPath));
        }

        /// <summary>
        /// Calls <paramref name="triangle"/> with each colliding triangle of
        /// object <paramref name="id"/> placed at <paramref name="position"/>
        /// (world centimeters) with <paramref name="rotation"/> and
        /// <paramref name="scale"/>, and whether it blocks (see
        /// <see cref="Blocks"/>) or is only stood on. Unknown objects have
        /// none.
        /// </summary>
        public void Triangles(int id, Vector3 position, Quaternion rotation, Vector3 scale,
            Action<Vector3, Vector3, Vector3, bool> triangle)
        {
            if (id < 0 || id >= list.Objects.Count) return;
            var parts = list.Objects[id].Parts;
            var root = Root(parts);
            var world = new Matrix4x4?[parts.Count];
            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];
                if (part.Collision == CollisionType.None) continue;
                var blocks = Blocks(part.Collision);
                var mesh = Mesh(part.Model);
                if (mesh == null) continue;
                var m = World(parts, i, root, position, rotation, scale, world, 0);
                var v = mesh.Vertices;
                foreach (var t in mesh.Indices)
                {
                    if (t.X >= v.Count || t.Y >= v.Count || t.Z >= v.Count) continue;
                    triangle(Vector3.Transform(v[t.X].Position * 100f, m),
                        Vector3.Transform(v[t.Y].Position * 100f, m),
                        Vector3.Transform(v[t.Z].Position * 100f, m), blocks);
                }
            }
        }

        /// <summary>
        /// The client's own rule (CFixedPART): collision level None is not
        /// collided with, and a "height only" part is climbed, not walked
        /// against.
        /// </summary>
        public static bool Blocks(CollisionType level)
        {
            return level != CollisionType.None && (level & CollisionType.HeightOnly) == 0;
        }

        // The last part without a parent of its own (stored as 0, the
        // client's -1), else part 0: CMODEL's m_nRootPART.
        private static int Root(List<ModelListPart> parts)
        {
            var root = -1;
            for (var i = 0; i < parts.Count; i++)
                if (parts[i].Parent == 0) root = i;
            return root < 0 ? 0 : root;
        }

        private static Matrix4x4 World(List<ModelListPart> parts, int i, int root, Vector3 position,
            Quaternion rotation, Vector3 scale, Matrix4x4?[] world, int depth)
        {
            if (world[i] is Matrix4x4 known) return known;
            var part = parts[i];
            var parent = part.Parent - 1;
            Matrix4x4 m;
            if (i == root)
                m = Local(scale, rotation, position + part.Position);
            else if (parent >= 0 && parent < parts.Count && parent != i && depth < parts.Count)
                m = Local(part.Scale, part.Rotation, part.Position) *
                    World(parts, parent, root, position, rotation, scale, world, depth + 1);
            else
                m = Local(part.Scale, part.Rotation, position + part.Position);
            world[i] = m;
            return m;
        }

        // A part without a scale or rotation of its own has none: the
        // client starts from (1, 1, 1) and leaves a zero rotation unused.
        private static Matrix4x4 Local(Vector3 scale, Quaternion rotation, Vector3 translation)
        {
            if (scale == Vector3.Zero) scale = Vector3.One;
            if (rotation == default) rotation = Quaternion.Identity;
            return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) *
                   Matrix4x4.CreateTranslation(translation);
        }

        private ModelFile Mesh(int model)
        {
            if (meshes.TryGetValue(model, out var mesh)) return mesh;
            mesh = null;
            if (model >= 0 && model < list.ModelFiles.Count)
            {
                try
                {
                    mesh = new ModelFile();
                    mesh.Load(GamePath.Resolve(list.ModelFiles[model]));
                }
                catch (Exception e) when (e is System.IO.IOException || e is Revise.Exceptions.FileIdentifierMismatchException)
                {
                    Console.WriteLine($"walls: mesh {list.ModelFiles[model]} not loaded: {e.Message}");
                    mesh = null;
                }
            }
            meshes[model] = mesh;
            return mesh;
        }
    }
}
