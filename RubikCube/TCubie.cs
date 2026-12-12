using System;
using System.Collections.Generic;
using TGL;

namespace RubikCube
{
    public class TCubie : TShape
    {
        public static TShape Cube;
        public static int MaxScore;
        public TOrbit Orbit;
        public static TDims DimsSizes;
        public int Id;
        int homeIndex;
        public int HomeIndex
        {
            get => homeIndex;
            set
            {
                homeIndex = value;
                var position = DimsSizes.LinToSub(homeIndex);
                Id = DimsSizes.SubToBit(position);
                Position = position;
            }
        }
        public int PositionIndex
        {
            get { return DimsSizes.SubToLin(Position); }
            set { Position = DimsSizes.LinToSub(value); }
        }

        public int GetSliceIndex(int axis) { return (int)Math.Round(Transform.Origin[axis] + TRubikCube.C); }
        public void SetSliceIndex(int axis, int value) { Transform.Origin[axis] = value - TRubikCube.C; }

        public int[] Position
        {
            get
            {
                var position = new int[Transform.Origin.Size];
                for (int axis = 0; axis < position.Length; axis++)
                    position[axis] = GetSliceIndex(axis);
                return position;
            }
            set
            {
                for (int axis = 0; axis < value.Length; axis++)
                    SetSliceIndex(axis, value[axis]);
            }
        }

        // Chirality BIT (0/1) of a position for the cluster key. Two mirror orbits share a distance-magnitude
        // multiset but differ by the determinant of the position's signed permutation (sgn of the sort permutation
        // * product of the centred-coordinate signs); that determinant is a move-invariant (every move is det +1),
        // so it is the only thing separating them. Computed matrix-free in ONE pass and folded to a bit: det<0 -> 1,
        // det>0 -> 0. Returns 0 (do NOT split) when the class is not chiral -- any coord at the centre or any
        // repeated magnitude makes the determinant ill-defined and splitting would wrongly break one true orbit.
        // Takes the still-UNSORTED per-axis magnitudes: position[k] = round(|origin[k]|+C) = C + integer magnitude,
        // so all tests are EXACT integer comparisons -- centre <=> position==C, repeat <=> equal, order <=> order --
        // while the SIGN of each coord still comes from origin (position discarded it via Abs).
        int Chirality(int[] k)
        {
            int det = 1;
            for (int i = 0; i < k.Length; i++)
            {
                if (k[i] == TRubikCube.C) return 0;                // magnitude 0 -> a coord AT the centre -> not chiral
                if (Transform.Origin[i] < 0) det = -det;                  // product of coord signs
                for (int j = i + 1; j < k.Length; j++)
                {
                    if (k[i] == k[j]) return 0;             // a repeated magnitude -> not chiral
                    if (k[i] > k[j]) det = -det;            // sort-permutation inversion
                }
            }
            return det < 0 ? 1 : 0;                                       // the chirality bit
        }

        public int GetOrbitId()
        {
            var k = new int[TAffine.N];
            for (int dim = 0; dim < k.Length; dim++)
                k[dim] = (int)Math.Round(Math.Abs(Transform.Origin[dim]) + TRubikCube.C);
            int chirality = Chirality(k);   // BEFORE the sort: position is still the per-AXIS magnitude
            Array.Sort(k);
            int shellIndex = DimsSizes.SubToBit(k);

            // CHIRALITY BIT. The |coord| multiset alone MERGES two mirror orbits whenever the magnitudes are
            // ALL DISTINCT and nonzero (see Chirality). Keying 2*key + bit never collides across classes (odd
            // vs even) and only ever splits a chiral class; below Size 2N no class is chiral, so the bit is 0
            // and RenumberClusters yields ranks identical to before -- the split activates only at Size >= 2N.
            return shellIndex << 1 | chirality;
        }

        int rotationCount;
        public int RotationCount
        {
            get
            {
                _ = State;
                return rotationCount;
            }
            set => rotationCount = value;
        }
        public static float Scaling;
        public bool IsReversedSeq;
        //public int OrbitId;
        public TVector GivensOrder;

        public TCubie()
        {
            Vertices = Cube.Vertices;
            Faces = Cube.Faces;
            Materials = Cube.Materials;
        }

        public static int GetAngle(double cosA, double sinA)
        {
            if (cosA > 0.5) return 0;
            if (sinA > 0.5) return 1;
            if (cosA < -0.5) return 2;
            if (sinA < -0.5) return 3;
            return 0;
        }
        public static TVector SetAngle(int angle)
        {
            float cosA = 0;
            float sinA = 0;
            switch (angle)
            {
                case 0: cosA = 1; break;
                case 1: sinA = 1; break;
                case 2: cosA = -1; break;
                case 3: sinA = -1; break;
            }
            return new TVector(cosA, sinA);
        }

        // Per-face alpha for an unsolved cubie that read well at N=3 (faceCount 6). The shader gets the
        // final alpha per instance and stays oblivious to the geometry - the layer compensation lives here.
        public static float BaseUnsolvedAlpha = 0.1f;


        // The hypercube mesh has Cube.Materials.Count faces (= P * 2^(N-2): 6 at N=3, 24 at N=4),
        // all stacking in the WBOIT revealage (product of 1-alpha over the layers). A fixed
        // per-face alpha makes high-N cubies pile up to near-opaque. Scale alpha so the NET
        // revealage stays what N=3 had: revealage (1-a)^faceCount constant => a = 1 -
        // (1-BaseUnsolvedAlpha)^(6 / faceCount). Any true layer count L proportional to faceCount
        // cancels, so this holds regardless of L.
        //base.Transparency = 1 - (float)Math.Pow(1 - BaseUnsolvedAlpha, 6.0 / Materials.Count);
        public override float Transparency =>
            IsScrambled ? 1f - (float)Math.Pow(1 - BaseUnsolvedAlpha, 6.0 / Cube.Materials.Count) : 1f;

