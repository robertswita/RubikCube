#version 430
#include "Setup.glsl"

// GPU SEED PRODUCER. One thread = one RANDOM walk down the MINIMAL decomposition tree, solving the ACTIVE cubie's
// orientation to IDENTITY and writing the move sequence into the SeedMoves SSBO (stride SEED_STRIDE.
// No branching, no backtracking, no reject -> ideal for GPU. Each step takes a UNIFORM same-cycle
// transposition (seating + splitting unified -> every Cayley tree is an EQUAL branch of the pool); the negated
// axes are paired with random unseated axis and rotated by 180. Diversity = the per-thread RNG (which branch, which collateral axis).
// Row code = (col<<1)|sign (getRow); a quarter-turn (matRotate) swaps two rows + one sign flip; 180 negates both.
// SEATING sign rule (derived from matRotate, axis1 < axis2): angle = sign(row_p)==-1 ? 90 : 270,
// which lands the seated axis with sign 0. Negated fixed points (col==row, sign==1) are paired by one 180 each.

layout(local_size_x = 64) in;
layout(location = 1) uniform uint ID_A;   // cubie Id whose position drives the collateral slice
layout(location = 9) uniform uint Q_A;
layout(location = 10) uniform uint ID_B;
layout(location = 11) uniform uint Q_B;

uint commutator(uint id, uint st, uint p, uint q)
{
    st = cubieTurn(id, st, moveGet(p));
    st = cubieTurn(id, st, moveGet(q));
    st = cubieTurn(id, st, moveGet(moveReversed(p)));
    return cubieTurn(id, st, moveGet(moveReversed(q)));
}

uint activeAxes(uint M)
{
    uint m = 0u;
    for (uint r = 0u; r < N; r++)
        if (matGetRow(M, r) != matGetRow(IDENTITY, r)) m++;
    return m;
}

