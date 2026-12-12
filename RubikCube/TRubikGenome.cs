using GA;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using TGL;

namespace RubikCube
{
    public class TRubikGenome : TChromosome
    {
        public int StartIndex;
        public int StartPos;
        public int StopPos;
        public int BestMovesCount;
        //public uint Structure;                  // packed coherence piece histogram; 0 = not decomposed
        //public uint Ladder;                     // integer structure value the coherence accept compares -- computed on the GPU (see Setup: Ladder)
        //public uint SeedLen;
        //public static TRubikCube RubikCube;
        public static List<List<int>> RevSeqs;
        public static int HighScore;

        public void ReadBuffer(int[] buffer)
        {
            Fitness = BitConverter.UInt32BitsToSingle((uint)buffer[0]);
            BestMovesCount = (int)buffer[1];
            for (int i = 0; i < BestMovesCount; i++)
                Genes[i] = buffer[i + 2];
            //Structure = (uint)buffer[GenesLength + 2];   // appended after Moves[] - see struct Specimen
            ////Ladder = BitConverter.Int32BitsToSingle(buffer[GenesLength + 3]);      // and the ladder value after it
            //Ladder = (uint)buffer[GenesLength + 3];      // and the ladder value after it
            //SeedLen = (uint)buffer[GenesLength + 4];
        }

        // Decodes the packed coherence histogram into a readable label, biggest pieces first: "4+2", "2+1+1".
        // 5 bits per bucket; bucket b holds the count of pieces of size 2^(n-1-b). 0 = not decomposed.
        public static string DescribeStructure(uint packed, uint levelSizes)
        {
            if (packed == 0) return "-";
            var parts = new List<string>();
            var shift = 0;
            //var sizeShift = (TAffine.N - 1) * (TAffine.N - 2) / 2;
            for (int b = 1; b < TAffine.N; b++)
            {
                //int count = (int)((packed >> (5 * b)) & 31u);
                int count = (int)((packed >> shift) & (1 << b) - 1);
                int size = 1 << (TAffine.N - b);
                //int sizeBits = TAffine.N - 1 - b;
                //int size = (int)((levelSizes >> sizeShift) & (1 << sizeBits) - 1) + 1;
                shift += b;
                //sizeShift -= sizeBits;
                for (int i = 0; i < count; i++) parts.Add(size.ToString());
            }
            return parts.Count == 0 ? "-" : string.Join("+", parts);
        }

        public static string DescribeStructure2(uint packed, int n)
        {
            if (packed == 0) return "-"; 
            var parts = new List<string>(); 
            int offset = 0; 
            for (int b = 1; b <= n; b++) // omit singletons
            { 
                int width = b;                     // bits needed for bucket b
                uint mask = ((1u << width) - 1u); 
                int count = (int)((packed >> offset) & mask); 
                int size = 1 << (n - b);          // same ordering as original
                for (int i = 0; i < count; i++) parts.Add(size.ToString()); 
                offset += width; 
            } return parts.Count == 0 ? "-" : string.Join("+", parts); }

                // Size of the LARGEST coherent block in a packed histogram; 0 when there is none (residual above the
                // gateway, so the evaluator never decomposed it). Buckets run biggest-first, so the first non-empty
                // one is the answer. Drives the WALKING FLOOR - see the FLOOR comment in EvaluateMicro.
                public static int LargestPiece(uint packed, int n)
        {
            for (int b = 0; b < n; b++)
                if (((packed >> (5 * b)) & 31u) != 0u)
                    return 1 << (n - 1 - b);
            return 0;
        }

        // ACCEPT metric for the COHERENCE phase = the integer ladder value, now computed on the GPU and read from
        // Specimen.Ladder (TRubikGenome.Ladder / Gpu.LastScoreLadder). Kept there as the SINGLE source of truth so a
        // metric change in EvaluateMicro needs no matching C# edit. (Was LadderValue(packed, n) re-deriving P2 + n*S.)

        //public TRubikGenome(): base()
        //{
        //    Correct();
        //    //var geneIdx = Rnd.Next(Genes.Length - 3);
        //    //Commute(geneIdx);
        //    //Mutate();
        //}

