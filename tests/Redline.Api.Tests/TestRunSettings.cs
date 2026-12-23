// Every test class starts its own database and its own API, and each API loads a whole match. A few at a time is quicker
// than all of them at once, and a busy laptop doesn't run into the 100-second limit on a request.
[assembly: CollectionBehavior(MaxParallelThreads = 4)]