        private bool ValidState;
        int state;
        public int State
        {
            get
            {
                if (!ValidState)
                {
                    EulerAngles = Transform.GetEulerAngles(null);
                    state = 0;
                    rotationCount = 0;
                    var shift = (EulerAngles.Count - 1) << 1;
                    for (int i = 0; i < EulerAngles.Count; i++)
                    {
                        var angle = GetAngle(EulerAngles[i].X, EulerAngles[i].Y);
                        state |= angle << shift;
                        shift -= 2;
                        if (angle > 0)
                            rotationCount++;
                    }
                    //var RotationCount2 = TAffine.N;
                    //for (int i = 0; i < TAffine.N; i++)
                    //    if (Math.Abs(Transform.M[i, i]) > 0.5)
                    //        RotationCount2--;
                    //RotationCount = RotationCount * TAffine.N + RotationCount2;

                    //state |= RotationCount << 2 * EulerAngles.Count;

                    //var xform = TAffine.CreateScale(new TVector(0.45f, 0.45f, 0.45f, 0.45f));
                    //for (int i = TAffine.Planes.Length - 1; i >= 0; i--)
                    //    xform = TAffine.CreateRotation(i, 90 * (state >> 2 * i & 3)) * xform;
                    //var Error = (xform.M - Transform.M).Norm;
                    //if (Error > 0.01)
                    //    ;                    

                    ValidState = true;
                }
                return state;
            }
            set
            {
                Transform = new TAffine();
                PositionIndex = HomeIndex;
                for (int i = TAffine.Planes.Length - 1; i >= 0; i--)
                {
                    var shift = (TAffine.Planes.Length - 1 - i) << 1;
                    Transform.Rotate(i, 90 * (value >> shift & 3));
                }
                state = value;
                ValidState = true;
            }
        }

        private bool ValidScrambled;
        bool isScrambled;
        public bool IsScrambled
        {
            get
            {
                if (!ValidScrambled)
                {
                    isScrambled = false;
                    for (int i = 0; i < TAffine.N; i++)
                        if (Transform.M[i, i] < 0.5f)
                        {
                            isScrambled = true;
                            break;
                        }
                    ValidScrambled = true;
                }
                return isScrambled;
            }
        }

        public void Rotate(int[] plane, TVector rot)
        {
            Transform.Rotate(plane[0], plane[1], rot.X, rot.Y);
            ValidState = false;
            ValidScrambled = false;
        }

        // Number of axes the cubie's orientation does not leave fixed: axis k is fixed <=> M[k,k] is
        // the positive scale (~+0.45). Cubies are uniformly scaled, so the threshold sits below it.
        public int ActiveAxisCount()
        {
            int m = 0;
            for (int k = 0; k < TAffine.N; k++)
                if (Transform.M[k, k] < 0.5f) m++;
            return m;
        }

        //public double Score
        //{
        //    get { return (double)State / MaxScore; }
        //}

        public TCubie Copy()
        {
            var dest = new TCubie();
            dest.Transform = Transform.Clone();
            dest.Vertices = Vertices;
            dest.Faces = Faces;
            dest.state = state;
            dest.ValidState = ValidState;
            dest.HomeIndex = HomeIndex;
            dest.RotationCount = RotationCount;
            dest.EulerAngles = EulerAngles;
            return dest;
        }

        public static TShape CreateHyperCube()
        {
            void InsertZeroBitAt(ref int value, int axisMask)
            {
                int lowBitsMask = axisMask - 1;
                value = (value & ~lowBitsMask) << 1 | value & lowBitsMask;
            }

            var cube = new TShape();
            var lbn = new TVector(TAffine.N) - 1; lbn *= Scaling;
            var rtf = new TVector(TAffine.N) + 1; rtf *= Scaling;
            for (int i = 0; i < 1 << TAffine.N; i++)
            {
                var p = lbn.Clone();
                for (int dim = 0; dim < TAffine.N; dim++)
                    if ((i & 1 << dim) != 0) p[dim] = rtf[dim];
                cube.Vertices.Add(p);
            }
            var colorCount = TAffine.Planes.Length * (1 << TAffine.N - 2);
            var pal = CreatePalette();
            var colorIdx = 0;
            for (int plane = 0; plane < TAffine.Planes.Length; plane++)
            {
                var axis1 = 1 << TAffine.Planes[plane][0];
                var axis2 = 1 << TAffine.Planes[plane][1];
                for (int i = 0; i < 1 << TAffine.N - 2; i++)
                {
                    var firstIdx = i;
                    InsertZeroBitAt(ref firstIdx, axis1);
                    InsertZeroBitAt(ref firstIdx, axis2);
                    cube.Faces.Add(firstIdx);
                    cube.Faces.Add(firstIdx | axis1);
                    cube.Faces.Add(firstIdx | axis1 | axis2);
                    cube.Faces.Add(firstIdx | axis2);
                    cube.UV.Add(new TVector(0, 0));
                    cube.UV.Add(new TVector(1, 0));
                    cube.UV.Add(new TVector(1, 1));
                    cube.UV.Add(new TVector(0, 1));
                    // A fresh material per face: TMaterial is a reference type, so one shared instance
                    // would give every face of the plane the last colour written (colours "duplicate").
                    var mat = new TMaterial();
                    mat.Diffuse.Color = pal[255 * colorIdx / colorCount];
                    cube.Materials.Add(mat);
                    colorIdx++;
                }
            }
            return cube;
        }

    }
}