        public override TChromosome Clone()
        {
            var clone = (TRubikGenome)base.Clone();
            clone.BestMovesCount = BestMovesCount;
            return clone;
        }
        // DEAD CPU-GA path (no TGA<TRubikGenome> is ever instantiated -- the solve runs entirely on the GPU via
        // Gpu.ExecuteGA). These methods read the SEARCH target (ClusterMoves / GetSolveSeq / GetOrder / the cube's
        // Evaluate + ActiveCluster) which moved to TRubikSolver, so they are #if false'd rather than deleted --
        // kept as reference while the seed path is under review. Revive by threading a TRubikSolver in.
#if false
        public override void MutateGene(int idx)
        {
            Genes[idx] = RubikCube.ClusterMoves[Rnd.Next(RubikCube.ClusterMoves.Count)];
            //if (idx == GenesLength - 1)
            //{
            //    //Check();
            //    //Mutate();
            //}
        }
#endif

        public void Conjugate()
        {
            //Check();
            //var geneIdx = Rnd.Next(Genes.Length / 2);
            //for (int i = 1; i <= geneIdx; i++)
            //{
            //    var move = TMove.Decode((int)Genes[geneIdx - i]);
            //    move.Angle = 2 - move.Angle;
            //    Genes[geneIdx + i] = move.Encode();
            //}
            //var lastMove = TMove.Decode((int)Genes[geneIdx]);
            //lastMove.Angle = 2 - lastMove.Angle;
            //Genes[2 * geneIdx + 1] = lastMove.Encode();


            //var geneIdx = Rnd.Next(Genes.Length - 4);
            //for (int i = 0; i < 2; i++)
            //{
            //    var move = TMove.Decode((int)Genes[geneIdx + i]);
            //    move.Angle = 2 - move.Angle;
            //    Genes[geneIdx + 4 - i] = move.Encode();
            //}

            //var startPos = Rnd.Next((Genes.Length - TAffine.N + 1) / 2);
            var startPos = Rnd.Next(Genes.Length / 2);
            var stopPos = startPos + 1 + TChromosome.Rnd.Next(TAffine.N - 1);// TChromosome.Rnd.Next(Genes.Length / 2 - startPos);// 1;// TAffine.N - 1;
            if (stopPos > Genes.Length / 2) stopPos = Genes.Length / 2;

            //var hist = new int[TMove.SizeMatrix.Data.Length / 3];
            //for (int idx = startPos; idx < stopPos; idx++)
            //{
            //    var code = (int)Genes[idx];
            //    hist[code / 3] += code % 3 + 1;
            //}

            ////var middleGene = (int)Genes[startPos];
            ////var middleMovesCount = 0;
            ////var doubleAngle = middleGene % 3 == 1;
            //var pos = stopPos;
            //for (int i = startPos - 1; i >= 0; i--)
            //{
            //    var gene = (int)Genes[i];
            //    //if (!doubleAngle || Math.Abs(gene - middleGene) > 1)
            //    //{
            //    //    gene = TMove.GetRevCode(gene);
            //    //    middleMovesCount++;
            //    //}
            //    if ((hist[gene / 3] & 3) != 2)
            //        gene = TMove.GetRevCode(gene);
            //    Genes[pos++] = gene;
            //}
            ////if (doubleAngle && (middleMovesCount & 1) == 0)
            ////Genes[pos++] = middleGene;
            var pos = stopPos;
            for (int i = stopPos - 1; i >= startPos; i--)
                Genes[pos++] = TMove.GetRevCode((int)Genes[i]);
            //MoveCount = pos;
            //Macromize();
        }

