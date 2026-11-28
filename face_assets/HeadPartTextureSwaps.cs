using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace FaceAssets;

internal static class HeadPartTextureSwaps
{
    internal readonly record struct Entry(string Name, uint Texture, int Index);

    // TES5 MODS (xEdit wbAlternateTexture and Mutagen Skyrim Model.xml):
    // count, then length-prefixed shape name, file-local TXST FormID and signed shape index.
    internal static Entry[] Read(ReadOnlySpan<byte> data)
    {
        int count=TakeInt(ref data);
        if(count<0||count>data.Length/12)throw new InvalidDataException("Invalid MODS texture count.");
        var entries=new Entry[count];
        for(int i=0;i<count;i++)
        {
            int size=TakeInt(ref data);
            if(size<=0||size>data.Length-8)throw new InvalidDataException("Invalid MODS shape name length.");
            string name=Encoding.UTF8.GetString(data[..size]).TrimEnd('\0');
            data=data[size..];
            entries[i]=new(name,unchecked((uint)TakeInt(ref data)),TakeInt(ref data));
        }
        if(!data.IsEmpty)throw new InvalidDataException("Unexpected data at the end of MODS.");
        return entries;
    }

    static int TakeInt(ref ReadOnlySpan<byte> data)
    {
        if(data.Length<4)throw new InvalidDataException("Truncated MODS texture data.");
        int value=BinaryPrimitives.ReadInt32LittleEndian(data);
        data=data[4..];
        return value;
    }
}
