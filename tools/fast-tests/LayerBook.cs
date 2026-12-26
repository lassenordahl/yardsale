using System;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Threading;
using Ski.Sim.Mountain;

/// <summary>
/// What the mountain's height function answered before, kept in a file all the test processes share. It is a pure function
/// that takes a third of a millisecond, and most of every ride test was spent in it asking what the last run asked.
/// tools/fast-tests.py names the file after the source it was worked out by, so a change to the terrain starts a new one; the
/// terrain's own goldens never read it (<see cref="Winter.Fresh"/>). A slot is its key, its answer and a check over both:
/// one half written by another process does not check, and is worked out again.
/// </summary>
sealed unsafe class LayerBook : ILayerBook
{
    const int Bits = 22, Words = 6, Tries = 8;
    readonly long* at;

    LayerBook(string path)
    {
        const long bytes = (1L << Bits) * Words * 8;
        var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite);
        if (stream.Length < bytes) stream.SetLength(bytes);
        var view = MemoryMappedFile.CreateFromFile(stream, null, bytes, MemoryMappedFileAccess.ReadWrite, HandleInheritability.None, false)
            .CreateViewAccessor(0, bytes);
        byte* p = null;
        view.SafeMemoryMappedViewHandle.AcquirePointer(ref p);
        at = (long*)p;
    }

    public static void Open()
    {
        var path = Environment.GetEnvironmentVariable("SKI_LAYER_BOOK");
        if (!string.IsNullOrEmpty(path)) Winter.Book = new LayerBook(path);
    }

    static ulong Mix(ulong h, long v)
    {
        h = (h ^ (ulong)v) * 0x9E3779B97F4A7C15UL;
        return h ^ (h >> 29);
    }

    static long Check(ulong key, long a, long b, long c) => (long)(Mix(Mix(Mix(key, a), b), c) | 1);

    static ulong Key(double land, double x, double z) =>
        Mix(Mix(Mix(17, BitConverter.DoubleToInt64Bits(land)), BitConverter.DoubleToInt64Bits(x)), BitConverter.DoubleToInt64Bits(z));

    public bool Read(double land, double x, double z, out Layers layers)
    {
        var key = Key(land, x, z);
        for (var k = 0; k < Tries; k++)
        {
            var slot = at + (((long)(key >> (64 - Bits)) + k) & ((1L << Bits) - 1)) * Words;
            var check = Volatile.Read(ref slot[5]);
            if (check == 0) break;
            if (slot[0] != BitConverter.DoubleToInt64Bits(x) || slot[1] != BitConverter.DoubleToInt64Bits(z)) continue;
            long a = slot[2], b = slot[3], c = slot[4];
            if (check != Check(key, a, b, c)) continue;
            layers = new Layers(BitConverter.Int64BitsToDouble(a), BitConverter.Int64BitsToDouble(b), BitConverter.Int64BitsToDouble(c));
            return true;
        }
        layers = default;
        return false;
    }

    public void Write(double land, double x, double z, in Layers layers)
    {
        var key = Key(land, x, z);
        for (var k = 0; k < Tries; k++)
        {
            var slot = at + (((long)(key >> (64 - Bits)) + k) & ((1L << Bits) - 1)) * Words;
            if (Volatile.Read(ref slot[5]) != 0) continue;
            long a = BitConverter.DoubleToInt64Bits(layers.Bed), b = BitConverter.DoubleToInt64Bits(layers.Depth), c = BitConverter.DoubleToInt64Bits(layers.Tone);
            slot[0] = BitConverter.DoubleToInt64Bits(x); slot[1] = BitConverter.DoubleToInt64Bits(z);
            slot[2] = a; slot[3] = b; slot[4] = c;
            Volatile.Write(ref slot[5], Check(key, a, b, c));
            return;
        }
    }
}