        public static string GetMoveCodeNames(ReadOnlySpan<float> genes)
        {
            var sb = new System.Text.StringBuilder(genes.Length * 2);
            var lastCodeName = 'A';
            var baseNames = new Dictionary<int, char>();

            foreach (var geneF in genes)
            {
                int gene = (int)geneF;
                int angle = gene & 3;

                // Wyciągamy samą "ścianę" (Slice, Axis, Plane) zerując 2 najmłodsze bity kąta
                int baseFace = gene & ~3;

                if (!baseNames.TryGetValue(baseFace, out char letter))
                {
                    letter = lastCodeName++;
                    baseNames.Add(baseFace, letter);
                }

                // Formatujemy wynik w zależności od kąta (1 = +90°, 2 = 180°, 3 = -90°)
                if (angle == 1)
                {
                    sb.Append(letter); // np. 'A'
                }
                else if (angle == 3)
                {
                    sb.Append(char.ToLower(letter)); // np. 'a' (odpowiednik TMove.GetRevCode)
                }
                else if (angle == 2)
                {
                    sb.Append(letter).Append('2'); // np. 'A2'
                }
            }

            return sb.ToString();
        }


        public void Commute(int geneIdx)
        {
            //Check();
            //var geneIdx = Rnd.Next(Genes.Length - 3);
            //for (int i = 0; i < 2; i++)
            //{
            //    var move = TMove.Decode((int)Genes[geneIdx + i]);
            //    move.Angle = 2 - move.Angle;
            //    Genes[geneIdx + 2 + i] = move.Encode();
            //}
            for (int i = 0; i <= geneIdx; i++)
            {
                var move = TMove.Decode((int)Genes[i]);
                move.Angle = 2 - move.Angle;
                Genes[geneIdx + 1 + i] = move.Encode();
            }
        }

        public override void MutateAux()
        {
            var geneIdx = Rnd.Next(Genes.Length / 2);
            MutateGene(geneIdx);
            BestMovesCount = Genes.Length / 2;
            //Macromize();
            //Conjugate();
        }

        public static void NextGeneration()
        {
            //if (!TRubikCube.IsEulerOrderReversed)
            //    TRubikCube.EulerOrder = RubikCube.GetOrder();
            //TRubikCube.IsEulerOrderReversed = !TRubikCube.IsEulerOrderReversed;
        }
        //public void Conjugate2()
        //{
        //    var startPos = Rnd.Next(Genes.Length / 2);
        //    var stopPos = startPos + 1;
        //    if (stopPos > Genes.Length / 2) stopPos = Genes.Length / 2;
        //    var bestFitness = float.MaxValue;
        //    var bestMove = (int)Genes[startPos];
        //    for (int idx = 0; idx < FreeMoves.Count; idx++)
        //    {
        //        //var move = TMove.Decode(FreeMoves[idx]);
        //        Genes[startPos] = FreeMoves[idx];
        //        var hist = new int[TMove.SizeMatrix.Data.Length / 3];
        //        for (int i = startPos; i < stopPos; i++)
        //        {
        //            var code = (int)Genes[i];
        //            hist[code / 3] += code % 3 + 1;
        //        }

