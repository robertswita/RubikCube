using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows.Forms.DataVisualization.Charting;
using TGL;
using System.Linq;

namespace RubikCube
{
    // One orbit of cubies in a SPECIFIC cube instance. Membership is geometry (the orbit is
    // fixed for a given N/SIZE), but Cubies are THIS cube's TCubie objects -- meaningful in the debugger
    // (StartIndex/State/position), not opaque indices. Built per cube: the scratch ctor groups by orbit,
    // the copy ctor mirrors by StartIndex.
    public class TOrbit
    {
        public static int MaxSize = 12;
        public int Index;
        public List<TCubie> Cubies = new List<TCubie>();
        public bool Restricted;

        bool[] activeSlices;
        public bool[] ActiveSlices
        {
            get
            {
                if (activeSlices != null) return activeSlices;
                var pos = Cubies[0].Position;

                // slice'y dotykane przez KTÓRYKOLWIEK kubik aktywnej orbity
                // (permutacje osi + odbicia) aktywnego kubika, więc jego wartości współrzędnych + lustra
                // dają cały zakres slice'ów klastra.
                // Podwójny zapis do tej samej komórki jest bezpieczny (m.in. środek przy nieparzystym SIZE).
                activeSlices = new bool[TRubikCube.Size];
                for (int coord = 0; coord < TAffine.N; coord++)
                {
                    activeSlices[pos[coord]] = true;
                    activeSlices[TRubikCube.Size - 1 - pos[coord]] = true;
                }
                return activeSlices;
            }
        }

        // Geometry: every move that turns a layer TOUCHING the given cubie's cluster (the orbit's coord values +
        // mirrors span the cluster's slices). Parameterized by a cubie so callers pass their own (solver target,
        // shuffle, cluster menus, greedy-diversity) -- the cube itself has no "active cubie".
        List<int> moves;
        public List<int> Moves
        {
            get
            {
                if (moves != null) return moves;
                moves = new List<int>();
                var move = new TMove();
                for (move.Slice = 0; move.Slice < TRubikCube.Size; move.Slice++)
                {
                    if (!ActiveSlices[move.Slice]) continue;
                    for (move.Axis = 0; move.Axis < TAffine.N; move.Axis++)
                        for (move.Plane = 0; move.Plane < TAffine.Planes.Length; move.Plane++)
                        {
                            var plane = TAffine.Planes[move.Plane];
                            if (plane[0] == move.Axis || plane[1] == move.Axis) continue;
                            for (move.Angle = 1; move.Angle < 4; move.Angle++)
                            {
                                //if (Restricted && move.Angle == 2) 
                                //    continue;
                                moves.Add(move.Encode());
                            }
                        }
                }
                return moves;
            }
            set { moves = value; }
        }

        // Packs orbit's cubie orientation (from its Transform) into the shader's uint format: per row
        // r the field is (col << 1) | sign, where col is the single non-zero entry of that
        // row and sign is its sign. Identity row r -> field r << 1, so a solved cubie packs to the identity
        // value and cubieL1 == 0. Axis numbering matches the CPU (row/col = CPU axes), consistent with
        // homeCoord after the axis-order fix.
        public uint[] Pack()
        {
            var packed = new uint[Cubies.Count];
            for (int id = 0; id < Cubies.Count; id++)
                packed[id] = Cubies[id].Transform.OrthoPack();
            return packed;
        }

        // Number of this cluster's cubies not yet solved, counted fresh against the cube's CURRENT state.
        int scrambledCount;
        public int ScrambledCount
        {
            get
            {
                if (scrambledCount < 0)
                {
                    scrambledCount = 0;
                    foreach (var c in Cubies) if (c.IsScrambled) scrambledCount++;
                }
                return scrambledCount;
            }
            set => scrambledCount = value;
        }

        public static int Factorial(int n)
        {
            var result = 1;
            for (int i = 1; i < n; i++)
                result *= i;
            return result;
        }

        public bool Check()
        {
            var cubiePos = Cubies[0].Position;
            var nz = 0;
            var hist = new int[TRubikCube.Size];
            var Nfactorial = 1;
            for (int i = 0; i < cubiePos.Length; i++)
            {
                var mag = Math.Abs(2 * cubiePos[i] - (TRubikCube.Size - 1));
                if (mag != 0) nz++;
                hist[mag]++;
                Nfactorial *= i + 1;
            }
            var mult = 1;
            for (int i = 0; i < hist.Length; i++)
            {
                //if (i != TRubikCube.C && hist[i] > 0) nz++;
                for (int j = 0; j < hist[i]; j++)
                    mult *= j + 1;
            }
            var count = Nfactorial / mult * (1 << nz);
            if (count != Cubies.Count)
                return false;
            return true;
        }

        //public static bool[] CanSwapTwoInsideOut(List<TOrbit> orbitsInsideOut)
        //{
        //    int m = orbitsInsideOut.Count;
        //    var basis = new List<ulong>();

        //    int center = TRubikCube.Size / 2;
        //    bool isOdd = (TRubikCube.Size & 1) == 1;
        //    int axis = 0, u = 1, v = 2;

        //    for (int slice = 0; slice < TRubikCube.Size; slice++)
        //    {
        //        // two bits per orbit: bit 2i = position parity (4-cycles), bit 2i+1 = orientation parity (cubies in the layer, incl. on-axis)
        //        int[] inLayer = new int[m];
        //        int[] moved = new int[m];
        //        for (int i = 0; i < m; i++)
        //            foreach (var c in orbitsInsideOut[i].Cubies)
        //            {
        //                if (c.Position[axis] != slice) continue;
        //                inLayer[i]++;
        //                if (isOdd && c.Position[u] == center && c.Position[v] == center) continue;   // stays in place, still twisted
        //                moved[i]++;
        //            }

