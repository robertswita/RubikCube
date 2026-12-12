#version 430 core
#include "Setup.glsl"

layout(local_size_x = 64) in;
layout(location = 1) uniform uint ID_A;   // cubie Id whose position drives the collateral slice
layout(location = 9) uniform uint Q_A;
layout(location = 10) uniform uint ID_B;
layout(location = 11) uniform uint Q_B;

uint getMoveInPlane(uint QA, uint pA1, uint pA2)
{
    uint a1 = min(pA1, pA2);
    uint a2 = max(pA1, pA2);
    uint ax = randNext(N - 2u); if (ax >= a1) ax++; if (ax >= a2) ax++;
    uint slice = cubieSliceIndex(ID_A, QA, ax);
    //uint angle = 1u + randNext(3u);
    uint angle = (randNext(2u) == 0u) ? 1u : 3u;
    if (matGetElem(QA, pA1, pA1) == -1 && matGetElem(QA, pA2, pA2) == -1)
        angle = 2u;
    return moveSet(ax, slice, a1, a2, angle);
}

// Funkcja pomocnicza: zlicza ile osi jest już na swoim miejscu (jedynki na przekątnej)
uint countUnseated(uint mat)
{
    uint c = 0u;
    for (uint r = 0u; r < N; r++)
        if (matGetElem(mat, r, r) != 1) c++;
    return c;
}

void CommutatorPQ(uint p, uint q, out uint seq[4])
{
    seq[0] = p;
    seq[1] = q;
    seq[2] = moveReversed(p);
    seq[3] = moveReversed(q);
}

void CommutatorLK(uint L, uint K[4], inout uint pos)
{
    uint specimenID = gl_GlobalInvocationID.x;
    Population[specimenID].Moves[pos++] = L;
    for (int s = 0; s < 4; s++)
        Population[specimenID].Moves[pos++] = K[s];
    Population[specimenID].Moves[pos++] = moveReversed(L);
    for (int s = 3; s >= 0; s--)
        Population[specimenID].Moves[pos++] = moveReversed(K[s]);
}