        //        //var middleGene = (int)Genes[startPos];
        //        //var middleMovesCount = 0;
        //        //var doubleAngle = middleGene % 3 == 1;
        //        var pos = stopPos;
        //        for (int i = startPos - 1; i >= 0; i--)
        //        {
        //            var gene = (int)Genes[i];
        //            //if (!doubleAngle || Math.Abs(gene - middleGene) > 1)
        //            //{
        //            //    gene = TMove.GetRevCode(gene);
        //            //    middleMovesCount++;
        //            //}
        //            if ((hist[gene / 3] & 3) != 2)
        //                gene = TMove.GetRevCode(gene);
        //            Genes[pos++] = gene;
        //        }
        //        //if (doubleAngle && (middleMovesCount & 1) == 0)
        //        //Genes[pos++] = middleGene;
        //        for (int i = stopPos - 1; i >= startPos; i--)
        //            Genes[pos++] = TMove.GetRevCode((int)Genes[i]);
        //        var fitness = Evaluate();
        //        if (fitness < bestFitness)
        //        {
        //            bestFitness = fitness;
        //            bestMove = FreeMoves[idx];
        //        }
        //    }
        //    Genes[startPos] = bestMove;
        //    Genes[startPos + stopPos] = TMove.GetRevCode(bestMove);
        //}
        public override void Mutate()
        {
            //var geneIdx = Rnd.Next(Genes.Length / 2);
            //MutateGene(geneIdx);
            //MoveCount = Genes.Length / 2;
            //Macromize();

            //Conjugate();
            //Commute(geneIdx);
            //var flipCoin = Rnd.Next(2);
            //if (flipCoin > 0)
            //    Commute(geneIdx);
            //else
            //    Conjugate(geneIdx);
            //var coinToss = Rnd.Next(2);
            //var seq = coinToss != 0 ? RubikCube.Seq : RubikCube.RevSeq;
            //var seq = RubikCube.ActiveCubie.IsReversedSeq ? RubikCube.RevSeq : RubikCube.ActSeq;
            //RubikCube.ActiveCubie.IsReversedSeq = !RubikCube.ActiveCubie.IsReversedSeq;
            //var seq = RubikCube.ActSeq;
            //if (!TRubikCube.IsEulerOrderReversed)
            //    TRubikCube.EulerOrder = RubikCube.GetOrder();
            //TRubikCube.IsEulerOrderReversed = !TRubikCube.IsEulerOrderReversed;

            //var seq = RubikCube.GetReversedSeq();
            var seq = RevSeqs[Rnd.Next(RevSeqs.Count)];
            for (int i = 0; i < seq.Count; i++)
                Genes[i] = seq[i];
            ////var move = TMove.Decode((int)Genes[seq.Count]);
            ////move.Slice = (int)Math.Round(RubikCube.ActivePos[move.Axis] + TRubikCube.C);
            ////Genes[seq.Count] = move.Encode();

            Conjugate();
            //var startPos = seq.Count;
            //var stopPos = startPos + 1 + TChromosome.Rnd.Next(TAffine.N);// TChromosome.Rnd.Next(Genes.Length / 2 - startPos);// 1;// TAffine.N - 1;
            //if (stopPos > Genes.Length / 2) stopPos = Genes.Length / 2;
            //var pos = stopPos;
            //for (int i = startPos - 1; i >= 0; i--)
            //    Genes[pos++] = TMove.GetRevCode((int)Genes[i]);
            //for (int i = stopPos - 1; i >= startPos; i--)
            //    Genes[pos++] = TMove.GetRevCode((int)Genes[i]);
            //for (int i = 0; i < seq.Count; i++)
            //    Genes[i] = seq[i];
            //Conjugate();


            //var seq = RubikCube.ActSeq;
            //for (int i = 0; i < seq.Count; i++)
            //{
            //    Genes[i] = seq[i];
            //    //if (!FreeMoves.Contains((int)Genes[i]))
            //    //    ;
            //}
            //var setupMoves = 1 + Rnd.Next(10);
            ////MutateGene(seq.Count / 2);
            //for (int i = 0; i < setupMoves; i++)
            //{
            //    var rndGene = FreeMoves[Rnd.Next(FreeMoves.Count)];
            //    Genes[seq.Count + i] = rndGene;
            //    var rndMove = TMove.Decode(rndGene);
            //    rndMove.Angle = 2 - rndMove.Angle;
            //    Genes[2 * (seq.Count + setupMoves) - 1 - i] = rndMove.Encode();
            //}
            //for (int i = seq.Count - 1; i >= 0; i--)
            //{
            //    var move = TMove.Decode(seq[i]);
            //    move.Angle = 2 - move.Angle;
            //    Genes[setupMoves + 2 * seq.Count - 1 - i] = move.Encode();
            //}

        }

