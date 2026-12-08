using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Newtonsoft.Json;
using Revise.HIM;
using Revise.IFO;
using Revise.IFO.Blocks;
using Revise.STB;
using Revise.ZON;

namespace rose_data.Walls
{
    /// <summary>
    /// Writes srv_data/walls.json: per zone and map block, the wall lines a
    /// walking character stops at in the client. They are the blocking
    /// triangles (see <see cref="PlacedModels"/>) of the block's objects (IFO
    /// lump 1, LIST_ZONE's object table), buildings (lump 3, its
    /// construction table) and invisible collision boxes (lump 11, object 2
    /// of LIST_DECO_SPECIAL.ZSC), cut at the body height above the floor a
    /// character stands on there (see <see cref="Floors"/> and
    /// <see cref="Slicer"/>).
    ///
    /// A block's lines are kept as Base64 little-endian 16-bit integers, four
    /// per line (x0, y0, x1, y1), in centimeters from the block's south-west
    /// corner (X * 16000, (64 - Y) * 16000). A line belongs to the block its
    /// middle is in.
    ///
    /// Also srv_data/steep.json: per zone and map block, the terrain too steep
    /// to climb (see <see cref="SteepGround"/>), which needs the same floors.
    /// </summary>
    public sealed class WallConverter
    {
        private const int CollisionBox = 2; // OBJECT.h SPECIAL_COLLISION_OBJECT
        private const float Offset = 520000f; // IO_Terrain ReadObjINFO
        private const float Piece = 4000f; // cm: longer lines are cut, to fit 16 bits

        public WallConverter(string root)
        {
            var zones = JsonOutput.LoadTable(root, "LIST_ZONE.STB");
            if (zones == null) return;
            var special = new PlacedModels("3DDATA/SPECIAL/LIST_DECO_SPECIAL.ZSC");
            var output = new List<object>();
            var steepOutput = new List<object>();
            var total = 0;
            var steepTotal = 0;
            for (var i = 0; i < zones.RowCount; i++)
            {
                var row = zones[i];
                if (!row[2].Contains(".zon", StringComparison.OrdinalIgnoreCase)) continue;
                var blocks = Zone(row, special, out var steep, out var steepQuads);
                if (blocks == null) continue;
                if (steep.Count > 0) steepOutput.Add(new { Id = i, Blocks = steep });
                steepTotal += steepQuads;
                var lines = new List<object>();
                foreach (var (key, cut) in blocks)
                {
                    lines.Add(new { X = key.Item1, Y = key.Item2, Walls = Pack(cut) });
                    total += cut.Count;
                }
                output.Add(new { Id = i, Blocks = lines });
            }
            File.WriteAllText("srv_data/walls.json", JsonConvert.SerializeObject(output));
            Console.WriteLine($"walls: {total} wall lines in {output.Count} zones");
            File.WriteAllText("srv_data/steep.json", JsonConvert.SerializeObject(steepOutput));
            Console.WriteLine($"steep: {steepTotal} quads too steep to climb in {steepOutput.Count} zones");
        }