        //        ulong vec = 0UL;
        //        for (int i = 0; i < m; i++)
        //        {
        //            if (((moved[i] / 4) & 1) == 1) vec |= 1UL << (2 * i);
        //            if ((inLayer[i] & 1) == 1) vec |= 1UL << (2 * i + 1);
        //        }

        //        foreach (var b in basis)                        // reduce against every earlier vector by its lowest set bit
        //        {
        //            ulong lsb = b & (~b + 1);
        //            if ((vec & lsb) != 0) vec ^= b;
        //        }
        //        if (vec != 0) basis.Add(vec);
        //    }
        //    //bool[] canSwapTwo = new bool[m];

        //    //foreach (var b in basis)
        //    //{
        //    //    int pivot = BitOperations.TrailingZeroCount(b);
        //    //    if ((pivot & 1) != 0) continue;                  // an orientation-bit pivot is not an orbit
        //    //    int i = pivot / 2;
        //    //    ulong o = basis.FirstOrDefault(x => BitOperations.TrailingZeroCount(x) == 2 * i + 1);
        //    //    bool bitSet = ((b >> (2 * i + 1)) & 1UL) != 0UL;
        //    //    canSwapTwo[i] = !bitSet || o != 0UL;
        //    //}
        //    bool[] canSwapTwo = new bool[m];
        //    foreach (var b in basis)
        //    {
        //        int pivot = BitOperations.TrailingZeroCount(b);
        //        if ((pivot & 1) == 0) canSwapTwo[pivot / 2] = true;     // lower bits (all earlier orbits, both parities) are zero by the pivot property; bit 2i+1 is ignored
        //    }
        //    return canSwapTwo;
        //}

        private struct ParityVector
        {
            public ulong[] Pos;
            public ulong[] Ori;

            public ParityVector(int words)
            {
                Pos = new ulong[words];
                Ori = new ulong[words];
            }

            public void XorWith(ParityVector other, int startWord)
            {
                for (int w = startWord; w < Pos.Length; w++)
                {
                    Pos[w] ^= other.Pos[w];
                    Ori[w] ^= other.Ori[w];
                }
            }
        }

        public static bool[] CanSwapTwoInsideOut(List<TOrbit> orbitsInsideOut)
        {
            int m = orbitsInsideOut.Count;
            int words = (m + 63) / 64;

            // Klucz pivota: 2 * orbitIndex (pozycja) lub 2 * orbitIndex + 1 (orientacja).
            // Gwarantuje to kolejność eliminacji: najpierw zerujemy pozycję i orientację orbity 0,
            // potem orbity 1, itd., aż do orbity i.
            var basis = new Dictionary<int, ParityVector>();

            int center = TRubikCube.Size / 2;
            bool isOdd = (TRubikCube.Size & 1) == 1;
            int axis = 0, u = 1, v = 2;

            for (int slice = 0; slice < TRubikCube.Size; slice++)
            {
                int[] inLayer = new int[m];
                int[] moved = new int[m];

                for (int i = 0; i < m; i++)
                {
                    foreach (var c in orbitsInsideOut[i].Cubies)
                    {
                        if (c.Position[axis] != slice) continue;
                        inLayer[i]++;
                        if (isOdd && c.Position[u] == center && c.Position[v] == center) continue;
                        moved[i]++;
                    }
                }

                var vec = new ParityVector(words);
                for (int i = 0; i < m; i++)
                {
                    int w = i >> 6;
                    ulong mask = 1UL << (i & 63);

                    if (((moved[i] / 4) & 1) == 1)
                        vec.Pos[w] |= mask;

                    if ((inLayer[i] & 1) == 1)
                        vec.Ori[w] |= mask;
                }

                int pivot;
                while ((pivot = GetLowestSetBit(vec)) != -1)
                {
                    if (basis.TryGetValue(pivot, out ParityVector b))
                    {
                        vec.XorWith(b, pivot >> 7);
                    }
                    else
                    {
                        basis[pivot] = vec;
                        break;
                    }
                }
            }

            // Dla orbity i wystarczy istnienie wektora bazowego z pivotem na jej pozycji (2 * i),
            // ponieważ oznacza to, że wszystkie wcześniejsze orbity (< i) mają wyzerowaną
            // zarówno pozycję, jak i orientację, a bit orientacji samej orbity i jest dowolny.
            bool[] canSwapTwo = new bool[m];
            for (int i = 0; i < m; i++)
                canSwapTwo[i] = basis.ContainsKey(2 * i);

            return canSwapTwo;
        }

        private static int GetLowestSetBit(ParityVector vec)
        {
            for (int w = 0; w < vec.Pos.Length; w++)
            {
                ulong p = vec.Pos[w];
                ulong o = vec.Ori[w];
                if ((p | o) == 0UL) continue;

                // Przeplatamy bity w obrębie jednego słowa 64-bitowego wyłącznie na potrzeby
                // wyznaczenia najniższego indeksu (2*i dla pozycji przed 2*i+1 dla orientacji).
                int pBit = p != 0UL ? BitOperations.TrailingZeroCount(p) : 64;
                int oBit = o != 0UL ? BitOperations.TrailingZeroCount(o) : 64;

                if (pBit <= oBit)
                    return ((w << 6) + pBit) * 2;
                else
                    return ((w << 6) + oBit) * 2 + 1;
            }
            return -1;
        }


    }
}