        public override TChromosome Crossover(TChromosome other, int splitIdx)
        {
            var child = new TRubikGenome();
            splitIdx /= 2;
            //splitIdx++;

            var startPos = splitIdx;
            var stopPos = startPos + 1 + TChromosome.Rnd.Next(TAffine.N - 1);
            if (stopPos > Genes.Length / 2) stopPos = Genes.Length / 2;
            //var stopPos = startPos + TChromosome.Rnd.Next(Genes.Length / 2 - startPos);
            child.StartPos = startPos;
            child.StopPos = stopPos;
            Array.Copy(Genes, 0, child.Genes, 0, Genes.Length);
            //var seq = RubikCube.ActSeq;
            //for (int i = 0; i < seq.Count; i++)
            //    child.Genes[i] = seq[i];
            Array.Copy(other.Genes, startPos, child.Genes, startPos, stopPos - startPos);
            var pos = stopPos;
            for (int i = startPos - 1; i >= 0; i--)
                child.Genes[pos++] = TMove.GetRevCode((int)child.Genes[i]);
            for (int i = stopPos - 1; i >= startPos; i--)
                child.Genes[pos++] = TMove.GetRevCode((int)child.Genes[i]);

            //child.Conjugate();
            //child.Conjugate();
            //var move = TMove.Decode((int)Genes[seq.Count]);
            //move.Slice = (int)Math.Round(RubikCube.ActivePos[move.Axis] + TRubikCube.C);
            //Genes[seq.Count] = move.Encode();
            return child;
        }

        //public void Macromize()
        //{
        //    var hist = new int[TMove.SizeMatrix.Data.Length / 3];
        //    for (int idx = 0; idx < BestMovesCount; idx++)
        //    {
        //        var code = (int)Genes[idx];
        //        hist[code / 3] += code % 3 + 1;
        //    }
        //    for (int i = 0; i < hist.Length; i++)
        //    {
        //        var angle = hist[i] & 3;
        //        if (angle > 0 && BestMovesCount < Genes.Length)
        //            Genes[BestMovesCount++] = 3 * i + 3 - angle;
        //    }
        //}

        //bool IsChecked;
        public override void Correct()
        {
            //var fitness = Evaluate();
            //var oldGenes = (double[])Genes.Clone();
            //if (IsChecked) return;
            for (int idx = StartIndex; idx < BestMovesCount; idx++)
            {
                var code = (int)Genes[idx];
                var move = TMove.Decode(code);
                for (int prevIdx = idx - 1; prevIdx >= StartIndex; prevIdx--)
                {
                    var prevMove = TMove.Decode((int)Genes[prevIdx]);
                    if (prevMove.Axis != move.Axis) break;
                    if (prevMove.Plane != move.Plane) break;
                    if (prevMove.Slice == move.Slice)
                    {
                        var angle = (move.Angle + prevMove.Angle) & 3;   // compose quarter-turns mod 4
                        if (angle > 0)
                        {
                            prevMove.Angle = angle;
                            Genes[prevIdx] = prevMove.Encode();
                        }
                        else
                        {
                            RemoveGene(prevIdx);
                            idx--;
                        }
                        RemoveGene(idx);
                        idx--;
                        break;
                    }
                }
            }
            //var newFit = Evaluate();
            //if (fitness < newFit && MoveCount > 0)
            //{
            //    var oldSpec = new TRubikGenome();
            //    oldSpec.Genes = oldGenes;
            //    fitness = oldSpec.Evaluate();
            //    newFit = Evaluate();
            //}
            //IsChecked = true;
        }

        public void RemoveGene(int idx)
        {
            Array.Copy(Genes, idx + 1, Genes, idx, Genes.Length - 1 - idx);
            var lastMove = TMove.Decode((int)Genes[Genes.Length - 1]);
            lastMove.Axis = (lastMove.Axis + 1) % TAffine.N;
            var planeAxes = lastMove.GetPlaneAxes();
            while (planeAxes[0] == lastMove.Axis || planeAxes[1] == lastMove.Axis)
            {
                lastMove.Plane = (lastMove.Plane + 1) % TAffine.Planes.Length;
                planeAxes = TAffine.Planes[lastMove.Plane];
            }
            Genes[Genes.Length - 1] = lastMove.Encode();
            BestMovesCount--;
        }

