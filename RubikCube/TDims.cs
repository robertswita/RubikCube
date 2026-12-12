using System;
using System.Numerics;

namespace TGL;

public class TDims
{
    int[] Sizes;
    int[] Strides;
    int[] BitMasks;
    int[] BitShifts;

    public int Count => Sizes.Length;
    public int LinearSize;
    public int BitSize; // Logic size with padding powers of 2

    public TDims(params int[] dimSizes)
    {
        Sizes = (int[])dimSizes.Clone();
        Strides = new int[Count];
        BitMasks = new int[Count];
        BitShifts = new int[Count];
        int bitShift = 0;
        var size = 1;
        for (int i = 0; i < Count; i++)
        {
            Strides[i] = size;
            size = Strides[i] * Sizes[i];
            int bits = BitOperations.Log2((uint)(2 * Sizes[i] - 1));
            BitMasks[i] = (1 << bits) - 1;
            BitShifts[i] = bitShift;
            bitShift += bits;
        }
        LinearSize = size;
        BitSize = 1 << bitShift;
    }

    public int SubToLin(ReadOnlySpan<int> coords)
    {
        int idx = 0;
        for (int i = 0; i < Count; i++) idx += coords[i] * Strides[i];
        return idx;
    }

    public int[] LinToSub(int idx)
    {
        var c = new int[Count];
        for (int i = Count - 1; i >= 0; i--) { 
            c[i] = idx / Strides[i]; 
            idx %= Strides[i]; 
        }
        return c;
    }

    public int SubToBit(ReadOnlySpan<int> coords)
    {
        int idx = 0;
        for (int i = 0; i < Count; i++) 
            idx |= coords[i] << BitShifts[i];
        return idx;
    }

    public int[] BitToSub(int idx)
    {
        var c = new int[Count];
        for (int i = 0; i < Count; i++)
            c[i] = (idx >> BitShifts[i]) & BitMasks[i];
        return c;
    }

    public int this[int axis] => Sizes[axis];
}
