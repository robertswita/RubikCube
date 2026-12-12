#version 430
#include "Setup.glsl"

// One thread produces one child specimen via rank selection + crossover.
// Parents are read from Population (binding 0), already sorted ascending by fitness
// by the bitonic sort. Children are written to Children (binding 6).
layout(local_size_x = 64) in;

void main() {
    uint cid = gl_GlobalInvocationID.x;
    if (cid >= POPULATION_COUNT) return;

    // Rank selection: draw two distinct parents from the top WINNERS_RATIO percent.
    uint winnerCount = (POPULATION_COUNT * WINNERS_RATIO) / 100u;
    if (winnerCount < 2u) winnerCount = 2u;
    uint momIdx = randNext(winnerCount);
    uint dadIdx = (momIdx + 1u + randNext(winnerCount - 1u)) % winnerCount;

    // Split point in the first half. Mirrors CPU: Rnd.Next(GENES_COUNT) / 2.
    //uint startPos = randNext(GENES_COUNT) / 2u;
    ////uint startPos = Population[momIdx].SeedLen;
    //uint stopPos = startPos + 1u + randNext(N - 1u);
    ////uint stopPos = startPos + Population[dadIdx].SeedLen;
    //if (stopPos > GENES_COUNT / 2u) stopPos = GENES_COUNT / 2u;
    //uint stopPos = startPos + 1u + randNext(GENES_COUNT / 2u - startPos);
    //uint movesCount = 2 * stopPos;
    uint len = 1u + randNext(N - 1u);
    uint startPos = 1u + randNext(GENES_COUNT / 2u - len);
    uint stopPos = startPos + len;

    // 1. Build the first part with a single write per gene (no redundant full-mom copy):
    //    mom prefix [0, startPos), then dad's middle [startPos, stopPos).
    //uint child[GENES_COUNT];
    for (uint i = 0u; i < startPos; i++)
        Children[cid].Moves[i] = Population[momIdx].Moves[i];
    for (uint i = startPos; i < stopPos; i++)
        Children[cid].Moves[i] = Population[dadIdx].Moves[i];

    // PERTURBING mutation (the ONLY mutation operator now): with MUTATION_RATIO% probability change ONE core gene to a
    // random free move BEFORE the reverse-complement, so it propagates into the inverse half and the child stays a
    // valid commutator [M',D] (still break-free). movesCount unchanged (2*stopPos). NO re-seeding -- Init already seeds
    // and GA runs are short, so a raw re-seed just breaks Solved clusters and dies; this is LOCAL exploration around the
    // commutator, the search step the once-eval evaluator needs. ActiveMoves -> validSlices, so SolvedInSlices stays valid.
    if (randNext(100u) < MUTATION_RATIO)
        Children[cid].Moves[randNext(stopPos)] = ActiveMoves[randNext(ActiveMoves.length())];

    // 4. second half = reverse-complement of the first part: the mom block [0,startPos)
    //    and the dad block [startPos,stopPos), each reversed with negated angles.
    uint pos = stopPos;
    for (int i = int(startPos) - 1; i >= 0; i--)
        Children[cid].Moves[pos++] = moveReversed(Children[cid].Moves[i]);
    for (int i = int(stopPos) - 1; i >= int(startPos); i--)
        Children[cid].Moves[pos++] = moveReversed(Children[cid].Moves[i]);

    // 5. mom's tail beyond the reversible core [2*stopPos, GENES_COUNT) stays as mom (as on the CPU).
    for (; pos < GENES_COUNT; pos++)
        Children[cid].Moves[pos] = Population[momIdx].Moves[pos];
}
