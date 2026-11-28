using System.IO;
using System.Buffers.Binary;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BCnEncoder.Decoder;
using BCnEncoder.Shared;

namespace FaceAssets;

public static class DdsTexture
{
    static readonly Dictionary<string, WeakReference<BitmapSource>> cache = new();
    readonly record struct Layout(int Bits, uint Red, uint Green, uint Blue, uint Alpha, bool Luminance = false);

    public sealed record CubeLevel(int Side, byte[] Rgba);
    public sealed record MipLevel(int Width, int Height, byte[] Bgra);

    public static bool IsCube(string path)
    {
        using var file=File.OpenRead(path);
        Span<byte> h=stackalloc byte[128];file.ReadExactly(h);
        if(BinaryPrimitives.ReadUInt32LittleEndian(h)!=0x20534444)throw new InvalidDataException("Invalid DDS signature.");
        if(BinaryPrimitives.ReadUInt32LittleEndian(h[84..])==0x30315844)
        {
            Span<byte> dx10=stackalloc byte[20];file.ReadExactly(dx10);
            return (BinaryPrimitives.ReadUInt32LittleEndian(dx10[8..])&4)!=0;
        }
        return (BinaryPrimitives.ReadUInt32LittleEndian(h[112..])&0x200)!=0;
    }

