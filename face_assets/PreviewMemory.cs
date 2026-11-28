using System.IO;

namespace FaceAssets;

internal static class PreviewMemory
{
    public static long Available => Math.Max(0, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes - GC.GetTotalMemory(false));

    public static void Require(long bytes, string operation)
    {
        if (bytes < 0 || bytes > Available / 2)
            throw new InvalidDataException($"{operation}: estimated working memory {bytes:N0} bytes exceeds the available preview budget.");
    }
}