void main()
{
    uint tid = gl_GlobalInvocationID.x;
    if (tid >= numSeeds) return;
    uint base = tid * SEED_STRIDE;
    uint QA = Q_A; // A's state, tracked through S
    uint QB = Q_B; // B's state, tracked through S
    uint wr = 0u;

    uint plane = randNext(PLANES_COUNT);
    uint a1 = uint(Planes[plane].x);
    uint a2 = uint(Planes[plane].y);
    uint ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    uint slice = cubieSliceIndex(ID_A, Q_A, ax);
    uint p = moveSet(ax, slice, a1, a2, 1u);
    plane = (plane + 1u + randNext(PLANES_COUNT - 1)) % PLANES_COUNT;
    a1 = uint(Planes[plane].x);
    a2 = uint(Planes[plane].y);
    ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    slice = cubieSliceIndex(ID_A, Q_A, ax);
    uint q = moveSet(ax, slice, a1, a2, 1u);
    uint p_ = moveReversed(p);
    uint q_ = moveReversed(q);
    QA = cubieTurn(ID_A, QA, moveGet(p));
    QA = cubieTurn(ID_A, QA, moveGet(q));
    QA = cubieTurn(ID_A, QA, moveGet(p_));
    QA = cubieTurn(ID_A, QA, moveGet(q_));
    QB = cubieTurn(ID_B, QB, moveGet(p));
    QB = cubieTurn(ID_B, QB, moveGet(q));
    QB = cubieTurn(ID_B, QB, moveGet(p_));
    QB = cubieTurn(ID_B, QB, moveGet(q_));
    SeedMoves[base + wr++] = p;
    SeedMoves[base + wr++] = q;
    SeedMoves[base + wr++] = p_;
    SeedMoves[base + wr++] = q_;
    

    ////// Bounded by SEED_STRIDE (a valid orientation solves in <= N-1 + N/2 moves); the guard also stops a bad state
    ////// from spinning instead of hanging the GPU.
    ////for (uint iter = 0u; iter < SEED_STRIDE - 2u && QA != IDENTITY; iter++)
    ////{
    ////    // Classify rows by the diagonal (i,i) entry: 0 = hole (displaced axis), -1 = seated but negated, +1 = solved.
    ////    uint seats[N], seatsCount = 0u;
    ////    for (uint r = 0u; r < N; r++)
    ////        if (matGetElem(QA, r, r) != 1)
    ////            seats[seatsCount++] = r;
    ////    // UNIFORM MINIMAL-TREE BRANCH. Pick a random displaced axis i, then a random OTHER axis j in the SAME
    ////    // permutation cycle (c(r) = axisInRow(Q,r)), and swap them. A same-cycle transposition is EXACTLY a minimal
    ////    // (distance-reducing) permutation move; ADJACENT in the cycle it SEATS an axis, NON-adjacent it SPLITS the
    ////    // cycle (e.g. 4-cycle -> 2+2). So seating and splitting are one family, sampled together -> every Cayley
    ////    // tree is an equal branch of the pool. Reject-free: after any such move seating still completes.
    ////    uint pick = randNext(seatsCount);
    ////    uint i = seats[pick];
    ////    uint cyc[N];
    ////    uint clen = 0u, cur = i; // collect i's cycle (bounded by N)
    ////    for (uint k = 0u; k < N; k++)
    ////    {
    ////        cyc[clen++] = cur;
    ////        cur = rowPermuteAxis(matGetRow(QA, cur));
    ////        if (cur == i)
    ////            break;
    ////    }
    ////    uint j = clen == 1 ? seats[(pick + 1u + randNext(seatsCount - 1u)) % seatsCount] : // 1-cycle (only i in the cycle) -> pick a random OTHER displaced axis
    ////                         cyc[1u + randNext(clen - 1u)]; // random partner in the cycle (index 0 == i)
    ////    uint a1 = min(i, j);
    ////    uint a2 = max(i, j);
    ////    uint angle = 2u;
    ////    if (clen > 1)
    ////    {
    ////        int Qa1a2 = matGetElem(QA, a1, a2);
    ////        int Qa2a1 = matGetElem(QA, a2, a1);
    ////        if (Qa1a2 == Qa2a1)
    ////            angle = (randNext(2u) == 0u) ? 1u : 3u; // Symmetry, contradiction, or 0==0 -> cycle-breaker
    ////        else if (Qa1a2 == -1)
    ////            angle = 3u; // Seats axis a2 (reverts -1 above diagonal to Q[a2,a2] = 1)
    ////        else if (Qa1a2 == 1)
    ////            angle = 1u; // Seats axis a2 (reverts 1 above diagonal to Q[a2,a2] = 1)
    ////        else if (Qa2a1 == 1)
    ////            angle = 3u; // Seats axis a1 (reverts 1 below diagonal to Q[a1,a1] = 1)
    ////        else // if (Qa2a1 == -1)
    ////            angle = 1u; // Seats axis a1 (reverts -1 below diagonal to Q[a1,a1] = 1)
    ////    }
    ////    //uint ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    ////    //uint startAx = ax;
    ////    //while (cubieSliceIndex(ID_A, QA, ax) == cubieSliceIndex(ID_B, QB, ax))
    ////    //{
    ////    //    do { ax++; if (ax >= N) ax = 0u; } while (ax == a1 || ax == a2);
    ////    //    if (ax == startAx) break;
    ////    //}
    ////    uint ax = 0u; uint cand[N]; uint nc = 0u;
    ////    for (uint t = 0u; t < N; t++)
    ////    {
    ////        if (t == a1 || t == a2) continue;
    ////        if (cubieSliceIndex(ID_A, QA, t) != cubieSliceIndex(ID_B, QB, t))
    ////            cand[nc++] = t;
    ////    }
    ////    uint moveCode = 0u;
    ////    if (nc == 0u)
    ////    {
    ////        ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    ////        uint cutA12 = (cubieSliceIndex(ID_B, QB, a1) != cubieSliceIndex(ID_A, QA, a1)) ? a1 : a2;
    ////        uint rotA12 = (cutA12 == a1) ? a2 : a1;
    ////        uint slice = cubieSliceIndex(ID_B, QB, cutA12);
    ////        uint moveCode = moveSet(cutA12, slice, min(ax, rotA12), max(ax, rotA12), angle);


    ////        //uint slice = cubieSliceIndex(ID_B, QB, a1);
    ////        //moveCode = moveSet(a1, slice, min(ax, a2), max(ax, a2), angle);
    ////        //continue;
    ////    }
    ////    else
    ////    {
    ////        ax = cand[randNext(nc)];
    ////        uint slice = cubieSliceIndex(ID_A, QA, ax);
    ////        moveCode = moveSet(ax, slice, a1, a2, angle);
    ////    }
    ////    //matRotate(QA, a1, a2, angle);
    ////    //if (nc == 0u) // common ax slice -> so we must rotate B too to keep the commutator valid
    ////    //    matRotate(QB, a1, a2, angle);
    ////    QA = cubieTurn(ID_A, QA, moveGet(moveCode)); // conditional rotate (if in slice)
    ////    QB = cubieTurn(ID_B, QB, moveGet(moveCode));
    ////    SeedMoves[base + wr++] = moveCode;
    ////}
    uint sLen = wr;
    ////QA = Q_A;
    //// Y: bring B to posA. After S, A is solved, so posA = A's home.
    uint mism = 0u;
    for (uint t = 0u; t < N; t++)
        if (cubieSliceIndex(ID_B, QB, t) != cubieSliceIndex(ID_A, QA, t)) mism++;
    int maxY = int(SEED_STRIDE) - int(wr) - 2; // leave room for the length info
    for (int iter = 0; iter < maxY && mism > 0u; iter++)
    {
        int bestGain = -3; uint nc = 0u, pA1 = 0u, pA2 = 0u, pAng = 0u;
        for (uint a1 = 0u; a1 < N - 1u; a1++)
        {
            uint c1 = cubieSliceIndex(ID_B, QB, a1), g1 = cubieSliceIndex(ID_A, QA, a1);
            for (uint a2 = a1 + 1u; a2 < N; a2++)
            {
                uint c2 = cubieSliceIndex(ID_B, QB, a2), g2 = cubieSliceIndex(ID_A, QA, a2);
                int beforeGain = int(c1 == g1) + int(c2 == g2);
                for (uint ang = 1u; ang <= 3u; ang++)
                {
                    uint tryQB = QB;
                    matRotate(tryQB, a1, a2, ang);
                    uint n1 = cubieSliceIndex(ID_B, tryQB, a1);
                    uint n2 = cubieSliceIndex(ID_B, tryQB, a2);
                    int gain = int(n1 == g1) + int(n2 == g2) - beforeGain;
                    if (gain < bestGain) continue;
                    if (gain > bestGain) { bestGain = gain; nc = 0u; }
                    nc++;
                    if (randNext(nc) == 0u) { pA1 = a1; pA2 = a2; pAng = ang; }
                }
            }
        }
        uint ax = randNext(N - 2u); if (ax >= pA1) ax++; if (ax >= pA2) ax++;   // random layer axis for variety
        uint slice = cubieSliceIndex(ID_B, QB, ax);
        matRotate(QB, pA1, pA2, pAng);
        SeedMoves[base + wr++] = moveSet(ax, slice, pA1, pA2, pAng);
        mism = uint(int(mism) - bestGain);
    }
    //for (uint i = 0u; i < 1u + randNext(2u); i++)
    //{
    //    uint pl = randNext(PLANES_COUNT);
    //    uint a1 = uint(Planes[pl].x), a2 = uint(Planes[pl].y);
    //    uint ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    //    uint code = moveSet(ax, cubieSliceIndex(ID_A, QA, ax), a1, a2, 1u + randNext(3u));
    //    QA = cubieTurn(ID_A, QA, moveGet(code));
    //    SeedMoves[base + wr++] = code;
    //}
    //    wr = sLen;
    SeedMoves[base + SEED_STRIDE - 1u] = wr << 8u | sLen;

    // DEBUG: replay the macro S Y S^-1 Y^-1 on A and B with cubieTurn (the same call the evaluator uses)
    // and flag the seed in its LAST slot when both end up solved.
    //{
    //    uint stA = Q_A;
    //    uint stB = Q_B;

    //    for (uint i = 0u; i < wr; i++)                       // SY
    //    {
    //        Move m = moveGet(SeedMoves[base + i]);
    //        stA = cubieTurn(ID_A, stA, m);
    //        stB = cubieTurn(ID_B, stB, m);
    //    }
    //    for (int i = int(sLen) - 1; i >= 0; i--)               // S^-1
    //    {
    //        Move m = moveGet(moveReversed(SeedMoves[base + i]));
    //        stA = cubieTurn(ID_A, stA, m);
    //        stB = cubieTurn(ID_B, stB, m);
    //    }
    //    for (int i = int(wr) - 1; i >= int(sLen); i--)               // Y^-1
    //    {
    //        Move m = moveGet(moveReversed(SeedMoves[base + i]));
    //        stA = cubieTurn(ID_A, stA, m);
    //        stB = cubieTurn(ID_B, stB, m);
    //    }
    //    uint result = 0x11111111u;
    //    //if (mism == 0u)
    //    //    result *= 2;
    //    //else 
    //    if (stA == IDENTITY && stB == IDENTITY)
    //        result *= 0xC;
    //    else if (stA == IDENTITY)
    //        result *= 0xA;
    //    else if (stB == IDENTITY)
    //        result *= 0xB;

    //    SeedMoves[base + SEED_STRIDE - 2u] = result;
    //}
}