    // DDS stores each face's complete mip chain in +X, -X, +Y, -Y, +Z, -Z order.
    public static IReadOnlyList<CubeLevel[]> ReadCube(string path,int deviceLimit,long byteBudget)
    {
        using var file=File.OpenRead(path);
        using var reader=new BinaryReader(file);
        byte[] header=reader.ReadBytes(128);
        uint U(int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(offset,4));
        if(header.Length!=128||U(0)!=0x20534444||U(4)!=124||U(76)!=32)
            throw new InvalidDataException("Invalid DDS header.");
        uint side=U(16), height=U(12), levels=Math.Max(1u,U(28)), fourCc=U(84);
        InvalidDataException Invalid(string reason)=>new($"DDS cube {side}x{height}; mips={levels}; depth={U(24)}; flags=0x{U(8):X}; caps2=0x{U(112):X}; device limit={deviceLimit}: {reason}");
        // dwDepth is reserved in a 2D/cube header when DDSD_DEPTH is absent.
        // Some legacy writers leave nonzero garbage there. Volume caps and a
        // declared nontrivial depth still reject the resource.
        if(side==0||side!=height)throw new InvalidDataException("DDS cube requires square faces: "+Invalid("invalid dimensions").Message);
        if(deviceLimit<=0||side>deviceLimit||(long)side*side>Array.MaxLength/4)
            throw Invalid("face exceeds device or array limit");
        if((U(112)&0x200000)!=0||((U(8)&0x800000)!=0&&U(24)>1))throw Invalid("volume texture is not a cube");
        if(levels>1+BitOperations.Log2(side))throw Invalid("invalid mip count");
        CompressionFormat? format=null;
        int rawBits=0;
        byte[]? dx10=null;
        if(fourCc==0x30315844)
        {
            dx10=reader.ReadBytes(20);
            if(dx10.Length!=20)throw Invalid("truncated DX10 header");
            uint X(int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(dx10.AsSpan(offset,4));
            uint type=X(0), dimension=X(4), flags=X(8), count=X(12);
            if(dimension!=3||(flags&4)==0||count!=1)throw Invalid("not a single 2D cubemap");
            format=type switch {
                71 or 72=>CompressionFormat.Bc1WithAlpha, 74 or 75=>CompressionFormat.Bc2,
                77 or 78=>CompressionFormat.Bc3, 98 or 99=>CompressionFormat.Bc7,
                _=>null
            };
            if(type is 28 or 29 or 87 or 91 or 88 or 93)rawBits=32;
        }
        else
        {
            if((U(112)&0x20FE00)!=0xFE00)throw Invalid("all six cube faces must be declared");
            format=fourCc switch {
                0x31545844=>CompressionFormat.Bc1WithAlpha, 0x33545844=>CompressionFormat.Bc2,
                0x35545844=>CompressionFormat.Bc3,
                _=>null
            };
            if(fourCc==0&&(U(80)&0x40)!=0&&U(88) is 16 or 24 or 32)rawBits=(int)U(88);
        }
        if(format==null&&rawBits==0)throw Invalid("unsupported cube pixel format");
        int blockSize=format==CompressionFormat.Bc1WithAlpha?8:16;
        long packed=0, decoded=0;
        long alignedPacked=0;
        long topPitch=rawBits==0?0:((U(8)&8)!=0?U(20):(long)side*(rawBits/8));
        if(rawBits!=0&&topPitch<(long)side*(rawBits/8))throw Invalid("invalid raw pitch");
        for(int level=0;level<levels;level++)
        {
            uint size=Math.Max(1u,side>>level);
            long blocks=(size+3L)/4;
            if(rawBits==0)packed+=blocks*blocks*blockSize;
            else
            {
                long row=(long)size*(rawBits/8);
                packed+=(level==0?topPitch:row)*size;
                alignedPacked+=(level==0?topPitch:(row+3)&~3L)*size;
            }
            decoded+=(long)size*size*4;
        }
        if(rawBits!=0&&packed*6!=file.Length-file.Position&&alignedPacked*6==file.Length-file.Position)packed=alignedPacked;
        if(packed*6!=file.Length-file.Position||byteBudget<0||decoded>byteBudget/6||decoded>Array.MaxLength)
            throw Invalid("invalid payload or explicit caller limit exceeded");
        if(rawBits!=0)
        {
            // Reuse the validated 2D mask/pitch decoder for each individual
            // face. Only the synthetic header is edited; source file is read-only.
            int prefix=header.Length+(dx10?.Length??0);
            if(packed>Array.MaxLength-prefix)throw Invalid("raw face exceeds array limit");
            var single=new byte[checked(prefix+(int)packed)];
            header.CopyTo(single,0);dx10?.CopyTo(single,header.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(single.AsSpan(8),U(8)&~0x800000u);
            BinaryPrimitives.WriteUInt32LittleEndian(single.AsSpan(24),0);
            BinaryPrimitives.WriteUInt32LittleEndian(single.AsSpan(112),0);
            if(dx10!=null)BinaryPrimitives.WriteUInt32LittleEndian(single.AsSpan(136),0);
            var rawFaces=new CubeLevel[6][];
            for(int face=0;face<6;face++)
            {
                file.ReadExactly(single.AsSpan(prefix));
                using var input=new MemoryStream(single,false);
                var chain=Decode2D(input,true,0,true,deviceLimit,decoded);
                rawFaces[face]=chain.Select(mip=>{
                    // Decode2D returns BGRA; the cube upload expects RGBA.
                    for(int i=0;i<mip.Bgra.Length;i+=4)(mip.Bgra[i],mip.Bgra[i+2])=(mip.Bgra[i+2],mip.Bgra[i]);
                    return new CubeLevel(mip.Width,mip.Bgra);
                }).ToArray();
            }
            return rawFaces;
        }

        var decoder=new BcDecoder();
        decoder.Options.IsParallel=false;
        var faces=new CubeLevel[6][];
        for(int face=0;face<faces.Length;face++)
        {
            var mips=faces[face]=new CubeLevel[levels];
            for(int level=0;level<mips.Length;level++)
            {
                int size=(int)Math.Max(1u,side>>level), blocks=(size+3)/4;
                var data=reader.ReadBytes(checked(blocks*blocks*blockSize));
                var rgba=decoder.DecodeRaw(data,size,size,format!.Value);
                mips[level]=new(size,System.Runtime.InteropServices.MemoryMarshal.AsBytes(rgba.AsSpan()).ToArray());
            }
        }
        return faces;
    }

    public static BitmapSource Load(string path, bool alpha = true, byte threshold = 0)
    {
        var info = new FileInfo(path);
        using var file = File.OpenRead(path);
        string key = Path.GetFullPath(path) + "|" + file.Length + "|" + info.LastWriteTimeUtc.Ticks + "|" + alpha + "|" + threshold;
        lock (cache) if (cache.TryGetValue(key, out var weak) && weak.TryGetTarget(out var cached)) return cached;

        var top = Decode2D(file, alpha, threshold, false, int.MaxValue, long.MaxValue)[0];
        var image = BitmapSource.Create(top.Width, top.Height, 96, 96, PixelFormats.Bgra32, null, top.Bgra, top.Width * 4);
        image.Freeze();
        lock (cache)
        {
            if (cache.Count >= 32) cache.Clear();
            cache[key] = new(image);
        }
        return image;
    }

    // Decode the authored chain without resizing or regenerating any level.
    public static IReadOnlyList<MipLevel> ReadMipChain(string path, int deviceLimit, long byteBudget)
    {
        using var file = File.OpenRead(path);
        return Decode2D(file, true, 0, true, deviceLimit, byteBudget);
    }

    // Exact RGBA8 storage for a generated chain, including 1-by-N textures.
    public static long GeneratedMipBytes(int width,int height)
    {
        if(width<=0||height<=0)throw new ArgumentOutOfRangeException(nameof(width));
        long bytes=0;
        while(true)
        {
            bytes=checked(bytes+(long)width*height*4);
            if(width==1&&height==1)return bytes;
            width=Math.Max(1,width/2);height=Math.Max(1,height/2);
        }
    }

    static List<MipLevel> Decode2D(Stream file, bool alpha, byte threshold, bool fullChain, int deviceLimit, long byteBudget)
    {
        var header = new byte[148];
        file.ReadExactly(header.AsSpan(0, 128));
        uint U(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(offset, 4));
        if (U(0) != 0x20534444 || U(4) != 124 || U(76) != 32)
            throw new InvalidDataException("Invalid DDS signature or header size.");

        uint height = U(12), width = U(16), code = U(84), bits = U(88);
        uint? dxgi = null;
        InvalidDataException Invalid(string reason) =>
            new($"DDS {(dxgi is uint id ? $"DXGI {id}" : code != 0 ? $"FourCC 0x{code:X8}" : $"legacy flags 0x{U(80):X}, {bits} bits")}, {width} × {height}: {reason}");
        if (width == 0 || height == 0 || width > int.MaxValue / 4 || height > int.MaxValue ||
            U(24) > 1 || (U(112) & 0x20FE00) != 0)
            throw Invalid("expected a nonempty 2D texture; cube, array and volume textures are excluded.");
        if (deviceLimit <= 0 || byteBudget < 0 || width > deviceLimit || height > deviceLimit) throw Invalid("texture exceeds the device limit.");
        uint levelCount = fullChain ? Math.Max(1u, U(28)) : 1u;
        if (levelCount > 1 + BitOperations.Log2(Math.Max(width, height))) throw Invalid("invalid mip count.");
        long total = 0;
        for (int level = 0; level < levelCount; level++)
        {
            long size = (long)Math.Max(1u, width >> level) * Math.Max(1u, height >> level) * 4;
            if (size > Array.MaxLength || total > byteBudget - size) throw Invalid("decoded mip chain exceeds the array limit or explicit caller limit.");
            total += size;
        }

        CompressionFormat? compressed = null;
        Layout? layout = null;
        if (code == 0x30315844)
        {
            file.ReadExactly(header.AsSpan(128, 20));
            dxgi = U(128);
            if (U(132) != 3 || U(140) != 1 || (U(136) & 4) != 0)
                throw Invalid("unsupported DX10 resource dimension, cube or array.");
            compressed = dxgi switch
            {
                71 or 72 => CompressionFormat.Bc1WithAlpha, 74 or 75 => CompressionFormat.Bc2,
                77 or 78 => CompressionFormat.Bc3, 80 => CompressionFormat.Bc4,
                83 => CompressionFormat.Bc5, 98 or 99 => CompressionFormat.Bc7, _ => null
            };
            layout = dxgi switch
            {
                28 or 29 => new(32, 0xff, 0xff00, 0xff0000, 0xff000000),
                87 or 91 => new(32, 0xff0000, 0xff00, 0xff, 0xff000000),
                88 or 93 => new(32, 0xff0000, 0xff00, 0xff, 0),
                49 => new(16, 0xff, 0xff00, 0, 0), // R8G8_UNORM
                61 => new(8, 0xff, 0, 0, 0), // R8_UNORM; missing shader components are zero.
                _ => null
            };
        }
        else if (code != 0)
        {
            compressed = code switch
            {
                0x31545844 => CompressionFormat.Bc1WithAlpha, 0x33545844 => CompressionFormat.Bc2,
                0x35545844 => CompressionFormat.Bc3, 0x31495441 or 0x55344342 => CompressionFormat.Bc4,
                0x32495441 or 0x55354342 => CompressionFormat.Bc5, _ => null
            };
        }
        else if ((U(80) & 0x40) != 0 && bits is 16 or 24 or 32)
            layout = new((int)bits, U(92), U(96), U(100), U(104));
        else if ((U(80) & 0x20000) != 0 && bits is 8 or 16)
            layout = new((int)bits, U(92), 0, 0, U(104), true);

        byte Opacity(byte value) => !alpha ? (byte)255 : value < threshold ? (byte)0 : value;
        long topPitch = 0;
        bool dwordRows = false;
        if (layout is Layout rawLayout)
        {
            var raw = rawLayout;
            uint mask = raw.Bits == 32 ? uint.MaxValue : (1u << raw.Bits) - 1;
            uint used = 0;
            foreach (uint channel in new[] { raw.Red, raw.Green, raw.Blue, raw.Alpha })
            {
                if (channel == 0) continue;
                uint normalized = channel >> BitOperations.TrailingZeroCount(channel);
                if ((channel & ~mask) != 0 || (channel & used) != 0 || (normalized & (normalized + 1)) != 0)
                    throw Invalid("invalid or overlapping channel masks.");
                used |= channel;
            }
            if (raw.Red == 0 || (dxgi == null && !raw.Luminance && (raw.Green == 0 || raw.Blue == 0)))
                throw Invalid("missing color channel masks.");
            long row = (long)width * (raw.Bits / 8);
            topPitch = (U(8) & 8) != 0 ? U(20) : row;
            if (topPitch < row) throw Invalid("row pitch is smaller than its pixel data.");
            if (fullChain)
            {
                // Legacy DDS rows may be DWORD aligned. Select a layout only when
                // the complete payload fits; never guess an offset into a mip.
                long Payload(bool aligned)
                {
                    long length = topPitch * height;
                    for (int level = 1; level < levelCount; level++)
                    {
                        long bytes = (long)Math.Max(1u, width >> level) * (raw.Bits / 8);
                        length += (aligned ? (bytes + 3) & ~3L : bytes) * Math.Max(1u, height >> level);
                    }
                    return length;
                }
                long remaining = file.Length - file.Position;
                bool tight = Payload(false) == remaining;
                bool aligned = Payload(true) == remaining;
                if (!tight && !aligned) throw Invalid("invalid or truncated raw mip payload / row padding.");
                dwordRows = !tight && aligned;
            }
        }
        else if (compressed is CompressionFormat blockFormat)
        {
            if (fullChain)
            {
                long packed = 0;
                for (int level = 0; level < levelCount; level++)
                    packed += ((Math.Max(1u, width >> level) + 3L) / 4) * ((Math.Max(1u, height >> level) + 3L) / 4) *
                        (blockFormat is CompressionFormat.Bc1WithAlpha or CompressionFormat.Bc4 ? 8 : 16);
                if (packed != file.Length - file.Position) throw Invalid("invalid or truncated compressed mip payload.");
            }
        }
        else throw Invalid("unsupported pixel format; HDR, signed and unverified legacy formats are excluded.");

        var result = new List<MipLevel>((int)levelCount);
        for (int level = 0; level < levelCount; level++)
        {
            int w = (int)Math.Max(1u, width >> level), h = (int)Math.Max(1u, height >> level);
            long outputSize = (long)w * h * 4;
            byte[] bgra;
            if (layout is Layout raw)
            {
                int size = raw.Bits / 8, rowBytes = checked(w * size);
                long pitch = level == 0 ? topPitch : dwordRows ? (rowBytes + 3L) & ~3L : rowBytes;
                if (pitch * (h - 1L) + rowBytes > file.Length - file.Position)
                    throw Invalid("truncated mip level or row padding.");

                var row = new byte[rowBytes];
                bgra = new byte[(int)outputSize];
                int destination = 0;
                for (int y = 0; y < h; y++)
                {
                    file.ReadExactly(row);
                    if (fullChain || y + 1 < h) file.Position += pitch - rowBytes;
                    for (int x = 0; x < row.Length; x += size)
                    {
                        uint pixel = row[x];
                        if (size >= 2) pixel |= (uint)row[x + 1] << 8;
                        if (size >= 3) pixel |= (uint)row[x + 2] << 16;
                        if (size == 4) pixel |= (uint)row[x + 3] << 24;
                        byte red = Channel(pixel, raw.Red);
                        bgra[destination++] = raw.Luminance ? red : Channel(pixel, raw.Blue);
                        bgra[destination++] = raw.Luminance ? red : Channel(pixel, raw.Green);
                        bgra[destination++] = red;
                        bgra[destination++] = raw.Alpha == 0 ? (byte)255 : Opacity(Channel(pixel, raw.Alpha));
                    }
                }
            }
            else if (compressed is CompressionFormat format)
            {
                long length = ((w + 3L) / 4) * ((h + 3L) / 4) *
                    (format is CompressionFormat.Bc1WithAlpha or CompressionFormat.Bc4 ? 8 : 16);
                if (length > Array.MaxLength || length > file.Length - file.Position)
                    throw Invalid("invalid or truncated compressed mip level.");

                byte[] data = new byte[(int)length];
                file.ReadExactly(data);
                var decoder = new BcDecoder();
                decoder.Options.IsParallel = false;
                var pixels = decoder.DecodeRaw(data, w, h, format);
                bgra = new byte[(int)outputSize];
                for (int i = 0, p = 0; i < pixels.Length; i++)
                {
                    bgra[p++] = pixels[i].b;
                    bgra[p++] = pixels[i].g;
                    bgra[p++] = pixels[i].r;
                    bgra[p++] = Opacity(pixels[i].a);
                }
            }
            else throw Invalid("unsupported pixel format.");
            result.Add(new(w,h,bgra));
        }
        return result;
    }

    static byte Channel(uint pixel, uint mask)
    {
        if (mask == 0) return 0;
        int shift = BitOperations.TrailingZeroCount(mask);
        uint range = mask >> shift;
        uint value = (pixel & mask) >> shift;
        return (byte)((value * 255UL + range / 2) / range);
    }
}
