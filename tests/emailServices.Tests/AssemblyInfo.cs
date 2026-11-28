// Live tests share real mailboxes (e.g. several classes take the first inbox email),
// so running classes in parallel makes them interfere with each other.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
