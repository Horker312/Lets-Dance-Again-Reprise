using System.IO;
using System.Text;
using NiflySharp;
using NiflySharp.Blocks;

namespace FaceAssets;

internal static class NifGuard
{
    public static FileStream Open(string path, out uint version)
    {
        var input = File.OpenRead(path);
        try
        {
            version = Validate(input);
            input.Position = 0;
            return input;
        }
        catch
        {
            input.Dispose();
            throw;
        }
    }

    static uint Validate(FileStream input)
    {
        using var reader = new BinaryReader(input, Encoding.ASCII, leaveOpen: true);
        var signature = new StringBuilder();
        for (int i = 0; i < 128; i++)
        {
            byte next = reader.ReadByte();
            if (next == '\n') break;
            signature.Append((char)next);
        }
        if (!signature.ToString().StartsWith("Gamebryo File Format", StringComparison.Ordinal) ||
            reader.ReadUInt32() != 0x14020007 || reader.ReadByte() != 1 || reader.ReadUInt32() != 12)
            throw new InvalidDataException("NIF format unsupported: expected little-endian Skyrim Gamebryo 20.2.0.7 user 12.");

        int blocks = reader.ReadInt32();
        uint version = reader.ReadUInt32();
        if (version is not (83 or 100))
            throw new InvalidDataException($"NIF format unsupported: stream {version}; supported streams: 83, 100.");
        InvalidDataException Invalid(string reason) => new($"NIF structure invalid (stream {version}, declared blocks {blocks}): {reason}");
        long Remaining() => input.Length - input.Position;
        void Need(long count)
        {
            if (count < 0 || count > Remaining()) throw Invalid("table or payload exceeds available file data.");
        }
        void Skip(long count)
        {
            Need(count);
            input.Position += count;
        }

        if (blocks < 1 || (long)blocks * 6 > Remaining()) throw Invalid("block table exceeds available file data.");
        // Account for deserialized block objects, indices, strings and LE conversion scratch space.
        PreviewMemory.Require(input.Length * 6 + (long)blocks * 512, "NIF parser");
        for (int i = 0; i < 3; i++) Skip(reader.ReadByte());
        int typeCount = reader.ReadUInt16();
        if (typeCount == 0) throw Invalid("missing type table.");
        Need(typeCount * 5L + blocks * 6L);
        var types = new string[typeCount];
        for (int i = 0; i < types.Length; i++)
        {
            int size = reader.ReadInt32();
            // Registered NIF class names are identifiers, not arbitrary strings.
            if (size is < 1 or > 128) throw Invalid("invalid block type name.");
            Need(size);
            types[i] = Encoding.ASCII.GetString(reader.ReadBytes(size));
        }
        Need(blocks * 6L + 16);
        var table = new ushort[blocks];
        for (int i = 0; i < blocks; i++)
        {
            table[i] = reader.ReadUInt16();
            if (table[i] >= types.Length) throw Invalid("block type index is out of range.");
        }
        var sizes = new int[blocks];
        long total = 0;
        for (int i = 0; i < blocks; i++)
        {
            int size = reader.ReadInt32();
            if (size < 0) throw Invalid("negative block size.");
            total += sizes[i] = size;
        }
        uint strings = reader.ReadUInt32();
        uint maxStringLength = reader.ReadUInt32();
        Need(strings * 4L + total + 8);
        for (uint i = 0; i < strings; i++)
        {
            uint size = reader.ReadUInt32();
            if (size > maxStringLength || size > int.MaxValue) throw Invalid("invalid string size.");
            Skip(size);
        }
        Need(4);
        uint groups = reader.ReadUInt32();
        Skip(groups * 4L);
        Need(total + 4);
        for (int i = 0; i < blocks; i++)
        {
            long end = input.Position + sizes[i];
            void InBlock(long bytes)
            {
                if (bytes < 0 || bytes > end - input.Position) throw Invalid($"truncated {types[table[i]]} block.");
            }
            switch (types[table[i]])
            {
                case "NiSkinData":
                    // NiTransform (13 floats), then the bone count and Has Vertex Weights byte.
                    if (sizes[i] < 57) throw Invalid("truncated NiSkinData.");
                    Skip(52);
                    if (reader.ReadUInt32() > (sizes[i] - 57L) / 70)
                        throw Invalid("NiSkinData bone count exceeds its block size.");
                    break;
                case "BSShaderTextureSet":
                    InBlock(4);
                    uint slots = reader.ReadUInt32();
                    InBlock(slots * 4L);
                    for (uint slot = 0; slot < slots; slot++)
                    {
                        InBlock(4);
                        uint length = reader.ReadUInt32();
                        InBlock(length);
                        Skip(length);
                    }
                    break;
                case "NiBinaryExtraData":
                    InBlock(8);
                    Skip(4); // NiExtraData name index.
                    InBlock(reader.ReadUInt32());
                    break;
            }
            input.Position = end;
        }
        uint roots = reader.ReadUInt32();
        Need(roots * 4L);
        for (uint i = 0; i < roots; i++)
        {
            int index = reader.ReadInt32();
            if (index < -1 || index >= blocks) throw Invalid("root index is out of range.");
        }
        return version;
    }

    public static NifFile Read(Stream input, uint version)
    {
        var file = new NifFile();
        if (file.Load(input) != 0 || !file.Valid || file.HasUnknownBlocks)
            throw new InvalidDataException($"NIF stream {version}: unsupported or damaged blocks.");
        return file;
    }

    public static Dictionary<NiAVObject, NiNode> Parents(NifFile file)
    {
        var parents = new Dictionary<NiAVObject, NiNode>(ReferenceEqualityComparer.Instance);
        foreach (var parent in file.Blocks.OfType<NiNode>())
        foreach (int index in parent.Children.Indices)
        {
            if (index == -1) continue;
            if (index < 0 || index >= file.Blocks.Count || file.Blocks[index] is not NiAVObject child)
                throw new InvalidDataException("NIF child index or block type is invalid.");
            if (!parents.TryAdd(child, parent))
                throw new InvalidDataException($"NIF node has duplicate or multiple parents: {child.Name.String}.");
        }
        var visited = new Dictionary<NiAVObject, bool>(ReferenceEqualityComparer.Instance);
        var pending = new List<NiAVObject>();
        foreach (var node in parents.Keys)
        {
            NiAVObject? current = node;
            while (current != null && visited.TryAdd(current, false))
            {
                pending.Add(current);
                current = parents.GetValueOrDefault(current);
            }
            if (current != null && !visited[current])
                throw new InvalidDataException("NIF node hierarchy contains a cycle.");
            foreach (var complete in pending) visited[complete] = true;
            pending.Clear();
        }
        return parents;
    }
}