        // Per map block, the wall lines whose middle is in it, and its steep
        // quads; null for a zone that cannot be loaded.
        private static SortedDictionary<(int, int), HashSet<(short, short, short, short)>> Zone(DataRow row,
            PlacedModels special, out List<object> steep, out int steepQuads)
        {
            steep = new List<object>();
            steepQuads = 0;
            var zonePath = GamePath.Resolve(row[2]);
            var directory = Path.GetDirectoryName(zonePath);
            var zone = new ZoneFile();
            try
            {
                zone.Load(zonePath);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
            var objects = Models(row[12]);
            var buildings = Models(row[13]);
            var ground = new Ground();
            var maps = new List<MapDataFile>();
            // As ZoneConverter finds them: "<y>_<x>.ifo" for each used position.
            for (var x = 0; x < zone.Width; x++)
            for (var y = 0; y < zone.Height; y++)
            {
                if (!zone.Positions[x, y].IsUsed) continue;
                var ifo = new MapDataFile();
                try
                {
                    ifo.Load(GamePath.Resolve(directory, y + "_" + x + ".ifo"));
                }
                catch (FileNotFoundException)
                {
                    continue;
                }
                maps.Add(ifo);
                var him = GamePath.Resolve(directory, y + "_" + x + ".him");
                if (!File.Exists(him)) continue;
                var heights = new HeightmapFile();
                heights.Load(him);
                ground.Add(ifo.ZonePosition.X, ifo.ZonePosition.Y, heights);
            }

            // Every colliding surface first, for the floors; then the walls.
            var floors = new Floors(ground);
            Each(maps, objects, buildings, special, (models, id, block, at) =>
                models.Triangles(id, at, block.Rotation, block.Scale, (a, b, c, _) => floors.Add(a, b, c)));
            floors.Settle();
            var keys = new List<(int, int)>(ground.Blocks.Keys);
            keys.Sort();
            foreach (var key in keys)
            {
                if (SteepGround.Pack(key.Item1, key.Item2, ground.Blocks[key], floors) is not var (packed, count)) continue;
                steep.Add(new { X = key.Item1, Y = key.Item2, Steep = packed });
                steepQuads += count;
            }
            var blocks = new SortedDictionary<(int, int), HashSet<(short, short, short, short)>>();
            Each(maps, objects, buildings, special, (models, id, block, at) =>
                Place(models, id, block, at, floors, blocks));
            return blocks;
        }

        private static void Each(List<MapDataFile> maps, PlacedModels objects, PlacedModels buildings,
            PlacedModels special, Action<PlacedModels, int, MapBlock, Vector3> placed)
        {
            void One(PlacedModels models, int id, MapBlock block)
            {
                if (models != null)
                    placed(models, id, block, new Vector3(block.Position.X + Offset, block.Position.Y + Offset, block.Position.Z));
            }
            foreach (var ifo in maps)
            {
                foreach (var o in ifo.Objects) One(objects, o.ObjectID, o);
                foreach (var b in ifo.Buildings) One(buildings, b.ObjectID, b);
                foreach (var c in ifo.CollisionObjects) One(special, CollisionBox, c);
            }
        }

        private static PlacedModels Models(string zsc)
        {
            if (string.IsNullOrWhiteSpace(zsc)) return null;
            try
            {
                return new PlacedModels(zsc);
            }
            catch (FileNotFoundException e)
            {
                Console.WriteLine($"walls: {e.Message}");
                return null;
            }
        }

        private static void Place(PlacedModels models, int id, MapBlock block, Vector3 at,
            Floors floors, SortedDictionary<(int, int), HashSet<(short, short, short, short)>> blocks)
        {
            models.Triangles(id, at, block.Rotation, block.Scale, (a, b, c, blocking) =>
            {
                if (!blocking || Slicer.Cut(a, b, c, floors, at.Z) is not var (p, q)) return;
                // Long lines (cliffs, sea walls) in pieces, each kept by the
                // block its middle is in, so every piece fits in 16 bits.
                var pieces = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(p, q) / Piece));
                for (var k = 0; k < pieces; k++)
                    Add(Vector2.Lerp(p, q, (float)k / pieces), Vector2.Lerp(p, q, (float)(k + 1) / pieces), blocks);
            });
        }

        private static void Add(Vector2 p, Vector2 q,
            SortedDictionary<(int, int), HashSet<(short, short, short, short)>> blocks)
        {
            var middle = (p + q) / 2;
            var key = ((int)MathF.Floor(middle.X / Ground.Block), 64 - (int)MathF.Floor(middle.Y / Ground.Block));
            var x0 = key.Item1 * Ground.Block;
            var y0 = (64 - key.Item2) * Ground.Block;
            var line = (Cm(p.X - x0), Cm(p.Y - y0), Cm(q.X - x0), Cm(q.Y - y0));
            if (line.Item1 == line.Item3 && line.Item2 == line.Item4) return;
            // The same line from either side of a two-sided mesh is one.
            if (line.Item1 > line.Item3 || line.Item1 == line.Item3 && line.Item2 > line.Item4)
                line = (line.Item3, line.Item4, line.Item1, line.Item2);
            if (!blocks.TryGetValue(key, out var set)) blocks[key] = set = new HashSet<(short, short, short, short)>();
            set.Add(line);
        }

        private static short Cm(float v)
        {
            var r = MathF.Round(v);
            if (r < short.MinValue || r > short.MaxValue)
                throw new InvalidDataException($"wall line {v} cm from its block's corner");
            return (short)r;
        }

        private static string Pack(HashSet<(short, short, short, short)> lines)
        {
            var sorted = new List<(short, short, short, short)>(lines);
            sorted.Sort();
            var bytes = new byte[sorted.Count * 8];
            var o = 0;
            foreach (var (a, b, c, d) in sorted)
            {
                foreach (var v in new[] { a, b, c, d })
                {
                    BinaryPrimitives.WriteInt16LittleEndian(new Span<byte>(bytes, o, 2), v);
                    o += 2;
                }
            }
            return Convert.ToBase64String(bytes);
        }
    }
}