        public bool FromPredict;
        public List<TMove> PredictSeq;
#if false   // DEAD CPU evaluator (uses the cube's Evaluate + ActiveCluster, both retired). See the note on MutateGene.
        public override float Evaluate()
        {
            //var seq = RubikCube.ReverseSeq;
            //for (int i = 0; i < seq.Count; i++)
            //    Genes[i] = seq[i];
            //MoveCount = Genes.Length;
            //Correct();
            //if (Math.Abs(Genes[Genes.Length - 1] - Genes[Genes.Length - 2]) == 2)
            //    ;
            //specimen.Conjugate();
            //specimen.Mutate(RubikCube.ActCubie);
            Fitness = float.MaxValue;
            //var fromPredict = false;
            //string startCode = cube.Code;
            //for (int j = 0; j < 1; j++)
            //{
            var cube = new TRubikCube(RubikCube);
            var bestCube = cube;
            for (int i = 0; i < Genes.Length; i++)
            {
                //if (!TRubikGenome.FreeMoves.Contains((int)specimen.Genes[i]))
                //    ;
                var mainMove = TMove.Decode((int)Genes[i]);
                // Final optimalization
                //if (i == 0)
                //{
                //    var actCubie = RubikCube.ActiveCubie;
                //    move.Slice = actCubie.Position[move.Axis];
                //    Genes[0] = move.Encode();
                //}
                cube.Turn(mainMove);
                //var cubeCopy = new TRubikCube(cube);
                //for (int j = i - 1; j >= 0; j--)
                //    cube.ReTurn(TMove.Decode((int)specimen.Genes[j]));
                var fitness = cube.Evaluate();
                //fromPredict = false;
                //var predictSeq = new List<TMove>();
                //var activeCubie = cube.ActiveCluster.Find(cubie => cubie.State != 0);
                //if (activeCubie != null)
                //{
                //    var eulerAngles = activeCubie.EulerAngles;
                //    for (int idx = 0; idx < eulerAngles.Count; idx++)
                //    {
                //        var rot = eulerAngles[idx];
                //        var angle = TCubie.GetAngle(rot[0], rot[1]);
                //        if (angle > 0)
                //        {
                //            var axis1 = (int)rot[2];
                //            var axis2 = (int)rot[3];
                //            var planeIdx = axis2 * (axis2 - 1) / 2 + axis1;
                //            var move = new TMove();
                //            move.Plane = planeIdx;
                //            move.Axis = TChromosome.Rnd.Next(TAffine.N);
                //            while (move.Axis == axis1 || move.Axis == axis2)
                //                move.Axis = (move.Axis + 1) % TAffine.N;
                //            move.Slice = activeCubie.GetPos(move.Axis);
                //            move.Angle = 3 - angle;
                //            predictSeq.Add(move);
                //            cube.Turn(move);
                //        }
                //    }
                //    var predict = cube.Evaluate();
                //    for (int idx = predictSeq.Count - 1; idx >= 0; idx--)
                //    {
                //        var move = TMove.Decode(predictSeq[idx].Encode());
                //        move.Angle = 2 - move.Angle;
                //        cube.Turn(move);
                //    }
                //    if (predict < fitness)
                //    {
                //        fitness = predict;
                //        fromPredict = true;
                //    }
                //}
                if (fitness < Fitness)// && cube.Code != startCode)
                {
                    Fitness = fitness;
                    //FromPredict = fromPredict;
                    //PredictSeq = predictSeq;
                    //StartIndex = j;
                    BestMovesCount = i + 1;
                    bestCube = new TRubikCube(cube);
                    //if (fitness == 0) break;
                }
                //cube = cubeCopy;
            }
            var predictSeq = new List<TMove>();
            var activeCubie = bestCube.ActiveCluster.Find(cubie => cubie.State != 0);
            if (activeCubie != null)
            {
                var eulerAngles = activeCubie.EulerAngles;
                for (int idx = 0; idx < eulerAngles.Count; idx++)
                {
                    var rot = eulerAngles[idx];
                    var angle = TCubie.GetAngle(rot[0], rot[1]);
                    if (angle > 0)
                    {
                        var axis1 = (int)rot[2];
                        var axis2 = (int)rot[3];
                        var planeIdx = axis2 * (axis2 - 1) / 2 + axis1;
                        var move = new TMove();
                        move.Plane = planeIdx;
                        move.Axis = TChromosome.Rnd.Next(TAffine.N);
                        while (move.Axis == axis1 || move.Axis == axis2)
                            move.Axis = (move.Axis + 1) % TAffine.N;
                        move.Slice = activeCubie.GetPos(move.Axis);
                        move.Angle = 3 - angle;
                        predictSeq.Add(move);
                        bestCube.Turn(move);
                    }
                }
                var predict = bestCube.Evaluate();
                if (predict < Fitness)
                {
                    Fitness = predict;
                    FromPredict = true;
                    PredictSeq = predictSeq;
                }
                //}
            }
            return Fitness;
        }
#endif