void main()
{
    uint specimenID = gl_GlobalInvocationID.x;
    if (specimenID >= Population.length()) return;
    uint activeMovesCount = uint(ActiveMoves.length());
    uint pos = 0u;
    uint startPos = 0u;
    uint stopPos = 0u;
    if (specimenID < numSeeds)
    { // The first numSeeds specimens get a COMMUTATOR [S,Y] = S Y S^-1 Y^-1
        uint currQA = Q_A; // A's state, tracked through S
        uint currQB = Q_B; // B's state, tracked through S

        uint unseated[N];
        uint uCount = 0u;
        for (uint r = 0u; r < N; r++)
            if (matGetElem(Q_A, r, r) != 1)
                unseated[uCount++] = r;
        uint prevUnseated = uCount;
        // Randomize the number of mono-twist blocks in the range 1 .. (uCount - 2).
        uint maxBlocks = (uCount > 2u) ? (uCount - 2u) : 1u;
        uint numBlocks = 1u + randNext(maxBlocks);
        for (uint b = 0u; b < numBlocks && currQA != IDENTITY; b++)
        {
            if (pos + 10u + N > GENES_COUNT) break;
            // Choose two different unseated axes from Q_A and generate P and Q.
            uint idx1 = randNext(uCount);
            uint u1 = unseated[idx1];
            uint idx2 = (idx1 + 1u + randNext(uCount - 1u)) % uCount;
            uint u2 = unseated[idx2];
            // Choose a shared second plane axis (sharedAx != u1 && sharedAx != u2).
            // This ensures that the planes are never disjoint.
            uint sharedAx = randNext(N - 2u);
            if (sharedAx >= min(u1, u2)) sharedAx++;
            if (sharedAx >= max(u1, u2)) sharedAx++;
            //uint sharedAx;
            //if (uCount >= 3u)
            //{
            //    // Wybieramy trzecią różną oś bezpośrednio z tablicy unseated (zero psucia osi seated!)
            //    uint r = randNext(uCount - 2u);
            //    uint iMin = min(idx1, idx2);
            //    uint iMax = max(idx1, idx2);
            //    if (r >= iMin) r++;
            //    if (r >= iMax) r++;
            //    sharedAx = unseated[r];
            //}
            //else
            //{
            //    // Gdy uCount == 2u, nie ma 3. nieosadzonej osi, więc bierzemy dowolną spoza {u1, u2}
            //    sharedAx = randNext(N - 2u);
            //    if (sharedAx >= min(u1, u2)) sharedAx++;
            //    if (sharedAx >= max(u1, u2)) sharedAx++;
            //}
            uint moveP = getMoveInPlane(Q_A, u1, sharedAx);
            uint moveQ = getMoveInPlane(Q_A, u2, sharedAx);
            uint movesK[4];
            CommutatorPQ(moveP, moveQ, movesK);
            //uint la1 = randNext(N);
            //uint la2 = randNext(N - 1u); if (la2 >= la1) la2++;
            //uint moveL = getMoveInPlane(Q_A, la1, la2);
            // Losujemy pojedynczy ruch L na warstwie kubika A
            uint axL = randNext(N);
            uint sliceL = cubieSliceIndex(ID_A, Q_A, axL);
            uint la1 = randNext(N - 1u); if (la1 >= axL) la1++;
            uint la2 = randNext(N - 2u);
            uint m1 = min(axL, la1), m2 = max(axL, la1);
            if (la2 >= m1) la2++;
            if (la2 >= m2) la2++;
            uint angL = 1u + randNext(3u);
            uint moveL = moveSet(axL, sliceL, min(la1, la2), max(la1, la2), angL);
            CommutatorLK(moveL, movesK, pos);
            for (uint i = pos - 10u; i < pos; i++)
            {
                Move m = moveGet(Population[specimenID].Moves[i]);
                currQA = cubieTurn(ID_A, currQA, m);
                currQB = cubieTurn(ID_B, currQB, m);
            }


            //// Symulujemy blok na testQA i testQB
            //uint testQA = currQA;
            //uint testQB = currQB;
            //for (uint i = pos - 10u; i < pos; i++)
            //{
            //    Move m = moveGet(Population[specimenID].Moves[i]);
            //    testQA = cubieTurn(ID_A, testQA, m);
            //    testQB = cubieTurn(ID_B, testQB, m);
            //}

            //uint nextUnseated = countUnseated(testQA);

            //// Jeśli mieliśmy >= 3 nieosadzone osie i ten blok pogorszył wynik (nextUnseated > prevUnseated),
            //// możemy raz spróbować odwrócić kierunek [Q, P] zamiast [P, Q]
            //if (prevUnseated >= 3u && nextUnseated > prevUnseated)
            //{
            //    pos -= 10u;
            //    CommutatorPQ(moveQ, moveP, movesK);
            //    CommutatorLK(moveL, movesK, pos);

            //    testQA = currQA;
            //    testQB = currQB;
            //    for (uint i = pos - 10u; i < pos; i++)
            //    {
            //        Move m = moveGet(Population[specimenID].Moves[i]);
            //        testQA = cubieTurn(ID_A, testQA, m);
            //        testQB = cubieTurn(ID_B, testQB, m);
            //    }
            //    nextUnseated = countUnseated(testQA);
            //}

            //currQA = testQA;
            //currQB = testQB;
            //prevUnseated = nextUnseated;
        }
        startPos = pos;

        uint mism = 0u;
        for (uint t = 0u; t < N; t++)
            if (cubieSliceIndex(ID_B, currQB, t) != cubieSliceIndex(ID_A, currQA, t)) mism++;
        // Dla co drugiego ziarna (lub gdy Q_A == Q_B i mism == 1u), wymuszamy 1 krok objazdowy (gain == 0),
        // aby wygenerować 3-ruchowe Y obracające fazę (typu f * G2 * D) zamiast ślepego 1-ruchowego Y!
        bool forceDetour = false;// Q_A == Q_B;// (mism == 1u) && ((specimenID & 1u) == 1u);
        for (uint step = 0u; pos < GENES_COUNT && mism > 0u; step++)
        {
            int bestGain = -3; uint nc = 0u, pA1 = 0u, pA2 = 0u, pAng = 0u;
            for (uint a1 = 0u; a1 < N - 1u; a1++)
            {
                uint c1 = cubieSliceIndex(ID_B, currQB, a1), g1 = cubieSliceIndex(ID_A, currQA, a1);
                for (uint a2 = a1 + 1u; a2 < N; a2++)
                {
                    uint c2 = cubieSliceIndex(ID_B, currQB, a2), g2 = cubieSliceIndex(ID_A, currQA, a2);
                    int beforeGain = int(c1 == g1) + int(c2 == g2);
                    for (uint ang = 1u; ang <= 3u; ang++)
                    {
                        uint rotQB = currQB;
                        matRotate(rotQB, a1, a2, ang);
                        int gain = int(cubieSliceIndex(ID_B, rotQB, a1) == g1)
                                 + int(cubieSliceIndex(ID_B, rotQB, a2) == g2) - beforeGain;
                        // Jeśli wymuszamy objazd (step == 0 && forceDetour), pomijamy bezpośredni skok (gain > 0)
                        //if (step == 0u && forceDetour && gain > 0) continue;
                        if (gain < bestGain) continue;
                        if (gain > bestGain) { bestGain = gain; nc = 0u; }
                        nc++;
                        if (randNext(nc) == 0u) { pA1 = a1; pA2 = a2; pAng = ang; }
                    }
                }
            }
            //forceDetour = false; // objazd robimy tylko w 1. kroku, potem zachłannie domykamy do mism == 0!
            uint ax = randNext(N - 2u); if (ax >= pA1) ax++; if (ax >= pA2) ax++;
            uint slice = cubieSliceIndex(ID_B, currQB, ax);
            uint p = moveSet(ax, slice, pA1, pA2, pAng);
            currQB = cubieTurn(ID_B, currQB, moveGet(p));
            Population[specimenID].Moves[pos++] = p;
            mism = uint(int(mism) - bestGain);
        }
        stopPos = pos;
    }
    else
    {
        uint halfGenes = GENES_COUNT / 2u;
        startPos = 1u + randNext(halfGenes - 1u);               // 1 .. halfGenes - 1 (always leaves at least one slot for Y)
        stopPos = startPos + 1u + randNext(halfGenes - startPos); // startPos + 1 .. halfGenes
        for (; pos < stopPos; pos++)
            Population[specimenID].Moves[pos] = ActiveMoves[randNext(activeMovesCount)];
    }
    for (int i = int(startPos) - 1; i >= int(0) && pos < GENES_COUNT; i--) // S^-1
        Population[specimenID].Moves[pos++] = moveReversed(Population[specimenID].Moves[i]);
    for (int i = int(stopPos) - 1; i >= int(startPos) && pos < GENES_COUNT; i--) // Y^-1
        Population[specimenID].Moves[pos++] = moveReversed(Population[specimenID].Moves[i]);
    for (; pos < GENES_COUNT; pos++)
        Population[specimenID].Moves[pos] = ActiveMoves[randNext(activeMovesCount)];
}