        public static List<TRubikGenome> SelectRank(List<TRubikGenome> population, int count)
        {
            return population.GetRange(0, count);
        }

        public static List<TRubikGenome> SelectUnique(List<TRubikGenome> population, int count)
        {
            //var seq = RubikCube.ActSeq;
            var sel = new List<TRubikGenome>();
            sel.Add(population[0]);
            for (int i = 1; i < population.Count; i++)
            {
                var specimen = population[i];
                if (specimen.Fitness != sel[sel.Count - 1].Fitness || population.Count - 1 - i < count - sel.Count)
                {
                    //for (int j = 0; j < seq.Count; j++)
                    //    specimen.Genes[j] = seq[j];
                    specimen.Correct();
                    //specimen.Macromize();
                    sel.Add(specimen);
                }
                if (sel.Count >= count) break;
            }
            return sel;
        }

#if false   // DEAD CPU seeder (uses GetOrder / GetSolveSeq, both moved to TRubikSolver). See the note on MutateGene.
        public static void Genesis(List<TRubikGenome> population, int count)
        {
            RevSeqs = new List<List<int>>();
            for (var i = 0; i < count; i++)
            {
                if (!TRubikCube.IsEulerOrderReversed)
                    TRubikCube.EulerOrder = RubikCube.GetOrder();
                TRubikCube.IsEulerOrderReversed = !TRubikCube.IsEulerOrderReversed;
                var seq = RubikCube.GetSolveSeq();
                var found = false;
                foreach (var revSeq in RevSeqs)
                    if (revSeq.Count == seq.Count)
                    {
                        found = true;
                        for (int j = 0; j < seq.Count; j++)
                            if (revSeq[j] != seq[j])
                            {
                                found = false;
                                break;
                            }
                        if (found) break;
                    }
                if (!found)
                    RevSeqs.Add(seq);
                var specimen = new TRubikGenome();
                specimen.Init();
                //if (i < count * 0.8)
                {
                    for (int j = 0; j < seq.Count; j++)
                        specimen.Genes[j] = seq[j];
                    specimen.Conjugate();
                }
                population.Add(specimen);
            }
        }
#endif

#if !MAUI
        public static void Evaluate(List<TRubikGenome> population)
        {

            //int[] SsboPopulation = new int[1];
            //OpenGL.GenBuffers(1, SsboPopulation);
            //OpenGL.BindBufferBase(OpenGL.GL_SHADER_STORAGE_BUFFER, 5, SsboPopulation[0]);
            //OpenGL.BindBuffer(OpenGL.GL_SHADER_STORAGE_BUFFER, SsboPopulation[0]);
            //var buffer = new float[(GenesLength + 2) * population.Count];
            //var pos = 0;
            //for (int i = 0; i < population.Count; i++)
            //{
            //    Array.Copy(population[i].Genes, 0, buffer, pos, GenesLength);
            //    pos += GenesLength + 2;
            //}
            //OpenGL.BufferDatafv(OpenGL.GL_SHADER_STORAGE_BUFFER, buffer​, OpenGL.GL_DYNAMIC_DRAW);
            //OpenGL.DispatchCompute(population.Count / 64, 1, 1);
            //OpenGL.MemoryBarrier(OpenGL.MemoryBarrierFlags.ShaderStorageBarrierBit);
            //OpenGL.GetBufferSubData(OpenGL.GL_SHADER_STORAGE_BUFFER, 0, &buffer);
            //pos = GenesLength;
            //for (int i = 0; i < population.Count; i++)
            //{
            //    population[i].MoveCount = (int)buffer[pos++];
            //    population[i].Fitness = buffer[pos++];
            //    pos += GenesLength;
            //}

            foreach (var specimen in population)
                specimen.Evaluate();
        }
#endif

    }

}
